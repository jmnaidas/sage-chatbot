# Rebuild the original Chat Emblem ICO without downloaded artwork.
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Drawing
$iconPath=Join-Path (Split-Path $PSScriptRoot -Parent) 'src\Sage.Desktop\Assets\sage.ico'
$frames=@()
foreach($size in @(16,32,48,64,256)) {
    $bitmap=[Drawing.Bitmap]::new($size,$size)
    $graphics=[Drawing.Graphics]::FromImage($bitmap)
    $graphics.SmoothingMode=[Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $graphics.ScaleTransform($size/36.0,$size/36.0)
    $outline=[Drawing.Drawing2D.GraphicsPath]::new()
    $outline.AddArc(3,3,12,12,180,90);$outline.AddArc(21,3,12,12,270,90)
    $outline.AddArc(21,17,12,12,0,90);$outline.AddLine(27,29,16,29)
    $outline.AddLine(16,29,8,34);$outline.AddLine(8,34,8,28)
    $outline.AddArc(3,17,12,12,90,90);$outline.CloseFigure()
    $forest=[Drawing.SolidBrush]::new([Drawing.ColorTranslator]::FromHtml('#16483E'))
    $jade=[Drawing.SolidBrush]::new([Drawing.ColorTranslator]::FromHtml('#20B39A'))
    $mint=[Drawing.SolidBrush]::new([Drawing.ColorTranslator]::FromHtml('#8DF5D1'))
    $graphics.FillPath($forest,$outline)
    $graphics.FillPolygon($jade,[Drawing.PointF[]]@([Drawing.PointF]::new(18,7),[Drawing.PointF]::new(25,16),[Drawing.PointF]::new(18,25),[Drawing.PointF]::new(11,16)))
    $graphics.FillPolygon($mint,[Drawing.PointF[]]@([Drawing.PointF]::new(18,7),[Drawing.PointF]::new(18,25),[Drawing.PointF]::new(11,16)))
    $memory=[IO.MemoryStream]::new();$bitmap.Save($memory,[Drawing.Imaging.ImageFormat]::Png)
    $frames+=,[pscustomobject]@{Size=$size;Bytes=$memory.ToArray()}
    $memory.Dispose();$mint.Dispose();$jade.Dispose();$forest.Dispose();$outline.Dispose();$graphics.Dispose();$bitmap.Dispose()
}
$stream=[IO.File]::Create($iconPath);$writer=[IO.BinaryWriter]::new($stream)
try {
    $writer.Write([uint16]0);$writer.Write([uint16]1);$writer.Write([uint16]$frames.Count)
    $offset=6+16*$frames.Count
    foreach($frame in $frames){$dimension=if($frame.Size -eq 256){0}else{$frame.Size};$writer.Write([byte]$dimension);$writer.Write([byte]$dimension);$writer.Write([byte]0);$writer.Write([byte]0);$writer.Write([uint16]1);$writer.Write([uint16]32);$writer.Write([uint32]$frame.Bytes.Length);$writer.Write([uint32]$offset);$offset+=$frame.Bytes.Length}
    foreach($frame in $frames){$writer.Write([byte[]]$frame.Bytes)}
}finally{$writer.Dispose();$stream.Dispose()}
Write-Host 'Rebuilt the local Chat Emblem icon.'
