; Inno Setup script for the Windows installer (wizard with progress bar, per-user, no admin).
; Built by scripts/windows/build-installer.ps1, which passes:
;   /DAppVersion=1.2.3  /DStageDir=<folder with ActivityLogger.exe + api\>  /DArch=x64|arm64  /DOutputDir=<dist>

#ifndef AppVersion
  #define AppVersion "0.3.0"
#endif
#ifndef NumericVersion
  ; Windows file-version fields accept digits only (no "-beta" suffix).
  #define NumericVersion AppVersion
#endif
#ifndef Arch
  #define Arch "x64"
#endif
#ifndef StageDir
  #define StageDir "..\..\dist\windows-" + Arch + "\stage"
#endif
#ifndef OutputDir
  #define OutputDir "..\..\dist"
#endif

#define AppName "Activity Logger"
#define AppExe "ActivityLogger.exe"
#define DashboardUrl "http://localhost:5080"

[Setup]
AppId={{8C5B2E57-3F0A-4C8E-9C51-6D3B1F2A7E41}
AppName={#AppName}
AppVersion={#AppVersion}
AppVerName={#AppName} {#AppVersion}
AppPublisher=Activity Logger
AppPublisherURL=https://github.com/Gabriel-Popaa/Mahdi-Activity-logger
AppSupportURL=https://github.com/Gabriel-Popaa/Mahdi-Activity-logger/issues
VersionInfoVersion={#NumericVersion}
; Per-user install: no administrator rights, no UAC prompt.
PrivilegesRequired=lowest
DefaultDirName={localappdata}\Programs\ActivityLogger
DisableProgramGroupPage=yes
DisableDirPage=auto
UninstallDisplayName={#AppName}
UninstallDisplayIcon={app}\{#AppExe}
SetupIconFile=..\..\assets\icons\AppIcon.ico
WizardStyle=modern
WizardSizePercent=110
Compression=lzma2/ultra64
SolidCompression=yes
OutputDir={#OutputDir}
OutputBaseFilename=ActivityLogger-Setup-{#Arch}
CloseApplications=yes
RestartApplications=no
#if Arch == "arm64"
ArchitecturesAllowed=arm64
ArchitecturesInstallIn64BitMode=arm64
#else
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
#endif
MinVersion=10.0.17763

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Messages]
WelcomeLabel2=This will install [name/ver] on your computer.%n%nActivity Logger records which apps you use and for how long, window titles, file changes in Desktop/Documents/Downloads, idle time and lock/sleep — into a database on this PC only. It never records what you type or what you copy.%n%nA live dashboard opens in your browser at {#DashboardUrl}.
FinishedLabel=Activity Logger is installed.%n%nIt runs in the system tray (bottom-right, maybe under the ^ arrow). Double-click the tray icon, or open {#DashboardUrl}, to see the live dashboard.

[Tasks]
Name: "autostart"; Description: "Start Activity Logger when I sign in"; GroupDescription: "Startup:"
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[InstallDelete]
; Remove files from an older version (the API folder is replaced wholesale).
Type: filesandordirs; Name: "{app}\api"
; Older source installs used services.json to start a separate API + Node dashboard.
Type: files; Name: "{localappdata}\ActivityLogger\services.json"

[Files]
Source: "{#StageDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{userprograms}\{#AppName}"; Filename: "{app}\{#AppExe}"; Comment: "Record activity and open the live dashboard"
Name: "{userprograms}\{#AppName} Dashboard"; Filename: "{#DashboardUrl}"; IconFilename: "{app}\{#AppExe}"
Name: "{userdesktop}\{#AppName}"; Filename: "{app}\{#AppExe}"; Tasks: desktopicon

[Registry]
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "ActivityLogger"; ValueData: """{app}\{#AppExe}"""; Flags: uninsdeletevalue; Tasks: autostart

[Run]
Filename: "{app}\{#AppExe}"; Description: "Start Activity Logger now"; Flags: nowait postinstall skipifsilent
Filename: "{#DashboardUrl}"; Description: "Open the dashboard"; Flags: shellexec nowait postinstall skipifsilent unchecked

[UninstallRun]
Filename: "{sys}\taskkill.exe"; Parameters: "/F /IM {#AppExe}"; Flags: runhidden; RunOnceId: "StopAgent"
Filename: "{sys}\taskkill.exe"; Parameters: "/F /IM ActivityLogger.Api.exe"; Flags: runhidden; RunOnceId: "StopApi"

[Code]
procedure StopRunningCopies();
var
  Code: Integer;
begin
  Exec(ExpandConstant('{sys}\taskkill.exe'), '/F /IM {#AppExe}', '', SW_HIDE, ewWaitUntilTerminated, Code);
  Exec(ExpandConstant('{sys}\taskkill.exe'), '/F /IM ActivityLogger.Api.exe', '', SW_HIDE, ewWaitUntilTerminated, Code);
  Sleep(500);
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  StopRunningCopies();
  Result := '';
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  DataDir: String;
begin
  if CurUninstallStep = usPostUninstall then
  begin
    DataDir := ExpandConstant('{localappdata}\ActivityLogger');
    if DirExists(DataDir) and not UninstallSilent() then
      if MsgBox('Also delete your recorded activity data?' #13#10#13#10 + DataDir,
                mbConfirmation, MB_YESNO or MB_DEFBUTTON2) = IDYES then
        DelTree(DataDir, True, True, True);
  end;
end;
