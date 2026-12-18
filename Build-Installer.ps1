param(
    [string]$Executable = (Join-Path $PSScriptRoot 'dist\GhostD.exe'),
    [string]$OutputFolder = (Join-Path $PSScriptRoot 'dist'),
    [string]$InnoSetup = '',
    [string]$ChecksumFile = ''
)

$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$source = (Resolve-Path -LiteralPath $Executable).Path
$info = [Diagnostics.FileVersionInfo]::GetVersionInfo($source)
$version = '{0}.{1}.{2}' -f $info.FileMajorPart, $info.FileMinorPart, $info.FileBuildPart
$version4 = '{0}.{1}.{2}.{3}' -f $info.FileMajorPart, $info.FileMinorPart, $info.FileBuildPart, $info.FilePrivatePart
if ($version -eq '0.0.0') { throw 'The executable has no usable version resource.' }

function Find-Iscc([string]$explicit) {
    if ($explicit) {
        if (!(Test-Path -LiteralPath $explicit)) { throw "ISCC.exe was not found at $explicit." }
        return (Resolve-Path -LiteralPath $explicit).Path
    }
    $candidates = @()
    if ($env:GHOSTD_ISCC) { $candidates += $env:GHOSTD_ISCC }
    $command = Get-Command 'ISCC.exe' -ErrorAction SilentlyContinue
    if ($command) { $candidates += $command.Source }
    $candidates += @(
        (Join-Path ${env:ProgramFiles(x86)} 'Inno Setup 6\ISCC.exe'),
        (Join-Path $env:ProgramFiles 'Inno Setup 6\ISCC.exe'),
        (Join-Path $env:LOCALAPPDATA 'Programs\Inno Setup 6\ISCC.exe'),
        (Join-Path ${env:ProgramFiles(x86)} 'Inno Setup 7\ISCC.exe'),
        (Join-Path $env:ProgramFiles 'Inno Setup 7\ISCC.exe')
    )
    foreach ($candidate in $candidates) {
        if ($candidate -and (Test-Path -LiteralPath $candidate)) { return (Resolve-Path -LiteralPath $candidate).Path }
    }
    throw 'ISCC.exe was not found. Install Inno Setup 6.7+ or pass -InnoSetup.'
}

$iscc = Find-Iscc $InnoSetup
$output = (New-Item -ItemType Directory -Path $OutputFolder -Force).FullName
$setupName = "GhostD-Setup-$version.exe"
$setup = Join-Path $output $setupName
if (Test-Path -LiteralPath $setup) { Remove-Item -LiteralPath $setup -Force }
$icon = Join-Path $root 'installer\GhostD.ico'
if (!(Test-Path -LiteralPath $icon)) { throw "Missing installer icon: $icon" }
$script = Join-Path $root 'installer\GhostD.iss'

$arguments = @(
    '/Qp',
    "/DAppVersion=$version",
    "/DVersion4=$version4",
    "/DSourceRoot=$root",
    "/DSourceExe=$source",
    "/DOutputDir=$output",
    "/DIconFile=$icon",
    $script
)
& $iscc @arguments
if ($LASTEXITCODE -ne 0) { throw "ISCC failed ($LASTEXITCODE)." }
if (!(Test-Path -LiteralPath $setup)) { throw "ISCC did not create $setup." }
$hash = (Get-FileHash -LiteralPath $setup -Algorithm SHA256).Hash.ToLowerInvariant()
if ($ChecksumFile) {
    $folder = Split-Path -Parent $ChecksumFile
    if ($folder) { New-Item -ItemType Directory -Path $folder -Force | Out-Null }
    $lines = @()
    if (Test-Path -LiteralPath $ChecksumFile) {
        $lines = @(Get-Content -LiteralPath $ChecksumFile | Where-Object { $_ -and $_ -notmatch "  $([regex]::Escape($setupName))$" })
    }
    $lines += "$hash  $setupName"
    Set-Content -LiteralPath $ChecksumFile -Value $lines -Encoding ASCII
}
Write-Output $setup
