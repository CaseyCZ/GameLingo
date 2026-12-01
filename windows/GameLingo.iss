; GameLingo per-user x64 development installer. AppId must remain stable.
#ifndef AppVersion
  #error AppVersion required
#endif
#ifndef StageDir
  #error StageDir required
#endif
#ifndef OutputDir
  #error OutputDir required
#endif

[Setup]
AppId=CaseyCZ.GameLingo.Windows
AppName=GameLingo
AppVersion={#AppVersion}
AppPublisher=CaseyCZ
AppPublisherURL=https://github.com/CaseyCZ/GameLingo
DefaultDirName={localappdata}\Programs\GameLingo
DefaultGroupName=GameLingo
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.19041
UninstallDisplayName=GameLingo
UninstallDisplayIcon={app}\GameLingo.Windows.exe
DisableProgramGroupPage=yes
OutputDir={#OutputDir}
OutputBaseFilename=GameLingo-Windows-x64-Setup
SetupIconFile={#StageDir}\GameLingo.ico
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
CloseApplications=yes
RestartApplications=no
VersionInfoVersion={#AppVersion}.0
VersionInfoDescription=GameLingo Windows Setup
VersionInfoCompany=CaseyCZ
VersionInfoProductName=GameLingo

[Languages]
Name: "czech"; MessagesFile: "compiler:Languages\Czech.isl"
Name: "english"; MessagesFile: "compiler:Default.isl"
Name: "slovak"; MessagesFile: "compiler:Languages\Slovak.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Files]
Source: "{#StageDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{userprograms}\GameLingo"; Filename: "{app}\GameLingo.Windows.exe"; WorkingDir: "{app}"; IconFilename: "{app}\GameLingo.Windows.exe"
Name: "{userdesktop}\GameLingo"; Filename: "{app}\GameLingo.Windows.exe"; WorkingDir: "{app}"; IconFilename: "{app}\GameLingo.Windows.exe"; Tasks: desktopicon

[Run]
Filename: "{app}\GameLingo.Windows.exe"; Description: "{cm:LaunchProgram,GameLingo}"; Flags: nowait postinstall skipifsilent
