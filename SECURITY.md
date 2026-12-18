# Security policy

## Supported versions

| Version | Supported |
| --- | --- |
| 0.9.x | Yes |
| Older | No |

Security fixes are shipped in the latest release. There is no long-term
support branch.

## Reporting a vulnerability

Please do not open a public issue for an exploitable bug.

Use GitHub's private vulnerability reporting:

<https://github.com/devsodage7/GhostD/security/advisories/new>

Include the GhostD version, Windows build, reproduction steps, the affected
component and the impact you believe it has. A small proof of concept is
helpful. Do not include real credentials or private user files.

I aim to acknowledge a report within seven days and to publish a fix or a
mitigation note after the issue has been confirmed. Credit is given in the
advisory unless you ask to stay anonymous.

## Trust model

ghost|D is a local desktop program, not a service.

- It runs as the signed-in user and does not install a Windows service. The
  optional installer is per-user too: it never asks for administrator rights.
- The installer copies program files to `%LOCALAPPDATA%\Programs\GhostD` (or
  the chosen folder), adds Desktop and Start Menu shortcuts, and registers an
  Apps uninstall entry. With **Start with Windows** enabled (default), it
  sets one `HKCU\...\CurrentVersion\Run` value for
  `"<install folder>\GhostD.exe" --startup`. Uninstall removes all of these.
- At sign-in, `--startup` starts ghost|D in the tray with its desktop surfaces
  and no Studio window. `--exit` asks a running copy to quit cleanly; the
  installer and uninstaller call it so files are not replaced underneath a
  running app. Neither switch changes other programs or adds services, tasks
  or machine-wide keys.
- Release files are not code-signed yet. Check the SHA-256 hash against the
  release's `GHOSTD-<version>-SHA256SUMS.txt` before running a download, and
  expect Windows SmartScreen to warn about an unknown publisher.
- Settings and imported content are read from paths the user chooses.
- Archive imports are checked before files are written.
- Web wallpapers run inside the installed WebView2 Runtime. A page can make
  network requests like any browser page; only add sites and local files you
  trust. High-resolution local videos (1440p and larger `.mp4`, `.m4v`,
  `.mov`) also render in WebView2, but from a local-only virtual host behind
  the existing request filter; GhostD adds no remote URL for them.
- Application wallpapers launch a local `.exe` only after an explicit
  confirmation. The launched process is closed when that wallpaper stops.
- Taskbar styling is off by default. The native helper is only loaded while
  the user enables that feature and restores the original taskbar brushes when
  styling stops or the host exits.
- Optional taskbar app rules are opt-in local data in `desk.xml`. GhostD reads
  window class, visibility and title facts only to evaluate them; those facts
  stay in memory and no window title is logged or persisted unless the user
  typed it into a rule. Rule matching never changes the Windows taskbar
  directly outside the same helper path.
- Wallpaper playlists are saved in `wallpapers.xml` as library item ids,
  intervals, shuffle flags and seeds. Playback failure messages use the
  existing status area and are not logged; the bounded retry stops after one
  attempt.
- Workspaces lists distributions using only the Windows system WSL executable.
  Studio and tray launches require a user action and a fresh exact-name match.
  Imported layouts and saved pins are data, not shell commands. GhostD does not
  install WSL, change defaults, elevate, or read interactive shell content.
- There is no telemetry, analytics or automatic update channel.

## Scope

In scope: memory corruption, path traversal during import, unexpected command
execution, privilege boundary mistakes, insecure WebView2 configuration and
secrets exposed by the build or release process.

Out of scope: bugs that require the user to run an untrusted executable they
chose themselves, visual glitches, unsupported Windows builds, and issues in
third-party runtimes that are not caused by GhostD's configuration.
