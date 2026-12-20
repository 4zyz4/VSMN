# Generates src\VSMN.App\Assets\vsmn.ico (PNG-compressed multi-size ICO).
# Runs under Windows PowerShell 5.1 (System.Drawing).
param(
    [string]$OutFile = (Join-Path $PSScriptRoot '..\src\VSMN.App\Assets\vsmn.ico')
)

Add-Type -AssemblyName System.Drawing

function New-IconPng([int]$size) {
    $bmp = New-Object System.Drawing.Bitmap($size, $size, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
    $g.Clear([System.Drawing.Color]::FromArgb(255, 13, 16, 18))

    $s = $size / 256.0
    # Frame
    $framePen = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(255, 42, 48, 53), [Math]::Max(1.0, 4.0 * $s))
    $inset = 14 * $s
    $g.DrawRectangle($framePen, [single]$inset, [single]$inset, [single]($size - 2 * $inset), [single]($size - 2 * $inset))

    # Corner registration marks (accent)
    $markBrush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(255, 244, 237, 23))
    $m = [Math]::Max(2.0, 9.0 * $s)
    $p = 26 * $s
    if ($size -ge 32) {
        $g.FillRectangle($markBrush, [single]$p, [single]$p, [single]$m, [single]$m)
        $g.FillRectangle($markBrush, [single]($size - $p - $m), [single]$p, [single]$m, [single]$m)
        $g.FillRectangle($markBrush, [single]$p, [single]($size - $p - $m), [single]$m, [single]$m)
        $g.FillRectangle($markBrush, [single]($size - $p - $m), [single]($size - $p - $m), [single]$m, [single]$m)
    }

    # Angular "V"
    $penWidth = [single](34 * $s)
    $vPen = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(255, 244, 237, 23), $penWidth)
    $vPen.LineJoin = [System.Drawing.Drawing2D.LineJoin]::Miter
    $vPen.StartCap = [System.Drawing.Drawing2D.LineCap]::Flat
    $vPen.EndCap = [System.Drawing.Drawing2D.LineCap]::Flat
    $points = @(
        (New-Object System.Drawing.PointF([single](62 * $s), [single](66 * $s))),
        (New-Object System.Drawing.PointF([single](128 * $s), [single](190 * $s))),
        (New-Object System.Drawing.PointF([single](194 * $s), [single](66 * $s)))
    )
    $g.DrawLines($vPen, $points)

    # Small white signal bar over the right arm
    $whiteBrush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(235, 236, 238, 239))
    if ($size -ge 48) {
        $g.FillRectangle($whiteBrush, [single](176 * $s), [single](48 * $s), [single](26 * $s), [single](10 * $s))
        $g.FillRectangle($whiteBrush, [single](190 * $s), [single](66 * $s), [single](12 * $s), [single](12 * $s))
    }

    $ms = New-Object System.IO.MemoryStream
    $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    $bytes = $ms.ToArray()
    $g.Dispose(); $bmp.Dispose(); $ms.Dispose()
    $framePen.Dispose(); $markBrush.Dispose(); $vPen.Dispose(); $whiteBrush.Dispose()
    return ,$bytes
}

$sizes = @(256, 128, 64, 48, 32, 16)
$images = @()
foreach ($sz in $sizes) { $images += ,(New-IconPng $sz) }

$outDir = Split-Path -Parent $OutFile
if (-not (Test-Path $outDir)) { New-Item -ItemType Directory -Force $outDir | Out-Null }

$fs = [System.IO.File]::Create($OutFile)
$bw = New-Object System.IO.BinaryWriter($fs)
$bw.Write([uint16]0)          # reserved
$bw.Write([uint16]1)          # type: icon
$bw.Write([uint16]$sizes.Count)
$offset = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $sz = $sizes[$i]
    $bw.Write([byte]($(if ($sz -ge 256) { 0 } else { $sz })))
    $bw.Write([byte]($(if ($sz -ge 256) { 0 } else { $sz })))
    $bw.Write([byte]0)
    $bw.Write([byte]0)
    $bw.Write([uint16]1)
    $bw.Write([uint16]32)
    $bw.Write([uint32]$images[$i].Length)
    $bw.Write([uint32]$offset)
    $offset += $images[$i].Length
}
for ($i = 0; $i -lt $sizes.Count; $i++) { $bw.Write($images[$i]) }
$bw.Flush(); $fs.Close()
Write-Host "Wrote $OutFile ($((Get-Item $OutFile).Length) bytes)"
