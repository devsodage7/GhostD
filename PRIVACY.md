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

## Network access

GhostD has no telemetry, analytics, advertising or update service. It makes a
network request only when you add an HTML page, web video, HTTPS wallpaper or
remote asset and the WebView2 Runtime loads it. That page can see the normal
request information a browser would send, including your IP address. GhostD
does not proxy or log those requests.

The optional native taskbar helper and the sensor readers do not use the
network.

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

Quit GhostD, delete `GhostD.exe`, then remove `%LOCALAPPDATA%\GhostD`. Imported
skins, wallpapers and pinned apps are not deleted by that step; remove those
files yourself if you no longer need them.
