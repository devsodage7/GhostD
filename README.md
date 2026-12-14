# ghost|D

A Windows desktop studio for Rainmeter. Browse exact skin variants, check a preset before changing desktops, and inspect packages before opening the official installer. The original Rainmeter engine renders the widgets and runs their measures, Lua, actions and plugins.

## Open it

Download **`GhostD.exe`** from [Releases](https://github.com/devsodage7/GhostD/releases), or build it into `dist\` using the steps below. On Windows, open the executable and choose **Start engine** when you want desktop widgets.

ghost|D uses a separate [Rainmeter installation](https://www.rainmeter.net/). It can connect to a running Rainmeter session or detect a standard install. Use **Settings → Choose Rainmeter.exe** for a different installation. You can also put an official portable Rainmeter copy in an `Engine` folder beside `GhostD.exe`.

- **Skins:** search by suite or file, load/unload a variant, refresh it, open the INI, or use **More controls** for Rainmeter's positioning and other skin options. `Ctrl+F` goes straight to the search.
- **Layouts:** view existing presets or import the `Rainmeter.ini` from a saved layout folder. If the folder also has `Wallpaper.bmp`, it comes with the preset. The preview checks referenced config names and variant slots. **Save in Rainmeter** opens the original layout editor.
- **Packages:** drop a `.rmskin` onto the window or pick one. The preview lists the skin suites, DLLs, scripts, layouts and add-ons it sees. **Open in Rainmeter installer** hands over the file for the actual install. Press `F5` to refresh the library afterward.
- **Studio → Add starter skins:** adds the original **Tide Clock** and **System Pulse**, along with **GhostD Starter** (both) and **GhostD Focus** (clock only). These use local data. Reusing the button keeps any existing files with those names.

Closing ghost|D leaves the skins running in Rainmeter. The manager has no updater, web server or repeating library scan. `F5` refreshes its snapshot after changes made in Rainmeter itself.

## Compatibility

The app uses Rainmeter's existing files and commands with no conversion step. What runs depends on the selected engine: use a Rainmeter version and CPU architecture supported by the skin and its plugins. A plugin that needs a vendor program, runtime, or live data feed still needs it. Advanced controls are available in Rainmeter's own dialogs. For linked skin folders skipped by the catalogue, use the native Manage window.

Package preview is a file inventory. Rainmeter's own installer makes the install and compatibility decisions. If an engine was started with a custom profile location, the native installer can still target only the standard or portable install; ghost|D reports that if it detects the mismatch.

## Rebuild on Windows

From the project folder, with Windows .NET Framework 4.8 available:

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\Build.ps1 -Run
```

The script compiles `dist\GhostD.exe` from `src\` and embeds the UI, skins and layouts. It does not install dependencies. For another machine, supply a [Rainmeter install](https://www.rainmeter.net/) or put an official portable copy in `dist\Engine`. The top-level executable can be rebuilt without rebuilding Rainmeter.

UI reference: [Mochy Music](https://github.com/realidkroo/Mochy-Music) and macOS window controls. Rainmeter is a separate [GPL v2 project](https://github.com/rainmeter/rainmeter/blob/master/LICENSE). The design and starter skins in this repo were made for ghost|D. [Research notes](docs/RE-FINDINGS.md) and the [build plan](docs/BUILD-PLAN.md) describe the choices.
