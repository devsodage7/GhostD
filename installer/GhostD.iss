; ghost|D per-user Windows installer (Inno Setup 6.7+).
; Build from the repository root with Build-Installer.ps1.

#ifndef AppVersion
  #define AppVersion "0.9.2"
#endif
#ifndef Version4
  #define Version4 AppVersion + ".0"
#endif
#ifndef SourceRoot
  #define SourceRoot ".."
#endif
#ifndef SourceExe
  #define SourceExe SourceRoot + "\dist\GhostD.exe"
#endif
#ifndef OutputDir
  #define OutputDir SourceRoot + "\dist"
#endif
#ifndef IconFile
  #define IconFile SourceRoot + "\installer\GhostD.ico"
#endif

[Setup]
AppId={{8E4C2A57-6D1B-4B9F-9A3E-2F7C1D5B6A90}
AppName=ghost|D
AppVersion={#AppVersion}
AppVerName=ghost|D {#AppVersion}
AppPublisher=Devraj Arun Sodage
AppPublisherURL=https://github.com/devsodage7/GhostD
AppSupportURL=https://github.com/devsodage7/GhostD/issues
AppUpdatesURL=https://github.com/devsodage7/GhostD/releases/latest
AppCopyright=Copyright (c) 2026 Devraj Arun Sodage
AppComments=Desktop widgets, live wallpapers, taskbar styling and workspaces
VersionInfoVersion={#Version4}
VersionInfoTextVersion={#AppVersion}
VersionInfoProductVersion={#AppVersion}
VersionInfoCompany=Devraj Arun Sodage
VersionInfoDescription=ghost|D setup
VersionInfoProductName=ghost|D
VersionInfoCopyright=Copyright (c) 2026 Devraj Arun Sodage
DefaultDirName={autopf}\GhostD
DefaultGroupName=GhostD
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0
OutputDir={#OutputDir}
OutputBaseFilename=GhostD-Setup-{#AppVersion}
SetupIconFile={#IconFile}
UninstallDisplayIcon={app}\GhostD.exe
UninstallDisplayName=ghost|D
LicenseFile={#SourceRoot}\LICENSE
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
CloseApplications=yes
RestartApplications=no
SetupLogging=yes
UsePreviousTasks=yes

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "Create a &desktop shortcut"; GroupDescription: "Shortcuts:"
Name: "autostart"; Description: "Start ghost|D when I &sign in to Windows"; GroupDescription: "Startup:"

[Files]
Source: "{#SourceExe}"; DestDir: "{app}"; DestName: "GhostD.exe"; Flags: ignoreversion
Source: "{#SourceRoot}\README.md"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#SourceRoot}\LICENSE"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#SourceRoot}\CHANGELOG.md"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#SourceRoot}\PRIVACY.md"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#SourceRoot}\SECURITY.md"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#SourceRoot}\THIRD-PARTY-NOTICES.md"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#SourceRoot}\docs\RELEASE-VERIFICATION.md"; DestDir: "{app}\docs"; Flags: ignoreversion
Source: "{#SourceRoot}\src\web\LICENSE.txt"; DestDir: "{app}\licenses"; DestName: "WebView2.txt"; Flags: ignoreversion

[Icons]
Name: "{group}\GhostD"; Filename: "{app}\GhostD.exe"; WorkingDir: "{app}"; Comment: "ghost|D desktop studio"
Name: "{group}\Uninstall GhostD"; Filename: "{uninstallexe}"
Name: "{autodesktop}\GhostD"; Filename: "{app}\GhostD.exe"; WorkingDir: "{app}"; Comment: "ghost|D desktop studio"; Tasks: desktopicon

[Registry]
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "GhostD"; ValueData: """{app}\GhostD.exe"" --startup"; Flags: uninsdeletevalue; Tasks: autostart
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: none; ValueName: "GhostD"; Flags: deletevalue; Tasks: not autostart

[Run]
Filename: "{app}\GhostD.exe"; Description: "Launch ghost|D"; Flags: nowait postinstall skipifsilent

[UninstallRun]
Filename: "{app}\GhostD.exe"; Parameters: "--exit"; Flags: runhidden; Check: AppExeExists

[Code]
function AppExeExists(): Boolean;
begin
  Result := FileExists(ExpandConstant('{app}\GhostD.exe'));
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  ResultCode: Integer;
begin
  if AppExeExists() then
    Exec(ExpandConstant('{app}\GhostD.exe'), '--exit', '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
  Result := '';
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
begin
  if CurUninstallStep = usUninstall then
    RegDeleteValue(HKCU, 'Software\Microsoft\Windows\CurrentVersion\Run', 'GhostD');
end;
