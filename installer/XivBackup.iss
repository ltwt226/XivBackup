#define AppVersion GetEnv("XIVBACKUP_VERSION")
#if AppVersion == ""
  #error Build this installer with the BuildInstaller MSBuild target.
#endif

[Setup]
AppId={{8F9CF3C2-2D43-4D05-A176-C0C9438D4826}
AppName=XivBackup
AppVersion={#AppVersion}
VersionInfoVersion={#AppVersion}.0
AppPublisher=XivBackup
DefaultDirName={localappdata}\Programs\XivBackup
DefaultGroupName=XivBackup
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
UninstallDisplayIcon={app}\XivBackup.exe
SetupIconFile=..\src\XivBackup.App\Assets\XivBackup.ico
OutputDir=..\artifacts\installer
OutputBaseFilename=XivBackup-Setup-win-x64
Compression=lzma2
SolidCompression=yes
WizardStyle=modern

[Tasks]
Name: "desktopicon"; Description: "Create a desktop shortcut"; GroupDescription: "Additional shortcuts:"; Flags: unchecked

[Files]
Source: "..\artifacts\publish\win-x64\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: ".xivbackup-installed"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\XivBackup"; Filename: "{app}\XivBackup.exe"
Name: "{autodesktop}\XivBackup"; Filename: "{app}\XivBackup.exe"; Tasks: desktopicon

[Run]
Filename: "{app}\XivBackup.exe"; Description: "Launch XivBackup"; Flags: nowait postinstall skipifsilent
