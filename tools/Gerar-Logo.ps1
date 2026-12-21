# Gera o logo do HexaDraw (hexágono verde com "HD" no centro) em PNG e o ícone .ico.
# Uso: pwsh tools\Gerar-Logo.ps1
Add-Type -AssemblyName System.Drawing
$ErrorActionPreference = 'Stop'
$assets = Join-Path $PSScriptRoot '..\src\HexaDraw\Assets'
New-Item -ItemType Directory -Force $assets | Out-Null

function New-LogoBitmap([int]$size) {
    $bmp = New-Object System.Drawing.Bitmap $size, $size, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = 'AntiAlias'; $g.TextRenderingHint = 'AntiAliasGridFit'; $g.InterpolationMode = 'HighQualityBicubic'
    $g.Clear([System.Drawing.Color]::Transparent)

    $cx = $size / 2.0; $cy = $size / 2.0; $r = $size * 0.48
    # Hexágono com a ponta para cima e cantos arredondados (curvas entre os lados).
    $pts = 0..5 | ForEach-Object {
        $a = [Math]::PI / 180 * (60 * $_ - 90)
        New-Object System.Drawing.PointF ([float]($cx + $r * [Math]::Cos($a))), ([float]($cy + $r * [Math]::Sin($a)))
    }
    $path = New-Object System.Drawing.Drawing2D.GraphicsPath
    $k = 0.16
    for ($i = 0; $i -lt 6; $i++) {
        $p = $pts[$i]; $prev = $pts[($i + 5) % 6]; $next = $pts[($i + 1) % 6]
        $a1 = New-Object System.Drawing.PointF ([float]($p.X + ($prev.X - $p.X) * $k)), ([float]($p.Y + ($prev.Y - $p.Y) * $k))
        $a2 = New-Object System.Drawing.PointF ([float]($p.X + ($next.X - $p.X) * $k)), ([float]($p.Y + ($next.Y - $p.Y) * $k))
        if ($i -gt 0) { $path.AddLine($path.GetLastPoint(), $a1) }
        $path.AddBezier($a1, $p, $p, $a2)
    }
    $path.CloseFigure()

    $top = [System.Drawing.Color]::FromArgb(255, 0x2F, 0xB8, 0x6E)
    $bottom = [System.Drawing.Color]::FromArgb(255, 0x0E, 0x7A, 0x43)
    $brush = New-Object System.Drawing.Drawing2D.LinearGradientBrush (New-Object System.Drawing.PointF 0, 0), (New-Object System.Drawing.PointF 0, $size), $top, $bottom
    $g.FillPath($brush, $path)

    # Anel interno sutil (o "anel aromático"), só nos tamanhos maiores.
    if ($size -ge 48) {
        $ringPen = New-Object System.Drawing.Pen ([System.Drawing.Color]::FromArgb(60, 255, 255, 255)), ([float]($size * 0.022))
        $ri = $r * 0.74
        $inner = 0..5 | ForEach-Object {
            $a = [Math]::PI / 180 * (60 * $_ - 90)
            New-Object System.Drawing.PointF ([float]($cx + $ri * [Math]::Cos($a))), ([float]($cy + $ri * [Math]::Sin($a)))
        }
        $g.DrawPolygon($ringPen, [System.Drawing.PointF[]]$inner)
    }

    # "HD" no centro.
    $fontName = 'Segoe UI Variable Display'
    if (-not ([System.Drawing.FontFamily]::Families | Where-Object Name -eq $fontName)) { $fontName = 'Segoe UI' }
    # O texto vira contorno e é centrado pelos limites reais das letras: DrawString deixa folga desigual e, em 16-32 px,
    # o "HD" ficava deslocado para a direita e para baixo na barra de tarefas.
    $family = New-Object System.Drawing.FontFamily $fontName
    $path = New-Object System.Drawing.Drawing2D.GraphicsPath
    $path.AddString('HD', $family, [int][System.Drawing.FontStyle]::Bold, [float]($size * 0.36), (New-Object System.Drawing.PointF 0, 0), [System.Drawing.StringFormat]::GenericTypographic)
    $b = $path.GetBounds()
    $m = New-Object System.Drawing.Drawing2D.Matrix
    $m.Translate([float]($cx - ($b.X + $b.Width / 2)), [float]($cy - ($b.Y + $b.Height / 2)))
    $path.Transform($m)
    $g.FillPath([System.Drawing.Brushes]::White, $path)
    $g.Dispose()
    return $bmp
}

$sizes = 16, 20, 24, 32, 40, 48, 64, 128, 256
$pngs = @{}
foreach ($s in $sizes) {
    $bmp = New-LogoBitmap $s
    $ms = New-Object System.IO.MemoryStream
    $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    $pngs[$s] = $ms.ToArray()
    if ($s -in 64, 256) { [IO.File]::WriteAllBytes((Join-Path $assets "logo-$s.png"), $pngs[$s]) }
    $bmp.Dispose()
}

# Ícone .ico com as imagens em PNG (aceito pelo Windows Vista em diante).
$out = New-Object System.IO.MemoryStream
$w = New-Object System.IO.BinaryWriter $out
$w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]$sizes.Count)
$offset = 6 + 16 * $sizes.Count
foreach ($s in $sizes) {
    $d = if ($s -ge 256) { 0 } else { $s }
    $w.Write([byte]$d); $w.Write([byte]$d); $w.Write([byte]0); $w.Write([byte]0)
    $w.Write([uint16]1); $w.Write([uint16]32)
    $w.Write([uint32]$pngs[$s].Length); $w.Write([uint32]$offset)
    $offset += $pngs[$s].Length
}
foreach ($s in $sizes) { $w.Write($pngs[$s]) }
$w.Flush()
[IO.File]::WriteAllBytes((Join-Path $assets 'hexadraw.ico'), $out.ToArray())
"Logo gerado em $assets"
