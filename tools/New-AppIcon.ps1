# Recompile the vector mark with PowerShell on Windows. The ICO is checked in
# so regular builds don't depend on the drawing tools.
using namespace System.Windows
using namespace System.Windows.Media
using namespace System.Windows.Media.Imaging
using namespace System.IO

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName WindowsBase, PresentationCore, PresentationFramework
$destination = Join-Path $PSScriptRoot '..\src\Assets'
$brand = [Markup.XamlReader]::Parse([File]::ReadAllText((Join-Path $destination 'Brand.xaml')))
$mark = $brand['MuseDeskMark']
$frames = [ordered]@{}
foreach ($size in 256,128,96,64,48,40,32,24,20,16) {
    $visual = [DrawingVisual]::new()
    $context = $visual.RenderOpen()
    $context.DrawImage($mark, [Rect]::new(0, 0, $size, $size))
    $context.Close()
    $bitmap = [RenderTargetBitmap]::new($size, $size, 96, 96, [PixelFormats]::Pbgra32)
    $bitmap.Render($visual)
    $png = [PngBitmapEncoder]::new()
    $png.Frames.Add([BitmapFrame]::Create($bitmap))
    $buffer = [MemoryStream]::new()
    try {
        $png.Save($buffer)
        $frames.Add($size, $buffer.ToArray())
    } finally { $buffer.Dispose() }
}

# ICONDIR and one 16-byte directory entry per PNG. Windows uses zero for 256.
$out = [BinaryWriter]::new([File]::Create((Join-Path $destination 'MuseDesk.ico')))
try {
    $out.Write([uint16]0)
    $out.Write([uint16]1)
    $out.Write([uint16]$frames.Count)
    $offset = 6 + 16 * $frames.Count
    foreach ($entry in $frames.GetEnumerator()) {
        $out.Write([byte]($entry.Key % 256))
        $out.Write([byte]($entry.Key % 256))
        $out.Write([uint16]0)
        $out.Write([uint16]1)
        $out.Write([uint16]32)
        $out.Write([uint32]$entry.Value.Length)
        $out.Write([uint32]$offset)
        $offset += $entry.Value.Length
    }
    foreach ($bytes in $frames.Values) { $out.Write([byte[]]$bytes) }
} finally { $out.Dispose() }
