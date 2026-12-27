# Gera o ícone dos arquivos .hxd: uma folha de papel com a ponta dobrada e o hexágono do HexaDraw no canto de baixo.
# Uso: pwsh tools\Gerar-Icone-Documento.ps1
Add-Type -AssemblyName System.Drawing
$ErrorActionPreference = 'Stop'
$assets = Join-Path $PSScriptRoot '..\src\HexaDraw\Assets'
New-Item -ItemType Directory -Force $assets | Out-Null

function Add-Hexagon($path, [float]$cx, [float]$cy, [float]$r) {
    $pts = 0..5 | ForEach-Object {
        $a = [Math]::PI / 180 * (60 * $_ - 90)
        New-Object System.Drawing.PointF ([float]($cx + $r * [Math]::Cos($a))), ([float]($cy + $r * [Math]::Sin($a)))
    }
    $k = 0.16
    for ($i = 0; $i -lt 6; $i++) {
        $p = $pts[$i]; $prev = $pts[($i + 5) % 6]; $next = $pts[($i + 1) % 6]
        $a1 = New-Object System.Drawing.PointF ([float]($p.X + ($prev.X - $p.X) * $k)), ([float]($p.Y + ($prev.Y - $p.Y) * $k))
        $a2 = New-Object System.Drawing.PointF ([float]($p.X + ($next.X - $p.X) * $k)), ([float]($p.Y + ($next.Y - $p.Y) * $k))
        if ($i -gt 0) { $path.AddLine($path.GetLastPoint(), $a1) }
        $path.AddBezier($a1, $p, $p, $a2)
    }
    $path.CloseFigure()
}

function New-DocBitmap([int]$size) {
    $bmp = New-Object System.Drawing.Bitmap $size, $size, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = 'AntiAlias'; $g.InterpolationMode = 'HighQualityBicubic'
    $g.Clear([System.Drawing.Color]::Transparent)
    $s = [float]$size

    # Folha: margens laterais maiores que as de cima e de baixo, como nos ícones de documento do Windows.
    $left = $s * 0.17; $right = $s * 0.83; $top = $s * 0.06; $bottom = $s * 0.94
    $fold = $s * 0.26                      # tamanho da ponta dobrada, no canto de cima à direita
    $sheet = New-Object System.Drawing.Drawing2D.GraphicsPath
    $sheet.AddLine($left, $top, [float]($right - $fold), $top)
    $sheet.AddLine([float]($right - $fold), $top, $right, [float]($top + $fold))
    $sheet.AddLine($right, [float]($top + $fold), $right, $bottom)
    $sheet.AddLine($right, $bottom, $left, $bottom)
    $sheet.CloseFigure()

    # Papel quase branco com um leve degradê, para não sumir no tema claro do Explorador.
    $brush = New-Object System.Drawing.Drawing2D.LinearGradientBrush `
        (New-Object System.Drawing.PointF 0, 0), (New-Object System.Drawing.PointF 0, $s), `
        ([System.Drawing.Color]::FromArgb(255, 255, 255, 255)), ([System.Drawing.Color]::FromArgb(255, 240, 244, 242))
    $g.FillPath($brush, $sheet)
    $pen = New-Object System.Drawing.Pen ([System.Drawing.Color]::FromArgb(255, 0xB6, 0xC2, 0xBC)), ([float][Math]::Max(1, $s * 0.025))
    $g.DrawPath($pen, $sheet)

    # A dobra: triângulo mais escuro no canto.
    $corner = New-Object System.Drawing.Drawing2D.GraphicsPath
    $corner.AddPolygon([System.Drawing.PointF[]]@(
        (New-Object System.Drawing.PointF ([float]($right - $fold)), $top),
        (New-Object System.Drawing.PointF ([float]($right - $fold)), ([float]($top + $fold))),
        (New-Object System.Drawing.PointF $right, ([float]($top + $fold)))))
    $g.FillPath((New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(255, 0xDC, 0xE6, 0xE1))), $corner)
    $g.DrawPath($pen, $corner)

    # Linhas de texto na parte de cima (só onde há espaço para elas aparecerem).
    if ($size -ge 32) {
        $line = New-Object System.Drawing.Pen ([System.Drawing.Color]::FromArgb(255, 0xC9, 0xD4, 0xCE)), ([float]($s * 0.028))
        foreach ($i in 0..2) {
            $y = [float]($top + $fold + $s * (0.09 + 0.085 * $i))
            $g.DrawLine($line, [float]($left + $s * 0.09), $y, [float]($right - $s * 0.09), $y)
        }
    }

    # Hexágono do HexaDraw embaixo, encostado na borda de baixo à direita.
    $r = $s * 0.235
    $cx = [float]($right - $r * 0.62); $cy = [float]($bottom - $r * 0.62)
    $hex = New-Object System.Drawing.Drawing2D.GraphicsPath
    Add-Hexagon $hex $cx $cy $r
    # Vão branco em volta, para o hexágono não encostar no papel nem na pasta atrás.
    $halo = New-Object System.Drawing.Pen ([System.Drawing.Color]::FromArgb(255, 255, 255, 255)), ([float][Math]::Max(1.5, $s * 0.06))
    $halo.LineJoin = 'Round'
    $g.DrawPath($halo, $hex)
    $green = New-Object System.Drawing.Drawing2D.LinearGradientBrush `
        (New-Object System.Drawing.PointF 0, ([float]($cy - $r))), (New-Object System.Drawing.PointF 0, ([float]($cy + $r))), `
        ([System.Drawing.Color]::FromArgb(255, 0x2F, 0xB8, 0x6E)), ([System.Drawing.Color]::FromArgb(255, 0x0E, 0x7A, 0x43))
    $g.FillPath($green, $hex)

    # "HD" dentro do hexágono, só onde cabe legível.
    if ($size -ge 32) {
        $fontName = 'Segoe UI Variable Display'
        if (-not ([System.Drawing.FontFamily]::Families | Where-Object Name -eq $fontName)) { $fontName = 'Segoe UI' }
        $family = New-Object System.Drawing.FontFamily $fontName
        $text = New-Object System.Drawing.Drawing2D.GraphicsPath
        $text.AddString('HD', $family, [int][System.Drawing.FontStyle]::Bold, [float]($r * 0.82), (New-Object System.Drawing.PointF 0, 0), [System.Drawing.StringFormat]::GenericDefault)
        $b = $text.GetBounds()
        $m = New-Object System.Drawing.Drawing2D.Matrix
        $m.Translate([float]($cx - ($b.X + $b.Width / 2)), [float]($cy - ($b.Y + $b.Height / 2)))
        $text.Transform($m)
        $g.FillPath([System.Drawing.Brushes]::White, $text)
    }
    $g.Dispose()
    return $bmp
}

$sizes = 16, 20, 24, 32, 40, 48, 64, 128, 256
$pngs = @{}
foreach ($s in $sizes) {
    $bmp = New-DocBitmap $s
    $ms = New-Object System.IO.MemoryStream
    $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    $pngs[$s] = $ms.ToArray()
    if ($s -eq 256) { [IO.File]::WriteAllBytes((Join-Path $assets 'documento-256.png'), $pngs[$s]) }
    $bmp.Dispose()
}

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
[IO.File]::WriteAllBytes((Join-Path $assets 'documento.ico'), $out.ToArray())
"Ícone do documento gerado em $assets"
