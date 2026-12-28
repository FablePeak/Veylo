; Installs Veylo for the signed-in user, without administrator rights, so that the app can update itself.
; Built by eng/publish.ps1 with Inno Setup 6:  ISCC /DVersion=1.2.3 /DProgram=...\Veylo.Desktop.exe /DOutput=... installer.iss
#ifndef Version
  #error Version is missing
#endif
; Windows takes numbers only here: 1.2.3 of 1.2.3-beta.1.
#define Numbers Pos("-", Version) > 0 ? Copy(Version, 1, Pos("-", Version) - 1) : Version

[Setup]
; Never changes: an installation is found again by it. Also in src/Veylo.Desktop/CleanUp.cs.
AppId={{8D0C6B5E-6B0F-4C2B-9A53-2F1D7E94A6C1}
AppName=Veylo
AppVersion={#Version}
AppVerName=Veylo {#Version}
AppPublisher=FablePeak
AppPublisherURL=https://github.com/FablePeak/Veylo
AppSupportURL=https://github.com/FablePeak/Veylo/issues
AppUpdatesURL=https://github.com/FablePeak/Veylo/releases
VersionInfoVersion={#Numbers}
PrivilegesRequired=lowest
DefaultDirName={autopf}\Veylo
DisableProgramGroupPage=yes
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0
; The name of the mutex in src/Veylo.Desktop/Program.cs: Veylo is closed by the user, not ended with unsaved work.
AppMutex=Veylo.Running
CloseApplications=no
SetupIconFile=..\src\Veylo.Desktop\Veylo.ico
UninstallDisplayIcon={app}\Veylo.Desktop.exe
WizardStyle=modern
Compression=lzma2/max
SolidCompression=yes
OutputDir={#Output}
OutputBaseFilename=Veylo-{#Version}-win-x64-setup

[Tasks]
; On unless the user clears it. 0.1.0 had it off under the name "desktopicon", and Setup repeats the last choice for a name.
Name: desktopshortcut; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"

[Files]
Source: "{#Program}"; DestDir: "{app}"; DestName: "Veylo.Desktop.exe"; Flags: ignoreversion
Source: "..\LICENSE"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\THIRD_PARTY_NOTICES.md"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\Veylo"; Filename: "{app}\Veylo.Desktop.exe"
Name: "{autodesktop}\Veylo"; Filename: "{app}\Veylo.Desktop.exe"; Tasks: desktopshortcut

[Run]
Filename: "{app}\Veylo.Desktop.exe"; Description: "{cm:LaunchProgram,Veylo}"; Flags: nowait postinstall skipifsilent

[UninstallDelete]
; What the app put beside itself: the browser host, its manifests, and files left by an update.
Type: files; Name: "{app}\Veylo.BrowserHost.exe*"
Type: files; Name: "{app}\io.github.fablepeak.veylo.*.json"
Type: files; Name: "{app}\Veylo.Desktop.exe.*"

[Code]
procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  Arguments: String;
  ResultCode: Integer;
begin
  if CurUninstallStep <> usUninstall then exit;
  Arguments := '--clean-up';
  if not UninstallSilent then
    if MsgBox('Also delete the encrypted copy of your vault, the settings and the saved sign-ins from this computer?'
        + #13#10#13#10 + 'Your account and the vault on the server stay as they are. Choose No if you plan to install Veylo again.',
        mbConfirmation, MB_YESNO or MB_DEFBUTTON2) = IDYES then
      Arguments := Arguments + ' --erase';
  Exec(ExpandConstant('{app}\Veylo.Desktop.exe'), Arguments, '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
end;
