Add-Type -AssemblyName PresentationCore, WindowsBase
$path = Join-Path $PSScriptRoot '..\assets\BeastHub.ico'
$entries = foreach ($size in 16,24,32,48,64,128,256) {
    $drawing = New-Object System.Windows.Media.DrawingVisual
    $dc = $drawing.RenderOpen()
    $dc.PushTransform([Windows.Media.ScaleTransform]::new($size/64,$size/64))
    $dc.DrawRoundedRectangle([Windows.Media.BrushConverter]::new().ConvertFromString('#15171B'),$null,[Windows.Rect]::new(0,0,64,64),14,14)
    $dc.DrawGeometry([Windows.Media.BrushConverter]::new().ConvertFromString('#9CEB68'), $null, [Windows.Media.Geometry]::Parse('F0 M18,12 H50 L55,18 52,28 45,32 49,36 46,46 38,52 H8 L15,28 H26 L22,42 H35 L38,36 H28 L31,27 H41 L43,22 H15 Z'))
    $dc.Pop()
    $dc.Close()
    $bitmap = [Windows.Media.Imaging.RenderTargetBitmap]::new($size,$size,96,96,[Windows.Media.PixelFormats]::Pbgra32)
    $bitmap.Render($drawing)
    $stream = [IO.MemoryStream]::new()
    $encoder = [Windows.Media.Imaging.PngBitmapEncoder]::new()
    $encoder.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($bitmap))
    $encoder.Save($stream)
    [pscustomobject]@{Size=$size; Bytes=$stream.ToArray()}
    $stream.Dispose()
}
$writer = [IO.BinaryWriter]::new([IO.File]::Create($path))
try {
    $writer.Write([int16]0); $writer.Write([int16]1); $writer.Write([int16]$entries.Count)
    $offset = 6+16*$entries.Count
    foreach ($entry in $entries) {
        $writer.Write([byte]($entry.Size%256)); $writer.Write([byte]($entry.Size%256))
        $writer.Write([int16]0); $writer.Write([int16]1); $writer.Write([int16]32)
        $writer.Write([int]$entry.Bytes.Length); $writer.Write([int]$offset)
        $offset += $entry.Bytes.Length
    }
    foreach ($entry in $entries) { $writer.Write([byte[]]$entry.Bytes) }
} finally { $writer.Dispose() }
