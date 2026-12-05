PyoDPI - developer notes
========================

PyoDPI is a small Windows app that helps Discord, Roblox and general web
traffic get past DPI (deep packet inspection) blocking. It runs one shared
GoodbyeDPI packet engine on top of the WinDivert driver and lets you switch
each service on or off with one click. It is not a VPN: traffic is not routed
through another server, only the packets the engine targets are adjusted
locally. The interface is available in English and Turkish.

How to use the app: see README_EXE.txt next to PyoDPI.exe.
UI previews: validation\app\*.png

Repository layout
-----------------
  PyoDPI.exe            Built app (self-contained; carries its engine payload).
  README_EXE.txt        User guide.
  WinDivert_Clear.bat   Self-contained WinDivert cleanup script.
  Source\app\           C# WinForms source of the app.
  Source\native\        C source of the GoodbyeDPI runtime-policy and DNS
                        bridge extension.
  Source\lib\           Engine payload: patched goodbyedpi-live.exe, WinDivert
                        files and the older script version's PowerShell files.
  Source\lib\docs\      Script version docs and binary sources/hashes.
  Source\*.cmd          Older script-only version (terminal + tray).
  Source\tools\         Build, release, verification and test scripts.
  Source\validation\    Self-test reports and UI preview images.
  SHARED_ENGINE.txt     Technical notes on the shared engine.

Building from source
--------------------
The app targets .NET Framework 4 and is compiled with the csc.exe that ships
with Windows; no Visual Studio is needed. Run from the Source folder:

  # Build PyoDPI.exe (written next to the Source folder)
  powershell -NoProfile -ExecutionPolicy Bypass -File tools\build_exe.ps1

  # Run the self-tests (writes validation\app\self-test.txt and UI previews)
  python tools\verify_app.py test

  # Build the release zip (release\PyoDPI_Windows.zip)
  powershell -NoProfile -ExecutionPolicy Bypass -File tools\prepare_exe_release.ps1

The native engine (goodbyedpi-live.exe) is rebuilt with
python tools\build_shared_engine.py, which expects Zig 0.13.0 under
.native-build\toolchain\zig-windows-x86_64-0.13.0\. Its policy tests run with
python tools\test_runtime_policy.py.

Limits
------
- A "ready" state means the rules are active and the HTTPS endpoints were
  reachable. Test Discord voice and joining Roblox game servers in those
  apps; UDP game traffic is not tunneled.
- General Web cannot guarantee every site opens.
- Do not run the app alongside another GoodbyeDPI or WinDivert based tool; it
  refuses to start while one is running.
- Some antivirus products flag WinDivert/GoodbyeDPI tools. The bundled drivers
  are the unmodified, signed WinDivert 2.2.0 files.

License
-------
PyoDPI is licensed under the GNU General Public License v3.0 (LICENSE).

Third-party components keep their own licenses:
- GoodbyeDPI v0.2.3rc3 by ValdikSS, Apache License 2.0. The patched engine and
  its local changes are described in lib\NOTICE-shared-engine.txt; the full
  license is in lib\LICENSE-GoodbyeDPI.txt.
- WinDivert v2.2.0 by basil00, dual licensed LGPL-3.0 / GPL-2.0. The driver
  and DLL files are distributed unmodified. Source and license:
  https://github.com/basil00/WinDivert/tree/v2.2.0

Disclaimer
----------
This tool is provided as is, without warranty. Use it only where doing so is
legal, and follow the terms of the services you connect to.
