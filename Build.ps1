param([switch]$Run, [string]$OutputFolder = (Join-Path $PSScriptRoot 'dist'))

$ErrorActionPreference = 'Stop'
$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$compiler = Join-Path $framework 'csc.exe'
if (!(Test-Path -LiteralPath $compiler)) { throw 'The Windows .NET Framework 4.x compiler is missing.' }
$src = Join-Path $PSScriptRoot 'src'
New-Item -ItemType Directory -Path $OutputFolder -Force | Out-Null
$exe = Join-Path $OutputFolder 'GhostD.exe'

# Use the same vector drawing for Explorer, the studio and the notification area.
Add-Type -AssemblyName WindowsBase,PresentationCore,PresentationFramework
function Write-Icon($file) {
    $image = [Windows.Markup.XamlReader]::Parse([IO.File]::ReadAllText((Join-Path $src 'Mark.xaml')))
    $sizes = 16,24,32,48,64,128,256
    $writer = [IO.BinaryWriter]::new([IO.File]::Open($file,'CreateNew'))
    try {
        $writer.Write([uint16]0)
        $writer.Write([uint16]1)
        $writer.Write([uint16]$sizes.Count)
        $offset = 6 + 16 * $sizes.Count
        foreach ($size in $sizes) {
            $drawing = [Windows.Media.DrawingVisual]::new()
            $dc = $drawing.RenderOpen()
            $dc.DrawImage($image, [Windows.Rect]::new(0,0,$size,$size))
            $dc.Close()
            $bitmap = [Windows.Media.Imaging.RenderTargetBitmap]::new($size,$size,96,96,[Windows.Media.PixelFormats]::Pbgra32)
            $bitmap.Render($drawing)
            $encoder = [Windows.Media.Imaging.PngBitmapEncoder]::new()
            $encoder.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($bitmap))
            $png = [IO.MemoryStream]::new()
            $encoder.Save($png)
            $writer.Write([byte]($size % 256))
            $writer.Write([byte]($size % 256))
            $writer.Write([uint16]0)
            $writer.Write([uint16]1)
            $writer.Write([uint16]32)
            $writer.Write([int]$png.Length)
            $writer.Write([int]$offset)
            $entry = $writer.BaseStream.Position
            $writer.BaseStream.Position = $offset
            $writer.Write($png.ToArray())
            $offset += $png.Length
            $writer.BaseStream.Position = $entry
            $png.Dispose()
        }
    } finally { $writer.Dispose() }
}

$icon = Join-Path ([IO.Path]::GetTempPath()) ('GhostD-' + [guid]::NewGuid().ToString('N') + '.ico')
try {
    Write-Icon $icon
    $options = @('/nologo','/noconfig','/target:winexe','/platform:x64','/langversion:5','/codepage:65001',
        '/optimize+','/warnaserror',"/out:$exe","/win32icon:$icon","/win32manifest:$src\GhostD.manifest")
    $references = 'System','System.Core','System.Drawing','System.Windows.Forms','System.Xml','System.Xaml',
                  'System.IO.Compression','System.IO.Compression.FileSystem','System.Web','System.Web.Extensions',
                  'WPF\WindowsBase','WPF\PresentationCore','WPF\PresentationFramework'
    $options += $references | ForEach-Object { "/reference:$framework\$_.dll" }
    $options += Get-ChildItem -LiteralPath $src -File -Filter '*.xaml' | ForEach-Object {
        '/resource:' + $_.FullName + ',GhostD.' + $_.Name
    }
    $helper = Join-Path $src 'native\GhostDTaskbar-0.4.dll'
    if (!(Test-Path -LiteralPath $helper)) { throw 'The taskbar helper is missing. Run src\native\build.ps1 first.' }
    $options += '/resource:' + $helper + ',GhostD.native.GhostDTaskbar.dll'
    $web = Join-Path $src 'web'
    foreach ($name in 'Microsoft.Web.WebView2.Core.dll','Microsoft.Web.WebView2.Wpf.dll','WebView2Loader.dll','LICENSE.txt') {
        $file = Join-Path $web $name
        if (!(Test-Path -LiteralPath $file)) { throw "Missing WebView2 SDK file: $file" }
        $options += "/resource:$file,GhostD.web.$name"
        if ($name -like 'Microsoft.*.dll') { $options += "/reference:$file" }
    }
    $options += "/resource:$src\WallpaperShader.html,GhostD.WallpaperShader.html"
    $options += Get-ChildItem -LiteralPath $src -File -Recurse -Filter '*.cs' | ForEach-Object FullName
    $log = & $compiler @options 2>&1
    if ($LASTEXITCODE)
    {
        $log | ForEach-Object { Write-Output $_ }
        throw "Compilation failed ($LASTEXITCODE)."
    }
} finally {
    if (Test-Path -LiteralPath $icon) { Remove-Item -LiteralPath $icon }
}
Write-Output $exe
if ($Run) { Start-Process -FilePath $exe }
