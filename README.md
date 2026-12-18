# ghost|D

A portable Windows desktop studio for widgets, live wallpapers, a status bar and a dock.

[![Release](https://img.shields.io/github/v/release/devsodage7/GhostD?display_name=tag&sort=semver)](https://github.com/devsodage7/GhostD/releases/latest)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](LICENSE)
[![Platform](https://img.shields.io/badge/platform-Windows%2010%20%7C%2011%20x64-0078D6)](#requirements)
[![Build](https://github.com/devsodage7/GhostD/actions/workflows/build.yml/badge.svg)](https://github.com/devsodage7/GhostD/actions/workflows/build.yml)

ghost|D is a single `GhostD.exe` built with WPF on .NET Framework 4.8. It does not install a service, add a startup entry or send telemetry. Every surface is opt-in and can be switched off again.

## Download

Get the latest portable build from [Releases](https://github.com/devsodage7/GhostD/releases/latest). Unzip it and run `GhostD.exe`; there is no installer. The release zip contains the executable, this README, the license and the third-party notices.

### Requirements

- Windows 10 or Windows 11, x64.
- .NET Framework 4.8, included with current Windows releases.
- Microsoft Edge WebView2 Runtime for HTML, web-video and shader wallpapers. It is already present on most Windows 11 systems.
- No Rainmeter, ScreenStats or wallpaper-engine runtime is required.

## What it does

- **Widgets:** ScreenStats bar, card, compact strip and music bar, plus Tide Clock, System Pulse, Focus Timer and Now Playing. Arrange them in the live preview or directly on the desktop.
- **Bar & Dock:** an optional top status bar and an edge dock with app shortcuts, running dots, window actions, a window switcher, volume, battery, network, focus timer, music controls and a control centre.
- **Live wallpapers:** pictures, GIFs, video, local HTML, HTTPS pages, WebGL shaders and a fullscreen saver. Playback can pause for fullscreen apps, maximized windows and battery use.
- **Skin import:** local Rainmeter-style `.ini` files and `.rmskin` / ZIP packages with variables, includes and a supported set of String, Image, Shape and Bar meters. No Lua, plugin DLLs or WebParser.
- **Taskbar styling:** optional Clear, Acrylic, Opaque and Blur appearances with dynamic rules. Off by default. The helper restores the stock taskbar when styling stops.
- **Portable settings:** widgets, layouts, wallpapers and bar/dock options live under `%LOCALAPPDATA%\GhostD`. Nothing is written into the Windows installation folder.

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

### Upgrade and rollback

Quit GhostD via the tray. Back up `%LOCALAPPDATA%\GhostD` if you want a
recovery copy, then extract the verified portable ZIP into a new folder and
run the new executable. The new `workspaces.xml` is separate from existing
settings; no profile migration is required. Keep the previous executable
until you are satisfied. To roll back, quit the new version and run
[GhostD v0.7.0](https://github.com/devsodage7/GhostD/releases/tag/v0.7.0);
it ignores the new workspace preferences.

To verify a download, compare the SHA-256 value in the release's checksum
file with `Get-FileHash -Algorithm SHA256 -LiteralPath .\GhostD-0.8.0-win-x64.zip`.
See [release verification](docs/RELEASE-VERIFICATION.md) for checks and limits.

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

## Bar & Dock

**Bar & Dock** adds two optional surfaces on your main display. Both start off. **Preview for 10 s** shows them on the desktop without saving anything or moving other windows.

- **Status bar:** sits along the top edge. On the left are the ghost|D menu, the front app name and **Go** shortcuts for common folders. **Window** tiles the front app to a half, quarter, centre or maximized layout; **Switch** lists open windows. The right side has a focus timer, music line, network, volume, battery, control centre and date or clock. Choose Small, Medium or Large and Charcoal, Porcelain or the widget accent. **Show seconds** and **12-hour clock** change the clock format.
- **Dock:** sits on the bottom, left or right edge. Built-in icons open File Explorer, Apps, Downloads and Recycle Bin. **+ App** and **+ Folder** pin up to 16 local shortcuts, or drop them on the dock. Clicking a running app brings its window forward or restores it instead of opening a second copy. Right-click to launch, reorder or unpin a shortcut, or pin a running app. Hover magnification follows the pointer and stops when you leave. Adjust **Icon size**, **Hover zoom** and **Edge gap**; turn off running apps, open-app dots or built-in icons if you prefer a slimmer strip.
- **Fixed or auto-hide:** a fixed top bar asks Windows to keep the work area below it, so maximized windows and existing ScreenStats widgets move down. **Auto-hide** makes a surface an edge overlay that appears at the pointer and returns the work area. Both hide behind fullscreen apps and while the live wallpaper's screen saver is up. Windows keeps its own taskbar.

Settings live in `%LOCALAPPDATA%\GhostD\bar-dock.xml`, separate from your widgets and wallpapers. Turning both switches off restores the normal desktop. Pins only launch when you click them, and nothing is started automatically at sign-in.

## Readings and layouts

Screen FPS counts visible changes on the primary display outside the ScreenStats rectangle. It can drop to zero on a still desktop. It does not measure an individual game's render rate. CPU temperature uses a supported Intel sensor and GPU readings use a supported NVIDIA driver. A dash means the reading is unavailable.

The counter takes one snapshot every half second. It reads DXGI's accumulated frame count for that window and compares one frame to confirm visible changes, rather than acquiring and comparing every presented frame. On a synthetic 140 fps animation the check cost about 4.5% of one core instead of 11–14%.

Settings and named layouts live in `%LOCALAPPDATA%\GhostD\desk.xml`. Export a `.gdesk` file to move a layout to another PC. It stores the widget choices, colours, positions and display settings. Import applies it immediately; use **Save layout** to keep a named copy.

## Live wallpapers

1. Open **Wallpapers** and choose **Ghats at dusk**, drop a file, or add an HTTPS link. **Preview** plays it inside Studio. **Apply to desktop** puts it behind the icons. **Turn off** reveals your Windows background again.
2. Use **Placement** for one wallpaper per display, a copy on every display, or one canvas spanning them. Set **Fill** to crop, **Fit** to keep the whole frame, or **Stretch** to fill without cropping.
3. Choose the fullscreen, maximized, battery and app rules you need. Playback is muted by default. **Library rotation** cycles favourites first, or other imported wallpapers if none are marked. The tray has quick pause, next, off and screen saver controls.

Pictures, GIFs and Windows-supported video formats work locally. Local HTML, HTTPS pages, direct web-video links and single-pass `.frag` shaders use the installed Microsoft Edge WebView2 Runtime. GLSL files use `mainImage`, `iResolution`, `iTime`, `iFrame` and `iMouse`. Trusted local HTML and shaders can opt in to the `ghostd:pointer` event or `ghostd:readings` (time, CPU, GPU, RAM and audio peak). Local web projects should keep their assets in the same folder. Media decoding and site playback depend on the installed codecs and the site.

**Add app** supports a trusted, normal windowed EXE. It asks before running the app and closes that instance when the wallpaper stops. Apps cannot run from a ZIP, from the command line, or automatically after restarting GhostD. Video, web and application wallpaper are independent of the existing taskbar switch.

The library is in `%LOCALAPPDATA%\GhostD\wallpapers.xml`. **Export ZIP** makes a GhostD package from supported entries. For HTML with supporting files, keep them together in a package. GhostD can import data-only ZIPs with `ghost-wallpaper.json` or `LivelyInfo.json`. Existing standalone media is referenced at its original location. Removing an entry takes it out of the library without deleting the original.

`GhostD.exe --saver` opens the fullscreen saver. It exits on input. The idle saver in Studio stays off until you choose a timeout.

With GhostD already open, a script can call `GhostD.exe --wallpaper apply "C:\Wallpapers\rain.mp4"` or `--wallpaper apply ridge`. Other commands are `pause`, `play`, `off`, `next`, `volume 0` through `volume 100`, `seek 0` through `seek 100`, `layout PerDisplay|Duplicate|Span`, and `capture "C:\Wallpapers\frame.png"`. Capture creates a new file.

## Privacy and security

GhostD stores settings locally and has no telemetry or automatic updater. A web wallpaper can make network requests because it runs in WebView2, just as it would in a browser. Read [PRIVACY.md](PRIVACY.md) for the exact paths and network behaviour, and [SECURITY.md](SECURITY.md) for the trust model and the private reporting link.

The taskbar helper is the most invasive optional part: it loads a DLL into Explorer's taskbar thread while styling is enabled and restores the saved brushes on stop or exit. Leave it off if you do not need it.

## Build

On 64-bit Windows with .NET Framework 4.8, run this from the project folder in Windows PowerShell:

```powershell
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\Build.ps1 -Run
```

The output is `dist\GhostD.exe`. The build embeds the views and renders the icon from `src\Mark.xaml`. The desktop windows and their miniatures share `src\Faces.xaml` and a single set of readings. `src\Desk.cs` handles placement and layout files.

The native taskbar helper is already built and included as `src\native\GhostDTaskbar-0.4.dll`. Rebuilding it is only needed when its C++ source changes. `src\native\build.ps1` expects `zig.exe` and `cppwinrt.exe`; set `GHOSTD_ZIG` and `GHOSTD_CPPWINRT`, or pass `-Zig` and `-CppWinrt`.

The [Microsoft WebView2 SDK notice](src/web/LICENSE.txt) is included in the source and embedded in the executable. The SDK version is 1.0.4402.50; only the x64 loader and the .NET Core/WPF interop assemblies are included. GhostD uses the WebView2 Runtime already installed on Windows.

## Status

The first public build, 0.7.0, was exercised on one 1920×1080 laptop at 125% scaling, including the bar, dock, wallpaper, skin import and taskbar helper. Multi-monitor layouts, touch, Narrator traversal and an Explorer restart while taskbar styling is active still need hardware testing.

## License

MIT. See [LICENSE](LICENSE). The bundled WebView2 SDK keeps its own notice in [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).

ghost|D is not affiliated with Microsoft, Rainmeter or any other product named in these notes.

Built by [Devraj Arun Sodage](https://github.com/devsodage7).
