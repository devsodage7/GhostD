# ghost|D

A Windows desktop studio for widgets, live wallpapers, a status bar and a dock.

[![Release](https://img.shields.io/github/v/release/devsodage7/GhostD?display_name=tag&sort=semver)](https://github.com/devsodage7/GhostD/releases/latest)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](LICENSE)
[![Platform](https://img.shields.io/badge/platform-Windows%2010%20%7C%2011%20x64-0078D6)](#requirements)
[![Build](https://github.com/devsodage7/GhostD/actions/workflows/build.yml/badge.svg)](https://github.com/devsodage7/GhostD/actions/workflows/build.yml)

ghost|D is a single `GhostD.exe` built with WPF on .NET Framework 4.8. It does not install a Windows service or send telemetry. Every surface is opt-in and can be switched off again.

## Download

Get the latest release from [Releases](https://github.com/devsodage7/GhostD/releases/latest). Both formats contain the same executable:

- **Installer (`GhostD-Setup-0.9.2.exe`)** for a normal Windows install. It runs per user without an admin prompt, installs to `%LOCALAPPDATA%\Programs\GhostD`, adds Start Menu shortcuts, enables **Start with Windows** and a **desktop shortcut** by default, and registers an uninstaller under **Settings → Apps**. Both default options can be unticked during setup. The last page can launch ghost|D straight away.
- **Portable ZIP (`GhostD-0.9.2-win-x64.zip`)** to unzip and run `GhostD.exe` from any folder, with no installation or startup entry.

The release also includes `GHOSTD-0.9.2-SHA256SUMS.txt` for both downloads. The installer is built with Inno Setup 6.7.3.

### Requirements

- Windows 10 or Windows 11, x64.
- .NET Framework 4.8, included with current Windows releases.
- Microsoft Edge WebView2 Runtime for HTML, web-video and shader wallpapers, and for 1440p or larger local video wallpapers. It is already present on most Windows 11 systems; if it is missing, large videos fall back to the Windows media player.
- No Rainmeter, ScreenStats or wallpaper-engine runtime is required.

## What it does

- **Widgets:** ScreenStats bar, card, compact strip and music bar, plus Tide Clock, System Pulse, Focus Timer and Now Playing. Arrange them in the live preview or directly on the desktop.
- **Bar & Dock:** an optional top status bar and an edge dock with app shortcuts, running dots, window actions, a window switcher, volume, battery, network, focus timer, music controls and a control centre.
- **Live wallpapers:** pictures, GIFs, video, local HTML, HTTPS pages, WebGL shaders and a fullscreen saver, with per-display playlists and rotation. Playback can pause for fullscreen apps, maximized windows and battery use.
- **Skin import:** local Rainmeter-style `.ini` files and `.rmskin` / ZIP packages with variables, includes and a supported set of String, Image, Shape and Bar meters. No Lua, plugin DLLs or WebParser.
- **Taskbar styling:** optional Clear, Acrylic, Opaque and Blur appearances per state (Always, Maximised window, Start menu, Search, Task View, Any window, Desktop, Battery saver), with dynamic triggers and ordered app rules. Off by default. The helper restores the stock taskbar when styling stops.
- **Local settings:** widgets, layouts, wallpapers and bar/dock options live under `%LOCALAPPDATA%\GhostD`. Nothing is written into the Windows installation folder.

## Workspaces

Open **Workspaces** to see the Windows host and its installed WSL distributions.
Choose **Refresh** for the latest names, states, WSL generations and default
marker. When WSL cannot report a field reliably, GhostD shows it as unknown.

Select a distribution and choose **Open terminal**, or pin it for quick access
under **Workspaces** in the GhostD tray menu. Pins survive restart and can
be removed even after a distribution is uninstalled. A terminal request may
start that distribution; it does not change the default. Refresh the page to
check its running state. On a PC without WSL, the other GhostD features work
normally. GhostD never installs WSL. Use the [official setup guide](https://learn.microsoft.com/windows/wsl/install)
if you want to set it up yourself.

### Install, upgrade and rollback

The installer sets up ghost|D for the current user only; it never asks for
administrator rights. With **Start with Windows** left ticked, the only
startup change is one value under
`HKCU\Software\Microsoft\Windows\CurrentVersion\Run` that launches
`GhostD.exe --startup`. At sign-in ghost|D starts in the tray and draws the
desktop widgets, bar, dock and wallpaper without opening the Studio window.
Click the tray icon or launch ghost|D normally to open Studio.

To upgrade, quit ghost|D from the tray and run the new setup. The installer
also sends `GhostD.exe --exit` first, so a running copy closes cleanly before
its files are replaced. Shortcuts and the startup choice from the previous
install are kept. Settings in `%LOCALAPPDATA%\GhostD` are never deleted by an
install or upgrade. The portable ZIP works the same way: extract it into a
fresh folder and run the new executable. Keep the previous executable or
installer until you are satisfied.

0.9.2 changes no profile format. It reads existing 0.9.1 and 0.9.0 `desk.xml`,
`wallpapers.xml` and `bar-dock.xml` unchanged. For a clean rollback, uninstall
0.9.2 and extract the previous portable ZIP of your choice; your settings stay
in place. If you only used the portable ZIP, just run the older `GhostD.exe`.

To uninstall an installed copy, open **Settings → Apps → Installed apps →
ghost|D → Uninstall**, or use **Uninstall GhostD** in the Start Menu folder.
The uninstaller asks a running ghost|D to exit, then removes the program
files, shortcuts, Apps entry and startup value. Your `%LOCALAPPDATA%\GhostD`
settings stay unless you delete that folder yourself.

To verify a download, compare its SHA-256 hash with the matching line in
`GHOSTD-0.9.2-SHA256SUMS.txt`, for example
`Get-FileHash -Algorithm SHA256 -LiteralPath .\GhostD-Setup-0.9.2.exe`.
Release builds are not code-signed yet, so Windows SmartScreen may show an
unknown-publisher prompt; the checksum lets you confirm the file came from
this release. See [release verification](docs/RELEASE-VERIFICATION.md) for
checks and limits.

#### Silent install

For a scripted per-user install, run
`GhostD-Setup-0.9.2.exe /VERYSILENT /SUPPRESSMSGBOXES /NORESTART`.
Add `/MERGETASKS="!desktopicon,!autostart"` to skip the desktop shortcut or
the startup entry, or `/DIR="D:\Apps\GhostD"` to choose another folder.
`/LOG="install.log"` writes an Inno Setup log. The uninstaller accepts the
same `/VERYSILENT /SUPPRESSMSGBOXES /NORESTART` switches.

## Set up a desk

1. Switch on the widgets you want. Select a name to get its controls.
2. Drag a widget in the preview or on the desktop. Hold Shift while dragging to skip snapping. For fine adjustments, press Ctrl and an arrow key. Add Shift for a larger step.
3. Set the size, lock the position or pin the widget above other apps. Pinning leaves the editor accessible while you work.
4. Press Ctrl+S to name a layout. **Layouts** also has Starter, Focus and Performance. **Undo layout** brings back the previous arrangement.

**ScreenStats** has a top bar, a desktop card, a compact strip and a music bar. Both performance strips show screen FPS, CPU and GPU load, and both temperatures. The top bar adds RAM, date and time. FPS refreshes twice a second. The strips pass clicks through by default. Move them in the preview or switch off **Click through**. The tray menu can switch modes while the editor is closed.

With **Click through** on, pointing at the top bar, compact strip or music bar fades it back. Hold the pointer there for one second to open the full view: CPU, GPU, memory and peak rows, or the music controls. Move away and it collapses again. The music bar only takes clicks while its **Previous**, **Play/Pause** and **Next** buttons are open. The bar follows Windows light, dark and high-contrast settings. RAM turns amber at 85% or more; temperatures warm at 80 °C CPU and 75 °C GPU and turn red at 90 °C and 85 °C. The expanded view labels them **Temp!** and **Temp!!**. Hover the tray icon for the time and memory use; while music mode is on, the tray menu also has the three playback buttons.

**Tide Clock** marks the day's progress along the bottom edge. **System Pulse** shows processor load and physical memory. **Focus Timer** runs a 25-minute session. **Now Playing** uses the controls offered by the active Windows media session.

Close the editor to keep widgets running. Click the tray icon or run the EXE again to reopen it. **Quit** closes the whole app.

## Add a Rainmeter skin

Choose **Widgets → + Add skin** or drop a local `.rmskin`, `.zip` or `.ini` on the desk. GhostD shows the first usable widget and lists the others below the five built-in widgets. For example, importing Mond adds separate switches for Clock, Player and Recycle Bin. Hover over the import message for skipped items.

Keep the original file and any loose resources in place. Select a skin to resize, pin, lock or **Reload** it after an edit. **Remove skin** removes that entry from GhostD and its saved layouts. It leaves your files alone. A `.gdesk` export stores placement IDs only. Imported widgets need the original GhostD profile to match those IDs.

`[Variables]`, nested `#Variables#`, `@Include` files and `#@#` resource paths are expanded before meters are drawn. Calc, String and Time measures can supply numbers and text to a meter. If you edit or move a file, click **Reload**.

GhostD draws supported String, Image, Shape and Bar meters itself. It reads local resources and can use the clock, CPU, memory, Windows media session, Recycle Bin and audio output level. Bass Beat uses recent volume peaks for the bars. It cannot separate frequency bands. GhostD skips WebParser skins such as Mond Weather and does not run Lua, bundled DLLs, executables or Rainmeter commands. You can add up to 24 configurations and open packages up to 64 MB.

## Taskbar styling

Open **Taskbar**. Styling is off by default. Pick a state under **Appearance**
(Always, Maximised window, Start menu open, Search open, Task View open, Any
window open, Desktop focused or Battery saver), tick its trigger if it has
one, then choose Original, Clear, Acrylic, Opaque or Blur with its own tint
preset or hex colour and opacity. **Top line** and **Match my accent** remain
shared. **Preview for 10 seconds** shows the selected state without changing
the saved switch.

- **States and compatibility:** every state can keep its own look. A 0.8.0
  profile loads with the same behaviour: existing Maximised, Start, Desktop
  and Battery looks inherit the shared tint and opacity, and the new Search,
  Task View and Any-window triggers start off. Flat legacy fields in
  `desk.xml` stay in sync for older builds.
- **Optional triggers:** Search, Task View and Any-window are off by default.
  They use conservative window-class, title, visibility and cloak checks and
  skip GhostD's own, shell and desktop windows. If a Windows build changes
  those window classes, a trigger simply does not fire; it never guesses.
- **App rules:** up to 32 ordered rules apply to the Maximised and Any-window
  states. Match on process name (`.exe` optional), window class or exact
  window title; matching is trimmed and case-insensitive, and values are
  1–128 characters. A rule can override mode, tint and opacity or **Ignore**
  that window for the trigger. First matching rule in list order wins;
  Start and Desktop appearances still take priority. Rules only read open
  window facts through Windows window queries and process names. Window
  titles stay in memory and are never logged; only text you type into a rule
  is saved in `desk.xml`.
- **Limit:** real-desktop checks for these taskbar states, Search, Task View,
  Any-window, app rules and helper restore remain **NOT RUN**; CI covers the
  model, triggers and rules with synthetic window facts. See
  [release verification](docs/RELEASE-VERIFICATION.md).

## Bar & Dock

**Bar & Dock** adds two optional surfaces on your main display. Both start off. **Preview for 10 s** shows them on the desktop without saving anything or moving other windows.

- **Status bar:** sits along the top edge. On the left are the ghost|D menu, the front app name and **Go** shortcuts for common folders. **Window** tiles the front app to a half, quarter, centre or maximized layout; **Switch** lists open windows. The right side has a focus timer, music line, network, volume, battery, control centre and date or clock. Choose Small, Medium or Large and Charcoal, Porcelain or the widget accent. **Show seconds** and **12-hour clock** change the clock format.
- **Dock:** sits on the bottom, left or right edge. Built-in icons open File Explorer, Apps, Downloads and Recycle Bin. **+ App** and **+ Folder** pin up to 16 local shortcuts, or drop them on the dock. Clicking a running app brings its window forward or restores it instead of opening a second copy. Right-click to launch, reorder or unpin a shortcut, or pin a running app. Hover magnification follows the pointer and stops when you leave. Adjust **Icon size**, **Hover zoom** and **Edge gap**; turn off running apps, open-app dots or built-in icons if you prefer a slimmer strip.
- **Fixed or auto-hide:** a fixed top bar asks Windows to keep the work area below it, so maximized windows and existing ScreenStats widgets move down. **Auto-hide** makes a surface an edge overlay that appears at the pointer and returns the work area. Both hide behind fullscreen apps and while the live wallpaper's screen saver is up. Windows keeps its own taskbar.

Settings live in `%LOCALAPPDATA%\GhostD\bar-dock.xml`, separate from your widgets and wallpapers. Turning both switches off restores the normal desktop. Pins only launch when you click them; leaving **Start with Windows** on only starts ghost|D itself at sign-in.

## Readings and layouts

Screen FPS counts visible changes on the primary display outside the ScreenStats rectangle. It can drop to zero on a still desktop. It does not measure an individual game's render rate. CPU temperature uses a supported Intel sensor and GPU readings use a supported NVIDIA driver. A dash means the reading is unavailable.

The counter takes one snapshot every half second. It reads DXGI's accumulated frame count for that window and compares one frame to confirm visible changes, rather than acquiring and comparing every presented frame. On a synthetic 140 fps animation the check cost about 4.5% of one core instead of 11–14%.

Settings and named layouts live in `%LOCALAPPDATA%\GhostD\desk.xml`. Export a `.gdesk` file to move a layout to another PC. It stores the widget choices, colours, positions and display settings. Import applies it immediately; use **Save layout** to keep a named copy.

## Live wallpapers

1. Open **Wallpapers** and choose **Ghats at dusk**, drop a file, or add an HTTPS link. **Preview** plays it inside Studio. **Apply to desktop** puts it behind the icons. **Turn off** reveals your Windows background again.
2. Use **Placement** for one wallpaper per display, a copy on every display, or one canvas spanning them. Set **Fill** to crop, **Fit** to keep the whole frame, or **Stretch** to fill without cropping.
3. Choose the fullscreen, maximized, battery and app rules you need. Playback is muted by default. **Library rotation** still cycles favourites first, or other imported wallpapers if none are marked, on its old global timer.
4. **Display playlist** rotates the selected display on its own interval (1, 5, 15, 30 or 60 minutes; **Playlist off** by default). With **Per display** placement each display has its own playlist; **Duplicate** shares one playlist and **Span** keeps one playlist across the spanned desktop. Choose a library item, press **Add selected**, reorder with **Up**/**Down** or remove it, and tick **Shuffle order** for a seeded deterministic shuffle. A playlist holds up to 32 wallpapers and there are up to 16 playlist slots.
5. Rotation advances only while the wallpaper is playing and not paused, locked, on battery with that rule on, or paused by an app rule. Items whose file is missing are skipped, a display whose next item is already showing is not reloaded, and only the display that changes is refreshed. Windowed app wallpapers and the built-in scene cannot join a playlist. A failed wallpaper player keeps its error message, retries once after two seconds unless paused or off, then stops retrying.

Pictures, GIFs and Windows-supported video formats work locally. Local videos of 1440p or larger (`.mp4`, `.m4v`, `.mov`) play through the installed Microsoft Edge WebView2 Runtime, which uses much less memory for 4K decoding than the native WPF player; smaller videos stay on the native player. If the browser engine is missing, cannot decode the file or does not start within ten seconds, the same video switches back to the native player automatically. Local HTML, HTTPS pages, direct web-video links, `.webm`/`.mkv` videos and single-pass `.frag` shaders use WebView2 as well. GLSL files use `mainImage`, `iResolution`, `iTime`, `iFrame` and `iMouse`. Trusted local HTML and shaders can opt in to the `ghostd:pointer` event or `ghostd:readings` (time, CPU, GPU, RAM and audio peak). Local web projects should keep their assets in the same folder. Media decoding and site playback depend on the installed codecs and the site.

**Add app** supports a trusted, normal windowed EXE. It asks before running the app and closes that instance when the wallpaper stops. Apps cannot run from a ZIP, from the command line, or automatically after restarting GhostD. Video, web and application wallpaper are independent of the existing taskbar switch.

The library is in `%LOCALAPPDATA%\GhostD\wallpapers.xml`. **Export ZIP** makes a GhostD package from supported entries. For HTML with supporting files, keep them together in a package. GhostD can import data-only ZIPs with `ghost-wallpaper.json` or `LivelyInfo.json`. Existing standalone media is referenced at its original location. Removing an entry takes it out of the library without deleting the original.

`GhostD.exe --saver` opens the fullscreen saver. It exits on input. The idle saver in Studio stays off until you choose a timeout. `GhostD.exe --startup` starts hidden for the sign-in entry, `--exit` asks a running copy to quit cleanly, and a plain launch opens Studio (or wakes the copy that is already running).

With GhostD already open, a script can call `GhostD.exe --wallpaper apply "C:\Wallpapers\rain.mp4"` or `--wallpaper apply ridge`. Other commands are `pause`, `play`, `off`, `next`, `volume 0` through `volume 100`, `seek 0` through `seek 100`, `layout PerDisplay|Duplicate|Span`, and `capture "C:\Wallpapers\frame.png"`. Capture creates a new file.

## Privacy and security

GhostD stores settings locally and has no telemetry or automatic updater. A web wallpaper can make network requests because it runs in WebView2, just as it would in a browser. Read [PRIVACY.md](PRIVACY.md) for the exact paths and network behaviour, and [SECURITY.md](SECURITY.md) for the trust model and the private reporting link.

The taskbar helper is the most invasive optional part: it loads a DLL into Explorer's taskbar thread while styling is enabled and restores the saved brushes on stop or exit. Leave it off if you do not need it. Optional taskbar app rules are local data in `desk.xml`; window titles read for matching are not logged, and a title is only stored when you type it into a rule. Wallpaper playlists are stored in `wallpapers.xml` as library item ids, intervals and shuffle settings.

## Build

On 64-bit Windows with .NET Framework 4.8, run this from the project folder in Windows PowerShell:

```powershell
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\Build.ps1 -Run
```

The output is `dist\GhostD.exe`. The build embeds the views and renders the icon from `src\Mark.xaml`. The desktop windows and their miniatures share `src\Faces.xaml` and a single set of readings. `src\Desk.cs` handles placement and layout files.

To build the installer, install [Inno Setup](https://jrsoftware.org/isdl.php) 6.7 or newer (CI uses the pinned 6.7.3 release) and run:

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Build-Installer.ps1 -Executable .\dist\GhostD.exe -OutputFolder .\staging
```

This writes `staging\GhostD-Setup-<version>.exe` from `installer\GhostD.iss` and `installer\GhostD.ico`. Pass `-InnoSetup <path to ISCC.exe>` if the compiler is not on `PATH`, and `-ChecksumFile staging\GHOSTD-0.9.2-SHA256SUMS.txt` to write its SHA-256 line. `tests\Test-Installer.ps1` exercises a silent install, shortcuts, startup value, running `--startup`/`--exit` (with `-LaunchTest`) and uninstall cleanup. It refuses to run if a real GhostD startup entry, shortcut or install is already present.

The native taskbar helper is already built and included as `src\native\GhostDTaskbar-0.4.dll`. 0.9.2 does not change it. Rebuilding it is only needed when its C++ source changes. `src\native\build.ps1` expects `zig.exe` and `cppwinrt.exe`; set `GHOSTD_ZIG` and `GHOSTD_CPPWINRT`, or pass `-Zig` and `-CppWinrt`.

The synthetic test scripts run without a desktop: `tests\Test-Workspaces.ps1`, `tests\Test-Taskbar.ps1` and `tests\Test-Wallpapers.ps1`. CI runs all three, builds and checks the staged portable ZIP, compiles the installer and runs the installer smoke test, including a hidden `--startup` launch followed by `--exit`. Real desktop sign-in and interactive installer acceptance for 0.9.2 still need an isolated Windows profile; see [release verification](docs/RELEASE-VERIFICATION.md).

The [Microsoft WebView2 SDK notice](src/web/LICENSE.txt) is included in the source and embedded in the executable. The SDK version is 1.0.4402.50; only the x64 loader and the .NET Core/WPF interop assemblies are included. GhostD uses the WebView2 Runtime already installed on Windows.

## Status

0.9.2 builds on Windows CI as version 0.9.2.0, and synthetic tests cover the taskbar state/trigger/rule model (89 checks), wallpaper playlists, watchdog and video player choice (105 checks) and the existing Workspaces suite (26 checks). The installer smoke test checks the setup version, checksum, silent per-user install, installed files, desktop and Start Menu shortcuts, the hidden startup entry, runnable `--startup`/`--exit` and full uninstall cleanup. For the 4K video memory change, isolated probes on the development laptop measured the native player at about 850–950 MB private memory for a 4K clip versus about 390–410 MB across the WebView2 process tree for the same file; real desktop playback through the new WebView2 route was not exercised in an isolated test session. Real-desktop checks for the installer wizard, Windows sign-in startup, the taskbar states, Search, Task View, Any-window, app rules, helper restore, multi-display playlist rotation, failure retry and the native fallback timeout are **NOT RUN** on this build because no isolated desktop session was available; see [release verification](docs/RELEASE-VERIFICATION.md). Earlier builds were exercised on one 1920×1080 laptop at 125% scaling; touch, Narrator traversal and an Explorer restart while taskbar styling is active still need hardware testing.

## License

MIT. See [LICENSE](LICENSE). The bundled WebView2 SDK keeps its own notice in [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).

ghost|D is not affiliated with Microsoft, Rainmeter or any other product named in these notes.

Built by [Devraj Arun Sodage](https://github.com/devsodage7).
