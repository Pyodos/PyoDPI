"""Build the pinned GoodbyeDPI engine with an acknowledged runtime domain policy."""
from pathlib import Path
import hashlib
import json
import os
import re
import shutil
import subprocess

ROOT = Path(__file__).resolve().parents[1]
BUILD = ROOT / ".native-build"
UPSTREAM = BUILD / "source" / "GoodbyeDPI-0.2.3rc3"
SOURCE = BUILD / "patched"
SOURCE.mkdir(exist_ok=True)
shutil.copytree(UPSTREAM / "src", SOURCE, dirs_exist_ok=True)
for name in ("runtime_policy.c", "runtime_policy.h", "general_dns.c", "general_dns.h", "version.rc"):
    shutil.copyfile(ROOT / "native" / name, SOURCE / name)

def replace_once(path, before, after):
    text = path.read_text(encoding="utf-8")
    if text.count(before) != 1:
        raise ValueError("Unexpected upstream source: " + before)
    path.write_text(text.replace(before, after), encoding="utf-8")

blacklist = SOURCE / "blackwhitelist.c"
replace_once(blacklist, '#include "goodbyedpi.h"', '#include "goodbyedpi.h"\n#include "runtime_policy.h"')
replace_once(blacklist, 'int blackwhitelist_load_list(const char *filename) {',
             'int blackwhitelist_load_list(const char *filename) {\n    int live = runtime_policy_load(filename);\n    if (live >= 0) return live;')
replace_once(blacklist, 'int blackwhitelist_check_hostname(const char *host_addr, size_t host_len) {',
             'int blackwhitelist_check_hostname(const char *host_addr, size_t host_len) {\n    if (runtime_policy_enabled()) return runtime_policy_check(host_addr, host_len);')
main = SOURCE / "goodbyedpi.c"
replace_once(main, '#include "blackwhitelist.h"', '#include "blackwhitelist.h"\n#include "runtime_policy.h"\n#include "general_dns.h"')
replace_once(main, '#define GOODBYEDPI_VERSION "v0.2.3rc3"', '#define GOODBYEDPI_VERSION "v0.2.3rc3-live3"')
# Upstream keeps a console window open for 20 seconds after an error; here that only delays the report to the app.
replace_once(main, '#define die() do { sleep(20); exit(EXIT_FAILURE); } while (0)', '#define die() exit(EXIT_FAILURE)')
# ERROR_NO_DATA is the normal end of a requested shutdown.
replace_once(main, '                printf("Error receiving packet!\\n");', '                if (GetLastError() != ERROR_NO_DATA) printf("Error receiving packet: %lu\\n", GetLastError());')
replace_once(main, 'and udp.Payload[0] >= 0xC0 and udp.Payload32[1b] == 0x01', 'and udp.Payload[0] >= 0xC0 and (udp.Payload32[1b] == 0x01 or udp.Payload32[1b] == 0x6b3343cf)')
replace_once(main, '    finalize_filter_strings();', '''    if (runtime_policy_enabled()) {
        add_filter_str(IPPROTO_UDP, 53);
        char *general_filter = malloc(strlen(filter_string) + strlen(FILTER_PASSIVE_BLOCK_QUIC) + 8);
        if (!general_filter) return 1;
        sprintf(general_filter, "%s or (%s)", filter_string, FILTER_PASSIVE_BLOCK_QUIC);
        free(filter_string); filter_string = general_filter;
    }
    finalize_filter_strings();''')
replace_once(main, '    printf("Filter activated, GoodbyeDPI is now running!\\n");',
             '    if (runtime_policy_enabled() && !general_dns_start(w_filter)) { deinit_all(); return 1; }\n    if (!runtime_policy_start(w_filter)) { general_dns_stop(); deinit_all(); return 1; }\n    printf("Filter activated, GoodbyeDPI is now running!\\n");\n    fflush(stdout);')
replace_once(main, '            debug("packet_type: %d, packet_v4: %d, packet_v6: %d\\n", packet_type, packet_v4, packet_v6);', '''            if (addr.Outbound && ppUdpHdr && ppUdpHdr->DstPort == htons(443) && runtime_policy_block_quic(packet_data, packet_dataLen)) continue;
            if (addr.Outbound && ppUdpHdr && ppUdpHdr->DstPort == htons(53) && runtime_policy_general() &&
                general_dns_public_query(packet_data, packet_dataLen)) {
                if (!general_dns_submit(packet, packetLen, &addr)) {
                    static DWORD last_drop_report;
                    if (GetTickCount() - last_drop_report > 5000) { last_drop_report = GetTickCount(); puts("General DNS queue is full; requests are being dropped."); fflush(stdout); }
                }
                continue;
            }
            debug("packet_type: %d, packet_v4: %d, packet_v6: %d\\n", packet_type, packet_v4, packet_v6);''')
text = main.read_text(encoding="utf-8")
last = text.rfind("\n}")
text = text[:last] + '\n    runtime_policy_stop();\n    if (runtime_policy_enabled()) general_dns_stop();\n    deinit_all();\n    return 0;' + text[last:]
main.write_text(text, encoding="utf-8")

functions = sorted(set(re.findall(r"\b(WinDivert\w+)\s*\(", "\n".join(p.read_text(encoding="utf-8") for p in SOURCE.glob("*.c")))))
definition = BUILD / "WinDivert.def"
definition.write_text("LIBRARY WinDivert.dll\nEXPORTS\n" + "\n".join(functions) + "\n", encoding="ascii")
zig = BUILD / "toolchain" / "zig-windows-x86_64-0.13.0" / "zig.exe"
environment = os.environ.copy()
environment["ZIG_GLOBAL_CACHE_DIR"] = str(BUILD / "zig-cache")
environment["ZIG_LOCAL_CACHE_DIR"] = str(BUILD / "zig-local-cache")
temporary = BUILD / "temp"
temporary.mkdir(exist_ok=True)
environment["TEMP"] = environment["TMP"] = str(temporary)
hashes_file = ROOT / "lib" / "engine_hashes.json"
manifest = json.loads(hashes_file.read_text(encoding="ascii"))
for architecture, target in (("x86_64", "x86_64-windows-gnu"), ("x86", "x86-windows-gnu")):
    output = ROOT / "lib" / architecture / "goodbyedpi-live.exe"
    import_library = BUILD / ("WinDivert-" + architecture + ".lib")
    subprocess.run([str(zig), "dlltool", "-m", "i386:x86-64" if architecture == "x86_64" else "i386", "-d", str(definition), "-l", str(import_library)], check=True, env=environment)
    command = [str(zig), "cc", "-target", target, "-std=gnu99", "-O2",
               "-I" + str(BUILD / "include"), "-I" + str(SOURCE), *map(str, SOURCE.glob("*.c")),
               *map(str, (SOURCE / "utils").glob("*.c")), str(SOURCE / "version.rc"), str(import_library), "-lws2_32", "-lwinhttp", "-o", str(output)]
    print("Building " + architecture, flush=True)
    subprocess.run(command, check=True, env=environment)
    manifest[architecture + "/goodbyedpi-live.exe"] = hashlib.sha256(output.read_bytes()).hexdigest().upper()
native = ROOT / "native"
shutil.copyfile(UPSTREAM / "LICENSE", native / "LICENSE-GoodbyeDPI.txt")
shutil.copyfile(UPSTREAM / "LICENSE", ROOT / "lib" / "LICENSE-GoodbyeDPI.txt")
hashes_file.write_text(json.dumps(manifest, indent=2) + "\n", encoding="ascii")
print(json.dumps(manifest), flush=True)
