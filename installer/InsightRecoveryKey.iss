#define MyAppName "Insight Recovery Key"
#define MyAppVersion "1.4.0"
#define MyAppPublisher "INSIGHT Software"
#define MyAppURL "https://software.insight-ye.com/software/insight-recovery-key"
#define MyAppExeName "InsightRecoveryKey.exe"
#define SourceDir "E:\PortableApps\insight software\Insight Recovery Key\release\v1.4.0\app-win-x64"
#define OutputDir "E:\PortableApps\insight software\Insight Recovery Key\release\v1.4.0"

[Setup]
AppId={{8E9A4B21-3C1F-4D7A-9B55-120000000140}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppPublisher={#MyAppPublisher}
AppPublisherURL={#MyAppURL}
AppSupportURL={#MyAppURL}
AppUpdatesURL={#MyAppURL}
DefaultDirName={localappdata}\Programs\INSIGHT Software\Insight Recovery Key
DefaultGroupName={#MyAppName}
PrivilegesRequired=lowest
OutputDir={#OutputDir}
OutputBaseFilename=InsightRecoveryKey_Setup_v1.4.0_x64
SetupIconFile=E:\PortableApps\insight software\Insight Recovery Key\src\InsightRecoveryKey.App\Assets\appicon.ico
LicenseFile=E:\PortableApps\insight software\Insight Recovery Key\embedded\License.rtf
WizardImageFile=E:\PortableApps\insight software\Insight Recovery Key\embedded\WizardImage0.bmp
WizardSmallImageFile=E:\PortableApps\insight software\Insight Recovery Key\embedded\WizardSmallImage0.bmp
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
UninstallDisplayIcon={app}\{#MyAppExeName}

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Files]
Source: "{#SourceDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "{cm:LaunchProgram,{#StringChange(MyAppName, '&', '&&')}}"; Flags: nowait postinstall skipifsilent
