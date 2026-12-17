using namespace System.Windows
using namespace System.Windows.Media
using namespace System.Windows.Media.Imaging

# Render the title-bar vector at each native Windows icon size, without external tools.
param([string]$Destination)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName PresentationCore,WindowsBase
[xml]$layout = Get-Content -Raw -Encoding UTF8 -LiteralPath "$PSScriptRoot\..\src\Main.xaml"
$mark = $layout.SelectSingleNode("//*[@*[local-name()='Name']='Mark']")
$mint = $layout.SelectSingleNode("//*[@*[local-name()='Key']='Mint']")
$geometry = [Geometry]::Parse($mark.Data)
$ink = [SolidColorBrush]::new([ColorConverter]::ConvertFromString($mint.Color))
$tile = [SolidColorBrush]::new([ColorConverter]::ConvertFromString($layout.Window.Background))
$sizes = @(16,20,24,32,40,48,64,96,128,256)
$frames = foreach ($size in $sizes) {
    $visual = [DrawingVisual]::new()
    $draw = $visual.RenderOpen()
    $scale = $size / 32.0
    $draw.PushTransform([ScaleTransform]::new($scale,$scale))
    $draw.DrawRoundedRectangle($tile,$null,[Rect]::new(0,0,32,32),7,7)
    $draw.PushTransform([TranslateTransform]::new(5,4))
    $pen = [Pen]::new($ink, $(if ($size -le 24) { 2.7 } else { 2.35 }))
    $pen.LineJoin = [PenLineJoin]::Round
    $pen.StartLineCap = $pen.EndLineCap = [PenLineCap]::Round
    $draw.DrawGeometry($null,$pen,$geometry)
    $draw.Pop()
    $draw.Pop()
    $draw.Close()
    $bitmap = [RenderTargetBitmap]::new($size,$size,96,96,[PixelFormats]::Pbgra32)
    $bitmap.Render($visual)
    $encoder = [PngBitmapEncoder]::new()
    $encoder.Frames.Add([BitmapFrame]::Create($bitmap))
    $stream = [IO.MemoryStream]::new()
    $encoder.Save($stream)
    [pscustomobject]@{ Size=$size; Png=$stream.ToArray() }
    $stream.Dispose()
}

# ICONDIR followed by 16-byte ICONDIRENTRY records and their PNG payloads.
$writer = [IO.BinaryWriter]::new([IO.File]::Create($Destination))
try {
    $writer.Write([uint16]0)
    $writer.Write([uint16]1)
    $writer.Write([uint16]$frames.Count)
    $offset = 6 + 16 * $frames.Count
    foreach ($frame in $frames) {
        $dimension = [byte]($frame.Size % 256)
        $writer.Write([byte[]]@($dimension,$dimension,0,0))
        $writer.Write([uint16]1)
        $writer.Write([uint16]32)
        $writer.Write([int]$frame.Png.Length)
        $writer.Write([int]$offset)
        $offset += $frame.Png.Length
    }
    foreach ($frame in $frames) { $writer.Write([byte[]]$frame.Png) }
} finally { $writer.Dispose() }
