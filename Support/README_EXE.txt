PyoDPI - Discord, Roblox and General Web DPI helper
===================================================

Files in this package
- DiscordDPI.exe         The application (Turkish interface).
- WinDivert_Temizle.bat  Stops and unregisters a stuck WinDivert driver.
- SHA256SUMS.txt         Checksums of the files above.

Requirements: Windows 10/11 (64-bit or 32-bit, not ARM), .NET Framework 4.8,
administrator rights on first start.

1. Open DiscordDPI.exe and accept the administrator prompt. On the first
   elevated start the app copies itself to C:\Program Files\DiscordDPI and runs
   from there. Starting this EXE again later updates that copy.

2. Start tab: switch Discord, Roblox and General Web on or off with one click.
   Discord starts automatically. Open the Discord or Roblox client separately.
   General Web covers HTTP/HTTPS sites beyond the Discord/Roblox lists; while it
   runs, Discord and Roblox are included in it.

3. Console tab: live output of each service, with pause and clear.

4. Settings tab:
   - "Bilgisayar ile başlat": start in the tray when Windows signs in.
   - "UAC sorusu olmadan aç": later starts skip the administrator prompt.
   - "Koyu tema": dark or light appearance.
   - "WinDivert sürücüsü": live driver state and "Sürücüyü kapat" (stops the
     driver; services can be started again afterwards).

5. Minimize hides the window to the tray. The close button asks:
   "Uygulamayı kapat" stops the engine and WinDivert, shows the driver turning
   from green to red, then exits; "Sistem tepsisine küçült" keeps it running.

6. If a WinDivert driver stays loaded, run WinDivert_Temizle.bat. It asks for
   administrator rights, shows the state before and after, and only touches a
   driver of another program after you answer "E".

7. A ready state means the rules are active and HTTPS endpoints were reachable.
   Test Discord voice and Roblox game joining in those apps. Not every site is
   guaranteed to open in General Web. Do not run another GoodbyeDPI/WinDivert
   tool at the same time.

8. Data and per-service logs: %LOCALAPPDATA%\DiscordDPI\data
   To remove: turn off the two settings, choose "Uygulamayı kapat", then delete
   C:\Program Files\DiscordDPI and this EXE.

Source, license (GPL-3.0) and third-party notices:
https://github.com/Pyodos/PyoDPI
