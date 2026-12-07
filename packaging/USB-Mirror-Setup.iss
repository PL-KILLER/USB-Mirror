[Setup]
AppId=KILLER.USBMirror
AppName=USB Mirror
AppVersion=3.8.1
AppPublisher=KILLER
DefaultDirName={localappdata}\Programs\KILLER\USB Mirror
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
DisableProgramGroupPage=yes
OutputDir=..\release
OutputBaseFilename=USB-Mirror-v3.8.1-Setup-x64
SetupIconFile=..\dist\assets\shortcut-circle.ico
UninstallDisplayIcon={app}\USB Mirror.exe
Compression=lzma2
SolidCompression=yes
CloseApplications=yes

[Tasks]
Name: desktopicon; Description: "Create a desktop shortcut"

[Files]
Source: "..\dist\*"; DestDir: "{app}"; Excludes: "settings.json,events.log,events.log.old"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "..\dist\settings.json"; DestDir: "{app}"; Flags: onlyifdoesntexist uninsneveruninstall

[Icons]
Name: "{userprograms}\USB Mirror"; Filename: "{app}\USB Mirror.exe"; WorkingDir: "{app}"; IconFilename: "{app}\assets\shortcut-circle.ico"
Name: "{userdesktop}\USB Mirror"; Filename: "{app}\USB Mirror.exe"; WorkingDir: "{app}"; IconFilename: "{app}\assets\shortcut-circle.ico"; Tasks: desktopicon

[Run]
Filename: "{app}\USB Mirror.exe"; Description: "Launch USB Mirror"; Flags: nowait postinstall skipifsilent
