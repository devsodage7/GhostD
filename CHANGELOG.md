# Changelog

Notable changes to ghost|D. The project follows a simple `0.x` version scheme
while the desktop surfaces are still being tested on more hardware.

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
