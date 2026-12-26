param([string]$Out = "$PSScriptRoot\..\artifacts\tests\Release", [string]$ImageDirectory)
$ErrorActionPreference = 'Stop'
if ([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA') { throw 'Use powershell.exe -STA.' }
Add-Type -AssemblyName PresentationFramework
$app = [Reflection.Assembly]::LoadFrom((Resolve-Path (Join-Path $Out 'PulseDrive.exe')).Path)
$instance = [Reflection.BindingFlags]'Instance,NonPublic,Public'
$static = [Reflection.BindingFlags]'Static,NonPublic,Public'
$theme = $app.GetType('PulseDrive.App.DriverTheme',$true)
$theme.GetMethod('SetAppearanceMode',$static).Invoke($null,@('light',$false))
$hub = $app.GetType('PulseDrive.App.HubReveal',$true)
$mark = $hub.GetMethod('Mark',$static)
$request = $hub.GetMethod('Request',$instance)
$clockField = $hub.GetField('_clock',$instance)
$pendingField = $hub.GetField('_pending',$instance)
$detachField = $hub.GetField('_detach',$instance)
$dispatcher = [Windows.Threading.Dispatcher]::CurrentDispatcher
function Flush-Layout {
    $dispatcher.Invoke([Windows.Threading.DispatcherPriority]::ApplicationIdle,[Action]{})
}
function Wait-Frame([int]$Milliseconds) {
    $frame = [Windows.Threading.DispatcherFrame]::new()
    $timer = [Windows.Threading.DispatcherTimer]::new()
    $timer.Interval = [TimeSpan]::FromMilliseconds($Milliseconds)
    $timer.add_Tick({ $frame.Continue = $false })
    $timer.Start()
    try { [Windows.Threading.Dispatcher]::PushFrame($frame) } finally { $timer.Stop() }
}
function Test-Idle($Reveal) {
    if ($clockField.GetValue($Reveal) -or $pendingField.GetValue($Reveal) -or
        $detachField.GetValue($Reveal).Count -ne 0) { throw 'Reveal retained pending work or clocks' }
}
function Save-Frame($Visual, [string]$Name) {
    if (-not $ImageDirectory) { return }
    $null = New-Item -ItemType Directory -Path $ImageDirectory -Force
    $bitmap = [Windows.Media.Imaging.RenderTargetBitmap]::new(
        [int]$Visual.ActualWidth,[int]$Visual.ActualHeight,96,96,[Windows.Media.PixelFormats]::Pbgra32)
    $bitmap.Render($Visual)
    $encoder = [Windows.Media.Imaging.PngBitmapEncoder]::new()
    $encoder.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($bitmap))
    $file = [IO.File]::Open((Join-Path $ImageDirectory "$Name.png"),[IO.FileMode]::CreateNew)
    try { $encoder.Save($file) } finally { $file.Dispose() }
}
function Click-Option($Bar, [int]$Index) {
    $Bar.Children[$Index].RaiseEvent([Windows.RoutedEventArgs]::new([Windows.Controls.Button]::ClickEvent))
}
function Test-Indicator($Bar,[int]$Index) {
    $thumb = $Bar.Children[$Bar.Children.Count - 1].Children[0]
    $button = $Bar.Children[$Index]
    $goal = $button.TranslatePoint([Windows.Point]::new(0,0),$Bar)
    $actual = $thumb.TranslatePoint([Windows.Point]::new(0,0),$Bar)
    if (($actual - $goal).Length -gt .5 -or $thumb.ActualWidth -ne $button.ActualWidth -or
        $thumb.ActualHeight -ne $button.ActualHeight -or $thumb.RenderTransform.HasAnimatedProperties) {
        throw "Indicator position $actual did not settle on button $Index at $goal"
    }
}

# Only the isolated visual controls get Loaded. No application window, device discovery or input hooks.
$parameters = [Windows.Interop.HwndSourceParameters]::new('PulseDrive motion fixture',1024,520)
$parameters.WindowStyle = 0
$source = [Windows.Interop.HwndSource]::new($parameters)
try {
    $homeType = $app.GetType('PulseDrive.App.DeviceHome',$true)
    foreach ($skip in @($false,$true)) {
        $deviceHome = $homeType.GetConstructors($instance)[0].Invoke(@($null,$null,$null))
        $intro = $homeType.GetField('_intro',$instance).GetValue($deviceHome)
        $pulse = $homeType.GetField('_pulse',$instance).GetValue($deviceHome)
        $cards = $homeType.GetField('_devices',$instance).GetValue($deviceHome)
        $mouseTile = $homeType.GetField('_mouse',$instance).GetValue($deviceHome)
        $keyTile = $homeType.GetField('_keyboard',$instance).GetValue($deviceHome)
        $source.RootVisual = $deviceHome
        Flush-Layout
        if ([Windows.SystemParameters]::ClientAreaAnimation) {
            if ($intro.Visibility -ne 'Visible' -or $cards.Visibility -ne 'Collapsed' -or
                -not $pulse.Children[0].RenderTransform.HasAnimatedProperties) {
                throw 'Launch timeline did not start'
            }
            if ($skip) {
                $intro.RaiseEvent([Windows.RoutedEventArgs]::new([Windows.Controls.Button]::ClickEvent))
                if (-not $mouseTile.HasAnimatedProperties -or
                    -not $keyTile.RenderTransform.HasAnimatedProperties) { throw 'Card entrance missing' }
                $deviceHome.Visibility = 'Collapsed'
                if ($mouseTile.HasAnimatedProperties -or $keyTile.RenderTransform.HasAnimatedProperties) {
                    throw 'Hidden home retained an entrance clock'
                }
                $deviceHome.Visibility = 'Visible'
                foreach ($i in 1..4) { $homeType.GetMethod('Enter',$instance).Invoke($deviceHome,@()) }
                Wait-Frame 450
            } else {
                Wait-Frame 1450
            }
        }
        if ($intro.Visibility -ne 'Collapsed' -or $cards.Visibility -ne 'Visible' -or
            $intro.HasAnimatedProperties) { throw 'Launch did not clear its overlay' }
        foreach ($bar in $pulse.Children) {
            if ($bar.RenderTransform.HasAnimatedProperties -or $bar.RenderTransform.ScaleY -ne 1) {
                throw 'Launch retained a pulse clock'
            }
        }
        foreach ($card in @($mouseTile,$keyTile)) {
            if ($card.HasAnimatedProperties -or $card.RenderTransform.HasAnimatedProperties -or
                $card.Opacity -ne 1 -or $card.RenderTransform.Y -ne 0) {
                throw 'Device card retained an entrance offset'
            }
        }
        $source.RootVisual = $null
        Flush-Layout
    }
    Write-Host 'PASS device launch completion, skip, hide and rapid card re-entry'
    $hostPanel = [Activator]::CreateInstance($app.GetType('PulseDrive.App.KeyboardStage',$true))
    $hostPanel.Background = [Windows.Media.Brushes]::White
    $preview = [Activator]::CreateInstance($app.GetType('PulseDrive.App.MainWindow+DevicePreviewElement',$true))
    $preview.IsKeyboard = $true
    $keys = $preview.GetType().GetField('_keyboardCanvas',$instance).GetValue($preview).Children
    if ($keys.Count -ne 87) { throw 'Missing keyboard rows' }
    $null = $hostPanel.Children.Add($preview)
    $reveal = $hub.GetConstructors($instance)[0].Invoke(@($hostPanel))
    $request.Invoke($reveal,@($true))
    Test-Idle $reveal
    $source.RootVisual = $hostPanel
    Flush-Layout
    if (-not $hostPanel.IsLoaded -or -not $hostPanel.IsVisible) { throw 'Missing presentation source' }
    $request.Invoke($reveal,@($true))
    Flush-Layout
    if (-not [Windows.SystemParameters]::ClientAreaAnimation) {
        Test-Idle $reveal
        Write-Host 'PASS system motion disabled; animation playback checks skipped'
        return
    }
    $clock = $clockField.GetValue($reveal)
    if (-not $clock -or $clock.Children.Count -ne 6 -or $clock.NaturalDuration.TimeSpan.TotalMilliseconds -ne 390) {
        throw "Expected six shared keyboard row tracks over 390ms, got $($clock.Children.Count), $($clock.NaturalDuration)"
    }
    $clock.Controller.Pause()
    Flush-Layout
    foreach ($time in @(0,90,240)) {
        $clock.Controller.SeekAlignedToLastTick([TimeSpan]::FromMilliseconds($time),[Windows.Media.Animation.TimeSeekOrigin]::BeginTime)
        $first = $keys[0].Opacity
        $last = $keys[$keys.Count - 1].Opacity
        if (($time -eq 0 -and [Math]::Abs($first - .38) -gt .001) -or
            ($time -gt 0 -and ($first -le $last -or $first -ge 1)) -or
            ($time -eq 90 -and [Math]::Abs($last - .38) -gt .001)) {
            throw "Unexpected key opacity at $time ms: first=$first last=$last"
        }
        Save-Frame $hostPanel "Keyboard-$time"
        Write-Host ("PASS keyboard {0}ms first={1:F3} last={2:F3}" -f $time,$first,$last)
    }
    # Resume takes effect on a WPF tick, which may be delayed by the synchronous PNG renders.
    $resumeWait = [Diagnostics.Stopwatch]::StartNew()
    $clock.Controller.Resume()
    while ($clockField.GetValue($reveal) -and $resumeWait.ElapsedMilliseconds -lt 900) {
        Wait-Frame 20
    }
    $resumeWait.Stop()
    if ($clockField.GetValue($reveal)) {
        throw "Keyboard reveal did not finish after $($resumeWait.ElapsedMilliseconds)ms: time=$($clock.CurrentTime) paused=$($clock.IsPaused) state=$($clock.CurrentState)"
    }
    Test-Idle $reveal
    foreach ($key in $keys) {
        if ($key.Opacity -ne 1 -or $key.HasAnimatedProperties) { throw 'Residual key animation' }
    }
    Save-Frame $hostPanel 'Keyboard-settled'
    Write-Host "PASS keyboard reveal resumed and cleared in $($resumeWait.ElapsedMilliseconds)ms"
    $keyChrome = $keys[0].Template.FindName('AtkKeyChrome',$keys[0])
    $keyState = $app.GetType('PulseDrive.App.F87ProKeyboardLayoutWindow').GetField(
        'AtkKeyMotionStateProperty',$static).GetValue($null)
    $keyChrome.SetValue($keyState,1)
    Wait-Frame 165
    if ($keyChrome.RenderTransform.Children[1].Y -ne -1) { throw 'Missing key hover lift' }
    $keyChrome.SetValue($keyState,2)
    Wait-Frame 165
    if ($keyChrome.RenderTransform.Children[0].ScaleX -ne .98 -or
        $keyChrome.RenderTransform.Children[1].Y -ne 0) { throw 'Key press failed to settle' }
    foreach ($state in @(0,1,2,0)) { $keyChrome.SetValue($keyState,$state) }
    Wait-Frame 165
    if ($keyChrome.RenderTransform.Children[0].ScaleX -ne 1 -or
        $keyChrome.RenderTransform.Children[1].Y -ne 0) { throw 'Key retained a stale press' }
    Write-Host 'PASS key hover, press and rapid release'
    $configure = $preview.GetType().GetMethod('ConfigureKeyboardLightingPreview',$instance)
    $lighting = $preview.GetType().GetField('_keyboardLighting',$instance).GetValue($preview)
    $animationTimer = $lighting.GetType().GetField('_timer',$instance).GetValue($lighting)
    $configure.Invoke($preview,@(3,4,2,$null,$false))
    $startColor = $keys[0].BorderBrush.Color
    Save-Frame $hostPanel 'Lighting-rainbow'
    Wait-Frame 200
    if (-not $animationTimer.IsEnabled -or $keys[0].BorderBrush.Color -eq $startColor) {
        throw 'Visible rainbow did not animate the keycaps'
    }
    $configure.Invoke($preview,@(3,4,2,$null,$true))
    $pausedColor = $keys[0].BorderBrush.Color
    Wait-Frame 100
    if ($animationTimer.IsEnabled -or $keys[0].BorderBrush.Color -ne $pausedColor) {
        throw 'Pause did not hold the current frame'
    }
    $configure.Invoke($preview,@(7,3,1,$null,$false))
    $preview.Visibility = 'Collapsed'
    Flush-Layout
    if ($animationTimer.IsEnabled) { throw 'Hidden keyboard retained a lighting timer' }
    $preview.Visibility = 'Visible'
    Flush-Layout
    if (-not $animationTimer.IsEnabled) { throw 'Showing keyboard did not resume lighting' }
    $configure.Invoke($preview,@(1,4,1,$null,$false))
    if ($animationTimer.IsEnabled) { throw 'Static lighting kept running' }
    $configure.Invoke($preview,@(0,4,1,$null,$false))
    if ($keys[0].Background -isnot [Windows.Media.SolidColorBrush] -or $animationTimer.IsEnabled) {
        throw 'Lighting off did not restore the keycaps'
    }
    $configure.Invoke($preview,@(3,4,2,$null,$false))
    $hostPanel.Children.Clear()
    Flush-Layout
    if ($animationTimer.IsEnabled) { throw 'Unloaded keyboard retained a lighting timer' }
    Write-Host 'PASS animated lighting, pause/resume, static/off and visibility/unload cleanup'
    $stack = [Windows.Controls.StackPanel]::new()
    $null = $hostPanel.Children.Add($stack)
    foreach ($i in 0..25) {
        $tile = [Windows.Controls.Border]::new()
        $tile.Height = 14
        $tile.RenderTransform = [Windows.Media.ScaleTransform]::new(1.05,1)
        $mark.Invoke($null,@($tile,[int]0))
        $null = $stack.Children.Add($tile)
    }
    Flush-Layout
    $firstTile = $stack.Children[0]
    $prior = $firstTile.RenderTransform
    foreach ($i in 1..10) { $request.Invoke($reveal,@($false)) }
    Flush-Layout
    $clock = $clockField.GetValue($reveal)
    if ($clock.Children.Count -ne 48 -or $clock.NaturalDuration.TimeSpan.TotalMilliseconds -ne 360 -or
        $stack.Children[24].HasAnimatedProperties) { throw 'Incorrect normal stagger budget or target cap' }
    $clock.Controller.Pause()
    Flush-Layout
    $clock.Controller.SeekAlignedToLastTick([TimeSpan]::FromMilliseconds(50),[Windows.Media.Animation.TimeSeekOrigin]::BeginTime)
    if ($firstTile.Opacity -le .08 -or $firstTile.Opacity -ge 1) { throw 'Normal reveal did not advance' }
    $wheel = [Windows.Input.MouseWheelEventArgs]::new([Windows.Input.Mouse]::PrimaryDevice,0,120)
    $wheel.RoutedEvent = [Windows.UIElement]::PreviewMouseWheelEvent
    $firstTile.RaiseEvent($wheel)
    $clock.Controller.Resume()
    Wait-Frame 40
    if ($clock.Controller.SpeedRatio -lt 3.4 -and $clockField.GetValue($reveal)) {
        throw "Wheel failed to accelerate reveal: time=$($clock.CurrentTime), speed=$($clock.Controller.SpeedRatio)"
    }
    Wait-Frame 180
    Test-Idle $reveal
    if (-not [Object]::ReferenceEquals($prior,$firstTile.RenderTransform)) { throw 'Lost prior transform' }
    $request.Invoke($reveal,@($false))
    $hostPanel.RaiseEvent($wheel)
    Flush-Layout
    Test-Idle $reveal
    foreach ($i in 0..25) { $mark.Invoke($null,@($stack.Children[$i],[int]3)) }
    $request.Invoke($reveal,@($true))
    Flush-Layout
    $clock = $clockField.GetValue($reveal)
    if ($clock.NaturalDuration.TimeSpan.TotalMilliseconds -ne 480) { throw 'Keyboard phase budget is not 480ms' }
    $clock.Controller.Pause()
    Flush-Layout
    $clock.Controller.SeekAlignedToLastTick([TimeSpan]::FromMilliseconds(216),[Windows.Media.Animation.TimeSeekOrigin]::BeginTime)
    if ([Math]::Abs($firstTile.Opacity - .2) -gt .001) { throw 'Phase 3 started before 216ms' }
    $clock.Controller.SeekAlignedToLastTick([TimeSpan]::FromMilliseconds(240),[Windows.Media.Animation.TimeSeekOrigin]::BeginTime)
    if ($firstTile.Opacity -le .2 -or [Math]::Abs($stack.Children[25].Opacity - .2) -gt .001) {
        throw 'Keyboard phases did not stagger and clamp'
    }
    $enter = $theme.GetMethod('EnterPage',$static)
    foreach ($i in 1..6) {
        $enter.Invoke($null,@($stack,[bool]($i % 2)))
        $request.Invoke($reveal,@($false))
        Flush-Layout
        $translations = @($stack.RenderTransform.Children | Where-Object { $_ -is [Windows.Media.TranslateTransform] })
        if ($translations.Count -ne 1) { throw 'Stacked page translations' }
    }
    $hostPanel.Visibility = 'Collapsed'
    Test-Idle $reveal
    $hostPanel.Visibility = 'Visible'
    $request.Invoke($reveal,@($false))
    Flush-Layout
    $source.RootVisual = $null
    Flush-Layout
    Test-Idle $reveal
    if ($firstTile.HasAnimatedProperties -or $firstTile.Opacity -ne 1 -or
        $stack.HasAnimatedProperties -or $stack.Opacity -ne 1 -or
        $translations[0].HasAnimatedProperties -or $translations[0].X -ne 0 -or
        -not [Object]::ReferenceEquals($prior,$firstTile.RenderTransform)) { throw 'Unload left animation state' }
    Write-Host 'PASS shared clocks, rapid replacement, wheel response, page reversal, hiding and unloading'

    # Mount just the tab content with a null service and endpoint. Never load the window.
    $profileType = $app.GetType('PulseDrive.App.AtkProfileWindow',$true)
    $profile = $profileType.GetConstructors($instance)[0].Invoke(@($null,$null))
    $tabs = $profileType.GetField('_tabs',$instance).GetValue($profile)
    $tabReveal = $profileType.GetField('_reveal',$instance).GetValue($profile)
    $tabs.Parent.Children.Remove($tabs)
    $source.RootVisual = $tabs
    Flush-Layout
    if ($profile.IsLoaded -or -not $clockField.GetValue($tabReveal)) { throw 'Initial detached DPI reveal did not start' }
    $presenter = $tabs.Template.FindName('PART_SelectedContentHost',$tabs)
    foreach ($index in @(3,4,3,0,2,1)) {
        $tabs.SelectedIndex = $index
        if (-not $presenter.HasAnimatedProperties) { throw "No standalone page animation for $index" }
        Flush-Layout
        if ($index -eq 1) { Test-Idle $tabReveal }
        elseif (-not $clockField.GetValue($tabReveal)) { throw "Page $index did not reveal" }
    }
    Wait-Frame 280
    if ($presenter.HasAnimatedProperties -or $presenter.Opacity -ne 1) { throw 'A tab switch left the presenter hidden' }
    $source.RootVisual = $null
    Flush-Layout
    Test-Idle $tabReveal
    $profileType.GetMethod('SetEmbeddedMode',$instance).Invoke($profile,@($true))
    $source.RootVisual = $tabs
    Flush-Layout
    $tabs.SelectedIndex = 4
    Flush-Layout
    $presenter = $tabs.Template.FindName('PART_SelectedContentHost',$tabs)
    if ($presenter.HasAnimatedProperties -or -not $clockField.GetValue($tabReveal)) {
        throw 'Embedded mouse content duplicated the shell animation or lost its feature reveal'
    }
    $source.RootVisual = $null
    Flush-Layout
    Test-Idle $tabReveal
    Write-Host 'PASS actual offline DPI, performance, parameter, macro and key tab switches'

    $layoutType = $app.GetType('PulseDrive.App.F87ProKeyboardLayoutWindow')
    $layout = [Activator]::CreateInstance($layoutType)
    $layoutPanel = $layout.Content
    $layout.Content = $null
    $layers = $layoutPanel.Children[1]
    $boardKeys = $layoutType.GetField('_keyButtons',$instance).GetValue($layout)
    $source.RootVisual = $layoutPanel
    Flush-Layout
    if ($layout.IsLoaded -or -not $boardKeys[1].HasAnimatedProperties -or -not $boardKeys[87].HasAnimatedProperties) {
        throw 'Standalone keyboard did not animate its first mount'
    }
    $layers.SelectedIndex = 1
    Flush-Layout
    if ($boardKeys[1].HasAnimatedProperties -or $boardKeys[87].Opacity -ne 1) { throw 'Hidden keyboard retained its clock' }
    $fnKeys = $layoutType.GetField('_fn1Buttons',$instance).GetValue($layout)
    if (-not $fnKeys[87].HasAnimatedProperties) { throw 'Missing FN1 first mount' }
    Wait-Frame 550
    if ($fnKeys[87].HasAnimatedProperties -or $fnKeys[87].Opacity -ne 1) { throw 'FN1 animation failed to settle' }
    $layers.SelectedIndex = 0
    Flush-Layout
    if ($boardKeys[1].HasAnimatedProperties) { throw 'Reused KEY layer replayed an initial mount' }
    $source.RootVisual = $null
    Flush-Layout
    Write-Host 'PASS standalone KeyboardBox first mount, interrupted KEY/FN1 switch and reuse'

    # A hidden parent can keep the same layer loaded while toggling its visibility.
    $deferred = [Activator]::CreateInstance($layoutType)
    $panel = $deferred.Content
    $deferred.Content = $null
    $panel.Visibility = 'Hidden'
    $layerKeys = $layoutType.GetField('_keyButtons',$instance).GetValue($deferred)
    $board = $layerKeys[1].Parent
    $source.RootVisual = $panel
    Flush-Layout
    if (-not $board.IsLoaded -or $board.IsVisible -or $layerKeys[1].HasAnimatedProperties) {
        throw 'Hidden KeyboardBox must load without starting its entrance'
    }
    $panel.Visibility = 'Visible'
    $panel.Visibility = 'Hidden'
    Flush-Layout
    if ($layerKeys[1].HasAnimatedProperties) { throw 'Hidden board retained a queued reveal' }
    $panel.Visibility = 'Visible'
    Flush-Layout
    if (-not $layerKeys[1].HasAnimatedProperties -or -not $layerKeys[87].HasAnimatedProperties) {
        throw 'KeyboardBox skipped first visible entrance after a hidden load'
    }
    $panel.Visibility = 'Hidden'
    $panel.Visibility = 'Visible'
    Flush-Layout
    if ($layerKeys[1].HasAnimatedProperties -or $layerKeys[87].Opacity -ne 1) {
        throw 'Showing an interrupted KeyboardBox replayed or retained its entrance'
    }
    $fnKeys = $layoutType.GetField('_fn1Buttons',$instance).GetValue($deferred)
    $fnBoard = $fnKeys[1].Parent
    $width = $fnBoard.Width
    $fnBoard.Width = 0
    $panel.Children[1].SelectedIndex = 1
    Flush-Layout
    if (-not $fnBoard.IsVisible -or $fnBoard.ActualWidth -ne 0 -or $fnKeys[1].HasAnimatedProperties) {
        throw 'A zero-width layer must wait for layout'
    }
    $fnBoard.Width = $width
    Flush-Layout
    if (-not $fnKeys[87].HasAnimatedProperties) { throw 'FN1 missed its first non-empty layout' }
    $source.RootVisual = $null
    Flush-Layout
    if ($fnKeys[87].HasAnimatedProperties) { throw 'Delayed FN1 entrance survived unload' }
    Write-Host 'PASS hidden keyboard load, cancelled queue, immediate re-show and zero-width FN1'

    $bar = $profileType.GetMethod('SegmentBar',$instance).Invoke($profile,@(
        [string[]]@('A','B','C','D'),[int]0,$null,$null,$null,$null))
    $bar.Width = 320
    $bar.VerticalAlignment = 'Top'
    $source.RootVisual = $bar
    Flush-Layout
    Test-Indicator $bar 0
    Click-Option $bar 3
    Wait-Frame 85
    $slide = $bar.Children[4].Children[0].RenderTransform
    if (-not $slide.HasAnimatedProperties -or $slide.X -le 1 -or $slide.X -ge 241) { throw 'Missing horizontal slide' }
    $bar.Width = 160
    Flush-Layout
    Test-Indicator $bar 3
    if ($slide.Y -lt 30) { throw 'Reflow failed to move indicator to second row' }
    foreach ($index in @(0,2,3,1)) { Click-Option $bar $index }
    Wait-Frame 450
    Test-Indicator $bar 1
    Click-Option $bar 2
    $source.RootVisual = $null
    Flush-Layout
    if ($slide.HasAnimatedProperties) { throw 'Segment animation survived unloading' }
    Write-Host 'PASS live 300ms segments, same-size row wrap, rapid retarget and unload'

    $calls = [Collections.Generic.List[string]]::new()
    $accept = [Action[Nullable[int]]]{ param($value) $calls.Add('applied') }
    $cancel = [Action]{ $calls.Add('cancelled') }
    $picker = $app.GetType('PulseDrive.App.DpiColorPicker').GetConstructors($instance)[0].Invoke(
        @($null,$accept,$cancel))
    $picker.VerticalAlignment = 'Center'
    $source.RootVisual = $picker
    Flush-Layout
    $theme.GetMethod('EnterMenu',$static).Invoke($null,@($picker))
    $escape = [Windows.Input.KeyEventArgs]::new([Windows.Input.Keyboard]::PrimaryDevice,$source,0,[Windows.Input.Key]::Escape)
    $escape.RoutedEvent = [Windows.UIElement]::PreviewKeyDownEvent
    $picker.RaiseEvent($escape)
    if (-not $escape.Handled -or $calls.Count -ne 1 -or $calls[0] -ne 'cancelled') { throw 'Escape committed DPI color' }
    $source.RootVisual = $null
    Flush-Layout
    if ($picker.HasAnimatedProperties -or $picker.Opacity -ne 1) { throw 'Menu transition survived unload' }
    $dialog = [Windows.Controls.Border]::new()
    $source.RootVisual = $dialog
    Flush-Layout
    $open = $theme.GetMethod('EnterDialog',$static)
    $close = $theme.GetMethod('LeaveDialog',$static)
    $complete = [Action]{ $calls.Add('closed') }
    $open.Invoke($null,@($dialog))
    Wait-Frame 45
    $close.Invoke($null,@($dialog,$complete))
    $open.Invoke($null,@($dialog))
    Wait-Frame 340
    if ($calls.Count -ne 1 -or $dialog.Opacity -ne 1 -or $dialog.HasAnimatedProperties) {
        throw 'Reopened dialog retained an obsolete close callback'
    }
    $close.Invoke($null,@($dialog,$complete))
    Wait-Frame 270
    if ($calls.Count -ne 2 -or $calls[1] -ne 'closed' -or $dialog.Opacity -ne 0) { throw 'Dialog did not close once' }
    Write-Host 'PASS picker Escape, menu unload and dialog replacement'

    # Measure the same hard edge outside and inside the glass, plus a sharp foreground stripe.
    $stage = [Activator]::CreateInstance($app.GetType('PulseDrive.App.KeyboardStage'))
    $stage.Width = 240
    $stage.Height = 120
    $stage.HorizontalAlignment = 'Left'
    $stage.VerticalAlignment = 'Top'
    $edge = [Windows.Media.LinearGradientBrush]::new()
    $edge.EndPoint = [Windows.Point]::new(1,0)
    foreach ($color in @([Windows.Media.Colors]::Black,[Windows.Media.Colors]::White)) {
        $edge.GradientStops.Add([Windows.Media.GradientStop]::new($color,.5))
    }
    $stage.Background = $edge
    $glass = [Activator]::CreateInstance($app.GetType('PulseDrive.App.KeyboardGlass'))
    $glass.Width = 140
    $glass.Height = 80
    $stripe = [Windows.Controls.Border]::new()
    $stripe.Width = 8
    $stripe.Height = 12
    $stripe.Background = [Windows.Media.Brushes]::Red
    $glass.Child = $stripe
    $null = $stage.Children.Add($glass)
    $source.RootVisual = $stage
    Flush-Layout
    $sample = [Windows.Media.Imaging.RenderTargetBitmap]::new(240,120,96,96,[Windows.Media.PixelFormats]::Pbgra32)
    $sample.Render($stage)
    $data = [byte[]]::new(240*120*4)
    $sample.CopyPixels($data,960,0)
    $outside = $data[10*960+119*4]
    $left = $data[40*960+119*4]
    $right = $data[40*960+120*4]
    $red = $data[60*960+116*4+2]
    $adjacent = $data[60*960+115*4+2] - $data[60*960+115*4]
    Save-Frame $stage 'Keyboard-glass-edge'
    if ($outside -ne 0 -or $left -lt 15 -or $right -gt 240 -or $left -ge $right -or
        $red -ne 255 -or $adjacent -ne 0 -or $glass.Effect) {
        throw "Invalid backdrop separation: outside=$outside inside=$left/$right foreground=$red bleed=$adjacent"
    }
    Write-Host "PASS glass edge $left/$right, sharp foreground, no red bleed"
    $stage.Background = [Windows.Media.Brushes]::White
    Flush-Layout
    $gate = $theme.GetMethod('CanAnimate',$static)
    if ($gate.Invoke($null,@($stage,$false,[double]240)) -or
        $gate.Invoke($null,@($stage,$true,[double]0)) -or
        $gate.Invoke($null,@($stage,$true,[double]240)) -ne [Windows.SystemParameters]::ClientAreaAnimation) {
        throw 'Motion gate is inconsistent with the system or caller preference'
    }
    Write-Host 'PASS live system motion gate, disabled caller and zero duration'
} finally {
    $source.Dispose()
}
