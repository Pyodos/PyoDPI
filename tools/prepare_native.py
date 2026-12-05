"""Fetch pinned build inputs into the project without changing machine profiles."""
from pathlib import Path
import hashlib
import json
import shutil
import urllib.request
import zipfile

ROOT = Path(__file__).resolve().parents[1]
BUILD = ROOT / ".native-build"
BUILD.mkdir(exist_ok=True)
inputs = {
    "goodbyedpi.zip": "https://codeload.github.com/ValdikSS/GoodbyeDPI/zip/refs/tags/0.2.3rc3",
    "zig.zip": "https://ziglang.org/download/0.13.0/zig-windows-x86_64-0.13.0.zip",
}
EXPECTED = {
    "goodbyedpi.zip": "b2b86c5b204f3034f1eeaba0a5622ce9da3c7d1fce778bdf2562a17d7c367d07",
    "zig.zip": "d859994725ef9402381e557c60bb57497215682e355204d754ee3df75ee3c158",
}
digests = {}
for name, url in inputs.items():
    target = BUILD / name
    if not target.exists():
        print("Downloading " + name, flush=True)
        with urllib.request.urlopen(url, timeout=120) as response, target.with_suffix(".part").open("wb") as output:
            shutil.copyfileobj(response, output)
        target.with_suffix(".part").replace(target)
    digests[name] = hashlib.sha256(target.read_bytes()).hexdigest()
    if digests[name] != EXPECTED[name]:
        raise ValueError("Build input hash mismatch: " + name)
    destination = BUILD / ("source" if name == "goodbyedpi.zip" else "toolchain")
    if not destination.exists():
        with zipfile.ZipFile(target) as archive:
            for entry in archive.infolist():
                resolved = (destination / entry.filename).resolve()
                if not resolved.is_relative_to(destination.resolve()):
                    raise ValueError("Archive path escapes build directory")
            archive.extractall(destination)
header = BUILD / "include" / "windivert.h"
header.parent.mkdir(exist_ok=True)
if not header.exists():
    with urllib.request.urlopen("https://raw.githubusercontent.com/basil00/WinDivert/v2.2.0/include/windivert.h", timeout=30) as response:
        header.write_bytes(response.read())
if hashlib.sha256(header.read_bytes()).hexdigest() != "5017a1768c1592fd664c0c2d3d2d30f81fad4ab98d322b1914c6f0a33fcacdf9":
    raise ValueError("WinDivert header hash mismatch")
(BUILD / "input-sha256.json").write_text(json.dumps(digests, indent=2), encoding="utf-8")
print(json.dumps(digests), flush=True)
