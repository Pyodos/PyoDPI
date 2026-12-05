/* Runtime domain policy extension to GoodbyeDPI. Local changes, November 2026. */
#include <windows.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <ctype.h>
#include "windivert.h"
#include "runtime_policy.h"

#define POLICY_DOMAINS 128
#define POLICY_HOST 253
typedef struct {
    unsigned long long revision;
    DWORD owner;
    unsigned int general;
    size_t count;
    char domains[POLICY_DOMAINS][POLICY_HOST + 1];
} Policy;
static SRWLOCK policy_lock = SRWLOCK_INIT;
static Policy active;
static char policy_path[MAX_PATH];
static HANDLE monitor_thread;
static HANDLE owner_handle;
static HANDLE packet_filter;
static volatile LONG stopping;
static unsigned long long acknowledged_revision;

static int read_policy(Policy *candidate) {
    FILE *input = fopen(policy_path, "rb");
    char line[512], extra;
    if (!input) return 0;
    memset(candidate, 0, sizeof(*candidate));
    if (!fgets(line, sizeof(line), input) ||
        sscanf(line, "revision=%llu owner=%lu scope=%u %c", &candidate->revision, &candidate->owner, &candidate->general, &extra) != 3 ||
        !candidate->revision || !candidate->owner || candidate->general > 1) { fclose(input); return 0; }
    while (fgets(line, sizeof(line), input)) {
        line[strcspn(line, "\r\n")] = 0;
        size_t length = strlen(line);
        if (!length) continue;
        if (length > POLICY_HOST || candidate->count == POLICY_DOMAINS ||
            line[0] == '.' || line[length - 1] == '.' || !strchr(line, '.') || strstr(line, "..")) {
            fclose(input); return 0;
        }
        for (size_t i = 0; i < length; i++) {
            if (!((line[i] >= 'a' && line[i] <= 'z') || (line[i] >= '0' && line[i] <= '9') || line[i] == '-' || line[i] == '.')) {
                fclose(input); return 0;
            }
        }
        strcpy(candidate->domains[candidate->count++], line);
    }
    int valid = !ferror(input);
    fclose(input);
    return valid;
}

static void acknowledge(void) {
    char temporary[MAX_PATH + 16], destination[MAX_PATH + 16];
    snprintf(temporary, sizeof(temporary), "%s.ack.tmp", policy_path);
    snprintf(destination, sizeof(destination), "%s.ack", policy_path);
    if (acknowledged_revision == active.revision && GetFileAttributesA(destination) != INVALID_FILE_ATTRIBUTES) return;
    FILE *output = fopen(temporary, "wb");
    if (!output) return;
    fprintf(output, "%llu %lu %lu\n", active.revision, GetCurrentProcessId(), (unsigned long)active.count);
    int valid = !ferror(output);
    if (fclose(output)) valid = 0;
    if (valid && MoveFileExA(temporary, destination, MOVEFILE_REPLACE_EXISTING | MOVEFILE_WRITE_THROUGH)) acknowledged_revision = active.revision;
}

int runtime_policy_enabled(void) { return policy_path[0] != 0; }
int runtime_policy_general(void) {
    AcquireSRWLockShared(&policy_lock);
    int general = active.general != 0;
    ReleaseSRWLockShared(&policy_lock);
    return general;
}
int runtime_policy_block_quic(const unsigned char *data, unsigned int length) {
    if (!data || length < 1200 || (data[0] & 0xc0) != 0xc0) return 0;
    int version1 = data[1] == 0 && data[2] == 0 && data[3] == 0 && data[4] == 1;
    int version2 = data[1] == 0x6b && data[2] == 0x33 && data[3] == 0x43 && data[4] == 0xcf;
    return (version1 || version2) && runtime_policy_general();
}

int runtime_policy_load(const char *filename) {
    size_t length = strlen(filename);
    if (length < 9 || strcmp(filename + length - 9, ".live.txt")) return -1;
    if (length >= MAX_PATH - 20 || runtime_policy_enabled()) return 0;
    strcpy(policy_path, filename);
    if (!read_policy(&active)) return 0;
    owner_handle = OpenProcess(SYNCHRONIZE, FALSE, active.owner);
    if (!owner_handle) return 0;
    return 1;
}

int runtime_policy_check(const char *host, size_t length) {
    if (!host || !length || length > POLICY_HOST) return 0;
    char normalized[POLICY_HOST + 1];
    for (size_t i = 0; i < length; i++) normalized[i] = (char)tolower((unsigned char)host[i]);
    normalized[length] = 0;
    int matches = 0;
    AcquireSRWLockShared(&policy_lock);
    matches = active.general != 0;
    for (size_t i = 0; i < active.count; i++) {
        size_t domain_length = strlen(active.domains[i]);
        if (length >= domain_length && !memcmp(normalized + length - domain_length, active.domains[i], domain_length) &&
            (length == domain_length || normalized[length - domain_length - 1] == '.')) { matches = 1; break; }
    }
    ReleaseSRWLockShared(&policy_lock);
    return matches;
}

static DWORD WINAPI monitor_policy(LPVOID argument) {
    (void)argument;
    char stop_path[MAX_PATH + 16];
    snprintf(stop_path, sizeof(stop_path), "%s.stop", policy_path);
    while (!InterlockedCompareExchange(&stopping, 0, 0)) {
        if (WaitForSingleObject(owner_handle, 100) == WAIT_OBJECT_0 || GetFileAttributesA(stop_path) != INVALID_FILE_ATTRIBUTES) {
            if (packet_filter) WinDivertShutdown(packet_filter, WINDIVERT_SHUTDOWN_RECV);
            break;
        }
        Policy candidate;
        if (read_policy(&candidate) && candidate.revision > active.revision && candidate.owner == active.owner) {
            AcquireSRWLockExclusive(&policy_lock);
            active = candidate;
            ReleaseSRWLockExclusive(&policy_lock);
            printf("Runtime policy applied: %llu (%lu domains)\n", active.revision, (unsigned long)active.count);
            fflush(stdout);
        }
        // Retry failed publication without rewriting an already acknowledged revision.
        acknowledge();
    }
    return 0;
}

int runtime_policy_start(HANDLE filter) {
    if (!runtime_policy_enabled()) return 1;
    packet_filter = filter;
    acknowledge();
    monitor_thread = CreateThread(NULL, 0, monitor_policy, NULL, 0, NULL);
    return monitor_thread != NULL;
}

void runtime_policy_stop(void) {
    InterlockedExchange(&stopping, 1);
    if (monitor_thread) { WaitForSingleObject(monitor_thread, 2000); CloseHandle(monitor_thread); monitor_thread = NULL; }
    if (owner_handle) { CloseHandle(owner_handle); owner_handle = NULL; }
}
