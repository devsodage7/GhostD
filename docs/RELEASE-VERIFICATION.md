# Workspaces release verification

Baseline: tag `v0.7.0`, commit
[`04b01b4`](https://github.com/devsodage7/GhostD/commit/04b01b476dd4fe04e2516b6848d3409dbf80f634).
The current stable download remains under
[releases/latest](https://github.com/devsodage7/GhostD/releases/latest)
until a tested replacement is published.

## Windows acceptance

Use an isolated Windows user profile, not a working profile with personal
distributions, skins or wallpapers. Do not install anything, alter real
distributions or restart Explorer as part of these checks. Record Windows
build, display/scaling, exact source SHA, runner or machine, and test results.

| Gate | Test | Initial release status |
| --- | --- | --- |
| Windows x64 build | Existing Build workflow; verify 0.8.0.0 and tests on the feature SHA | See linked PR CI |
| Synthetic backend | UTF-8/UTF-16, mixed statuses, malformed data, empty or absent WSL, timeout and cancellation, invalid/stale names, exact launch, corrupt and round-tripped pins | See linked PR CI |
| Windows without WSL | Open extracted GhostD, navigate to Workspaces, use Retry/help, return to Widgets; no auto-install | Not tested |
| Disposable real WSL | Discover known running and stopped distributions, pin, restart, then launch the exact favourite from the tray; verify default unchanged and terminal remains after quit | Blocked without authorized Windows test environment |
| Cancellation and stale results | Rapid Retry, switch tabs, minimize, reopen and remove a stale pin; no probe at startup or while hidden, no stale result updates | Real UI not tested |
| Compatibility | Exercise Widgets, layouts, wallpapers, skins, existing app/folder dock pins, taskbar off/on without restarting Explorer, tray and profile preservation | Not tested |
| Accessibility | Tab/arrow keys, focus, text labels and status, 100%/125% DPI, narrow Studio | Not tested |
| Performance | Compare startup and refresh time (ms), idle CPU (%), private working memory (MiB), hardware and consistent sample durations | Not measured |
| Final public package | Check merged SHA CI, extracted app startup and acceptance, checksum, tag resolves to SHA, actual asset download, prior release remains available | Pending; do not publish until verified |

For comparable performance, use the same isolated profile and hardware on
both versions. Report median over five startup samples, excluding app
installation and any WSL setup. Record idle CPU and private memory after
two minutes with matching desktop settings. Measure Workspaces refresh
only in 0.8.0; there is no 0.7.0 equivalent. Do not use the older FPS
sampler microbenchmark as a Workspaces comparison.

Use `Build.ps1` without `-Run` for a staged build. Verify the ZIP and
`GHOSTD-0.8.0-SHA256SUMS.txt` before executing it from the isolated profile.
Repeat on the exact merged commit before creating a tag or release.
See the README for [upgrade and rollback](../README.md#upgrade-and-rollback).
