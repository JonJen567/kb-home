; The wizard people install KB.Home with: KB.Home-Setup.exe. tools\release.ps1 makes it with Inno Setup (jrsoftware.org).
; It asks its questions, then hands the files and the answers to setup.ps1, which does the installing, as it does for updates.
#ifndef Version
  #define Version "0.0.0"
#endif
#ifndef Stage
  #define Stage "..\release\KB.Home\app"
#endif

[Setup]
AppName=KB.Home
AppVersion={#Version}
AppPublisher=KB.Home
AppVerName=KB.Home {#Version}
VersionInfoVersion={#Version}
CreateAppDir=no
Uninstallable=no
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.22000
WizardStyle=modern dynamic
WizardSmallImageFile=wizard-small.png
DisableReadyPage=yes
SetupIconFile=..\icon.ico
OutputDir=..\release
OutputBaseFilename=KB.Home-Setup
Compression=lzma2/max
SolidCompression=yes

[Messages]
WelcomeLabel2=This installs KB.Home {#Version}: a calm desktop for Windows 11, or a console-style home screen for a controller.%n%nIt takes the place of your desktop icons and taskbar. Removing it under Settings > Apps puts everything back. It is installed for you only, and needs no administrator rights.
SelectTasksDesc=How do you want it?
SelectTasksLabel2=Everything can be changed later in its control menu, with Ctrl+Alt+M.
FinishedLabel=KB.Home is installed. Ctrl+Alt+M opens its control menu. Remove it under Settings > Apps.

[Tasks]
Name: wallpaper; Description: "Use its dark wallpaper (yours is kept, and comes back if you remove KB.Home)"; Flags: unchecked
Name: startup; Description: "Start with Windows"

[Files]
Source: "{#Stage}\*"; DestDir: "{tmp}\app"; Flags: recursesubdirs ignoreversion

[Run]
Filename: "{localappdata}\KB.Home\KB.Home.exe"; Description: "Open KB.Home"; Flags: postinstall nowait skipifsilent; Check: Installed

[Code]
var Done: Boolean;

function Installed: Boolean; begin Result := Done; end;

procedure CurStepChanged(CurStep: TSetupStep);
var Args, Error: String; Problem: AnsiString; Code: Integer;
begin
  if CurStep <> ssPostInstall then Exit;
  Error := ExpandConstant('{tmp}\error.txt');
  Args := '-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File "' + ExpandConstant('{tmp}\app\setup.ps1') + '" -Quiet -ErrorFile "' + Error + '"';
  if WizardIsTaskSelected('wallpaper') then Args := Args + ' -Wallpaper yes' else Args := Args + ' -Wallpaper no';
  if not WizardIsTaskSelected('startup') then Args := Args + ' -NoStartup';
  WizardForm.StatusLabel.Caption := 'Installing KB.Home...';
  if Exec(ExpandConstant('{sysnative}\WindowsPowerShell\v1.0\powershell.exe'), Args, ExpandConstant('{tmp}\app'), SW_HIDE, ewWaitUntilTerminated, Code) and (Code = 0) then
    Done := True
  else begin
    Problem := 'Something went wrong.';
    if FileExists(Error) then LoadStringFromFile(Error, Problem);
    SuppressibleMsgBox('KB.Home was not installed: ' + Trim(String(Problem)), mbError, MB_OK, IDOK);
  end;
end;
