param([switch]$Run)

$ErrorActionPreference = 'Stop'
$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$compiler = Join-Path $framework 'csc.exe'
if (-not (Test-Path -LiteralPath $compiler)) {
    throw 'The Windows .NET Framework 4.x compiler is missing.'
}

$output = Join-Path $PSScriptRoot 'dist'
New-Item -ItemType Directory -Path $output -Force | Out-Null
$exe = Join-Path $output 'GhostD.exe'
$references = @(
    'WPF\WindowsBase.dll'
    'WPF\PresentationCore.dll'
    'WPF\PresentationFramework.dll'
    'System.Xaml.dll'
    'System.IO.Compression.dll'
    'System.IO.Compression.FileSystem.dll'
)
$resources = @{
    'src\Studio.xaml' = 'GhostD.Studio.xaml'
    'skins\Tide Clock.ini' = 'GhostD.Clock.ini'
    'skins\System Pulse.ini' = 'GhostD.System.ini'
    'layouts\GhostD Starter.ini' = 'GhostD.StarterLayout.ini'
    'layouts\GhostD Focus.ini' = 'GhostD.FocusLayout.ini'
}
$arguments = @('/nologo', '/target:winexe', '/langversion:5', '/codepage:65001', '/optimize+', '/warnaserror', "/out:$exe")
$arguments += $references | ForEach-Object { '/reference:' + (Join-Path $framework $_) }
$arguments += $resources.GetEnumerator() | ForEach-Object {
    '/resource:' + (Join-Path $PSScriptRoot $_.Key) + ',' + $_.Value
}
$arguments += Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot 'src') -Filter '*.cs' | ForEach-Object FullName

& $compiler @arguments
if ($LASTEXITCODE -ne 0) {
    throw "Build failed (csc exit $LASTEXITCODE)."
}
Write-Output $exe
if ($Run) { Start-Process -FilePath $exe }
