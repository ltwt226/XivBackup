param([string]$OutputPath = (Join-Path $PSScriptRoot 'XivBackup.ico'))
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

function New-IconImage([int]$Size) {
    $bitmap = [Drawing.Bitmap]::new($Size, $Size, [Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $graphics = [Drawing.Graphics]::FromImage($bitmap)
    try {
        $graphics.SmoothingMode = [Drawing.Drawing2D.SmoothingMode]::AntiAlias
        $graphics.ScaleTransform($Size / 48.0, $Size / 48.0)
        $shape = [Drawing.Drawing2D.GraphicsPath]::new()
        try {
            $shape.AddArc(0, 0, 26, 26, 180, 90)
            $shape.AddArc(22, 0, 26, 26, 270, 90)
            $shape.AddArc(22, 22, 26, 26, 0, 90)
            $shape.AddArc(0, 22, 26, 26, 90, 90)
            $shape.CloseFigure()
            $fill = [Drawing.Drawing2D.LinearGradientBrush]::new(
                [Drawing.Rectangle]::new(0, 0, 48, 48),
                [Drawing.ColorTranslator]::FromHtml('#514BC6'), [Drawing.ColorTranslator]::FromHtml('#8276E8'), 35)
            try { $graphics.FillPath($fill, $shape) } finally { $fill.Dispose() }
        } finally { $shape.Dispose() }
        $pen = [Drawing.Pen]::new([Drawing.Color]::White, 2.1)
        try {
            $pen.LineJoin = [Drawing.Drawing2D.LineJoin]::Round
            $pen.StartCap = $pen.EndCap = [Drawing.Drawing2D.LineCap]::Round
            $graphics.DrawPolygon($pen, [Drawing.PointF[]]@(
                [Drawing.PointF]::new(11,19), [Drawing.PointF]::new(24,12),
                [Drawing.PointF]::new(37,19), [Drawing.PointF]::new(24,26)))
            foreach ($y in @(25,31)) {
                $graphics.DrawLines($pen, [Drawing.PointF[]]@(
                    [Drawing.PointF]::new(11,$y), [Drawing.PointF]::new(24,($y+7)), [Drawing.PointF]::new(37,$y)))
            }
        } finally { $pen.Dispose() }
        $stream = [IO.MemoryStream]::new()
        try { $bitmap.Save($stream, [Drawing.Imaging.ImageFormat]::Png); return ,$stream.ToArray() }
        finally { $stream.Dispose() }
    } finally { $graphics.Dispose(); $bitmap.Dispose() }
}

$sizes = @(16, 32, 48, 256)
$images = @($sizes | ForEach-Object { ,(New-IconImage $_) })
$file = [IO.File]::Create($OutputPath)
$writer = [IO.BinaryWriter]::new($file)
try {
    $writer.Write([uint16]0); $writer.Write([uint16]1); $writer.Write([uint16]$sizes.Count)
    $offset = 6 + 16 * $sizes.Count
    for ($i = 0; $i -lt $sizes.Count; $i++) {
        $dimension = if ($sizes[$i] -eq 256) { 0 } else { $sizes[$i] }
        $writer.Write([byte]$dimension); $writer.Write([byte]$dimension)
        $writer.Write([byte]0); $writer.Write([byte]0); $writer.Write([uint16]1); $writer.Write([uint16]32)
        $writer.Write([uint32]$images[$i].Length); $writer.Write([uint32]$offset)
        $offset += $images[$i].Length
    }
    foreach ($image in $images) { $writer.Write([byte[]]$image) }
} finally { $writer.Dispose(); $file.Dispose() }
