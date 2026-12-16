#ifndef AppVersion
  #error AppVersion is required.
#endif
#ifndef AppDirectory
  #error AppDirectory is required.
#endif

[Setup]
AppId={{45BE173B-CA0F-4F4F-B7E4-41CF1D80485A}
AppName=tka-DiskMap
AppVersion={#AppVersion}
AppVerName=tka-DiskMap v{#AppVersion}
AppPublisher=tka-DiskMap
AppPublisherURL=https://github.com/7081k472/tka-DiskMap
VersionInfoCompany=tka-DiskMap
VersionInfoProductName=tka-DiskMap
VersionInfoVersion={#AppVersion}
DefaultDirName={autopf}\tka-DiskMap
DisableProgramGroupPage=yes
PrivilegesRequired=admin
AppMutex=tka-DiskMap-Running
CloseApplications=no
UsePreviousLanguage=no
SetupArchitecture=x64
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
UninstallDisplayIcon={app}\tka-DiskMap.exe
Compression=lzma2
SolidCompression=yes
OutputBaseFilename=tka-DiskMap-Setup
SetupIconFile=..\Scanner\Scanner.ico

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"
Name: "german"; MessagesFile: "compiler:Languages\German.isl"
Name: "french"; MessagesFile: "compiler:Languages\French.isl"
Name: "spanish"; MessagesFile: "compiler:Languages\Spanish.isl"
Name: "brazilianportuguese"; MessagesFile: "compiler:Languages\BrazilianPortuguese.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; Flags: unchecked

[InstallDelete]
Type: filesandordirs; Name: "{app}\Manual"
Type: files; Name: "{app}\Program\version.json"

[Files]
Source: "{#AppDirectory}\tka-DiskMap.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#AppDirectory}\Manual\*"; DestDir: "{app}\Manual"; Flags: recursesubdirs createallsubdirs
Source: "{#AppDirectory}\Program\version.json"; DestDir: "{app}\Program"
Source: "tka-DiskMap.installed"; DestDir: "{app}"
Source: "..\tka-DiskMap.default.json"; DestDir: "{app}\Program"
Source: "..\LICENSE"; DestDir: "{app}"
Source: "..\THIRD-PARTY-NOTICES.md"; DestDir: "{app}"
Source: "..\Scanner\Notices\netcore-license.txt"; DestDir: "{app}\Source\Scanner\Notices"
Source: "..\Scanner\Notices\netcore-third-party.txt"; DestDir: "{app}\Source\Scanner\Notices"
Source: "..\Scanner\Notices\windowsdesktop-license.txt"; DestDir: "{app}\Source\Scanner\Notices"

[Icons]
Name: "{autoprograms}\tka-DiskMap"; Filename: "{app}\tka-DiskMap.exe"

Name: "{autodesktop}\tka-DiskMap"; Filename: "{app}\tka-DiskMap.exe"; Tasks: desktopicon

[UninstallDelete]
Type: dirifempty; Name: "{app}\Program"

[Run]
Filename: "{app}\tka-DiskMap.exe"; Description: "{cm:LaunchProgram,tka-DiskMap}"; Flags: nowait postinstall skipifsilent
