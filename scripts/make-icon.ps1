# Рисует значок «Тоннеля» (две арки) и сохраняет Tonnel\Assets\tonnel.ico с размерами 16–256.
Add-Type -AssemblyName System.Drawing
$out = Join-Path $PSScriptRoot '..\Tonnel\Assets\tonnel.ico'
New-Item -ItemType Directory -Force (Split-Path $out) | Out-Null

function New-Png([int]$size) {
    $bmp = New-Object System.Drawing.Bitmap $size, $size
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = 'AntiAlias'
    $g.Clear([System.Drawing.Color]::Transparent)
    $s = $size / 256.0
    # Фон: скруглённый квадрат графитового цвета.
    $r = 56 * $s
    $path = New-Object System.Drawing.Drawing2D.GraphicsPath
    $path.AddArc(0, 0, 2 * $r, 2 * $r, 180, 90)
    $path.AddArc($size - 2 * $r, 0, 2 * $r, 2 * $r, 270, 90)
    $path.AddArc($size - 2 * $r, $size - 2 * $r, 2 * $r, 2 * $r, 0, 90)
    $path.AddArc(0, $size - 2 * $r, 2 * $r, 2 * $r, 90, 90)
    $path.CloseFigure()
    $bg = New-Object System.Drawing.Drawing2D.LinearGradientBrush ([System.Drawing.Point]::new(0, 0)), ([System.Drawing.Point]::new(0, $size)), ([System.Drawing.Color]::FromArgb(255, 36, 40, 52)), ([System.Drawing.Color]::FromArgb(255, 16, 18, 24))
    $g.FillPath($bg, $path)
    # Внешняя арка — белая, внутренняя — тёплая коралловая.
    $w = [Math]::Max(1.5, 22 * $s)
    foreach ($arch in @(@{ X = 56; W = 144; Top = 52; C = [System.Drawing.Color]::FromArgb(255, 245, 246, 250) }, @{ X = 96; W = 64; Top = 112; C = [System.Drawing.Color]::FromArgb(255, 255, 138, 92) })) {
        $pen = New-Object System.Drawing.Pen $arch.C, $w
        $pen.StartCap = 'Round'; $pen.EndCap = 'Round'
        $p = New-Object System.Drawing.Drawing2D.GraphicsPath
        $x = $arch.X * $s; $wd = $arch.W * $s; $top = $arch.Top * $s; $bottom = 204 * $s
        $p.AddLine($x, $bottom, $x, $top + $wd / 2)
        $p.AddArc($x, $top, $wd, $wd, 180, 180)
        $p.AddLine($x + $wd, $top + $wd / 2, $x + $wd, $bottom)
        $g.DrawPath($pen, $p)
    }
    $g.Dispose()
    $ms = New-Object System.IO.MemoryStream
    $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    $bmp.Dispose()
    , $ms.ToArray()
}

$sizes = 16, 24, 32, 48, 64, 128, 256
$pngs = foreach ($sz in $sizes) { , (New-Png $sz) }
$fs = [IO.File]::Create($out)
$bw = New-Object IO.BinaryWriter $fs
$bw.Write([uint16]0); $bw.Write([uint16]1); $bw.Write([uint16]$sizes.Count)
$offset = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $sz = $sizes[$i]; $len = $pngs[$i].Length
    $bw.Write([byte]($(if ($sz -ge 256) { 0 } else { $sz }))); $bw.Write([byte]($(if ($sz -ge 256) { 0 } else { $sz })))
    $bw.Write([byte]0); $bw.Write([byte]0); $bw.Write([uint16]1); $bw.Write([uint16]32)
    $bw.Write([uint32]$len); $bw.Write([uint32]$offset)
    $offset += $len
}
foreach ($p in $pngs) { $bw.Write($p) }
$bw.Close()
Write-Host "Значок: $out"
