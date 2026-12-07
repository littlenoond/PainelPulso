# Desenha o icone do Painel Pulso (quadrado noturno com a linha de pulso neon) e salva PainelPulso.ico
param([string]$Saida = (Join-Path $PSScriptRoot '..\PainelPulso.ico'))
Add-Type -AssemblyName System.Drawing

function Novo-Png([int]$lado) {
    $bmp = New-Object System.Drawing.Bitmap $lado, $lado
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = 'AntiAlias'
    $g.PixelOffsetMode = 'HighQuality'
    $g.Clear([System.Drawing.Color]::Transparent)
    $k = $lado / 256.0

    $r = New-Object System.Drawing.RectangleF (6 * $k), (6 * $k), (244 * $k), (244 * $k)
    $raio = 56 * $k
    $p = New-Object System.Drawing.Drawing2D.GraphicsPath
    $d = $raio * 2
    $p.AddArc($r.X, $r.Y, $d, $d, 180, 90)
    $p.AddArc($r.Right - $d, $r.Y, $d, $d, 270, 90)
    $p.AddArc($r.Right - $d, $r.Bottom - $d, $d, $d, 0, 90)
    $p.AddArc($r.X, $r.Bottom - $d, $d, $d, 90, 90)
    $p.CloseFigure()
    $fundo = New-Object System.Drawing.Drawing2D.LinearGradientBrush $r, ([System.Drawing.ColorTranslator]::FromHtml('#1A1050')), ([System.Drawing.ColorTranslator]::FromHtml('#0B0F2B')), 90
    $g.FillPath($fundo, $p)
    $borda = New-Object System.Drawing.Pen ([System.Drawing.Color]::FromArgb(200, 0xFF, 0x5C, 0xA8)), ([Math]::Max(1.0, 6 * $k))
    $g.DrawPath($borda, $p)

    $y = 140 * $k
    $pts = @(
        (New-Object System.Drawing.PointF (30 * $k), $y),
        (New-Object System.Drawing.PointF (84 * $k), $y),
        (New-Object System.Drawing.PointF (104 * $k), ($y - 22 * $k)),
        (New-Object System.Drawing.PointF (122 * $k), ($y + 16 * $k)),
        (New-Object System.Drawing.PointF (144 * $k), ($y - 78 * $k)),
        (New-Object System.Drawing.PointF (166 * $k), ($y + 56 * $k)),
        (New-Object System.Drawing.PointF (186 * $k), ($y - 8 * $k)),
        (New-Object System.Drawing.PointF (226 * $k), $y)
    )
    $faixa = New-Object System.Drawing.RectangleF (30 * $k), 0, (196 * $k), 10
    foreach ($camada in @(@(34, 60), @(22, 90), @(12, 255))) {
        $larg = [Math]::Max(1.2, $camada[0] * $k)
        $a = $camada[1]
        $lb = New-Object System.Drawing.Drawing2D.LinearGradientBrush $faixa, ([System.Drawing.Color]::FromArgb($a, 0xFF, 0x5C, 0xA8)), ([System.Drawing.Color]::FromArgb($a, 0x00, 0xF0, 0xFF)), 0
        $pen = New-Object System.Drawing.Pen $lb, $larg
        $pen.LineJoin = 'Round'; $pen.StartCap = 'Round'; $pen.EndCap = 'Round'
        $g.DrawLines($pen, [System.Drawing.PointF[]]$pts)
        $pen.Dispose(); $lb.Dispose()
    }
    $g.Dispose()
    $ms = New-Object System.IO.MemoryStream
    $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    $bmp.Dispose()
    return ,$ms.ToArray()
}

$tamanhos = @(16, 24, 32, 48, 64, 128, 256)
$imagens = @()
foreach ($t in $tamanhos) { $imagens += ,(Novo-Png $t) }

$fs = [System.IO.File]::Create([System.IO.Path]::GetFullPath($Saida))
$w = New-Object System.IO.BinaryWriter $fs
$w.Write([UInt16]0); $w.Write([UInt16]1); $w.Write([UInt16]$tamanhos.Count)
$offset = 6 + 16 * $tamanhos.Count
for ($i = 0; $i -lt $tamanhos.Count; $i++) {
    $t = $tamanhos[$i]; $dados = $imagens[$i]
    $w.Write([byte]($(if ($t -ge 256) { 0 } else { $t })))
    $w.Write([byte]($(if ($t -ge 256) { 0 } else { $t })))
    $w.Write([byte]0); $w.Write([byte]0)
    $w.Write([UInt16]1); $w.Write([UInt16]32)
    $w.Write([UInt32]$dados.Length); $w.Write([UInt32]$offset)
    $offset += $dados.Length
}
foreach ($dados in $imagens) { $w.Write([byte[]]$dados) }
$w.Close()
Write-Host "Icone salvo em $Saida"
