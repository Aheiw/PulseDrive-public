param([string]$Out = "$PSScriptRoot\..\artifacts\tests\Release", [string]$ImageDirectory)
$ErrorActionPreference = 'Stop'
if ([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA') { throw 'Use powershell.exe -STA.' }
Add-Type -AssemblyName PresentationFramework
$root = (Resolve-Path -LiteralPath $Out).Path
$null = [Reflection.Assembly]::LoadFrom((Join-Path $root 'PulseDrive.Core.dll'))
$null = [Reflection.Assembly]::LoadFrom((Join-Path $root 'PulseDrive.Windows.dll'))
$app = [Reflection.Assembly]::LoadFrom((Join-Path $root 'PulseDrive.exe'))
$binding = [Reflection.BindingFlags]'Public,NonPublic,Instance'
function New-OfflineWindow([string]$Name,[object[]]$Arguments) {
    $type = $app.GetType("PulseDrive.App.$Name", $true)
    $constructor = $type.GetConstructors($binding) | Where-Object { $_.GetParameters().Length -eq $Arguments.Length } | Select-Object -First 1
    $window = $constructor.Invoke($Arguments)
    $panel = $window.Content
    $size = [Windows.Size]::new(
        [Math]::Max($window.MinWidth,$window.Width), [Math]::Max(360,$window.Height - 40))
    $panel.Measure($size)
    $panel.Arrange([Windows.Rect]::new($size))
    if ($panel.ActualWidth -lt 100 -or $panel.ActualHeight -lt 100) { throw "Empty view $Name" }
    if ($ImageDirectory) {
        $null = New-Item -ItemType Directory -Path $ImageDirectory -Force
        $bitmap = [Windows.Media.Imaging.RenderTargetBitmap]::new(
            [int]$size.Width,[int]$size.Height,96,96,[Windows.Media.PixelFormats]::Pbgra32)
        $visual = [Windows.Media.DrawingVisual]::new()
        $context = $visual.RenderOpen()
        $background = $window.Background
        if (-not $background) { $background = [Windows.SystemColors]::WindowBrush }
        $context.DrawRectangle($background,$null,[Windows.Rect]::new($size))
        $context.DrawRectangle([Windows.Media.VisualBrush]::new($panel),$null,[Windows.Rect]::new($size))
        $context.Close()
        $bitmap.Render($visual)
        $encoder = [Windows.Media.Imaging.PngBitmapEncoder]::new()
        $encoder.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($bitmap))
        $file = [IO.File]::Create((Join-Path $ImageDirectory "$Name.png"))
        try { $encoder.Save($file) } finally { $file.Dispose() }
    }
    Write-Host "PASS $Name"
    return $window
}
function Get-WindowField($Window, [string]$Name) {
    return $Window.GetType().GetField($Name,$binding).GetValue($Window)
}
# No Show/ShowDialog, Loaded handlers, HID enumeration, audio activation or tray registration.
$null = New-OfflineWindow 'MainWindow' @()
$mouse = New-OfflineWindow 'AtkProfileWindow' @($null,$null)
$tabs = Get-WindowField $mouse '_tabs'
if ($tabs.Items.Count -ne 6) { throw 'Unexpected editor tabs' }
$initialTab = $mouse.GetType().GetProperty('InitialTabIndex',$binding)
$selectTab = $mouse.GetType().GetMethod('SelectInitialTab',$binding)
foreach ($index in 0..5) {
    $initialTab.SetValue($mouse,$index,$null)
    $null = $selectTab.Invoke($mouse,@())
    if ($tabs.SelectedIndex -ne $index) { throw "Mouse editor route failed for tab $index" }
}
foreach ($tab in $tabs.Items) {
    $tabs.SelectedItem = $tab
    $tab.Content.Measure([Windows.Size]::new(660,380))
    if ($tab.Content.DesiredSize.Height -le 0) { throw 'Mouse editor page did not measure' }
}
$null = $mouse.GetType().GetMethod('Capture',$binding).Invoke($mouse,@())
$service = [PulseDrive.Core.Devices.Atk.DragonflyR1SeConfigurationService]::new(
    [PulseDrive.Windows.WindowsHidTransport]::new(),$root)
$null = New-OfflineWindow 'AtkMouseRecoveryWindow' @($service,$null)
$null = New-OfflineWindow 'F87MusicWindow' @($null,$null)
$null = New-OfflineWindow 'F87ProMacroWindow' @()
$temporary = Join-Path ([IO.Path]::GetTempPath()) ([Guid]::NewGuid().ToString('N'))
try {
    $library = [PulseDrive.Core.Devices.Aula.F87BoardLibrary]::new($temporary)
    $null = New-OfflineWindow 'F87BoardProfilesWindow' @($null,$null,$library)
}
finally {
    # The library constructor created this exact empty, unique test directory.
    if ([IO.Directory]::Exists($temporary)) { [IO.Directory]::Delete($temporary, $false) }
}
$led = [byte[]]::new(128)
$led[10] = 1
$led[126] = 90
$led[127] = 165
$palette = [byte[]]::new(512)
$palette[506] = 90
$palette[507] = 165
$settings = New-OfflineWindow 'F87WiredSettingsWindow' @($led,$palette)
$effect = Get-WindowField $settings '_effect'
foreach ($i in 0..19) { $effect.SelectedIndex = $i }
$effect.SelectedIndex = 1
$speed = Get-WindowField $settings '_speed'
$speed.SelectedIndex = 4
$effect.SelectedIndex = 2
$effect.SelectedIndex = 1
if ($speed.SelectedIndex -ne 4) { throw 'Effect change discarded edited speed' }
$slot = Get-WindowField $settings '_paletteSlot'
$rgb = Get-WindowField $settings '_rgb'
foreach ($i in 0..90) {
    $slot.SelectedIndex = $i
    $rgb.Text = 'AC1E04'
}
$result = $settings.GetType().GetProperty('Palette',$binding).GetValue($settings,$null)
if ($result[21] -ne 172 -or $result[293] -ne 4 -or $result[294] -ne 0) { throw 'Palette edit failed' }
Write-Host 'PASS 20 effects, 91 palette slots, 6 mouse pages'
$static = [Reflection.BindingFlags]'NonPublic,Static'
$recorder = $app.GetType('PulseDrive.App.GlobalKeyboardRecorder',$true)
$keyName = $recorder.GetMethod('GetMacroKey',$static)
$keys = @(
    @(0x10,0x2A,0,'LShift',0xE1), @(0x10,0x36,0,'RShift',0xE5),
    @(0x11,0,0,'LCtrl',0xE0), @(0x11,0,1,'RCtrl',0xE4),
    @(0x12,0,0,'LAlt',0xE2), @(0x12,0,1,'RAlt',0xE6),
    @(0x5B,0,0,'LWin',0xE3), @(0x5C,0,0,'RWin',0xE7),
    @(0x0D,0,0,'Enter',0x28), @(0x0D,0,1,'NumEnter',0x58),
    @(0xBA,0,0,'Semicolon',0x33), @(0xBB,0,0,'Equal',0x2E),
    @(0xBC,0,0,'Comma',0x36), @(0xBD,0,0,'Minus',0x2D),
    @(0xBE,0,0,'Period',0x37), @(0xBF,0,0,'Slash',0x38),
    @(0xC0,0,0,'Grave',0x35), @(0xDB,0,0,'LeftBracket',0x2F),
    @(0xDC,0,0,'Backslash',0x31), @(0xDD,0,0,'RightBracket',0x30),
    @(0xDE,0,0,'Quote',0x34), @(0xE2,0,0,'BackslashIso',0x64),
    @(0x2C,0,0,'PrintScreen',0x46), @(0x91,0,0,'ScrollLock',0x47),
    @(0x13,0,0,'Pause',0x48), @(0x5D,0,0,'Application',0x65),
    @(0x6A,0,0,'NumMultiply',0x55), @(0x6B,0,0,'NumPlus',0x57),
    @(0x6D,0,0,'NumMinus',0x56), @(0x6E,0,0,'NumDecimal',0x63),
    @(0x6F,0,0,'NumDivide',0x54), @(0x90,0,0,'NumLock',0x53)
)
foreach ($i in 0..23) {
    $usage = if ($i -lt 12) { 0x3A + $i } elseif ($i -eq 12) { 0x68 } else { -1 }
    $keys += ,@((0x70 + $i),0,0,('F' + ($i + 1)),$usage)
}
foreach ($i in 0..9) { $keys += ,@((0x60 + $i),0,0,('Num' + $i),$(if ($i -eq 0) { 0x62 } else { 0x58 + $i })) }
foreach ($case in $keys) {
    $name = $keyName.Invoke($null,@([int]$case[0],[uint32]$case[1],[uint32]$case[2]))
    if ($name -ne $case[3]) {
        throw "Recorded key mapping failed: VK $($case[0]) -> $name, expected $($case[3])/$($case[4])"
    }
    if ($case[4] -lt 0) {
        $rejected = $false
        try { $null = [PulseDrive.Core.Profiles.F87ProWiredKeyAssignmentCodec]::MacroUsage($name) }
        catch [NotSupportedException] { $rejected = $true }
        if (-not $rejected) { throw "Unverified device usage accepted: $name" }
    }
    elseif ([PulseDrive.Core.Profiles.F87ProWiredKeyAssignmentCodec]::MacroUsage($name) -ne $case[4]) {
        throw "Recorded device usage failed: $name"
    }
}
if ($keyName.Invoke($null,@([int]0xFF,[uint32]0,[uint32]0))) { throw 'Unknown virtual key accepted' }
$physicalKey = $recorder.GetMethod('GetPhysicalKey',$static)
$leftShift = $physicalKey.Invoke($null,@([uint32]16,[uint32]0x2A,[uint32]0))
$rightShift = $physicalKey.Invoke($null,@([uint32]16,[uint32]0x36,[uint32]0))
$leftCtrl = $physicalKey.Invoke($null,@([uint32]17,[uint32]0x1D,[uint32]0))
$rightCtrl = $physicalKey.Invoke($null,@([uint32]17,[uint32]0x1D,[uint32]1))
if ($leftShift -eq $rightShift -or $leftCtrl -eq $rightCtrl) { throw 'Physical modifier identities collapsed' }
$mouse = $recorder.GetMethod('TryGetMouseAction',$static)
foreach ($case in @(@(0x201,0,0,'KeyDown'),@(0x202,0,0,'KeyUp'),@(0x204,0,1,'KeyDown'),
    @(0x205,0,1,'KeyUp'),@(0x207,0,2,'KeyDown'),@(0x208,0,2,'KeyUp'),
    @(0x20B,0x10000,3,'KeyDown'),@(0x20C,0x10000,3,'KeyUp'),
    @(0x20B,0x20000,4,'KeyDown'),@(0x20C,0x20000,4,'KeyUp'))) {
    $arguments = @([uint32]$case[0],[uint32]$case[1],[PulseDrive.Core.Profiles.F87MacroAction]::KeyDown,[int]0)
    if (-not $mouse.Invoke($null,$arguments) -or $arguments[2].ToString() -ne $case[3] -or $arguments[3] -ne $case[2]) {
        throw "Mouse transition decoding failed: $($case[0])"
    }
}
Write-Host "PASS $($keys.Count) keyboard mappings and 10 mouse transitions (no hooks installed)"
