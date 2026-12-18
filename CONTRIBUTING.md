# Contributing

Thanks for taking a look at ghost|D. Small, focused changes are easiest to
review.

## Before you start

- Use Windows 10 or 11 x64 with .NET Framework 4.8.
- Open an issue before a large feature or a layout change, so the direction is
  clear before code is written.
- Keep the app dependency-light. It should stay a single `GhostD.exe` without a
  Rainmeter, ScreenStats or wallpaper-engine runtime.

## Build

From the repository root in Windows PowerShell:

```powershell
powershell.exe -NoProfile -STA -ExecutionPolicy Bypass -File .\Build.ps1
```

The output is `dist\GhostD.exe`. The build embeds the XAML views, the icon and
the WebView2 SDK files. Run `Build.ps1 -Run` to open the result.

The native taskbar helper is already built and embedded. Rebuilding it is only
needed when `src\native\GhostDTaskbar.cpp` changes; see
`src\native\build.ps1` and the notes in `README.md`.

## Code style

- C# 5 syntax, .NET Framework 4.8 and WPF. No pattern matching, string
  interpolation or null-conditional operators.
- Keep the existing file layout and naming. Prefer a small edit to an existing
  class over a new abstraction.
- Do not add copied code, skins, icons, fonts or wallpaper assets. Behaviour
  references are fine; copied assets are not.
- New user-visible strings should be plain and specific. Avoid promises about
  performance or compatibility that have not been measured.

## Testing

There is no automated UI suite in the repository. Before opening a pull
request, build the app and check the part you changed on a real desktop:

- widgets open, move and restore after closing the editor;
- bar and dock appear, hover and auto-hide still work;
- wallpapers apply and stop without leaving a window behind;
- settings survive a restart and malformed input does not crash the app.

Include the Windows version, display scaling and what you tested in the pull
request. Screenshots or a short screen recording help for visual changes.

## Pull requests

- One topic per pull request.
- Explain what changed and why, and list the checks you ran.
- Do not commit build output, personal settings, logs, screenshots with private
  information or secrets.
- By contributing, you agree that your contribution is licensed under the
  project's MIT license.

## Security

Do not report vulnerabilities in a public issue. Follow `SECURITY.md`.
