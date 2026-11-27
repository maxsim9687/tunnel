; Установщик Tunnel для Windows (Inno Setup 6). Ставится в профиль пользователя — права администратора
; для установки не нужны; для режима TUN программа сама попросит их при подключении.
#ifndef AppVersion
  #define AppVersion "0.1.0"
#endif

[Setup]
AppId={{3E1B7C52-9A4D-4F6B-B1E8-7C2D5A9F0E34}
AppName=Tunnel
AppVersion={#AppVersion}
AppVerName=Tunnel {#AppVersion}
AppPublisher=maxsim.space
AppPublisherURL=https://vpn.maxsim.space/
AppSupportURL=https://github.com/maxsim9687/tunnel/issues
AppUpdatesURL=https://vpn.maxsim.space/
AppCopyright=© 2026 maxsim.space
VersionInfoCompany=maxsim.space
VersionInfoDescription=Установщик Tunnel — VPN-клиента для Windows
VersionInfoProductName=Tunnel
VersionInfoCopyright=© 2026 maxsim.space
; Обновление со старой версии ставится в ту же папку (по AppId), новая установка — в Programs\Tunnel.
DefaultDirName={localappdata}\Programs\Tunnel
DefaultGroupName=Tunnel
DisableProgramGroupPage=yes
DisableDirPage=yes
PrivilegesRequired=lowest
OutputDir=dist
OutputBaseFilename=TunnelSetup
SetupIconFile=Tonnel\Assets\tonnel.ico
UninstallDisplayIcon={app}\Tunnel.exe
UninstallDisplayName=Tunnel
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
Source: "publish\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[InstallDelete]
; Программа называлась «Тоннель» (Tonnel.exe) — убираем старые файлы и ярлыки, чтобы не было двух копий.
Type: files; Name: "{app}\Tonnel.exe"
Type: files; Name: "{app}\Tonnel.dll"
Type: files; Name: "{app}\Tonnel.pdb"
Type: files; Name: "{app}\Tonnel.deps.json"
Type: files; Name: "{app}\Tonnel.runtimeconfig.json"
Type: files; Name: "{userprograms}\Тоннель.lnk"
Type: files; Name: "{userdesktop}\Тоннель.lnk"

[Icons]
Name: "{userprograms}\Tunnel"; Filename: "{app}\Tunnel.exe"
Name: "{userdesktop}\Tunnel"; Filename: "{app}\Tunnel.exe"; Tasks: desktopicon

[Run]
Filename: "{app}\Tunnel.exe"; Description: "{cm:LaunchProgram,Tunnel}"; Flags: nowait postinstall skipifsilent
; Тихая установка — это обновление из самой программы: после него сразу открываем новую версию.
Filename: "{app}\Tunnel.exe"; Flags: nowait; Check: WizardSilent

[UninstallRun]
; Перед удалением закрываем ядра, чтобы файлы не были заняты.
Filename: "taskkill.exe"; Parameters: "/F /IM sing-box.exe /T"; Flags: runhidden; RunOnceId: "KillSingBox"
Filename: "taskkill.exe"; Parameters: "/F /IM xray.exe /T"; Flags: runhidden; RunOnceId: "KillXray"
