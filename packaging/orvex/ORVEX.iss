; ORVEX for Windows: a per-user installer (no administrator, no firewall change) built by tools/make-orvex-package.ps1 -Installer.
; It installs where Install-Orvex.ps1 does, so either one updates the other. Settings, keys and logs are never overwritten
; or removed. Unsigned: Windows SmartScreen warns. Needs Inno Setup 6.3 or later.
#ifndef AppVersion
  #error Pass /DAppVersion=x.y.z
#endif
#ifndef StageDir
  #error Pass /DStageDir=the folder make-orvex-package.ps1 staged
#endif
#ifndef OutDir
  #define OutDir "."
#endif

[Setup]
; never change: it is how a later installer recognises (and upgrades) this one
AppId={{7B3E7C52-9C1F-4E8B-9A4D-0F2C6D5E1A93}
AppName=ORVEX
AppVersion={#AppVersion}
AppVerName=ORVEX {#AppVersion}
AppPublisher=AVL05
AppPublisherURL=https://github.com/AVL05/ORVEX
AppSupportURL=https://github.com/AVL05/ORVEX/issues
DefaultDirName={localappdata}\PhoneBoxPilot
DisableDirPage=yes
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
OutputDir={#OutDir}
OutputBaseFilename=ORVEX-{#AppVersion}-win-x64-setup
LicenseFile={#StageDir}\LICENSE
SetupIconFile=..\..\assets\brand\windows\installer\orvex-installer.ico
UninstallDisplayIcon={app}\PhoneBoxAgent.exe
UninstallDisplayName=ORVEX
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
UsePreviousTasks=no
; the agent is the user's running program: Setup never closes it, it asks
CloseApplications=no
RestartApplications=no

[Languages]
Name: "es"; MessagesFile: "compiler:Languages\Spanish.isl"
Name: "en"; MessagesFile: "compiler:Default.isl"

[CustomMessages]
es.Autostart=Iniciar ORVEX con Windows
en.Autostart=Start ORVEX with Windows
es.Running=Cierra ORVEX (icono de la bandeja > Salir) antes de continuar.
en.Running=Close ORVEX (tray icon > Quit) before continuing.

[Tasks]
Name: "autostart"; Description: "{cm:Autostart}"; Flags: unchecked

[Files]
Source: "{#StageDir}\PhoneBoxAgent.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#StageDir}\LICENSE"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#StageDir}\THIRD-PARTY-NOTICES.txt"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#StageDir}\config.default.json"; DestDir: "{app}"; DestName: "config.json"; Flags: onlyifdoesntexist uninsneveruninstall

[Icons]
Name: "{userprograms}\ORVEX"; Filename: "{app}\PhoneBoxAgent.exe"; Parameters: "--config ""{app}\config.json"""; WorkingDir: "{app}"
; an autostart made by the agent's tray menu is not doubled
Name: "{userstartup}\ORVEX"; Filename: "{app}\PhoneBoxAgent.exe"; Parameters: "--config ""{app}\config.json"""; WorkingDir: "{app}"; Tasks: autostart; Check: NoTrayAutostart

[Run]
Filename: "{app}\PhoneBoxAgent.exe"; Parameters: "--config ""{app}\config.json"""; WorkingDir: "{app}"; Description: "ORVEX"; Flags: postinstall nowait skipifsilent

[Code]
function NoTrayAutostart: Boolean;
begin
  Result := not FileExists(ExpandConstant('{userstartup}\PhoneBox.lnk'));
end;

// a running agent holds its own file: opening it for writing is the test
function AgentHeld: Boolean;
var
  Exe: String;
  Stream: TFileStream;
begin
  Result := False;
  Exe := ExpandConstant('{app}\PhoneBoxAgent.exe');
  if not FileExists(Exe) then exit;
  try
    Stream := TFileStream.Create(Exe, fmOpenReadWrite or fmShareExclusive);
    Stream.Free;
  except
    Result := True;
  end;
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  if AgentHeld then Result := CustomMessage('Running') else Result := '';
end;

function InitializeUninstall: Boolean;
begin
  Result := not AgentHeld;
  if not Result then SuppressibleMsgBox(CustomMessage('Running'), mbError, MB_OK, IDOK);
end;
