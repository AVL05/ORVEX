; ORVEX for Windows: a per-user installer (no administrator, no firewall change) built by tools/make-orvex-package.ps1 -Installer.
; It installs where Install-Orvex.ps1 does, so either one updates the other. Settings and keys live in %APPDATA%\ORVEX,
; which the agent creates (or carries over from an earlier install) and Setup never touches. Unsigned: Windows SmartScreen warns. Needs Inno Setup 6.3 or later.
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
AppId={{C4A1E2D9-6B7F-4C35-9E82-1D5A8F30B7C6}
AppName=ORVEX
AppVersion={#AppVersion}
AppVerName=ORVEX {#AppVersion}
AppPublisher=AVL05
AppPublisherURL=https://github.com/AVL05/ORVEX
AppSupportURL=https://github.com/AVL05/ORVEX/issues
DefaultDirName={localappdata}\ORVEX
DisableDirPage=yes
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
OutputDir={#OutDir}
OutputBaseFilename=ORVEX-Setup
LicenseFile={#StageDir}\LICENSE
SetupIconFile=..\..\assets\brand\windows\installer\orvex-installer.ico
UninstallDisplayIcon={app}\ORVEX.exe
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
es.PreviousRunning=Cierra el agente anterior (icono de la bandeja > Salir) antes de continuar.
en.PreviousRunning=Close the previous agent (tray icon > Quit) before continuing.

[Tasks]
Name: "autostart"; Description: "{cm:Autostart}"; Flags: unchecked

[Files]
Source: "{#StageDir}\ORVEX.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#StageDir}\LICENSE"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#StageDir}\THIRD-PARTY-NOTICES.txt"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{userprograms}\ORVEX"; Filename: "{app}\ORVEX.exe"; WorkingDir: "{app}"
; the same shortcut the agent's tray menu makes; an autostart chosen before (also for the previous agent) stays
Name: "{userstartup}\ORVEX"; Filename: "{app}\ORVEX.exe"; Parameters: "{code:AutostartArguments}"; WorkingDir: "{app}"; Check: WantsAutostart

[Run]
Filename: "{app}\ORVEX.exe"; WorkingDir: "{app}"; Description: "ORVEX"; Flags: postinstall nowait skipifsilent

[Code]
var
  HadAutostart: Boolean;
  OwnArguments: String;

// the previous agent's autostart, under its own name or the one the earlier installer used
function StartsPreviousAgent(Link: String): Boolean;
var
  Shell, Shortcut: Variant;
begin
  Result := False;
  if not FileExists(Link) then exit;
  Shell := CreateOleObject('WScript.Shell');
  Shortcut := Shell.CreateShortcut(Link);
  Result := CompareText(ExtractFileName(Shortcut.TargetPath), 'PhoneBoxAgent.exe') = 0;
end;

// the arguments of a shortcut that starts this program ("--config <file>", set by the tray menu); False when it starts another
function StartsOrvex(Link, Exe: String; var Arguments: String): Boolean;
var
  Shell, Shortcut: Variant;
begin
  Result := False;
  if not FileExists(Link) then exit;
  Shell := CreateOleObject('WScript.Shell');
  Shortcut := Shell.CreateShortcut(Link);
  Result := CompareText(Shortcut.TargetPath, Exe) = 0;
  if Result then Arguments := Shortcut.Arguments;
end;

// read before [Icons] writes over it
function InitializeSetup: Boolean;
begin
  HadAutostart := FileExists(ExpandConstant('{userstartup}\ORVEX.lnk'))
    or StartsPreviousAgent(ExpandConstant('{userstartup}\PhoneBox.lnk'));
  StartsOrvex(ExpandConstant('{userstartup}\ORVEX.lnk'), ExpandConstant('{localappdata}\ORVEX\ORVEX.exe'), OwnArguments);
  Result := True;
end;

function AutostartArguments(Param: String): String;
begin
  Result := OwnArguments;
end;

function WantsAutostart: Boolean;
begin
  Result := HadAutostart or WizardIsTaskSelected('autostart');
end;

procedure CurStepChanged(CurStep: TSetupStep);
var
  Old: String;
begin
  Old := ExpandConstant('{userstartup}\PhoneBox.lnk');
  if (CurStep = ssPostInstall) and StartsPreviousAgent(Old) then DeleteFile(Old);
end;

// a running agent holds its own file: opening it for writing is the test
function AgentHeld: Boolean;
var
  Exe: String;
  Stream: TFileStream;
begin
  Result := False;
  Exe := ExpandConstant('{app}\ORVEX.exe');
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
  Result := '';
  // two agents would fight over the same port and tablet
  if AgentHeld then Result := CustomMessage('Running')
  else if CheckForMutexes('Local\PhoneBox.Agent') then Result := CustomMessage('PreviousRunning');
end;

function InitializeUninstall: Boolean;
begin
  Result := not AgentHeld;
  if not Result then SuppressibleMsgBox(CustomMessage('Running'), mbError, MB_OK, IDOK);
end;

// an autostart turned on from the tray menu is not in Setup's own list
procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  Link, Arguments: String;
begin
  Link := ExpandConstant('{userstartup}\ORVEX.lnk');
  if (CurUninstallStep = usUninstall) and StartsOrvex(Link, ExpandConstant('{app}\ORVEX.exe'), Arguments) then DeleteFile(Link);
end;
