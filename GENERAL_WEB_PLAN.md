# General Web mode

Status: implemented, built, and verified on 2026-11-03.

## Behavior

- Add a General Web tab to the existing shared engine.
- The default remains selected Discord/Roblox services. General Web starts only when explicitly requested.
- General Web covers HTTP/HTTPS hosts outside the service lists, including Discord and Roblox. Individual selections are preserved while their controls show that general coverage is active.
- Stopping General Web returns to the preserved service selections without restarting the packet worker.
- Domain scope and DNS handling change through the acknowledged runtime policy.
- Handle ordinary public UDP DNS queries through a bounded native DNS-over-HTTPS queue using the existing Cloudflare provider. Preserve local/single-label/reverse DNS queries. Do not change adapter DNS settings or generate per-site hosts entries for general mode.
- Use TLS certificate validation, bounded requests, and explicit DNS errors on upstream failure. Browser-managed encrypted DNS and TCP DNS remain outside this UDP bridge.
- General mode reports connection checks rather than claiming universal site accessibility. QUIC v1/v2 initial handshakes are suppressed only while general mode is active to encourage browser TCP fallback. Existing short-header QUIC traffic and unrelated UDP game traffic are not rewritten.

## Work (completed)

1. Preserve the currently working executable and test evidence.
2. Extend and test the native runtime scope flag, DNS classification, response construction, queue, and shutdown.
3. Extend the shared manager with a General Web session and test saved selections, coverage, failures, and mode transitions.
4. Add the tab, accurate coverage labels, diagnostics, and general connection/DNS checks.
5. Build x86/x64 native payloads and the EXE. Run existing and new tests, inspect the UI, and verify mode changes with the real driver while keeping the same PID.
6. Update usage notes and record results. Do not change startup registration or leave test workers/driver registrations behind.

## Evidence

- Working service-only executable and prior reports were preserved in `validation/before-general-web`. Its EXE SHA-256 is `3446788c63ba80c7e8806ae95420e32e2f14c745d0e73a4b22012b2ce9428189`.
- **67 application checks passed**, including three tabs, coverage controls, preserved selections, general stop/reconnect behavior, the existing service lifecycle, and startup safeguards. Report: `validation/app/self-test.txt`.
- **170 driver-free native checks passed across x86 and x64**, including general/selected transitions, invalid policies, local DNS classification, IPv4/IPv6 response construction, packet bounds, transaction identifiers, and scope-specific QUIC handling. Report: `validation/native/report.txt`.
- **12 real-driver checks passed**. The worker stayed at PID **24828** through Discord, Roblox, and General Web transitions. General Web successfully answered the documentation-destination DNS probe through HTTPS and reached `example.com`, `wikipedia.org`, and `microsoft.com` over HTTPS. General stop restored the selected service state. Full exit stopped the worker and removed its driver registration. Report: `validation/live/self-test.txt`.
- Live validation changed no adapter DNS configuration, hosts entries, or startup tasks. No Discord/Roblox account was used.
- The rendered UI was inspected. Preview: `validation/app/general-web-preview.png`.
- Native payload hashes match their manifest. No packet worker remained after verification.
- Current artifact: `DiscordDPI.exe`, SHA-256 `0b7a5ac5c68439c490681c424057cad82b15af88e57d48fd2574f3ac99fc146f`.

## Practical limits

General coverage is not a universal accessibility guarantee and does not provide a VPN tunnel or a new public IP. Existing selected-mode calibration is reused and may differ in compatibility across arbitrary sites. The DNS bridge handles eligible public UDP/53 questions, uses an IPv4 HTTPS bootstrap endpoint, and leaves TCP DNS, loopback DNS, browser-managed encrypted DNS, and recognized local/reverse names outside that bridge. Split-horizon names under public suffixes cannot be detected automatically. Browser TCP fallback depends on the application; QUIC-only applications may be affected while general mode is active. Application-level game/voice behavior under general mode was not tested.

Existing user-reported healthy selected-mode Discord/Roblox behavior is recorded in IMPLEMENTATION_PLAN.md. Current usage notes: `Support/README_EXE.txt`. Technical details: `Support/SHARED_ENGINE.md`.
