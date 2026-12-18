$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (!(Test-Path -LiteralPath $compiler)) { throw 'The x64 .NET Framework compiler is unavailable.' }
$folder = Join-Path ([IO.Path]::GetTempPath()) ('GhostD-Workspaces-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $folder | Out-Null
try {
    $testExe = Join-Path $folder 'WorkspaceTests.exe'
    $inputs = @((Join-Path $root 'src\Workspaces.cs'), (Join-Path $PSScriptRoot 'WorkspaceTests.cs'))
    & $compiler /nologo /target:exe /platform:x64 /langversion:5 /codepage:65001 /warnaserror /main:GhostD.WorkspaceTests /reference:System.Xml.dll "/out:$testExe" @inputs
    if ($LASTEXITCODE -ne 0) { throw "Workspace test compilation failed ($LASTEXITCODE)." }
    & $testExe
    if ($LASTEXITCODE -ne 0) { throw "Workspace tests failed ($LASTEXITCODE)." }
} finally {
    Remove-Item -LiteralPath $folder -Recurse -Force
}
