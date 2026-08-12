param(
    [Parameter(Mandatory = $true)]
    [string] $OutputPath
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

$sizes = @(16, 20, 24, 32, 40, 48, 64, 128, 256)
$images = [System.Collections.Generic.List[object]]::new()

foreach ($size in $sizes) {
    $bitmap = [System.Drawing.Bitmap]::new($size, $size, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $graphics = [System.Drawing.Graphics]::FromImage($bitmap)
    $graphics.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $graphics.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
    $graphics.Clear([System.Drawing.Color]::Transparent)
    $scale = $size / 256.0
    $graphics.ScaleTransform($scale, $scale)

    $tile = [System.Drawing.Drawing2D.GraphicsPath]::new()
    $tile.AddArc(10, 10, 52, 52, 180, 90)
    $tile.AddArc(194, 10, 52, 52, 270, 90)
    $tile.AddArc(194, 194, 52, 52, 0, 90)
    $tile.AddArc(10, 194, 52, 52, 90, 90)
    $tile.CloseFigure()
    $tileBrush = [System.Drawing.Drawing2D.LinearGradientBrush]::new(
        [System.Drawing.PointF]::new(22, 18),
        [System.Drawing.PointF]::new(232, 238),
        [System.Drawing.Color]::FromArgb(255, 21, 31, 57),
        [System.Drawing.Color]::FromArgb(255, 47, 36, 91)
    )
    $graphics.FillPath($tileBrush, $tile)

    $promptPen = [System.Drawing.Pen]::new([System.Drawing.Color]::FromArgb(245, 244, 247, 255), 18)
    $promptPen.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
    $promptPen.EndCap = [System.Drawing.Drawing2D.LineCap]::Round
    $promptPen.LineJoin = [System.Drawing.Drawing2D.LineJoin]::Round
    $promptBrush = [System.Drawing.SolidBrush]::new([System.Drawing.Color]::FromArgb(245, 244, 247, 255))
    $graphics.DrawLines($promptPen, [System.Drawing.PointF[]] @(
        [System.Drawing.PointF]::new(65, 83),
        [System.Drawing.PointF]::new(111, 128),
        [System.Drawing.PointF]::new(65, 173)
    ))
    $graphics.FillRectangle($promptBrush, 126, 159, 63, 18)

    $mark = [System.Drawing.Drawing2D.GraphicsPath]::new()
    $mark.StartFigure()
    $mark.AddBezier(190, 31, 194, 50, 207, 65, 228, 69)
    $mark.AddBezier(228, 69, 207, 73, 194, 88, 190, 107)
    $mark.AddBezier(190, 107, 186, 88, 173, 73, 152, 69)
    $mark.AddBezier(152, 69, 173, 65, 186, 50, 190, 31)
    $mark.CloseFigure()
    $markBrush = [System.Drawing.Drawing2D.LinearGradientBrush]::new(
        [System.Drawing.PointF]::new(157, 38),
        [System.Drawing.PointF]::new(222, 100),
        [System.Drawing.Color]::FromArgb(255, 29, 190, 255),
        [System.Drawing.Color]::FromArgb(255, 221, 87, 255)
    )
    $markBlend = [System.Drawing.Drawing2D.ColorBlend]::new(3)
    $markBlend.Colors = [System.Drawing.Color[]] @(
        [System.Drawing.Color]::FromArgb(255, 7, 142, 251),
        [System.Drawing.Color]::FromArgb(255, 99, 91, 238),
        [System.Drawing.Color]::FromArgb(255, 182, 90, 242)
    )
    $markBlend.Positions = [single[]] @(0, 0.48, 1)
    $markBrush.InterpolationColors = $markBlend
    $graphics.FillPath($markBrush, $mark)

    $markBrush.Dispose()
    $mark.Dispose()
    $promptBrush.Dispose()
    $promptPen.Dispose()
    $tileBrush.Dispose()
    $tile.Dispose()
    $graphics.Dispose()

    # Use classic 32-bit DIB frames rather than PNG-backed frames. Windows supports
    # both, but Start/Search still exercises compatibility parsers for large icons.
    $dib = [System.IO.MemoryStream]::new()
    $dibWriter = [System.IO.BinaryWriter]::new($dib)
    $dibWriter.Write([uint32] 40)
    $dibWriter.Write([int32] $size)
    $dibWriter.Write([int32] ($size * 2))
    $dibWriter.Write([uint16] 1)
    $dibWriter.Write([uint16] 32)
    $dibWriter.Write([uint32] 0)
    $dibWriter.Write([uint32] ($size * $size * 4))
    $dibWriter.Write([int32] 0)
    $dibWriter.Write([int32] 0)
    $dibWriter.Write([uint32] 0)
    $dibWriter.Write([uint32] 0)

    for ($y = $size - 1; $y -ge 0; $y--) {
        for ($x = 0; $x -lt $size; $x++) {
            $color = $bitmap.GetPixel($x, $y)
            $dibWriter.Write([byte] $color.B)
            $dibWriter.Write([byte] $color.G)
            $dibWriter.Write([byte] $color.R)
            $dibWriter.Write([byte] $color.A)
        }
    }

    $maskRowBytes = [int] ([Math]::Ceiling($size / 32.0) * 4)
    for ($y = $size - 1; $y -ge 0; $y--) {
        $mask = [byte[]]::new($maskRowBytes)
        for ($x = 0; $x -lt $size; $x++) {
            if ($bitmap.GetPixel($x, $y).A -lt 128) {
                $byteIndex = [int] [Math]::Floor($x / 8.0)
                $mask[$byteIndex] = $mask[$byteIndex] -bor (0x80 -shr ($x % 8))
            }
        }
        $dibWriter.Write($mask)
    }

    $dibWriter.Flush()
    $bitmap.Dispose()
    $images.Add([pscustomobject]@{ Size = $size; Bytes = $dib.ToArray() })
    $dibWriter.Dispose()
    $dib.Dispose()
}

$directory = Split-Path -Parent $OutputPath
[System.IO.Directory]::CreateDirectory($directory) | Out-Null
$stream = [System.IO.File]::Open($OutputPath, [System.IO.FileMode]::Create, [System.IO.FileAccess]::Write)
$writer = [System.IO.BinaryWriter]::new($stream)
try {
    $writer.Write([uint16] 0)
    $writer.Write([uint16] 1)
    $writer.Write([uint16] $images.Count)
    $offset = 6 + (16 * $images.Count)

    foreach ($image in $images) {
        $dimension = if ($image.Size -eq 256) { 0 } else { $image.Size }
        $writer.Write([byte] $dimension)
        $writer.Write([byte] $dimension)
        $writer.Write([byte] 0)
        $writer.Write([byte] 0)
        $writer.Write([uint16] 1)
        $writer.Write([uint16] 32)
        $writer.Write([uint32] $image.Bytes.Length)
        $writer.Write([uint32] $offset)
        $offset += $image.Bytes.Length
    }

    foreach ($image in $images) {
        $writer.Write([byte[]] $image.Bytes)
    }
}
finally {
    $writer.Dispose()
    $stream.Dispose()
}
