#ifndef AppVersion
  #define AppVersion "0.3.6"
#endif

[Setup]
AppId=KnobMixer
AppName=KnobMixer
AppVersion={#AppVersion}
AppPublisher=Sva1pone
AppPublisherURL=https://github.com/Sva1pone/KnobMixer
AppSupportURL=https://github.com/Sva1pone/KnobMixer/issues
AppUpdatesURL=https://github.com/Sva1pone/KnobMixer/releases
DefaultDirName={localappdata}\Programs\KnobMixer
DefaultGroupName=KnobMixer
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
DisableDirPage=yes
DisableProgramGroupPage=yes
OutputBaseFilename=KnobMixer-{#AppVersion}-Setup
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
SetupIconFile=..\src\KnobMixer\Assets\KnobMixer.ico
UninstallDisplayIcon={app}\KnobMixer.exe
CloseApplications=yes
RestartApplications=no
UninstallDisplayName=KnobMixer
VersionInfoVersion={#AppVersion}

[Languages]
Name: "russian"; MessagesFile: "compiler:Languages\Russian.isl"
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "Создать значок на рабочем столе"; Flags: unchecked

[Files]
Source: "..\artifacts\publish\win-x64\KnobMixer.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\LICENSE"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{group}\KnobMixer"; Filename: "{app}\KnobMixer.exe"
Name: "{autodesktop}\KnobMixer"; Filename: "{app}\KnobMixer.exe"; Tasks: desktopicon

[Run]
Filename: "{app}\KnobMixer.exe"; Description: "Открыть KnobMixer"; Flags: nowait postinstall skipifsilent
Filename: "{app}\KnobMixer.exe"; Parameters: "--background"; Flags: nowait skipifnotsilent; Check: StartedFromApp

[UninstallRun]
Filename: "{app}\KnobMixer.exe"; Parameters: "--shutdown"; Flags: runhidden; RunOnceId: "StopKnobMixer"
Filename: "{app}\KnobMixer.exe"; Parameters: "--remove-startup"; Flags: runhidden; RunOnceId: "RemoveKnobMixerStartup"

[UninstallDelete]
Type: files; Name: "{localappdata}\KnobMixer\settings.json"
Type: files; Name: "{localappdata}\KnobMixer\settings.json.tmp"
Type: files; Name: "{localappdata}\KnobMixer\errors.log"
Type: dirifempty; Name: "{localappdata}\KnobMixer"

[Code]
function StartedFromApp: Boolean;
var
  I: Integer;
begin
  Result := True;
  for I := 1 to ParamCount do
    if CompareText(ParamStr(I), '/FROMAPPUPDATE') = 0 then Exit;
  Result := False;
end;
