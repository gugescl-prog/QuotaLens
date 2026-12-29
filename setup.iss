[Setup]
AppId=QuotaLens.Windows
AppName=QuotaLens
AppVersion={#Version}
AppPublisher=QuotaLens contributors
AppPublisherURL=https://github.com/gugescl-prog/QuotaLens
AppUpdatesURL=https://github.com/gugescl-prog/QuotaLens/releases
DefaultDirName={localappdata}\Programs\QuotaLens
PrivilegesRequired=lowest
DisableDirPage=yes
DisableProgramGroupPage=yes
DisableWelcomePage=yes
DisableFinishedPage=yes
UsePreviousAppDir=no
MinVersion=10.0.17763
UninstallDisplayIcon={app}\QuotaLens.TitleBar.exe
OutputDir=dist
OutputBaseFilename=QuotaLens-Setup
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
CloseApplications=yes
RestartApplications=no

[Tasks]
Name: "startup"; Description: "Start the title bar at sign-in / 登录时启动额度条"

[Files]
Source: "build\QuotaLens.TitleBar.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "build\QuotaLens.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "build\marketplace\*"; DestDir: "{app}\marketplace"; Flags: recursesubdirs ignoreversion
Source: "README*.md"; DestDir: "{app}"; Flags: ignoreversion
Source: "docs\*.png"; DestDir: "{app}\docs"; Flags: ignoreversion
Source: "LICENSE"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{userprograms}\QuotaLens\QuotaLens Title Bar"; Filename: "{app}\QuotaLens.TitleBar.exe"
Name: "{userprograms}\QuotaLens\QuotaLens Meter"; Filename: "{app}\QuotaLens.exe"
Name: "{userstartup}\QuotaLens Title Bar"; Filename: "{app}\QuotaLens.TitleBar.exe"; Tasks: startup

[InstallDelete]
Type: files; Name: "{userstartup}\QuotaLens Title Bar.lnk"

[Run]
Filename: "{app}\QuotaLens.TitleBar.exe"; Flags: nowait skipifsilent

[UninstallRun]
Filename: "{app}\QuotaLens.TitleBar.exe"; Parameters: "--stop"; Flags: runhidden skipifdoesntexist; RunOnceId: "stopTitleBar"
Filename: "{app}\QuotaLens.exe"; Parameters: "--stop"; Flags: runhidden skipifdoesntexist; RunOnceId: "stopMeter"

[Code]
function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  Code: Integer;
  Bar, Meter: String;
begin
  Result := '';
  Bar := ExpandConstant('{app}\QuotaLens.TitleBar.exe');
  Meter := ExpandConstant('{app}\QuotaLens.exe');
  if FileExists(Bar) then
    Exec(Bar, '--stop', '', SW_HIDE, ewWaitUntilTerminated, Code);
  if FileExists(Meter) then
    Exec(Meter, '--stop', '', SW_HIDE, ewWaitUntilTerminated, Code);
end;
