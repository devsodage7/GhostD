$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$compiler = Join-Path $framework 'csc.exe'
if (!(Test-Path -LiteralPath $compiler)) { throw 'The x64 .NET Framework compiler is unavailable.' }
$folder = Join-Path ([IO.Path]::GetTempPath()) ('GhostD-Taskbar-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $folder | Out-Null
try {
    $testExe = Join-Path $folder 'TaskbarTests.exe'
    $inputs = @((Join-Path $root 'src\TaskbarLogic.cs'), (Join-Path $root 'src\Taskbar.cs'),
        (Join-Path $PSScriptRoot 'TaskbarTests.cs'), (Join-Path $PSScriptRoot 'TestFiles.cs'))
    $references = @('System.Core','System.Xml') | ForEach-Object { "/reference:$framework\$_.dll" }
    & $compiler /nologo /target:exe /platform:x64 /langversion:5 /codepage:65001 /warnaserror /main:GhostD.TaskbarTests @references "/out:$testExe" @inputs
    if ($LASTEXITCODE -ne 0) { throw "Taskbar test compilation failed ($LASTEXITCODE)." }
    & $testExe
    if ($LASTEXITCODE -ne 0) { throw "Taskbar tests failed ($LASTEXITCODE)." }
} finally {
    Remove-Item -LiteralPath $folder -Recurse -Force
}
