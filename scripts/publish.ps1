# Собирает готовую программу в vpn-client\publish и, если установлен Inno Setup 6, установщик в vpn-client\dist.
#   powershell -ExecutionPolicy Bypass -File vpn-client\scripts\publish.ps1
# Программа собирается вместе со средой .NET: на компьютере пользователя ничего доустанавливать не нужно.
param([string]$Version = '0.1.0')
$ErrorActionPreference = 'Stop'
$root = Resolve-Path (Join-Path $PSScriptRoot '..')
$publish = Join-Path $root 'publish'
$arch = if ($env:PROCESSOR_ARCHITECTURE -eq 'ARM64') { 'win-arm64' } else { 'win-x64' }

if (Test-Path $publish) { Remove-Item $publish -Recurse -Force }
dotnet publish (Join-Path $root 'Tonnel\Tonnel.csproj') -c Release -r $arch --self-contained true `
    -p:PublishReadyToRun=true -p:Version=$Version -p:DebugType=none -o $publish
if ($LASTEXITCODE -ne 0) { throw 'Сборка не удалась' }

# Ядра: из папки core рядом с проектом или из %AppData%\Tonnel\core (туда их кладёт get-cores.ps1).
$coreOut = Join-Path $publish 'core'
New-Item -ItemType Directory -Force $coreOut | Out-Null
foreach ($exe in 'sing-box.exe', 'xray.exe') {
    $src = @((Join-Path $root "Tonnel\core\$exe"), (Join-Path $env:APPDATA "Tonnel\core\$exe")) | Where-Object { Test-Path $_ } | Select-Object -First 1
    if ($src) { Copy-Item $src $coreOut -Force; Write-Host "ядро: $exe" }
    else { Write-Warning "$exe не найден — запустите scripts\get-cores.ps1, иначе программа попросит ядро при подключении" }
}

$iscc = @("${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe", "$env:ProgramFiles\Inno Setup 6\ISCC.exe", "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe") |
    Where-Object { Test-Path $_ } | Select-Object -First 1
if ($iscc) {
    & $iscc "/DAppVersion=$Version" (Join-Path $root 'installer.iss')
    Write-Host "Установщик: $(Join-Path $root 'dist\TunnelSetup.exe')"
} else {
    Write-Host "Inno Setup 6 не найден: готовая программа лежит в $publish (запускать Tunnel.exe)."
}
