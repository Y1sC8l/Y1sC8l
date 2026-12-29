$ErrorActionPreference="Stop"
Add-Type -AssemblyName System.Drawing
$images=@()
$sizes=16,24,32,48,64,128,256
foreach($size in $sizes) {
    $bmp = [Drawing.Bitmap]::new($size,$size)
    $g = [Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode='AntiAlias'
    $g.ScaleTransform($size/128.0,$size/128.0)
    $path=[Drawing.Drawing2D.GraphicsPath]::new()
    $path.AddArc(4,4,48,48,180,90)
    $path.AddArc(76,4,48,48,270,90)
    $path.AddArc(76,76,48,48,0,90)
    $path.AddArc(4,76,48,48,90,90)
    $path.CloseFigure()
    $green=[Drawing.Drawing2D.LinearGradientBrush]::new([Drawing.Point]::new(14,5),[Drawing.Point]::new(103,124),[Drawing.Color]::FromArgb(20,170,137),[Drawing.Color]::FromArgb(1,93,81))
    $g.FillPath($green,$path)
    $white=[Drawing.Pens]::White.Clone()
    $white.Width=7
    $white.LineJoin="Round"
    $g.DrawRectangle($white,26,30,76,68)
    $g.DrawLine($white,27,53,101,53)
    $g.DrawLine($white,27,75,101,75)
    $g.DrawLine($white,54,54,54,97)
    $g.FillRectangle([Drawing.SolidBrush]::new([Drawing.Color]::FromArgb(165,244,205)),30,34,69,15)
    $ms=[IO.MemoryStream]::new()
    $bmp.Save($ms,[Drawing.Imaging.ImageFormat]::Png)
    $images+=,($ms.ToArray())
    $ms.Dispose()
    $path.Dispose()
    $g.Dispose()
    $green.Dispose()
    $bmp.Dispose()
}
$writer=[IO.BinaryWriter]::new([IO.File]::Create((Join-Path (Get-Location) "work\app.ico")))
$writer.Write([uint16]0)
$writer.Write([uint16]1)
$writer.Write([uint16]$images.Count)
$offset=6+16*$images.Count
for($i=0;$i -lt $images.Count;$i++) {
    $writer.Write([byte]($sizes[$i]%256))
    $writer.Write([byte]($sizes[$i]%256))
    $writer.Write([uint16]0)
    $writer.Write([uint16]1)
    $writer.Write([uint16]32)
    $writer.Write([uint32]$images[$i].Length)
    $writer.Write([uint32]$offset)
    $offset+=$images[$i].Length
}
foreach($image in $images){$writer.Write([byte[]]$image)}
$writer.Dispose()

