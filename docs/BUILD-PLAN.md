# ghost|D build plan

**Deliverable:** a runnable Windows app. Keep Rainmeter as the widget host, including its original Manage dialog as the route to advanced options. Support a normal install and a side-by-side portable engine. `ghost|D` is the display name; the folder and executable use `GhostD`.

1. **UI:** sidebar for Studio, Skins, Layouts, Packages and Settings. The offline state still previews the two original skins and can inspect a package. Use inline feedback for file errors, an empty-state message for filters, and a connection indicator.
2. **Frontend:** original WPF/XAML, no WebView or background agent. Keep one window. Keyboard navigation, visible focus, a `Ctrl+F` skin search shortcut and `F5` rescan.
3. **Backend:** local file catalogue and a thin Rainmeter command bridge. Read skin variants, settings, layouts and plugin/add-on directories. The native engine continues to interpret skins and DLLs. There is no account, API server or database.
4. **Design:** graphite surfaces, sea-glass accents, soft selection pills and a two-skin hero illustration. Use Segoe UI available on Windows. No blur or continuous animation.
5. **Workflow:** find the running or installed engine, load the catalogue, select a skin or layout, dispatch one Rainmeter action and refresh the affected state. For an `.rmskin`, inspect the archive first, then let the official installer ask what to install. Saved layouts remain native Rainmeter layouts.
6. **Technology:** C# on Windows' .NET Framework with the built-in compiler and WPF; a single portable app executable, plus Rainmeter when widgets are needed. C++ UI surgery and a browser engine would add build or runtime cost without helping package compatibility.
7. **Automation:** `Build.ps1` compiles the source and embeds the XAML, two starter skins and their Starter/Focus layouts. Rebuild without package restore. Check the app in a portable profile before using it against an existing skin library.
8. **Safety:** scan files without running them. Preview reports package contents, not a security verdict. The package installer handles extraction and upgrade prompts. Starter skins are added with create-only writes. Native overrides and layout loading remain explicit user actions.
9. **Quality:** smoke-test UI loading and navigation, scan/empty/filter states, real skin load/unload, native layout switching and `.rmskin` handoff. Include paths with spaces, UTF-16 INIs, missing engine and malformed ZIP. Keep catalogue I/O off the UI thread and leave no timer polling in idle.
10. **Uniqueness:** searchable exact skin variants so the right `.ini` is easy to find; package inventory before install so DLLs and scripts are visible earlier; layout preflight so missing configs are visible before changing the desktop.
