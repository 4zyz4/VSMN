; VSMN Installer
; Requires Inno Setup 7+
; Build with:  powershell -ExecutionPolicy Bypass -File scripts\build-installer.ps1

#define MyAppName "VSMN"
#define MyAppPublisher "4zyz4"
#define MyAppExeName "VSMN.exe"
; Keep this in sync with <Version> in src\VSMN.App\VSMN.App.csproj.
#define MyAppVersion "1.0.0"
#define MyAppIcon AddBackslash(SourcePath) + "..\src\VSMN.App\Assets\vsmn.ico"

#ifndef BuildDir
  #define BuildDir AddBackslash(SourcePath) + "..\artifacts\publish\win-x64"
#endif

[Setup]
SetupArchitecture=x64
ArchitecturesAllowed=x64compatible and not arm64
ArchitecturesInstallIn64BitMode=x64compatible
WizardStyle=modern dark includetitlebar
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppVerName={#MyAppName} {#MyAppVersion}
AppPublisher={#MyAppPublisher}
DefaultDirName={autopf}\VSMN
DefaultGroupName=VSMN
UninstallDisplayName=VSMN
UninstallDisplayIcon={app}\{#MyAppExeName}
SetupIconFile={#MyAppIcon}
OutputBaseFilename=VSMN_Setup_{#MyAppVersion}_x64
OutputDir=Output
VersionInfoVersion={#MyAppVersion}
VersionInfoDescription=VSMN 环绕声组网安装程序
Compression=lzma2/max
SolidCompression=yes
PrivilegesRequired=admin
SetupLogging=yes
UninstallLogging=yes
DisableProgramGroupPage=yes
DisableWelcomePage=yes
DisableDirPage=no
DisableFinishedPage=no
CloseApplications=yes
CloseApplicationsFilter={#MyAppExeName}

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"
Name: "chinese"; MessagesFile: "ChineseSimplified.isl"

[CustomMessages]
english.UsbipInstallStatus=Installing the USB/IP audio transport driver...
english.FwAddStatus=Adding Windows Firewall rule for private networks...
english.LaunchApp=Launch VSMN
chinese.UsbipInstallStatus=正在安装 USB/IP 音频传输驱动...
chinese.FwAddStatus=正在添加 Windows 防火墙专用网络规则...
chinese.LaunchApp=启动 VSMN

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Files]
Source: "{#BuildDir}\{#MyAppExeName}"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#BuildDir}\licenses\*"; DestDir: "{app}\licenses"; Flags: ignoreversion recursesubdirs createallsubdirs skipifsourcedoesntexist

[Icons]
Name: "{group}\VSMN"; Filename: "{app}\{#MyAppExeName}"; IconFilename: "{app}\{#MyAppExeName}"
Name: "{group}\卸载 VSMN"; Filename: "{uninstallexe}"
Name: "{autodesktop}\VSMN"; Filename: "{app}\{#MyAppExeName}"; IconFilename: "{app}\{#MyAppExeName}"; Tasks: desktopicon

[Run]
; Pre-install GKMD's bundled signed usbip-win2 transport so the virtual audio
; device works on first launch. The app also self-repairs this on startup.
Filename: "{app}\{#MyAppExeName}"; Parameters: "--install-usbip"; StatusMsg: "{cm:UsbipInstallStatus}"; Flags: runhidden waituntilterminated

; Allow phones on the same private LAN to reach the embedded web server.
Filename: "{sys}\netsh.exe"; Parameters: "advfirewall firewall delete rule name=""VSMN (Private)"""; Flags: runhidden waituntilterminated
Filename: "{sys}\netsh.exe"; Parameters: "advfirewall firewall add rule name=""VSMN (Private)"" dir=in action=allow program=""{app}\{#MyAppExeName}"" enable=yes profile=private"; StatusMsg: "{cm:FwAddStatus}"; Flags: runhidden waituntilterminated

Filename: "{app}\{#MyAppExeName}"; Description: "{cm:LaunchApp}"; Flags: nowait postinstall skipifsilent

[UninstallRun]
Filename: "{sys}\netsh.exe"; Parameters: "advfirewall firewall delete rule name=""VSMN (Private)"""; RunOnceId: "RemoveFirewallRule"; Flags: runhidden waituntilterminated
Filename: "{app}\{#MyAppExeName}"; Parameters: "--uninstall-usbip"; RunOnceId: "RemoveUsbipDriver"; Flags: runhidden waituntilterminated skipifdoesntexist
