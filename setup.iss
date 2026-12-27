[Setup]
AppId=Sirwq.Pomidorka
AppName=Помидорка
AppVersion={#Version}
AppPublisher=Sirwq
AppPublisherURL=https://github.com/Sirwq/Pomidorka
DefaultDirName={localappdata}\Programs\Pomidorka
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
DisableProgramGroupPage=yes
WizardStyle=modern
SetupIconFile=assets\icon.ico
UninstallDisplayIcon={app}\Pomodoro.exe
OutputDir=dist
OutputBaseFilename=Pomidorka-{#Version}-Setup-x64
Compression=lzma2/fast
SolidCompression=yes
RestartApplications=no

[Languages]
Name: "ru"; MessagesFile: "compiler:Languages\Russian.isl"
Name: "en"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: desktopicon; Description: "{cm:CreateDesktopIcon}"; Flags: unchecked

[Files]
Source: "{#Payload}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs
Source: "dist\MicrosoftEdgeWebview2Setup.exe"; Flags: dontcopy

[Icons]
Name: "{userprograms}\Помидорка"; Filename: "{app}\Pomodoro.exe"
Name: "{userdesktop}\Помидорка"; Filename: "{app}\Pomodoro.exe"; Tasks: desktopicon

[Run]
Filename: "{app}\Pomodoro.exe"; Description: "{cm:LaunchProgram,Помидорка}"; Flags: nowait postinstall skipifsilent

[Code]
function HasRuntime(Root: Integer): Boolean;
var V: String;
begin
  Result := RegQueryStringValue(Root, 'Software\Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}', 'pv', V) and (V <> '') and (V <> '0.0.0.0');
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
var Code: Integer;
begin
  Result := '';
  if HasRuntime(HKLM32) or HasRuntime(HKCU) then exit;
  ExtractTemporaryFile('MicrosoftEdgeWebview2Setup.exe');
  Exec(ExpandConstant('{tmp}\MicrosoftEdgeWebview2Setup.exe'), '/silent /install', '', SW_HIDE, ewWaitUntilTerminated, Code);
  if not (HasRuntime(HKLM32) or HasRuntime(HKCU)) then
    if ActiveLanguage = 'ru' then
      Result := 'Не удалось установить Microsoft Edge WebView2. Проверьте подключение к интернету и повторите попытку.'
    else Result := 'Could not install Microsoft Edge WebView2. Check your internet connection and try again.';
end;
