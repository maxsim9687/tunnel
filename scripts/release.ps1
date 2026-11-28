# Готовит выпуск для сайта vpn.maxsim.space: собирает обе версии (Tunnel и Tunnel Proxy),
# кладёт установщики в site\download и пишет site\version.json (по нему программы узнают об обновлении).
#   powershell -ExecutionPolicy Bypass -File vpn-client\scripts\release.ps1 -Version 0.3.0 -Notes "Что нового"
param([Parameter(Mandatory = $true)][string]$Version, [string]$Notes = '')
$ErrorActionPreference = 'Stop'
$root = Resolve-Path (Join-Path $PSScriptRoot '..')
$dl = Join-Path $root 'site\download'
New-Item -ItemType Directory -Force $dl | Out-Null
$entries = [ordered]@{}
foreach ($ed in @(@{ Edition = ''; Name = 'TunnelSetup'; Key = 'setup' }, @{ Edition = 'Proxy'; Name = 'TunnelProxySetup'; Key = 'proxySetup' })) {
    & (Join-Path $PSScriptRoot 'publish.ps1') -Version $Version -Edition $ed.Edition
    $built = Join-Path $root "dist\$($ed.Name).exe"
    if (-not (Test-Path $built)) { throw "Установщик $($ed.Name) не собран: нужен Inno Setup 6 (winget install JRSoftware.InnoSetup)" }
    $named = "$($ed.Name)-$Version.exe"
    Copy-Item $built (Join-Path $dl $named) -Force
    Copy-Item $built (Join-Path $dl "$($ed.Name).exe") -Force   # постоянная ссылка «скачать последнюю»
    $file = Get-Item (Join-Path $dl $named)
    $entries[$ed.Key] = [ordered]@{ url = "https://vpn.maxsim.space/download/$named"; size = $file.Length; sha256 = (Get-FileHash $file.FullName -Algorithm SHA256).Hash.ToLower() }
    Write-Host "$named · $([math]::Round($file.Length / 1MB)) МБ · $($entries[$ed.Key].sha256)"
}
$json = [ordered]@{ version = $Version; date = (Get-Date).ToString('yyyy-MM-dd'); notes = $Notes; windows = $entries } | ConvertTo-Json -Depth 5
[IO.File]::WriteAllText((Join-Path $root 'site\version.json'), $json, [Text.UTF8Encoding]::new($false))
Write-Host "Выпуск $Version готов"