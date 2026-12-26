param(
    [Parameter(Mandatory)][string]$Out,
    [Parameter(Mandatory)][string]$Views,
    [Parameter(Mandatory)][string]$Destination
)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName PresentationFramework,System.Drawing
$root = Split-Path -Parent $PSScriptRoot
$outDir = (Resolve-Path -LiteralPath $Out).Path
$viewsDir = (Resolve-Path -LiteralPath $Views).Path
$media = (New-Item -ItemType Directory -Path $Destination -Force).FullName
$receipt = Get-Content -LiteralPath (Join-Path $viewsDir 'render-receipt.json') -Raw -Encoding UTF8 | ConvertFrom-Json
$exe = Join-Path $outDir 'PulseDrive.exe'
if ((Get-FileHash -LiteralPath $exe).Hash -ne $receipt.ExecutableSHA256) { throw 'Wrong render receipt' }

$comparison = [Drawing.Bitmap]::new(2240,2200)
$g = [Drawing.Graphics]::FromImage($comparison)
$g.InterpolationMode = [Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
$g.TextRenderingHint = [Drawing.Text.TextRenderingHint]::AntiAliasGridFit
$font = [Drawing.Font]::new('Segoe UI',29,[Drawing.FontStyle]::Bold,[Drawing.GraphicsUnit]::Pixel)
try {
    $g.Clear([Drawing.Color]::FromArgb(209,212,219))
    $x = 26
    foreach ($side in @(@((Join-Path $root 'views'),'PulseDrive  /  V1'),@($viewsDir,'PulseDrive  /  V2'))) {
        $g.DrawString($side[1],$font,[Drawing.Brushes]::Black,$x,18)
        $y = 74
        foreach ($name in 'MainWindow-keyboard-00-default','MainWindow-mouse-selected-button-default','AtkProfileWindow-dpi-populated-wide') {
            $image = [Drawing.Image]::FromFile((Join-Path $side[0] "$name.png"))
            try {
                $height = [int]($image.Height * 1080 / $image.Width)
                $g.DrawImage($image,$x,$y,1080,$height)
                $y += $height + 24
            } finally { $image.Dispose() }
        }
        $x += 1108
    }
    $comparison.Save((Join-Path $media 'Comparison.png'),[Drawing.Imaging.ImageFormat]::Png)
} finally {
    $font.Dispose()
    $g.Dispose()
    $comparison.Dispose()
}

# Sample the detached keyboard at exact phases. Do not instantiate or load the main window.
$app = [Reflection.Assembly]::LoadFrom($exe)
$instance = [Reflection.BindingFlags]'Instance,Public,NonPublic'
$static = [Reflection.BindingFlags]'Static,Public,NonPublic'
$theme = $app.GetType('PulseDrive.App.DriverTheme',$true)
$theme.GetMethod('SetAppearanceMode',$static).Invoke($null,@('light',$false))
$stage = [Activator]::CreateInstance($app.GetType('PulseDrive.App.KeyboardStage',$true))
$stage.Background = [Windows.Media.Brushes]::White
$board = [Activator]::CreateInstance($app.GetType('PulseDrive.App.MainWindow+DevicePreviewElement',$true))
$board.IsKeyboard = $true
$null = $stage.Children.Add($board)
$lighting = $board.GetType().GetField('_keyboardLighting',$instance).GetValue($board)
$phase = $lighting.GetType().GetField('_phase',$instance)
$paint = $lighting.GetType().GetMethod('Paint',$instance)
$board.GetType().GetMethod('ConfigureKeyboardLightingPreview',$instance).Invoke($board,@(3,4,3,$null,$true))
$size = [Windows.Size]::new(1080,360)
foreach ($pass in 1..2) {
    $stage.Measure($size)
    $stage.Arrange([Windows.Rect]::new($size))
    $stage.UpdateLayout()
}
$gif = Join-Path $media 'Keyboard.gif'
$stream = [IO.File]::Open($gif,[IO.FileMode]::CreateNew)
try {
  foreach ($i in 0..47) {
    $phase.SetValue($lighting,[double]($i / 48.0))
    $paint.Invoke($lighting,@())
    $bitmap = [Windows.Media.Imaging.RenderTargetBitmap]::new(1080,360,96,96,[Windows.Media.PixelFormats]::Pbgra32)
    $bitmap.Render($stage)
    $cropped = [Windows.Media.Imaging.CroppedBitmap]::new($bitmap,[Windows.Int32Rect]::new(104,0,872,360))
    $palette = [Windows.Media.Imaging.BitmapPalette]::new($cropped,256)
    $indexed = [Windows.Media.Imaging.FormatConvertedBitmap]::new($cropped,[Windows.Media.PixelFormats]::Indexed8,$palette,0)
    $encoder = [Windows.Media.Imaging.GifBitmapEncoder]::new()
    $encoder.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($indexed))
    $buffer = [IO.MemoryStream]::new()
    try { $encoder.Save($buffer); $bytes = $buffer.ToArray() } finally { $buffer.Dispose() }
    # The framework encoder emits local palettes but strips animation extensions.
    if (($bytes[10] -band 128) -or $bytes[13] -ne 44 -or -not ($bytes[22] -band 128) -or $bytes[-1] -ne 59) {
        throw 'Unexpected GIF frame format'
    }
    if ($i -eq 0) {
        $stream.Write($bytes,0,13)
        $loop = [byte[]](@(33,255,11) + [Text.Encoding]::ASCII.GetBytes('NETSCAPE2.0') + @(3,1,0,0,0))
        $stream.Write($loop,0,$loop.Length)
    }
    $stream.Write([byte[]]@(33,249,4,4,10,0,0,0),0,8)
    $stream.Write($bytes,13,$bytes.Length - 14)
  }
  $stream.WriteByte(59)
} finally { $stream.Dispose() }
$reader = [Windows.Media.Imaging.GifBitmapDecoder]::new([Uri]::new($gif),
    [Windows.Media.Imaging.BitmapCreateOptions]::None,[Windows.Media.Imaging.BitmapCacheOption]::OnLoad)
if ($reader.Frames.Count -ne 48 -or $reader.Frames[1].Metadata.GetQuery('/grctlext/Delay') -ne 10) {
    throw 'Incorrect frame timing or count'
}
Write-Host 'PASS editor comparison and 48-frame detached keyboard preview'
