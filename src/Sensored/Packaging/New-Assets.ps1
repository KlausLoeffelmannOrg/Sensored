[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$assets = Join-Path $PSScriptRoot 'Assets'
[IO.Directory]::CreateDirectory($assets) | Out-Null

function New-SensoredBitmap([int]$Size) {
    $bitmap = [Drawing.Bitmap]::new($Size, $Size)
    $graphics = [Drawing.Graphics]::FromImage($bitmap)
    $paper = [Drawing.SolidBrush]::new([Drawing.Color]::FromArgb(245, 248, 255))
    $ink = [Drawing.SolidBrush]::new([Drawing.Color]::FromArgb(31, 76, 143))
    $font = [Drawing.Font]::new('Segoe UI', [single]($Size * 0.30), [Drawing.FontStyle]::Bold, [Drawing.GraphicsUnit]::Pixel)
    $format = [Drawing.StringFormat]::new()
    try {
        $graphics.SmoothingMode = [Drawing.Drawing2D.SmoothingMode]::AntiAlias
        $graphics.TextRenderingHint = [Drawing.Text.TextRenderingHint]::AntiAliasGridFit
        $graphics.Clear([Drawing.Color]::Transparent)
        $graphics.FillRectangle($ink, [single]($Size * 0.12), [single]($Size * 0.06), [single]($Size * 0.76), [single]($Size * 0.88))
        $graphics.FillRectangle($paper, [single]($Size * 0.17), [single]($Size * 0.11), [single]($Size * 0.66), [single]($Size * 0.78))
        $format.Alignment = [Drawing.StringAlignment]::Center
        $format.LineAlignment = [Drawing.StringAlignment]::Center
        $graphics.DrawString('S', $font, $ink, [Drawing.RectangleF]::new(0, 0, $Size, $Size), $format)
    }
    finally {
        $format.Dispose()
        $font.Dispose()
        $ink.Dispose()
        $paper.Dispose()
        $graphics.Dispose()
    }
    return ,$bitmap
}

foreach ($asset in @(
    @{ Name = 'StoreLogo'; Size = 50 },
    @{ Name = 'Square44x44Logo'; Size = 44 },
    @{ Name = 'Square150x150Logo'; Size = 150 }
)) {
    foreach ($scale in @(100, 125, 150, 200, 400)) {
        $size = [int][Math]::Round($asset.Size * $scale / 100, [MidpointRounding]::AwayFromZero)
        $bitmap = New-SensoredBitmap $size
        try {
            $bitmap.Save((Join-Path $assets "$($asset.Name).scale-$scale.png"), [Drawing.Imaging.ImageFormat]::Png)
        }
        finally { $bitmap.Dispose() }
    }
}

$images = @(
    foreach ($size in @(16, 20, 24, 32, 40, 48, 64, 256)) {
        $bitmap = New-SensoredBitmap $size
        $stream = [IO.MemoryStream]::new()
        try {
            $bitmap.Save($stream, [Drawing.Imaging.ImageFormat]::Png)
            [pscustomobject]@{ Size = $size; Bytes = $stream.ToArray() }
        }
        finally {
            $stream.Dispose()
            $bitmap.Dispose()
        }
    }
)
$file = [IO.File]::Create((Join-Path $assets 'Sensored.ico'))
$writer = [IO.BinaryWriter]::new($file)
try {
    $writer.Write([uint16]0)
    $writer.Write([uint16]1)
    $writer.Write([uint16]$images.Count)
    $offset = 6 + 16 * $images.Count
    foreach ($image in $images) {
        $dimension = if ($image.Size -eq 256) { 0 } else { $image.Size }
        $writer.Write([byte]$dimension)
        $writer.Write([byte]$dimension)
        $writer.Write([byte]0)
        $writer.Write([byte]0)
        $writer.Write([uint16]1)
        $writer.Write([uint16]32)
        $writer.Write([uint32]$image.Bytes.Length)
        $writer.Write([uint32]$offset)
        $offset += $image.Bytes.Length
    }
    foreach ($image in $images) { $writer.Write([byte[]]$image.Bytes) }
}
finally {
    $writer.Dispose()
    $file.Dispose()
}
Write-Output "Development artwork generated in $assets. Production branding still requires approval."
