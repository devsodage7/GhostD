param(
    [string]$Zig = $env:GHOSTD_ZIG,
    [string]$CppWinrt = $env:GHOSTD_CPPWINRT,
    [string]$Output = (Join-Path $PSScriptRoot 'GhostDTaskbar-0.4.dll')
)

$ErrorActionPreference = 'Stop'
if (!$Zig) {
    $command = Get-Command zig -ErrorAction SilentlyContinue
    if ($command) { $Zig = $command.Source }
}
if (!$Zig) { throw 'Set GHOSTD_ZIG or pass -Zig with the path to zig.exe.' }
if (!$CppWinrt) { throw 'Set GHOSTD_CPPWINRT or pass -CppWinrt with the path to cppwinrt.exe.' }
if (!(Test-Path -LiteralPath $Zig)) { throw "Zig not found: $Zig" }
if (!(Test-Path -LiteralPath $CppWinrt)) { throw "cppwinrt not found: $CppWinrt" }

$root = $PSScriptRoot
$work = Join-Path $env:TEMP 'GhostD-native-build'
$gen = Join-Path $env:TEMP 'GhostD-native-gen'
$headers = Join-Path $gen 'winrt'
New-Item -ItemType Directory -Path $work -Force | Out-Null
New-Item -ItemType Directory -Path $gen -Force | Out-Null

if (!(Test-Path -LiteralPath (Join-Path $headers 'Windows.UI.Xaml.Media.h')) -or
    !(Test-Path -LiteralPath (Join-Path $headers 'Windows.Foundation.h'))) {
    $metadata = 'C:\Windows\System32\WinMetadata'
    Push-Location $metadata
    try {
        & $CppWinrt -input local -reference local -output $gen -base
        if ($LASTEXITCODE) { throw "cppwinrt failed ($LASTEXITCODE)" }
    } finally { Pop-Location }
}

# The MinGW import libraries do not expose RoOriginateLanguageException, which
# the generated C++/WinRT base header references. A three-line import library
# keeps the helper linked against combase.dll like a normal Windows binary.
$def = Join-Path $work 'combase-extra.def'
@'
LIBRARY combase.dll
EXPORTS
RoOriginateLanguageException
'@ | Set-Content -LiteralPath $def -Encoding ASCII
$lib = Join-Path $work 'libcombase-extra.a'
& $Zig dlltool -d $def -D combase.dll -l $lib
if ($LASTEXITCODE) { throw "dlltool failed ($LASTEXITCODE)" }

$env:ZIG_GLOBAL_CACHE_DIR = Join-Path $work 'zig-cache'
$env:ZIG_LOCAL_CACHE_DIR = Join-Path $work 'zig-cache-local'
$source = Join-Path $root 'GhostDTaskbar.cpp'
$definition = Join-Path $root 'GhostDTaskbar.def'

& $Zig c++ -target x86_64-windows-gnu -std=c++20 -O1 -shared -I $gen -o $Output $source $definition `
    -L $work -lcombase-extra -lole32 -loleaut32 -luser32 -ldwmapi `
    -lapi-ms-win-core-winrt-l1-1-0 -lapi-ms-win-core-winrt-error-l1-1-0
if ($LASTEXITCODE) { throw "helper build failed ($LASTEXITCODE)" }

Get-Item -LiteralPath $Output | Select-Object FullName, Length, LastWriteTime
