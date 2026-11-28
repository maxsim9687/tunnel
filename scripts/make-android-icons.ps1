# Значки Android-версии: значок приложения (все плотности) и баннер для меню Android TV (320×180).
Add-Type -AssemblyName System.Drawing
$res = Join-Path $PSScriptRoot '..\android\app\src\main\res'

function Draw-Arches($g, [float]$x0, [float]$y0, [float]$s) {
    $w = [Math]::Max(1.5, 22 * $s)
    foreach ($arch in @(@{ X = 56; W = 144; Top = 52; C = [System.Drawing.Color]::FromArgb(255, 245, 246, 250) }, @{ X = 96; W = 64; Top = 112; C = [System.Drawing.Color]::FromArgb(255, 255, 138, 92) })) {
        $pen = New-Object System.Drawing.Pen $arch.C, $w
        $pen.StartCap = 'Round'; $pen.EndCap = 'Round'
        $p = New-Object System.Drawing.Drawing2D.GraphicsPath
        $x = $x0 + $arch.X * $s; $wd = $arch.W * $s; $top = $y0 + $arch.Top * $s; $bottom = $y0 + 204 * $s
        $p.AddLine($x, $bottom, $x, $top + $wd / 2)
        $p.AddArc($x, $top, $wd, $wd, 180, 180)
        $p.AddLine($x + $wd, $top + $wd / 2, $x + $wd, $bottom)
        $g.DrawPath($pen, $p)
    }
}

function New-Bg($g, [int]$w, [int]$h, [float]$r) {
    $path = New-Object System.Drawing.Drawing2D.GraphicsPath
    if ($r -le 0) { $path.AddRectangle([System.Drawing.Rectangle]::new(0, 0, $w, $h)) } else {
    $path.AddArc(0, 0, 2 * $r, 2 * $r, 180, 90); $path.AddArc($w - 2 * $r, 0, 2 * $r, 2 * $r, 270, 90)
    $path.AddArc($w - 2 * $r, $h - 2 * $r, 2 * $r, 2 * $r, 0, 90); $path.AddArc(0, $h - 2 * $r, 2 * $r, 2 * $r, 90, 90); $path.CloseFigure() }
    $bg = New-Object System.Drawing.Drawing2D.LinearGradientBrush ([System.Drawing.Point]::new(0, 0)), ([System.Drawing.Point]::new(0, $h)), ([System.Drawing.Color]::FromArgb(255, 36, 40, 52)), ([System.Drawing.Color]::FromArgb(255, 16, 18, 24))
    $g.FillPath($bg, $path)
}

foreach ($d in @(@{ N = 'mdpi'; S = 48 }, @{ N = 'hdpi'; S = 72 }, @{ N = 'xhdpi'; S = 96 }, @{ N = 'xxhdpi'; S = 144 }, @{ N = 'xxxhdpi'; S = 192 })) {
    $dir = Join-Path $res "mipmap-$($d.N)"; New-Item -ItemType Directory -Force $dir | Out-Null
    $bmp = New-Object System.Drawing.Bitmap $d.S, $d.S
    $g = [System.Drawing.Graphics]::FromImage($bmp); $g.SmoothingMode = 'AntiAlias'; $g.Clear([System.Drawing.Color]::Transparent)
    New-Bg $g $d.S $d.S ($d.S * 0.22)
    Draw-Arches $g 0 0 ($d.S / 256.0)
    $g.Dispose(); $bmp.Save((Join-Path $dir 'ic_launcher.png'), [System.Drawing.Imaging.ImageFormat]::Png); $bmp.Dispose()
}

# Баннер Android TV: значок и название на графитовом фоне.
$dir = Join-Path $res 'drawable-xhdpi'; New-Item -ItemType Directory -Force $dir | Out-Null
$bmp = New-Object System.Drawing.Bitmap 320, 180
$g = [System.Drawing.Graphics]::FromImage($bmp); $g.SmoothingMode = 'AntiAlias'; $g.TextRenderingHint = 'AntiAliasGridFit'
New-Bg $g 320 180 0
Draw-Arches $g 22 40 (100 / 256.0)
$font = New-Object System.Drawing.Font('Segoe UI Semibold', 34, [System.Drawing.FontStyle]::Regular, [System.Drawing.GraphicsUnit]::Pixel)
$g.DrawString('Tunnel', $font, [System.Drawing.Brushes]::White, 132, 62)
$g.Dispose(); $bmp.Save((Join-Path $dir 'banner.png'), [System.Drawing.Imaging.ImageFormat]::Png); $bmp.Dispose()
Write-Host 'Значки Android готовы'
