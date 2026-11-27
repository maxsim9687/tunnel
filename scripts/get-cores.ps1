# Скачивает ядра sing-box и Xray с их официальных страниц релизов на GitHub
# и кладёт sing-box.exe и xray.exe в папку ядер «Тоннеля».
#   powershell -ExecutionPolicy Bypass -File scripts\get-cores.ps1
#   powershell -ExecutionPolicy Bypass -File scripts\get-cores.ps1 -Dest ..\Tonnel\core   (положить рядом с программой)
param(
    [string]$Dest = (Join-Path $env:APPDATA 'Tonnel\core'),
    [switch]$SkipXray
)
$ErrorActionPreference = 'Stop'
[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12

$arm = $env:PROCESSOR_ARCHITECTURE -eq 'ARM64'
$tmp = Join-Path ([IO.Path]::GetTempPath()) ("tonnel-cores-" + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Force $tmp, $Dest | Out-Null
$headers = @{ 'User-Agent' = 'tonnel-get-cores' }

function Get-Release($repo) {
    Invoke-RestMethod -Headers $headers "https://api.github.com/repos/$repo/releases/latest"
}

function Save-Asset($asset) {
    $file = Join-Path $tmp $asset.name
    Write-Host "  скачиваю $($asset.name) ($([math]::Round($asset.size / 1MB, 1)) МБ)"
    Invoke-WebRequest -Headers $headers -Uri $asset.browser_download_url -OutFile $file -UseBasicParsing
    if ($asset.digest -and $asset.digest -like 'sha256:*') {
        $want = $asset.digest.Substring(7).ToLower()
        $got = (Get-FileHash $file -Algorithm SHA256).Hash.ToLower()
        if ($want -ne $got) { throw "Контрольная сумма $($asset.name) не совпала" }
        Write-Host '  контрольная сумма совпала'
    }
    $file
}

function Extract-Exe($zip, $exeName) {
    $out = Join-Path $tmp ([IO.Path]::GetFileNameWithoutExtension($zip))
    Expand-Archive $zip -DestinationPath $out -Force
    $exe = Get-ChildItem $out -Recurse -Filter $exeName | Select-Object -First 1
    if (-not $exe) { throw "$exeName не найден в архиве" }
    Copy-Item $exe.FullName (Join-Path $Dest $exeName) -Force
}

try {
    Write-Host 'sing-box:'
    $rel = Get-Release 'SagerNet/sing-box'
    $want = if ($arm) { 'windows-arm64.zip' } else { 'windows-amd64.zip' }
    $asset = $rel.assets | Where-Object { $_.name -like "sing-box-*-$want" -and $_.name -notlike '*legacy*' } | Select-Object -First 1
    if (-not $asset) { throw "В релизе $($rel.tag_name) нет архива $want" }
    Extract-Exe (Save-Asset $asset) 'sing-box.exe'
    Write-Host "  готово: $($rel.tag_name)"

    if (-not $SkipXray) {
        Write-Host 'Xray:'
        $rel = Get-Release 'XTLS/Xray-core'
        $name = if ($arm) { 'Xray-windows-arm64-v8a.zip' } else { 'Xray-windows-64.zip' }
        $asset = $rel.assets | Where-Object name -eq $name | Select-Object -First 1
        if (-not $asset) { throw "В релизе $($rel.tag_name) нет архива $name" }
        $zip = Save-Asset $asset
        # Xray публикует рядом файл .dgst с SHA-256 — сверяем.
        $dg = $rel.assets | Where-Object name -eq "$name.dgst" | Select-Object -First 1
        if ($dg) {
            $text = (Invoke-WebRequest -Headers $headers -Uri $dg.browser_download_url -UseBasicParsing).Content
            if ($text -is [byte[]]) { $text = [Text.Encoding]::UTF8.GetString($text) }
            $line = ($text -split "`n") | Where-Object { $_ -match 'SHA2-256' } | Select-Object -First 1
            $want = ($line -split '=')[-1].Trim().ToLower()
            $got = (Get-FileHash $zip -Algorithm SHA256).Hash.ToLower()
            if ($want -and $want -ne $got) { throw "Контрольная сумма $name не совпала" }
            Write-Host '  контрольная сумма совпала'
        }
        Extract-Exe $zip 'xray.exe'
        Write-Host "  готово: $($rel.tag_name)"
    }
    Write-Host "Ядра лежат в $Dest"
}
finally {
    Remove-Item $tmp -Recurse -Force -ErrorAction SilentlyContinue
}
