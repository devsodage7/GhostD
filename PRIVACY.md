# Privacy

ghost|D keeps its data on your PC.

## What is stored

- `%LOCALAPPDATA%\GhostD\desk.xml` stores widget, layout and taskbar settings.
- `%LOCALAPPDATA%\GhostD\bar-dock.xml` stores status bar and dock settings.
- `%LOCALAPPDATA%\GhostD\wallpapers.xml` stores the wallpaper library.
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

## Sensors

CPU load, memory, temperatures, GPU readings and screen frame changes are read
locally for the widgets. They are not sent anywhere.

## Removing your data

Quit GhostD, delete `GhostD.exe`, then remove `%LOCALAPPDATA%\GhostD`. Imported
skins, wallpapers and pinned apps are not deleted by that step; remove those
files yourself if you no longer need them.
