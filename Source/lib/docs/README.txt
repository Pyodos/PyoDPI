Discord Smart Bypass (script version)
=====================================

No installation needed. Run discord_smart.cmd in the main folder and grant
administrator rights in the UAC window.

First run:
- 12 DPI strategies are tested.
- Each strategy gets one quick scan against the Discord API, updater and CDN.
- The best three candidates get two more rounds each; the choice is based on
  success count, median latency and latency jitter.
- The result is saved to discord_strategy.json.
- The record is bound to an anonymous machine digest; if the package is copied
  to another PC, that PC calibrates itself automatically.

Later runs:
- The saved strategy's name and parameters are checked against the allow list.
- API, updater and CDN access is checked again.
- If verification fails a safe fallback is tried; if that fails too, Discord
  is not started and the error is reported clearly.

Safe system behaviour:
- A running Discord is never force-closed.
- GoodbyeDPI processes running from other folders are left alone.
- If another GoodbyeDPI is running, startup stops so the two drivers do not
  clash, and you are asked to close the other package.
- A WinDivert service of another path is kept. This package's WinDivert is
  force-stopped and its service entry deleted after GoodbyeDPI closes.
- Only the app block marked with BEGIN/END is managed in the hosts file.
- The hosts file is not changed until every DNS answer arrives and is
  validated as IPv4.

Recalibration: discord_recalibrate.cmd
Uninstall: DiscorDPI_Uninstall.cmd
Technical detail: HOW_IT_WORKS.txt
Binary sources: BINARY_SOURCES.txt
