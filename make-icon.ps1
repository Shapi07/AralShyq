# Rasterize the native vector mark for Windows without external packages.
$ErrorActionPreference='Stop'
Add-Type -AssemblyName PresentationCore, PresentationFramework
$dir=Join-Path $PSScriptRoot assets
[xml]$svg=Get-Content "$dir/AralShyq.svg" -Raw
$paths=$svg.svg.path
$gradient=$svg.svg.defs.linearGradient
$bg=[Windows.Media.LinearGradientBrush]::new([Windows.Media.Color]$gradient.stop[0].'stop-color',[Windows.Media.Color]$gradient.stop[1].'stop-color',[Windows.Point]::new(0,0),[Windows.Point]::new(.65,1))
$pen=[Windows.Media.Pen]::new([Windows.Media.Brush]$paths[1].stroke,[double]$paths[1].'stroke-width')
$pen.StartLineCap=$pen.EndLineCap='Round'
$pen.LineJoin='Round'
$dot=$svg.svg.circle
$frames=@()
foreach($size in 16,20,24,32,40,48,64,128,256,512){
    $v=[Windows.Media.DrawingVisual]::new()
    $dc=$v.RenderOpen()
    $dc.PushTransform([Windows.Media.ScaleTransform]::new($size/256,$size/256))
    $dc.DrawGeometry($bg,$null,[Windows.Media.Geometry]::Parse($paths[0].d))
    $dc.DrawGeometry($null,$pen,[Windows.Media.Geometry]::Parse($paths[1].d))
    $dc.DrawEllipse([Windows.Media.Brush]$dot.fill,$null,[Windows.Point]::new($dot.cx,$dot.cy),$dot.r,$dot.r)
    $dc.Pop()
    $dc.Close()
    $bitmap=[Windows.Media.Imaging.RenderTargetBitmap]::new($size,$size,96,96,[Windows.Media.PixelFormats]::Pbgra32)
    $bitmap.Render($v)
    $encoder=[Windows.Media.Imaging.PngBitmapEncoder]::new()
    $encoder.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($bitmap))
    $stream=[IO.MemoryStream]::new()
    $encoder.Save($stream)
    if($size -eq 512){[IO.File]::WriteAllBytes("$dir/AralShyq.png",$stream.ToArray())}
    else{$frames+=@{size=($size%256);data=$stream.ToArray()}}
    $stream.Dispose()
}
$out=[IO.BinaryWriter]::new([IO.File]::Create("$dir/AralShyq.ico"))
try {
    $out.Write([uint16]0); $out.Write([uint16]1); $out.Write([uint16]$frames.Count)
    $offset=6+16*$frames.Count
    foreach($frame in $frames){
        $out.Write([byte]$frame.size); $out.Write([byte]$frame.size); $out.Write([uint16]0)
        $out.Write([uint16]1); $out.Write([uint16]32)
        $out.Write([int]$frame.data.Length); $out.Write([int]$offset)
        $offset+=$frame.data.Length
    }
    foreach($frame in $frames){$out.Write([byte[]]$frame.data)}
}finally{$out.Dispose()}
