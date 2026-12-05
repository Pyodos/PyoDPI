"""Compile and run the native hot-policy tests without loading a network driver."""
from pathlib import Path
import os
import shutil
import subprocess

ROOT = Path(__file__).resolve().parents[1]
BUILD = ROOT / ".native-build"
environment = os.environ.copy()
environment["ZIG_GLOBAL_CACHE_DIR"] = str(BUILD / "zig-cache")
environment["ZIG_LOCAL_CACHE_DIR"] = str(BUILD / "zig-local-cache")
environment["TEMP"] = environment["TMP"] = str(BUILD / "temp")
destination = ROOT / "validation" / "native"
destination.mkdir(parents=True, exist_ok=True)
zig = BUILD / "toolchain" / "zig-windows-x86_64-0.13.0" / "zig.exe"
native = ROOT / "Support" / "native"
definition = destination / "WinDivert.def"
definition.write_text("LIBRARY WinDivert.dll\nEXPORTS\nWinDivertShutdown\nWinDivertSend\nWinDivertHelperParsePacket\nWinDivertHelperCalcChecksums\n", encoding="ascii")
report = []
for architecture, target in (("x86_64", "x86_64-windows-gnu"), ("x86", "x86-windows-gnu")):
    output = destination / architecture
    output.mkdir(exist_ok=True)
    executable = output / "runtime-policy-test.exe"
    import_library = output / "WinDivert.lib"
    subprocess.run([str(zig), "dlltool", "-m", "i386:x86-64" if architecture == "x86_64" else "i386", "-d", str(definition), "-l", str(import_library)], check=True, env=environment)
    subprocess.run([str(zig), "cc", "-target", target, "-std=gnu99", "-O2", "-I" + str(BUILD / "include"),
                    str(native / "runtime_policy.c"), str(native / "runtime_policy_test.c"), str(native / "general_dns.c"), str(native / "general_dns_test.c"), str(import_library), "-lws2_32", "-lwinhttp", "-o", str(executable)], check=True, env=environment)
    shutil.copyfile(ROOT / "Support" / "lib" / architecture / "WinDivert.dll", output / "WinDivert.dll")
    result = subprocess.run([str(executable), str(output / "test.live.txt")], capture_output=True, text=True, timeout=15, creationflags=0x08000000)
    report.append(architecture + "\n" + result.stdout + result.stderr)
    (destination / "report.txt").write_text("\n".join(report), encoding="utf-8")
    print(architecture + ": exit " + str(result.returncode), flush=True)
    if result.returncode:
        print(result.stdout + result.stderr)
        raise SystemExit(result.returncode)
print("Native policy tests passed for both architectures.")
