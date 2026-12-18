# Privacy

ghost|D keeps its data on your PC.

## What is stored

- `%LOCALAPPDATA%\GhostD\desk.xml` stores widget, layout and taskbar settings,
  including optional app rules the user typed (process name, window class or
  exact window title).
- `%LOCALAPPDATA%\GhostD\bar-dock.xml` stores status bar and dock settings.
- `%LOCALAPPDATA%\GhostD\wallpapers.xml` stores the wallpaper library, display
  picks and playlists (library item ids, interval, shuffle flag and seed).
- `%LOCALAPPDATA%\GhostD\workspaces.xml` stores pinned WSL distribution names.
- `%LOCALAPPDATA%\GhostD\native` holds the extracted taskbar helper and its
  bounded diagnostic log while taskbar styling is used.

Wallpaper files, imported skins and pinned apps stay at their original paths.
GhostD does not copy them into a cloud account or upload them.

## Installer and startup

The optional installer writes only per-user entries:

- Program files in `%LOCALAPPDATA%\Programs\GhostD` (or the folder chosen with
  `/DIR`), plus a Desktop shortcut and Start Menu shortcuts for ghost|D and
  its uninstaller.
- An uninstall entry under
  `HKCU\Software\Microsoft\Windows\CurrentVersion\Uninstall` so ghost|D appears
  in Windows Settings → Apps.
- With **Start with Windows** ticked (the default), one value named `GhostD`
  under `HKCU\Software\Microsoft\Windows\CurrentVersion\Run`, containing
  `"<install folder>\GhostD.exe" --startup`. It starts ghost|D in the tray at
  sign-in; nothing is added to scheduled tasks, services or other users.

Uninstalling removes the program files, shortcuts, uninstall entry and that
Run value. The installer and GhostD make no network request to check for
updates.

## Network access

GhostD has no telemetry, analytics, advertising or update service. It makes a
network request only when you add an HTML page, web video, HTTPS wallpaper or
remote asset and the WebView2 Runtime loads it. That page can see the normal
request information a browser would send, including your IP address. GhostD
does not proxy or log those requests.

The optional native taskbar helper and the sensor readers do not use the
network. High-resolution local video wallpapers (1440p and larger) render in
WebView2 from a local-only page and do not need a network request.

## Sensors and taskbar rules

CPU load, memory, temperatures, GPU readings and screen frame changes are read
locally for the widgets. They are not sent anywhere.

While taskbar styling is on, GhostD reads the class, title, visibility,
cloaking, maximised and process facts of open windows to pick a state and
evaluate app rules. Those facts stay in memory. A window title is never logged
or saved unless you typed that exact title into an app rule in `desk.xml`.
Taskbar app rules are matched locally and nothing is sent anywhere.

## Workspaces

The host summary and WSL discovery are local. GhostD does not log a distro
list, terminal history or credentials. A terminal opened by the user is
independent of GhostD. Following the optional setup help opens Microsoft's
site in the default browser; it is not an automatic network request.

## Removing your data

Uninstall ghost|D if you used the installer, or quit it and delete
`GhostD.exe` for the portable build. Then remove `%LOCALAPPDATA%\GhostD`.
Imported skins, wallpapers and pinned apps are not deleted by that step;
remove those files yourself if you no longer need them.
