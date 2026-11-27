# Готовит выпуск для сайта vpn.maxsim.space: собирает программу и установщик,
# кладёт установщик в site\download и пишет site\version.json (по нему программа узнаёт об обновлении).
#   powershell -ExecutionPolicy Bypass -File vpn-client\scripts\release.ps1 -Version 0.1.0 -Notes "Первая версия"
param(
    [Parameter(Mandatory = $true)][string]$Version,
    [string]$Notes = ''
)
$ErrorActionPreference = 'Stop'
$root = Resolve-Path (Join-Path $PSScriptRoot '..')
& (Join-Path $PSScriptRoot 'publish.ps1') -Version $Version
$setup = Join-Path $root 'dist\TonnelSetup.exe'
if (-not (Test-Path $setup)) { throw 'Установщик не собран: нужен Inno Setup 6 (winget install JRSoftware.InnoSetup)' }

$dl = Join-Path $root 'site\download'
New-Item -ItemType Directory -Force $dl | Out-Null
$named = "TonnelSetup-$Version.exe"
Copy-Item $setup (Join-Path $dl $named) -Force
Copy-Item $setup (Join-Path $dl 'TonnelSetup.exe') -Force   # постоянная ссылка «скачать последнюю»

$file = Get-Item (Join-Path $dl $named)
$hash = (Get-FileHash $file.FullName -Algorithm SHA256).Hash.ToLower()
$json = [ordered]@{
    version = $Version
    date    = (Get-Date).ToString('yyyy-MM-dd')
    notes   = $Notes
    windows = [ordered]@{ setup = [ordered]@{ url = "https://vpn.maxsim.space/download/$named"; size = $file.Length; sha256 = $hash } }
} | ConvertTo-Json -Depth 5
[IO.File]::WriteAllText((Join-Path $root 'site\version.json'), $json, [Text.UTF8Encoding]::new($false))
Write-Host "Выпуск $Version готов: site\download\$named ($([math]::Round($file.Length / 1MB)) МБ), SHA-256 $hash"
