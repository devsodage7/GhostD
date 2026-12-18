# Changelog

Notable changes to ghost|D. The project follows a simple `0.x` version scheme
while the desktop surfaces are still being tested on more hardware.

## 0.9.3 - 2026-12-18

### Fixed

- Removed the scrollbar along the right edge of video wallpapers in Fill,
  Fit and Stretch. The fix applies only to GhostD's built-in video page.
  Custom web wallpapers keep their own scrolling behaviour.

## 0.9.2 - 2026-12-18

### Changed

- **Lower memory for high-resolution video wallpapers:** 1440p and larger
  `.mp4`, `.m4v` and `.mov` wallpapers now play through the installed WebView2
  engine instead of WPF's native player. On the development laptop, a 4K clip
  that used about 850–950 MB of private memory natively used about 390–410 MB
  across the WebView2 process tree; a 720p clip stayed on the native player at
  about 240 MB. Fill, Fit and Stretch placement, seeking, pause/resume, volume
  and capture work through the existing WebView2 video path.
- **Automatic native fallback:** if WebView2 is missing, cannot decode the
  file, fails, or does not start within ten seconds, GhostD changes that
  wallpaper back to the native player instead of failing it. Smaller videos,
  `.webm`/`.mkv` files and all other wallpaper kinds keep their previous paths.
- Engine, profile and dependencies are unchanged from 0.9.1; existing
  `desk.xml`, `bar-dock.xml` and `wallpapers.xml` load as before.

### Safety and compatibility

- The MP4 size reader reads only small header windows with bounded box counts
  and falls back to the native player for unreadable or unsupported files.
- No new dependencies, services, registry writes, network calls or profile
  fields. Synthetic wallpaper coverage now includes 17 video-choice checks.

## 0.9.1 - 2026-12-18

### Added

- **Windows installer:** `GhostD-Setup-0.9.1.exe` is a per-user Inno Setup
  installer with no administrator prompt. It installs to
  `%LOCALAPPDATA%\Programs\GhostD`, adds Start Menu shortcuts and an Apps
  uninstall entry, and has **Start with Windows** and **desktop shortcut**
  options enabled by default. It can launch ghost|D at the end of setup. The
  portable ZIP remains available.
- **Hidden startup:** `GhostD.exe --startup` starts in the tray and draws
  widgets, bar, dock and wallpaper without opening the Studio window. Launching
  ghost|D normally, or from the tray, opens Studio. `GhostD.exe --exit` asks a
  running copy to quit cleanly; the installer and uninstaller use it before
  replacing or removing files.
- **Uninstall:** Settings → Apps or the Start Menu shortcut removes program
  files, shortcuts, the Apps entry and the `HKCU` Run value while keeping
  settings in `%LOCALAPPDATA%\GhostD`.

### Changed

- **Bar and dock menus:** right-click menus on desktop surfaces now use the
  liquid-glass surface style in both light and dark themes instead of the
  stock opaque WPF menu.
- Engine, profile and dependencies are unchanged from 0.9.0; existing
  `desk.xml`, `bar-dock.xml` and `wallpapers.xml` load as before.

### Safety and compatibility

- The only startup change is one `HKCU\Software\Microsoft\Windows\CurrentVersion\Run`
  value written by the installer, and only when **Start with Windows** is
  selected. No service, scheduled task, machine-wide key or elevation is used.
  The setup is silent-installable (`/VERYSILENT`, `/MERGETASKS`, `/DIR`).
- Installer smoke test covers silent install, installed files, shortcuts, Run
  value, `--startup`/`--exit` on CI and uninstall cleanup. The interactive
  setup wizard, real sign-in startup, real-desktop taskbar and wallpaper
  checks remain **NOT RUN** in an isolated profile; see
  `docs/RELEASE-VERIFICATION.md`.
- Release binaries are not code-signed. Verify the SHA-256 lines in
  `GHOSTD-0.9.1-SHA256SUMS.txt`.

## 0.9.0 - 2026-12-18

### Added

- **Taskbar states:** per-state appearance for Always, Maximised window,
  Start menu, Search, Task View, Any window, Desktop focused and Battery
  saver. Each state has its own optional trigger, mode, tint and opacity.
- **New optional taskbar triggers:** Search opened, Task View opened and Any
  window open. They are off by default and use conservative window checks.
- **Taskbar app rules:** an ordered list of up to 32 rules matching process
  name, window class or exact window title. A rule can override mode, tint
  and opacity, or ignore that window for the Maximised and Any-window states.
- **Wallpaper playlists:** per-display playlists of up to 32 library items
  with an interval, deterministic seeded shuffle, and add/remove/reorder
  controls. Span layout uses one playlist; Duplicate shares one playlist.
- **Wallpaper failure watchdog:** a failed wallpaper player gets one retry
  after two seconds, then stops and keeps the existing failure message.

### Changed

- `desk.xml` keeps the 0.8.0 flat taskbar attributes in sync with the new
  per-state list, so older profiles load with the same behaviour and older
  builds still read the familiar fields.
- `wallpapers.xml` keeps `RotateMinutes`, display picks and item kinds
  unchanged; legacy global rotation still works alongside playlists.
- Playlist rotation pauses with the existing playback rules, does not reload
  unchanged displays and skips items whose files are missing.

### Safety and compatibility

- App rules only read window facts through existing user32 calls and process
  names; window titles stay in memory and are saved only when typed into a
  rule.
- No new dependencies, network listeners, hooks, registry writes, elevation
  or Explorer restarts. The bundled taskbar helper is unchanged.
- Synthetic taskbar and wallpaper tests run in CI; real-desktop checks for
  the new taskbar states, triggers, rules and multi-display playlists are
  recorded as NOT RUN in `docs/RELEASE-VERIFICATION.md`.

## 0.8.0 - Unreleased

### Added

- **Workspaces:** read-only Windows host information and on-demand,
  asynchronous discovery of installed WSL distributions.
- **Terminal and favourites:** open the selected distribution or pin it to
  the Workspaces tray menu. Favourites persist separately from desktop
  settings and can be removed without a working WSL install.

### Safety and compatibility

- Revalidate every terminal target against a fresh installed list and launch
  through the Windows system WSL executable without a shell. No default,
  distribution, desktop layout or dock migration is required.
- Report missing WSL and unknown metadata without disabling the rest of
  GhostD. The terminal is not owned by GhostD after launch.

## 0.7.0 - 2026-12-17

First public release.

### Added

- **Bar & Dock:** optional top status bar and edge dock with app shortcuts,
  running indicators, window actions, a switcher, volume, battery, network,
  focus timer, music controls and a control centre.
- **Widgets:** ScreenStats bar, card, compact strip and music bar, plus Tide
  Clock, System Pulse, Focus Timer and Now Playing.
- **Wallpapers:** local pictures, GIFs and video, HTML and HTTPS pages, WebGL
  shaders, per-display or spanned placement, playback rules and a screen saver.
- **Skin import:** local Rainmeter-style `.ini` and `.rmskin` / ZIP imports with
  variables, includes and a limited set of meters.
- **Taskbar styling:** optional Clear, Acrylic, Opaque and Blur modes with
  dynamic rules, implemented by an embedded helper and off by default.

### Changed

- Dock hover scale, bounce and slide use render transforms instead of changing
  layout on every frame.
- Running-app dots update in place and the app list is scanned off the UI
  thread.
- Screen FPS sampling takes one snapshot per half second and reads DXGI's
  accumulated frame count instead of acquiring every presented frame.

### Fixed

- Dock buttons settle on fixed rest centres after hover and bounce.
- The screen frame sampler no longer blocks on a GPU readback or leaves a
  driver worker spinning during games.
- Foreground changes no longer rebuild the dock when only a running dot needs
  to change.

### Security

- Added a private vulnerability reporting path and a written trust model.
- Added MIT licensing and third-party notices for the WebView2 SDK.
