# Shared engine: Discord, Roblox, and General Web

The GUI uses one hidden GoodbyeDPI process with Discord, Roblox, and General Web tabs. Start/stop changes the runtime domain scope and waits for an acknowledgement containing the revision and worker PID. It does not restart the worker or terminate the user's applications. General Web covers unlisted HTTP/HTTPS hosts as well as the two named services. Individual service selections are preserved and their controls show general coverage until that mode is stopped.

## Components

- `app/SharedEngine.cs`: shared lifecycle, service state, atomic policy publication, worker acknowledgements, HTTPS probes, integrity checks, and existing safe calibration selection.
- `app/ServicesWindow.cs`: service tabs, embedded live logs, controls, tray, and existing startup management.
- `app/ServiceDns.cs`: per-service managed hosts blocks. Only public IPv4 answers obtained over HTTPS are accepted. A service stop removes its block. Other user entries and the other service block are preserved. Startup removes stale blocks from a previous interrupted GUI session and safely migrates recognized paired legacy Discord blocks.
- `app/DriverOwnership.cs`: driver ownership checks and cleanup after the sole packet worker exits. A driver registered from another package is not stopped or deleted.
- `native/runtime_policy.c`: bounded domain parser, concurrent policy swap, subdomain matching, revision acknowledgement, owner-process monitoring, and cooperative worker shutdown.
- `native/general_dns.c`: bounded four-worker public UDP DNS-to-HTTPS bridge, IPv4/IPv6 response construction, TLS validation, and request timeouts. Uses Cloudflare's IP HTTPS endpoint to avoid bootstrap DNS recursion.
- `../tools/build_shared_engine.py`: reproducible patch application to pinned GoodbyeDPI v0.2.3rc3 source. New binaries are named `goodbyedpi-live.exe`; the original binaries and CMD scripts remain available.

## Behavior and limits

- Closing the main window hides it in the tray. Exit from the tray stops the owned worker and removes the GUI's managed DNS entries.
- Opening the GUI automatically attaches Discord. Roblox and General Web are enabled manually. General Web never starts implicitly. Startup registration is changed only by the existing startup buttons.
- The worker remains alive with an empty policy when all three sessions are stopped. No domains receive bypass treatment in this state.
- Existing machine-bound schema-3 calibration is used only when its exact name and arguments match the allowlist. Unconditionally global CLI options remain excluded. General-mode DNS and QUIC fallback are controlled by the runtime scope instead. The fallback strategy is `-5 --set-ttl 5`; compatibility across arbitrary sites is not guaranteed.
- General mode resolves ordinary public UDP/53 DNS questions through Cloudflare HTTPS without changing adapter settings or creating global hosts entries. Single-label names and `.local`, `.lan`, `.internal`, `.localhost`, `.home`, and `.arpa` suffixes remain on their original resolver. Loopback DNS is not captured. Split-horizon names under public suffixes cannot be identified automatically. Browser-managed encrypted DNS and TCP DNS are not redirected by this UDP bridge.
- Upstream DNS failures return SERVFAIL; the queue is bounded and excess requests may be dropped for the client to retry. Query names are not written to engine logs. TLS certificate validation is enabled. General mode checks its DNS bridge with a UDP query to a documentation-only destination, then checks three public HTTPS endpoints.
- General mode suppresses qualifying QUIC v1/v2 initial handshakes to encourage browser TCP fallback. It does not rewrite existing short-header QUIC traffic. QUIC applications without TCP fallback may be affected while general coverage is enabled. Selected mode leaves these handshakes untouched.
- The new GUI's connection check verifies HTTPS access. It does not run the legacy 12-strategy calibration or prove Discord voice / Roblox game connectivity. Legacy recalibration remains available separately while the GUI is closed.
- No UDP game tunnel was added. Successful web checks are not proof of successful game joining or voice calls.
- Hosts files do not support wildcard entries. HTTPS DNS refresh covers the explicitly probed endpoints and selected gateway/auth/content/game endpoints; domain policy matching covers their subdomains separately.
- Recognized paired legacy Discord blocks are removed during migration only when their contents match the old managed domain list. Unknown entries in those blocks cause a refusal to edit. Other third-party hosts entries and unbounded legacy headers are preserved; conflicting entries may need to be inspected if HTTPS checks fail.
- Rule acknowledgements apply to future packet decisions. Detaching a service does not disconnect an established session or retroactively change packets already processed.

## Build and verification

From the project root:

```powershell
rtk proxy python tools/prepare_native.py
rtk proxy python tools/build_shared_engine.py
rtk proxy python tools/test_runtime_policy.py
rtk proxy python tools/verify_app.py build
rtk proxy python tools/verify_app.py test
rtk proxy python tools/verify_app.py live
```

Build inputs and caches stay in `.native-build`. The original executable is preserved in `validation/baseline/DiscordDPI.original.exe`; the earlier service-only version is kept in git history (`validation/before-general-web/`, removed after commit a663308). The live test requests Windows UAC elevation, loads the real driver, checks unchanged PID across service/general transitions, verifies the actual DNS bridge and three HTTPS sites, then shuts down its owned worker and driver. It does not change adapter DNS, hosts entries, or startup tasks and does not log into either service.

Sources: [GoodbyeDPI v0.2.3rc3](https://github.com/ValdikSS/GoodbyeDPI/tree/0.2.3rc3), [WinDivert v2.2.0](https://github.com/basil00/WinDivert/tree/v2.2.0), [Roblox network requirements](https://en.help.roblox.com/hc/en-us/articles/115005744663-Troubleshooting-Education-Networks).
