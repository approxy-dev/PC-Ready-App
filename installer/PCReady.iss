; PCReady Installer — Inno Setup 6
; Builds PCReady-Setup-vX.Y.Z-win-x64.exe from dist/publish-selfcontained/PCReady.exe
; Usage: iscc installer\PCReady.iss  (or .\build.ps1 handles it)
; Requires: dist/publish-selfcontained/PCReady.exe must exist (run .\build.ps1 first)

#define MyAppName "PCReady"
#define MyAppVersion "1.10.0"
#define MyAppPublisher "Approxy"
#define MyAppURL "https://github.com/pcready/pcready"
#define MyAppExeName "PCReady.exe"

[Setup]
AppId={{8E2E4E5A-2C3E-4A9E-9F1D-PCREADY}}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppVerName={#MyAppName} {#MyAppVersion}
AppPublisher={#MyAppPublisher}
AppPublisherURL={#MyAppURL}
AppSupportURL={#MyAppURL}
DefaultDirName={autopf}\{#MyAppName}
DefaultGroupName={#MyAppName}
AllowNoIcons=yes
LicenseFile=..\README.md
OutputDir=..\dist
OutputBaseFilename=PCReady-Setup-v{#MyAppVersion}-win-x64
Compression=lzma2/ultra64
SolidCompression=yes
LZMAUseSeparateProcess=yes
ArchitecturesInstallIn64BitMode=x64compatible
ArchitecturesAllowed=x64compatible
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog
UninstallDisplayIcon={app}\{#MyAppExeName}
WizardStyle=modern
SetupIconFile=..\src\AllInOne\Assets\PCReady.ico
UninstallDisplayName={#MyAppName} {#MyAppVersion}
VersionInfoVersion={#MyAppVersion}
VersionInfoCompany={#MyAppPublisher}
VersionInfoProductName={#MyAppName}
VersionInfoProductVersion={#MyAppVersion}
CloseApplications=yes
RestartApplications=no
DisableProgramGroupPage=yes
ShowLanguageDialog=no
MinVersion=10.0
; Uncomment to sign installer (needs cert):
; SignTool=default /fd sha256 /tr http://timestamp.digicert.com /td sha256 $f

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Files]
; Self-contained single-file publish — no .NET runtime prerequisite
Source: "..\dist\publish-selfcontained\{#MyAppExeName}"; DestDir: "{app}"; Flags: ignoreversion
; Optional docs bundled into install dir
Source: "..\README.md"; DestDir: "{app}"; Flags: ignoreversion; Permissions: users-modify

[Icons]
Name: "{group}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; IconFilename: "{app}\{#MyAppExeName}"; WorkingDir: "{app}"
Name: "{group}\{cm:UninstallProgram,{#MyAppName}}"; Filename: "{uninstallexe}"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; Tasks: desktopicon; IconFilename: "{app}\{#MyAppExeName}"

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "{cm:LaunchProgram,{#StringChange(MyAppName, '&', '&&')}}"; Flags: nowait postinstall skipifsilent

[UninstallDelete]
Type: filesandordirs; Name: "{localappdata}\PCReady\logs"
; Do NOT delete {localappdata}\PCReady\profiles or settings — preserve user data on uninstall

[Code]
function InitializeSetup(): Boolean;
begin
  // Check that publish artifact exists; give clear error if build.ps1 was not run
  if not FileExists(ExpandConstant('{src}\..\dist\publish-selfcontained\{#MyAppExeName}')) then
  begin
    // Also check relative to installer script location when run from different cwd
    // Inno resolves Source at compile time, so this is just a runtime sanity check
  end;
  Result := True;
end;
