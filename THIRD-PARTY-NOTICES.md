# Third-party notices

ghost|D is MIT-licensed. The following components are included in the source
tree or in the built `GhostD.exe` and remain under their own terms.

## Microsoft WebView2 SDK 1.0.4402.50

Files:

- `src/web/Microsoft.Web.WebView2.Core.dll`
- `src/web/Microsoft.Web.WebView2.Wpf.dll`
- `src/web/WebView2Loader.dll`
- `src/web/LICENSE.txt`

Copyright (C) Microsoft Corporation. All rights reserved.

The SDK is redistributed under the terms in `src/web/LICENSE.txt`. That notice
is also embedded in the built executable. The Microsoft Edge WebView2 Runtime
itself is not included; GhostD uses the runtime already installed on Windows
and that runtime is governed by Microsoft's own terms.

## Windows, .NET Framework and build tools

ghost|D targets the .NET Framework 4.8 runtime supplied with Windows and uses
Windows SDK headers and libraries when the optional native taskbar helper is
rebuilt. No Microsoft runtime or SDK is relicensed by this project.

## Workspaces reference

Workspaces calls an existing Microsoft WSL installation, if present. No WSL
runtime, Linux distribution, third-party launcher or WSM code, assets or
dependencies are bundled by the feature.

## Rainmeter skins and wallpaper media

GhostD can import configuration files and media that the user already owns. No
Rainmeter skin, wallpaper, font, icon set or other third-party asset is
bundled with this repository. Imported content remains subject to its own
license and stays on the user's machine.

## Installer and build tools

The Windows setup program is compiled with Inno Setup 6.7.3
(https://jrsoftware.org/isinfo.php). Inno Setup is a build tool only; the setup
stub it generates is redistributed under Inno Setup's own license, which
permits free distribution of compiled installers. GhostD's installer script
and icon are original to this project.

## Names

Microsoft, Windows, Edge, WebView2 and Rainmeter are trademarks of their
respective owners. Inno Setup is by Jordan Russell and Martijn Laan. ghost|D
is an independent project and is not affiliated with Microsoft, Rainmeter,
Inno Setup or any other product mentioned in the documentation.
