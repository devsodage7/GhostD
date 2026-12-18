# Release verification: 0.9.3 video wallpaper scrollbar

Baseline: [v0.9.2](https://github.com/devsodage7/GhostD/releases/tag/v0.9.2).
Only the built-in video page changed. The video now occupies its own block
so the browser leaves no space for text below it. The page clips overflow.

In an off-screen window, the compiled player loaded a 3840×2160 MP4.
Fill, Fit and Stretch each reported zero pixels of overflow and zero space
reserved for scrollbars on both axes. The test checked the player viewport;
it did not inspect the user's desktop.

## 0.9.2 video wallpaper memory measurements

Baseline: tag `v0.9.1`, commit
[`bdc7ec0`](https://github.com/devsodage7/GhostD/commit/bdc7ec0e88548f1b6888982d47164af2aaa7997b).
The 0.9.1 installer verification remains the reference for installer, startup,
taskbar, Workspaces and playlist checks; none of that behaviour changed here.

## What changed

Local videos of 1440p and larger (`.mp4`, `.m4v`, `.mov`) now render through the
existing WebView2 video path. Smaller videos stay on WPF `MediaPlayer`. A
missing WebView2 Runtime, a decode or player failure, or a ten-second
startup timeout switches that wallpaper to the native player.

## Evidence gathered on the development laptop (Windows 11)

| Check | Result |
| --- | --- |
| Native WPF `MediaPlayer`, 3840×2160 30 fps clip | ~850 MB private memory (probe process) |
| Native WPF `MediaPlayer`, 3840×2160 60 fps clip | ~950 MB private memory (probe process) |
| WebView2 video page, same 4K clips | ~390–410 MB private across the WebView2 process tree |
| Native WPF `MediaPlayer`, 1280×720 clip | ~240 MB private; kept on the native path |
| MP4 size reader, both real 4K clips | 3840×2160 detected; browser path selected |
| MP4 size reader, real 720p clip | 1280×720 detected; native path selected |
| Synthetic checks | `/warnaserror` build passes; Test-Wallpapers 105 checks, Test-Taskbar 89 checks, Test-Workspaces 26 checks pass |
| Windows CI | Build workflow on the release SHA |
| Real desktop playback through the new GhostD build | **NOT RUN** in an isolated session; probes used a standalone WPF/WebView2 harness on the same machine and runtime |
| Isolated playback using the compiled GhostD renderer | 3840×2160 playback, volume, pause, seek to 50%, Fit, paused PNG capture and resume passed in an off-screen window |
| Native fallback | Simulated browser failure after playback switched to the native player. Missing runtime and ten-second timeout **NOT RUN** |
| Installer wizard, sign-in startup and prior 0.9.1 desktop gates | Still **NOT RUN** as recorded for 0.9.1 |

## Acceptance for this release

- In an isolated Windows profile, apply a 1440p+ `.mp4` and confirm playback,
  Fill/Fit/Stretch placement, pause/resume, volume and seek, then try a file
  or environment that forces the native fallback.
- Compare private memory of `GhostD.exe` plus its `msedgewebview2.exe` children
  before and after applying the 4K wallpaper on the same hardware and profile.
- Verify `GhostD-Setup-0.9.3.exe`, `GhostD-0.9.3-win-x64.zip` and
  `GHOSTD-0.9.3-SHA256SUMS.txt` as before.
- Synthetic tests and isolated probes do not replace real desktop playback
  checks. Record results on the exact release SHA before considering the
  desktop gate verified.
