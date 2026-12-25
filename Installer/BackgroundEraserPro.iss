; Inno Setup 6 Script — Background Eraser Pro by NitaiStudio (Made in India)
; Official Identity: NitaiStudio.BackgroundEraserPro
; PFN: NitaiStudio.BackgroundEraserPro_pd867tecq7eyy

#define MyAppName "Background Eraser Pro"
#define MyAppVersion "1.0.0"
#define MyAppPublisher "Nitai Studio"
#define MyAppURL "https://www.nitaistudio.org"
#define MyAppSupportURL "mailto:support@nitaistudio.org"
#define MyAppExeName "BackgroundEraserPro.exe"
#define MyPublishDir "..\publish\win-x64"

[Setup]
AppId={{8F54B29D-2E8C-45F6-A69D-2A8A76E51D90}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppVerName={#MyAppName} {#MyAppVersion}
AppPublisher={#MyAppPublisher}
AppPublisherURL={#MyAppURL}
AppSupportURL={#MyAppSupportURL}
AppUpdatesURL={#MyAppURL}
AppCopyright=Copyright (C) 2026 NitaiStudio. Made in India.
DefaultDirName={autopf}\NitaiStudio\Background Eraser Pro
DefaultGroupName=Background Eraser Pro
DisableProgramGroupPage=yes
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.17763
OutputDir=Output
OutputBaseFilename=BackgroundEraserPro-Setup-{#MyAppVersion}-x64
SetupIconFile=assets\app.ico
WizardImageFile=assets\wizard_large.bmp
WizardSmallImageFile=assets\wizard_small.bmp
UninstallDisplayIcon={app}\{#MyAppExeName}
UninstallDisplayName={#MyAppName}
Compression=lzma2/ultra64
SolidCompression=yes
WizardStyle=modern
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog
ChangesAssociations=yes
LicenseFile=..\Documentation\LICENSES_AND_NOTICES.md
VersionInfoVersion=1.0.0.0
VersionInfoCompany=Nitai Studio
VersionInfoDescription=Background Eraser Pro — Offline Background Removal & Image Editor
VersionInfoProductName=Background Eraser Pro

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Files]
Source: "{#MyPublishDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "..\Documentation\*"; DestDir: "{app}\Documentation"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{autoprograms}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; Comment: "Remove. Refine. Create. — By NitaiStudio"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; Tasks: desktopicon

[Registry]
Root: HKA; Subkey: "Software\Classes\.bep"; ValueType: string; ValueName: ""; ValueData: "NitaiStudio.BackgroundEraserPro.Project"; Flags: uninsdeletevalue
Root: HKA; Subkey: "Software\Classes\NitaiStudio.BackgroundEraserPro.Project"; ValueType: string; ValueName: ""; ValueData: "Background Eraser Pro Project"; Flags: uninsdeletekey
Root: HKA; Subkey: "Software\Classes\NitaiStudio.BackgroundEraserPro.Project\DefaultIcon"; ValueType: string; ValueName: ""; ValueData: "{app}\{#MyAppExeName},0"
Root: HKA; Subkey: "Software\Classes\NitaiStudio.BackgroundEraserPro.Project\shell\open\command"; ValueType: string; ValueName: ""; ValueData: """{app}\{#MyAppExeName}"" ""%1"""

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "{cm:LaunchProgram,{#StringChange(MyAppName, '&', '&&')}}"; Flags: nowait postinstall skipifsilent
