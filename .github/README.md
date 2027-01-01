# PyoDPI

A small Windows app that helps Discord, Roblox and general web traffic get past DPI (deep packet inspection) blocking. It runs one shared [GoodbyeDPI](https://github.com/ValdikSS/GoodbyeDPI) packet engine on top of the [WinDivert](https://github.com/basil00/WinDivert) driver and lets you switch each service on or off with one click.

It is not a VPN: your traffic is not routed through another server, only the packets the engine targets are adjusted locally.

![Start tab](/Source/validation/app/board-start-dark.png)

## Download

Get **PyoDPI_Windows.zip** from the [latest release](https://github.com/Pyodos/PyoDPI/releases/latest), extract the whole ZIP to a folder and run `PyoDPI.exe` from there.

| File | Purpose |
|---|---|
| `PyoDPI.exe` | The app (English and Turkish interface). |
| `engine/` | The packet engine and the signed WinDivert driver. Keep it next to `PyoDPI.exe`. |
| `WinDivert_Clear.bat` | Stops and removes a WinDivert driver that stays stuck. |
| `README_EXE.txt` | User guide. |

## Features

- **Start:** one row per service (Discord, Roblox, General Web) with a live status dot and a single Start/Stop button.
- **Console:** live output for each service, with pause and clear.
- **Settings:** start with Windows, open without a UAC prompt, dark/light theme, English/Turkish language, and the live WinDivert driver state with a "Close driver" button.
- **Shared engine:** all services use one hidden packet worker; starting or stopping a service changes its rules without restarting the worker.
- **Finds a working setting:** when Discord or Roblox stays unreachable although the internet works, the app tries eight engine settings one after another and saves the one that works on your network.
- **Readable errors:** a service card names the reason (blocked driver, missing file, another program using WinDivert, no internet) instead of only "see the log".
- **General Web:** optional mode that covers HTTP/HTTPS sites beyond the Discord/Roblox domain lists, with a DNS-over-HTTPS bridge for public DNS lookups.
- **Tray app:** minimizing hides the window to the system tray. Closing asks whether to exit or keep running in the tray; exiting first stops the engine and WinDivert and shows the driver going from loaded (green) to closed (red).
- **Stuck driver cleanup:** `WinDivert_Clear.bat` shows the live WinDivert state and stops and unregisters a stuck driver. Drivers of other programs are only touched after you confirm.

| Console | Settings | Close prompt |
|---|---|---|
| ![Console tab](/Source/validation/app/board-console-dark.png) | ![Settings tab](/Source/validation/app/board-settings-dark.png) | ![Close prompt](/Source/validation/app/close-prompt.png) |

## Requirements

- Windows 10 or 11, 64-bit or 32-bit (Windows on ARM is not supported by the WinDivert driver).
- .NET Framework 4.8 (included in current Windows 10/11).
- Administrator rights on first start.

## Usage

1. Run `PyoDPI.exe` and accept the administrator prompt. On the first elevated start the app copies itself to `C:\Program Files\PyoDPI` and runs from there. Starting the downloaded EXE again later updates that copy.
2. Discord support starts automatically. Use **Start** to switch Discord, Roblox or General Web on and off. Open the Discord or Roblox client separately as usual.
3. In **Settings** you can turn on **Start with Windows** and **Open without the UAC prompt** (uses a scheduled task), and pick the language under **Dil / Language**.
4. To quit, press the window's close button and choose **Close app**, or use **Exit** in the tray menu.

If a WinDivert driver ever stays loaded, run `WinDivert_Clear.bat`. It asks for administrator rights, shows the state before and after, and only removes this app's driver registration unless you confirm another one.

Data and per-service logs are stored in `%LOCALAPPDATA%\PyoDPI\data`.

### Limits

- A "ready" state means the rules are active and the HTTPS endpoints were reachable. Test Discord voice and joining Roblox game servers in those apps; UDP game traffic is not tunneled.
- General Web cannot guarantee every site opens.
- Do not run the app alongside another GoodbyeDPI or WinDivert based tool; it refuses to start while one is running.

### Antivirus warnings

Windows Defender reported version 1.1.1 as `Trojan:Win32/Wacatac.B!ml`. The `!ml` suffix marks a machine-learning guess, not a match with known malware. Up to 1.1.1 the EXE carried its engine and driver packed inside itself and unpacked them on start, which is also how malware droppers work. Since 1.2.0 the engine files sit openly in the `engine` folder, the EXE only contains their SHA-256 values, and the unused PowerShell engine is gone.

The app is still not code-signed and it does load a network driver, so a warning remains possible. Before you trust a file:

- Download it only from the [releases page](https://github.com/Pyodos/PyoDPI/releases) and compare its SHA-256 value with the one listed there.
- The WinDivert driver files are the unmodified, signed 2.2.0 files; the engine can be rebuilt from `Source`.
- Report a wrong detection to Microsoft at <https://www.microsoft.com/wdsi/filesubmission>.

## Repository layout

| Path | Contents |
|---|---|
| `README_EXE.txt` | User guide. |
| `WinDivert_Clear.bat` | Self-contained WinDivert cleanup script. |
| `Source/app/` | C# WinForms source of the app. |
| `Source/native/` | C source of the GoodbyeDPI runtime-policy and DNS bridge extension. |
| `Source/lib/` | Engine files: patched `goodbyedpi-live.exe`, WinDivert files and their pinned hashes (`engine_hashes.json`). |
| `Source/tools/` | Build, release, verification and test scripts. |
| `Source/validation/` | Self-test reports and UI preview images. |

Technical notes, the full build and test command list and the release steps are in [`Source/SHARED_ENGINE.txt`](/Source/SHARED_ENGINE.txt).

## Building from source

The app targets .NET Framework 4 and is compiled with the `csc.exe` that ships with Windows; no Visual Studio is needed. From the `Source` folder:

```powershell
# Build the package folder (Source\release\PyoDPI)
powershell -NoProfile -ExecutionPolicy Bypass -File tools\build_exe.ps1

# Run the self-tests (writes validation\app\self-test.txt and UI previews)
python tools\verify_app.py test
```

## License

PyoDPI is licensed under the [GNU General Public License v3.0](/Source/LICENSE).

Third-party components keep their own licenses:

- **GoodbyeDPI** v0.2.3rc3 by ValdikSS, Apache License 2.0. The patched engine and its local changes are described in [`Source/lib/NOTICE-shared-engine.txt`](/Source/lib/NOTICE-shared-engine.txt); the full license is in [`Source/lib/LICENSE-GoodbyeDPI.txt`](/Source/lib/LICENSE-GoodbyeDPI.txt).
- **WinDivert** v2.2.0 by basil00, dual licensed LGPL-3.0 / GPL-2.0. The driver and DLL files are distributed unmodified. Source and license: <https://github.com/basil00/WinDivert/tree/v2.2.0>.

## Disclaimer

This tool is provided as is, without warranty. Use it only where doing so is legal, and follow the terms of the services you connect to.
