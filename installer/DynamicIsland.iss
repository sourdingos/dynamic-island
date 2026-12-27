; Atoll for Windows — installer (Inno Setup 6).
;
;   dotnet publish DynamicIsland.csproj -c Release -r win-x64 --self-contained true -o publish/DynamicIsland
;   iscc /DAppVer=1.2.1 installer\DynamicIsland.iss          -> dist\DynamicIsland-1.2.1-setup.exe
;
;   iscc /DStudy /DAppVer=1.0 installer\DynamicIsland.iss   -> dist\Atoll-Study-1.0-setup.exe: (own) the edition for learning, built with -p:Edition=Study
;
; Per-user install (no admin rights), Start-menu entry, optional desktop icon and autostart,
; a proper entry in Windows "Installed apps", and an uninstaller that also removes the Claude Code
; hooks and autostart, and offers to delete settings, notes and chat logins.

#ifndef AppVer
  #define AppVer "1.3.0"
#endif
; "2.3.0-beta.1", "2.5.0-own.1": Windows wants only numbers for the file version, what stands before the dash
#ifndef AppNum
  #if Pos("-", AppVer) > 0
    #define AppNum Copy(AppVer, 1, Pos("-", AppVer) - 1)
  #else
    #define AppNum AppVer
  #endif
#endif

; (own) the two editions are two programs for Windows: neither installs over the other, closes it or takes its data away
#ifdef Study
  #define Name "Atoll Study"
  #define Exe "AtollStudy"
  #define Id "{{B7E3C0F4-5A1D-4E6B-9C52-7D0F1A8E3C64}"
  #define OutName "Atoll-Study"
#else
  #define Name "Atoll"
  #define Exe "DynamicIsland"
  #define Id "{{6D2A9B57-3C41-4E8E-9F0B-5A7C1E2D8B90}"
  #define OutName "Atoll"
#endif

[Setup]
AppId={#Id}
AppName={#Name}
AppVersion={#AppVer}
AppVerName={#Name} {#AppVer}
#ifdef Study
AppPublisher=Atoll Study
AppComments=На основе Atoll для Windows (Fuwni, лицензия MIT)
#else
AppPublisher=Fuwni
AppPublisherURL=https://github.com/Fuwni/dynamic-island-windows
AppSupportURL=https://github.com/Fuwni/dynamic-island-windows/issues
#endif
VersionInfoVersion={#AppNum}
DefaultDirName={localappdata}\Programs\{#Exe}
DisableProgramGroupPage=yes
DisableDirPage=auto
DisableWelcomePage=no
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
OutputDir=..\dist
OutputBaseFilename={#OutName}-{#AppVer}-setup
UninstallDisplayIcon={app}\{#Exe}.exe
UninstallDisplayName={#Name}
WizardStyle=modern
#ifdef Study
SetupIconFile=..\Assets\study\icon.ico
WizardImageFile=study.bmp
WizardSmallImageFile=study-small.bmp
#else
SetupIconFile=..\Assets\icon.ico
WizardImageFile=wizard.bmp
WizardSmallImageFile=wizard-small.bmp
#endif
Compression=lzma2/ultra64
SolidCompression=yes
CloseApplications=no
ShowLanguageDialog=auto
LicenseFile=..\LICENSE

[Languages]
Name: "en"; MessagesFile: "compiler:Default.isl"
Name: "ru"; MessagesFile: "compiler:Languages\Russian.isl"
Name: "uk"; MessagesFile: "compiler:Languages\Ukrainian.isl"
Name: "es"; MessagesFile: "compiler:Languages\Spanish.isl"
Name: "de"; MessagesFile: "compiler:Languages\German.isl"
Name: "pt"; MessagesFile: "compiler:Languages\BrazilianPortuguese.isl"

[CustomMessages]
en.AutoStart=Start {#Name} with Windows
ru.AutoStart=Запускать {#Name} вместе с Windows
uk.AutoStart=Запускати {#Name} разом із Windows
es.AutoStart=Iniciar {#Name} con Windows
de.AutoStart={#Name} mit Windows starten
pt.AutoStart=Iniciar o {#Name} com o Windows
#ifdef Study
en.DeleteData=Also delete your words, answers, notes and settings?
#else
en.DeleteData=Also delete your settings, notes and chat logins?
#endif
#ifdef Study
ru.DeleteData=Удалить также слова, ответы, заметки и настройки?
#else
ru.DeleteData=Удалить также настройки, заметки и вход в чаты?
#endif
uk.DeleteData=Видалити також налаштування, нотатки та вхід у чати?
es.DeleteData=¿Eliminar también los ajustes, las notas y las sesiones de chat?
de.DeleteData=Auch Einstellungen, Notizen und Chat-Anmeldungen löschen?
pt.DeleteData=Excluir também configurações, notas e logins dos chats?
en.Extras=Extras:
ru.Extras=Дополнительно:
uk.Extras=Додатково:
es.Extras=Extras:
de.Extras=Extras:
pt.Extras=Extras:

[Tasks]
Name: "autostart"; Description: "{cm:AutoStart}"; GroupDescription: "{cm:Extras}"
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:Extras}"; Flags: unchecked

[Files]
Source: "..\publish\{#Exe}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{autoprograms}\{#Name}"; Filename: "{app}\{#Exe}.exe"
Name: "{autodesktop}\{#Name}"; Filename: "{app}\{#Exe}.exe"; Tasks: desktopicon

[Registry]
; same value the app's own "Start with Windows" switch uses, so both stay in sync
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "{#Exe}"; \
  ValueData: """{app}\{#Exe}.exe"""; Tasks: autostart; Flags: uninsdeletevalue

#ifndef Study
[InstallDelete]
; shortcuts from before the rename
Type: files; Name: "{autoprograms}\Dynamic Island.lnk"
Type: files; Name: "{autodesktop}\Dynamic Island.lnk"
#endif

[Run]
Filename: "{app}\{#Exe}.exe"; Description: "{cm:LaunchProgram,{#Name}}"; Flags: nowait postinstall skipifsilent
; auto-update (setup.exe /SILENT /RELAUNCH=1): start the new version straight away
Filename: "{app}\{#Exe}.exe"; Flags: nowait; Check: ShouldRelaunch

[UninstallRun]
; the app removes its Claude Code hooks and autostart entry itself
Filename: "{app}\{#Exe}.exe"; Parameters: "--uninstall"; Flags: runhidden waituntilterminated; RunOnceId: "Cleanup"

[UninstallDelete]
Type: filesandordirs; Name: "{app}"

[Code]
function ShouldRelaunch(): Boolean;
begin
  Result := ExpandConstant('{param:RELAUNCH|0}') = '1';
end;

function OpenEvent(Access, Inherit: Integer; Name: String): Integer; external 'OpenEventW@kernel32.dll stdcall';
function SetEvent(Event: Integer): Integer; external 'SetEvent@kernel32.dll stdcall';
function CloseHandle(Handle: Integer): Integer; external 'CloseHandle@kernel32.dll stdcall';

{ (own) Ask a running island to end. It saves what it has, puts back what it changed in Windows, and its event goes with it.
  Without one there is none running, or one from before own.12. }
procedure AskIslandToEnd();
var
  Event, I: Integer;
begin
  for I := 0 to 80 do
  begin
    Event := OpenEvent(2, 0, '{#Exe}.Quit');
    if Event = 0 then Exit;
    if I = 0 then SetEvent(Event);
    CloseHandle(Event);
    Sleep(100);
  end;
end;

{ Close a running island gently (it saves cookies and settings), then make sure it is gone. }
procedure CloseIsland();
var
  Code: Integer;
begin
  AskIslandToEnd();
  Exec(ExpandConstant('{sys}\taskkill.exe'), '/IM {#Exe}.exe', '', SW_HIDE, ewWaitUntilTerminated, Code);
  Sleep(1500);
  Exec(ExpandConstant('{sys}\taskkill.exe'), '/F /IM {#Exe}.exe', '', SW_HIDE, ewWaitUntilTerminated, Code);
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  CloseIsland();
  Result := '';
end;

function InitializeUninstall(): Boolean;
begin
  CloseIsland();
  Result := True;
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
begin
  if (CurUninstallStep = usPostUninstall) and (not UninstallSilent) then
    if MsgBox(CustomMessage('DeleteData'), mbConfirmation, MB_YESNO or MB_DEFBUTTON2) = IDYES then
    begin
      DelTree(ExpandConstant('{userappdata}\{#Exe}'), True, True, True);
      DelTree(ExpandConstant('{localappdata}\{#Exe}'), True, True, True);
    end;
end;
