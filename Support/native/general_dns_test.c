/* Driver-free DNS classification and IPv4/IPv6 response construction tests. */
#include <winsock2.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include "general_dns.h"

static void verify(int result, const char *message) {
    if (!result) { fprintf(stderr, "FAIL: %s\n", message); exit(1); }
    printf("PASS: %s\n", message);
}
static UINT query(unsigned char *buffer, const char *name) {
    memset(buffer, 0, 512); buffer[0] = 0x12; buffer[1] = 0x34; buffer[2] = 1; buffer[5] = 1;
    UINT offset = 12;
    const char *label = name;
    while (*label) {
        const char *end = strchr(label, '.'); size_t length = end ? (size_t)(end - label) : strlen(label);
        buffer[offset++] = (unsigned char)length; memcpy(buffer + offset, label, length); offset += (UINT)length;
        if (!end) break;
        label = end + 1;
    }
    buffer[offset++] = 0; buffer[offset++] = 0; buffer[offset++] = 1; buffer[offset++] = 0; buffer[offset++] = 1;
    return offset;
}
void test_general_dns(void) {
    unsigned char dns[512], answer[512], packet[1024];
    UINT dns_length = query(dns, "example.com");
    verify(general_dns_public_query(dns, dns_length), "Public DNS queries are eligible for HTTPS resolution");
    dns[dns_length - 3] = 28;
    verify(general_dns_public_query(dns, dns_length), "AAAA queries use the same secure DNS path");
    dns[dns_length - 3] = 65;
    verify(general_dns_public_query(dns, dns_length), "HTTPS record queries use the same secure DNS path");
    const char *local[] = { "printer", "printer.local", "router.lan", "server.internal", "host.home", "localhost", "1.0.0.127.in-addr.arpa", "test.home.arpa" };
    for (size_t i = 0; i < sizeof(local) / sizeof(local[0]); i++) {
        UINT length = query(dns, local[i]); verify(!general_dns_public_query(dns, length), "Local and reverse DNS stays on the original resolver");
    }
    dns_length = query(dns, "example.com");
    verify(!general_dns_public_query(dns, 12), "Truncated questions are rejected");
    dns[12] = 0xc0; verify(!general_dns_public_query(dns, dns_length), "Compressed question pointers are passed through safely");
    dns_length = query(dns, "example.com"); dns[5] = 2;
    verify(!general_dns_public_query(dns, dns_length), "Multiple-question DNS messages are not rewritten");
    dns_length = query(dns, "example.com"); dns[2] |= 0x80;
    verify(!general_dns_public_query(dns, dns_length), "Existing DNS responses are not treated as outbound questions");
    dns_length = query(dns, "example.com");
    memcpy(answer, dns, dns_length); answer[0] = answer[1] = 0; answer[2] |= 0x80; answer[3] = 0x80; answer[7] = 1;
    unsigned char record[] = { 0xc0, 0x0c, 0, 1, 0, 1, 0, 0, 0, 60, 0, 4, 1, 2, 3, 4 };
    memcpy(answer + dns_length, record, sizeof(record));
    UINT answer_length = dns_length + sizeof(record);
    for (int ipv6 = 0; ipv6 <= 1; ipv6++) {
        memset(packet, 0, sizeof(packet));
        UINT header = ipv6 ? 40 : 20;
        if (ipv6) {
            PWINDIVERT_IPV6HDR ip = (PWINDIVERT_IPV6HDR)packet; ip->Version = 6; ip->NextHdr = IPPROTO_UDP; ip->HopLimit = 64;
            ip->Length = htons((UINT16)(8 + dns_length)); ip->SrcAddr[0] = htonl(0x20010db8); ip->SrcAddr[3] = htonl(2);
            ip->DstAddr[0] = htonl(0x20010db8); ip->DstAddr[3] = htonl(0x53);
        }
        else {
            PWINDIVERT_IPHDR ip = (PWINDIVERT_IPHDR)packet; ip->Version = 4; ip->HdrLength = 5; ip->Protocol = IPPROTO_UDP; ip->TTL = 64;
            ip->Length = htons((UINT16)(28 + dns_length)); ip->SrcAddr = htonl(0x0a000002); ip->DstAddr = htonl(0xc0000235);
        }
        PWINDIVERT_UDPHDR udp = (PWINDIVERT_UDPHDR)(packet + header);
        udp->SrcPort = htons(40000); udp->DstPort = htons(53); udp->Length = htons((UINT16)(dns_length + 8));
        memcpy(packet + header + 8, dns, dns_length);
        WINDIVERT_ADDRESS address = {0}; address.Outbound = 1; address.IPv6 = ipv6;
        unsigned char original[1024]; memcpy(original, packet, sizeof(packet));
        int length = general_dns_response(packet, header + 8 + dns_length, sizeof(packet), answer, answer_length, &address);
        verify(length == (int)(header + 8 + answer_length) && !address.Outbound, "DNS response has the correct packet length and inbound direction");
        verify(udp->SrcPort == htons(53) && udp->DstPort == htons(40000) && udp->Length == htons((UINT16)(answer_length + 8)), "DNS response swaps ports and fixes UDP length");
        verify(packet[header + 8] == 0x12 && packet[header + 9] == 0x34, "DNS response preserves the client's transaction identifier");
        if (ipv6) {
            PWINDIVERT_IPV6HDR ip = (PWINDIVERT_IPV6HDR)packet;
            verify(ip->DstAddr[3] == htonl(2) && ip->SrcAddr[3] == htonl(0x53) && ip->Length == htons((UINT16)(8 + answer_length)), "IPv6 response swaps addresses and fixes payload length");
        }
        else {
            PWINDIVERT_IPHDR ip = (PWINDIVERT_IPHDR)packet;
            verify(ip->DstAddr == htonl(0x0a000002) && ip->SrcAddr == htonl(0xc0000235) && ip->Length == htons((UINT16)length), "IPv4 response swaps addresses and fixes packet length");
        }
        memcpy(packet, original, sizeof(packet));
        verify(!general_dns_response(packet, header + 8 + dns_length, header + 8, answer, answer_length, &address), "Oversized DNS responses cannot overrun the packet buffer");
        verify(!general_dns_response(packet, header + 8 + dns_length, sizeof(packet), dns, dns_length, &address), "A DNS question cannot be injected as a DNS answer");
    }
}
