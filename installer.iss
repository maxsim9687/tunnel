; Установщик «Тоннеля» для Windows (Inno Setup 6). Ставится в профиль пользователя — права администратора
; для установки не нужны; для режима TUN программа сама попросит их при подключении.
#ifndef AppVersion
  #define AppVersion "0.1.0"
#endif

[Setup]
AppId={{3E1B7C52-9A4D-4F6B-B1E8-7C2D5A9F0E34}
AppName=Тоннель
AppVersion={#AppVersion}
AppVerName=Тоннель {#AppVersion}
AppPublisher=maxsim.space
AppPublisherURL=https://vpn.maxsim.space/
AppSupportURL=https://github.com/maxsim9687/tonnel/issues
AppUpdatesURL=https://vpn.maxsim.space/
AppCopyright=© 2026 maxsim.space
VersionInfoCompany=maxsim.space
VersionInfoDescription=Установщик «Тоннеля» — VPN-клиента для Windows
VersionInfoProductName=Тоннель
VersionInfoCopyright=© 2026 maxsim.space
DefaultDirName={localappdata}\Programs\Tonnel
DefaultGroupName=Тоннель
DisableProgramGroupPage=yes
DisableDirPage=yes
PrivilegesRequired=lowest
OutputDir=dist
OutputBaseFilename=TonnelSetup
SetupIconFile=Tonnel\Assets\tonnel.ico
UninstallDisplayIcon={app}\Tonnel.exe
UninstallDisplayName=Тоннель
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

[Icons]
Name: "{userprograms}\Тоннель"; Filename: "{app}\Tonnel.exe"
Name: "{userdesktop}\Тоннель"; Filename: "{app}\Tonnel.exe"; Tasks: desktopicon

[Run]
Filename: "{app}\Tonnel.exe"; Description: "{cm:LaunchProgram,Тоннель}"; Flags: nowait postinstall skipifsilent
; Тихая установка — это обновление из самой программы: после него сразу открываем новую версию.
Filename: "{app}\Tonnel.exe"; Flags: nowait; Check: WizardSilent

[UninstallRun]
; Перед удалением закрываем ядра, чтобы файлы не были заняты.
Filename: "taskkill.exe"; Parameters: "/F /IM sing-box.exe /T"; Flags: runhidden; RunOnceId: "KillSingBox"
Filename: "taskkill.exe"; Parameters: "/F /IM xray.exe /T"; Flags: runhidden; RunOnceId: "KillXray"
