/* Exercises the real policy monitor without opening a packet filter or driver. */
#include <windows.h>
#include <stdio.h>
#include <string.h>
#include <stdlib.h>
#include "runtime_policy.h"

static char policy_path[MAX_PATH];
void test_general_dns(void);
static void check(int passed, const char *description) {
    if (!passed) { fprintf(stderr, "FAIL: %s\n", description); exit(1); }
    printf("PASS: %s\n", description);
}
static void write_scope(unsigned long long revision, DWORD owner, unsigned int scope, const char *domains) {
    char temporary[MAX_PATH + 16];
    snprintf(temporary, sizeof(temporary), "%s.tmp", policy_path);
    FILE *output = fopen(temporary, "wb");
    check(output != NULL, "Policy fixture can be created");
    fprintf(output, "revision=%llu owner=%lu scope=%u\n%s", revision, owner, scope, domains);
    fclose(output);
    check(MoveFileExA(temporary, policy_path, MOVEFILE_REPLACE_EXISTING | MOVEFILE_WRITE_THROUGH), "Policy replacement is atomic");
}
static void write_policy(unsigned long long revision, DWORD owner, const char *domains) { write_scope(revision, owner, 0, domains); }
static unsigned long long acknowledged(void) {
    char path[MAX_PATH + 16]; unsigned long long revision = 0;
    snprintf(path, sizeof(path), "%s.ack", policy_path);
    FILE *input = fopen(path, "rb");
    if (input) { fscanf(input, "%llu", &revision); fclose(input); }
    return revision;
}
static void await_revision(unsigned long long revision) {
    DWORD started = GetTickCount();
    while (acknowledged() != revision && GetTickCount() - started < 3000) Sleep(20);
    check(acknowledged() == revision, "Monitor acknowledges the applied revision without network traffic");
}
static int matches(const char *host) { return runtime_policy_check(host, strlen(host)); }
int main(int argc, char **argv) {
    check(argc == 2 && strlen(argv[1]) < MAX_PATH - 20, "Policy path is valid");
    strcpy(policy_path, argv[1]);
    DWORD owner = GetCurrentProcessId();
    write_policy(1, owner, "discord.com\n");
    check(runtime_policy_load(policy_path) == 1 && runtime_policy_enabled(), "Live policy mode loads explicitly");
    check(runtime_policy_start(NULL), "Monitor starts without a packet filter");
    await_revision(1);
    check(matches("discord.com") && matches("GATEWAY.DISCORD.COM"), "Root and case-insensitive subdomain matching work");
    check(!matches("evildiscord.com") && !matches("discord.com.example") && !matches("roblox.com"), "Domain boundaries exclude unrelated hosts");
    write_policy(2, owner, "discord.com\nroblox.com\nrbxcdn.com\n"); await_revision(2);
    check(matches("discord.com") && matches("auth.roblox.com") && matches("setup.rbxcdn.com"), "Second service attaches while the first stays active");
    write_policy(3, owner, "roblox.com\nrbxcdn.com\n"); await_revision(3);
    check(!matches("discord.com") && matches("auth.roblox.com"), "Stopping Discord removes only Discord rules");
    write_policy(4, owner, "roblox.com\ninvalid host\n"); Sleep(350);
    check(acknowledged() == 3 && matches("roblox.com"), "Malformed replacement preserves the last valid policy");
    write_policy(4, owner + 1, "discord.com\n"); Sleep(350);
    check(acknowledged() == 3 && matches("roblox.com"), "Owner mismatch is rejected");
    write_policy(4, owner, ""); await_revision(4);
    check(!matches("roblox.com") && !matches("discord.com"), "Empty policy disables every service without restarting");
    write_policy(3, owner, "discord.com\n"); Sleep(350);
    check(acknowledged() == 4 && !matches("discord.com"), "Old revisions cannot reactivate a stopped service");
    write_policy(5, owner, "discord.com\n"); await_revision(5);
    check(matches("discord.com") && !matches("roblox.com"), "A stopped service can reconnect in the same process");
    write_scope(6, owner, 1, "discord.com\n"); await_revision(6);
    check(runtime_policy_general() && matches("example.com") && matches("roblox.com"), "General Web includes unlisted and selected hosts");
    unsigned char quic[1200] = { 0xc0, 0, 0, 0, 1 };
    check(runtime_policy_block_quic(quic, sizeof(quic)), "General Web requests TCP fallback for QUIC v1 handshakes");
    quic[1] = 0x6b; quic[2] = 0x33; quic[3] = 0x43; quic[4] = 0xcf;
    check(runtime_policy_block_quic(quic, sizeof(quic)), "General Web also recognizes QUIC v2 handshakes");
    check(!runtime_policy_block_quic(quic, 5), "Short UDP packets are not mistaken for QUIC handshakes");
    quic[0] = 0x40;
    check(!runtime_policy_block_quic(quic, sizeof(quic)), "Established short-header QUIC traffic is not rewritten");
    quic[0] = 0xc0;
    write_scope(7, owner, 2, ""); Sleep(350);
    check(acknowledged() == 6 && runtime_policy_general(), "Invalid scope cannot replace the active policy");
    write_policy(7, owner, "discord.com\n"); await_revision(7);
    check(!runtime_policy_general() && matches("discord.com") && !matches("example.com") && !matches("roblox.com"), "Stopping General Web restores the preserved selected policy");
    check(!runtime_policy_block_quic(quic, sizeof(quic)), "Selected service mode leaves QUIC traffic untouched");
    write_scope(8, owner, 1, ""); await_revision(8);
    check(matches("example.org"), "General Web also works with no selected services");
    write_policy(9, owner, ""); await_revision(9);
    check(!runtime_policy_general() && !matches("example.org"), "Empty selected mode disables broad coverage");
    test_general_dns();
    runtime_policy_stop();
    check(1, "Monitor shuts down cleanly");
    return 0;
}
