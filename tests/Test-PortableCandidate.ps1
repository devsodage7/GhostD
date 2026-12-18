param([Parameter(Mandatory=$true)][string]$Zip)
$ErrorActionPreference = 'Stop'
$zipPath = (Resolve-Path -LiteralPath $Zip).Path
$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$compiler = Join-Path $framework 'csc.exe'
$folder = Join-Path ([IO.Path]::GetTempPath()) ('GhostD-PackageQA-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $folder | Out-Null
try {
    $testExe = Join-Path $folder 'PortableCandidateTests.exe'
    $candidate = Join-Path $folder 'GhostD.exe'
    $testSource = Join-Path $PSScriptRoot 'PortableCandidateTests.cs'
    $references = @('System.Core','System.IO.Compression','System.IO.Compression.FileSystem',
        'System.Xaml','WPF\WindowsBase','WPF\PresentationCore','WPF\PresentationFramework') |
        ForEach-Object { '/reference:' + (Join-Path $framework ($_ + '.dll')) }
    & $compiler /nologo /target:exe /platform:x64 /langversion:5 /codepage:65001 /warnaserror "/out:$testExe" @references $testSource
    if ($LASTEXITCODE -ne 0) { throw "Candidate test compiler failed ($LASTEXITCODE)." }
    & $testExe $zipPath $candidate
    if ($LASTEXITCODE -ne 0) { throw "Candidate test failed ($LASTEXITCODE)." }
} finally {
    Remove-Item -LiteralPath $folder -Recurse -Force
}
