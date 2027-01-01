"""Build or test the application."""
from pathlib import Path
import argparse
import subprocess

ROOT = Path(__file__).resolve().parents[1]
EXE = ROOT / "release" / "PyoDPI" / "PyoDPI.exe"
parser = argparse.ArgumentParser()
parser.add_argument("mode", choices=["build", "test", "live"])
args = parser.parse_args()
destination = ROOT / "validation" / ("app" if args.mode != "live" else "live")
destination.mkdir(parents=True, exist_ok=True)
if args.mode == "build":
    subprocess.run(["powershell.exe", "-NoProfile", "-ExecutionPolicy", "Bypass", "-File", str(ROOT / "tools" / "build_exe.ps1")], check=True, creationflags=0x08000000)
else:
    report = destination / "self-test.txt"
    if args.mode == "live":
        command = ["powershell.exe", "-NoProfile", "-ExecutionPolicy", "Bypass", "-File", str(ROOT / "tools" / "run_live_test.ps1"), "-Executable", str(EXE), "-Report", str(report)]
    else:
        command = [str(EXE), "--self-test", str(report)]
    result = subprocess.run(command, timeout=90, creationflags=0x08000000)
    print(report.read_text(encoding="utf-8-sig") if report.exists() else "No report produced")
    raise SystemExit(result.returncode)
