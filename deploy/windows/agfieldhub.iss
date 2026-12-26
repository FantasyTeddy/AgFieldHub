; The Windows installer (ADR-0035), built by deploy/installer.mjs, which defines:
;   Version         the version, for example 1.2.3 or 1.2.3-beta.1
;   NumericVersion  the version without its pre-release part
;   Platform        x64 or arm64
;   Program         the folder with the published program
;   Output          the folder for the installer

#define ServiceName "AgFieldHub"
#define Exe "AgFieldHub.Host.exe"
; The identifier that Windows derives from the name of the service ("sc showsid AgFieldHub"). It is valid before the service exists.
#define ServiceSid "S-1-5-80-34611811-688904957-2354083564-2121608568-1383087407"
; Identifies AgFieldHub's installation on a computer. It must never change: updates would not find the installed version.
#define Id "7E0C5B0B-53C9-4C0B-8E0B-6F2C1B0B9D35"

[Setup]
AppId={{{#Id}}
AppName=AgFieldHub
AppVersion={#Version}
AppVerName=AgFieldHub {#Version}
VersionInfoVersion={#NumericVersion}
#if Platform == "arm64"
ArchitecturesAllowed=arm64
ArchitecturesInstallIn64BitMode=arm64
#else
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
#endif
MinVersion=10.0.17763
PrivilegesRequired=admin
DefaultDirName={autopf}\AgFieldHub
DisableWelcomePage=yes
DisableDirPage=yes
DisableProgramGroupPage=yes
ShowLanguageDialog=no
WizardStyle=modern
WizardImageFile=
WizardSmallImageFile=
; The installer stops the service itself. Half-installed files could not be undone.
CloseApplications=no
AllowCancelDuringInstall=no
Compression=lzma2/max
SolidCompression=yes
OutputDir={#Output}
OutputBaseFilename=agfieldhub-{#Version}-setup-{#Platform}
UninstallDisplayName=AgFieldHub
UninstallDisplayIcon={app}\{#Exe}

[Languages]
Name: "en"; MessagesFile: "compiler:Default.isl"
Name: "de"; MessagesFile: "compiler:Languages\German.isl"

[Messages]
en.WizardReady=Ready to install
de.WizardReady=Bereit zur Installation
en.ReadyLabel1=AgFieldHub will be installed with these settings.
de.ReadyLabel1=AgFieldHub wird mit diesen Einstellungen installiert.
en.ReadyLabel2a=Click Install to continue, or Back to change a setting.
de.ReadyLabel2a=Klicken Sie auf „Installieren“, um fortzufahren, oder auf „Zurück“, um eine Einstellung zu ändern.
en.ButtonFinish=&Finish
de.ButtonFinish=&Fertigstellen

[CustomMessages]
en.AccessTitle=Who can connect to AgFieldHub?
de.AccessTitle=Wer kann sich mit AgFieldHub verbinden?
en.AccessSubtitle=You can change this later by running Setup again.
de.AccessSubtitle=Sie können das später ändern, indem Sie das Setup erneut ausführen.
en.AccessNetwork=Devices in my network
de.AccessNetwork=Geräte in meinem Netzwerk
en.AccessNetworkHelp=Tractors, phones and other computers in your home or company network can connect. Setup opens the Windows Firewall for these networks.
de.AccessNetworkHelp=Traktoren, Telefone und andere Computer in Ihrem Heim- oder Firmennetzwerk können sich verbinden. Das Setup öffnet dafür die Windows-Firewall.
en.AccessLocal=Only this computer
de.AccessLocal=Nur dieser Computer
en.AccessLocalHelp=For trying it out, or behind a reverse proxy on this computer.
de.AccessLocalHelp=Zum Ausprobieren oder hinter einem Reverse-Proxy auf diesem Computer.
en.ChangeDetails=Change folders and port
de.ChangeDetails=Ordner und Port ändern
en.ChangePort=Change the port
de.ChangePort=Port ändern
en.PublicNetwork=Windows treats your current network as public, so other devices cannot connect yet. If it is your home network, set it to “Private” in the Windows network settings.
de.PublicNetwork=Windows behandelt Ihr aktuelles Netzwerk als öffentlich. Andere Geräte können sich deshalb noch nicht verbinden. Wenn es Ihr Heimnetzwerk ist, stellen Sie es in den Windows-Netzwerkeinstellungen auf „Privat“ um.
en.DetailsTitle=Folders and port
de.DetailsTitle=Ordner und Port
en.DetailsSubtitle=The suggestions suit most computers.
de.DetailsSubtitle=Die Vorschläge passen für die meisten Computer.
en.ProgramFolder=Program
de.ProgramFolder=Programm
en.DataFolder=Data (fields, accounts, backups)
de.DataFolder=Daten (Felder, Konten, Sicherungen)
en.ChooseFolder=Choose a folder.
de.ChooseFolder=Wählen Sie einen Ordner.
en.FoldersFixed=The folders of an installed AgFieldHub cannot be changed here.
de.FoldersFixed=Die Ordner eines installierten AgFieldHub können hier nicht geändert werden.
en.FolderInvalid=%1%n%nPlease enter a full path on a drive of this computer, for example D:\AgFieldHub.
de.FolderInvalid=%1%n%nBitte geben Sie einen vollständigen Pfad auf einem Laufwerk dieses Computers an, zum Beispiel D:\AgFieldHub.
en.FolderNotEmpty=%1%n%nThis folder already contains other files. Please choose an empty or a new folder.
de.FolderNotEmpty=%1%n%nDieser Ordner enthält bereits andere Dateien. Bitte wählen Sie einen leeren oder neuen Ordner.
en.FolderLink=%1%n%nThis folder is a link to another folder. Please choose the actual folder, or delete the link.
de.FolderLink=%1%n%nDieser Ordner ist eine Verknüpfung zu einem anderen Ordner. Bitte wählen Sie den eigentlichen Ordner oder löschen Sie die Verknüpfung.
en.FolderOpen=%1%n%nOther accounts of this computer have access to this folder and could have changed its contents. Setup therefore does not use it. Please choose a new folder. A backup can be restored there.
de.FolderOpen=%1%n%nAndere Konten dieses Computers haben Zugriff auf diesen Ordner und könnten seinen Inhalt verändert haben. Das Setup verwendet ihn deshalb nicht. Bitte wählen Sie einen neuen Ordner. Eine Sicherung kann dort wiederhergestellt werden.
en.FoldersNested=The program and the data need separate folders, neither inside the other.
de.FoldersNested=Programm und Daten brauchen getrennte Ordner, von denen keiner im anderen liegt.
en.PortInvalid=Please enter a port between 1 and 65535.
de.PortInvalid=Bitte geben Sie einen Port zwischen 1 und 65535 ein.
en.PortUsed=Another program already uses port %1. Please choose another port.
de.PortUsed=Port %1 wird bereits von einem anderen Programm verwendet. Bitte wählen Sie einen anderen Port.
en.MemoAccess=Can connect: %1
de.MemoAccess=Verbinden können sich: %1
en.MemoNetwork=devices in my network
de.MemoNetwork=Geräte in meinem Netzwerk
en.MemoLocal=only this computer
de.MemoLocal=nur dieser Computer
en.MemoAddress=Address: %1
de.MemoAddress=Adresse: %1
en.MemoProgram=Program: %1
de.MemoProgram=Programm: %1
en.MemoData=Data: %1
de.MemoData=Daten: %1
en.MemoService=AgFieldHub starts with Windows and runs in the background, also when nobody is logged in.
de.MemoService=AgFieldHub startet mit Windows und läuft im Hintergrund, auch wenn niemand angemeldet ist.
en.UpdateTitle=Update AgFieldHub
de.UpdateTitle=AgFieldHub aktualisieren
en.UpdateSubtitle=Version %1 is installed.
de.UpdateSubtitle=Version %1 ist installiert.
en.UpdateText=Setup updates it to version %1.%n%nYour data and settings are kept. Before AgFieldHub changes its data, it makes a backup. It is not reachable for a short time.
de.UpdateText=Das Setup aktualisiert auf Version %1.%n%nIhre Daten und Einstellungen bleiben erhalten. Bevor AgFieldHub seine Daten ändert, erstellt es eine Sicherung. Für kurze Zeit ist es nicht erreichbar.
en.RepairTitle=AgFieldHub is already installed
de.RepairTitle=AgFieldHub ist bereits installiert
en.RepairText=Setup installs the same version again.%n%nYour data and settings are kept. AgFieldHub is not reachable for a short time.
de.RepairText=Das Setup installiert dieselbe Version noch einmal.%n%nIhre Daten und Einstellungen bleiben erhalten. Für kurze Zeit ist AgFieldHub nicht erreichbar.
en.ChangeSettings=Change settings
de.ChangeSettings=Einstellungen ändern
en.ButtonUpdate=&Update
de.ButtonUpdate=&Aktualisieren
en.NewerInstalled=Version %1 is installed. This Setup contains the older version %2. AgFieldHub cannot go back to an older version, as that version may not understand the data.
de.NewerInstalled=Version %1 ist installiert. Dieses Setup enthält die ältere Version %2. AgFieldHub kann nicht auf eine ältere Version zurückgesetzt werden, da diese die Daten möglicherweise nicht versteht.
en.StatusStopping=Stopping AgFieldHub...
de.StatusStopping=AgFieldHub wird angehalten...
en.StatusService=Setting up the service...
de.StatusService=Der Dienst wird eingerichtet...
en.StatusStarting=Starting AgFieldHub...
de.StatusStarting=AgFieldHub wird gestartet...
en.CannotStop=The running AgFieldHub could not be stopped. Please restart the computer and run Setup again.
de.CannotStop=Das laufende AgFieldHub konnte nicht angehalten werden. Bitte starten Sie den Computer neu und führen Sie das Setup noch einmal aus.
en.DoneTitle=AgFieldHub is running
de.DoneTitle=AgFieldHub läuft
en.DoneSetUp=One last step: create your admin account in the browser. It asks for this set-up code.
de.DoneSetUp=Ein letzter Schritt: Legen Sie im Browser Ihr Administratorkonto an. Dabei wird dieser Einrichtungscode verlangt.
en.DoneUpdated=Version %1 is installed.
de.DoneUpdated=Version %1 ist installiert.
en.Copy=&Copy
de.Copy=&Kopieren
en.AddressHere=Address on this computer
de.AddressHere=Adresse auf diesem Computer
en.AddressOthers=Address for other devices in your network
de.AddressOthers=Adresse für andere Geräte in Ihrem Netzwerk
en.Or=or
de.Or=oder
en.OpenBrowser=Open AgFieldHub in the browser
de.OpenBrowser=AgFieldHub im Browser öffnen
en.FailedTitle=AgFieldHub is installed, but not running
de.FailedTitle=AgFieldHub ist installiert, läuft aber nicht
en.FailedStep=This step failed:%n%1%n%n%2%n%nYou can run Setup again to repeat it.
de.FailedStep=Dieser Schritt ist fehlgeschlagen:%n%1%n%n%2%n%nSie können das Setup erneut ausführen, um ihn zu wiederholen.
en.NotAnswering=AgFieldHub was started, but does not answer yet. With a lot of data, the first start after an update can take some minutes.%n%nIf it stays that way, the reason is in the newest file in this folder:%n%1
de.NotAnswering=AgFieldHub wurde gestartet, antwortet aber noch nicht. Bei vielen Daten kann der erste Start nach einer Aktualisierung einige Minuten dauern.%n%nWenn es dabei bleibt, steht der Grund in der neuesten Datei in diesem Ordner:%n%1
en.UninstallTitle=Uninstall AgFieldHub
de.UninstallTitle=AgFieldHub deinstallieren
en.UninstallQuestion=What should happen to your data?
de.UninstallQuestion=Was soll mit Ihren Daten geschehen?
en.KeepData=Keep my data
de.KeepData=Daten behalten
en.KeepDataHelp=Fields, accounts and backups stay in %1. A new installation with this folder uses them again.
de.KeepDataHelp=Felder, Konten und Sicherungen bleiben in %1. Eine neue Installation mit diesem Ordner verwendet sie wieder.
en.DeleteData=Delete everything
de.DeleteData=Alles löschen
en.DeleteDataHelp=Fields, accounts and the backups in that folder are gone for good.
de.DeleteDataHelp=Felder, Konten und die Sicherungen in diesem Ordner sind endgültig weg.
en.DeleteDataConfirm=Delete all fields, accounts and backups in this folder? This cannot be undone.%n%n%1
de.DeleteDataConfirm=Alle Felder, Konten und Sicherungen in diesem Ordner löschen? Das kann nicht rückgängig gemacht werden.%n%n%1
en.ButtonUninstall=&Uninstall
de.ButtonUninstall=&Deinstallieren
en.UninstalledKept=AgFieldHub is uninstalled. Your data is still in this folder:%n%n%1
de.UninstalledKept=AgFieldHub ist deinstalliert. Ihre Daten sind noch in diesem Ordner:%n%n%1
en.UninstalledAll=AgFieldHub and its data are deleted.
de.UninstalledAll=AgFieldHub und seine Daten sind gelöscht.
en.DataLeft=AgFieldHub is uninstalled, but this folder could not be deleted completely:%n%n%1
de.DataLeft=AgFieldHub ist deinstalliert, aber dieser Ordner konnte nicht vollständig gelöscht werden:%n%n%1

[InstallDelete]
; Files of the installed version that the new one may no longer have. Only in the folder of an installed AgFieldHub.
Type: files; Name: "{app}\*.dll"; Check: IsUpdate
Type: files; Name: "{app}\*.pdb"; Check: IsUpdate
Type: filesandordirs; Name: "{app}\wwwroot"; Check: IsUpdate

[Files]
; A trial in the program's folder leaves its data and settings behind.
Source: "{#Program}\*"; Excludes: "\data,\agfieldhub.json"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Registry]
; The source under which errors appear in the Windows event log.
Root: HKLM; Subkey: "SYSTEM\CurrentControlSet\Services\EventLog\Application\AgFieldHub.Host"; ValueType: expandsz; ValueName: "EventMessageFile"; ValueData: "{app}\System.Diagnostics.EventLog.Messages.dll"; Flags: uninsdeletekey

[UninstallDelete]
Type: files; Name: "{app}\agfieldhub.json"
Type: dirifempty; Name: "{app}"

[Code]
const
  UninstallKey = 'Software\Microsoft\Windows\CurrentVersion\Uninstall\{{#Id}}_is1';
  PreviousData = 'Inno Setup CodeFile: ';
  DefaultPort = '5080';
  { Seconds until the installer stops waiting for AgFieldHub to answer. }
  StartTimeout = '90';
  WM_COPY = $0301;

var
  InstalledVersion, InstalledFolder, InstalledPort, InstalledAccess, InstalledData: String;
  { The settings file is missing after a first installation that was interrupted. }
  SettingsMissing: Boolean;
  { The operator has configured an address that Setup does not offer, for example one with HTTPS. }
  OtherAddress: Boolean;
  PublicNetwork: Boolean;
  NetworkAddress: String;
  Problem: String;

  UpdatePage, AccessPage, DetailsPage: TWizardPage;
  ChangeSettings, ChangeDetails: TNewCheckBox;
  AccessNetwork, AccessLocal: TNewRadioButton;
  PublicHint: TPanel;
  ProgramEdit, DataEdit, PortEdit: TNewEdit;

  CodeEdit: TNewEdit;
  OpenBrowser: TNewCheckBox;

{ ---- What is installed ---- }

function IsUpdate: Boolean;
begin
  Result := InstalledVersion <> '';
end;

function InstalledSetting(const Name, Default: String): String;
begin
  if not RegQueryStringValue(HKLM64, UninstallKey, PreviousData + Name, Result) or (Result = '') then
    Result := Default;
end;

function SetEnvironmentVariable(Name, Value: String): Boolean;
external 'SetEnvironmentVariableW@kernel32.dll stdcall';

{ Runs PowerShell commands, which must not contain double quotes. They get the path in a variable, so that no character in
  it can be mistaken for a command. }
function RunPowerShell(const Commands, Path: String; var Output: TExecOutput): Boolean;
var
  Code: Integer;
begin
  SetEnvironmentVariable('AGFIELDHUB_PATH', Path);
  Result := ExecAndCaptureOutput(ExpandConstant('{sys}\WindowsPowerShell\v1.0\powershell.exe'),
    '-NoProfile -NonInteractive -Command "$ErrorActionPreference = ''Stop''; [Console]::OutputEncoding = New-Object Text.UTF8Encoding $false; '
    + '$path = $env:AGFIELDHUB_PATH; ' + Commands + '"', '', SW_HIDE, ewWaitUntilTerminated, Code, Output) and (Code = 0);
end;

{ The address and the data folder from the settings file, which the operator may have changed. What it does not say, or if
  it cannot be read, comes from the last installation. }
procedure ReadSettings(const Folder: String);
var
  Output: TExecOutput;
  I: Integer;
  Line, Address: String;
begin
  InstalledPort := InstalledSetting('Port', DefaultPort);
  InstalledAccess := InstalledSetting('Access', 'network');
  InstalledData := InstalledSetting('DataFolder', '');
  if RunPowerShell('$settings = Get-Content -LiteralPath $path -Raw -Encoding UTF8 | ConvertFrom-Json; '
    + '''address='' + $settings.Urls; ''data='' + $settings.AgFieldHub.DataFolder', AddBackslash(Folder) + 'agfieldhub.json', Output) then
    for I := 0 to GetArrayLength(Output.StdOut) - 1 do
    begin
      Line := Trim(Output.StdOut[I]);
      if Pos('address=', Line) = 1 then
        Address := Copy(Line, 9, 1000)
      else if (Pos('data=', Line) = 1) and (Length(Line) > 5) then
        InstalledData := RemoveBackslashUnlessRoot(Copy(Line, 6, 1000));
    end;
  if Address = '' then
    Exit;
  if Pos('http://*:', Address) = 1 then
    InstalledAccess := 'network'
  else if Pos('http://localhost:', Address) = 1 then
    InstalledAccess := 'local'
  else
    OtherAddress := True;
  Address := Copy(Address, Pos(':', Copy(Address, 8, 1000)) + 8, 1000);
  if StrToIntDef(Address, 0) > 0 then
    InstalledPort := Address
  else
    OtherAddress := True;
end;

{ The first part of a text up to a separator, which is removed from the text with it. }
function TakePart(var Text: String; const Separator: String): String;
begin
  Result := Copy(Text, 1, Pos(Separator, Text + Separator) - 1);
  Text := Copy(Text, Length(Result) + 2, 100);
end;

{ Compares versions as SemVer does: 1.0.0-beta.9, 1.0.0-beta.10, 1.0.0. }
function IsNewer(Version, Other: String): Boolean;
var
  A, B: Int64;
  PartA, PartB: String;
begin
  Result := False;
  if not StrToVersion(TakePart(Version, '-'), A) or not StrToVersion(TakePart(Other, '-'), B) then
    Exit;
  if ComparePackedVersion(A, B) <> 0 then
  begin
    Result := ComparePackedVersion(A, B) > 0;
    Exit;
  end;
  { Without a pre-release part, a version is the newest of its number. }
  if (Version = '') or (Other = '') then
  begin
    Result := (Version = '') and (Other <> '');
    Exit;
  end;
  while (Version <> '') and (Other <> '') do
  begin
    PartA := TakePart(Version, '.');
    PartB := TakePart(Other, '.');
    if PartA = PartB then
      Continue;
    if (StrToIntDef(PartA, -1) >= 0) and (StrToIntDef(PartB, -1) >= 0) then
      Result := StrToInt(PartA) > StrToInt(PartB)
    else if (StrToIntDef(PartA, -1) >= 0) or (StrToIntDef(PartB, -1) >= 0) then
      { Numbers come before texts. }
      Result := StrToIntDef(PartA, -1) < 0
    else
      Result := CompareStr(PartA, PartB) > 0;
    Exit;
  end;
  Result := Version <> '';
end;

function InitializeSetup: Boolean;
begin
  Result := True;
  if not RegQueryStringValue(HKLM64, UninstallKey, 'DisplayVersion', InstalledVersion) then
    InstalledVersion := '';
  InstalledPort := DefaultPort;
  InstalledAccess := 'network';
  if not IsUpdate then
    Exit;
  if IsNewer(InstalledVersion, '{#Version}') then
  begin
    SuppressibleMsgBox(FmtMessage(CustomMessage('NewerInstalled'), [InstalledVersion, '{#Version}']), mbError, MB_OK, IDOK);
    Result := False;
    Exit;
  end;
  if not RegQueryStringValue(HKLM64, UninstallKey, 'Inno Setup: App Path', InstalledFolder) then
    InstalledFolder := '';
  SettingsMissing := not FileExists(AddBackslash(InstalledFolder) + 'agfieldhub.json');
  ReadSettings(InstalledFolder);
end;

procedure RegisterPreviousData(PreviousDataKey: Integer);
begin
  if AccessNetwork.Checked then
    SetPreviousData(PreviousDataKey, 'Access', 'network')
  else
    SetPreviousData(PreviousDataKey, 'Access', 'local');
  SetPreviousData(PreviousDataKey, 'Port', PortEdit.Text);
  SetPreviousData(PreviousDataKey, 'DataFolder', DataEdit.Text);
end;

{ ---- Checks ---- }

{ Asks Windows for the type of the current network and for this computer's address in it. }
procedure ReadNetwork;
var
  Code, I: Integer;
  Output: TExecOutput;
  Line: String;
  HasPublic, HasOther: Boolean;
begin
  if not ExecAndCaptureOutput(ExpandConstant('{sys}\WindowsPowerShell\v1.0\powershell.exe'),
    '-NoProfile -NonInteractive -Command "Get-NetConnectionProfile | ForEach-Object { ''category='' + $_.NetworkCategory }; ' +
    'Get-NetIPConfiguration | Where-Object IPv4DefaultGateway | ForEach-Object { ''address='' + $_.IPv4Address[0].IPAddress }"',
    '', SW_HIDE, ewWaitUntilTerminated, Code, Output) then
    Exit;
  for I := 0 to GetArrayLength(Output.StdOut) - 1 do
  begin
    Line := Trim(Output.StdOut[I]);
    if Line = 'category=Public' then
      HasPublic := True
    else if Pos('category=', Line) = 1 then
      HasOther := True
    else if (Pos('address=', Line) = 1) and (NetworkAddress = '') then
      NetworkAddress := Copy(Line, 9, 100);
  end;
  PublicNetwork := HasPublic and not HasOther;
end;

{ A listening port has the remote address 0.0.0.0:0 or [::]:0. The name of the state depends on the language of Windows. }
function IsPortUsed(const Port: String): Boolean;
var
  Code, I: Integer;
  Output: TExecOutput;
  Line, Local: String;
begin
  Result := False;
  if not ExecAndCaptureOutput(ExpandConstant('{sys}\netstat.exe'), '-an', '', SW_HIDE, ewWaitUntilTerminated, Code, Output) then
    Exit;
  for I := 0 to GetArrayLength(Output.StdOut) - 1 do
  begin
    Line := Trim(Output.StdOut[I]);
    if Pos('TCP', Line) <> 1 then
      Continue;
    Line := Trim(Copy(Line, 4, 500));
    Local := Copy(Line, 1, Pos(' ', Line) - 1);
    Line := Trim(Copy(Line, Pos(' ', Line), 500));
    if ((Pos('0.0.0.0:0 ', Line) = 1) or (Pos('[::]:0 ', Line) = 1))
      and (Copy(Local, Length(Local) - Length(Port), 100) = ':' + Port) then
    begin
      Result := True;
      Exit;
    end;
  end;
end;

function IsEmptyFolder(const Folder: String): Boolean;
var
  Found: TFindRec;
begin
  Result := True;
  if FindFirst(AddBackslash(Folder) + '*', Found) then
  try
    repeat
      if (Found.Name <> '.') and (Found.Name <> '..') then
        Result := False;
    until not Result or not FindNext(Found);
  finally
    FindClose(Found);
  end;
end;

function IsInside(const Folder, Other: String): Boolean;
begin
  Result := Pos(Lowercase(AddBackslash(Other)), Lowercase(AddBackslash(Folder))) = 1;
end;

{ Makes sure that only the given accounts have access to a folder, before anything is written to it. Users may create folders
  in places like ProgramData, so an existing folder may have been prepared by one of them: with rights for themselves, as a
  link to a folder of theirs, or with data of their own. An empty folder is therefore replaced by a new one, which has the
  rights from the start. A folder with contents, such as the data of an earlier installation, is only used if it is
  protected already. Returns what is wrong, or an empty text. }
function ProtectFolder(const Folder, Rights, Accounts: String): String;
var
  Output: TExecOutput;
  Answer: String;
begin
  Answer := '';
  if RunPowerShell(
      'if (Test-Path -LiteralPath $path) { '
    +   'if ((Get-Item -LiteralPath $path -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) { ''link''; exit 0 }; '
    +   'if (-not (Get-ChildItem -LiteralPath $path -Force | Select-Object -First 1)) { [IO.Directory]::Delete($path) } }; '
    + 'if (-not (Test-Path -LiteralPath $path)) { '
    +   '[void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($path)); '
    +   '$security = New-Object Security.AccessControl.DirectorySecurity; '
    +   '$security.SetSecurityDescriptorSddlForm(''O:BAD:P' + Rights + '''); '
    +   '[void][IO.Directory]::CreateDirectory($path, $security) }; '
    + '$acl = Get-Acl -LiteralPath $path; $sid = [Security.Principal.SecurityIdentifier]; $accounts = ' + Accounts + '; '
    + '$others = @($acl.GetAccessRules($true, $true, $sid) | Where-Object { $_.AccessControlType -eq ''Allow'' -and $accounts -notcontains $_.IdentityReference.Value }); '
    + 'if ($others.Count -or @(''S-1-5-18'', ''S-1-5-32-544'') -notcontains $acl.GetOwner($sid).Value) { ''open'' } else { ''protected'' }',
    Folder, Output) and (GetArrayLength(Output.StdOut) > 0) then
    Answer := Trim(Output.StdOut[GetArrayLength(Output.StdOut) - 1]);
  if Answer = 'protected' then
    Result := ''
  else if Answer = 'link' then
    Result := FmtMessage(CustomMessage('FolderLink'), [Folder])
  else if Answer = 'open' then
    Result := FmtMessage(CustomMessage('FolderOpen'), [Folder])
  else
    Result := FmtMessage(CustomMessage('FailedStep'), [Folder, Trim(StringJoin(#13#10, Output.StdErr))]);
end;

{ Only administrators, Windows and the service can read the data. }
function ProtectData: String;
begin
  Result := ProtectFolder(DataEdit.Text, '(A;OICI;FA;;;SY)(A;OICI;FA;;;BA)(A;OICI;FA;;;{#ServiceSid})',
    '''S-1-5-18'', ''S-1-5-32-544'', ''{#ServiceSid}''');
end;

{ Users can run the program but not change it. Windows does that itself only below "Program Files". }
function ProtectProgram: String;
begin
  Result := '';
  if not IsInside(ExpandConstant('{app}'), ExpandConstant('{commonpf}')) then
    Result := ProtectFolder(ExpandConstant('{app}'), '(A;OICI;FA;;;SY)(A;OICI;FA;;;BA)(A;OICI;0x1200a9;;;BU)',
      '''S-1-5-18'', ''S-1-5-32-544'', ''S-1-5-32-545''');
end;

{ Setup only accepts new, empty or AgFieldHub's own folders. }
function CheckFolder(const Folder, OwnFile: String): String;
begin
  Result := '';
  if (Length(Folder) < 4) or (Copy(Folder, 2, 2) <> ':\') or not DirExists(Copy(Folder, 1, 3)) then
    Result := FmtMessage(CustomMessage('FolderInvalid'), [Folder])
  else if DirExists(Folder) and not IsEmptyFolder(Folder)
    and ((OwnFile = '') or not FileExists(AddBackslash(Folder) + OwnFile)) then
    Result := FmtMessage(CustomMessage('FolderNotEmpty'), [Folder]);
end;

{ What is wrong with the settings, or an empty text. }
function CheckDetails: String;
var
  Port: Integer;
begin
  Result := '';
  ProgramEdit.Text := RemoveBackslashUnlessRoot(Trim(ProgramEdit.Text));
  DataEdit.Text := RemoveBackslashUnlessRoot(Trim(DataEdit.Text));
  Port := StrToIntDef(Trim(PortEdit.Text), 0);
  if not IsUpdate then
  begin
    Result := CheckFolder(ProgramEdit.Text, '');
    if Result = '' then
      Result := CheckFolder(DataEdit.Text, 'agfieldhub.db');
    if (Result = '') and (IsInside(DataEdit.Text, ProgramEdit.Text) or IsInside(ProgramEdit.Text, DataEdit.Text)) then
      Result := CustomMessage('FoldersNested');
  end;
  if Result <> '' then
    Exit;
  if (Port < 1) or (Port > 65535) then
    Result := CustomMessage('PortInvalid')
  else
  begin
    PortEdit.Text := IntToStr(Port);
    if not (IsUpdate and (PortEdit.Text = InstalledPort)) and IsPortUsed(PortEdit.Text) then
      Result := FmtMessage(CustomMessage('PortUsed'), [PortEdit.Text]);
  end;
end;

{ ---- Pages ---- }

function AddText(Parent: TWinControl; Top, Left: Integer; const Text: String): TNewStaticText;
begin
  Result := TNewStaticText.Create(WizardForm);
  Result.Parent := Parent;
  Result.Left := Left;
  Result.Top := Top;
  Result.AutoSize := False;
  Result.WordWrap := True;
  Result.Width := Parent.ClientWidth - Left;
  Result.Caption := Text;
  Result.AdjustHeight;
end;

function Below(Control: TControl; Space: Integer): Integer;
begin
  Result := Control.Top + Control.Height + ScaleY(Space);
end;

function AddRadio(Parent: TWinControl; Top: Integer; const Text: String; Checked: Boolean): TNewRadioButton;
begin
  Result := TNewRadioButton.Create(WizardForm);
  Result.Parent := Parent;
  Result.Top := Top;
  Result.Width := Parent.ClientWidth;
  Result.Height := ScaleY(18);
  Result.Caption := Text;
  Result.Checked := Checked;
end;

function AddCheckBox(Parent: TWinControl; Top: Integer; const Text: String): TNewCheckBox;
begin
  Result := TNewCheckBox.Create(WizardForm);
  Result.Parent := Parent;
  Result.Top := Top;
  Result.Width := Parent.ClientWidth;
  Result.Height := ScaleY(18);
  Result.Caption := Text;
end;

function AddEdit(Parent: TWinControl; Top, Width: Integer; const Text: String): TNewEdit;
begin
  Result := TNewEdit.Create(WizardForm);
  Result.Parent := Parent;
  Result.Top := Top;
  Result.Width := Width;
  Result.Text := Text;
end;

procedure ShowUpdateButton(Sender: TObject);
begin
  if ChangeSettings.Checked then
    WizardForm.NextButton.Caption := SetupMessage(msgButtonNext)
  else if InstalledVersion = '{#Version}' then
    WizardForm.NextButton.Caption := SetupMessage(msgButtonInstall)
  else
    WizardForm.NextButton.Caption := CustomMessage('ButtonUpdate');
end;

procedure ShowPublicHint(Sender: TObject);
begin
  PublicHint.Visible := PublicNetwork and AccessNetwork.Checked;
end;

procedure BrowseClick(Sender: TObject);
var
  Edit: TNewEdit;
  Folder: String;
begin
  if TNewButton(Sender).Tag = 1 then
    Edit := ProgramEdit
  else
    Edit := DataEdit;
  Folder := Edit.Text;
  if BrowseForFolder(CustomMessage('ChooseFolder'), Folder, True) then
    Edit.Text := Folder;
end;

function AddFolder(Parent: TWinControl; Top, Tag: Integer; const Text, Folder: String): TNewEdit;
var
  Caption: TNewStaticText;
  Button: TNewButton;
begin
  Caption := AddText(Parent, Top, 0, Text);
  Button := TNewButton.Create(WizardForm);
  Button.Parent := Parent;
  Button.Caption := SetupMessage(msgButtonWizardBrowse);
  Button.Width := WizardForm.CalculateButtonWidth([Button.Caption]);
  Button.Height := WizardForm.NextButton.Height;
  Button.Left := Parent.ClientWidth - Button.Width;
  Button.Top := Below(Caption, 4);
  Button.Tag := Tag;
  Button.OnClick := @BrowseClick;
  Button.Enabled := not IsUpdate;
  Result := AddEdit(Parent, Button.Top, Button.Left - ScaleX(8), Folder);
  Result.Top := Button.Top + (Button.Height - Result.Height) div 2;
  Result.Enabled := not IsUpdate;
  Result.TabOrder := Button.TabOrder;
  Caption.FocusControl := Result;
end;

procedure CreateUpdatePage;
var
  Text: TNewStaticText;
begin
  if InstalledVersion = '{#Version}' then
  begin
    UpdatePage := CreateCustomPage(wpWelcome, CustomMessage('RepairTitle'), FmtMessage(CustomMessage('UpdateSubtitle'), [InstalledVersion]));
    Text := AddText(UpdatePage.Surface, 0, 0, CustomMessage('RepairText'));
  end
  else
  begin
    UpdatePage := CreateCustomPage(wpWelcome, CustomMessage('UpdateTitle'), FmtMessage(CustomMessage('UpdateSubtitle'), [InstalledVersion]));
    Text := AddText(UpdatePage.Surface, 0, 0, FmtMessage(CustomMessage('UpdateText'), ['{#Version}']));
  end;
  ChangeSettings := AddCheckBox(UpdatePage.Surface, Below(Text, 16), CustomMessage('ChangeSettings'));
  { A silent installation changes the settings that it is given. }
  ChangeSettings.Checked := ExpandConstant('{param:Access|}{param:Port|}') <> '';
  ChangeSettings.OnClick := @ShowUpdateButton;
end;

procedure CreateAccessPage;
var
  Surface: TNewNotebookPage;
  Help: TNewStaticText;
  Network: Boolean;
  Indent: Integer;
begin
  AccessPage := CreateCustomPage(UpdatePage.ID, CustomMessage('AccessTitle'), CustomMessage('AccessSubtitle'));
  Surface := AccessPage.Surface;
  Indent := ScaleX(18);
  Network := ExpandConstant('{param:Access|' + InstalledAccess + '}') <> 'local';

  AccessNetwork := AddRadio(Surface, 0, CustomMessage('AccessNetwork'), Network);
  AccessNetwork.OnClick := @ShowPublicHint;
  Help := AddText(Surface, Below(AccessNetwork, 1), Indent, CustomMessage('AccessNetworkHelp'));
  AccessLocal := AddRadio(Surface, Below(Help, 12), CustomMessage('AccessLocal'), not Network);
  AccessLocal.OnClick := @ShowPublicHint;
  Help := AddText(Surface, Below(AccessLocal, 1), Indent, CustomMessage('AccessLocalHelp'));
  if IsUpdate then
    ChangeDetails := AddCheckBox(Surface, Below(Help, 16), CustomMessage('ChangePort'))
  else
    ChangeDetails := AddCheckBox(Surface, Below(Help, 16), CustomMessage('ChangeDetails'));

  PublicHint := TPanel.Create(WizardForm);
  PublicHint.Parent := Surface;
  PublicHint.Top := Below(ChangeDetails, 14);
  PublicHint.Width := Surface.ClientWidth;
  PublicHint.BevelOuter := bvNone;
  PublicHint.ParentBackground := False;
  PublicHint.Color := $00CEF4FF;
  Help := AddText(PublicHint, ScaleY(8), ScaleX(10), CustomMessage('PublicNetwork'));
  Help.Width := PublicHint.ClientWidth - ScaleX(20);
  Help.AdjustHeight;
  PublicHint.Height := Help.Height + ScaleY(16);
  ShowPublicHint(nil);
end;

procedure CreateDetailsPage;
var
  Surface: TNewNotebookPage;
  Caption: TNewStaticText;
begin
  DetailsPage := CreateCustomPage(AccessPage.ID, CustomMessage('DetailsTitle'), CustomMessage('DetailsSubtitle'));
  Surface := DetailsPage.Surface;
  ProgramEdit := AddFolder(Surface, 0, 1, CustomMessage('ProgramFolder'), WizardDirValue);
  if InstalledData = '' then
    InstalledData := ExpandConstant('{commonappdata}\AgFieldHub');
  DataEdit := AddFolder(Surface, Below(ProgramEdit, 12), 2, CustomMessage('DataFolder'),
    ExpandConstant('{param:DataFolder|' + InstalledData + '}'));
  Caption := AddText(Surface, Below(DataEdit, 12), 0, 'Port');
  PortEdit := AddEdit(Surface, Below(Caption, 4), ScaleX(80), ExpandConstant('{param:Port|' + InstalledPort + '}'));
  Caption.FocusControl := PortEdit;
  if IsUpdate then
    AddText(Surface, Below(PortEdit, 14), 0, CustomMessage('FoldersFixed'));
end;

procedure InitializeWizard;
begin
  ReadNetwork;
  CreateUpdatePage;
  CreateAccessPage;
  CreateDetailsPage;
  WizardForm.ReadyMemo.ScrollBars := ssNone;
  WizardForm.ReadyMemo.WordWrap := True;
end;

{ An update without changed settings leaves the settings file alone: the operator may have changed it. }
function ChangesSettings: Boolean;
begin
  Result := not IsUpdate or SettingsMissing or ChangeSettings.Checked;
end;

function ShouldSkipPage(PageID: Integer): Boolean;
begin
  if PageID = UpdatePage.ID then
    Result := not IsUpdate
  else if (PageID = AccessPage.ID) or (PageID = wpReady) then
    Result := not ChangesSettings
  else if PageID = DetailsPage.ID then
    Result := not ChangesSettings or not ChangeDetails.Checked
  else
    Result := False;
end;

function NextButtonClick(CurPageID: Integer): Boolean;
var
  Wrong: String;
  Code: Integer;
begin
  Result := True;
  if (CurPageID = DetailsPage.ID) or ((CurPageID = AccessPage.ID) and not ChangeDetails.Checked) then
  begin
    Wrong := CheckDetails;
    if Wrong <> '' then
    begin
      { From the first page, the details page opens, where it can be changed. }
      SuppressibleMsgBox(Wrong, mbError, MB_OK, IDOK);
      ChangeDetails.Checked := True;
      Result := (CurPageID = AccessPage.ID) and not WizardSilent;
    end;
    WizardForm.DirEdit.Text := ProgramEdit.Text;
  end
  { A silent installation goes through the pages too. }
  else if (CurPageID = wpFinished) and (OpenBrowser <> nil) and OpenBrowser.Checked and not WizardSilent then
    ShellExecAsOriginalUser('open', 'http://localhost:' + PortEdit.Text, '', '', SW_SHOWNORMAL, ewNoWait, Code);
end;

function AddressForOthers: String;
begin
  Result := 'http://' + Lowercase(GetComputerNameString) + ':' + PortEdit.Text;
end;

function UpdateReadyMemo(Space, NewLine, MemoUserInfoInfo, MemoDirInfo, MemoTypeInfo, MemoComponentsInfo, MemoGroupInfo, MemoTasksInfo: String): String;
var
  Access, Address: String;
begin
  if AccessNetwork.Checked then
  begin
    Access := CustomMessage('MemoNetwork');
    Address := AddressForOthers;
  end
  else
  begin
    Access := CustomMessage('MemoLocal');
    Address := 'http://localhost:' + PortEdit.Text;
  end;
  Result := FmtMessage(CustomMessage('MemoAccess'), [Access]) + NewLine
    + FmtMessage(CustomMessage('MemoAddress'), [Address]) + NewLine
    + FmtMessage(CustomMessage('MemoProgram'), [ProgramEdit.Text]) + NewLine
    + FmtMessage(CustomMessage('MemoData'), [DataEdit.Text]) + NewLine + NewLine
    + CustomMessage('MemoService');
end;

{ ---- Installing ---- }

{ Runs a program and returns whether it succeeded; if not, its output becomes the problem shown at the end. }
function Run(const Path, Parameters: String): Boolean;
var
  Code: Integer;
  Output: TExecOutput;
begin
  Result := ExecAndCaptureOutput(Path, Parameters, '', SW_HIDE, ewWaitUntilTerminated, Code, Output) and (Code = 0);
  if not Result and (Problem = '') then
    Problem := FmtMessage(CustomMessage('FailedStep'), [
      ExtractFileName(Path) + ' ' + Parameters, Trim(StringJoin(#13#10, Output.StdOut) + #13#10 + StringJoin(#13#10, Output.StdErr))]);
end;

function RunSystem(const Name, Parameters: String): Boolean;
begin
  Result := Run(ExpandConstant('{sys}\') + Name, Parameters);
end;

function RunIgnored(const Name, Parameters: String): Integer;
begin
  if not Exec(ExpandConstant('{sys}\') + Name, Parameters, '', SW_HIDE, ewWaitUntilTerminated, Result) then
    Result := -1;
end;

function ServiceExists: Boolean;
begin
  Result := RegKeyExists(HKLM64, 'SYSTEM\CurrentControlSet\Services\{#ServiceName}');
end;

{ Stops the service and waits until Windows has released the program file. }
function StopService(const Folder: String): Boolean;
var
  I: Integer;
  Stream: TFileStream;
begin
  if ServiceExists then
    RunIgnored('net.exe', 'stop {#ServiceName}');
  Result := not FileExists(AddBackslash(Folder) + '{#Exe}');
  for I := 1 to 60 do
  begin
    if Result then
      Exit;
    try
      Stream := TFileStream.Create(AddBackslash(Folder) + '{#Exe}', fmOpenReadWrite);
      Stream.Free;
      Result := True;
    except
      Sleep(500);
    end;
  end;
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  Result := '';
  { A silent installation skips the pages, but not their checks. }
  if WizardSilent and ChangesSettings then
    Result := CheckDetails;
  if (Result = '') and IsUpdate and ((CompareText(RemoveBackslashUnlessRoot(ExpandConstant('{app}')), RemoveBackslashUnlessRoot(InstalledFolder)) <> 0)
    or (CompareText(RemoveBackslashUnlessRoot(DataEdit.Text), InstalledData) <> 0)) then
    Result := CustomMessage('FoldersFixed');
  if (Result = '') and not IsUpdate then
    Result := ProtectProgram;
  { After an interrupted first installation, there may be no data folder yet. }
  if (Result = '') and (not IsUpdate or not DirExists(DataEdit.Text)) then
    Result := ProtectData;
  if (Result = '') and IsUpdate and not StopService(ExpandConstant('{app}')) then
    Result := CustomMessage('CannotStop');
end;

procedure SetUpService;
var
  Action: String;
begin
  if ServiceExists then
    Action := 'config'
  else
    Action := 'create';
  { The service runs with its own account, which has no rights except those given here. }
  RunSystem('sc.exe', Action + ' {#ServiceName} binPath= "\"' + ExpandConstant('{app}\{#Exe}') + '\"" start= auto obj= "NT SERVICE\{#ServiceName}" DisplayName= "AgFieldHub"');
  RunSystem('sc.exe', 'description {#ServiceName} "Stores and synchronises field data of AgOpenGPS."');
  { Two new attempts after a failure, also when the program ends itself with an error. }
  RunSystem('sc.exe', 'failure {#ServiceName} reset= 3600 actions= restart/60000/restart/60000//0');
  RunSystem('sc.exe', 'failureflag {#ServiceName} 1');
end;

procedure SaveSettings;
var
  Address, Parameters: String;
begin
  if AccessNetwork.Checked then
    Address := 'http://*:' + PortEdit.Text
  else
    Address := 'http://localhost:' + PortEdit.Text;
  Parameters := 'configure --address ' + Address;
  if not IsUpdate or SettingsMissing then
    Parameters := Parameters + ' --data-folder "' + DataEdit.Text + '"';
  Run(ExpandConstant('{app}\{#Exe}'), Parameters);
  { The operator may add passwords, for example that of a certificate. }
  RunSystem('icacls.exe', '"' + ExpandConstant('{app}\agfieldhub.json') + '" /inheritance:r /grant:r *S-1-5-18:F *S-1-5-32-544:F "NT SERVICE\{#ServiceName}:R" /Q');
end;

procedure SetUpFirewall;
begin
  RunIgnored('netsh.exe', 'advfirewall firewall delete rule name="AgFieldHub"');
  if AccessNetwork.Checked then
    RunSystem('netsh.exe', 'advfirewall firewall add rule name="AgFieldHub" dir=in action=allow protocol=TCP localport=' + PortEdit.Text
      + ' profile=private,domain program="' + ExpandConstant('{app}\{#Exe}') + '"');
end;

procedure StartAgFieldHub;
var
  Code: Integer;
begin
  if not RunSystem('sc.exe', 'start {#ServiceName}') then
    Exit;
  if not Exec(ExpandConstant('{app}\{#Exe}'), 'status --wait ' + StartTimeout, '', SW_HIDE, ewWaitUntilTerminated, Code) or (Code <> 0) then
    Problem := FmtMessage(CustomMessage('NotAnswering'), [DataEdit.Text + '\logs']);
end;

procedure CurStepChanged(CurStep: TSetupStep);
begin
  if CurStep <> ssPostInstall then
    Exit;
  WizardForm.StatusLabel.Caption := CustomMessage('StatusService');
  WizardForm.FilenameLabel.Caption := '';
  SetUpService;
  if ChangesSettings then
  begin
    SetUpFirewall;
    { Last: if the file is missing, the next Setup repeats these steps. }
    SaveSettings;
  end;
  WizardForm.StatusLabel.Caption := CustomMessage('StatusStarting');
  if Problem = '' then
    StartAgFieldHub;
end;

function GetCustomSetupExitCode: Integer;
begin
  Result := 0;
  if Problem <> '' then
    Result := 1;
end;

{ ---- The last page ---- }

procedure CopyClick(Sender: TObject);
begin
  WizardForm.ActiveControl := CodeEdit;
  CodeEdit.SelectAll;
  SendMessage(CodeEdit.Handle, WM_COPY, 0, 0);
end;

{ Bold text whose address can be selected and copied. }
function AddAddress(Page: TWinControl; Top: Integer; const Text, Address: String): Integer;
var
  Caption: TNewStaticText;
begin
  Caption := AddText(Page, Top, WizardForm.FinishedLabel.Left, Text);
  Caption := AddText(Page, Below(Caption, 1), WizardForm.FinishedLabel.Left, Address);
  Caption.Font.Style := [fsBold];
  Result := Below(Caption, 10);
end;

procedure ShowFinishedPage;
var
  Page: TWinControl;
  SetupCode: AnsiString;
  CopyButton: TNewButton;
  Others: String;
  Top, Margin: Integer;
begin
  Page := WizardForm.FinishedPage;
  Margin := ScaleX(24);
  WizardForm.WizardBitmapImage2.Visible := False;
  WizardForm.FinishedHeadingLabel.Left := Margin;
  WizardForm.FinishedHeadingLabel.Width := Page.ClientWidth - 2 * Margin;
  WizardForm.FinishedLabel.Left := Margin;
  WizardForm.FinishedLabel.Width := Page.ClientWidth - 2 * Margin;
  WizardForm.YesRadio.Visible := False;
  WizardForm.NoRadio.Visible := False;

  if Problem <> '' then
  begin
    WizardForm.FinishedHeadingLabel.Caption := CustomMessage('FailedTitle');
    WizardForm.FinishedHeadingLabel.AdjustHeight;
    WizardForm.FinishedLabel.Top := Below(WizardForm.FinishedHeadingLabel, 12);
    WizardForm.FinishedLabel.Caption := Problem;
    WizardForm.FinishedLabel.AdjustHeight;
    Exit;
  end;

  WizardForm.FinishedHeadingLabel.Caption := CustomMessage('DoneTitle');
  WizardForm.FinishedHeadingLabel.AdjustHeight;
  WizardForm.FinishedLabel.Top := Below(WizardForm.FinishedHeadingLabel, 12);
  if LoadStringFromFile(DataEdit.Text + '\setup-code.txt', SetupCode) then
    WizardForm.FinishedLabel.Caption := CustomMessage('DoneSetUp')
  else
    WizardForm.FinishedLabel.Caption := FmtMessage(CustomMessage('DoneUpdated'), ['{#Version}']);
  WizardForm.FinishedLabel.AdjustHeight;
  Top := Below(WizardForm.FinishedLabel, 10);

  if SetupCode <> '' then
  begin
    CodeEdit := AddEdit(Page, Top, ScaleX(230), Trim(String(SetupCode)));
    CodeEdit.Left := Margin;
    CodeEdit.ReadOnly := True;
    CodeEdit.Font.Name := 'Consolas';
    CodeEdit.Font.Size := 13;
    CopyButton := TNewButton.Create(WizardForm);
    CopyButton.Parent := Page;
    CopyButton.Caption := CustomMessage('Copy');
    CopyButton.Width := WizardForm.CalculateButtonWidth([CopyButton.Caption]);
    CopyButton.Height := WizardForm.NextButton.Height;
    CopyButton.Left := CodeEdit.Left + CodeEdit.Width + ScaleX(8);
    CopyButton.Top := Top + (CodeEdit.Height - CopyButton.Height) div 2;
    CopyButton.OnClick := @CopyClick;
    Top := Below(CodeEdit, 14);
  end;

  if OtherAddress and not ChangesSettings then
    Exit;
  Top := AddAddress(Page, Top, CustomMessage('AddressHere'), 'http://localhost:' + PortEdit.Text);
  if AccessNetwork.Checked then
  begin
    Others := AddressForOthers;
    if NetworkAddress <> '' then
      Others := Others + '  ' + CustomMessage('Or') + '  http://' + NetworkAddress + ':' + PortEdit.Text;
    Top := AddAddress(Page, Top, CustomMessage('AddressOthers'), Others);
  end;
  OpenBrowser := AddCheckBox(Page, Top + ScaleY(4), CustomMessage('OpenBrowser'));
  OpenBrowser.Left := Margin;
  OpenBrowser.Width := Page.ClientWidth - 2 * Margin;
  { After an update, the browser is usually open already. }
  OpenBrowser.Checked := SetupCode <> '';
end;

procedure CurPageChanged(CurPageID: Integer);
begin
  if CurPageID = UpdatePage.ID then
    ShowUpdateButton(nil)
  else if CurPageID = wpFinished then
    ShowFinishedPage;
end;

{ ---- Uninstalling ---- }

function AddFormText(Form: TSetupForm; Top, Left: Integer; const Caption: String): TNewStaticText;
begin
  Result := TNewStaticText.Create(Form);
  Result.Parent := Form;
  Result.Left := Left;
  Result.Top := Top;
  Result.AutoSize := False;
  Result.WordWrap := True;
  Result.Width := Form.ClientWidth - Left - ScaleX(20);
  Result.Caption := Caption;
  Result.AdjustHeight;
end;

function AddFormChoice(Form: TSetupForm; Top: Integer; const Caption: String): TNewRadioButton;
begin
  Result := TNewRadioButton.Create(Form);
  Result.Parent := Form;
  Result.Left := ScaleX(20);
  Result.Top := Top;
  Result.Width := Form.ClientWidth - ScaleX(40);
  Result.Height := ScaleY(18);
  Result.Caption := Caption;
end;

function AddFormButton(Form: TSetupForm; Top, Right: Integer; const Caption: String; ModalResult: Integer): TNewButton;
begin
  Result := TNewButton.Create(Form);
  Result.Parent := Form;
  Result.Caption := Caption;
  Result.Width := Form.CalculateButtonWidth([Caption]);
  Result.Height := ScaleY(23);
  Result.Left := Right - Result.Width;
  Result.Top := Top;
  Result.ModalResult := ModalResult;
end;

function AskAboutData(const Data: String; var Delete: Boolean): Boolean;
var
  Form: TSetupForm;
  Keep, All: TNewRadioButton;
  Text: TNewStaticText;
  Ok, Cancel: TNewButton;
begin
  Form := CreateCustomForm(ScaleX(460), ScaleY(240), False, False);
  try
    Form.Caption := CustomMessage('UninstallTitle');
    Text := AddFormText(Form, ScaleY(18), ScaleX(20), CustomMessage('UninstallQuestion'));
    Text.Font.Style := [fsBold];
    Keep := AddFormChoice(Form, Below(Text, 14), CustomMessage('KeepData'));
    Keep.Checked := True;
    Text := AddFormText(Form, Below(Keep, 1), ScaleX(38), FmtMessage(CustomMessage('KeepDataHelp'), [Data]));
    All := AddFormChoice(Form, Below(Text, 12), CustomMessage('DeleteData'));
    Text := AddFormText(Form, Below(All, 1), ScaleX(38), CustomMessage('DeleteDataHelp'));

    Cancel := AddFormButton(Form, Below(Text, 22), Form.ClientWidth - ScaleX(20), SetupMessage(msgButtonCancel), mrCancel);
    Cancel.Cancel := True;
    Ok := AddFormButton(Form, Cancel.Top, Cancel.Left - ScaleX(8), CustomMessage('ButtonUninstall'), mrOk);
    Form.ClientHeight := Below(Ok, 16);
    Form.ActiveControl := Keep;

    repeat
      Result := Form.ShowModal = mrOk;
      Delete := All.Checked;
    until not Result or not Delete
      or (MsgBox(FmtMessage(CustomMessage('DeleteDataConfirm'), [Data]), mbConfirmation, MB_YESNO or MB_DEFBUTTON2) = IDYES);
  finally
    Form.Free;
  end;
end;

{ Asks its own question and then runs the uninstaller again without Windows Setup's general one. }
function InitializeUninstall: Boolean;
var
  Delete: Boolean;
  Parameters: String;
  Code: Integer;
begin
  Result := UninstallSilent;
  if Result then
    Exit;
  ReadSettings(ExpandConstant('{app}'));
  if AskAboutData(InstalledData, Delete) then
  begin
    Parameters := '/SILENT /Asked=1';
    if Delete then
      Parameters := Parameters + ' /DeleteData=1';
    Exec(ExpandConstant('{uninstallexe}'), Parameters, '', SW_SHOWNORMAL, ewNoWait, Code);
  end;
end;

{ Deletes only what AgFieldHub created: the folder may hold other files by now. }
function DeleteData(const Data: String): Boolean;
begin
  DelTree(Data + '\agfieldhub.db*', False, True, False);
  DeleteFile(Data + '\instance.lock');
  DeleteFile(Data + '\maintenance.lock');
  DeleteFile(Data + '\setup-code.txt');
  DelTree(Data + '\restore-in-progress', True, True, True);
  DelTree(Data + '\originals', True, True, True);
  DelTree(Data + '\keys', True, True, True);
  DelTree(Data + '\logs', True, True, True);
  DelTree(Data + '\backups', True, True, True);
  Result := RemoveDir(Data) or not DirExists(Data);
end;

var
  UninstalledData: String;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  Delete, Asked: Boolean;
  Text: String;
begin
  if CurUninstallStep = usUninstall then
  begin
    { The settings are gone afterwards. }
    ReadSettings(ExpandConstant('{app}'));
    UninstalledData := InstalledData;
    if not StopService(ExpandConstant('{app}')) then
      RaiseException(CustomMessage('CannotStop'));
    RunIgnored('sc.exe', 'delete {#ServiceName}');
    RunIgnored('netsh.exe', 'advfirewall firewall delete rule name="AgFieldHub"');
  end
  else if CurUninstallStep = usPostUninstall then
  begin
    Delete := (ExpandConstant('{param:DeleteData|0}') = '1') and (UninstalledData <> '');
    Asked := ExpandConstant('{param:Asked|0}') = '1';
    if not Delete then
      Text := FmtMessage(CustomMessage('UninstalledKept'), [UninstalledData])
    else if DeleteData(UninstalledData) then
      Text := CustomMessage('UninstalledAll')
    else
      Text := FmtMessage(CustomMessage('DataLeft'), [UninstalledData]);
    if Asked then
      MsgBox(Text, mbInformation, MB_OK);
  end;
end;
