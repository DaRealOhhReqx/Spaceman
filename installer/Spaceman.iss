; Installer for Spaceman (Inno Setup 6). Built by the GitHub workflow:
;   ISCC.exe /DAppVersion=1.2.3 installer\Spaceman.iss
; The program is expected in ..\publish-app (self-contained folder publish, every assembly as its own file).

#define AppName "Spaceman"
#ifndef AppVersion
  #define AppVersion "0.0.0"
#endif

[Setup]
AppId={{B7F0E5A4-6D2C-4C7B-9C0D-3F5A1D2E8A11}
AppName={#AppName}
AppVersion={#AppVersion}
AppVerName={#AppName} {#AppVersion}
DefaultDirName={autopf}\{#AppName}
DefaultGroupName={#AppName}
DisableProgramGroupPage=yes
UninstallDisplayIcon={app}\Spaceman.exe
SetupIconFile=..\src\Spaceman.Wpf\Assets\Spaceman.ico
OutputDir=output
OutputBaseFilename=Spaceman-Setup-{#AppVersion}
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
; Installs for the current user without administrator rights; the setup offers "for all users" as a choice.
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog

[Languages]
Name: "german"; MessagesFile: "compiler:Languages\German.isl"
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Files]
Source: "..\publish-app\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{autoprograms}\{#AppName}"; Filename: "{app}\Spaceman.exe"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\Spaceman.exe"; Tasks: desktopicon

[Run]
Filename: "{app}\Spaceman.exe"; Description: "{cm:LaunchProgram,{#AppName}}"; Flags: nowait postinstall skipifsilent
