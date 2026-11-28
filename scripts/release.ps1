# Готовит выпуск для сайта vpn.maxsim.space: собирает обе Windows-версии (Tunnel и Tunnel Proxy),
# кладёт установщики в site\download и пишет site\version.json — по нему все приложения узнают об обновлении.
# APK для Android собирает GitHub Actions: положите его в site\download\Tunnel-<версия>.apk и запустите с -NoBuild.
#   powershell -ExecutionPolicy Bypass -File vpn-client\scripts\release.ps1 -Version 0.3.0 -Notes "Что нового"
#   ... -NoBuild   — только пересобрать version.json из уже лежащих файлов
param([Parameter(Mandatory = $true)][string]$Version, [string]$Notes = '', [switch]$NoBuild)
$ErrorActionPreference = 'Stop'
$root = Resolve-Path (Join-Path $PSScriptRoot '..')
$dl = Join-Path $root 'site\download'
New-Item -ItemType Directory -Force $dl | Out-Null

$editions = @(@{ Edition = ''; Name = 'TunnelSetup'; Key = 'setup' }, @{ Edition = 'Proxy'; Name = 'TunnelProxySetup'; Key = 'proxySetup' })
if (-not $NoBuild) {
    foreach ($ed in $editions) {
        & (Join-Path $PSScriptRoot 'publish.ps1') -Version $Version -Edition $ed.Edition
        $built = Join-Path $root "dist\$($ed.Name).exe"
        if (-not (Test-Path $built)) { throw "Установщик $($ed.Name) не собран: нужен Inno Setup 6 (winget install JRSoftware.InnoSetup)" }
        Copy-Item $built (Join-Path $dl "$($ed.Name)-$Version.exe") -Force
        Copy-Item $built (Join-Path $dl "$($ed.Name).exe") -Force   # постоянная ссылка «скачать последнюю»
    }
}

function Entry($name) {
    $f = Get-Item (Join-Path $dl $name) -ErrorAction SilentlyContinue
    if (-not $f) { return $null }
    [ordered]@{ url = "https://vpn.maxsim.space/download/$name"; size = $f.Length; sha256 = (Get-FileHash $f.FullName -Algorithm SHA256).Hash.ToLower() }
}

$win = [ordered]@{}
foreach ($ed in $editions) { $e = Entry "$($ed.Name)-$Version.exe"; if ($e) { $win[$ed.Key] = $e; Write-Host "$($ed.Name)-$Version.exe · $([math]::Round($e.size / 1MB)) МБ" } }
$json = [ordered]@{ version = $Version; date = (Get-Date).ToString('yyyy-MM-dd'); notes = $Notes; windows = $win }
$apk = Entry "Tunnel-$Version.apk"
if ($apk) {
    Copy-Item (Join-Path $dl "Tunnel-$Version.apk") (Join-Path $dl 'Tunnel.apk') -Force
    $json.android = [ordered]@{ apk = $apk }
    Write-Host "Tunnel-$Version.apk · $([math]::Round($apk.size / 1MB)) МБ"
}
[IO.File]::WriteAllText((Join-Path $root 'site\version.json'), ($json | ConvertTo-Json -Depth 5), [Text.UTF8Encoding]::new($false))
Write-Host "Выпуск ${Version}: version.json готов"
