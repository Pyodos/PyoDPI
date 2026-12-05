# PyoDPI

A small Windows app that helps Discord, Roblox and general web traffic get past DPI (deep packet inspection) blocking. It runs one shared [GoodbyeDPI](https://github.com/ValdikSS/GoodbyeDPI) packet engine on top of the [WinDivert](https://github.com/basil00/WinDivert) driver and lets you switch each service on or off with one click.

It is not a VPN: your traffic is not routed through another server, only the packets the engine targets are adjusted locally.

> The app interface is in Turkish.

![Start tab](validation/app/board-start-dark.png)

## Features

- **Start:** one row per service (Discord, Roblox, General Web) with a live status dot and a single Start/Stop button.
- **Console:** live output for each service, with pause and clear.
- **Settings:** start with Windows, open without a UAC prompt, dark/light theme, and the live WinDivert driver state with a "close driver" button.
- **Shared engine:** all services use one hidden packet worker; starting or stopping a service changes its rules without restarting the worker.
- **General Web:** optional mode that covers HTTP/HTTPS sites beyond the Discord/Roblox domain lists, with a DNS-over-HTTPS bridge for public DNS lookups.
- **Tray app:** minimizing hides the window to the system tray. Closing asks whether to exit or keep running in the tray; exiting first stops the engine and WinDivert and shows the driver going from loaded (green) to closed (red).
- **Stuck driver cleanup:** `WinDivert_Temizle.bat` shows the live WinDivert state and stops and unregisters a stuck driver. Drivers of other programs are only touched after you confirm.

| Console | Settings | Close prompt |
|---|---|---|
| ![Console tab](validation/app/board-console-dark.png) | ![Settings tab](validation/app/board-settings-dark.png) | ![Close prompt](validation/app/close-prompt.png) |

## Requirements

- Windows 10 or 11, 64-bit or 32-bit (Windows on ARM is not supported by the WinDivert driver).
- .NET Framework 4.8 (included in current Windows 10/11).
- Administrator rights on first start.

## Usage

1. Run `DiscordDPI.exe` and accept the administrator prompt. On the first elevated start the app copies itself to `C:\Program Files\DiscordDPI` and runs from there. Starting the original EXE again later updates that copy.
2. Discord support starts automatically. Use **Start** to switch Discord, Roblox or General Web on and off. Open the Discord or Roblox client separately as usual.
3. In **Settings** you can turn on **Bilgisayar ile başlat** (start with Windows) and **UAC sorusu olmadan aç** (open without the UAC prompt via a scheduled task).
4. To quit, press the window's close button and choose **Uygulamayı kapat**, or use **Exit** in the tray menu.

If a WinDivert driver ever stays loaded, run `WinDivert_Temizle.bat`. It asks for administrator rights, shows the state before and after, and only removes this app's driver registration unless you confirm another one.

Data and per-service logs are stored in `%LOCALAPPDATA%\DiscordDPI\data`.

### Limits

- A "ready" state means the rules are active and the HTTPS endpoints were reachable. Discord voice and joining Roblox game servers should be tested in those apps; UDP game traffic is not tunneled.
- General Web cannot guarantee every site opens.
- Do not run the app alongside another GoodbyeDPI or WinDivert based tool; it refuses to start while one is running.
- Some antivirus products flag WinDivert/GoodbyeDPI tools. The bundled drivers are the unmodified, signed WinDivert 2.2.0 files.

## Repository layout

| Path | Contents |
|---|---|
| `DiscordDPI.exe` | Built app (self-contained; carries its engine payload). |
| `WinDivert_Temizle.bat` | Self-contained WinDivert cleanup script. |
| `Support/app/` | C# WinForms source of the app. |
| `Support/native/` | C source of the GoodbyeDPI runtime-policy and DNS bridge extension. |
| `Support/lib/` | Engine payload: patched `goodbyedpi-live.exe`, WinDivert files and scripts. |
| `Support/tools/` | Build and release scripts. |
| `tools/` | Engine build, verification and test scripts. |
| `lib/`, `*.cmd` | Older script-only version (terminal + tray), kept for reference. |
| `validation/` | Self-test reports and UI preview images. |

More technical detail is in [`Support/SHARED_ENGINE.md`](Support/SHARED_ENGINE.md).

## Building from source

The app targets .NET Framework 4 and is compiled with the `csc.exe` that ships with Windows; no Visual Studio is needed.

```powershell
# Build DiscordDPI.exe
powershell -NoProfile -ExecutionPolicy Bypass -File Support/tools/build_exe.ps1

# Run the self-tests (writes validation/app/self-test.txt and UI previews)
python tools/verify_app.py test
```

The native engine (`goodbyedpi-live.exe`) is rebuilt with `python tools/build_shared_engine.py`, which expects Zig 0.13.0 under `.native-build/toolchain/zig-windows-x86_64-0.13.0/`. Its policy tests run with `python tools/test_runtime_policy.py`.

## License

PyoDPI is licensed under the [GNU General Public License v3.0](LICENSE).

Third-party components keep their own licenses:

- **GoodbyeDPI** v0.2.3rc3 by ValdikSS, Apache License 2.0. The patched engine and its local changes are described in [`Support/lib/NOTICE-shared-engine.txt`](Support/lib/NOTICE-shared-engine.txt); the full license is in [`Support/lib/LICENSE-GoodbyeDPI.txt`](Support/lib/LICENSE-GoodbyeDPI.txt).
- **WinDivert** v2.2.0 by basil00, dual licensed LGPL-3.0 / GPL-2.0. The driver and DLL files are distributed unmodified. Source and license: <https://github.com/basil00/WinDivert/tree/v2.2.0>.

## Disclaimer

This tool is provided as is, without warranty. Use it only where doing so is legal, and follow the terms of the services you connect to.
