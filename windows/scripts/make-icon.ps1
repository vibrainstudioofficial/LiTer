# Generates windows\assets\liter.ico matching Android's ic_launcher_termul.xml (16, 32, 48, 256 px)
$ErrorActionPreference = "Stop"
Add-Type -AssemblyName System.Drawing

$WinDir  = Split-Path -Parent $PSScriptRoot
$OutDir  = Join-Path $WinDir "assets"
$OutIco  = Join-Path $OutDir "liter.ico"
New-Item -ItemType Directory -Force -Path $OutDir | Out-Null

function Render-IconPng([int]$size) {
    $bmp = New-Object System.Drawing.Bitmap($size, $size, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.Clear([System.Drawing.Color]::Transparent)

    $s = $size / 108.0

    # Background carbon dark #121216 with subtle rounded corners
    $bgBrush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(255, 18, 18, 22))
    $path = New-Object System.Drawing.Drawing2D.GraphicsPath
    $r = [float](14 * $s)
    $d = $r * 2
    $path.AddArc(0, 0, $d, $d, 180, 90)
    $path.AddArc($size - $d, 0, $d, $d, 270, 90)
    $path.AddArc($size - $d, $size - $d, $d, $d, 0, 90)
    $path.AddArc(0, $size - $d, $d, $d, 90, 90)
    $path.CloseFigure()
    $g.FillPath($bgBrush, $path)

    # Top terminal header bar #1B1C22
    $barBrush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(255, 27, 28, 34))
    $g.FillRectangle($barBrush, [float](10 * $s), [float](20 * $s), [float](88 * $s), [float](14 * $s))

    # Green prompt chevron '>' #50FA7B (matching Android ic_launcher_termul.xml)
    $greenBrush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(255, 80, 250, 123))
    $pts = [System.Drawing.PointF[]]@(
        (New-Object System.Drawing.PointF([float](24 * $s), [float](46 * $s))),
        (New-Object System.Drawing.PointF([float](46 * $s), [float](58 * $s))),
        (New-Object System.Drawing.PointF([float](24 * $s), [float](70 * $s))),
        (New-Object System.Drawing.PointF([float](24 * $s), [float](63 * $s))),
        (New-Object System.Drawing.PointF([float](35 * $s), [float](58 * $s))),
        (New-Object System.Drawing.PointF([float](24 * $s), [float](53 * $s)))
    )
    $g.FillPolygon($greenBrush, $pts)

    # White underscore cursor '_' #E4E6EB
    $whiteBrush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(255, 228, 230, 235))
    $g.FillRectangle($whiteBrush, [float](50 * $s), [float](64 * $s), [float](28 * $s), [float](7 * $s))

    $ms = New-Object System.IO.MemoryStream
    $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    $arr = $ms.ToArray()
    $ms.Dispose()
    $g.Dispose()
    $bmp.Dispose()
    $bgBrush.Dispose()
    $barBrush.Dispose()
    $greenBrush.Dispose()
    $whiteBrush.Dispose()
    return ,$arr
}

$sizes = @(16, 32, 48, 256)
$pngList = New-Object System.Collections.ArrayList
foreach ($sz in $sizes) { [void]$pngList.Add((Render-IconPng $sz)) }

# Write standard multi-image ICO container (PNG-encoded entries)
$fs = [System.IO.File]::Create($OutIco)
$bw = New-Object System.IO.BinaryWriter($fs)

$bw.Write([uint16]0)                 # Reserved
$bw.Write([uint16]1)                 # Type: Icon
$bw.Write([uint16]$sizes.Count)      # Image count

$offset = 6 + (16 * $sizes.Count)
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $sz = $sizes[$i]
    $data = $pngList[$i]
    $dim = 0
    if ($sz -ne 256) { $dim = $sz }
    $bw.Write([byte]$dim)
    $bw.Write([byte]$dim)
    $bw.Write([byte]0)               # Palette
    $bw.Write([byte]0)               # Reserved
    $bw.Write([uint16]1)             # Color planes
    $bw.Write([uint16]32)            # Bits per pixel
    $bw.Write([uint32]$data.Length)
    $bw.Write([uint32]$offset)
    $offset += $data.Length
}

foreach ($data in $pngList) {
    $bw.Write($data)
}

$bw.Close()
$fs.Close()
Write-Host "Generated $OutIco ($((Get-Item $OutIco).Length) bytes)"
