# Отдаёт папку интерфейса по http://localhost:5178, чтобы смотреть дизайн в браузере без программы.
param([int]$Port = 5178, [string]$Root = '')
$root = $(if ($Root) { Resolve-Path $Root } else { Join-Path $PSScriptRoot '..\Tonnel\wwwroot' | Resolve-Path })
$types = @{ '.html' = 'text/html; charset=utf-8'; '.js' = 'text/javascript; charset=utf-8'; '.css' = 'text/css; charset=utf-8'; '.svg' = 'image/svg+xml'; '.png' = 'image/png'; '.jpg' = 'image/jpeg'; '.json' = 'application/json'; '.ico' = 'image/x-icon'; '.exe' = 'application/octet-stream' }
$listener = [System.Net.HttpListener]::new()
$listener.Prefixes.Add("http://localhost:$Port/")
$listener.Start()
Write-Host "UI: http://localhost:$Port/"
while ($listener.IsListening) {
    $ctx = $listener.GetContext()
    # Разрешаем только панели сервера забирать файлы (для выкладки сайта через её менеджер файлов).
    $origin = $ctx.Request.Headers['Origin']
    if ($origin -eq 'https://panel.maxsim.space') {
        $ctx.Response.Headers['Access-Control-Allow-Origin'] = $origin
        $ctx.Response.Headers['Access-Control-Allow-Private-Network'] = 'true'
        $ctx.Response.Headers['Access-Control-Allow-Methods'] = 'GET'
        $ctx.Response.Headers['Access-Control-Allow-Headers'] = '*'
    }
    if ($ctx.Request.HttpMethod -eq 'OPTIONS') { $ctx.Response.StatusCode = 204; $ctx.Response.Close(); continue }
    $path = [Uri]::UnescapeDataString($ctx.Request.Url.AbsolutePath.TrimStart('/'))
    if ($path -eq '') { $path = 'index.html' }
    $file = Join-Path $root $path
    $full = [IO.Path]::GetFullPath($file)
    if ($full.StartsWith($root.Path) -and (Test-Path $full -PathType Leaf)) {
        $bytes = [IO.File]::ReadAllBytes($full)
        $ext = [IO.Path]::GetExtension($full)
        $ctx.Response.ContentType = $(if ($types[$ext]) { $types[$ext] } else { 'application/octet-stream' })
        $ctx.Response.Headers['Cache-Control'] = 'no-store'
        $ctx.Response.OutputStream.Write($bytes, 0, $bytes.Length)
    } else { $ctx.Response.StatusCode = 404 }
    $ctx.Response.Close()
}
