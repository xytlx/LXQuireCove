[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
if (![Environment]::Is64BitProcess -or [Threading.Thread]::CurrentThread.ApartmentState -ne 'STA') { throw 'Use x64 Windows PowerShell with -STA.' }
Push-Location -LiteralPath $PSScriptRoot
try {
    $framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
    $csc = Join-Path $framework 'csc.exe'
    Add-Type -AssemblyName WindowsBase,PresentationCore,PresentationFramework
    [void][IO.Directory]::CreateDirectory("$PSScriptRoot\bin")
    [xml]$svg = Get-Content -Raw -Encoding UTF8 -LiteralPath icon.svg
    $sizes = 16,24,32,48,64,128,256
    $images = foreach ($size in $sizes) {
        $visual = [Windows.Media.DrawingVisual]::new()
        $dc = $visual.RenderOpen()
        $dc.PushTransform([Windows.Media.ScaleTransform]::new($size/256,$size/256))
        foreach ($shape in $svg.svg.path) {
            $dc.DrawGeometry([Windows.Media.BrushConverter]::new().ConvertFromString($shape.fill),$null,[Windows.Media.Geometry]::Parse($shape.d))
        }
        $dc.Pop()
        $dc.Close()
        $bitmap = [Windows.Media.Imaging.RenderTargetBitmap]::new($size,$size,96,96,[Windows.Media.PixelFormats]::Pbgra32)
        $bitmap.Render($visual)
        $png = [Windows.Media.Imaging.PngBitmapEncoder]::new()
        $png.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($bitmap))
        $blob = [IO.MemoryStream]::new()
        $png.Save($blob)
        ,$blob.ToArray()
        $blob.Dispose()
    }
    $writer = [IO.BinaryWriter]::new([IO.File]::Create("$PSScriptRoot\bin\app.ico"))
    try {
        $writer.Write([uint16]0)
        $writer.Write([uint16]1)
        $writer.Write([uint16]$sizes.Count)
        $offset = 6 + 16*$sizes.Count
        for ($i=0; $i -lt $sizes.Count; $i++) {
            $side = $sizes[$i] % 256
            $writer.Write([byte[]]($side,$side,0,0))
            $writer.Write([uint16]1)
            $writer.Write([uint16]32)
            $writer.Write([int]$images[$i].Length)
            $writer.Write([int]$offset)
            $offset += $images[$i].Length
        }
        foreach ($data in $images) { $writer.Write([byte[]]$data) }
    } finally { $writer.Dispose() }
    $argsList = @('/nologo','/utf8output','/codepage:65001','/optimize+','/target:winexe','/platform:x64',
        '/out:bin\LXQuireCove.exe','/win32icon:bin\app.ico','/resource:bin\app.ico,app.ico',
        '/resource:icon.svg,icon.svg','/resource:src\Shelf.xaml,Shelf.xaml',
        "/lib:$framework\WPF",'/r:WindowsBase.dll,PresentationCore.dll,PresentationFramework.dll,System.Xaml.dll',
        '/r:System.Windows.Forms.dll,System.IO.Compression.dll,System.Xml.Linq.dll')
    $sources = Get-ChildItem -LiteralPath src -Filter '*.cs' -File | Sort-Object Name | ForEach-Object { 'src\'+$_.Name }
    & $csc @argsList @sources
    if ($LASTEXITCODE -ne 0) { throw 'Compilation failed.' }
    Write-Output 'Built bin\LXQuireCove.exe'
} finally { Pop-Location }
