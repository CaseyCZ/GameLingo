#ifndef BuildVersion
  #error BuildVersion must be provided from shared/version.json
#endif
[Setup]
AppId=GameLingo.Windows
AppName=GameLingo
AppVersion={#BuildVersion}
DefaultDirName={localappdata}\Programs\GameLingo
DefaultGroupName=GameLingo
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
OutputDir=dist
OutputBaseFilename=GameLingo-Windows-x64-Setup
Compression=lzma2
SolidCompression=yes
CloseApplications=yes
[Files]
Source: "publish\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs
[Icons]
Name: "{group}\GameLingo"; Filename: "{app}\GameLingo.Windows.exe"
[Run]
Filename: "{app}\GameLingo.Windows.exe"; Description: "Launch GameLingo"; Flags: nowait postinstall skipifsilent
