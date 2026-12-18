param(
    [Parameter(Mandatory=$true)][string]$Setup,
    [string]$ChecksumFile = '',
    [switch]$LaunchTest
)

$ErrorActionPreference = 'Stop'

function Check([bool]$ok, [string]$message) {
    if (!$ok) { throw "Installer check failed: $message" }
    Write-Output "PASS installer: $message"
}

$setupPath = (Resolve-Path -LiteralPath $Setup).Path
$fileName = Split-Path -Leaf $setupPath
if ($fileName -notmatch '^GhostD-Setup-(\d+\.\d+\.\d+)\.exe$') {
    throw "Unexpected setup file name: $fileName"
}
$version = $Matches[1]
$expected = [version]$version
$info = [Diagnostics.FileVersionInfo]::GetVersionInfo($setupPath)
Check ($info.FileMajorPart -eq $expected.Major -and $info.FileMinorPart -eq $expected.Minor -and
    $info.FileBuildPart -eq $expected.Build -and $info.FilePrivatePart -eq 0) 'setup version resource matches its file name'
Check ($info.ProductVersion.Trim() -eq $version) 'setup product version matches its file name'
Check ($info.ProductName.Trim() -eq 'ghost|D') 'setup product name is ghost|D'
$hash = (Get-FileHash -LiteralPath $setupPath -Algorithm SHA256).Hash.ToLowerInvariant()
if ($ChecksumFile) {
    $sumsPath = (Resolve-Path -LiteralPath $ChecksumFile).Path
    $entries = @(Get-Content -LiteralPath $sumsPath)
    Check ($entries -contains "$hash  $fileName") 'checksum file contains the setup hash'
}

$runPath = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
$uninstallKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\{8E4C2A57-6D1B-4B9F-9A3E-2F7C1D5B6A90}_is1'
$existingRun = (Get-ItemProperty -Path $runPath -Name GhostD -ErrorAction SilentlyContinue).GhostD
$desktopLnk = Join-Path ([Environment]::GetFolderPath('Desktop')) 'GhostD.lnk'
$startMenu = Join-Path ([Environment]::GetFolderPath('Programs')) 'GhostD'
if ($existingRun -or (Test-Path -LiteralPath $desktopLnk) -or (Test-Path -LiteralPath $startMenu) -or (Test-Path -LiteralPath $uninstallKey)) {
    throw 'An existing GhostD startup entry, shortcut or installation was found; refusing to overwrite it during the install smoke test.'
}

$testDir = Join-Path ([IO.Path]::GetTempPath()) ('GhostD-InstallTest-' + [guid]::NewGuid().ToString('N'))
$log = Join-Path ([IO.Path]::GetTempPath()) ('GhostD-InstallTest-' + [guid]::NewGuid().ToString('N') + '.log')
$installedExe = Join-Path $testDir 'GhostD.exe'
$profileDir = Join-Path $env:LOCALAPPDATA 'GhostD'
$hadProfile = Test-Path -LiteralPath $profileDir
$app = $null

try {
    $installArgs = @('/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART', '/SP-', "/DIR=$testDir", "/LOG=$log")
    $install = Start-Process -FilePath $setupPath -ArgumentList $installArgs -PassThru -Wait
    Check ($install.ExitCode -eq 0) 'silent per-user install exits successfully'
    foreach ($name in 'GhostD.exe', 'README.md', 'LICENSE', 'CHANGELOG.md', 'PRIVACY.md', 'SECURITY.md',
        'THIRD-PARTY-NOTICES.md', 'docs\RELEASE-VERIFICATION.md', 'licenses\WebView2.txt', 'unins000.exe') {
        Check (Test-Path -LiteralPath (Join-Path $testDir $name)) "installed $name"
    }
    $installedInfo = [Diagnostics.FileVersionInfo]::GetVersionInfo($installedExe)
    Check ($installedInfo.FileVersion -eq "$version.0") 'installed executable has the expected version'
    $runValue = (Get-ItemProperty -Path $runPath -Name GhostD -ErrorAction SilentlyContinue).GhostD
    Check ($runValue -eq "`"$installedExe`" --startup") 'installer writes the hidden startup entry'
    Check (Test-Path -LiteralPath $desktopLnk) 'desktop shortcut is created by default'
    if (Test-Path -LiteralPath $desktopLnk) {
        $shell = New-Object -ComObject WScript.Shell
        $shortcut = $shell.CreateShortcut($desktopLnk)
        Check ($shortcut.TargetPath -eq $installedExe) 'desktop shortcut points to the installed executable'
        Check ($shortcut.WorkingDirectory -eq $testDir) 'desktop shortcut uses the install folder'
    }
    Check (Test-Path -LiteralPath (Join-Path $startMenu 'GhostD.lnk')) 'Start Menu shortcut is created'
    Check (Test-Path -LiteralPath (Join-Path $startMenu 'Uninstall GhostD.lnk')) 'Start Menu uninstall shortcut is created'
    Check (Test-Path -LiteralPath $uninstallKey) 'Apps and Features uninstall entry is created'
    if (Test-Path -LiteralPath $uninstallKey) {
        $uninstallInfo = Get-ItemProperty -Path $uninstallKey
        Check ($uninstallInfo.DisplayName -eq 'ghost|D') 'uninstall entry name is ghost|D'
        Check ($uninstallInfo.DisplayVersion -eq $version) 'uninstall entry version matches'
        Check ($uninstallInfo.InstallLocation.TrimEnd('\') -eq $testDir.TrimEnd('\')) 'uninstall entry points to the install folder'
    }

    if ($LaunchTest) {
        $app = Start-Process -FilePath $installedExe -ArgumentList '--startup' -PassThru
        Start-Sleep -Seconds 4
        Check (!$app.HasExited) 'installed app stays running when started hidden at sign-in'
        $exit = Start-Process -FilePath $installedExe -ArgumentList '--exit' -PassThru -Wait
        Check ($exit.ExitCode -eq 0) '--exit command exits successfully'
        Check ($app.WaitForExit(10000)) '--exit stops the hidden startup instance'
        $again = Start-Process -FilePath $installedExe -ArgumentList '--exit' -PassThru -Wait
        Check ($again.ExitCode -eq 0) '--exit is harmless when no instance is running'
    }

    $uninstaller = Join-Path $testDir 'unins000.exe'
    $uninstall = Start-Process -FilePath $uninstaller -ArgumentList @('/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART') -PassThru -Wait
    Check ($uninstall.ExitCode -eq 0) 'silent uninstall exits successfully'
    $deadline = [DateTime]::UtcNow.AddSeconds(12)
    while ((Test-Path -LiteralPath $testDir) -and [DateTime]::UtcNow -lt $deadline) { Start-Sleep -Milliseconds 250 }
    Check (!(Test-Path -LiteralPath $testDir)) 'uninstaller removes the install folder'
    Check (!(Test-Path -LiteralPath $desktopLnk)) 'uninstaller removes the desktop shortcut'
    Check (!(Test-Path -LiteralPath $startMenu)) 'uninstaller removes the Start Menu shortcuts'
    Check (!(Test-Path -LiteralPath $uninstallKey)) 'uninstaller removes the Apps and Features entry'
    $runAfter = (Get-ItemProperty -Path $runPath -Name GhostD -ErrorAction SilentlyContinue).GhostD
    Check ([string]::IsNullOrEmpty($runAfter)) 'uninstaller removes the startup entry'
} finally {
    if ($app -ne $null -and !$app.HasExited) { try { $app.Kill() } catch { } }
    Get-Process GhostD -ErrorAction SilentlyContinue | ForEach-Object {
        try { if ($_.Path -eq $installedExe) { Stop-Process -Id $_.Id -Force } } catch { }
    }
    if (Test-Path -LiteralPath (Join-Path $testDir 'unins000.exe')) {
        try { Start-Process -FilePath (Join-Path $testDir 'unins000.exe') -ArgumentList @('/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART') -Wait | Out-Null } catch { }
        Start-Sleep -Milliseconds 800
    }
    if (Test-Path -LiteralPath $testDir) { Remove-Item -LiteralPath $testDir -Recurse -Force -ErrorAction SilentlyContinue }
    $currentRun = (Get-ItemProperty -Path $runPath -Name GhostD -ErrorAction SilentlyContinue).GhostD
    if ($currentRun -like "*$testDir*") { Remove-ItemProperty -Path $runPath -Name GhostD -ErrorAction SilentlyContinue }
    if (Test-Path -LiteralPath $desktopLnk) { Remove-Item -LiteralPath $desktopLnk -Force -ErrorAction SilentlyContinue }
    if (Test-Path -LiteralPath $startMenu) { Remove-Item -LiteralPath $startMenu -Recurse -Force -ErrorAction SilentlyContinue }
    if (Test-Path -LiteralPath $uninstallKey) {
        $left = Get-ItemProperty -Path $uninstallKey -ErrorAction SilentlyContinue
        if ($left -and $left.InstallLocation -like "*$testDir*") { Remove-Item -LiteralPath $uninstallKey -Recurse -Force -ErrorAction SilentlyContinue }
    }
    if ($LaunchTest -and !$hadProfile -and (Test-Path -LiteralPath $profileDir)) {
        Remove-Item -LiteralPath $profileDir -Recurse -Force -ErrorAction SilentlyContinue
    }
    if (Test-Path -LiteralPath $log) { Remove-Item -LiteralPath $log -Force -ErrorAction SilentlyContinue }
}
Write-Output 'Installer smoke test passed.'
