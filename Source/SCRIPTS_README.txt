PyoDPI script package - User guide
==================================

This package helps with Discord access problems on Windows using GoodbyeDPI,
WinDivert and a hosts block managed by the app. It is not a VPN.

0) PyoDPI.exe
   - The application version; it runs on its own with Start, Console and
     Settings tabs.
   - The .cmd files below are the older script version that does the same job.

1) discord_smart.cmd
   - Run this for normal use.
   - On first use it tests 12 strategies against the Discord API, updater and CDN.
   - Later runs re-verify the saved strategy before starting.
   - The minimize button hides the terminal to the tray; the bypass keeps running.
   - Right-click the tray icon: Open terminal / Close terminal.
   - Double-clicking the icon opens the terminal again.
   - "Close terminal" cleans up GoodbyeDPI and closes the terminal.
   - If the icon is missing, check the hidden icons arrow next to the clock.

2) discord_recalibrate.cmd
   - Run it when the connection breaks or your ISP/network conditions change.
   - It repeats the API, updater and CDN tests and picks the most stable strategy.

3) DiscorDPI_Uninstall.cmd
   - Closes only the GoodbyeDPI process running from this package's path.
   - Removes only this package's marked hosts block.
   - Does not touch other GoodbyeDPI/WinDivert installs or your own hosts lines.
   - Deletes the package's files; if the folder holds foreign files, the
     folder is kept.

4) WinDivert_Clear.bat (next to PyoDPI.exe)
   - Shows the WinDivert driver loaded in the kernel and its service entry.
   - Cleans up a stuck GoodbyeDPI process and WinDivert entry of this package.
   - If a WinDivert of another program is found, it shows its path and stops it
     only after a "Y" answer. If the driver is still loaded, restart Windows.
   - "Close driver" in PyoDPI.exe only stops the driver; use this file to
     delete its entry.

Security notes
--------------
- The scripts ask for administrator rights because the Windows hosts file and
  the WinDivert driver require them.
- On an antivirus warning, compare the file hashes with
  lib\docs\BINARY_SOURCES.txt before turning protection off.
- The official sources and SHA-256 values of the binaries are in that file.
- Problem details are written to lib\discord_log.txt.

System compatibility
--------------------
- The official target is Windows 10 and Windows 11 x64. x86 files are also
  included. Windows on ARM is not supported.
- The package can be moved to another folder. Paths with spaces, dots and
  different user names are supported.
- If the Windows TEMP/TMP path is invalid or not writable, the app uses the
  package's lib\runtime folder instead.
- If a WinDivert service of another app is found, the app neither deletes nor
  force-stops it. Close the conflicting network/DPI tool or restart Windows.
- At startup the SHA-256 values of the required binaries are checked. The app
  does not start with missing, modified or partly quarantined files.

Sharing with friends
--------------------
- Do not zip the working folder by hand. It may hold local logs and this PC's
  calibration.
- To build a clean distribution archive, run this in the Source folder:

  powershell -NoProfile -ExecutionPolicy Bypass -File .\tools\prepare_release.ps1

- The file to share is release\Discord_Smart_Bypass_Windows.zip.
- SHA256SUMS.txt inside the zip lists the package files for integrity checks.
