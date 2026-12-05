Discord + Roblox + General Web DPI
=================================

1. Open DiscordDPI.exe and accept the Windows administrator prompt.
   Discord connection support starts automatically. Enable Roblox from its card.
   Start/Stop manages bypass rules; open the Discord/Roblox client separately.
   On the first elevated start the application copies itself to
   C:\Program Files\DiscordDPI and runs from there. Starting the original EXE later
   updates that copy. "UAC sorusu olmadan aç" in the settings row lets later starts skip
   the administrator prompt; "UAC sorusunu geri getir" turns it off again.
   Re-enable "Bilgisayar ile başlat" once so startup uses the installed copy.

2. Each service has a card with its current state and Start or Stop action.
   Use the detail tabs for connection checks and live output. Use the Dark Theme
   checkbox to switch the board appearance. No CMD window opens.

   General Web is an optional third service. Start it to apply web connection support
   beyond the Discord/Roblox domain lists. It includes both named services, so
   their individual controls show general coverage while it is active. Stop
   General Web to restore the preserved individual selections in the same worker.

3. Both services share one packet engine. Starting or stopping a service changes
   its domain rules inside that running process. The other service remains enabled.
   The application waits for the engine to acknowledge each rule change.
   Stopping all three sessions leaves the engine running with an empty policy.

4. A ready state means the rules are active and HTTPS endpoints were reachable.
   Test Discord voice and Roblox game joining separately in those applications.
   This build does not add UDP tunneling or transform Roblox game packets.
   A failed web check leaves the bypass enabled and displays a warning in the tab.
   General Web also checks its HTTPS DNS bridge. Public UDP DNS is handled inside
   the engine; adapter DNS settings are not changed. Standard local/reverse names
   retain their original resolver. QUIC handshakes are suppressed in general mode
   to encourage browser TCP fallback. Every site's accessibility is not guaranteed.

5. Startup buttons control the existing per-user Windows startup task. Startup
   registration is not changed automatically. Existing registration is preserved.
   After moving the EXE, enable startup again to register its current location.

6. Minimize or close the main window to hide it in the tray. Double-click the tray
   icon to restore it. Choose Exit from the tray menu to stop the shared engine,
   remove its driver registration, and remove its per-service managed DNS entries.

7. The EXE contains its engine payload and targets Windows 10/11 with .NET 4.8.
   Data and separate service log files are stored in:
   %LOCALAPPDATA%\DiscordDPI\data
   Existing safe machine-bound calibration is reused when compatible with
   per-domain operation. Otherwise the default strategy is -5 --set-ttl 5.
   The connection-check button does not run the legacy 12-strategy calibration.
   Legacy CMD recalibration is available separately while the GUI is closed.
   Do not run the GUI alongside another GoodbyeDPI session.

8. To remove the application, disable startup, exit from the tray, and delete
   the EXE. Development details and verification commands are in SHARED_ENGINE.md.
