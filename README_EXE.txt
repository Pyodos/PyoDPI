PyoDPI - Discord, Roblox and General Web DPI helper
===================================================

Files
- PyoDPI.exe            The application (English and Turkish interface).
- engine\               The packet engine and the signed WinDivert driver.
                        Keep this folder next to PyoDPI.exe.
- WinDivert_Clear.bat   Stops and unregisters a stuck WinDivert driver.
- Source\               Source code, engine files, build tools and license
                        (only in the GitHub repository, not needed to run).

Requirements: Windows 10/11 (64-bit or 32-bit, not ARM), .NET Framework 4.8,
administrator rights on first start.

0. Extract the whole ZIP to a folder first. PyoDPI.exe does not start from
   inside the ZIP preview, because it needs the engine folder.

1. Open PyoDPI.exe and accept the administrator prompt. On the first
   elevated start the app copies itself to C:\Program Files\PyoDPI and runs
   from there. Starting this EXE again later updates that copy.

2. Start tab: switch Discord, Roblox and General Web on or off with one click.
   Discord starts automatically. Open the Discord or Roblox client separately.
   General Web covers HTTP/HTTPS sites beyond the Discord/Roblox lists; while it
   runs, Discord and Roblox are included in it.

3. Console tab: live output of each service, with pause and clear.

4. Settings tab:
   - "Start with Windows": start in the tray when Windows signs in.
   - "Open without the UAC prompt": later starts skip the administrator prompt.
   - "Dark theme": dark or light appearance.
   - "Dil / Language": English or Turkish (applies after a restart).
   - "WinDivert driver": live driver state and "Close driver" (stops the
     driver; services can be started again afterwards).

5. Minimize hides the window to the tray. The close button asks:
   "Close app" stops the engine and WinDivert, shows the driver turning
   from green to red, then exits; "Minimize to tray" keeps it running.

6. If a WinDivert driver stays loaded, run WinDivert_Clear.bat. It asks for
   administrator rights, shows the state before and after, and only touches a
   driver of another program after you answer "Y".

7. A ready state means the rules are active and HTTPS endpoints were reachable.
   Test Discord voice and Roblox game joining in those apps. Not every site is
   guaranteed to open in General Web. Do not run another GoodbyeDPI/WinDivert
   tool at the same time.

8. If a service shows a warning, the app tries its other settings by itself
   (about a minute) and keeps the one that works on your network. "Check"
   starts a new search. The card and the Console tab name the reason of an
   error, for example a driver blocked by a security program.

9. Antivirus: the app and its engine are not code-signed, so an antivirus can
   report them by mistake. Compare your download with the SHA-256 values on the
   release page. If they differ, do not run the file.

10. Data and per-service logs: %LOCALAPPDATA%\PyoDPI\data
   To remove: turn off the two settings, choose "Close app", then delete
   C:\Program Files\PyoDPI and this EXE.

Building from source: see the GitHub page below.
License: GPL-3.0 (Source\LICENSE). Third-party notices: Source\lib.
https://github.com/Pyodos/PyoDPI
