# ghost|D 0.3

One Windows executable should be enough to arrange a desktop, save the arrangement and bring it back.

1. **UI:** a live desktop map, a widget list and a small inspector. Make the selected widget visible on the map as well as in the list.
2. **Frontend:** share the widget faces between the editor and desktop. Use keyboard-accessible switches and readable text for unavailable sensors.
3. **Backend:** own the windows, timer, tray menu and local settings in a single process. Compile Devraj's display and hardware readers into it.
4. **Design:** draw an original ridgeline and split-letter mark. Keep bright colours for readings, selections and controls. No branded layer on the desktop.
5. **Workflow:** drag a widget or its miniature, change its size, pin or lock it, then save a named layout. Make layout changes reversible.
6. **Technology:** build with the Windows desktop framework and compiler. Keep rendering, display sampling and media controls local.
7. **Automation:** generate the application icon and embed the views at build time. Support a clean build from this directory alone.
8. **Safety:** import only bounded, data-only layout files. Validate widget ids, numbers and mode names. Save through a temporary file. Never persist frame contents or track information.
9. **Quality:** verify the single-file launch, live data, widget visibility and placement, display scaling, saved layouts, invalid imports, tray restore and full shutdown.
10. **Distinctive choices:** a scale map for arranging widgets without moving other apps; a single performance widget that changes from a desk card to a slim bar; shared colour and placement presets that can travel as one small file.

### ScreenStats 0.2.0 refresh

Use one performance row for both strips, including temperatures in Compact. Size the three bars to the new defaults before applying GhostD's saved scale. Keep the shared sampler, pinned position, editable card and music controls. Check the longest readings, unavailable sensors, hover details and live placement at the saved scale.

# ghost|D 0.4: taskbar appearance

1. **UI:** a third studio tab, "Taskbar", with one master switch, five appearance choices (Original, Clear, Acrylic, Opaque, Blur), six tint swatches plus a hex field, five alpha steps, a top-line switch, a "Match my accent" switch and four dynamic rule rows (maximised window, Start menu open, desktop focused, battery saver) whose look cycles in place. The tray gets a Taskbar submenu with the same switch, looks and a ten-second preview.
2. **Frontend:** the taskbar panel follows the existing charcoal surfaces, accent and motion. It shows the selected look in a stand-in bar, the current effective look, the rule responsible, the helper state and a short safety note. Switches, cards and chips use Checked/Unchecked so keyboard, mouse and UI Automation behave the same.
3. **Backend:** a small native helper DLL, embedded in `GhostD.exe` as `GhostD.native.GhostDTaskbar.dll` and extracted to `%LOCALAPPDATA%\GhostD\native\0.4\GhostDTaskbar.dll`, joins the taskbar UI thread through a brief thread hook, then talks to `ghost|D` over private window messages (protocol 2). It tracks the `BackgroundFill`/`BackgroundStroke` XAML shapes under `Taskbar.TaskbarBackground`, swaps their fill per mode and restores the saved value on demand. `TaskbarHost` owns injection, dynamic evaluation, retries and restore; `TaskbarStyle` is the saved model.
4. **Design:** keep ghost|D's identity. The taskbar tab uses the same apricot/sea-glass/glacier palette and the same split-letter mark; no copied assets, names or strings from other taskbar tools.
5. **Workflow:** switch styling on, choose a look, optionally enable rules, preview for ten seconds if unsure, then leave the studio open or close it to the tray. The effect stays until quit or the master switch is turned off.
6. **Technology:** WPF/.NET Framework 4.8 for the app; C++/WinRT plus the documented XAML diagnostics interfaces for the helper, built with Zig 0.17.1 and the checked-in generated headers. The helper is native code with no managed runtime inside Explorer.
7. **Automation:** `Build.ps1` compiles every `src\*.cs` into one executable, embeds `src\native\GhostDTaskbar-0.4.dll` as a resource and keeps the single-file distribution. Settings still save atomically to `desk.xml`; older profiles load with taskbar styling off.
8. **Safety:** default off; bounded helper log; no Explorer file changes; helper-side host-process wait restores on host death; host restores on quit, disable and preview timeout; Explorer restart drops the old control window, so the next one-second tick sees no helper and injects again while styling is on (three-second attach throttle). Invalid taskbar settings (bad mode, tint or alpha) fall back to safe defaults instead of breaking the profile.
9. **Quality:** verify schema migration, preview timer, mode/tint/alpha/line state, dynamic rule selection, helper load in a real Explorer, visible difference between looks, restore after disable, restore after forced host exit, corrupt-profile recovery and no taskbar left transparent after a crash. Check the studio at 942 x 630 and 1140 x 766, including the taskbar tab at 1425 x 958.
10. **Distinctive choices:** one tint that can follow the ghost|D accent with one click; a ten-second preview that restores itself; dynamic moments shown as a compact row that cycles through looks instead of a second settings window; and the same single-file app owns the desktop widgets and the taskbar, so there is no second background process or tray icon.

## GhostD live wallpapers

1. **UI:** add a Wallpapers tab with a library, import/drop and URL input, a preview, display placement, playback controls and a live reason when paused. Keep the controls reachable at the studio's minimum width.
2. **Frontend:** keep WPF and the studio's charcoal surfaces. Use separate selection and apply actions, so a person can preview, rename or remove a library item without changing the desktop.
3. **Backend:** keep the library, display mapping and playback options in the local XML profile. Store explicit file references plus app-owned package contents. Validate imports before adding them to the library. Use one renderer per occupied display, or one for the span.
4. **Design:** give the page a calm, wide preview and reuse GhostD's original Western Ghats artwork for a built-in scene. Show the active source and its display rather than relying only on thumbnail badges.
5. **Workflow:** import or choose a scene, preview, choose a display and apply. Pause, resume, switch, or return to Windows wallpaper without editing Windows' configured background. Put repeat actions in the tray and automation interface.
6. **Technology:** Windows media and WPF for files; the installed WebView2 runtime for web content, with the small SDK components embedded in the EXE. Use an owned window under the shell's icon view rather than injecting a wallpaper DLL. Reuse renderers for an opt-in fullscreen screensaver.
7. **Automation:** keep `Build.ps1` and one regular EXE. Verify startup with an existing profile, test with generated local fixtures, and use a local single-instance command channel for Wallpaper operations.
8. **Safety:** leave wallpaper off until Apply. Stay out of Windows wallpaper settings. Restrict archive paths and sizes, block automatic executable imports, keep web content isolated and use explicit launch approval for any trusted application mode. Model downloads and shell restarts require separate permission.
9. **Quality:** verify desktop stacking, media load/loop, mute, pause and resume, tray commands, import/export round-trip, invalid packages, profile migration, close/crash, and display recovery. Record which source types and displays were exercised. Do not count on-screen mocks as renderer tests.
10. **Distinctive choices:** one-place controls for widgets, taskbar and wallpaper; the original Windows background stays available underneath; the preview is separate from Apply, so checking a clip never changes the desktop; the display status explains where playback is paused and why.

## Rainmeter skins

1. **UI:** put Add skin on Widgets beside the heading, with drag and drop on the desk.
2. **Frontend:** list each usable configuration separately, with its own toggle and inspector.
3. **Backend:** keep source references in the local profile and just placement IDs in layouts.
4. **Design:** draw the skin's own text, colours and local images in both views.
5. **Workflow:** choose a package, show the first usable skin, then toggle, arrange, reload or remove individual parts.
6. **Technology:** parse data into WPF elements. Use the existing hardware, media and audio readers.
7. **Automation:** embed the feature in the same Windows build and exercise packages in an isolated profile.
8. **Safety:** bound paths, sizes and formula work. Ignore bundled executables, scripts, plugin binaries and external requests.
9. **Quality:** test a suite, loose INIs, malformed input, placement, visibility, reload and restart.
10. **Distinctive choices:** a live map for precise placement, a shared sampler for low overhead and a per-skin compatibility note so an unsupported component need not block a usable clock.

Coverage target includes images, GIF, video, HTML and supported streams; duplicate, span and independent displays; pause rules, tray/CLI, screenshot and screen saver; portable package I/O and a read-only local web data feed. The upstream depth model, application renderer variants and plugin-specific capabilities have independent requirements and must be tracked separately from the core player checks.

## GhostD 0.7: Bar & Dock

1. **UI:** add a studio tab with independent switches, a desktop preview, pins and settings. Repeat the main actions in the tray.
2. **Frontend:** use two non-activating WPF windows on the primary display. Keep menus and controls reachable by keyboard from Studio. Respect reduced motion.
3. **Backend:** keep ordered local pins and display preferences in `bar-dock.xml`. Validate at load; never store running windows, song names or app titles.
4. **Design:** use the existing ridgeline, the GhostD mark, rounded controls, restrained highlights, running dots, three dock edges and adjustable icon size, zoom and tint.
5. **Workflow:** preview both for ten seconds, enable either, pin an app or folder, switch windows, tile the foreground app, use the media and system controls, then switch off from Studio or the tray.
6. **Technology:** reuse the studio clock, media reader and fullscreen detection. Register only the fixed top bar as a Windows appbar. Keep the dock inside the work area. Refresh icons on changes and run motion only during interaction.
7. **Automation:** build through `Build.ps1`, exercise a staged executable with isolated profiles and test the installed tab through UI Automation.
8. **Safety:** default off. Launch only after a click. Never hide Explorer's taskbar, delete files, terminate apps, install hooks or change startup settings. Release the top strip on disable and shutdown. Fullscreen apps and the screen saver take priority.
9. **Quality:** check both studio sizes, preview timeout, display scaling, bar reservation and release, auto-hide, pin order, running app activation, relative window layouts, persistence and existing desktop profiles.
10. **Distinctive choices:** preview without moving maximized apps, share focus and music controls with the existing widgets, and keep ScreenStats clear of the bar without rewriting its saved position. Each avoids a second setup or undo step.

## GhostD 0.8: Workspaces and WSL

1. **UI and design:** Add Workspaces to the Studio navigation. Use the existing charcoal controls and keyboard focus. Keep host information, enrolled distributions, favourites and status in one scrollable column.
2. **Frontend:** WPF owns selection, text status, the last refresh time and a cancellation token for each visible visit. It ignores obsolete results and never polls once the page is hidden. The tray uses saved favourites without discovering distributions until a person clicks one.
3. **Local backend:** Read CPU, physically installed memory and free space on the Windows system volume on demand. Treat virtualization support as unknown without a reliable capability signal. Probe only the Windows system WSL executable; separate discovery, parsing, validation, launching and favourites storage.
4. **Workflow:** Open Workspaces, refresh if needed, choose an installed Linux distribution, then pin it or open its terminal. A saved pin whose distribution is gone can be removed. Explicit launch revalidates the name against a fresh list.
5. **Technology:** Keep WPF, .NET Framework 4.8, C# 5, x64, Build.ps1 and the single-file executable. Use a separate optional workspaces.xml. Keep the existing layout format, dock pins, widgets, wallpapers and single-instance flow.
6. **Automation:** Compile and run synthetic backend tests on Windows CI. Build a staging copy; no deployment occurs in CI. Use a disposable Windows profile and authorized disposable distribution for interactive checks.
7. **Safety:** Use bounded read-only probes, a timeout and cancellation. Never run a shell command assembled from untrusted values, use a path from the profile to find WSL or change Windows/WSL preferences. Do not install or log any distribution names.
8. **Quality:** Cover missing WSL, empty and localized lists, stale favourites, explicit launch, unchanged default, persistence and hidden-page cancellation. Check Windows UI scaling and legacy features before release.
9. **Benefits:** Find installed Linux environments without command-line memorization; reopen common environments from the tray; keep using normal GhostD features on a PC without WSL.
10. **Not in scope:** VM providers, snapshots, resource limits, jobs, file sharing, Mac remotes and GPU-backed guests require separate design and review.

## GhostD 0.9.0: Studio polish

1. **UI:** extend the Taskbar tab with a state selector (Always, Maximised window, Start menu open, Search open, Task View open, Any window open, Desktop focused, Battery saver), per-state trigger/tint/opacity, a compact app-rule list (process, class or exact title; override or Ignore) and preview of the selected state. Extend the Wallpapers tab with a per-display playlist editor (add, remove, up/down, shuffle, interval). Keep the existing charcoal cards, readable labels and keyboard focus.
2. **Frontend:** keep WPF and the existing `Studio.xaml` controls. Use radio buttons, checkboxes and combo boxes with existing styles; mirror all controls into the tray where they already exist; keep the preview timer and status text on the existing clock.
3. **Backend:** extend `TaskbarStyle` with an ordered `States` list and `Rules` list; resolve state in `TaskbarResolver` from snapshot facts; keep flat 0.8.0 attributes synced for compatibility. Extend `WallpaperOptions` with per-slot playlists and a playlist clock in `WallpaperPlaylist`; wire a bounded failure retry in `WallpaperWatchdog` and `WallpaperDeck`. No new native helper protocol or dependency.
4. **Design:** preserve the split-letter mark and apricot/sea-glass palette, reuse the mini taskbar stand-in for the selected state, show rule and pause reasons in plain text. No copied Lively or TranslucentTB assets, names or strings.
5. **Workflow:** choose a state, enable optional triggers, add ordered rules or ignore entries, preview, then leave off or on. For wallpapers, choose a display, build a playlist, set an interval, enable shuffle, then rely on playback/pause rules and observe a single retry on failure.
6. **Technology:** same Build.ps1, C# 5 (`/langversion:5`), .NET Framework 4.8, WPF, single `GhostD.exe`. Keep taskbar helper `GhostDTaskbar-0.4.dll` unchanged. Data stays in `desk.xml` and `wallpapers.xml`.
7. **Automation:** add synthetic tests `Test-Taskbar.ps1` and `Test-Wallpapers.ps1` to Windows CI alongside `Test-Workspaces.ps1`; stage and check the portable ZIP version 0.9.0.0 and docs.
8. **Safety:** default off, bounded inputs and retries, no registry/network/elevation changes. Window facts stay in memory; titles are only stored when explicitly typed into a rule; failed wallpaper players stop retrying after one attempt.
9. **Quality:** cover XML round-trip, clamping, corrupt input, state priority, trigger skips, rule order, preview, playlist rotation, pause/resume, missing files and watchdog limits with synthetic fixtures. Record real desktop acceptance as NOT RUN until an isolated profile is used.
10. **Distinctive choices:** taskbar states, triggers and rules live in the same single-file app as widgets and wallpapers (no second background app); per-display playlist clocks rotate only the display that is due; one persisted profile stays compatible with 0.8.0 and rolls back cleanly.

## GhostD 0.9.1: Windows installer and hidden startup

1. **UI:** keep Studio and the tray unchanged; add the setup wizard with optional **desktop shortcut** and **Start with Windows** tasks (both ticked by default) and a final launch option.
2. **Frontend:** `--startup` initializes widgets, bar, dock, wallpaper and tray with the Studio window hidden; the tray icon or a normal launch opens Studio. `--exit` asks a running copy to quit cleanly.
3. **Backend:** a per-user Inno Setup script installs `GhostD.exe` plus docs and the WebView2 notice under `%LOCALAPPDATA%\Programs\GhostD`; uninstall stops the app, removes files, shortcuts, Apps entry and Run value, and leaves `%LOCALAPPDATA%\GhostD` settings untouched.
4. **Design:** reuse the app icon rendered from `src/Mark.xaml` for Setup and shortcuts; no new visual language or third-party brand assets.
5. **Workflow:** download `GhostD-Setup-0.9.1.exe`, keep the defaults (or untick either task), finish, sign in, open Studio from the tray, then uninstall from Settings → Apps. Silent flags `/VERYSILENT`, `/MERGETASKS`, `/DIR`, `/LOG` are documented.
6. **Technology:** Inno Setup 6.7.3 as a build-time tool only; the app stays C# 5, .NET Framework 4.8, WPF, single `GhostD.exe`. Release workflow installs a pinned, hash-checked Inno Setup and uploads the setup beside the portable ZIP.
7. **Automation:** `Build-Installer.ps1` compiles and hashes the setup; `tests/Test-Installer.ps1` verifies install, shortcuts, Run value, `--startup`/`--exit` (on CI) and uninstall cleanup. CI runs it on every push.
8. **Safety:** no admin prompt, no service, scheduled task, machine-wide key or network call. Only one `HKCU\...\Run` value is written, only when the startup task is selected; the uninstaller removes it. No settings format change; rollback to 0.9.0 keeps working.
9. **Quality:** test installer file list, shortcut targets, working directory, Run value, uninstall cleanup and checksum file; keep real wizard, sign-in and interactive upgrade checks marked NOT RUN until an isolated profile is used.
10. **Distinctive choices:** auto-start is opt-out at setup and starts in the tray without a blank Studio flash; the installer is per-user and needs no admin password; uninstall leaves the user's widgets, wallpapers and pins in place. Each removes a common reason people skip an installer or lose their setup.

## GhostD 0.9.2: lower memory for high-resolution video wallpapers

1. **UI:** no new controls; existing video wallpapers use the lower-memory renderer automatically.
2. **Frontend:** `WallpaperView` keeps the existing WebView2 video page and fit, seek, pause, volume and capture calls; only the player choice changes.
3. **Backend:** `VideoChoice` reads MP4/MOV track dimensions from bounded box headers; 1440p and larger `.mp4`, `.m4v` and `.mov` files open in `WallpaperWeb`, with the existing WPF `MediaPlayer` kept for smaller files and as fallback.
4. **Design:** no visual change. Fill, Fit and Stretch use the same `object-fit` mapping as the existing web-video path; size detection reads only container headers, not picture content.
5. **Workflow:** the user imports or applies a video as before. Large clips use WebView2 when available; a missing runtime, decode error or ten-second startup timeout switches that wallpaper to the native player.
6. **Technology:** same C# 5, .NET Framework 4.8, WPF single EXE and bundled WebView2 SDK; no new runtime dependency.
7. **Automation:** `tests/Test-Wallpapers.ps1` now compiles `VideoChoice` and runs 17 header and selection checks; isolated probes compared private memory of the native and WebView2 paths on the same 4K clips.
8. **Safety:** the header reader uses bounded reads and box counts, rejects truncated input and never reads media payloads; the WebView2 path keeps the existing local-only request filter and sandbox settings.
9. **Quality:** build, 105 wallpaper checks, 89 taskbar checks and 26 Workspaces checks pass locally; real desktop playback through the new path and the fallback timeout are recorded as NOT RUN in `docs/RELEASE-VERIFICATION.md`.
10. **Distinctive choices:** the memory saving applies only to the heavy 1440p+ case instead of moving every video wallpaper into a browser engine; a fallback chain (WebView2, native player, existing watchdog retry) avoids work loss; the MP4 header reader needs no external tools or second copy of the video.
