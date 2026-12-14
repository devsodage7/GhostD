# ghost|D: desktop widget research

Target: a Windows desktop workspace manager for people with existing Rainmeter skins, plugins and presets. The engine still runs those files directly. The manager makes them easier to find, inspect and switch.

## What is already out there

The [Rainmeter alternatives list](https://alternativeto.net/software/rainmeter/?platform=windows) and two comparisons from [Themia](https://themia.app/blog/best-rainmeter-alternatives-windows/) and [DeskDash](https://www.desktop-dashboard.com/blog/rainmeter-alternatives) supplied these candidates. The numbers are individual reach signals from December 2026 source reads, not a combined popularity score. The alternatives lists include wallpaper tools and vendor-written comparisons; there is no reliable universal ranking.

| Product | Platform | Reach signal | Useful idea | Fit for this project |
| --- | --- | --- | --- | --- |
| Rainmeter | Windows | 4.80M downloads for the [4.5.28 installer asset](https://api.github.com/repos/rainmeter/rainmeter/releases/latest) | INI skins, layouts, Bangs and native plugins | Compatibility target |
| Wallpaper Engine | Windows | Over 1M Steam reviews, [reported](https://www.desktop-dashboard.com/blog/rainmeter-alternatives) | Preview and easy discovery | Wallpaper-first |
| Lively Wallpaper | Windows | 20.2k GitHub stars, [reported](https://www.desktop-dashboard.com/blog/rainmeter-alternatives) | Open-source wallpaper workflow | Wallpaper-first |
| Seelen UI | Windows | 56 AlternativeTo likes on the comparison page | One place for widgets and layout settings | Replaces other shell surfaces too |
| XWidget | Windows | 407 reviews on [Steam](https://store.steampowered.com/app/967130/XWidget/) | Gallery next to widget editing | Different widget format |
| Themia | Windows | Unverified | Work and focus layouts as first-class actions | Its own widget catalogue |
| DeskDash | Windows | 10 AlternativeTo likes on the comparison page | Make widget capabilities visible | Different package/runtime format |
| GadgetPack | Windows | Unverified | Familiar desktop gadget placement | Windows gadget format |
| Widget Launcher | Windows | Unverified | Quick setup with built-in widgets | Own widget ecosystem |
| BeWidgets | Windows | Unverified | Simple small widgets | No matching Rainmeter compatibility claimed in the source |

## Design and integration decisions

- **Observed — [Rainmeter Manual](https://docs.rainmeter.net/manual/bangs/):** clients can target a config and file for activation, open the official management tabs, and load a layout by name. The [skin-install guide](https://docs.rainmeter.net/manual/installing-skins/) documents `.rmskin` as the package workflow. The checkout at `de98f295` also shows the skin and settings path queries (`Library/RainmeterQuery.h`), live skin window class (`Library/Skin.h`), and layout/plugin/add-on paths (`Library/Rainmeter.h`). Use those boundaries and keep the engine as a separate process.
- **Observed — [Seelen UI](https://github.com/eythaann/Seelen-UI):** the showcase groups themes, widgets, a launcher and settings. Borrow the clear navigation; a Rainmeter manager does not need to replace Explorer, the dock or window management.
- **Observed — [XWidget on Steam](https://store.steampowered.com/app/967130/XWidget/):** a widget gallery and editor are advertised together. Put discovery and the editable file one click apart in the skin library.
- **Observed — [Themia](https://themia.app/):** the product page presents switchable work/focus contexts and shows the widgets in a desktop preview. Give layouts their own screen and show an example before asking a new user to install a skin.
- **Observed — [Mochy Music](https://github.com/realidkroo/Mochy-Music#some-prview):** the published previews and customization notes provide the reference for warm charcoal, rounded active controls, clear typography and restrained effects. ghost|D uses a sea-glass green accent, original vectors and a macOS-inspired sidebar and window controls. The app is native Windows.
- **Inferred:** retaining the original renderer and plugin host avoids the many ways a second INI parser or DLL ABI could differ. Existing skins still depend on the Rainmeter version, architecture, plugin libraries and external services they were made for. A lean manager can avoid adding background work; how fast a skin renders is still determined by the engine and the skin.

## Local verification

- **Verified on Rainmeter 4.5.28.3936:** ghost|D found the portable profile, read its UTF-16 settings, discovered both starter INIs and loaded and unloaded the clock by exact file name.
- **Verified:** a test `.rmskin` with the Rainmeter footer previewed successfully, reached the official installer, and installed into the portable profile. Loading its skin caused Rainmeter to load the installed `QuotePlugin.dll`. A malformed ZIP produced a preview error.
- **Verified:** Rainmeter applied both native layouts. Starter opened the clock and System Pulse; Focus left only the clock running.
- **Measured once:** the manager executable was 128.5 KiB, excluding the engine and Windows runtime. After startup, a three-second idle sample used 15.62 ms of manager CPU time and reported a 132 MiB working set. This is a local spot check, not a renderer comparison.
