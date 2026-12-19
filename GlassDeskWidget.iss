#define MyAppName "Glass Desk Widget"
#define MyAppVersion "0.1.0"
#define MyAppPublisher "Glass Desk Widget"
#define MyAppExeName "GlassDeskWidget.exe"

[Setup]
AppId={{B1A2E3D4-9C87-4B65-A321-7F00AABBCCDD}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppPublisher={#MyAppPublisher}
DefaultDirName={autopf}\Glass Desk Widget
DefaultGroupName={#MyAppName}
OutputDir=installer
OutputBaseFilename=GlassDeskWidget-Setup
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
ArchitecturesInstallIn64BitMode=x64
PrivilegesRequired=lowest
UninstallDisplayIcon={app}\{#MyAppExeName}

[Tasks]
Name: "desktopicon"; Description: "Создать ярлык на рабочем столе"; GroupDescription: "Дополнительные параметры:"; Flags: unchecked
Name: "autostart"; Description: "Запускать виджет при входе в Windows"; GroupDescription: "Дополнительные параметры:"; Flags: unchecked

[Files]
Source: "publish\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\Glass Desk Widget"; Filename: "{app}\{#MyAppExeName}"
Name: "{autodesktop}\Glass Desk Widget"; Filename: "{app}\{#MyAppExeName}"; Tasks: desktopicon
Name: "{userstartup}\Glass Desk Widget"; Filename: "{app}\{#MyAppExeName}"; Tasks: autostart

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "Запустить Glass Desk Widget"; Flags: postinstall nowait skipifsilent

[UninstallDelete]
Type: files; Name: "{userstartup}\Glass Desk Widget.lnk"
