# Release verification: 0.9.1 installer

Baseline: tag `v0.9.0`, commit
[`4b0a460`](https://github.com/devsodage7/GhostD/commit/4b0a46036556eff3cc61f0ba2553029142b14e5c).
The previous stable download remains under
[releases/latest](https://github.com/devsodage7/GhostD/releases/latest)
until a tested replacement is published.

## Windows acceptance

Use an isolated Windows user profile, not a working profile with personal
distributions, skins or wallpapers. Do not install WSL or other software,
alter real distributions or restart Explorer as part of these checks. Record
Windows build, display/scaling, exact source SHA, runner or machine, and test
results.

| Gate | Test | 0.9.1 status |
| --- | --- | --- |
| Windows x64 build | Build workflow; verify 0.9.1.0, all synthetic tests, staged ZIP and installer on the feature SHA | See linked CI |
| Synthetic taskbar model | 89 checks: per-state round-trip, legacy flat sync, invalid/corrupt rules and states, clamping, state priority, disabled-state fallback, trigger skips, rule ordering, Ignore, first matching rule in z-order, preview of every state | See linked CI |
| Synthetic wallpaper model | 88 checks: per-slot playlists round-trip, caps, duplicate/unknown cleanup, independent per-display clocks, duplicate/span grouping, missing-file skip, pause/resume, disabled intervals, old profile compatibility, DTD rejection, watchdog bounds | See linked CI |
| Synthetic Workspaces | 26 checks: UTF-8/UTF-16, mixed statuses, malformed data, empty or absent WSL, timeout and cancellation, invalid/stale names, exact launch, corrupt and round-tripped pins | See linked CI |
| Installer smoke test (CI) | Setup version and checksum, silent per-user install, installed files, Desktop and Start Menu shortcuts, hidden Run entry, silent uninstall and cleanup; `-LaunchTest` starts `--startup`, checks the process stays alive and stops it with `--exit` | See linked CI |
| Installer wizard and sign-in on a real profile | Run `GhostD-Setup-0.9.1.exe` interactively, confirm default-ticked desktop shortcut and Start with Windows, sign out/in and verify tray plus widgets without Studio, then uninstall from Settings → Apps | **NOT RUN** — no isolated desktop session |
| Installer upgrade and rollback | Install 0.9.1, launch, run the setup again to upgrade in place, confirm `--exit` closes it cleanly, shortcuts and Run choice persist, then roll back to a portable 0.9.0/0.8.0 build with the same settings folder | **NOT RUN** |
| Taskbar states on a real desktop | Enable Clear/Acrylic/Opaque/Blur per state, check base, maximised, Start, Search, Task View, Any window, Desktop focused and Battery saver looks on Windows 10/11 | **NOT RUN** — no isolated desktop session |
| Taskbar triggers and app rules | Open Search/Task View, open/ignore apps by process/class/exact title, verify first-match order, Maximised and Any-window overrides, Start/Desktop priority, and restore on off/exit | **NOT RUN** |
| Bar and dock menus | Right-click the bar and dock in light, dark and high-contrast themes; check the liquid-glass surface, keyboard traversal and dismissal | **NOT RUN** |
| Wallpaper playlists on real displays | Per-display intervals, duplicate/span layouts, seeded shuffle, missing files, pause/resume rules and multi-display refresh only on the due display | **NOT RUN** |
| Wallpaper failure watchdog | Force a player failure and confirm one two-second retry, message retention and stop | **NOT RUN** |
| Windows without WSL | Open extracted GhostD, navigate to Workspaces, use Retry/help, return to Widgets; no auto-install | Not tested |
| Disposable real WSL | Discover known running and stopped distributions, pin, restart, then launch the exact favourite from the tray; verify default unchanged and terminal remains after quit | Blocked without authorized Windows test environment |
| Compatibility | Exercise Widgets, layouts, wallpapers, skins, existing app/folder dock pins, taskbar off/on without restarting Explorer, tray and 0.9.0 profile preservation/rollback | Not tested |
| Accessibility | Tab/arrow keys, focus, text labels and status, 100%/125% DPI, narrow Studio | Not tested |
| Performance | Compare startup and refresh time (ms), idle CPU (%), private working memory (MiB), hardware and consistent sample durations | Not measured |
| Final public package | Check merged SHA CI, extracted app startup and acceptance, checksum, tag resolves to SHA, actual asset download, prior release remains available | Pending; do not publish until verified |

For comparable performance, use the same isolated profile and hardware on
both versions. Report median over five startup samples, excluding app
installation and any WSL setup. Record idle CPU and private memory after
two minutes with matching desktop settings. Real-desktop acceptance for the
new taskbar states, triggers, app rules, helper restore, multi-display
playlists and failure retry is NOT RUN on this build; synthetic tests do not
replace those checks.

Use `Build.ps1` without `-Run` for a staged build, then `Build-Installer.ps1`
for the setup. Verify `GhostD-Setup-0.9.1.exe`,
`GhostD-0.9.1-win-x64.zip` and `GHOSTD-0.9.1-SHA256SUMS.txt` before executing
them from the isolated profile. Repeat on the exact merged commit before
creating a tag or release. See the README for
[upgrade and rollback](../README.md#install-upgrade-and-rollback).
