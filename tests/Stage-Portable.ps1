param(
    [Parameter(Mandatory=$true)][string]$Executable,
    [Parameter(Mandatory=$true)][string]$OutputFolder
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$version = '0.9.3'
$source = (Resolve-Path -LiteralPath $Executable).Path
if ([Diagnostics.FileVersionInfo]::GetVersionInfo($source).FileVersion -ne "$version.0") {
    throw "The executable is not GhostD $version.0."
}
$output = (New-Item -ItemType Directory -Path $OutputFolder -Force).FullName
$zipName = "GhostD-$version-win-x64.zip"
$sumName = "GHOSTD-$version-SHA256SUMS.txt"
$zip = Join-Path $output $zipName
$sums = Join-Path $output $sumName
if ((Test-Path -LiteralPath $zip) -or (Test-Path -LiteralPath $sums)) {
    throw 'The staging output already exists; choose a fresh folder.'
}

$work = Join-Path ([IO.Path]::GetTempPath()) ('GhostD-Package-' + [guid]::NewGuid().ToString('N'))
$payload = Join-Path $work 'payload'
$unpacked = Join-Path $work 'unpacked'
New-Item -ItemType Directory -Path $payload -Force | Out-Null
try {
    Copy-Item -LiteralPath $source -Destination (Join-Path $payload 'GhostD.exe')
    $required = 'README.md','LICENSE','CHANGELOG.md','SECURITY.md','PRIVACY.md','THIRD-PARTY-NOTICES.md'
    foreach ($name in $required) { Copy-Item -LiteralPath (Join-Path $root $name) -Destination $payload }
    $docs = New-Item -ItemType Directory -Path (Join-Path $payload 'docs')
    Copy-Item -LiteralPath (Join-Path $root 'docs\RELEASE-VERIFICATION.md') -Destination $docs.FullName
    $sdk = New-Item -ItemType Directory -Path (Join-Path $payload 'src\web') -Force
    Copy-Item -LiteralPath (Join-Path $root 'src\web\LICENSE.txt') -Destination $sdk.FullName
    Compress-Archive -Path (Join-Path $payload '*') -DestinationPath $zip
    Expand-Archive -LiteralPath $zip -DestinationPath $unpacked
    foreach ($file in Get-ChildItem -LiteralPath $payload -File -Recurse) {
        $rel = $file.FullName.Substring($payload.Length + 1)
        $extracted = Join-Path $unpacked $rel
        if ((Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash -ne (Get-FileHash -LiteralPath $extracted -Algorithm SHA256).Hash) {
            throw "Extracted file failed hash validation: $rel"
        }
    }
    $hash = (Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash.ToLowerInvariant()
    "$hash  $zipName" | Set-Content -LiteralPath $sums -Encoding ASCII
    Write-Output 'Staged ZIP passed extraction and file integrity checks. Startup and real WSL acceptance require a disposable Windows profile.'
} finally {
    Remove-Item -LiteralPath $work -Recurse -Force
}
