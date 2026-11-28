; Установщик Tunnel для Windows (Inno Setup 6). Ставится в профиль пользователя — права администратора
; для установки не нужны. Обычная версия: TUN через службу (её ставит сама программа, один раз).
; /DEdition=Proxy — Tunnel Proxy: только системный прокси, права администратора не нужны совсем.
#ifndef AppVersion
  #define AppVersion "0.1.0"
#endif
#ifndef Edition
  #define Edition ""
#endif
#if Edition == "Proxy"
  #define AppTitle "Tunnel Proxy"
  #define ExeName "TunnelProxy.exe"
  #define SetupName "TunnelProxySetup"
  #define SourceDir "publish-proxy"
  #define Guid "{{7A2C9E14-5B3D-4C8A-9F61-2E4B8D0C7A55}"
#else
  #define AppTitle "Tunnel"
  #define ExeName "Tunnel.exe"
  #define SetupName "TunnelSetup"
  #define SourceDir "publish"
  #define Guid "{{3E1B7C52-9A4D-4F6B-B1E8-7C2D5A9F0E34}"
#endif

[Setup]
AppId={#Guid}
AppName={#AppTitle}
AppVersion={#AppVersion}
AppVerName={#AppTitle} {#AppVersion}
AppPublisher=maxsim.space
AppPublisherURL=https://vpn.maxsim.space/
AppSupportURL=https://github.com/maxsim9687/tunnel/issues
AppUpdatesURL=https://vpn.maxsim.space/
AppCopyright=© 2026 maxsim.space
VersionInfoCompany=maxsim.space
VersionInfoDescription=Установщик {#AppTitle} — VPN-клиента для Windows
VersionInfoProductName={#AppTitle}
VersionInfoCopyright=© 2026 maxsim.space
; Обновление со старой версии ставится в ту же папку (по AppId), новая установка — в Programs\{#AppTitle}.
DefaultDirName={localappdata}\Programs\{#AppTitle}
DefaultGroupName={#AppTitle}
DisableProgramGroupPage=yes
DisableDirPage=yes
PrivilegesRequired=lowest
OutputDir=dist
OutputBaseFilename={#SetupName}
SetupIconFile=Tonnel\Assets\tonnel.ico
UninstallDisplayIcon={app}\{#ExeName}
UninstallDisplayName={#AppTitle}
Compression=lzma2/ultra64
SolidCompression=yes
WizardStyle=modern
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
CloseApplications=yes

[Languages]
Name: "ru"; MessagesFile: "compiler:Languages\Russian.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"

[Files]
Source: "{#SourceDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

#if Edition != "Proxy"
[InstallDelete]
; Программа называлась «Тоннель» (Tonnel.exe) — убираем старые файлы и ярлыки, чтобы не было двух копий.
Type: files; Name: "{app}\Tonnel.exe"
Type: files; Name: "{app}\Tonnel.dll"
Type: files; Name: "{app}\Tonnel.pdb"
Type: files; Name: "{app}\Tonnel.deps.json"
Type: files; Name: "{app}\Tonnel.runtimeconfig.json"
Type: files; Name: "{userprograms}\Тоннель.lnk"
Type: files; Name: "{userdesktop}\Тоннель.lnk"
#endif

[Icons]
Name: "{userprograms}\{#AppTitle}"; Filename: "{app}\{#ExeName}"
Name: "{userdesktop}\{#AppTitle}"; Filename: "{app}\{#ExeName}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#ExeName}"; Description: "{cm:LaunchProgram,{#AppTitle}}"; Flags: nowait postinstall skipifsilent
; Тихая установка — это обновление из самой программы: после него сразу открываем новую версию.
Filename: "{app}\{#ExeName}"; Flags: nowait; Check: WizardSilent

[UninstallRun]
; Перед удалением закрываем ядра, чтобы файлы не были заняты.
Filename: "taskkill.exe"; Parameters: "/F /IM sing-box.exe /T"; Flags: runhidden; RunOnceId: "KillSingBox"
Filename: "taskkill.exe"; Parameters: "/F /IM xray.exe /T"; Flags: runhidden; RunOnceId: "KillXray"