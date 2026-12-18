$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$compiler = Join-Path $framework 'csc.exe'
if (!(Test-Path -LiteralPath $compiler)) { throw 'The x64 .NET Framework compiler is unavailable.' }
$folder = Join-Path ([IO.Path]::GetTempPath()) ('GhostD-Wallpapers-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $folder | Out-Null
try {
    $testExe = Join-Path $folder 'WallpaperTests.exe'
    $inputs = @((Join-Path $root 'src\WallpaperPlaylist.cs'), (Join-Path $root 'src\WallpaperWatchdog.cs'),
        (Join-Path $root 'src\WallpaperLibrary.cs'), (Join-Path $root 'src\VideoChoice.cs'),
        (Join-Path $PSScriptRoot 'WallpaperTests.cs'), (Join-Path $PSScriptRoot 'TestFiles.cs'))
    $references = @('System.Core','System.Xml','System.Web.Extensions','System.IO.Compression',
        'System.IO.Compression.FileSystem') | ForEach-Object { "/reference:$framework\$_.dll" }
    & $compiler /nologo /target:exe /platform:x64 /langversion:5 /codepage:65001 /warnaserror /main:GhostD.WallpaperTests @references "/out:$testExe" @inputs
    if ($LASTEXITCODE -ne 0) { throw "Wallpaper test compilation failed ($LASTEXITCODE)." }
    & $testExe
    if ($LASTEXITCODE -ne 0) { throw "Wallpaper tests failed ($LASTEXITCODE)." }
} finally {
    Remove-Item -LiteralPath $folder -Recurse -Force
}
