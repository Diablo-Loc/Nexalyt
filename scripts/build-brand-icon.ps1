#requires -Version 7.2
[CmdletBinding()]
param()
. (Join-Path $PSScriptRoot 'Common.ps1')
$root = Get-NexalytRoot
$target = Assert-NexalytWritePath -Root $root -Path (Join-Path $root 'src/Nexalyt.Desktop/Assets/Nexalyt.ico')
Add-Type -AssemblyName System.Drawing.Common
$images = [Collections.Generic.List[byte[]]]::new()
$sizes = @(16,24,32,48,64,128,256)
foreach ($size in $sizes) {
    $bitmap = [Drawing.Bitmap]::new($size,$size,[Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $graphics = [Drawing.Graphics]::FromImage($bitmap)
    try {
        $graphics.SmoothingMode = [Drawing.Drawing2D.SmoothingMode]::AntiAlias
        $graphics.ScaleTransform($size/256.0,$size/256.0)
        $graphics.Clear([Drawing.Color]::Transparent)
        # A single folded N: restrained cyan-to-violet ribbon, readable at16px.
        $path = [Drawing.Drawing2D.GraphicsPath]::new()
        $path.AddLines([Drawing.PointF[]]@([Drawing.PointF]::new(44,211),[Drawing.PointF]::new(80,46),[Drawing.PointF]::new(169,207),[Drawing.PointF]::new(210,42)))
        $brush = [Drawing.Drawing2D.LinearGradientBrush]::new([Drawing.PointF]::new(38,198),[Drawing.PointF]::new(219,49),[Drawing.Color]::FromArgb(0,233,232),[Drawing.Color]::FromArgb(171,68,255))
        $pen = [Drawing.Pen]::new($brush,35)
        $pen.StartCap=[Drawing.Drawing2D.LineCap]::Round; $pen.EndCap=[Drawing.Drawing2D.LineCap]::Round; $pen.LineJoin=[Drawing.Drawing2D.LineJoin]::Round
        try {$graphics.DrawPath($pen,$path)}finally{$pen.Dispose();$brush.Dispose();$path.Dispose()}
        $stream=[IO.MemoryStream]::new()
        try {$bitmap.Save($stream,[Drawing.Imaging.ImageFormat]::Png);$images.Add($stream.ToArray())}finally{$stream.Dispose()}
    } finally {$graphics.Dispose();$bitmap.Dispose()}
}
[void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($target))
$output=[IO.MemoryStream]::new()
$writer=[IO.BinaryWriter]::new($output)
try {
    $writer.Write([uint16]0);$writer.Write([uint16]1);$writer.Write([uint16]$sizes.Count)
    $offset=6+16*$sizes.Count
    for($i=0;$i -lt $sizes.Count;$i++) {
        $dimension=if($sizes[$i] -eq 256){0}else{$sizes[$i]}
        $writer.Write([byte]$dimension);$writer.Write([byte]$dimension);$writer.Write([byte]0);$writer.Write([byte]0)
        $writer.Write([uint16]1);$writer.Write([uint16]32);$writer.Write([uint32]$images[$i].Length);$writer.Write([uint32]$offset)
        $offset+=$images[$i].Length
    }
    foreach($bytes in $images){$writer.Write($bytes)}
    $writer.Flush();[IO.File]::WriteAllBytes($target,$output.ToArray())
} finally {$writer.Dispose();$output.Dispose()}
Write-Output 'Created original Nexalyt ribbon icon in7 native sizes.'
