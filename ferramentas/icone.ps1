# Gera app.ico (16–256 px, PNG dentro do ICO): quadrado escuro arredondado, caminhão amarelo.
param([string]$Out = (Join-Path $PSScriptRoot '..\app.ico'))
Add-Type -AssemblyName System.Drawing

function New-Rounded([float]$x, [float]$y, [float]$w, [float]$h, [float]$r) {
    $p = [Drawing.Drawing2D.GraphicsPath]::new(); $d = 2 * $r
    $p.AddArc($x, $y, $d, $d, 180, 90); $p.AddArc($x + $w - $d, $y, $d, $d, 270, 90)
    $p.AddArc($x + $w - $d, $y + $h - $d, $d, $d, 0, 90); $p.AddArc($x, $y + $h - $d, $d, $d, 90, 90)
    $p.CloseFigure(); $p
}

function New-Png([int]$s) {
    $bmp = [Drawing.Bitmap]::new($s, $s); $g = [Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = 'AntiAlias'; $g.Clear([Drawing.Color]::Transparent)
    $k = $s / 256.0
    # fundo laranja vivo, carreta escura de perfil (cabine sobre o motor, virada para a esquerda)
    $bg = [Drawing.Drawing2D.LinearGradientBrush]::new([Drawing.Point]::new(0, 0), [Drawing.Point]::new(0, $s),
        [Drawing.Color]::FromArgb(255, 166, 40), [Drawing.Color]::FromArgb(222, 88, 0))
    $g.FillPath($bg, (New-Rounded 0 0 $s $s (52 * $k)))
    $dk = [Drawing.SolidBrush]::new([Drawing.Color]::FromArgb(18, 20, 27))
    $or = [Drawing.SolidBrush]::new([Drawing.Color]::FromArgb(255, 150, 30))
    $gl = [Drawing.SolidBrush]::new([Drawing.Color]::FromArgb(150, 200, 240))
    $g.FillPath($dk, (New-Rounded (100 * $k) (58 * $k) (136 * $k) (106 * $k) (8 * $k)))   # semirreboque
    $g.FillPath($dk, (New-Rounded (22 * $k) (70 * $k) (74 * $k) (104 * $k) (14 * $k)))   # cabine
    $g.FillPath($gl, (New-Rounded (30 * $k) (82 * $k) (50 * $k) (36 * $k) (6 * $k)))     # para-brisa
    $g.FillRectangle($dk, 20 * $k, 164 * $k, 216 * $k, 16 * $k)                          # chassi
    foreach ($cx in 56, 176, 210) {
        $g.FillEllipse($dk, ($cx - 24) * $k, 160 * $k, 48 * $k, 48 * $k)
        $g.FillEllipse($or, ($cx - 10) * $k, 174 * $k, 20 * $k, 20 * $k)
    }
    $g.Dispose()
    $ms = [IO.MemoryStream]::new(); $bmp.Save($ms, [Drawing.Imaging.ImageFormat]::Png); $bmp.Dispose()
    , $ms.ToArray()
}

$sizes = 16, 24, 32, 48, 64, 128, 256
$pngs = foreach ($s in $sizes) { , (New-Png $s) }
$f = [IO.BinaryWriter]::new([IO.File]::Create($Out))
$f.Write([uint16]0); $f.Write([uint16]1); $f.Write([uint16]$sizes.Count)
$off = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $s = $sizes[$i]; $b = if ($s -ge 256) { 0 } else { $s }
    $f.Write([byte]$b); $f.Write([byte]$b); $f.Write([byte]0); $f.Write([byte]0)
    $f.Write([uint16]1); $f.Write([uint16]32); $f.Write([uint32]$pngs[$i].Length); $f.Write([uint32]$off)
    $off += $pngs[$i].Length
}
foreach ($p in $pngs) { $f.Write($p) }
$f.Close()
"icone gerado: $Out"
