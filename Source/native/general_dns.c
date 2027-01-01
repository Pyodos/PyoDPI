/* Bounded UDP DNS-to-HTTPS bridge for General Web mode. */
#include <winsock2.h>
#include <windows.h>
#include <winhttp.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <ctype.h>
#include "general_dns.h"
#include "runtime_policy.h"

#define DNS_PACKET 9016
#define DNS_QUEUE 32
#define DNS_WORKERS 4
typedef struct {
    unsigned char packet[DNS_PACKET];
    UINT length;
    WINDIVERT_ADDRESS address;
} DnsJob;
static DnsJob queue[DNS_QUEUE];
static unsigned int head, count;
static CRITICAL_SECTION queue_lock;
static HANDLE available, workers[DNS_WORKERS], packet_filter;
// One shared session keeps TLS connections to the resolver alive between queries.
static HINTERNET https_session;
// IP endpoints avoid recursively resolving the DNS provider itself; the second one serves networks that block the first.
#define DNS_RESOLVERS 2
static const wchar_t *const resolvers[DNS_RESOLVERS] = { L"1.1.1.1", L"8.8.8.8" };
static HINTERNET https_connections[DNS_RESOLVERS];
static volatile LONG preferred_resolver;
static volatile LONG last_failure_report;
static volatile LONG stopping;

static int suffix(const char *name, const char *ending) {
    size_t a = strlen(name), b = strlen(ending);
    return a >= b && !strcmp(name + a - b, ending) && (a == b || name[a - b - 1] == '.');
}
int general_dns_public_query(const unsigned char *data, unsigned int length) {
    if (!data || length < 17 || length > 4096 || (data[2] & 0xf8) || data[4] != 0 || data[5] != 1) return 0;
    char name[254]; unsigned int position = 12, used = 0;
    while (position < length && data[position]) {
        unsigned int label = data[position++];
        if (!label || label > 63 || position + label >= length || used + label + 1 >= sizeof(name)) return 0;
        if (used) name[used++] = '.';
        for (unsigned int i = 0; i < label; i++) {
            unsigned char c = data[position++];
            if (!(isalnum(c) || c == '-' || c == '_')) return 0;
            name[used++] = (char)tolower(c);
        }
    }
    if (position + 5 > length || !used || data[position] != 0 || data[position + 3] != 0 || data[position + 4] != 1) return 0;
    name[used] = 0;
    if (!strchr(name, '.') || suffix(name, "local") || suffix(name, "lan") || suffix(name, "internal") ||
        suffix(name, "localhost") || suffix(name, "home") || suffix(name, "arpa")) return 0;
    return 1;
}

int general_dns_response(unsigned char *packet, UINT length, UINT capacity, const unsigned char *answer, UINT answer_length, WINDIVERT_ADDRESS *address) {
    PWINDIVERT_IPHDR ipv4 = NULL; PWINDIVERT_IPV6HDR ipv6 = NULL; PWINDIVERT_UDPHDR udp = NULL;
    void *data = NULL; UINT data_length = 0;
    if (!WinDivertHelperParsePacket(packet, length, &ipv4, &ipv6, NULL, NULL, NULL, NULL, &udp, &data, &data_length, NULL, NULL) ||
        !udp || !data || data_length < 12 || answer_length < 12 || !(answer[2] & 0x80)) return 0;
    UINT offset = (UINT)((unsigned char *)data - packet);
    if (offset > capacity || answer_length > capacity - offset) return 0;
    unsigned char id[2]; memcpy(id, data, 2);
    memcpy(packet + offset, answer, answer_length); memcpy(packet + offset, id, 2);
    UINT total = offset + answer_length;
    UINT16 port = udp->SrcPort; udp->SrcPort = udp->DstPort; udp->DstPort = port;
    udp->Length = htons((UINT16)(answer_length + sizeof(WINDIVERT_UDPHDR)));
    if (ipv4) {
        UINT32 source = ipv4->SrcAddr; ipv4->SrcAddr = ipv4->DstAddr; ipv4->DstAddr = source;
        ipv4->Length = htons((UINT16)total);
    }
    else if (ipv6) {
        UINT32 source[4]; memcpy(source, ipv6->SrcAddr, 16); memcpy(ipv6->SrcAddr, ipv6->DstAddr, 16); memcpy(ipv6->DstAddr, source, 16);
        ipv6->Length = htons((UINT16)(total - sizeof(WINDIVERT_IPV6HDR)));
    }
    else return 0;
    address->Outbound = 0;
    if (!WinDivertHelperCalcChecksums(packet, total, address, 0)) return 0;
    return (int)total;
}

static int query_resolver(HINTERNET https_connection, const unsigned char *query, UINT length, unsigned char *answer, DWORD capacity, DWORD *received) {
    DWORD started = GetTickCount();
    HINTERNET request = NULL;
    int success = 0;
    *received = 0;
    if (!https_connection) return 0;
    request = WinHttpOpenRequest(https_connection, L"POST", L"/dns-query", NULL, NULL, NULL, WINHTTP_FLAG_SECURE);
    if (!request) goto cleanup;
    DWORD disable = WINHTTP_DISABLE_REDIRECTS;
    WinHttpSetOption(request, WINHTTP_OPTION_DISABLE_FEATURE, &disable, sizeof(disable));
    if (!WinHttpSendRequest(request, L"Content-Type: application/dns-message\r\nAccept: application/dns-message\r\n", (DWORD)-1L, (LPVOID)query, length, length, 0) ||
        !WinHttpReceiveResponse(request, NULL)) goto cleanup;
    DWORD status = 0, size = sizeof(status);
    if (!WinHttpQueryHeaders(request, WINHTTP_QUERY_STATUS_CODE | WINHTTP_QUERY_FLAG_NUMBER, NULL, &status, &size, NULL) || status != 200) goto cleanup;
    for (;;) {
        DWORD chunk = 0;
        if (*received == capacity || GetTickCount() - started > 5000) goto cleanup;
        if (!WinHttpReadData(request, answer + *received, capacity - *received, &chunk)) goto cleanup;
        if (!chunk) break;
        *received += chunk;
    }
    success = *received >= 12 && (answer[2] & 0x80) && answer[4] == query[4] && answer[5] == query[5];
cleanup:
    if (request) WinHttpCloseHandle(request);
    return success;
}

static int query_https(const unsigned char *query, UINT length, unsigned char *answer, DWORD capacity, DWORD *received) {
    LONG first = InterlockedCompareExchange(&preferred_resolver, 0, 0);
    for (int i = 0; i < DNS_RESOLVERS; i++) {
        LONG index = (first + i) % DNS_RESOLVERS;
        if (query_resolver(https_connections[index], query, length, answer, capacity, received)) {
            if (i) InterlockedExchange(&preferred_resolver, index);
            return 1;
        }
        if (InterlockedCompareExchange(&stopping, 0, 0)) return 0;
    }
    return 0;
}

static void answer_job(DnsJob *job) {
    void *data = NULL; UINT length = 0;
    if (!WinDivertHelperParsePacket(job->packet, job->length, NULL, NULL, NULL, NULL, NULL, NULL, NULL, &data, &length, NULL, NULL)) return;
    if (!runtime_policy_general()) { WinDivertSend(packet_filter, job->packet, job->length, NULL, &job->address); return; }
    unsigned char answer[8192]; DWORD received = 0;
    int success = query_https(data, length, answer, sizeof(answer), &received);
    if (InterlockedCompareExchange(&stopping, 0, 0)) return;
    if (!runtime_policy_general()) { WinDivertSend(packet_filter, job->packet, job->length, NULL, &job->address); return; }
    if (!success) {
        // Return SERVFAIL rather than silently falling back to plaintext public DNS.
        if (length > sizeof(answer)) return;
        memcpy(answer, data, length); received = length;
        answer[2] |= 0x80; answer[3] = (answer[3] & 0xf0) | 2;
        answer[6] = answer[7] = answer[8] = answer[9] = 0;
    }
    int total = general_dns_response(job->packet, job->length, sizeof(job->packet), answer, received, &job->address);
    if (total) {
        WinDivertSend(packet_filter, job->packet, (UINT)total, NULL, &job->address);
        // Successful answers are silent; failures are reported at most every 5 seconds. Never log hostnames.
        LONG now = (LONG)GetTickCount(), last = last_failure_report;
        if (!success && now - last > 5000 && InterlockedCompareExchange(&last_failure_report, now, last) == last) {
            printf("General DNS HTTPS request failed; SERVFAIL returned.\n"); fflush(stdout);
        }
    }
}
static DWORD WINAPI dns_worker(LPVOID ignored) {
    (void)ignored;
    for (;;) {
        WaitForSingleObject(available, INFINITE);
        if (InterlockedCompareExchange(&stopping, 0, 0)) return 0;
        DnsJob job; int found = 0;
        EnterCriticalSection(&queue_lock);
        if (count) { job = queue[head]; head = (head + 1) % DNS_QUEUE; count--; found = 1; }
        LeaveCriticalSection(&queue_lock);
        if (found) answer_job(&job);
    }
}
int general_dns_start(HANDLE filter) {
    packet_filter = filter;
    InterlockedExchange(&stopping, 0); head = count = 0;
    InitializeCriticalSection(&queue_lock);
    available = CreateSemaphoreA(NULL, 0, DNS_QUEUE + DNS_WORKERS, NULL);
    if (!available) { DeleteCriticalSection(&queue_lock); return 0; }
    https_session = WinHttpOpen(L"Connection-Hub/2.0", WINHTTP_ACCESS_TYPE_NO_PROXY, NULL, NULL, 0);
    if (https_session) {
        WinHttpSetTimeouts(https_session, 500, 1500, 1500, 2000);
        for (int i = 0; i < DNS_RESOLVERS; i++) https_connections[i] = WinHttpConnect(https_session, resolvers[i], INTERNET_DEFAULT_HTTPS_PORT, 0);
    }
    if (!https_connections[0]) { general_dns_stop(); return 0; }
    for (int i = 0; i < DNS_WORKERS; i++) {
        workers[i] = CreateThread(NULL, 0, dns_worker, NULL, 0, NULL);
        if (!workers[i]) { general_dns_stop(); return 0; }
    }
    return 1;
}
int general_dns_submit(const void *packet, UINT length, const WINDIVERT_ADDRESS *address) {
    if (length > DNS_PACKET || InterlockedCompareExchange(&stopping, 0, 0)) return 0;
    EnterCriticalSection(&queue_lock);
    if (count == DNS_QUEUE) { LeaveCriticalSection(&queue_lock); return 0; }
    DnsJob *job = &queue[(head + count) % DNS_QUEUE];
    memcpy(job->packet, packet, length); job->length = length; job->address = *address; count++;
    LeaveCriticalSection(&queue_lock);
    ReleaseSemaphore(available, 1, NULL);
    return 1;
}
void general_dns_stop(void) {
    InterlockedExchange(&stopping, 1);
    if (!available) return;
    ReleaseSemaphore(available, DNS_WORKERS, NULL);
    for (int i = 0; i < DNS_WORKERS; i++) if (workers[i]) { WaitForSingleObject(workers[i], INFINITE); CloseHandle(workers[i]); workers[i] = NULL; }
    for (int i = 0; i < DNS_RESOLVERS; i++) if (https_connections[i]) { WinHttpCloseHandle(https_connections[i]); https_connections[i] = NULL; }
    if (https_session) { WinHttpCloseHandle(https_session); https_session = NULL; }
    CloseHandle(available); available = NULL; DeleteCriticalSection(&queue_lock);
}
