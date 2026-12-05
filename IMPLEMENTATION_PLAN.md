# Shared engine and service tabs

Status: implemented, executable rebuilt, and automated / live driver checks passed.

## Goal

Reuse the existing Windows application and GoodbyeDPI/WinDivert infrastructure. Provide Discord and Roblox tabs with separate start/stop controls, state, and live logs. Switching tabs must not stop either service. Service stop means removing that service's bypass rules, not terminating the user's Discord or Roblox application.

## Current implementation

- `Support/app/Infrastructure.cs` already starts a hidden PowerShell worker and redirects its output into a log buffer.
- `Support/app/Windows.cs` exposes one engine and a separate log window.
- `Support/lib/discord_smart.ps1` owns Discord-specific domains, DNS updates, calibration, application launch, and process cleanup.
- The executable embeds engine files through `Support/tools/build_exe.ps1`; changes to those files require a rebuild.
- The bundled GoodbyeDPI is v0.2.3rc3. Its blacklist is loaded into an in-memory table at startup. A changed domain file alone does not update the running process.
- Starting two unchanged workers is unsafe: existing guards reject another GoodbyeDPI instance, and package-wide cleanup can stop another service's process.

## Engine strategy decision

1. Preserve the existing GoodbyeDPI binary. Keep one central manager and one worker, with a combined list of enabled services. Changing service selection restarts the worker and can briefly affect another enabled service. The manager and UI remain open. This does not meet a strict uninterrupted-worker requirement.
2. Extend or replace the packet engine to support acknowledged runtime rule changes. The manager can then detach a service while keeping the packet worker running. This meets the uninterrupted-worker requirement but changes engine behavior and needs additional build and network validation.

Do not implement silent restarts or display a service as stopped while its bypass rules remain enabled. Do not remove instance guards merely to run two uncoordinated packet workers.

## Implementation sequence (completed)

1. Confirm the engine strategy; preserve a recoverable copy of the current executable before rebuilding.
2. Separate service definitions from engine lifecycle. Define domains, probe endpoints, state, and log streams for Discord and Roblox.
3. Add the central manager. Serialize start/stop/reconnect operations, acknowledge actual worker state, and scope cleanup to owned resources. A failure must not produce a false ready state.
4. Add Discord and Roblox tabs with independent controls and embedded live output. Keep the current theme, tray behavior, and startup controls. All new source code and source strings use English.
5. Add Roblox domains and HTTPS probes from official Roblox documentation. Label web connectivity separately from actual game connectivity. Preserve existing calibration behavior where applicable; do not import Discord calibration as proof of Roblox compatibility.
6. Test service lifecycle transitions, log isolation, repeated operations, worker failure, exit cleanup, hidden process launch, and payload extraction. Preserve startup registration unless the user explicitly toggles it.
7. Build the executable and run its self-tests. Inspect the rendered tabs. Perform live elevated network validation only when the selected implementation is ready; report what was actually tested.

## Acceptance criteria

- No separate CMD/PowerShell window opens during normal GUI use.
- Both service tabs remain available and show separate logs and accurate states.
- Switching tabs never changes enabled services.
- Stopping a service removes its actual bypass participation.
- Engine restart behavior matches the explicitly selected strategy.
- Application exit cleans up owned workers without killing unrelated processes.
- Existing startup settings are preserved.
- Roblox web probes never claim to prove successful game-server connectivity.

## Sources

- GoodbyeDPI pinned blacklist implementation: https://github.com/ValdikSS/GoodbyeDPI/blob/0.2.3rc3/src/blackwhitelist.c
- GoodbyeDPI pinned process implementation: https://github.com/ValdikSS/GoodbyeDPI/blob/0.2.3rc3/src/goodbyedpi.c
- Roblox domains and game transport: https://en.help.roblox.com/hc/en-us/articles/115005744663-Troubleshooting-Education-Networks

## Final implementation

- User selected option 2: uninterrupted runtime rule updates. The original binary remains available; a separately named `goodbyedpi-live.exe` adds live domain policy control.
- The GUI uses one shared packet worker, two service tabs, independent controls, separate logs, per-service HTTPS probes, and scoped DNS blocks.
- Runtime acknowledgements carry the applied revision and actual worker PID. Unknown policy state is displayed explicitly instead of a false stopped/ready state.
- Safe, exact, machine-bound existing calibration is reused. Presets that affect unrelated traffic are excluded. Legacy 12-strategy calibration remains available through the original CMD workflow while the GUI is closed.
- Recognized legacy Discord DNS blocks migrate safely; unrecognized user entries are preserved. Startup registration is not changed automatically.
- Final shutdown removes owned driver registration after the worker exits. Foreign driver paths are rejected and left untouched.

## Verification evidence

- Application self-tests: **61 passing checks**, recorded in `validation/app/self-test.txt`. Includes service transitions, rapid operations, failure states, UI tabs, log separation, DNS preservation/migration, startup definition checks, payload extraction, and hidden worker lifecycle.
- Native policy tests: **68 passing checks across x86 and x64**, recorded in `validation/native/report.txt`. Includes runtime attach/detach, empty policy, subdomain boundaries, invalid input, stale revisions, and owner mismatch. These tests do not load a driver.
- Real WinDivert test: **8 passing checks**, recorded in `validation/live/self-test.txt`. The packet worker stayed at PID **42192** while Roblox attached, Discord detached/reconnected, and both services detached. It then shut down cooperatively and its driver registration was removed.
- The live driver test changed no hosts entries or startup tasks and did not log into either service.
- The rendered tabbed UI was inspected. Preview images are in `validation/app`.
- New native payload hashes match their embedded manifest. Original executable backup hash was verified. No packet worker remained after verification.
- Final executable: `DiscordDPI.exe`, SHA-256 `3446788c63ba80c7e8806ae95420e32e2f14c745d0e73a4b22012b2ce9428189`.
- Original executable: `validation/baseline/DiscordDPI.original.exe`.

## Remaining real-service validation

On 2026-11-03 the user reported that Roblox and Discord both work properly. This is user-reported service validation; the message did not specify separate game-joining or voice-call tests. The agent has not independently performed those application-level tests. HTTPS reachability is reported separately from game/voice transport. No UDP tunnel or game-packet transformation was added.

## General Web follow-up

On 2026-11-03 the user authorized General Web mode. The implementation, current artifact identity, validation results, and scope are recorded in GENERAL_WEB_PLAN.md. The earlier executable hash and test evidence in this document describe the service-only version, preserved at validation/before-general-web/DiscordDPI.exe.

Usage: `Support/README_EXE.txt`. Technical handoff and rebuild commands: `Support/SHARED_ENGINE.md`.
