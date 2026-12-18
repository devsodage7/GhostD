# Desktop tests and design notes

## What the widget needs

The desktop has two different jobs. It has to stay readable from a normal working distance, and it has to be easy to rearrange without exposing every open window. A miniature working area can solve the second problem if the preview and the real widgets use identical coordinates.

- **Observed in the previous build:** the catalogue could be open while another process owned the visible windows. Closing one program didn't necessarily stop the other. Some controls led out of the studio entirely. The new build should own its windows, menus, settings and lifetime.
- **Observed on the development laptop:** the 1920 × 1080 display reported a 1536 × 864 work area in logical units at 125% scaling. Use that work area for placement and physical pixels for the frame sampler.
- **Observed in Devraj's ScreenStats project:** the frame sampler compares visible changes on the GPU. It accepts a rectangle to exclude. A temperature request can take seconds, so an unavailable sensor must not hold up the clock, CPU load or frame counter.
- **Design decision:** keep the readings in memory. The same numbers and views should drive the studio and the desktop. Layout files need only positions, display options and widget names.

## Checks on 0.3

- **Verified:** the initial setup opens three widget windows. A 16-unit move on the map also moved the desktop bar by 16 units. Locking its position blocked the next move. At 125%, a 267 × 35 compact strip rendered at 267.2 × 35.2 logical units after rounding to physical pixels.
- **Verified:** all four ScreenStats views opened. The top bar passed clicks through; the card accepted them. The clock, processor and memory bars, and temperatures rendered with live readings. Now Playing opened independently. The timer counted down and reset to 25:00.
- **Verified:** switching to Focus showed the clock and timer. Performance left just the compact strip. Undo restored the previous selection. Saving and reloading the local profile preserved a named layout. An exported layout retained the accent and placements; importing an out-of-range scale failed.
- **Verified:** all five controls fit at 942 × 630 and 1140 × 766. Closing the editor kept the desktop running, restored the pinned bar above other windows and left the tray command available to reopen the editor.
- **Verified in the distribution folder:** the 154 KiB executable opened the editor and three widgets in one process. Launching it again restored the hidden editor. Quit returned exit code 0, and the next launch showed live FPS, CPU, GPU, temperature and memory readings. The unpinned windows sat between the editor and the Windows desktop.

## Checks on the ScreenStats bar modes

Tested on 15 December 2026 at 125% scaling (1920 × 1080 display, 1536 × 864 logical work area). The bar faces are drawn inside `ghost|D`; no Rainmeter or ScreenStats process was running.

- **Bar, compact, card, music windows:** the top bar opened at 660 × 53 physical pixels at (630, 15) with click-through on. Holding the pointer for about 1.25 seconds expanded it to 660 × 175 with header, CPU/GPU loads and temperatures, peak row and used/free/total memory; leaving collapsed it to 660 × 53. The compact strip opened at 334 × 44, expanded to 660 × 175 centred on the same top edge, and returned to 334 × 44. The card opened at 378 × 259, accepted clicks and showed live FPS, CPU, GPU and memory. The music bar opened at 506 × 53, faded on hover, expanded to 506 × 170 and removed click-through while open.
- **Music transport with a real media session:** with a local Edge test page playing a generated 60-second track, the bar showed the title, artist and Playing/Paused state. Clicking the expanded Prev/Next buttons changed tracks between two test tracks and updated the bar. The centre button paused and resumed playback in Edge. Hovering faded the collapsed bar; moving away collapsed it again and restored click-through.
- **Tray and accessibility:** the window's UI Automation name was `ScreenStats · Music bar` and its help text updated during playback and after pausing once refreshed every clock tick. A synthetic harness checked the tray tooltip (time and `RAM: 12.3/16.0 GiB (73%)`, 3 lines, under 63 characters), Music mode tooltip, hidden-widgets tooltip, tray mode check marks, transport labels and enabled states, hide/show commands, and the inspector hint text for each mode.
- **Thresholds:** checking the rounded temperature shown on screen, 79.4 °C stays cool, 79.5 °C shows Temp! (CPU), 89.5 °C shows Temp!! (CPU), 74.5 °C shows Temp! (GPU) and 84.5 °C shows Temp!! (GPU). RAM icon turns amber at 88% and stays normal at 73%; 84% is below the 85% mark. Expanded rows showed 14.0 GiB used, 2.0 GiB free and 16.0 GiB total for a 16 GiB sample.
- **Appearance:** the harness forced dark, light and high-contrast modes and checked the swapped bar brushes, pill colour following the accent, white shadow in light mode, disabled shadow in high contrast, and the tray colour table. It also changed `AppsUseLightTheme` in the current user registry to 1 and back to 0 and confirmed the polling code picked up both changes. In a live run of the installed EXE in Bar mode (pinned, click-through), changing the registry from dark to light and back changed the body pixels from 9,9,11 to 85,84,86 and back to 9,9,11 while the bar stayed at 630, 15, 660 × 53, Topmost and click-through.
- **Render review:** offscreen renders of Bar, BarOpen, Compact, CompactOpen, MusicBar, MusicBarOpen and Card were reviewed in dark, light and high-contrast colours. Long music titles wrap in the expanded panel and ellipsize in the bar; buttons disable when no session is available. The final harness run reported 390 passing checks and 0 failures. The original `desk.xml` was restored after testing (Bar mode, ScreenStats visible, Pinned).

### ScreenStats 0.2.0 update

**Observed:** [main at a7659bd](https://github.com/devsodage7/ScreenStats/commit/a7659bd33aef65a511d2d75be216211f9b31feec) sets the base scale to 85%. At 100% the three strips are 408, 264 and 306 pixels wide. Compact shows both temperatures alongside load. The reference updates the bar every half second and checks a stationary pointer every 85 ms. The last release tag is still v0.1.0.

## Taskbar appearance: public behaviour and host constraints

Tested and probed on 15 December 2026 on the same laptop. The OS reports Windows 10 Home Single Language 26H2, build 26300.10251, with `Windows.UI.Xaml.dll`, `Taskbar.dll` and `Taskbar.View.dll` (2610.27000.0.0) loaded in `explorer.exe`. The primary `Shell_TrayWnd` was `0x10154`, owned by explorer PID 11308, at physical `0, 1078 1920 x 60` (60 px at 125% scaling). `Windows.UI.Xaml.winmd` is present in `C:\Windows\System32\WinMetadata`.

- **Public feature set (TranslucentTB):** Normal, Opaque, Clear, Blur and Acrylic appearances; a tint colour and alpha per appearance; dynamic rules for desktop, visible window, maximised window, Start menu and battery saver; tray and settings controls; optional top line and window rules. The project's issue #1453 reports that on build 26300.9974 the 2026.4 release renders solid black in every mode because it only replaces the XAML brush.
- **Why a helper is required:** on this build the taskbar background is drawn by the XAML island inside Explorer, not by a plain `SetWindowCompositionAttribute` accent. A separate process cannot replace that brush. ClearBar's public source confirms the working shape: a small DLL is loaded into the taskbar UI thread, initialises the XAML diagnostics TAP from `Windows.UI.Xaml.dll`, tracks the `BackgroundFill` and `BackgroundStroke` shapes under `Taskbar.TaskbarBackground`, and makes the fill transparent. The visible colour or blur then comes from a window accent, or from a XAML `AcrylicBrush` for real acrylic.
- **ClearBar's measured caveat:** Explorer's accent blur and acrylic states render solid black on current Windows 11 builds, so acrylic has to be a XAML `AcrylicBrush` with `BackgroundSource = Backdrop`. ClearBar also patches the `SetWindowCompositionAttribute` imports of `Taskbar.dll`, `Taskbar.View.dll` and `explorer.exe` while customisation is active, so Explorer cannot immediately overwrite the accent. On exit it restores the saved brush values, disables the accent and posts `WM_DWMCOMPOSITIONCHANGED` so Explorer repaints its stock look.
- **Independent design for ghost|D:** the helper remains a private implementation detail embedded in `GhostD.exe`. It uses our own registered messages, control-window class, CLSID and protocol version. The host extracts the DLL under `%LOCALAPPDATA%\GhostD\native`, loads it, installs a thread-specific `WH_CALLWNDPROC` hook only long enough to initialise the taskbar thread, and talks to the resulting message-only control window. The helper watches the host process and restores the taskbar if the host disappears. Styling is off by default; the `desk.xml` profile keeps the choice, tint, alpha, line and dynamic rules.
- **Safety boundary:** the hook is only installed while the user has enabled taskbar styling. The DLL never writes to disk except its own bounded diagnostic log, never touches Explorer's files, and never changes the taskbar unless a mode other than Normal is requested. On quit, disable, helper failure or host death the original brush values are restored and Explorer is asked to repaint.

## Checks on 0.4 (16 December 2026)

Tested on the same laptop (Windows 11 26H2 build 26300.10251, Explorer PID 11088, taskbar thread with 4 tracked shapes: `BackgroundFill` and `BackgroundStroke` on two taskbar threads). Studio build 0.4.0.0, single 747,520-byte executable. `desk.xml` was restored to styling off, Clear, `#101114`, alpha 140, hairline on afterwards.

- **Schema and clean start:** a profile without a `<Taskbar>` element loaded and was rewritten with default values; styling stayed off and `ghost|D` did not contact the helper at launch (no log lines). Invalid values are clamped in `TaskbarStyle.Check` (bad enum, malformed tint, alpha outside 0-255).
- **Taskbar tab:** renders at 1425 x 958 and at 1178 x 788 physical (942 x 630 logical at 125%), where the left column scrolls and the Behaviour sidebar stays in place. Toggle off shows "Off - Windows default" with the knob on the left; toggle on shows "On - Clear" with the accent track and knob on the right. The preview stand-in shows the look being configured even while the master switch is off, and follows the effective rule while on.
- **Mode and tint wiring:** selecting Clear, Acrylic, Opaque, Blur and Original sent `set mode 1 tint 8C101114`, `set mode 2 tint 8C444547`, `set mode 3 tint 8C101114`, `set mode 4 tint 00101114` and `set mode 0 tint 8C101114` with the hairline bit. Swatch, alpha (0-100% in five steps), hex commit, hairline and "Match my accent" (`#FFB574`) each produced the matching tint/line in the log and profile. Acrylic lifts the tint 22% toward white on the host so it stays distinct from Clear when the system draws a flat fallback; Blur sends zero tint alpha; the helper forces opaque alpha for Opaque.
- **Ten-second preview:** pressing Preview for 10 seconds applied `set mode 1 tint 8C101114 line 1` and showed "Preview - Clear"; it restored `set mode 0` after about 10.8 seconds, with the switch still Off and `Enabled="false"` saved. Pressing "Stop preview" restored immediately after about 1.4 seconds. The preview button is disabled while styling is on.
- **Dynamic rule:** with "Maximised window" enabled and a throwaway maximised test form in front, the helper received `set mode 3` (Opaque) within one tick and went back to `set mode 1` (Clear) when the form was no longer the foreground maximised window. The closed Start window reports DWM cloak value 2 on this build, and the Start rule only treats an uncloaked, visible Start window as open; the Start rule itself was not toggled during this run.
- **Visible taskbar results (bottom strip, 1920 x 150 physical):** Clear showed the graphite tint over content behind the bar; Acrylic showed the same content under a visibly lighter flat tint (AcrylicBrush on this build does not produce live backdrop blur); Opaque showed a solid graphite bar with no bleed-through; Blur showed the content sharply through a zero-tint bar; Original and switch-off both returned the stock dark bar. Explorer stayed responsive throughout.
- **Restore paths:** toggling off sent `set mode 0`; killing `ghost|D` with `Stop-Process -Force` made the helper's host wait restore the bar within about 0.5 seconds (`set mode 0` in the log with the host gone); the next launch with styling off did not touch the helper.
- **Corrupt profile:** replacing `desk.xml` with broken XML still opened the studio with default settings, showed "Could not read desk.xml. Changes will be saved in a recovery file.", and saved a valid `recovered-<id>.xml` on the first change (taskbar off, layout Starter). The broken input file was left untouched; the recovery file was deleted and the real profile restored.
- **Not yet exercised:** an actual Explorer restart while styling is on. The design path is the one-second tick seeing no helper control window and re-injecting while styling stays enabled; the old v1 helper DLL still pinned in Explorer is also waiting for that restart to be unloaded. Left for a user-approved Explorer restart.

## Live wallpaper study

Target: the route from importing a wallpaper to rendering behind the icons, then pausing, restoring or moving it between displays. The public Lively reference is a shallow, sparse local clone at commit [`bbffe033a85e`](https://github.com/lively-community/lively/tree/bbffe033a85e). This is source evidence. The upstream installer and wallpaper binaries were not run.

### Windows products considered

| Product | Public signal (16 December 2026) | Relevant behavior |
| --- | --- | --- |
| [Wallpaper Engine](https://store.steampowered.com/app/431960/) | 236,958 English Steam reviews | Workshop, scene editor, web/video, multiple displays, game pause |
| [Lively Wallpaper](https://github.com/lively-community/lively) | 20,489 GitHub stars | Local imports, renderers by type, screensavers and playback rules |
| [WinDynamicDesktop](https://github.com/t1m0thyj/WinDynamicDesktop) | 5,079 GitHub stars | Wallpaper changes with the time of day |
| [ScreenPlay](https://screen-play.app/) | Steam and Workshop; count unverified | Video, HTML and reactive scenes, per-display control |
| [DeskScapes](https://www.stardock.com/products/deskscapes/) | Stardock commercial product; count unverified | Image/video backgrounds, playlists and effects |
| [RainWallpaper](https://store.steampowered.com/app/979560/) | Steam listing; count unverified | Video, web and widget-like scenes |
| [Wallpaper Alive](https://store.steampowered.com/app/2003310/) | Steam listing; count unverified | Lightweight library and animated backgrounds |
| [Desktop Live Wallpapers](https://apps.microsoft.com/detail/9NZ370XBFQMG) | Microsoft Store listing; count unverified | Folder-based video wallpaper |
| [DesktopHut](https://www.desktophut.com/) | Public catalogue; count unverified | Downloadable looping videos |
| [MoeWalls](https://moewalls.com/) | Public catalogue; count unverified | Video loops catalogued by subject and resolution |

The first, second, fourth and fifth products were studied in depth. These signals describe different audiences and are not a market-share ranking. Wallpaper Engine documents [fullscreen pause and application rules](https://help.wallpaperengine.io/en/functionality/applicationrules.html). ScreenPlay documents different source types and controls per display. DeskScapes documents playlist timing and separate display targets. In GhostD, import, placement, pause conditions and status belong on the same page.

### Lively path and independent behavior spec

- **Observed, import and export:** [`LibraryViewModel.cs`](https://github.com/lively-community/lively/blob/bbffe033a85e/src/Lively/Lively.UI.Shared/ViewModels/LibraryViewModel.cs#L556) distinguishes a library ZIP from plain media, extracts a ZIP, then adds its metadata to the library. Lines 312–423 show export. The [format wiki](https://github.com/lively-community/lively/wiki/Lively-Wallpaper-File) describes sharing a project in a ZIP. GhostD can read the documented entry point/name for supported data-only projects and export its own portable packages. Unknown types and executable archives must not become runnable imports.
- **Observed, desktop attachment:** [`WinDesktopCore.cs`](https://github.com/lively-community/lively/blob/bbffe033a85e/src/Lively/Lively/Core/WinDesktopCore.cs#L147) distinguishes the legacy WorkerW layout from the newer layered desktop. Lines 285–381 select/launch a renderer for a monitor arrangement. Lines 1037–1076 place the player underneath the icon window. The effects belong to owned windows; losing those windows should reveal the normal desktop. A separate shell integration test must verify icon z-order on this Windows build.
- **Observed, pause logic:** [`Playback.cs`](https://github.com/lively-community/lively/blob/bbffe033a85e/src/Lively/Lively/Core/Suspend/Playback.cs#L71) tracks lock and remote sessions, checks foreground/coverage, and decides whether to pause a single display or all displays. GhostD will check Windows state on its existing one-second tick and apply changes only when state changes. “Paused” means the renderer stops work, not just that its window disappears.
- **Observed, extra surfaces:** the [command interface](https://github.com/lively-community/lively/wiki/Command-Line-Controls) supports applying, seeking, volume, screenshot and screensaver actions. [`ScreensaverService.cs`](https://github.com/lively-community/lively/blob/bbffe033a85e/src/Lively/Lively/Services/ScreensaverService.cs#L195) derives fullscreen views from saved placement. The [application wiki](https://github.com/lively-community/lively/wiki/Application-Wallpaper) requires an explicitly trusted windowed app. The [ML wiki](https://github.com/lively-community/lively/wiki/Machine-Learning) bundles a runtime and separately downloads a depth model; `midas_small.zip` is 62,046,014 bytes. A supplied depth map or parallax scene is not ML inference.

Testable hypotheses: (1) parenting a no-activate, opaque surface below the icon view leaves icons visible and an ordinary window still covers it; if a surface must sit above either, the layer discovery is wrong. (2) The same foreground fullscreen window should pause playback while a smaller window on the same display should not. (3) A corrupt or unsupported import must leave the active wallpaper intact and must never launch code or replace a Windows wallpaper setting.

### GhostD 0.5 checks

- The first WPF window could not take a layered child style on this Windows 11 installation (`SetLayeredWindowAttributes`, error 87). A plain Win32 frame with a WPF child worked. In a live test, Explorer's immediate sibling below `SHELLDLL_DefView` was visible and owned by GhostD. **Off** destroyed the frame and revealed the ordinary desktop.
- Verified a BMP, the built-in scene, AVI and H.264 MP4. A two-frame GIF changed captured pixels during playback; repeated captures stayed identical while paused. Live CLI pause, resume and scene capture worked.
- Verified a local HTML page in the installed browser runtime through Studio and saved its frame as a PNG. A final STA preview probe also rendered local HTML, a single-pass GLSL shader and a VP9 WebM. For browser video, the wrapper page and local media use different virtual hosts so the wrapper can be served independently of folder mapping. A Lively data ZIP with an inner media path imported and rendered. A ZIP with a missing main file was rejected while the previous wallpaper remained active.
- An independently generated windowed test EXE did not start before approval. After approval it appeared in the managed wallpaper session; turning wallpaper off terminated the test process. This does not certify every Unity, Godot or other game window.
- The distribution executable rebuilt with warnings treated as errors. Six test entries were removed through GhostD's library command; the user's selected wallpaper and enabled state were preserved.
- One physical display was available. The multi-display layouts, an actual Explorer restart and battery/remote-session runs are not hardware-verified. No Lively gallery, full plugin API, player-specific filters or ML depth inference was integrated. The app's idle saver and command-line saver do not install a system `.scr`.

### 0.5.1: wallpaper applies but is hidden

The selected 4K H.264 video decoded and produced a frame even while the maximized-app rule was pausing it. After Explorer had restarted, `Progman` had its icon view and the GhostD window, but no wallpaper `WorkerW` child. Requesting the wallpaper layer created a stock `WorkerW` above GhostD's window, covering it.

GhostD now waits for that layer before attaching and keeps its surfaces between the icons and `WorkerW`. A live probe placed its own wallpaper window below `WorkerW` to reproduce the failure. A regular update moved it back above `WorkerW` without a resize, and removal destroyed the test window. Studio now distinguishes an applied wallpaper paused by a rule from a wallpaper that is still being applied.

### 0.5.2: black desktop despite correct window order

**Verified on Windows 11:** a reparented popup could sit in the right place and return a valid video capture while the desktop stayed black. A side-by-side screen test showed the expected colour from a native frame created as a child of the desktop from the start. The same WPF content in a reparented popup stayed black. `src/DesktopSurface.cs` now creates the frame directly on the desktop host.

With the installed build and the saved 4K MP4, Show Desktop exposed the video between the icon view and `WorkerW`. All six screen samples had 3,000 nonblack points. Between successive frames, 133 to 221 points changed by more than 14 combined RGB levels. The wallpaper profile was byte-identical after deployment.

## Adding other Rainmeter skins

**Observed:** `Layouts > Import` only accepts `.gdesk`. The old package inspector counted files but the standalone app has no Rainmeter process to load them.

The [Windows widget comparison](https://mydesktopwidget.com/blog/posts/best-windows-desktop-widget-apps-2026) and [desktop app roundup](https://www.cloudspress.com/revive-your-windows-desktop-the-5-best-third-party-widget-apps) give a shortlist, not an install ranking. Comparable install totals are unverified.

| Product (Windows) | Signal / source | Useful behaviour | Limit for this task |
| --- | --- | --- | --- |
| Rainmeter | Both comparisons | Packaged skins | Plugins may be required |
| BeWidgets | Roundup | Native presets | Limited external catalogue |
| Widget Launcher | Both | Utility library | Own skin format |
| GadgetPack | Both | Individual gadgets | Legacy runtime |
| Seelen UI | Comparison | Resource types | Separate environment |
| DeskDash | Comparison | Local widget folder | HTML input |
| XWidget | Comparison | Visual editing | Different format |
| Themia | Comparison | Shared settings | Curated selection |
| Wallpaper Engine | Comparison | Live background | Widget tied to wallpaper |
| Windows Widgets | Comparison | Simple gallery | Board instead of desktop |

- **Observed:** [Rainmeter installation](https://docs.rainmeter.net/manual/installing-skins/) separates skins, layouts and optional plugins. The [meter options](https://docs.rainmeter.net/manual/meters/general-options/) distinguish `r` from `R`; [resources](https://docs.rainmeter.net/manual/skins/resources-folder/) are shared across a suite.
- **Observed:** [Seelen resources](https://seelen.io/docs/resource-guidelines) distinguish a widget from a theme or plugin. [DeskDash](https://www.desktop-dashboard.com/blog/rainmeter-alternatives) describes per-widget capabilities. GhostD can map a few readings to its own data without running imported code.
- **Observed locally:** Mond contains several INIs sharing fonts, variables and images. Bass Beat has transformed bars, plus Lua and a custom audio plugin. Only the visual configuration and local artwork are useful to this importer.

### GhostD 0.6.0 checks

- **Verified with local packages:** Mond added Clock, Player and Recycle Bin. The import message identified the skipped Weather component. The clock displayed the current weekday, date and time. At 125% scaling its pinned window measured 901 × 191 pixels. All 7,827 high-opacity sample pixels matched the rendered clock within the colour tolerance. The player mapped three transport buttons. Playback in a live media app was not tested.
- **Verified with simulated audio:** Bass Beat drew 120 bars. Raising the test peak from 0 to 0.5 increased the visible pixel count from 37,386 to 169,066. The bars follow output level history, so they do not represent individual frequencies.
- **Verified with an isolated profile:** loose Tide Clock and System Pulse INIs rendered. A ZIP with shared resources loaded. A traversal entry and a configuration without supported meters were rejected. Hiding widgets stopped the audio timer. Reload, duplicate import, layout undo and a new process preserved the expected skin entries and placement. The `.gdesk` export contained placement IDs without local source paths.
- **Verified after deployment:** Windows UI Automation found an enabled, visible **+ Add skin** button on Widgets. Both settings files were byte-identical to their pre-update versions, and the new process owned the wallpaper window between the icon view and WorkerW.

## Status bar and dock

**Verified:** the local MacStatusBarAndDock checkout and the public `HEAD` both point at [1.9.0, 3a1ef9c](https://github.com/BesiktasliSeba/MacStatusBarAndDock/tree/3a1ef9ccc7673bb6c0aea4133b5d3cfb4bb8b573). The existing `docs/RE-FINDINGS.md` in that checkout describes the native iPadOS dependency chain, settings and licensing in sections 1, 5, 11 and 13–14. It is a useful behaviour reference. No iPad build, assets, hooks or third-party code go into GhostD.

**Observed:** the [Windows dock comparison](https://cool-desk.com/blog/best-dock-apps-windows), [LumaBar guide](https://lumabar.xyz/guides/best-dock-for-windows-11), [Doca comparison](https://doca.racoelho.com.br/en/best-docks-for-windows) and [dock list](https://en.wikipedia.org/wiki/List_of_dock_applications) identify these products. Comparable install counts and an exact popularity ranking are unverified. The last column describes the fit for this project.

| Product | Platform / signal | Useful behaviour | Limitation |
|---|---|---|---|
| MacStatusBarAndDock | iPadOS, 42 GitHub stars at review | Menu bar, tiling and magnifying dock | Requires iPadOS |
| Seelen UI | Windows, multiple comparisons | Configurable toolbar and dock | Broad shell replacement |
| MyDockFinder | Windows, Steam and multiple comparisons | Launchers, status items, animations | Paid standalone program |
| Winstep Nexus | Windows, multiple comparisons | Edge placement, hover, auto-hide | Advanced layouts use Ultimate |
| ObjectDock | Windows, [Stardock](https://www.stardock.com/products/objectdock/) | Animated launchers | Separate program |
| RocketDock | Windows, multiple comparisons | Simple shortcut strip | Legacy release |
| Doca | Windows, comparison and [Store](https://apps.microsoft.com/detail/9nhpm85b060h) | Grouped app environments | Paid |
| LumaBar | Windows, vendor guide | Compact launcher | Separate desktop settings |
| Cool Desk | Windows, vendor comparison | Dock and sidebar | Separate app |
| SliderDock | Windows, dock list | Circular shortcut selection | Different interaction model |

- **Observed:** [upstream settings](https://github.com/BesiktasliSeba/MacStatusBarAndDock/blob/3a1ef9ccc7673bb6c0aea4133b5d3cfb4bb8b573/docs/settings.md#settings--dock) give the bar and dock independent hide policies. The dock supports three edges, a wave across neighbouring icons, running dots, downloads and trash. The [Window menu](https://github.com/BesiktasliSeba/MacStatusBarAndDock/blob/3a1ef9ccc7673bb6c0aea4133b5d3cfb4bb8b573/README.md#windows) includes halves, quarters and centring.
- **Observed:** [Seelen](https://seelen.io/apps/seelen-ui/releases/v2.0.0) supports dropping apps and folders to pin. [Nexus](https://winstep.net/news/nexus_dock_v26.6_released.asp) describes hiding on overlap and stable icon positioning. [MyDockFinder](https://store.steampowered.com/app/1787090/MyDockFinder/) ties app launching to desktop controls.
- **Inferred:** a Windows [application desktop toolbar](https://learn.microsoft.com/windows/win32/shell/application-desktop-toolbars) can keep maximized apps below a fixed status bar. An overlay dock can follow the actual work area while keeping the native taskbar available. Explorer, Task Manager, Windows Settings and the current media session already handle several of the upstream utilities.

### GhostD 0.7.0 checks

- **Verified with isolated profiles:** both surfaces start off and `bar-dock.xml` is not created. The **Bar & Dock** tab shows a live preview at 1140 × 766 and 942 × 630 with all controls visible. **Preview for 10 s** showed both surfaces on the real desktop without saving settings or reserving work space. On the 125% display the status bar measured 1920 × 35 pixels at (0, 0) and the bottom dock 560 × 119 at (680, 951); every sampled opaque pixel of both matched the rendered surface.
- **Verified in the preview:** the hover wave raised a dock icon above 1.2× scale and the animation timer stopped once settled. The Studio, Go, Window, Switcher, Clock and Controls menus opened. The volume slider read the endpoint level without changing it.
- **Verified with a test window:** clicking an empty dock slot launched only the fixture executable. Its window was matched by path, the pinned slot showed the running indicator, and **Left half** placed the window at 0, 50–960, 1080 below the reserved bar. Minimizing and clicking the dock restored that window instead of launching a duplicate. The dock also laid out on the left and right edges.
- **Verified reservation:** a fixed Small bar changed the working area from 1080 to 1045 pixels; the Large size changed it to 1030. Widgets moved below the bar without their saved coordinates changing. Auto-hide released the reservation, revealed the bar at the top edge and the dock at the right edge, and turned the surfaces off away from those edges. Switching the bar off restored the work area while the dock stayed. The edge timer stopped after both were off. A new process restored the dock, edge and pin without launching the pinned app.
- **Verified cleanup:** the preview expired back to the saved state without writing a profile. Duplicate pins and scripts were ignored, a folder pin kept its source after unpin and reordering, invalid XML limits were rejected, and disposal restored the work area to 1080 pixels.
- **Verified after deployment:** GhostD 0.6.0 exited gracefully, 0.7.0.0 started with the editor and live wallpaper attached (a full-display GhostD child window under the desktop host), and the **Bar & Dock** navigation and enabled **+ Add skin** button appeared in Windows UI Automation. **+ Add skin** opened the **Add Rainmeter skins** file dialog and closed cleanly. `desk.xml` and `wallpapers.xml` stayed byte-identical and no `bar-dock.xml` existed right after the update.

### GhostD 0.7.0 smoothness pass

- **Observed:** per-frame DXGI acquisition with a GPU pixel compare and blocking `Map` readback kept CPU busy during games and spawned a spinning NVIDIA worker. Polling `Map` without waiting removed the block, and sampling only a batch's first frame removed per-frame shader work.
- **Verified with a synthetic animation (`animmaker`, about 130–145 fps):** the old per-frame sampler used 10.8–14.7% of one core in a 6 s probe and read 126–135 fps. One snapshot per half second using `AccumulatedFrames` plus a single pixel compare read 141–145 fps at 4.2–4.6% CPU; the probe build using the shipped source read 142.2 fps at 4.57% CPU. In a steady 20 s probe the per-frame version averaged 31.6 fps at 6.06% CPU while the new version averaged 43.5 fps at 0.91% CPU.
- **Dock and bars:** hover scale, bounce and slide run as WPF transforms on a custom-drawn dock, with linear scaling while animating and high quality at rest. Rest positions stay at `restStart + pitch / 2 + index * pitch`. Foreground changes update active dots in place and the app list scan runs on a worker thread.
- **Verified after deployment:** the deployed 0.7.0 build sampled a live paused desktop at 6.24% total process CPU over 6 s (probe process 4.5% for the same sampler) and exited cleanly through `--wallpaper quit`. `bar-dock.xml` and `desk.xml` hashes were unchanged across the restart; `wallpapers.xml` kept the same single video, Fill layout, volume 36 and pause flags (the file was rewritten by the previous GUI start with the same displays mapped).
- **Rainmeter variables:** a generated `.rmskin` with `@Include=#@#Vars.inc`, a nested `Greeting=GhostD #Label#`, `#Ink#`, `#BaseSize#`, `#Pad#` and a PNG at `#@#Themes/accent.png` loaded without limited-mode flags. Text, font size, colour, position and image path all expanded; the Calc measure rendered 40 from `#Pad# * 3 + 4`, the String measure rendered the nested label and the Time measure showed the year. A standalone `.ini` expanded its own variables. Re-importing reported “Already added”, while an empty ZIP, a text file and a missing file were skipped safely. Two skin tiles saved and reloaded in a fresh process with the same rendered text, and the real `desk.xml` stayed byte-identical.

**Limits:** one physical display was tested; multi-monitor placement, touch, Narrator announcements and keyboard traversal of every menu were not hardware-verified. The status bar follows the main display only. Dock pins are limited to local `.exe` files and folders; Store app pins and shortcut arguments are not imported. Rainmeter WebParser, Lua, plugin DLLs, executables and unsupported measure types remain unavailable.

## v0.8.0: Workspaces and WSL

Documentation and source review, 18 December 2026. No upstream installers,
scripts or executables were run. WSM revision
[400c0a551d4d956388da1bed64a020b72511f811](https://github.com/HemantKArya/WSM/commit/400c0a551d4d956388da1bed64a020b72511f811).
Upstream compatibility and timing reports are not GhostD measurements.

| Tool | Useful pattern | Limit for GhostD |
| --- | --- | --- |
| [WSM](https://github.com/HemantKArya/WSM/tree/400c0a551d4d956388da1bed64a020b72511f811) | Named guest inventory and attach | Inspection can start its daemon; design reference only |
| [Microsoft WSL](https://learn.microsoft.com/windows/wsl/basic-commands) | Separate discovery and explicit start by name | Localized CLI output and optional Windows components |
| [Windows Terminal](https://learn.microsoft.com/windows/terminal/dynamic-profiles) | Per-distribution WSL launch entries | Profile presence is not a running state |
| [PowerToys Command Palette](https://learn.microsoft.com/windows/powertoys/command-palette/overview) | Keyboard navigation and pinned quick access | General command execution is outside scope |
| [Hyper-V](https://learn.microsoft.com/windows-server/virtualization/hyper-v/checkpoints) | Explicit checkpoints | Provider-specific restore, permissions and storage |
| [Windows Sandbox](https://learn.microsoft.com/windows/security/threat-protection/windows-sandbox/windows-sandbox-overview) | Disposable isolated guest | Not a persistent distro inventory |
| [Docker Desktop](https://docs.docker.com/desktop/features/wsl/) | WSL 2 integration | Containers and distributions have different states |
| [QEMU](https://www.qemu.org/docs/master/system/introduction.html) | System emulation and accelerator separation | Wider image, graphics and lifecycle trust boundary |
| [Canonical Multipass](https://canonical.com/multipass/docs/latest/reference/command-line-interface/) | Named instances, shells, snapshots and sharing | Separate VM manager and lifecycle |
| [VS Code WSL](https://code.visualstudio.com/docs/remote/wsl) | Explicit project connection | Editor extension/server unnecessary for a terminal |

### Closer comparisons

**WSM.** The pinned [CLI dispatcher](https://github.com/HemantKArya/WSM/blob/400c0a551d4d956388da1bed64a020b72511f811/crates/wsm-cli/src/main.rs#L209-L308)
routes inventory through RPC; [daemon setup](https://github.com/HemantKArya/WSM/blob/400c0a551d4d956388da1bed64a020b72511f811/crates/wsm-cli/src/daemon.rs#L6-L41)
may start a detached daemon. The [manager](https://github.com/HemantKArya/WSM/blob/400c0a551d4d956388da1bed64a020b72511f811/crates/wsmd/src/manager.rs#L69-L82)
reads named manifests and separates evidence of running from SSH readiness.
[Diagnostics](https://github.com/HemantKArya/WSM/blob/400c0a551d4d956388da1bed64a020b72511f811/crates/wsm-cli/src/doctor.rs)
probe capabilities and have an explicit state-changing fix path. WSM's
[shell path](https://github.com/HemantKArya/WSM/blob/400c0a551d4d956388da1bed64a020b72511f811/crates/wsm-cli/src/main.rs#L354-L395)
can create/start/resume and attach over SSH or serial. Start, resume, exec,
jobs, GUI, copy, mount and share can bring up a guest. An interrupted streamed
command is not successful merely because it connected. [Jobs](https://github.com/HemantKArya/WSM/blob/400c0a551d4d956388da1bed64a020b72511f811/crates/wsm-cli/src/jobs.rs)
have guest-local state and do not survive cold boot; [sharing](https://github.com/HemantKArya/WSM/blob/400c0a551d4d956388da1bed64a020b72511f811/crates/wsmd/src/manager.rs#L538-L572)
bridges explicitly shared paths through loopback WebDAV. [Provider setup](https://github.com/HemantKArya/WSM/blob/400c0a551d4d956388da1bed64a020b72511f811/crates/wsm-core/src/provider.rs)
differs for graphics; the [suspend path](https://github.com/HemantKArya/WSM/blob/400c0a551d4d956388da1bed64a020b72511f811/crates/wsmd/src/manager.rs#L353-L389)
saves eligible headless guests and shuts down GPU guests instead. The GPU
prototype uses Vulkan, not proof of Direct3D or universal support. The
[builder](https://github.com/HemantKArya/WSM/blob/400c0a551d4d956388da1bed64a020b72511f811/crates/wsm-builder/src/lib.rs)
handles image import/export and integrity checks. See upstream
[README](https://github.com/HemantKArya/WSM/blob/400c0a551d4d956388da1bed64a020b72511f811/README.md),
[results](https://github.com/HemantKArya/WSM/blob/400c0a551d4d956388da1bed64a020b72511f811/RESULTS.md)
and [roadmap](https://github.com/HemantKArya/WSM/blob/400c0a551d4d956388da1bed64a020b72511f811/docs/ROADMAP.md)
for limitations; GhostD does not run these programs.

**WSL.** The official commands separate installed names from verbose
metadata. Reconcile the lists by observed name; do not infer a running
state from a terminal process or report host capability from WSL generation.
Windows may initialize its WSL service while handling inventory. GhostD
starts no daemon and makes no guest-start request during discovery.

**Windows Terminal and PowerToys.** Terminal's per-distro profile removes
the need to type a target or change defaults. Its presence is not evidence
of a ready guest. PowerToys demonstrates a keyboard-accessible, pinned path
without making users repeat navigation. GhostD exposes narrowly defined
distro actions and keeps regular dock entries separate.

### Decisions and provenance

1. Ship read-only local host and distro discovery on demand, with bounded
   diagnostics and known/unknown status, not a VM or system manager.
2. Ship explicit terminal launch for an exact freshly matched installed
   target; the terminal outlives GhostD. A launch request is not running state.
3. Ship local name-only favourites through the existing tray. Keep stale pins
   removable; never act on an imported layout.

Defer VM providers, snapshots, resource limits, jobs, sharing, remote Mac
connections and GPU-backed guests. A future macOS design requires an
independent [Apple licensing](https://www.apple.com/legal/sla/) review. No
guest images, Apple software, boot patches or upstream assets ship here.

WSM's pinned [workspace manifest](https://github.com/HemantKArya/WSM/blob/400c0a551d4d956388da1bed64a020b72511f811/Cargo.toml)
declares MIT at workspace level, but the CLI, core, daemon and builder
manifests at that revision neither declare a package license nor opt in via
`license.workspace`. No root license file was found. The pinned
[dependency inventory](https://github.com/HemantKArya/WSM/blob/400c0a551d4d956388da1bed64a020b72511f811/docs/DEPENDENCIES.md)
identifies separate terms for upstream components; workspace metadata is
not a blanket grant. GhostD's implementation uses no WSM code or assets
and adds no bundled runtime dependency.

## v0.9.0: taskbar states, rules and wallpaper playlists

Documentation and source review, 18 December 2026. Only public LICENSE,
README and API behaviour were inspected; no upstream installer, executable,
script or asset was downloaded or run. Pinned revisions:

| Project | Revision | License | Used for |
| --- | --- | --- | --- |
| [Lively Wallpaper](https://github.com/lively-community/lively) | [`bbffe033a85e`](https://github.com/lively-community/lively/commit/bbffe033a85e5b4b6f65e127bd01efef72ffa703) | GPL-3.0 (LICENSE verified) | Wallpaper playback and rotation concepts only |
| [TranslucentTB](https://github.com/TranslucentTB/TranslucentTB) | [`62276f0d1b43`](https://github.com/TranslucentTB/TranslucentTB/commit/62276f0d1b43be03ada0ae90063f2cb95a74c2f3) | GPL-3.0 (repository metadata) | Per-state taskbar appearance, dynamic triggers and app rules concepts only |
| [WSM](https://github.com/HemantKArya/WSM) | [`400c0a551d4d`](https://github.com/HemantKArya/WSM/commit/400c0a551d4d956388da1bed64a020b72511f811) | No root license file (workspace manifest declares MIT only) | Existing 0.8.0 Workspaces baseline; unchanged in 0.9.0 |

### What was observed and what GhostD does differently

- **Lively Wallpaper (GPL-3.0):** separates a wallpaper library from the
  active per-monitor playback and lets a playlist rotate items on a timer.
  GhostD already had a library and a single global `RotateMinutes` timer.
  0.9.0 adds per-display playlists, seeded order and pause/retry rules written
  from scratch in GhostD's existing `WallpaperDeck`/`WallpaperUi` style.
  No Lively code, XAML, icons, strings or plugins were copied; the built-in
  scene remains GhostD's original ridgeline artwork. Lively's GPL-3.0 terms
  are not compatible with copying its source into this MIT repository, so
  only behaviour was studied.
- **TranslucentTB (GPL-3.0):** exposes a small fixed set of taskbar states
  (desktop, visible window, maximised, start, search, task view, battery)
  and rule lists that override appearance per application. GhostD 0.9.0
  models the same ideas with its own enum, XML schema, resolver, local
  rule cap (32), validation and UI. Trigger detection uses only the
  existing `user32` window queries through `GhostDTaskbar-0.4.dll`'s
  unchanged host protocol; no TranslucentTB binaries, code, assets or
  registry settings are used or required. Neither project's GPL code enters
  this repository.
- **WSM:** re-checked at the same pinned revision; no new upstream
  behaviour is used in 0.9.0. The workspace manifest still declares MIT
  without package-level opt-in and no root LICENSE file was found, so no
  WSM code or assets are bundled.

### Decisions and provenance

1. Keep GhostD MIT and clean-room: implement the observed behaviour with
   original C# 5 code and no new dependencies, native helper changes,
   network listeners, registry writes, elevation or Explorer restarts.
2. Extend `desk.xml` and `wallpapers.xml` additively while keeping the
   0.8.0 flat taskbar fields and `RotateMinutes` in sync so older profiles
   load and older builds still read the files.
3. Bound every new surface: 8 taskbar states, 32 rules with 1–128 character
   values, 16 playlist slots, 32 items per playlist, one watchdog retry after
   two seconds, and first-match-wins rule order.
4. Treat window titles as transient in-memory facts: read only for
   matching, never logged, and persisted only when the user explicitly types
   a title into a rule.
5. Record real-desktop checks for the new taskbar triggers, helper restore
   and multi-display playlist rotation as `NOT RUN` until an isolated
   Windows profile is used; CI covers the pure model with synthetic facts.
