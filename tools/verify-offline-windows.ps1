param([string]$Out = "$PSScriptRoot\..\artifacts\tests\Release", [string]$ImageDirectory)
$ErrorActionPreference = 'Stop'
if ([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA') { throw 'Use powershell.exe -STA.' }
Add-Type -AssemblyName PresentationFramework
$root = (Resolve-Path -LiteralPath $Out).Path
$core = [Reflection.Assembly]::LoadFrom((Join-Path $root 'PulseDrive.Core.dll'))
$null = [Reflection.Assembly]::LoadFrom((Join-Path $root 'PulseDrive.Windows.dll'))
$app = [Reflection.Assembly]::LoadFrom((Join-Path $root 'PulseDrive.exe'))
$binding = [Reflection.BindingFlags]'Public,NonPublic,Instance'
$staticBinding = [Reflection.BindingFlags]'Public,NonPublic,Static'
$driverThemeType = $app.GetType('PulseDrive.App.DriverTheme',$true)
$setAppearanceMode = $driverThemeType.GetMethod('SetAppearanceMode',$staticBinding)
if (-not $setAppearanceMode) { throw 'Missing appearance mode setter' }
$null = $setAppearanceMode.Invoke($null,[object[]]@('light',$false))
$renderedViews = [System.Collections.Generic.List[object]]::new()
function Test-OfflineView($Window, [Windows.Size]$Size, [string]$Name) {
    $panel = $Window.Content
    if (-not $panel) { throw "Missing root content $Name" }
    $panel.Measure($Size)
    $panel.Arrange([Windows.Rect]::new($Size))
    $panel.UpdateLayout()
    if ($panel.ActualWidth -lt 100 -or $panel.ActualHeight -lt 100) { throw "Empty view $Name" }
    if ($ImageDirectory) {
        $null = New-Item -ItemType Directory -Path $ImageDirectory -Force
        $bitmap = [Windows.Media.Imaging.RenderTargetBitmap]::new(
            [int]$Size.Width,[int]$Size.Height,96,96,[Windows.Media.PixelFormats]::Pbgra32)
        $bitmap.Render($panel)
        $visual = [Windows.Media.DrawingVisual]::new()
        $context = $visual.RenderOpen()
        $background = $Window.Background
        if (-not $background) { $background = [Windows.SystemColors]::WindowBrush }
        $context.DrawRectangle($background,$null,[Windows.Rect]::new($Size))
        $context.DrawImage($bitmap,[Windows.Rect]::new($Size))
        $context.Close()
        $composite = [Windows.Media.Imaging.RenderTargetBitmap]::new(
            [int]$Size.Width,[int]$Size.Height,96,96,[Windows.Media.PixelFormats]::Pbgra32)
        $composite.Render($visual)
        $encoder = [Windows.Media.Imaging.PngBitmapEncoder]::new()
        $encoder.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($composite))
        $imageName = "$Name.png"
        $imagePath = Join-Path $ImageDirectory $imageName
        $suffix = 2
        while (Test-Path -LiteralPath $imagePath) {
            $imageName = "$Name-$suffix.png"
            $imagePath = Join-Path $ImageDirectory $imageName
            $suffix++
        }
        $file = [IO.File]::Create($imagePath)
        try { $encoder.Save($file) } finally { $file.Dispose() }
        $renderedViews.Add([pscustomobject]@{
            Name = $Name
            Width = [int]$Size.Width
            Height = [int]$Size.Height
            Image = $imageName
        })
    }
    Write-Host "PASS $Name"
}
function Get-DefaultViewSize($Window) {
    return [Windows.Size]::new(
        [Math]::Max($Window.MinWidth,$Window.Width), [Math]::Max(360,$Window.Height - 40))
}
function New-OfflineWindow([string]$Name,[object[]]$Arguments) {
    $type = $app.GetType("PulseDrive.App.$Name", $true)
    $constructor = $type.GetConstructors($binding) | Where-Object { $_.GetParameters().Length -eq $Arguments.Length } | Select-Object -First 1
    if (-not $constructor) { throw "Missing offline constructor $Name" }
    $window = $constructor.Invoke($Arguments)
    Test-OfflineView $window (Get-DefaultViewSize $window) $Name
    return $window
}
function Get-WindowField($Window, [string]$Name) {
    $field = $Window.GetType().GetField($Name,$binding)
    if (-not $field) { throw "Missing field $Name on $($Window.GetType().Name)" }
    return $field.GetValue($Window)
}
function Get-VisualDescendants($Root) {
    if ($Root -isnot [Windows.Media.Visual]) { throw 'Visual-tree root is not a WPF visual' }
    $items = [System.Collections.Generic.List[object]]::new()
    $pending = [System.Collections.Generic.Stack[object]]::new()
    $pending.Push($Root)
    while ($pending.Count -gt 0) {
        $current = $pending.Pop()
        $items.Add($current)
        $count = [Windows.Media.VisualTreeHelper]::GetChildrenCount($current)
        for ($index = $count - 1; $index -ge 0; $index--) {
            $child = [Windows.Media.VisualTreeHelper]::GetChild($current,$index)
            if ($child -is [Windows.Media.Visual]) { $pending.Push($child) }
        }
    }
    return $items.ToArray()
}
function Test-LayoutShown($Element, $Root) {
    $current = $Element
    while ($current) {
        if ($current -is [Windows.UIElement] -and
            $current.Visibility -ne [Windows.Visibility]::Visible) { return $false }
        if ([Object]::ReferenceEquals($current,$Root)) { return $true }
        $current = [Windows.Media.VisualTreeHelper]::GetParent($current)
    }
    return $false
}
function Get-LabeledCommand($Root, [string]$Label) {
    return @(Get-VisualDescendants $Root | Where-Object {
        $_ -is [Windows.Controls.Button] -and
        ($_.Content -eq $Label -or
            ($_.Content -is [Windows.Controls.TextBlock] -and $_.Content.Text -eq $Label) -or
            [Windows.Automation.AutomationProperties]::GetName($_) -eq $Label -or
            ($_.Content -is [Windows.Controls.Panel] -and
                @($_.Content.Children | Where-Object {
                    $_ -is [Windows.Controls.TextBlock] -and $_.Text -eq $Label
                }).Count -eq 1))
    })
}
function Get-AutomationControl($Root, [string]$Id) {
    $matches = @(Get-VisualDescendants $Root | Where-Object {
        [Windows.Automation.AutomationProperties]::GetAutomationId($_) -eq $Id
    })
    if ($matches.Count -ne 1) { throw "Expected one control for $Id, found $($matches.Count)" }
    return $matches[0]
}
function Test-ContainedLayout($Child, $Parent, [string]$Name) {
    if ($Child.ActualWidth -le 0 -or $Child.ActualHeight -le 0) {
        throw "$Name has no arranged content"
    }
    $bounds = $Child.TransformToAncestor($Parent).TransformBounds(
        [Windows.Rect]::new([Windows.Point]::new(0,0),$Child.RenderSize))
    if ($bounds.Left -lt -1 -or $bounds.Top -lt -1 -or
        $bounds.Right -gt $Parent.ActualWidth + 1 -or
        $bounds.Bottom -gt $Parent.ActualHeight + 1) {
        throw "$Name extends beyond its parent: $bounds / $($Parent.RenderSize)"
    }
}
function Test-F87LayerSelector($Window, [string]$Name) {
    $layers = Get-AutomationControl $Window.Content 'F87KeyboardLayers'
    $selector = $layers.Template.FindName('LayerSelector',$layers)
    $content = $layers.Template.FindName('PART_SelectedContentHost',$layers)
    if ($layers.TabStripPlacement -ne [Windows.Controls.Dock]::Right -or
        $selector -isnot [Windows.Controls.StackPanel] -or
        $selector.Orientation -ne [Windows.Controls.Orientation]::Vertical -or
        $selector.Width -ne 136 -or [Math]::Abs($selector.ActualWidth - 136) -gt 1 -or
        -not $content) {
        throw "$Name lost its bounded 136px vertical layer selector"
    }
    $selectorOrigin = $selector.TranslatePoint([Windows.Point]::new(0,0),$layers)
    $contentOrigin = $content.TranslatePoint([Windows.Point]::new(0,0),$layers)
    if ($contentOrigin.X + $content.ActualWidth -gt $selectorOrigin.X + 1) {
        throw "$Name overlaps the layer selector with keyboard content"
    }
    $previousBottom = $null
    foreach ($tab in $layers.Items) {
        $origin = $tab.TranslatePoint([Windows.Point]::new(0,0),$selector)
        if ($tab.ActualWidth -ne 120 -or $tab.ActualHeight -ne 36 -or
            $tab.Margin.Top -ne 4 -or $tab.Margin.Bottom -ne 4 -or
            ($null -ne $previousBottom -and [Math]::Abs($origin.Y - $previousBottom - 8) -gt 1)) {
            throw "$Name lost uniform layer buttons or their 8px separation"
        }
        $header = $tab.Header -as [Windows.Controls.TextBlock]
        if (-not $header -or $header.Width -ne 70) {
            throw "$Name layer selector lost its themed text header"
        }
        Test-ContainedLayout $tab $selector "$Name layer $($header.Text)"
        $headerText = @(Get-VisualDescendants $tab | Where-Object {
            [Object]::ReferenceEquals($_,$header)
        })
        $textRole = if ($tab.IsSelected) { 'OnAccent' } else { 'Text' }
        $fillRole = if ($tab.IsSelected) { 'Headline' } else { 'Fill' }
        $chrome = $tab.Template.FindName('LayerSelectorChrome',$tab)
        if ($chrome.Background.Color -ne $driverThemeType.GetProperty($fillRole,$staticBinding).GetValue($null,$null).Color) {
            throw "$Name layer $($header.Text) background did not follow $fillRole"
        }
        $expectedTextBrush = $driverThemeType.GetProperty($textRole,$staticBinding).GetValue($null,$null)
        $actualTextBrush = if ($headerText.Count -eq 1) {
            $headerText[0].Foreground -as [Windows.Media.SolidColorBrush]
        }
        $expectedTextColor = ($expectedTextBrush -as [Windows.Media.SolidColorBrush]).Color
        if ($headerText.Count -ne 1 -or
            -not $actualTextBrush -or
            $actualTextBrush.Color -ne $expectedTextColor) {
            $actualTextColor = if ($actualTextBrush) {
                $actualTextBrush.Color.ToString()
            } else {
                'missing'
            }
            throw "$Name layer $($header.Text) text color mismatch: actual $actualTextColor, expected $($expectedTextColor.ToString())"
        }
        $previousBottom = $origin.Y + $tab.ActualHeight
    }
    Test-ContainedLayout $selector $layers "$Name layer selector"
}
function Test-F87PerKeyEditor($Window, [string]$Name) {
    $columns = Get-AutomationControl $Window.Content 'F87PerKeyEditorColumns'
    if ($columns.ColumnDefinitions.Count -ne 3) {
        throw "$Name lost its three-column per-key editor"
    }
    $previousRight = 0
    foreach ($column in @(
        @{ Id = 'F87PerKeySelectionPanel'; Index = 0 },
        @{ Id = 'F87PerKeyColorPanel'; Index = 1 },
        @{ Id = 'F87PerKeyBulkPanel'; Index = 2 })) {
        $panel = Get-AutomationControl $Window.Content $column.Id
        $origin = $panel.TranslatePoint([Windows.Point]::new(0,0),$columns)
        if ([Windows.Controls.Grid]::GetColumn($panel) -ne $column.Index -or
            $origin.X -lt $previousRight - 1) {
            throw "$Name overlaps or reorders its per-key editor columns"
        }
        Test-ContainedLayout $panel $columns "$Name $($column.Id)"
        foreach ($button in @(Get-VisualDescendants $panel | Where-Object {
            $_ -is [Windows.Controls.Button]
        })) {
            if ($button.Content -isnot [Windows.Controls.TextBlock] -or
                $button.Content.TextWrapping -ne [Windows.TextWrapping]::Wrap -or
                [String]::IsNullOrWhiteSpace(
                    [Windows.Automation.AutomationProperties]::GetName($button))) {
                throw "$Name lost its wrapping or accessible per-key action labels"
            }
            Test-ContainedLayout $button $panel "$Name per-key action"
        }
        $previousRight = $origin.X + $panel.ActualWidth
    }
    Test-ContainedLayout $columns $Window.Content "$Name editor"
    foreach ($label in @('全选键位','清除选择','打开色稿','保存色稿',
        '设为选中键','设为未映射索引底色','设为全部 126 索引')) {
        if (@(Get-LabeledCommand $columns $label).Count -ne 1) {
            throw "$Name lost an existing per-key operation: $label"
        }
    }
}
function Test-DpiPicker {
    $constructor = $app.GetType('PulseDrive.App.DpiColorPicker',$true).GetConstructors($binding)[0]
    $result = [Collections.Generic.List[object]]::new()
    $choose = [Action[Nullable[int]]]{ param($rgb) $result.Add($rgb) }
    $cancel = [Action]{ throw 'Unexpected dismissal during offline color test' }
    $picker = $constructor.Invoke(@([int]0x68B55E,$choose,$cancel))
    $view = [pscustomobject]@{ Content = $picker; Background = [Windows.Media.Brushes]::Transparent }
    $picker.Measure([Windows.Size]::new(272,500))
    $size = [Windows.Size]::new(272,[Math]::Ceiling($picker.DesiredSize.Height))
    Test-OfflineView $view $size 'AtkDpiPicker-light'
    $hex = Get-AutomationControl $picker 'DpiPickerHEX'
    $red = Get-AutomationControl $picker 'DpiPickerR'
    $green = Get-AutomationControl $picker 'DpiPickerG'
    $blue = Get-AutomationControl $picker 'DpiPickerB'
    $apply = Get-AutomationControl $picker 'DpiPickerApply'
    foreach ($control in @($hex,$red,$green,$blue,$apply,(Get-AutomationControl $picker 'DpiPickerPreserve'))) {
        Test-ContainedLayout $control $picker 'DPI color input'
    }
    if ($hex.Text -ne '#68B55E' -or $red.Text -ne '104' -or $green.Text -ne '181' -or $blue.Text -ne '94') {
        throw 'Picker did not load the current stage color'
    }
    foreach ($invalid in @('','#123','abcdefg','#zzzzzz')) {
        $hex.Text = $invalid
        if ($apply.IsEnabled) { throw "Accepted invalid color $invalid" }
    }
    $hex.Text = '00ff80'
    if ($red.Text -ne '0' -or $green.Text -ne '255' -or $blue.Text -ne '128') { throw 'Hex edit did not refresh RGB' }
    $red.Text = '256'
    if ($apply.IsEnabled) { throw 'Accepted red outside 0..255' }
    $red.Text = '10'
    if ($hex.Text -ne '#0AFF80' -or -not $apply.IsEnabled -or $result.Count) { throw 'DPI draft was not isolated' }
    $plane = Get-AutomationControl $picker 'DpiPickerPlane'
    $hue = Get-AutomationControl $picker 'DpiPickerHue'
    $pick = $picker.GetType().GetMethod('Pick',$binding)
    $pick.Invoke($picker,@($hue.PSObject.BaseObject,[Windows.Point]::new(($hue.ActualWidth / 3),0)))
    $pick.Invoke($picker,@($plane.PSObject.BaseObject,[Windows.Point]::new(500,-10)))
    if ($hex.Text -ne '#00FF00') { throw 'DPI hue strip or plane clamping failed' }
    $pick.Invoke($picker,@($plane.PSObject.BaseObject,[Windows.Point]::new(($plane.ActualWidth * .75),($plane.ActualHeight * .2))))
    try {
        $null = $setAppearanceMode.Invoke($null,@('dark',$false))
        Test-OfflineView $view $size 'AtkDpiPicker-dark'
        if ($hex.Text -ne '#33CC33' -or $result.Count) { throw 'Theme change lost the DPI color draft' }
        Invoke-LocalUiCommand $picker 'DpiPickerApply'
        if ($result.Count -ne 1 -or $result[0] -ne 0x33CC33) { throw 'DPI apply did not commit the displayed RGB' }
        Invoke-LocalUiCommand $picker 'DpiPickerPreserve'
        if ($result.Count -ne 2 -or $null -ne $result[1]) { throw 'Preserve must remain null, not black' }
    } finally { $null = $setAppearanceMode.Invoke($null,@('light',$false)) }
    Write-Host 'PASS DPI RGB/HEX, draft isolation, hue/plane, themes and preserve-original'
}
function Test-AtkDpiLayout($Window, [string]$Name) {
    $viewport = Get-AutomationControl $Window.Content 'AtkDpiViewport'
    $content = Get-AutomationControl $Window.Content 'AtkDpiContent'
    $container = Get-AutomationControl $Window.Content 'AtkDpiStagesContainer'
    $stages = Get-AutomationControl $Window.Content 'AtkDpiStages'
    $themeSurface = $driverThemeType.GetProperty('Surface',$staticBinding).GetValue($null,$null)
    $themePrimary = $driverThemeType.GetProperty('Primary85',$staticBinding).GetValue($null,$null)
    if ($viewport.Background -isnot [Windows.Media.SolidColorBrush] -or
        $viewport.Background.Color -ne $themeSurface.Color -or
        $viewport.Clip -isnot [Windows.Media.RectangleGeometry] -or
        $viewport.Clip.RadiusX -ne 6 -or $viewport.Clip.RadiusY -ne 6 -or
        $content.Margin.Left -ne 24 -or $content.Margin.Top -ne 24 -or
        $content.Margin.Right -ne 24 -or $content.Margin.Bottom -ne 24 -or
        $container.MaxWidth -ne 1920 -or
        $stages.Margin.Right -ne -8 -or $stages.Margin.Bottom -ne -8) {
        throw "$Name lost the official DPI surface, inset, or card-flow geometry"
    }
    $cards = Get-WindowField $Window '_dpiCards'
    $profile = Get-WindowField $Window '_profile'
    $visibleCards = @($cards |
        Where-Object { $_.Visibility -eq [Windows.Visibility]::Visible })
    foreach ($card in $visibleCards) {
        $slot = $cards.IndexOf($card) + 1
        $heading = Get-AutomationControl $card "AtkDpiCardHeading$slot"
        $color = Get-AutomationControl $card "AtkDpiColor$slot"
        $swatch = Get-AutomationControl $card "AtkDpiColorSwatch$slot"
        $actions = Get-AutomationControl $card "AtkDpiCardActions$slot"
        $expectedWidth = if ($visibleCards.Count -eq 1) {
            $container.ActualWidth
        } else {
            $container.ActualWidth * 0.495
        }
        if ([Math]::Abs($card.Width - $expectedWidth) -gt 1 -or
            $card.Margin.Right -ne 8 -or $card.Margin.Bottom -ne 8 -or
            $card.BorderThickness.Left -ne 2 -or $card.CornerRadius.TopLeft -ne 8 -or
            $heading.Padding.Left -ne 0 -or $heading.Padding.Right -ne 0 -or
            $heading.Padding.Top -ne 4 -or $heading.Padding.Bottom -ne 4 -or
            $color.Width -ne 28 -or $color.Height -ne 28 -or
            $swatch.Width -ne 20 -or $swatch.Height -ne 20 -or
            $swatch.BorderThickness.Left -ne 1) {
            throw "$Name lost the official DPI card width or 8px flex gap"
        }
        $isCurrent = $profile.Current -eq $slot
        $currentText = $driverThemeType.GetProperty('Text',$staticBinding).GetValue($null,$null)
        if ($heading.Child.Children[1].Foreground.Color -ne $currentText.Color) {
            throw "$Name stage title retained an outdated text color"
        }
        $sliders = Get-WindowField $Window '_dpiSliders'
        $slider = $sliders[2 * ($slot - 1)]
        if (($heading.Child.Children[2].Visibility -eq 'Visible') -ne $isCurrent -or
            -not [Object]::ReferenceEquals($slider.Foreground,$sliders[2 * $slot - 1].Foreground) -or
            $slider.Foreground.Color.A -eq 0 -or -not $slider.IsMoveToPointEnabled -or
            ($slider.IsEnabled -and $slider.ToolTip -ne "$($profile.X[$slot - 1]) DPI")) {
            throw "$Name lost current-stage indicator or live slider feedback at $slot"
        }
        if ($profile.Colors[$slot - 1] -ne $null) {
            $rgb = $profile.Colors[$slot - 1]
            if ($swatch.Background.Color.ToString() -ne ('#FF{0:X6}' -f $rgb)) {
                throw "$Name changed the exact color for slot $slot"
            }
        }
        $expectedBorder = if ($isCurrent) { $themePrimary.Color.ToString() } else { '#00FFFFFF' }
        if ($isCurrent -and $card.BorderBrush.Color.ToString() -ne $expectedBorder) {
            throw "$Name lost the official theme-primary current-DPI border"
        }
        $showActions = $isCurrent -or $card.IsMouseOver -or $card.IsKeyboardFocusWithin
        $expectedOpacity = if ($showActions) { 1 } else { 0 }
        if ($actions.IsHitTestVisible -ne $showActions -or
            $actions.GetAnimationBaseValue([Windows.UIElement]::OpacityProperty) -ne $expectedOpacity) {
            throw "$Name exposes a hidden, non-current DPI card's toolbar"
        }
    }
}
function Test-MouseCallout($Button, [int]$Slot, [int]$Selected, [string]$Name) {
    $leader = Get-WindowField $Button '_leader'
    $marker = Get-WindowField $Button '_marker'
    $ring = Get-WindowField $Button '_ring'
    $left = [Windows.Controls.Canvas]::GetLeft($Button)
    $top = [Windows.Controls.Canvas]::GetTop($Button)
    $side = $Slot -in 0,3,4
    $end = $leader.Points[3]
    $startX = if ($side) { $left + $Button.Width } else { $left }
    $expectedX = @(315,490,400,251,247,468)[$Slot]
    $expectedY = @(92,190,127,316,231,418)[$Slot]
    if ($Button.Width -ne 162 -or $Button.Height -ne 66 -or $left -lt 0 -or
        ($left + $Button.Width) -gt 800 -or $top -lt 0 -or ($top + $Button.Height) -gt 600 -or
        ($side -and $startX -gt 205) -or (-not $side -and $startX -lt 595) -or
        $leader.Points.Count -ne 4 -or $leader.Points[0].X -ne $startX -or
        $leader.Points[0].Y -ne ($top + $Button.Height / 2) -or
        $end.X -ne $expectedX -or $end.Y -ne $expectedY -or
        $end.X -ne ([Windows.Controls.Canvas]::GetLeft($marker) + 16) -or
        $end.Y -ne ([Windows.Controls.Canvas]::GetTop($marker) + 16) -or
        $marker.Width -ne 32 -or $marker.Height -ne 32 -or -not $marker.IsHitTestVisible -or
        $marker.Children[2].IsTabStop -or $marker.Children[2].Focusable -or
        $leader.IsHitTestVisible -or $marker.Visibility -ne $Button.Visibility -or
        $leader.Visibility -ne $Button.Visibility -or $Button.Content.Opacity -ne 1) {
        throw "$Name slot $Slot obscured the artwork, lost its fixed anchor or blocked a click"
    }
    $role = if ($Slot -eq $Selected) { 'OnAccent' } else { 'Text' }
    $foreground = $driverThemeType.GetProperty($role,$staticBinding).GetValue($null,$null)
    if ($Button.Content.Children[1].Foreground.Color -ne $foreground.Color -or
        ($Slot -eq $Selected -and ($ring.Width -ne 18 -or $leader.StrokeThickness -ne 2))) {
        throw "$Name slot $Slot lost readable text or active marker feedback"
    }
}
function Test-AtkButtonLayout($Window, [bool]$Embedded, [string]$Name) {
    $workspace = Get-WindowField $Window '_buttonWorkspace'
    $preview = Get-AutomationControl $workspace 'AtkButtonPreview'
    $editor = Get-AutomationControl $workspace 'AtkButtonEditor'
    $previewColumn = Get-WindowField $Window '_buttonPreviewColumn'
    $editorColumn = Get-WindowField $Window '_buttonEditorColumn'
    $selected = $Window.GetType().GetProperty('SelectedButtonSlot',$binding).GetValue($Window,$null)
    $hasSelection = $selected -ge 0 -and $selected -lt 6
    $hotspots = Get-WindowField $Window '_buttonHotspots'
    $editors = Get-WindowField $Window '_buttonEditors'
    $themeAccent = $driverThemeType.GetProperty('Accent',$staticBinding).GetValue($null,$null)
    $themeSurface = $driverThemeType.GetProperty('OpaqueSurface',$staticBinding).GetValue($null,$null)
    if ($hotspots.Count -ne 6 -or $editors.Count -ne 6) {
        throw "$Name retained missing or obsolete mouse button controls"
    }
    $expectedPreview = if ($Embedded) { [Windows.Visibility]::Collapsed } else { [Windows.Visibility]::Visible }
    $expectedEditor = if ($hasSelection) { [Windows.Visibility]::Visible } else { [Windows.Visibility]::Collapsed }
    $expectedLeft = if ($Embedded) { 0 } elseif ($hasSelection) { 65 } else { 100 }
    $expectedRight = if ($Embedded) { 100 } elseif ($hasSelection) { 35 } else { 0 }
    if ($preview.Visibility -ne $expectedPreview -or $editor.Visibility -ne $expectedEditor -or
        -not $previewColumn.Width.IsStar -or -not $editorColumn.Width.IsStar -or
        $previewColumn.Width.Value -ne $expectedLeft -or $editorColumn.Width.Value -ne $expectedRight) {
        throw "$Name duplicated the embedded preview or lost the 100/0 and 65/35 button layouts"
    }
    if ($preview.Child.Width -ne 800 -or $preview.Child.Height -ne 600 -or
        $preview.StretchDirection -ne [Windows.Controls.StretchDirection]::DownOnly) {
        throw "$Name lost the official bounded 800x600 mouse stage"
    }
    for ($slot = 0; $slot -lt 6; $slot++) {
        $hotspot = Get-AutomationControl $workspace "AtkButtonHotspot$slot"
        $content = $hotspot.Content
        if ($content -isnot [Windows.Controls.StackPanel] -or $content.Children.Count -ne 2 -or
            $content.Children[0].FontSize -ne 13 -or $content.Children[0].Height -ne 20 -or
            $content.Children[1].FontSize -ne 17 -or $content.Children[1].Height -ne 26 -or
            $hotspot.Width - $hotspot.Padding.Left - $hotspot.Padding.Right -lt 128 -or
            $hotspot.Height - $hotspot.Padding.Top - $hotspot.Padding.Bottom -lt 46) {
            throw "$Name fixed or clipped the official two-line button label for slot $slot"
        }
        $emphasized = $slot -eq $selected
        $expectedFill = if ($emphasized) { $themeAccent } else { $themeSurface }
        $actualFill = $hotspot.Background -as [Windows.Media.SolidColorBrush]
        if (-not $actualFill -or $actualFill.Color -ne $expectedFill.Color -or
            $content.Children[0].Foreground -isnot [Windows.Media.SolidColorBrush] -or
            $content.Children[1].Foreground -isnot [Windows.Media.SolidColorBrush]) {
            throw "$Name lost the official theme-driven callout fill or independent text colors for slot $slot"
        }
        Test-MouseCallout $hotspot $slot $selected $Name
        $expectedSelection = if ($slot -eq $selected) { [Windows.Visibility]::Visible } else { [Windows.Visibility]::Collapsed }
        if ($editors[$slot].Visibility -ne $expectedSelection) {
            throw "$Name exposed the wrong button editor for slot $slot"
        }
    }
}
function Invoke-LocalUiCommand($Root, [string]$Id) {
    $control = Get-AutomationControl $Root $Id
    if ($control -isnot [Windows.Controls.Button]) { throw "$Id is not a button command" }
    $control.RaiseEvent([Windows.RoutedEventArgs]::new([Windows.Controls.Primitives.ButtonBase]::ClickEvent))
}
function Test-DialogDefaultsAndChrome {
    $dialogType = $app.GetType('PulseDrive.App.DriverMessageWindow',$true)
    $constructor = $dialogType.GetConstructors($binding) |
        Where-Object { $_.GetParameters().Length -eq 5 } |
        Select-Object -First 1
    if (-not $constructor) { throw 'Missing offline message dialog constructor' }
    $cases = @(
        @([Windows.MessageBoxButton]::OK,[Windows.MessageBoxResult]::None,[Windows.MessageBoxResult]::OK,1),
        @([Windows.MessageBoxButton]::YesNo,[Windows.MessageBoxResult]::None,[Windows.MessageBoxResult]::No,2),
        @([Windows.MessageBoxButton]::OKCancel,[Windows.MessageBoxResult]::None,[Windows.MessageBoxResult]::Cancel,2),
        @([Windows.MessageBoxButton]::YesNoCancel,[Windows.MessageBoxResult]::None,[Windows.MessageBoxResult]::Cancel,3),
        @([Windows.MessageBoxButton]::OKCancel,[Windows.MessageBoxResult]::Yes,[Windows.MessageBoxResult]::Cancel,2),
        @([Windows.MessageBoxButton]::YesNo,[Windows.MessageBoxResult]::Cancel,[Windows.MessageBoxResult]::No,2),
        @([Windows.MessageBoxButton]::YesNo,[Windows.MessageBoxResult]::Yes,[Windows.MessageBoxResult]::Yes,2),
        @([Windows.MessageBoxButton]::OKCancel,[Windows.MessageBoxResult]::OK,[Windows.MessageBoxResult]::OK,2)
    )
    foreach ($case in $cases) {
        $dialog = $constructor.Invoke([object[]]@(
            'Offline dialog text','Offline dialog title',$case[0],
            [Windows.MessageBoxImage]::Warning,$case[1]))
        $defaultResult = $dialogType.GetProperty('DefaultResult',$binding).GetValue($dialog,$null)
        $buttons = @(Get-WindowField $dialog '_buttons')
        $defaults = @($buttons | Where-Object { $_.IsDefault })
        if ($defaultResult -ne $case[2] -or $buttons.Count -ne $case[3] -or $defaults.Count -ne 1) {
            throw "Unsafe or missing default for message buttons $($case[0]) / $($case[1])"
        }
        $expectedText = switch ($case[2]) {
            ([Windows.MessageBoxResult]::OK) { '确定' }
            ([Windows.MessageBoxResult]::Yes) { '是' }
            ([Windows.MessageBoxResult]::No) { '否' }
            ([Windows.MessageBoxResult]::Cancel) { '取消' }
        }
        if ($defaults[0].Content -ne $expectedText) { throw 'Message default result does not match its default button' }
    }
    $dialogImages = @(
        @{ Name = 'plain'; Image = [Windows.MessageBoxImage]::None },
        @{ Name = 'information'; Image = [Windows.MessageBoxImage]::Information },
        @{ Name = 'warning'; Image = [Windows.MessageBoxImage]::Warning },
        @{ Name = 'error'; Image = [Windows.MessageBoxImage]::Error }
    )
    foreach ($item in $dialogImages) {
        $dialog = $constructor.Invoke([object[]]@(
            'Offline message and confirmation layout','Offline message',
            [Windows.MessageBoxButton]::OK,[Windows.MessageBoxImage]$item.Image,
            [Windows.MessageBoxResult]::None))
        $size = [Windows.Size]::new(
            [Math]::Max(320,$dialog.Width),[Math]::Max(240,[Math]::Min(320,$dialog.MaxHeight)))
        Test-OfflineView $dialog $size ("DriverMessageWindow-{0}" -f $item.Name)
    }
    $previousAppearance = $driverThemeType.GetProperty(
        'AppearanceMode',$staticBinding).GetValue($null,$null)
    try {
        foreach ($mode in @('dark','light')) {
            $null = $setAppearanceMode.Invoke($null,[object[]]@($mode,$false))
            $surface = Get-WindowField $dialog '_surface'
            $modalSurface = $driverThemeType.GetProperty(
                'ModalSurface',$staticBinding).GetValue($null,$null)
            if (-not $dialog.AllowsTransparency -or
                $dialog.Background -isnot [Windows.Media.SolidColorBrush] -or
                $dialog.Background.Color.A -ne 0 -or
                $surface.Background -isnot [Windows.Media.SolidColorBrush] -or
                $surface.Background.Color -ne $modalSurface.Color -or
                $surface.CornerRadius.TopLeft -ne 12) {
                throw "Message dialog lost its transparent corners or themed modal surface in $mode appearance"
            }
            Test-OfflineView $dialog $size "DriverMessageWindow-theme-$mode"
        }
    }
    finally {
        $null = $setAppearanceMode.Invoke($null,[object[]]@($previousAppearance,$false))
    }
    $chromeType = $app.GetType('PulseDrive.App.DriverDialog',$true)
    $install = $chromeType.GetMethod('InstallWindowChrome',$staticBinding)
    $decorate = $chromeType.GetMethod('DecorateWindow',$staticBinding)
    if (-not $install -or -not $decorate) { throw 'Missing offline window chrome routes' }
    foreach ($resizeMode in @(
        [Windows.ResizeMode]::CanResize,
        [Windows.ResizeMode]::NoResize,
        [Windows.ResizeMode]::CanMinimize)) {
        $window = [Windows.Window]::new()
        $window.Title = 'Offline chrome title'
        $window.ResizeMode = $resizeMode
        $content = [Windows.Controls.Grid]::new()
        $content.Children.Add([Windows.Controls.Button]::new()) | Out-Null
        $window.Content = $content
        $template = [Windows.DataTemplate]::new()
        $window.ContentTemplate = $template
        $window.ContentStringFormat = 'UI {0}'
        $null = $install.Invoke($null,[object[]]@($window))
        $null = $decorate.Invoke($null,[object[]]@($window))
        $rootFrame = $window.Content
        if ($window.WindowStyle -ne [Windows.WindowStyle]::None -or
            $rootFrame -isnot [Windows.Controls.Border] -or
            $rootFrame.Name -ne 'DriverWindowFrame') {
            throw 'Driver chrome did not replace the native frame'
        }
        $frame = $rootFrame.Child
        $title = $frame.Children[0].Child
        $close = $frame.Children[1]
        $presenter = $frame.Children[2]
        if ($presenter -isnot [Windows.Controls.ContentPresenter] -or
            -not [Object]::ReferenceEquals($presenter.Content,$content) -or
            -not [Object]::ReferenceEquals($presenter.ContentTemplate,$template) -or
            $presenter.ContentStringFormat -ne 'UI {0}' -or
            [Windows.Controls.Grid]::GetRow($presenter) -ne 1) {
            throw 'Driver chrome lost or double-parented the original window content'
        }
        if ($close -isnot [Windows.Controls.Button] -or
            -not [Windows.Shell.WindowChrome]::GetIsHitTestVisibleInChrome($close)) {
            throw 'Driver chrome close control is not independently hit-testable'
        }
        $titleBinding = $title.GetBindingExpression([Windows.Controls.TextBlock]::TextProperty)
        if (-not $titleBinding -or
            -not [Object]::ReferenceEquals($titleBinding.ParentBinding.Source,$window) -or
            $titleBinding.ParentBinding.Path.Path -ne 'Title') {
            throw 'Driver chrome title is not bound to the window title'
        }
        $window.Title = 'Updated offline title'
        $titleBinding.UpdateTarget()
        if ($title.Text -ne $window.Title) { throw 'Driver chrome title did not follow title updates' }
        $chrome = [Windows.Shell.WindowChrome]::GetWindowChrome($window)
        $expectedBorder = if ($resizeMode -eq [Windows.ResizeMode]::CanResize) { 6 } else { 0 }
        if (-not $chrome -or $chrome.CaptionHeight -ne 42 -or
            $chrome.ResizeBorderThickness.Left -ne $expectedBorder -or
            $chrome.UseAeroCaptionButtons) {
            throw "Driver chrome has the wrong resize or caption behavior for $resizeMode"
        }
        $null = $decorate.Invoke($null,[object[]]@($window))
        $null = $install.Invoke($null,[object[]]@($window))
        if (-not [Object]::ReferenceEquals($window.Content,$rootFrame) -or
            -not [Object]::ReferenceEquals($presenter.Content,$content) -or
            $frame.Children.Count -ne 3) {
            throw 'Repeated driver chrome decoration nested or replaced its content'
        }
    }
    $customWindow = [Windows.Window]::new()
    $customWindow.WindowStyle = [Windows.WindowStyle]::None
    $customContent = [Windows.Controls.Grid]::new()
    $customWindow.Content = $customContent
    $null = $install.Invoke($null,[object[]]@($customWindow))
    $null = $decorate.Invoke($null,[object[]]@($customWindow))
    if (-not [Object]::ReferenceEquals($customWindow.Content,$customContent)) {
        throw 'Driver chrome decorated a window that already owns its custom frame'
    }
    Write-Host 'PASS safe message defaults, retained content, idempotent chrome, close hit-testing and live title binding'
}
function Test-ModalDimMotion {
    $chromeType = $app.GetType('PulseDrive.App.DriverDialog',$true)
    $adornerType = $chromeType.GetNestedType('ModalDimAdorner',$binding)
    $constructor = $adornerType.GetConstructors($binding) |
        Where-Object { $_.GetParameters().Length -eq 1 } |
        Select-Object -First 1
    $fade = $chromeType.GetMethod('FadeModalDim',$staticBinding)
    if (-not $constructor -or -not $fade -or
        $chromeType.GetField('ModalDimFadeInMilliseconds',$staticBinding).GetRawConstantValue() -ne 220 -or
        $chromeType.GetField('ModalDimFadeOutMilliseconds',$staticBinding).GetRawConstantValue() -ne 160) {
        throw 'Missing official 220ms enter and 160ms leave modal dim routes'
    }
    $brush = $adornerType.GetField('DimBrush',$staticBinding).GetValue($null)
    if ($brush -isnot [Windows.Media.SolidColorBrush] -or
        $brush.Color.A -ne 0x80 -or $brush.Color.R -ne 0 -or
        $brush.Color.G -ne 0 -or $brush.Color.B -ne 0) {
        throw 'Modal dim fade changed the existing darkening level'
    }
    $content = [Windows.Controls.Border]::new()
    $adorner = $constructor.Invoke([object[]]@($content))
    if ($adorner.Opacity -ne 0 -or $adorner.IsEnabled -or $adorner.IsHitTestVisible) {
        throw 'Modal dim did not begin transparent and non-interactive'
    }
    foreach ($entering in @($true,$false,$true,$false)) {
        $null = $fade.Invoke($null,[object[]]@($adorner,$entering))
        $expectedOpacity = if ($entering) { 1 } else { 0 }
        if ($adorner.Opacity -ne $expectedOpacity -or $adorner.HasAnimatedProperties -or
            $adorner.IsLoaded -or $adorner.IsVisible -or
            [Windows.PresentationSource]::FromVisual($adorner)) {
            throw 'Unopened modal dim did not settle without animation or a presentation source'
        }
    }
    $null = $fade.Invoke($null,[object[]]@($null,$true))
    $null = $fade.Invoke($null,[object[]]@($null,$false))
    $dialogType = $app.GetType('PulseDrive.App.DriverMessageWindow',$true)
    $aulaConstructor = $dialogType.GetConstructors($binding) |
        Where-Object { $_.GetParameters().Length -eq 6 } |
        Select-Object -First 1
    $aulaDialog = $aulaConstructor.Invoke([object[]]@(
        'Offline AULA message','Offline AULA title',[Windows.MessageBoxButton]::OK,
        [Windows.MessageBoxImage]::None,[Windows.MessageBoxResult]::None,$true))
    if (-not (Get-WindowField $aulaDialog '_aulaTheme') -or
        $null -ne (Get-WindowField $aulaDialog '_modalDim')) {
        throw 'AULA message construction attached an ATK dim overlay'
    }
    Write-Host 'PASS official modal dim timing, retained depth, null/AULA guard and unloaded no-animation settling'
}
function Test-ThemeDrawerMotion {
    $transition = $driverThemeType.GetMethod('TransitionThemeDrawer',$staticBinding)
    if (-not $transition) { throw 'Missing official theme-drawer motion route' }
    $drawer = [Windows.Controls.Border]::new()
    $drawer.Width = 440
    $translation = [Windows.Media.TranslateTransform]::new()
    $drawer.RenderTransform = $translation
    $completion = @{ Count = 0 }
    $completed = [Action]{ $completion.Count++ }
    foreach ($entering in @($true,$false,$true,$false)) {
        $before = $completion.Count
        $null = $transition.Invoke($null,[object[]]@(
            $drawer,$translation,$entering,$completed))
        $expectedOpacity = if ($entering) { 1 } else { 0 }
        $expectedX = if ($entering) { 0 } else { 440 }
        if ($drawer.Opacity -ne $expectedOpacity -or $translation.X -ne $expectedX -or
            $drawer.HasAnimatedProperties -or $translation.HasAnimatedProperties -or
            $completion.Count -ne $before + 1 -or $drawer.IsLoaded -or
            [Windows.PresentationSource]::FromVisual($drawer)) {
            throw 'Unopened theme drawer did not settle and complete without live animation'
        }
    }
    Write-Host 'PASS theme-drawer enter/leave, repeated close and unloaded completion without a live window'
}
function Test-ContextMenuTheme($Window) {
    $menuStyle = $Window.Resources[[Windows.Controls.ContextMenu]]
    $itemStyle = $Window.Resources[[Windows.Controls.MenuItem]]
    $separatorStyle = $Window.Resources[[Windows.Controls.Separator]]
    if (-not $menuStyle -or -not $itemStyle -or -not $separatorStyle -or
        $menuStyle.TargetType -ne [Windows.Controls.ContextMenu] -or
        $itemStyle.TargetType -ne [Windows.Controls.MenuItem] -or
        $separatorStyle.TargetType -ne [Windows.Controls.Separator]) {
        throw 'Missing shared context menu, item or separator theme'
    }
    $menu = [Windows.Controls.ContextMenu]::new()
    $menu.Style = $menuStyle
    $menu.ItemContainerStyle = $itemStyle
    $null = $menu.ApplyTemplate()
    $menuChrome = $menu.Template.FindName('ContextMenuChrome',$menu)
    if (-not $menuChrome -or $menuChrome.CornerRadius.TopLeft -ne 8 -or
        $menu.Padding.Left -ne 4 -or $menu.FontSize -ne 13) {
        throw 'Closed context menu did not materialize its shared chrome'
    }
    $item = [Windows.Controls.MenuItem]::new()
    $item.Style = $itemStyle
    $item.Header = 'Offline menu item'
    $item.IsCheckable = $true
    $item.IsChecked = $true
    $item.InputGestureText = 'Ctrl+S'
    $child = [Windows.Controls.MenuItem]::new()
    $child.Style = $itemStyle
    $child.Header = 'Offline submenu item'
    $null = $item.Items.Add($child)
    $null = $item.ApplyTemplate()
    $itemChrome = $item.Template.FindName('MenuItemChrome',$item)
    $check = $item.Template.FindName('MenuCheck',$item)
    $arrow = $item.Template.FindName('MenuSubmenuArrow',$item)
    $popup = $item.Template.FindName('PART_Popup',$item)
    if (-not $itemChrome -or $itemChrome.CornerRadius.TopLeft -ne 4 -or
        $item.MinHeight -ne 32 -or $item.Padding.Left -ne 12 -or
        $check.Visibility -ne [Windows.Visibility]::Visible -or
        $arrow.Visibility -ne [Windows.Visibility]::Visible -or
        -not $popup -or $item.IsSubmenuOpen) {
        throw 'Context menu item lost its check, submenu or compact shared theme'
    }
    $separator = [Windows.Controls.Separator]::new()
    $separator.Style = $separatorStyle
    $null = $separator.ApplyTemplate()
    if (-not $separator.Template -or $separator.Height -ne 9) {
        throw 'Context menu separator did not use its shared theme'
    }
    Write-Host 'PASS shared context menu, checked item, closed submenu and separator styles without opening popups'
}
function Test-RangeControlTemplates($Window) {
    $sliderStyle = $Window.Resources[[Windows.Controls.Slider]]
    $scrollStyle = $Window.Resources[[Windows.Controls.Primitives.ScrollBar]]
    if (-not $sliderStyle -or -not $scrollStyle) {
        throw 'Missing shared slider or scrollbar theme'
    }
    foreach ($orientation in @(
        [Windows.Controls.Orientation]::Horizontal,
        [Windows.Controls.Orientation]::Vertical)) {
        $slider = [Windows.Controls.Slider]::new()
        $slider.Style = $sliderStyle
        $slider.Orientation = $orientation
        $slider.Minimum = 0
        $slider.Maximum = 10
        $slider.Value = 4
        $slider.ApplyTemplate() | Out-Null
        $track = $slider.Template.FindName('PART_Track',$slider)
        if (-not $track -or $track.Orientation -ne $orientation -or
            $track.Minimum -ne 0 -or $track.Maximum -ne 10 -or $track.Value -ne 4 -or
            -not $track.Thumb -or
            $track.Thumb -isnot [Windows.Controls.Primitives.Thumb]) {
            throw "Slider $orientation did not preserve its interactive Track and range binding"
        }
        if ($track.DecreaseRepeatButton.Command -ne [Windows.Controls.Slider]::DecreaseLarge -or
            $track.IncreaseRepeatButton.Command -ne [Windows.Controls.Slider]::IncreaseLarge) {
            throw "Slider $orientation did not preserve large-step track commands"
        }
        if ($orientation -eq [Windows.Controls.Orientation]::Horizontal) {
            if ($slider.MinHeight -ne 32) { throw 'Horizontal slider hit target changed' }
        }
        elseif ($slider.MinWidth -ne 32) {
            throw 'Vertical slider hit target changed'
        }
    }
    foreach ($orientation in @(
        [Windows.Controls.Orientation]::Vertical,
        [Windows.Controls.Orientation]::Horizontal)) {
        $scroll = [Windows.Controls.Primitives.ScrollBar]::new()
        $scroll.Style = $scrollStyle
        $scroll.Orientation = $orientation
        $scroll.Minimum = 0
        $scroll.Maximum = 100
        $scroll.ViewportSize = 20
        $scroll.ApplyTemplate() | Out-Null
        $track = $scroll.Template.FindName('PART_Track',$scroll)
        if (-not $track -or $track.Orientation -ne $orientation -or
            $track.Minimum -ne 0 -or $track.Maximum -ne 100 -or
            $track.ViewportSize -ne 20 -or -not $track.Thumb) {
            throw "Scrollbar $orientation did not preserve Track, viewport and drag behavior"
        }
        $decreaseCommand = if ($orientation -eq [Windows.Controls.Orientation]::Vertical) {
            [Windows.Controls.Primitives.ScrollBar]::PageUpCommand
        } else { [Windows.Controls.Primitives.ScrollBar]::PageLeftCommand }
        $increaseCommand = if ($orientation -eq [Windows.Controls.Orientation]::Vertical) {
            [Windows.Controls.Primitives.ScrollBar]::PageDownCommand
        } else { [Windows.Controls.Primitives.ScrollBar]::PageRightCommand }
        if ($track.DecreaseRepeatButton.Command -ne $decreaseCommand -or
            $track.IncreaseRepeatButton.Command -ne $increaseCommand) {
            throw "Scrollbar $orientation lost page scroll commands"
        }
        if ($orientation -eq [Windows.Controls.Orientation]::Vertical) {
            if ($scroll.Width -ne 6) { throw 'Vertical scrollbar no longer matches the official 6px default' }
        }
        elseif ($scroll.Height -ne 6) {
            throw 'Horizontal scrollbar no longer matches the official 6px default'
        }
    }
    Write-Host 'PASS official slider and scrollbar templates retain Track, Thumb, range, viewport, drag and page commands'
}
function Test-UnopenedPicker($Picker, [string]$Name) {
    if ($Picker -isnot [Windows.Controls.Primitives.Popup] -or -not $Picker.Child) {
        throw "$Name did not build a popup with content"
    }
    if ($Picker.Child.IsVisible -or
        [Windows.PresentationSource]::FromVisual($Picker.Child)) {
        throw "$Name unexpectedly attached its popup content to a presentation source"
    }
    $surface = $Picker.Child
    if ($surface -isnot [Windows.Controls.Border] -or -not $surface.Child) {
        throw "$Name did not build the shared picker surface"
    }
    if ($surface.Child -isnot [Windows.Controls.Panel] -and
        $surface.Child -isnot [Windows.Controls.ScrollViewer]) {
        throw "$Name did not expose a layout container for its choices"
    }
    return $surface.Child
}
function Get-KeyboardProfilePickerParts($Content, [string]$Name) {
    if ($Content -isnot [Windows.Controls.Grid] -or
        $Content.RowDefinitions.Count -ne 2) {
        throw "$Name did not separate the scrollable choices from its fixed management command"
    }
    $list = Get-AutomationControl $Content 'KeyboardProfileList'
    $manage = Get-AutomationControl $Content 'KeyboardProfileManage'
    if ($list -isnot [Windows.Controls.ScrollViewer] -or
        $list.Content -isnot [Windows.Controls.StackPanel] -or
        $list.VerticalScrollBarVisibility -ne [Windows.Controls.ScrollBarVisibility]::Auto -or
        $list.HorizontalScrollBarVisibility -ne [Windows.Controls.ScrollBarVisibility]::Disabled -or
        $list.MaxHeight -lt 64 -or $list.MaxHeight -gt 280 -or
        [Windows.Controls.Grid]::GetRow($list) -ne 0 -or
        $manage -isnot [Windows.Controls.Button] -or
        $manage.Content -ne '配置管理' -or
        [Windows.Controls.Grid]::GetRow($manage) -ne 1 -or
        -not [Object]::ReferenceEquals($manage.Parent,$Content) -or
        -not $Content.RowDefinitions[1].Height.IsAuto) {
        throw "$Name lost its bounded scrolling list or fixed management command"
    }
    return [pscustomobject]@{
        List = $list
        Choices = $list.Content
        Manage = $manage
    }
}
function Test-PickerView($Picker, [Windows.Size]$Size, [string]$Name) {
    $surface = $Picker.Child
    $holder = [Windows.Window]::new()
    $holder.Background = $surface.Background
    $Picker.Child = $null
    try {
        $holder.Content = $surface
        Test-OfflineView $holder $Size $Name
    }
    finally {
        $holder.Content = $null
        $Picker.Child = $surface
    }
}
function Test-PreviewResource([string]$Name, [int]$MinimumWidth = 100, [int]$MinimumHeight = 100) {
    $stream = $app.GetManifestResourceStream($Name)
    if (-not $stream) { throw "Missing preview resource $Name" }
    try {
        if ($stream.Length -le 0) { throw "Empty preview resource $Name" }
        $frame = [Windows.Media.Imaging.BitmapFrame]::Create(
            $stream,[Windows.Media.Imaging.BitmapCreateOptions]::PreservePixelFormat,
            [Windows.Media.Imaging.BitmapCacheOption]::OnLoad)
        if ($frame.PixelWidth -lt $MinimumWidth -or $frame.PixelHeight -lt $MinimumHeight) {
            throw "Invalid resource dimensions $Name"
        }
        $pixels = [Windows.Media.Imaging.FormatConvertedBitmap]::new(
            $frame,[Windows.Media.PixelFormats]::Pbgra32,$null,0)
        $stride = $pixels.PixelWidth * 4
        $bytes = [byte[]]::new($stride * $pixels.PixelHeight)
        $pixels.CopyPixels($bytes,$stride,0)
        $visible = $false
        for ($i = 3; $i -lt $bytes.Length; $i += 4) {
            if ($bytes[$i] -ne 0) { $visible = $true; break }
        }
        if (-not $visible) { throw "Transparent preview resource $Name" }
    }
    finally { $stream.Dispose() }
    Write-Host "PASS preview resource $Name"
}
function Test-OfficialMenuIcons {
    $names = @(
        'key','dpi','performance','params','macro','config','other',
        'device-mouse','device-keyboard','config-selector',
        'light','keyboard-key','music'
    )
    $resources = @($app.GetManifestResourceNames() | Where-Object {
        $_.StartsWith('PulseDrive.App.Assets.OfficialAtk.menu-icons.',$true,
            [Globalization.CultureInfo]::InvariantCulture) -and $_.EndsWith('.svg')
    })
    if ($resources.Count -ne $names.Count) {
        throw "Expected $($names.Count) embedded official menu icons, found $($resources.Count)"
    }
    $iconType = $app.GetType('PulseDrive.App.OfficialVectorIcon',$true)
    $constructor = $iconType.GetConstructor($binding,$null,[type[]]@([string]),$null)
    if (-not $constructor) { throw 'Missing official menu icon constructor' }
    foreach ($name in $names) {
        $resource = "PulseDrive.App.Assets.OfficialAtk.menu-icons.$name.svg"
        if ($resources -notcontains $resource) { throw "Missing embedded menu icon $name" }
        $icon = $constructor.Invoke([object[]]@($name))
        $icon.Width = 20
        $icon.Height = 20
        $icon.Measure([Windows.Size]::new(20,20))
        $icon.Arrange([Windows.Rect]::new(0,0,20,20))
        $bitmap = [Windows.Media.Imaging.RenderTargetBitmap]::new(
            20,20,96,96,[Windows.Media.PixelFormats]::Pbgra32)
        $bitmap.Render($icon)
        $pixels = [byte[]]::new(20 * 20 * 4)
        $bitmap.CopyPixels($pixels,20 * 4,0)
        $visible = $false
        for ($offset = 3; $offset -lt $pixels.Length; $offset += 4) {
            if ($pixels[$offset] -ne 0) { $visible = $true; break }
        }
        if (-not $visible -or $icon.ActualWidth -ne 20 -or $icon.ActualHeight -ne 20) {
            throw "Official menu icon $name did not render inside its 20px surface"
        }
    }
    Write-Host 'PASS all 13 embedded official menu icons parse and render nonempty at 20px'
}
function Test-OfficialIconTint($Icon, [string]$Name) {
    $Icon.Measure([Windows.Size]::new(12,12))
    $Icon.Arrange([Windows.Rect]::new(0,0,12,12))
    $bitmap = [Windows.Media.Imaging.RenderTargetBitmap]::new(
        12,12,96,96,[Windows.Media.PixelFormats]::Pbgra32)
    $bitmap.Render($Icon)
    $pixels = [byte[]]::new(12 * 12 * 4)
    $bitmap.CopyPixels($pixels,12 * 4,0)
    $foreground = $Icon.Foreground
    if ($foreground -isnot [Windows.Media.SolidColorBrush]) {
        throw "$Name does not expose a solid foreground for tint verification"
    }
    $visible = 0
    $transparent = 0
    for ($offset = 0; $offset -lt $pixels.Length; $offset += 4) {
        $alpha = $pixels[$offset + 3]
        if ($alpha -eq 0) { $transparent++; continue }
        $visible++
        foreach ($channel in @(
            @(0,$foreground.Color.B),@(1,$foreground.Color.G),@(2,$foreground.Color.R))) {
            $expected = [double]$channel[1] * $alpha / 255
            if ([Math]::Abs($pixels[$offset + [int]$channel[0]] - $expected) -gt 2) {
                throw "$Name did not tint its alpha mask with the current foreground"
            }
        }
    }
    if ($visible -eq 0 -or $transparent -eq 0 -or
        $Icon.ActualWidth -ne 12 -or $Icon.ActualHeight -ne 12) {
        throw "$Name did not render a bounded, nonempty 12px icon"
    }
}
function Test-OfficialLightingIcons {
    $names = @('breath','flowers','neon','normal','off','rain','scan','snow','wave','wind')
    $resources = @($app.GetManifestResourceNames() | Where-Object {
        $_.StartsWith('PulseDrive.App.Assets.OfficialAtk.light-effects.',$true,
            [Globalization.CultureInfo]::InvariantCulture) -and $_.EndsWith('.png')
    })
    if ($resources.Count -ne $names.Count) {
        throw "Expected $($names.Count) embedded official lighting masks, found $($resources.Count)"
    }
    $iconType = $app.GetType('PulseDrive.App.OfficialVectorIcon',$true)
    $constructor = $iconType.GetConstructor($binding,$null,[type[]]@([string]),$null)
    if (-not $constructor) { throw 'Missing official lighting icon constructor' }
    foreach ($name in $names) {
        $resource = "PulseDrive.App.Assets.OfficialAtk.light-effects.$name.png"
        if ($resources -notcontains $resource) { throw "Missing embedded lighting mask $name" }
        $stream = $app.GetManifestResourceStream($resource)
        try {
            $frame = [Windows.Media.Imaging.BitmapFrame]::Create(
                $stream,[Windows.Media.Imaging.BitmapCreateOptions]::PreservePixelFormat,
                [Windows.Media.Imaging.BitmapCacheOption]::OnLoad)
            if ($frame.PixelWidth -ne 160 -or $frame.PixelHeight -ne 160) {
                throw "Official lighting mask $name is not 160x160"
            }
            $image = [Windows.Media.Imaging.FormatConvertedBitmap]::new(
                $frame,[Windows.Media.PixelFormats]::Pbgra32,$null,0)
            $pixels = [byte[]]::new(160 * 160 * 4)
            $image.CopyPixels($pixels,160 * 4,0)
            $visible = 0
            $transparent = 0
            for ($offset = 3; $offset -lt $pixels.Length; $offset += 4) {
                if ($pixels[$offset] -eq 0) { $transparent++ } else { $visible++ }
            }
            if ($visible -eq 0 -or $transparent -eq 0) {
                throw "Official lighting mask $name lost its visible or transparent alpha pixels"
            }
        }
        finally { $stream.Dispose() }
        $icon = $constructor.Invoke([object[]]@("effect:$name"))
        $icon.Width = 12
        $icon.Height = 12
        foreach ($color in @('#FF387AC8','#D9C25486')) {
            $icon.Foreground = [Windows.Media.BrushConverter]::new().ConvertFromString($color)
            Test-OfficialIconTint $icon "Official lighting icon $name / $color"
        }
    }
    $fallback = $constructor.Invoke([object[]]@('light'))
    $fallback.Width = 12
    $fallback.Height = 12
    $fallback.Foreground = [Windows.Media.Brushes]::White
    Test-OfficialIconTint $fallback 'Official lighting fallback menu icon'
    Write-Host 'PASS all 10 official 160px lighting masks retain alpha and tint correctly at 12px'
}
function Test-KeyboardEffectChoices($Source, $Choices, [string]$Name) {
    if ($Choices -isnot [Windows.Controls.Primitives.UniformGrid] -or
        $Choices.Columns -ne 3 -or $Choices.Margin.Top -ne 8 -or
        $Choices.Margin.Right -ne -8 -or $Choices.Children.Count -ne $Source.Items.Count) {
        throw "$Name lost its three-column lighting choices or official 8px spacing"
    }
    $iconNames = @{
        '关闭' = 'effect:off'; '常亮模式' = 'effect:neon'; '呼吸模式' = 'effect:breath'
        '梦幻彩虹' = 'effect:normal'; '雨中漫步' = 'effect:rain'; '踏雪无痕' = 'effect:snow'
        '川流不息' = 'effect:wave'; '随波逐流' = 'effect:wave'; '正弦光波' = 'effect:wave'
        '左右扫描' = 'effect:scan'; '旋转风车' = 'effect:flowers'; '花开富贵' = 'effect:flowers'
        '自定义模式' = 'effect:wind'
    }
    foreach ($index in 0..($Source.Items.Count - 1)) {
        $option = $Source.Items[$index]
        $label = ([string]$option.Content).Replace('（逐键配色）','').Replace('（待验证）','')
        $choice = $Choices.Children[$index]
        $content = $choice.Content
        if ($choice -isnot [Windows.Controls.Button] -or
            $choice.Height -ne 32 -or $choice.MinHeight -ne 32 -or
            $choice.FontSize -ne 14 -or $choice.FontWeight -ne [Windows.FontWeights]::Normal -or
            $choice.Padding.Left -ne 16 -or $choice.Padding.Right -ne 4 -or
            $choice.Padding.Top -ne 0 -or $choice.Padding.Bottom -ne 0 -or
            $choice.Margin.Right -ne 8 -or $choice.Margin.Bottom -ne 8 -or
            $choice.BorderThickness -ne [Windows.Thickness]::new(0) -or
            $choice.HorizontalContentAlignment -ne [Windows.HorizontalAlignment]::Stretch -or
            $content -isnot [Windows.Controls.Grid] -or
            $content.ColumnDefinitions.Count -ne 2 -or $content.Children.Count -ne 2 -or
            -not $content.ColumnDefinitions[0].Width.IsAuto -or
            -not $content.ColumnDefinitions[1].Width.IsStar -or
            [Windows.Automation.AutomationProperties]::GetName($choice) -ne $label) {
            throw "$Name choice $index lost its official 32px button geometry or accessible label"
        }
        $icon = $content.Children[0]
        $text = $content.Children[1]
        $expectedIcon = if ($iconNames.ContainsKey($label)) { $iconNames[$label] } else { 'light' }
        $null = $choice.ApplyTemplate()
        $chrome = $choice.Template.FindName('KeyboardEffectChoiceChrome',$choice)
        $outline = $choice.Template.FindName('KeyboardEffectStateOutline',$choice)
        if ($icon.GetType().Name -ne 'OfficialVectorIcon' -or
            $icon.GetType().GetProperty('IconName',$binding).GetValue($icon,$null) -ne $expectedIcon -or
            $icon.Width -ne 12 -or $icon.Height -ne 12 -or
            $icon.Margin.Right -ne 8 -or
            $text -isnot [Windows.Controls.TextBlock] -or $text.Text -ne $label -or
            $text.FontSize -ne 14 -or $text.TextTrimming -ne [Windows.TextTrimming]::CharacterEllipsis -or
            $text.TextWrapping -ne [Windows.TextWrapping]::NoWrap -or
            [Windows.Controls.Grid]::GetColumn($text) -ne 1 -or
            $choice.IsEnabled -ne ($Source.IsEnabled -and $option.IsEnabled) -or
            $chrome -isnot [Windows.Controls.Border] -or
            $chrome.CornerRadius.TopLeft -ne 4 -or
            $outline -isnot [Windows.Controls.Border] -or
            $outline.BorderThickness -ne [Windows.Thickness]::new(1) -or
            $outline.CornerRadius.TopLeft -ne 4 -or
            $outline.IsHitTestVisible -or
            -not [Object]::ReferenceEquals(
                [Windows.Media.VisualTreeHelper]::GetParent($outline),$outline.Parent)) {
            throw "$Name choice $index lost its 12px official icon, 14px label, or existing enable gate"
        }
        if ($choice.ActualHeight -gt 0) {
            Test-ContainedLayout $outline $choice "$Name choice state outline $index"
            if ($choice.ActualHeight -ne 32 -or $outline.ActualHeight -gt 32) {
                throw "$Name choice state outline escaped its stable 32px control"
            }
        }
        $selected = [Object]::ReferenceEquals($Source.SelectedItem,$option)
        $backgroundRole = if ($selected) { 'Headline' } else { 'Fill6' }
        $foregroundRole = if ($selected) { 'OnAccent' } else { 'Text' }
        $background = $driverThemeType.GetProperty(
            $backgroundRole,$staticBinding).GetValue($null,$null)
        $foreground = $driverThemeType.GetProperty(
            $foregroundRole,$staticBinding).GetValue($null,$null)
        foreach ($actual in @($choice.Foreground,$icon.Foreground,$text.Foreground)) {
            if ($actual -isnot [Windows.Media.SolidColorBrush] -or
                $actual.Color -ne $foreground.Color) {
                throw "$Name choice $index lost its selected/unselected text and icon palette"
            }
        }
        if ($choice.Background -isnot [Windows.Media.SolidColorBrush] -or
            $choice.Background.Color -ne $background.Color) {
            throw "$Name choice $index lost its selected/unselected surface palette"
        }
    }
}
function Test-KeyboardEffectInteraction($Window) {
    $original = Get-WindowField $Window '_keyboardEffect'
    $originalSelection = $original.SelectedItem
    $originalEnabled = $original.ReadLocalValue([Windows.UIElement]::IsEnabledProperty)
    $originalOptions = @($original.Items | ForEach-Object {
        [pscustomobject]@{
            Option = $_
            Enabled = $_.ReadLocalValue([Windows.UIElement]::IsEnabledProperty)
        }
    })
    $source = [Windows.Controls.ComboBox]::new()
    foreach ($item in $originalOptions) {
        $clone = [Windows.Controls.ComboBoxItem]::new()
        $clone.Content = $item.Option.Content
        $clone.Tag = $item.Option.Tag
        $clone.ToolTip = $item.Option.ToolTip
        if ($item.Enabled -ne [Windows.DependencyProperty]::UnsetValue) {
            $clone.IsEnabled = [bool]$item.Enabled
        }
        $source.Items.Add($clone) | Out-Null
    }
    $enabledIndices = @(0..($source.Items.Count - 1) | Where-Object { $source.Items[$_].IsEnabled })
    if ($source.Items.Count -ne 20 -or $enabledIndices.Count -lt 2) {
        throw 'Synthetic lighting fixture did not retain the 20 original options and their enable flags'
    }
    $create = $Window.GetType().GetMethod('CreateKeyboardEffectChoices',$staticBinding)
    if (-not $create) { throw 'Missing keyboard lighting choice presentation route' }
    $source.SelectedIndex = $enabledIndices[0]
    $choices = $create.Invoke($null,[object[]]@($source))
    $holder = [Windows.Window]::new()
    $holder.Background = $driverThemeType.GetProperty('Window',$staticBinding).GetValue($null,$null)
    $holder.Content = $choices
    $previousAppearance = $driverThemeType.GetProperty(
        'AppearanceMode',$staticBinding).GetValue($null,$null)
    try {
        foreach ($mode in @('light','dark')) {
            $null = $setAppearanceMode.Invoke($null,[object[]]@($mode,$false))
            foreach ($index in $enabledIndices) {
                $choices.Children[$index].RaiseEvent([Windows.RoutedEventArgs]::new(
                    [Windows.Controls.Primitives.ButtonBase]::ClickEvent))
                if (-not [Object]::ReferenceEquals($source.SelectedItem,$source.Items[$index])) {
                    throw "Synthetic lighting choice $index did not select its original option in $mode appearance"
                }
                Test-KeyboardEffectChoices $source $choices "Synthetic lighting / $mode"
            }
            Test-OfflineView $holder ([Windows.Size]::new(560,360)) "KeyboardEffectChoices-$mode"
            Test-KeyboardEffectChoices $source $choices "Rendered synthetic lighting / $mode"
            foreach ($choice in $choices.Children) {
                Test-ContainedLayout $choice.Content $choice "Synthetic lighting label / $mode"
            }
            $source.IsEnabled = $false
            Test-KeyboardEffectChoices $source $choices "Disabled synthetic lighting / $mode"
            $source.IsEnabled = $true
            Test-KeyboardEffectChoices $source $choices "Re-enabled synthetic lighting / $mode"
            Test-OfflineView $holder ([Windows.Size]::new(360,360)) "KeyboardEffectChoices-$mode-compact"
            Test-KeyboardEffectChoices $source $choices "Rendered compact synthetic lighting / $mode"
        }
    }
    finally {
        $holder.Content = $null
        $null = $setAppearanceMode.Invoke($null,[object[]]@($previousAppearance,$false))
    }
    if (-not [Object]::ReferenceEquals($original.SelectedItem,$originalSelection) -or
        -not [Object]::Equals(
            $original.ReadLocalValue([Windows.UIElement]::IsEnabledProperty),$originalEnabled)) {
        throw 'Synthetic lighting interactions modified the actual main-window source'
    }
    foreach ($item in $originalOptions) {
        if (-not [Object]::Equals(
            $item.Option.ReadLocalValue([Windows.UIElement]::IsEnabledProperty),$item.Enabled)) {
            throw 'Synthetic lighting interactions modified an actual effect support flag'
        }
    }
    Write-Host 'PASS all 20 original lighting choices, local-only selection, enable gates and light/dark icon palettes'
}
function Test-SidebarWarningTheme($Window) {
    $scanError = $Window.GetType().GetField('_scanError',$binding)
    $update = $Window.GetType().GetMethod('UpdateSidebarStatus',$binding)
    $endpoints = Get-WindowField $Window '_endpoints'
    if (-not $scanError -or -not $update -or $endpoints.Count -ne 0 -or
        (Get-WindowField $Window '_busy') -or
        (Get-WindowField $Window '_keyboardObservation') -or
        (Get-WindowField $Window '_mouseObservation')) {
        throw 'Sidebar warning fixture requires a new, unloaded main window with no device observations'
    }
    $previousError = $scanError.GetValue($Window)
    $previousAppearance = $driverThemeType.GetProperty(
        'AppearanceMode',$staticBinding).GetValue($null,$null)
    try {
        $scanError.SetValue($Window,'Offline synthetic scan error')
        $null = $update.Invoke($Window,[object[]]@())
        foreach ($mode in @('dark','light')) {
            $null = $setAppearanceMode.Invoke($null,[object[]]@($mode,$false))
            $status = Get-WindowField $Window '_railDeviceStatus'
            $warning = $driverThemeType.GetProperty('Warning',$staticBinding).GetValue($null,$null)
            if ($status.Text -ne '扫描失败' -or
                $status.Foreground -isnot [Windows.Media.SolidColorBrush] -or
                $status.Foreground.Color -ne $warning.Color) {
                throw "Sidebar scan warning lost its state color while switching to $mode appearance"
            }
            if (-not [Object]::ReferenceEquals(
                    (Get-WindowField $Window '_endpoints'),$endpoints) -or
                $endpoints.Count -ne 0 -or (Get-WindowField $Window '_busy') -or
                (Get-WindowField $Window '_keyboardObservation') -or
                (Get-WindowField $Window '_mouseObservation')) {
                throw 'Synthetic sidebar theme check unexpectedly changed device state'
            }
        }
    }
    finally {
        $scanError.SetValue($Window,$previousError)
        $null = $setAppearanceMode.Invoke($null,[object[]]@($previousAppearance,$false))
        $null = $update.Invoke($Window,[object[]]@())
    }
    Write-Host 'PASS sidebar scan-warning color survives light/dark switching without device operations'
}
function Test-AtkKeyboardBoard($Canvas, [string]$Name, [bool]$CheckNeutralColor = $false,
    [bool]$RequireAutomationIds = $false) {
    $keys = @($Canvas.Children | Where-Object { $_ -is [Windows.Controls.Button] })
    $numbers = @($keys | ForEach-Object { [int]$_.Tag } | Sort-Object -Unique)
    if ($Canvas.Width -ne 618 -or $Canvas.Height -ne 237 -or
        $keys.Count -ne 87 -or $numbers.Count -ne 87 -or
        $numbers[0] -ne 1 -or $numbers[-1] -ne 87) {
        throw "$Name did not retain all 87 bounded F87 key buttons"
    }
    $innerFrame = $Canvas.Parent
    $outerFrame = if ($innerFrame -is [Windows.Media.Visual]) {
        [Windows.Media.VisualTreeHelper]::GetParent($innerFrame)
    } else { $null }
    $fill = $driverThemeType.GetProperty('Fill',$staticBinding).GetValue($null,$null)
    $line = $driverThemeType.GetProperty('Line',$staticBinding).GetValue($null,$null)
    $outerShadow = if ($outerFrame -is [Windows.Controls.Border]) { $outerFrame.Effect } else { $null }
    $innerShadow = if ($innerFrame -is [Windows.Controls.Border]) { $innerFrame.Effect } else { $null }
    if ($innerFrame -isnot [Windows.Controls.Border] -or
        [Windows.Automation.AutomationProperties]::GetAutomationId($innerFrame) -ne 'AtkKeyboardFrame' -or
        $outerFrame -isnot [Windows.Controls.Border] -or
        -not [Object]::ReferenceEquals($innerFrame.Child,$Canvas) -or
        -not [Object]::ReferenceEquals($innerFrame.Background,$fill) -or
        -not [Object]::ReferenceEquals($innerFrame.BorderBrush,$line) -or
        $innerFrame.CornerRadius.TopLeft -ne 8 -or $innerFrame.Padding.Left -ne 10 -or
        $innerFrame.Padding.Top -ne 10 -or $innerFrame.BorderThickness.Left -ne 1 -or
        $outerShadow -isnot [Windows.Media.Effects.DropShadowEffect] -or
        $outerShadow.BlurRadius -ne 20 -or $outerShadow.ShadowDepth -ne 4 -or
        [Math]::Abs($outerShadow.Opacity - 0.10) -gt 0.001 -or
        $innerShadow -isnot [Windows.Media.Effects.DropShadowEffect] -or
        $innerShadow.BlurRadius -ne 8 -or $innerShadow.ShadowDepth -ne 2 -or
        [Math]::Abs($innerShadow.Opacity - 0.06) -gt 0.001) {
        throw "$Name did not use the shared ATK keyboard frame"
    }
    $dark = [bool]$driverThemeType.GetProperty('IsDarkAppearance',$staticBinding).GetValue($null,$null)
    $expectedKeyColor = if ($dark) { '#FF121317' } else { '#FFF4F4F6' }
    foreach ($key in $keys) {
        $left = [Windows.Controls.Canvas]::GetLeft($key)
        $top = [Windows.Controls.Canvas]::GetTop($key)
        $captionBox = $key.Content
        $labels = if ($captionBox -is [Windows.Controls.Viewbox] -and $captionBox.Child) {
            @(Get-VisualDescendants $captionBox.Child | Where-Object {
                $_ -is [Windows.Controls.TextBlock]
            })
        } else { @() }
        $null = $key.ApplyTemplate()
        $chrome = $key.Template.FindName('AtkKeyChrome',$key)
        if ($key.Width -le 5 -or $key.Height -le 5 -or
            [Double]::IsNaN($left) -or [Double]::IsNaN($top) -or
            $left -lt 0 -or $top -lt 0 -or
            $left + $key.Width -gt $Canvas.Width + 0.1 -or
            $top + $key.Height -gt $Canvas.Height + 0.1 -or
            $captionBox -isnot [Windows.Controls.Viewbox] -or
            $captionBox.Width -ne $key.Width - 5 -or
            $captionBox.Height -ne $key.Height - 5 -or
            $captionBox.Stretch -ne [Windows.Media.Stretch]::Uniform -or
            $captionBox.StretchDirection -ne [Windows.Controls.StretchDirection]::DownOnly -or
            $labels.Count -lt 1 -or [String]::IsNullOrWhiteSpace($labels[0].Text) -or
            [String]::IsNullOrWhiteSpace([string]$key.ToolTip) -or
            [String]::IsNullOrWhiteSpace([Windows.Automation.AutomationProperties]::GetName($key)) -or
            $chrome -isnot [Windows.Controls.Border] -or $chrome.CornerRadius.TopLeft -ne 3) {
            throw "$Name key $($key.Tag) lost its bounded label, ATK key template, or accessible name"
        }
        if ($RequireAutomationIds -and
            [Windows.Automation.AutomationProperties]::GetAutomationId($key) -ne "KeyboardKey$($key.Tag)") {
            throw "$Name key $($key.Tag) lost its stable selection automation id"
        }
        if ($CheckNeutralColor -and
            [Windows.Automation.AutomationProperties]::GetItemStatus($key) -ne 'selected' -and
            ($key.Background -isnot [Windows.Media.SolidColorBrush] -or
                $key.Background.Color.ToString() -ne $expectedKeyColor)) {
            throw "$Name key $($key.Tag) did not follow the shared light/dark key palette"
        }
    }
}
function Test-SharedDriverShell($Window, [bool]$Collapsed, [int]$NavigationCount) {
    $headerRow = Get-WindowField $Window '_shellHeaderRow'
    $sidebar = Get-WindowField $Window '_sidebar'
    $deviceCard = Get-WindowField $Window '_deviceCard'
    $profileCard = Get-WindowField $Window '_profileCard'
    $expectedWidth = if ($Collapsed) { 56 } else { 226 }
    if ($headerRow.Height.Value -ne 48 -or $sidebar.Width -ne $expectedWidth) {
        throw 'Shared driver shell lost its 48px header or 56/226px sidebar width'
    }
    if ($deviceCard.Height -ne 56 -or $profileCard.Height -ne 48) {
        throw 'Device and profile selectors lost their official 56px/48px heights'
    }
    $sidebarContent = Get-WindowField $Window '_sidebarContent'
    $navigation = Get-WindowField $Window '_sectionNavigation'
    if (-not [Object]::ReferenceEquals($navigation.Parent,$sidebarContent) -or
        $navigation.Children.Count -ne $NavigationCount) {
        throw 'Device navigation is not in the shared sidebar or has the wrong item count'
    }
    $mouseTab = Get-WindowField $Window '_mouseNavigation'
    $keyboardTab = Get-WindowField $Window '_keyboardNavigation'
    $selectedDevice = Get-WindowField $Window '_selectedDevice'
    $activeTab = if ($selectedDevice -eq [PulseDrive.Core.Devices.DeviceFamily]::AulaF87Pro) {
        $keyboardTab
    } else { $mouseTab }
    $inactiveTab = if ([Object]::ReferenceEquals($activeTab,$mouseTab)) {
        $keyboardTab
    } else { $mouseTab }
    $shellBackgroundColor = $Window.GetType().GetMethod(
        'ShellBackgroundColor',$staticBinding)
    $shellPrimaryColor = $Window.GetType().GetMethod(
        'ShellPrimaryColor',$staticBinding)
    $expectedActiveBackground = $shellBackgroundColor.Invoke($null,[object[]]@([double]0.20))
    $expectedInactiveBackground = $shellBackgroundColor.Invoke($null,[object[]]@([double]0.08))
    $expectedActiveBorder = $shellBackgroundColor.Invoke($null,[object[]]@([double]0.16))
    $expectedTabHover = $shellPrimaryColor.Invoke($null,[object[]]@([double]0.40))
    $accentColor = $driverThemeType.GetProperty('Accent',$staticBinding).GetValue($null,$null).Color
    $expectedPrimary40 = [Windows.Media.Color]::FromArgb(
        [byte][Math]::Round(.40 * 255),$accentColor.R,$accentColor.G,$accentColor.B)
    $expectedHeadline = $driverThemeType.GetProperty('Headline',$staticBinding).GetValue($null,$null).Color
    $expectedPrimaryText = $driverThemeType.GetProperty('Text',$staticBinding).GetValue($null,$null).Color
    foreach ($tab in @($activeTab,$inactiveTab)) {
        $tabChrome = $tab.Template.LoadContent()
        $active = [Object]::ReferenceEquals($tab,$activeTab)
        $expectedBackground = if ($active) { $expectedActiveBackground } else { $expectedInactiveBackground }
        $expectedForeground = if ($active) { $expectedHeadline } else { $expectedPrimaryText }
        $expectedBorder = if ($active) { $expectedActiveBorder } else { [Windows.Media.Colors]::Transparent }
        if ($tab.Content -isnot [Windows.Controls.TextBlock] -or
            $tab.Height -ne 28 -or $tab.MaxWidth -ne 160 -or
            $tab.Padding -ne [Windows.Thickness]::new(20,6,16,6) -or
            $tab.Margin.Right -ne 4 -or
            $tabChrome -isnot [Windows.Controls.Border] -or
            $tabChrome.CornerRadius.TopLeft -ne 30 -or
            $tab.Background.Color -ne $expectedBackground -or
            $tab.Foreground.Color -ne $expectedForeground -or
            $tab.BorderBrush.Color -ne $expectedBorder) {
            throw 'Device tab lost the official 28px pill, padding, or active/default color states'
        }
    }
    if ($expectedTabHover -ne $expectedPrimary40) {
        throw 'Device tab hover no longer follows the official primary-40 token'
    }
    $isAula = $driverThemeType.GetMethod('IsAula',$staticBinding)
    if (-not $isAula -or $isAula.Invoke($null,[object[]]@($Window))) {
        throw 'Main window retained the device-specific AULA theme scope'
    }
    $dark = [bool]$driverThemeType.GetProperty('IsDarkAppearance',$staticBinding).GetValue($null,$null)
    $expectedWindow = if ($dark) { '#FF0F0F0F' } else { '#FFEDEEF3' }
    if ($Window.Background -isnot [Windows.Media.SolidColorBrush] -or
        $Window.Background.Color.ToString() -ne $expectedWindow) {
        throw "Shared driver shell did not follow the $($driverThemeType.GetProperty('AppearanceMode',$staticBinding).GetValue($null,$null)) palette"
    }
    foreach ($button in $navigation.Children) {
        $content = $button.Content
        $selectionMark = if ($content -is [Windows.Controls.Grid] -and $content.Children.Count -gt 2) {
            $content.Children[2]
        } else { $null }
        $icon = if ($content -is [Windows.Controls.Grid] -and $content.Children.Count -gt 0) {
            $content.Children[0]
        } else { $null }
        $isSelected = $button.Tag -eq 'selected'
        $expectedBackground = if ($isSelected) {
            $shellBackgroundColor.Invoke($null,[object[]]@([double]0.08))
        } else { [Windows.Media.Colors]::Transparent }
        $backgroundMatches = if ($isSelected) {
            $button.Background.Color -eq $expectedBackground
        } else {
            $button.Background.Color.A -eq 0
        }
        $expectedMark = $shellBackgroundColor.Invoke($null,[object[]]@([double]0.25))
        $expectedMarkHeight = if ($Collapsed) { 16 } else { 20 }
        $expectedHorizontalPadding = if ($Collapsed) { 0 } else { 16 }
        $expectedMarkInset = if ($Collapsed) { 2 } else { -16 }
        if ($button.Height -ne 40 -or $button.MinHeight -ne 40 -or
            $button.Padding.Top -ne 8 -or $button.Padding.Bottom -ne 8 -or
            $button.Padding.Left -ne $expectedHorizontalPadding -or
            $button.Padding.Right -ne $expectedHorizontalPadding -or
            -not $backgroundMatches -or
            $icon -isnot [Windows.FrameworkElement] -or
            $icon.GetType().Name -ne 'OfficialVectorIcon' -or
            $icon.Width -ne 20 -or $icon.Height -ne 20 -or
            $selectionMark -isnot [Windows.Controls.Border] -or
            $selectionMark.Width -ne 3 -or $selectionMark.Height -ne $expectedMarkHeight -or
            $selectionMark.Margin.Left -ne $expectedMarkInset -or
            $selectionMark.Background.Color -ne $expectedMark -or
            ($Collapsed -and [Windows.Controls.ToolTipService]::GetPlacement($button) -ne
                [Windows.Controls.Primitives.PlacementMode]::Right)) {
            throw ("Shared driver nav mismatch {0}, collapsed={1}, selected={2}, padding={3}, background={4}/{5}, " +
                "icon={6}, mark={7}x{8}@{9}/{10}, tip={11}") -f
                [Windows.Automation.AutomationProperties]::GetName($button),$Collapsed,$isSelected,
                $button.Padding,$button.Background.Color.ToString(),$expectedBackground.ToString(),
                $icon.GetType().Name,$selectionMark.Width,$selectionMark.Height,
                $selectionMark.Margin.Left,$expectedMarkInset,
                [Windows.Controls.ToolTipService]::GetPlacement($button)
        }
    }
    foreach ($card in @($deviceCard,$profileCard)) {
        $chrome = $card.Template.LoadContent()
        if ($chrome -isnot [Windows.Controls.Border] -or
            $chrome.CornerRadius.TopLeft -ne 8) {
            throw 'Shared driver selectors lost their 8px corner treatment'
        }
    }
    $selectedDevice = Get-WindowField $Window '_selectedDevice'
    if ($selectedDevice -eq [PulseDrive.Core.Devices.DeviceFamily]::AulaF87Pro) {
        $pages = Get-WindowField $Window '_keyboardPages'
        if ($pages.Count -ne 7) { throw 'Keyboard view is missing a content page' }
        $expectedTitles = @('灯光设置','按键设置','宏设置','性能设置','配置管理','其他设置','音乐律动')
        $expectedIcons = @('light','keyboard-key','macro','params','config','other','music')
        for ($index = 0; $index -lt $expectedTitles.Count; $index++) {
            $button = $navigation.Children[$index]
            $icon = $button.Content.Children[0]
            $iconName = $icon.GetType().GetProperty('IconName',$binding)
            if ([Windows.Automation.AutomationProperties]::GetName($button) -ne $expectedTitles[$index] -or
                $button.Content.Children[1].Text -ne $expectedTitles[$index] -or
                -not $iconName -or $iconName.GetValue($icon,$null) -ne $expectedIcons[$index]) {
                throw "Keyboard menu $index did not retain its official keyboard category and icon"
            }
        }
        $themeSurface = $driverThemeType.GetProperty('Surface',$staticBinding).GetValue($null,$null)
        $expectedSectionCounts = @(3,1,1,1,2,2)
        foreach ($pageIndex in 0..5) {
            $container = if ($pageIndex -eq 0) { $pages[0].Children[0] } else { $pages[$pageIndex] }
            $cards = @(
                foreach ($child in $container.Children) {
                    if ($child -is [Windows.Controls.Border]) { $child }
                    elseif ($child -is [Windows.Controls.Panel]) {
                        $child.Children | Where-Object { $_ -is [Windows.Controls.Border] }
                    }
                }
            )
            if ($cards.Count -ne $expectedSectionCounts[$pageIndex]) {
                throw "Keyboard page $pageIndex lost one of its driver-style sections"
            }
            $cardIndex = 0
            foreach ($card in $cards) {
                $expectedHorizontalPadding = if ($pageIndex -eq 0 -and $cardIndex -eq 0) { 32 } else { 24 }
                if ($card.Background -isnot [Windows.Media.SolidColorBrush] -or
                    $card.Background.Color -ne $themeSurface.Color -or
                    $card.CornerRadius.TopLeft -ne 6 -or
                    $card.BorderThickness.Left -ne 0 -or
                    $card.Padding.Left -ne $expectedHorizontalPadding -or
                    $card.Padding.Right -ne $expectedHorizontalPadding -or
                    $card.Padding.Top -ne 24 -or $card.Padding.Bottom -ne 24 -or
                    $isAula.Invoke($null,[object[]]@(
                        [Windows.FrameworkElement]$card.PSObject.BaseObject))) {
                    throw "Keyboard page $pageIndex lost its full-width driver surface"
                }
                $cardIndex++
            }
        }
        $lightingColumns = $pages[0].Children[0]
        if ($lightingColumns -isnot [Windows.Controls.Grid] -or
            $lightingColumns.ColumnDefinitions.Count -ne 3 -or $lightingColumns.Children.Count -ne 3 -or
            [Windows.Controls.Grid]::GetColumn($lightingColumns.Children[0]) -ne 0 -or
            [Windows.Controls.Grid]::GetColumn($lightingColumns.Children[1]) -ne 1 -or
            [Windows.Controls.Grid]::GetColumn($lightingColumns.Children[2]) -ne 2) {
            throw 'Keyboard lighting did not use the official three-column arrangement'
        }
        $lightingChoiceGrids = @(Get-VisualDescendants $pages[0] | Where-Object {
            $_ -is [Windows.Controls.Primitives.UniformGrid] -and $_.Columns -eq 3 -and $_.Visibility -eq 'Visible'
        })
        if ($lightingChoiceGrids.Count -ne 1) {
            throw 'Keyboard lighting page lost its unique three-column effect chooser'
        }
        $activeSource = if (Get-WindowField $Window '_useSampleLighting') { '_sampleEffect' } else { '_keyboardEffect' }
        Test-KeyboardEffectChoices (Get-WindowField $Window $activeSource) `
            $lightingChoiceGrids[0] 'Main keyboard lighting'
        $pageIndex = Get-WindowField $Window '_keyboardPageIndex'
        $expectsPreview = $pageIndex -eq 0 -or $pageIndex -eq 1
        $preview = Get-WindowField $Window '_previewPanel'
        $surface = Get-WindowField $Window '_contentSurface'
        $previewRow = Get-WindowField $Window '_keyboardPreviewRow'
        $editorRow = Get-WindowField $Window '_keyboardEditorRow'
        $previewClip = $preview.Clip -as [Windows.Media.RectangleGeometry]
        if (($preview.Visibility -eq [Windows.Visibility]::Visible) -ne $expectsPreview -or
            [Windows.Controls.Grid]::GetColumn($surface) -ne 0 -or
            [Windows.Controls.Grid]::GetRow($surface) -ne 1 -or
            [Windows.Controls.Grid]::GetColumnSpan($surface) -ne 2 -or
            -not $previewRow.Height.IsStar -or -not $editorRow.Height.IsStar -or
            $editorRow.Height.Value -ne 1 -or
            ($expectsPreview -and ($previewRow.Height.Value -ne 1 -or
                [Windows.Controls.Grid]::GetRow($preview) -ne 0 -or
                [Windows.Controls.Grid]::GetColumn($preview) -ne 0 -or
                [Windows.Controls.Grid]::GetColumnSpan($preview) -ne 2 -or
                -not $previewClip -or $previewClip.RadiusX -ne 6 -or
                $previewClip.RadiusY -ne 6 -or
                [Math]::Abs($previewClip.Rect.Width - $preview.ActualWidth) -gt 1 -or
                [Math]::Abs($previewClip.Rect.Height - $preview.ActualHeight) -gt 1)) -or
            (-not $expectsPreview -and $previewRow.Height.Value -ne 0)) {
            throw 'Keyboard pages lost the rounded full-width upper preview and lower editor'
        }
        $artwork = Get-WindowField $Window '_deviceArtwork'
        $board = Get-WindowField $artwork '_keyboardCanvas'
        Test-AtkKeyboardBoard $board 'Main keyboard preview' ($pageIndex -ne 0) $true
        if ($pageIndex -eq 0 -and @($board.Children | Where-Object {
            $_.Background -is [Windows.Media.LinearGradientBrush]
        }).Count -ne 87) { throw 'Missing local lighting on the 87 keycaps' }
        $layerTools = Get-WindowField $Window '_keyboardLayerTools'
        $selectionEnabled = $artwork.GetType().GetProperty(
            'KeyboardSelectionEnabled',$binding).GetValue($artwork,$null)
        $assignmentPage = $pageIndex -eq 1
        if (($layerTools.Visibility -eq [Windows.Visibility]::Visible) -ne $assignmentPage -or
            $selectionEnabled -ne ($assignmentPage -and -not (Get-WindowField $Window '_busy')) -or
            $layerTools.Width -ne 136 -or $layerTools.Children.Count -ne 3) {
            throw 'Keyboard layer tools or key selection did not follow the assignment page'
        }
        foreach ($id in @('KeyboardLayerKey','KeyboardLayerFn1')) {
            $layerButton = Get-AutomationControl $layerTools $id
            if ($layerButton.Width -ne 120 -or $layerButton.Height -ne 32 -or
                $layerButton.Content -isnot [Windows.Controls.TextBlock] -or $layerButton.Content.Width -ne 70) {
                throw "$id lost its layer-switch hit area or 70px label"
            }
            if ($assignmentPage -and $layerButton.IsEnabled) {
                $active = [Windows.Automation.AutomationProperties]::GetItemStatus($layerButton) -eq 'selected'
                $role = if ($active) { 'OnAccent' } else { 'Text' }
                if ($layerButton.Content.Foreground.Color -ne $driverThemeType.GetProperty($role,$staticBinding).GetValue($null,$null).Color) {
                    throw "$id did not inherit its $role foreground"
                }
            }
        }
        foreach ($field in @('_applyKeyboardPerKeyButton','_applyKeyboardEffectButton','_saveKeyboardProfileButton')) {
            $button = Get-WindowField $Window $field
            $chrome = $button.Template.LoadContent()
            if ($chrome -isnot [Windows.Controls.Border] -or
                $chrome.CornerRadius.TopLeft -ne 6 -or
                $button.Background -isnot [Windows.Media.SolidColorBrush]) {
                throw "$field did not use the shared driver action-button style"
            }
        }
    }
}
function Test-MacroSegment($Page, [int]$Row, [int]$Index) {
    $bar = Get-AutomationControl $Page "AtkMacroEventState1_$Row"
    $items = @($bar.Children | Where-Object { $_ -is [Windows.Controls.Button] })
    $thumb = Get-AutomationControl $bar 'AtkSegmentIndicator'
    $target = $items[$Index]
    $origin = $target.TranslatePoint([Windows.Point]::new(0,0),$bar)
    $position = $thumb.TranslatePoint([Windows.Point]::new(0,0),$bar)
    if ($items.Count -ne 2 -or $target.ActualWidth -lt 1 -or $thumb.IsHitTestVisible -or
        $target.ActualWidth -ne $thumb.ActualWidth -or $target.ActualHeight -ne $thumb.ActualHeight -or
        [Math]::Abs($origin.X - $position.X) -gt 0.5 -or [Math]::Abs($origin.Y - $position.Y) -gt 0.5 -or
        [Windows.Automation.AutomationProperties]::GetItemStatus($target) -ne 'selected' -or
        [Windows.Automation.AutomationProperties]::GetItemStatus($items[1 - $Index]) -ne 'normal' -or
        $target.Content.Foreground.Color -ne $driverThemeType.GetProperty('OnAccent',$staticBinding).GetValue($null,$null).Color) {
        throw "Macro row $Row lost the selected segment or indicator alignment at index $Index"
    }
}
function Test-UnloadedMotion {
    $theme = $app.GetType('PulseDrive.App.DriverTheme',$true)
    foreach ($name in @('EnterMenu','EnterEditor','EnterDialog','EnterPage')) {
        $method = $theme.GetMethod($name,$staticBinding)
        if (-not $method) { throw "Missing official motion route $name" }
        $surface = [Windows.Controls.Border]::new()
        foreach ($repeat in 0..1) {
            $arguments = if ($name -eq 'EnterPage') {
                [object[]]@($surface,[bool]$repeat)
            } else { [object[]]@($surface) }
            $null = $method.Invoke($null,$arguments)
            if ($surface.IsLoaded -or $surface.IsVisible -or
                $surface.Opacity -ne 1 -or $surface.HasAnimatedProperties -or
                [Windows.PresentationSource]::FromVisual($surface)) {
                throw "$name did not settle its unopened surface without animation"
            }
            $transforms = @($surface.RenderTransform.Children | Where-Object {
                $_ -is [Windows.Media.TranslateTransform] -or $_ -is [Windows.Media.ScaleTransform]
            })
            if ($transforms.Count -ne 1) { throw "$name duplicated its motion transform" }
            $motion = $transforms[0]
            if ($motion -is [Windows.Media.TranslateTransform]) {
                if ($motion.X -ne 0 -or $motion.Y -ne 0 -or $motion.HasAnimatedProperties) {
                    throw "$name left its unopened surface displaced"
                }
            }
            elseif ($motion.ScaleX -ne 1 -or $motion.ScaleY -ne 1 -or $motion.HasAnimatedProperties) {
                throw "$name left its unopened surface scaled"
            }
        }
    }
    $popupMotion = $app.GetType('PulseDrive.App.MainWindow',$true).GetMethod(
        'AttachSidebarPopupMotion',$staticBinding)
    if (-not $popupMotion) { throw 'Missing sidebar popup motion attachment route' }
    Write-Host 'PASS unloaded page, editor, dialog and menu motion settle without a presentation source'
}
function Test-AulaControlSkins {
    $theme = $app.GetType('PulseDrive.App.DriverTheme',$true)
    $applyScope = $theme.GetMethod('ApplyScope',$staticBinding)
    $comboSkin = $theme.GetMethod('UseAulaComboSkin',$staticBinding)
    $switchFactory = $theme.GetMethod('BinarySwitch',$staticBinding)
    $window = [Windows.Window]::new()
    $window.Background = [Windows.Media.BrushConverter]::new().ConvertFromString('#212121')
    $null = $applyScope.Invoke($null,[object[]]@($window,$true))
    $panel = [Windows.Controls.StackPanel]::new()
    $panel.Margin = [Windows.Thickness]::new(20)
    $window.Content = $panel
    $combos = @()
    foreach ($variant in @(0,2,3)) {
        $combo = [Windows.Controls.ComboBox]::new()
        $combo.Width = switch ($variant) { 0 { 236 } 2 { 196 } 3 { 130 } }
        $combo.HorizontalAlignment = [Windows.HorizontalAlignment]::Left
        $combo.Margin = [Windows.Thickness]::new(0,0,0,12)
        $null = $combo.Items.Add('默认选项')
        $null = $combo.Items.Add('可编辑值 123')
        $combo.SelectedIndex = 0
        $null = $comboSkin.Invoke($null,[object[]]@($combo,[int]$variant))
        $panel.Children.Add($combo) | Out-Null
        $combos += $combo
    }
    $check = [Windows.Controls.CheckBox]::new()
    $check.Content = '未选中'
    $panel.Children.Add($check) | Out-Null
    $checked = [Windows.Controls.CheckBox]::new()
    $checked.Content = '已选中'
    $checked.IsChecked = $true
    $panel.Children.Add($checked) | Out-Null
    $radio = [Windows.Controls.RadioButton]::new()
    $radio.Content = '单选项'
    $radio.GroupName = 'AulaOffline'
    $panel.Children.Add($radio) | Out-Null
    $selectedRadio = [Windows.Controls.RadioButton]::new()
    $selectedRadio.Content = '已选单选项'
    $selectedRadio.GroupName = 'AulaOffline'
    $selectedRadio.IsChecked = $true
    $panel.Children.Add($selectedRadio) | Out-Null
    $toggle = $switchFactory.Invoke($null,[object[]]@($false,'离线开关'))
    $toggle.HorizontalAlignment = [Windows.HorizontalAlignment]::Left
    $toggle.Margin = [Windows.Thickness]::new(0,8,0,8)
    $panel.Children.Add($toggle) | Out-Null
    $slider = [Windows.Controls.Slider]::new()
    $slider.Minimum = 0
    $slider.Maximum = 100
    $slider.Value = 45
    $slider.Width = 300
    $slider.HorizontalAlignment = [Windows.HorizontalAlignment]::Left
    $panel.Children.Add($slider) | Out-Null
    $button = [Windows.Controls.Button]::new()
    $button.Content = '确定'
    $button.Width = 120
    $button.HorizontalAlignment = [Windows.HorizontalAlignment]::Left
    $button.Margin = [Windows.Thickness]::new(0,8,0,0)
    $panel.Children.Add($button) | Out-Null
    $size = [Windows.Size]::new(580,530)
    Test-OfflineView $window $size 'Aula-official-control-states'
    for ($index = 0; $index -lt $combos.Count; $index++) {
        $combo = $combos[$index]
        $right = $combo.Template.FindName('AulaComboRight',$combo)
        $left = $combo.Template.FindName('AulaComboLeft',$combo)
        $fill = $combo.Template.FindName('AulaComboFill',$combo)
        $expectedHeight = if ($index -eq 0) { 32 } else { 21 }
        $expectedArrow = if ($index -eq 0) { 23 } else { 21 }
        foreach ($part in @($left,$fill,$right)) {
            if (-not $part -or $part.Background -isnot [Windows.Media.ImageBrush] -or
                $part.Background.ImageSource -isnot [Windows.Media.Imaging.CroppedBitmap] -or
                $part.Background.ImageSource.PixelHeight -ne $expectedHeight) {
                throw "AULA combo variant $index did not materialize its official image slices"
            }
        }
        if ($combo.MinHeight -ne $expectedHeight -or $right.ActualWidth -ne $expectedArrow -or
            $combo.Template.FindName('DropDownArrow',$combo) -or
            -not $combo.Focusable -or -not $combo.IsTabStop) {
            throw "AULA combo variant $index lost its native-size arrow or keyboard entry"
        }
        $width = $combo.Width
        $combo.Width = 110
        $window.Content.Measure($size)
        $window.Content.Arrange([Windows.Rect]::new($size))
        $window.Content.UpdateLayout()
        if ($right.ActualWidth -ne $expectedArrow) { throw 'Resizing an AULA combo distorted its arrow' }
        $combo.Width = $width
    }
    $editableCombo = $combos[1]
    $editableCombo.IsEditable = $true
    $editableCombo.ApplyTemplate() | Out-Null
    $editable = $editableCombo.Template.FindName('PART_EditableTextBox',$editableCombo)
    $dropDown = $editableCombo.Template.FindName('DropDownToggle',$editableCombo)
    if (-not $editable -or $editable.Visibility -ne [Windows.Visibility]::Visible -or
        $dropDown.Width -ne 28 -or $dropDown.Focusable) {
        throw 'AULA editable combo lost its text host or isolated drop-down hit area'
    }
    $editable.SetCurrentValue([Windows.Controls.TextBox]::TextProperty,'中文数值 123')
    $editable.GetBindingExpression([Windows.Controls.TextBox]::TextProperty).UpdateSource()
    if ($editableCombo.Text -ne '中文数值 123') { throw 'AULA combo text did not update its two-way value' }
    $editableCombo.IsReadOnly = $true
    if (-not $editable.IsReadOnly) { throw 'AULA editable combo lost its read-only binding' }
    $editableCombo.IsReadOnly = $false
    $checkChrome = $check.Template.FindName('CheckChrome',$check)
    $checkedChrome = $checked.Template.FindName('CheckChrome',$checked)
    $radioGlyph = $radio.Template.FindName('RadioGlyph',$radio)
    $selectedGlyph = $selectedRadio.Template.FindName('RadioGlyph',$selectedRadio)
    foreach ($glyph in @($checkChrome,$checkedChrome,$radioGlyph,$selectedGlyph)) {
        if (-not $glyph -or $glyph.Background -isnot [Windows.Media.ImageBrush] -or
            -not $glyph.Background.ImageSource) {
            throw 'AULA check or radio state has no official bitmap'
        }
    }
    if ([Object]::ReferenceEquals($checkChrome.Background,$checkedChrome.Background) -or
        [Object]::ReferenceEquals($radioGlyph.Background,$selectedGlyph.Background)) {
        throw 'AULA normal and selected check or radio states use the same bitmap'
    }
    $radio.IsChecked = $true
    if ($selectedRadio.IsChecked) { throw 'Official radio skin broke exclusive selection' }
    $radio.IsChecked = $false
    $selectedRadio.IsChecked = $true
    $aulaSwitch = $toggle.Content.Children[1]
    if ($toggle.Width -ne 44 -or $aulaSwitch.Visibility -ne [Windows.Visibility]::Visible -or
        $aulaSwitch.Background.ImageSource.PixelWidth -ne 44) {
        throw 'AULA switch did not inherit its official 44x17 skin'
    }
    $normalSwitch = $aulaSwitch.Background
    $toggle.IsChecked = $true
    if ([Object]::ReferenceEquals($normalSwitch,$aulaSwitch.Background) -or $toggle.IsThreeState) {
        throw 'AULA switch did not change its binary image state'
    }
    $track = $slider.Template.FindName('PART_Track',$slider)
    $track.Thumb.ApplyTemplate() | Out-Null
    $thumb = $track.Thumb.Template.FindName('SliderThumbVisual',$track.Thumb)
    if (-not $thumb -or $thumb.Width -ne 12 -or $thumb.Height -ne 12 -or
        $thumb.Background -isnot [Windows.Media.ImageBrush] -or -not $thumb.Background.ImageSource) {
        throw 'AULA slider did not resolve its original thumb bitmap through the nested template'
    }
    $track.Value = 60
    if ($slider.Value -ne 60) { throw 'AULA slider skin broke its interactive range binding' }
    $slider.IsEnabled = $false
    if ($slider.Template.FindName('SliderRoot',$slider).Opacity -ne 0.48) {
        throw 'AULA disabled slider has no visible disabled state'
    }
    $slider.IsEnabled = $true
    if ($button.MinHeight -ne 26 -or $button.Template.FindName('Chrome',$button).CornerRadius.TopLeft -ne 0) {
        throw 'AULA button no longer matches its rectangular 26px base'
    }
    $menu = [Windows.Controls.ContextMenu]::new()
    $menu.Style = $window.Resources[[Windows.Controls.ContextMenu]]
    $menu.ApplyTemplate() | Out-Null
    $menuChrome = $menu.Template.FindName('ContextMenuChrome',$menu)
    if ($menuChrome.CornerRadius.TopLeft -ne 0 -or $menuChrome.Effect) {
        throw 'AULA context menu borrowed the ATK rounded popup or shadow'
    }
    Test-RangeControlTemplates $window
    Test-OfflineView $window $size 'Aula-official-control-edited-states'
    $null = $applyScope.Invoke($null,[object[]]@($window,$false))
    if ($toggle.Width -ne 40 -or $aulaSwitch.Visibility -ne [Windows.Visibility]::Collapsed) {
        throw 'Switch retained its AULA skin after returning to the ATK scope'
    }
    $dialogType = $app.GetType('PulseDrive.App.DriverMessageWindow',$true)
    $constructor = $dialogType.GetConstructors($binding) |
        Where-Object { $_.GetParameters().Length -eq 6 } | Select-Object -First 1
    $dialog = $constructor.Invoke([object[]]@(
        '无法读取配置。请检查连接后重试。','连接提示',
        [Windows.MessageBoxButton]::OKCancel,[Windows.MessageBoxImage]::Warning,
        [Windows.MessageBoxResult]::Cancel,$false))
    if ((Get-WindowField $dialog '_surface').CornerRadius.TopLeft -ne 12 -or $dialog.Width -ne 328) {
        throw 'Keyboard message did not use the shared driver dialog frame'
    }
    Test-OfflineView $dialog ([Windows.Size]::new(530,200)) 'Keyboard-driver-message-shared-style'
    $messageLayout = (Get-WindowField $dialog '_surface').Child
    if ($messageLayout -isnot [Windows.Controls.Grid] -or
        $messageLayout.RowDefinitions.Count -ne 3) {
        throw 'Shared driver message is missing its header, body and action rows'
    }
    foreach ($button in @(Get-WindowField $dialog '_buttons')) {
        $chrome = $button.Template.FindName('Chrome',$button)
        if ($button.MinWidth -ne 72 -or $button.Height -ne 32 -or
            -not $chrome -or $chrome.CornerRadius.TopLeft -ne 6) {
            throw 'Keyboard message action did not use the shared driver button template'
        }
    }
    $longMessage = ('Offline connection error detail. ' * 180)
    $longDialog = $constructor.Invoke([object[]]@(
        $longMessage,'Offline recoverable connection error',
        [Windows.MessageBoxButton]::YesNoCancel,[Windows.MessageBoxImage]::Error,
        [Windows.MessageBoxResult]::None,$false))
    foreach ($case in @(
        @{ Width = 530; Height = 480; Name = 'Keyboard-driver-message-long' },
        @{ Width = 330; Height = 320; Name = 'Keyboard-driver-message-narrow' })) {
        Test-OfflineView $longDialog ([Windows.Size]::new($case.Width,$case.Height)) $case.Name
        $scrolls = @(Get-VisualDescendants $longDialog.Content |
            Where-Object { $_ -is [Windows.Controls.ScrollViewer] })
        if ($scrolls.Count -ne 1 -or $scrolls[0].ViewportHeight -le 0 -or
            $scrolls[0].ExtentHeight -le $scrolls[0].ViewportHeight) {
            throw 'Long AULA errors do not retain a visible scrolling message body'
        }
        $buttons = @(Get-WindowField $longDialog '_buttons')
        foreach ($button in $buttons) {
            $bounds = $button.TransformToAncestor($longDialog.Content).TransformBounds(
                [Windows.Rect]::new([Windows.Point]::new(0,0),$button.RenderSize))
            if ($bounds.Left -lt 0 -or $bounds.Top -lt 0 -or
                $bounds.Right -gt $case.Width + 1 -or $bounds.Bottom -gt $case.Height + 1) {
                throw 'AULA message action escaped its long or narrow layout'
            }
        }
        $longDefault = $dialogType.GetProperty('DefaultResult',$binding).GetValue($longDialog,$null)
        $longDismiss = $dialogType.GetProperty('DismissResult',$binding).GetValue($longDialog,$null)
        if ($longDefault -ne [Windows.MessageBoxResult]::Cancel -or
            $longDismiss -ne [Windows.MessageBoxResult]::Cancel -or
            @($buttons | Where-Object { $_.IsDefault -and $_.Content -eq '取消' }).Count -ne 1) {
            $buttonState = ($buttons | ForEach-Object {
                "{0}:default={1}:name={2}" -f $_.Content,$_.IsDefault,
                    [Windows.Automation.AutomationProperties]::GetName($_)
            }) -join '; '
            throw "Long or narrow AULA message lost its safe Cancel default: result=$longDefault, dismiss=$longDismiss, buttons=$buttonState"
        }
    }
    Write-Host 'PASS AULA bitmap controls, editable values, two-way ranges, binary and radio states, scope changes and message layout'
}
# No Show/ShowDialog, Loaded handlers, HID enumeration, audio activation or tray registration.
Test-DialogDefaultsAndChrome
Test-ModalDimMotion
Test-UnloadedMotion
Test-AulaControlSkins
Test-OfficialMenuIcons
Test-OfficialLightingIcons
Test-PreviewResource 'PulseDrive.App.Assets.OfficialAtk.r1-white.png'
Test-PreviewResource 'PulseDrive.App.Assets.OfficialAtk.r1-black.png'
Test-PreviewResource 'PulseDrive.App.Assets.OfficialAtk.macro-grid-light.png' 480 480
Test-PreviewResource 'PulseDrive.App.Assets.OfficialAtk.macro-grid-dark.png' 480 480
Test-PreviewResource 'PulseDrive.App.Assets.OfficialAtk.macro-hints.macro-edit-light.png' 320 348
Test-PreviewResource 'PulseDrive.App.Assets.OfficialAtk.macro-hints.macro-edit-dark.png' 192 260
Test-PreviewResource 'PulseDrive.App.Assets.OfficialAtk.macro-hints.edit-tip.png' 128 128
Test-PreviewResource 'PulseDrive.App.Assets.OfficialAula.msg_nr.png' 530 200
Test-PreviewResource 'PulseDrive.App.Assets.OfficialAula.keyimg.png'
Test-PreviewResource 'PulseDrive.App.Assets.OfficialAula.keyimg-wired.png'
Test-PreviewResource 'PulseDrive.App.Assets.OfficialAula.main_nr.png' 1200 720
foreach ($name in @('navi2_nr','navi2_dn','navi3_nr','navi3_dn','navi5_nr','navi5_dn')) {
    Test-PreviewResource "PulseDrive.App.Assets.OfficialAula.navi50x50.$name.png" 50 50
}
Test-PreviewResource 'PulseDrive.App.Assets.OfficialAula.record_nr.png' 10 10
Test-PreviewResource 'PulseDrive.App.Assets.OfficialAula.record_ov.png' 10 10
Test-PreviewResource 'PulseDrive.App.Assets.OfficialAula.stop_nr.png' 10 10
Test-PreviewResource 'PulseDrive.App.Assets.OfficialAula.stop_ov.png' 10 10
foreach ($item in @(
    @('button_nr',120,26),@('check_nr',13,13),@('check_dn',13,13),
    @('radio_nr',15,15),@('radio_dn',15,15),@('combo_nr',236,32),
    @('combo2_nr',196,21),@('combo3_nr',130,21),@('slider',12,12),
    @('bar_nr',450,3),@('bar_ov',450,3),@('sw_nr',44,17),@('sw_dn',44,17))) {
    Test-PreviewResource ("PulseDrive.App.Assets.OfficialAula.{0}.png" -f $item[0]) $item[1] $item[2]
}
$main = New-OfflineWindow 'MainWindow' @()
$keyboardUiDataRoot = Join-Path ([IO.Path]::GetTempPath()) (
    'PulseDrive-ui-inspection-' + [Guid]::NewGuid().ToString('N'))
if (Test-Path -LiteralPath $keyboardUiDataRoot) {
    throw 'Unique offline keyboard UI data root unexpectedly exists'
}
$keyboardUiDataRootField = $main.GetType().GetField('_keyboardEditorLocalDataRoot',$binding)
if (-not $keyboardUiDataRootField) {
    throw 'Main window is missing its offline keyboard editor data-root injection'
}
$keyboardUiDataRootField.SetValue($main,$keyboardUiDataRoot)
function Test-DeviceHome($Window) {
    $deviceHome = Get-WindowField $Window '_deviceHome'
    $workspace = Get-WindowField $Window '_deviceWorkspace'
    $back = Get-WindowField $Window '_homeButton'
    $themeButton = Get-WindowField $Window '_themeButton'
    $toggle = $Window.GetType().GetMethod('ToggleTheme',$binding)
    $busy = $Window.GetType().GetMethod('SetBusy',$binding)
    $click = [Windows.Controls.Primitives.ButtonBase]::ClickEvent
    $intro = Get-AutomationControl $deviceHome 'LaunchScreen'
    $size = [Windows.Size]::new(1440,900)
    if ($intro.Visibility -ne 'Visible' -or $workspace.Visibility -ne 'Collapsed' -or
        $Window.Background.Color.ToString() -ne '#FFEDEEF3') { throw 'Expected light launch screen' }
    $intro.RaiseEvent([Windows.RoutedEventArgs]::new($click))
    if ($intro.Visibility -ne 'Collapsed') { throw 'Launch skip failed' }
    $scan = $Window.GetType().GetField('_lastScan',$binding)
    $failure = $Window.GetType().GetField('_scanError',$binding)
    $observation = $Window.GetType().GetField('_mouseObservation',$binding)
    $endpoints = $Window.GetType().GetField('_endpoints',$binding).GetValue($Window)
    $update = $Window.GetType().GetMethod('UpdateSelectedDevice',$binding)
    $scan.SetValue($Window,[DateTimeOffset]::UtcNow)
    $null = $update.Invoke($Window,@())
    Test-OfflineView $Window $size 'DeviceHome-light'
    $mouse = Get-AutomationControl $deviceHome 'HomeMouse'
    $keyboard = Get-AutomationControl $deviceHome 'HomeKeyboard'
    $status = Get-AutomationControl $deviceHome 'HomeMouseStatus'
    if ($status.Text -ne '未连接' -or -not $mouse.IsEnabled -or -not $keyboard.IsEnabled) {
        throw 'Disconnected device drafts must remain accessible'
    }
    $previousWidths = @(0,0)
    foreach ($item in @(@('compact',1180,720),@('before-breakpoint',1447,900),
            @('after-breakpoint',1448,900),@('wide',1920,1080))) {
        Test-OfflineView $Window ([Windows.Size]::new($item[1],$item[2])) "DeviceHome-$($item[0])"
        foreach ($id in @('HomeMouse','HomeKeyboard')) {
            $tile = Get-AutomationControl $deviceHome $id
            $art = Get-AutomationControl $deviceHome ($id + 'Artwork')
            $title = Get-AutomationControl $deviceHome ($id + 'Title')
            Test-ContainedLayout $tile $deviceHome $id
            Test-ContainedLayout $art $tile "$id artwork"
            Test-ContainedLayout $title $tile "$id title"
            $label = [Windows.Controls.TextBlock]::new()
            $label.FontSize = $title.FontSize
            $label.FontWeight = $title.FontWeight
            $label.FontFamily = $title.FontFamily
            $label.Text = $title.Text
            $label.Measure([Windows.Size]::new([double]::PositiveInfinity,[double]::PositiveInfinity))
            if ($title.ActualWidth -lt $label.DesiredSize.Width) { throw "Truncated $id name" }
            if (-not $art.Source -or $art.ActualHeight -lt 100) { throw "No $id image" }
        }
        if ($mouse.ActualWidth -lt $previousWidths[0] -or $keyboard.ActualWidth -lt $previousWidths[1]) {
            throw 'Device cards shrank while growing the window'
        }
        $previousWidths = @($mouse.ActualWidth,$keyboard.ActualWidth)
        Write-Host "PASS $($item[1]) px: mouse $($mouse.ActualWidth), keyboard $($keyboard.ActualWidth)"
        if ($keyboard.TranslatePoint([Windows.Point]::new(0,0),$mouse).X -lt $mouse.ActualWidth) {
            throw 'Device cards overlap'
        }
    }
    $null = $toggle.Invoke($Window,@($false))
    Test-OfflineView $Window $size 'DeviceHome-dark'
    if ($Window.Background.Color.ToString() -ne '#FF0F0F0F' -or
        $themeButton.ToolTip -ne '切换到浅色模式') { throw 'Home theme did not change' }
    $null = $toggle.Invoke($Window,@($false))
    if ($themeButton.ToolTip -ne '切换到深色模式') { throw 'Home theme toggle did not reset' }
    $endpoints.Add([PulseDrive.Core.Transport.HidEndpoint]::new('offline',0x3554,0xF58F,0xFF02,2,17,17,0))
    $observation.SetValue($Window,[PulseDrive.Core.Devices.BatteryObservation]::Fresh(
        [PulseDrive.Core.Devices.DeviceFamily]::DragonflyR1Se,72,$false,[DateTimeOffset]::UtcNow))
    $null = $update.Invoke($Window,@())
    if ((Get-WindowField $Window '_mouseInitialLoadScheduled') -or $status.Text -ne '已连接' -or
        [Windows.Automation.AutomationProperties]::GetItemStatus($mouse) -notmatch '72%') {
        throw 'Home should show a fresh battery but never queue a profile read'
    }
    $failure.SetValue($Window,'offline fixture')
    $null = $update.Invoke($Window,@())
    if ($status.Text -ne '扫描失败' -or
        [Windows.Automation.AutomationProperties]::GetItemStatus($mouse) -match '%') {
        throw 'Scan failure retained a connected or battery label'
    }
    $endpoints.Clear()
    $observation.SetValue($Window,$null)
    $failure.SetValue($Window,$null)
    $scan.SetValue($Window,$null)
    $null = $busy.Invoke($Window,@($true))
    $mouse.RaiseEvent([Windows.RoutedEventArgs]::new($click))
    if ($mouse.IsEnabled -or $keyboard.IsEnabled -or $workspace.Visibility -ne 'Collapsed') {
        throw 'Busy home accepted navigation'
    }
    $null = $busy.Invoke($Window,@($false))
    $keyboard.RaiseEvent([Windows.RoutedEventArgs]::new($click))
    if ((Get-WindowField $Window '_selectedDevice') -ne 'AulaF87Pro' -or
        $workspace.Visibility -ne 'Visible' -or $deviceHome.Visibility -ne 'Collapsed') {
        throw 'Keyboard tile did not enter the editor'
    }
    $null = $busy.Invoke($Window,@($true))
    $back.RaiseEvent([Windows.RoutedEventArgs]::new($click))
    if ($back.IsEnabled -or $deviceHome.Visibility -ne 'Collapsed') { throw 'Busy editor allowed return' }
    $null = $busy.Invoke($Window,@($false))
    $back.RaiseEvent([Windows.RoutedEventArgs]::new($click))
    if ($deviceHome.Visibility -ne 'Visible' -or $intro.Visibility -ne 'Collapsed') {
        throw 'Back did not restore cards directly'
    }
    $mouse.RaiseEvent([Windows.RoutedEventArgs]::new($click))
    if ((Get-WindowField $Window '_selectedDevice') -ne 'DragonflyR1Se' -or
        $workspace.Visibility -ne 'Visible' -or $deviceHome.Visibility -ne 'Collapsed') {
        throw 'Mouse tile did not enter the editor'
    }
    Test-OfflineView $Window $size 'DeviceHome-mouse-editor'
    Write-Host 'PASS launch, device cards, offline states, busy guard, return and theme switching'
}
Test-DeviceHome $main
$themeType = $app.GetType('PulseDrive.App.DriverTheme',$true)
$themeMode = $themeType.GetMethod('SetAppearanceMode',$staticBinding)
$setThemeColor = $themeType.GetMethod('SetBaseColor',$staticBinding)
$themeAccent = $themeType.GetProperty('Accent',$staticBinding).GetValue($null,$null)
$themeText = $themeType.GetProperty('Text',$staticBinding).GetValue($null,$null)
$themeFill6 = $themeType.GetProperty('Fill6',$staticBinding).GetValue($null,$null)
$themeWindow = $themeType.GetProperty('Window',$staticBinding).GetValue($null,$null)
if ($themeAccent.IsFrozen -or $themeText.IsFrozen -or $themeFill6.IsFrozen -or $themeWindow.IsFrozen) {
    throw 'Shared appearance palette brushes froze after WPF styles were applied'
}
$null = $themeMode.Invoke($null,[object[]]@('dark',$false))
if ($themeAccent.Color.ToString() -ne '#FFFFFFFF' -or
    $themeFill6.Color.ToString() -ne '#0FFFFFFF' -or
    $themeWindow.Color.ToString() -ne '#FF0F0F0F' -or
    $main.Background.Color.ToString() -ne '#FF0F0F0F') {
    throw 'Dark appearance did not refresh live palette references and main shell'
}
Test-OfflineView $main ([Windows.Size]::new(1440,900)) 'MainWindow-dark'
$themeHover = $themeType.GetProperty('HoverText',$staticBinding).GetValue($null,$null)
foreach ($cardName in @('_deviceCard','_profileCard')) {
    $card = Get-WindowField $main $cardName
    $hoverTrigger = @($card.Template.Triggers | Where-Object {
        $_ -is [Windows.Trigger] -and $_.Property -eq [Windows.UIElement]::IsMouseOverProperty
    })
    $hoverForeground = @($hoverTrigger.Setters | Where-Object {
        $_.Property -eq $themeType.GetField('ButtonForegroundProperty',$staticBinding).GetValue($null)
    })
    if ($hoverForeground.Count -ne 1 -or
        -not [Object]::ReferenceEquals($hoverForeground[0].Value,$themeHover) -or
        $themeHover.Color.ToString() -ne '#8CFFFFFF') {
        throw "$cardName does not use the live dark/custom hover foreground"
    }
}
Test-ThemeDrawerMotion
$null = $setThemeColor.Invoke($null,[object[]]@('dark','#387AC8',$false))
if ($themeAccent.Color.ToString() -ne '#FF387AC8' -or
    $themeText.Color.ToString() -ne '#D9387AC8' -or
    $themeFill6.Color.ToString() -ne '#0FFFFFFF' -or
    $themeWindow.Color.ToString() -ne '#FF0F0F0F') {
    throw 'Custom base color changed the wrong theme roles or failed to update derived text'
}
$null = $themeMode.Invoke($null,[object[]]@('light',$false))
$null = $setThemeColor.Invoke($null,[object[]]@('light','#387AC8',$false))
if ($themeAccent.Color.ToString() -ne '#FF387AC8' -or
    $themeText.Color.ToString() -ne '#D9387AC8' -or
    $themeFill6.Color.ToString() -ne '#0F000000') {
    throw 'Custom light accent color incorrectly tinted the ATK background-6 surface'
}
$null = $setThemeColor.Invoke($null,[object[]]@('light',$null,$false))
if ($themeAccent.Color.ToString() -ne '#FF000000' -or
    $themeText.Color.ToString() -ne '#D9000000' -or
    $themeFill6.Color.ToString() -ne '#0F000000' -or
    $themeWindow.Color.ToString() -ne '#FFEDEEF3') {
    throw 'Light appearance did not restore its default base color and background'
}
$null = $setThemeColor.Invoke($null,[object[]]@('dark',$null,$false))
Test-KeyboardEffectInteraction $main
Test-SidebarWarningTheme $main
$settingsStartup = [Func[bool]]{ return $true }
$settingsStartupStatus = [Func[string]]{ return '已启用 · 离线布局测试' }
$settingsSetStartup = [Action[bool]]{ param($enabled) }
$settingsBattery = [Func[bool]]{ return $false }
$settingsSetBattery = [Action[bool]]{ param($enabled) }
$settingsAppearance = [Func[string]]{ return 'light' }
$settingsSetAppearance = [Action[string]]{ param($mode) }
$applicationSettings = New-OfflineWindow 'ApplicationSettingsWindow' @(
    $settingsStartup, $settingsStartupStatus, $settingsSetStartup,
    $settingsAppearance, $settingsSetAppearance,
    $settingsBattery, $settingsSetBattery)
$settingsType = $applicationSettings.GetType()
Test-OfflineView $applicationSettings ([Windows.Size]::new(980,720)) 'ApplicationSettingsWindow-wide'
if ((Get-WindowField $applicationSettings '_systemNavigation').Content.Text -ne '系统' -or
    (Get-WindowField $applicationSettings '_aboutNavigation').Content.Text -ne '关于') {
    throw 'Official-style application settings navigation is incomplete'
}
$settingsSystemRows = @(Get-WindowField $applicationSettings '_systemRows')
if ($settingsSystemRows.Count -ne 3 -or
    $settingsSystemRows[2].Children[0].Children[0].Text -ne '关闭主窗口') {
    throw 'Official staggered settings reveal omitted the close-window row'
}
$settingsHeadlineBrush = $driverThemeType.GetProperty('Headline',$staticBinding).GetValue($null,$null)
$settingsHintBrush = $driverThemeType.GetProperty('Secondary60',$staticBinding).GetValue($null,$null)
$systemHeading = @(Get-VisualDescendants $applicationSettings.Content | Where-Object {
    $_ -is [Windows.Controls.TextBlock] -and $_.Text -eq '系统' -and $_.FontSize -eq 16
}) | Select-Object -First 1
$appearanceHeading = @(Get-VisualDescendants $applicationSettings.Content | Where-Object {
    $_ -is [Windows.Controls.TextBlock] -and $_.Text -eq '外观' -and $_.FontSize -eq 16
}) | Select-Object -First 1
$settingsStartupStatus = Get-WindowField $applicationSettings '_startupStatus'
if (-not $systemHeading -or -not $appearanceHeading -or
    $systemHeading.FontSize -ne 16 -or $systemHeading.LineHeight -ne 24 -or
    $systemHeading.Foreground.Color -ne $settingsHeadlineBrush.Color -or
    $appearanceHeading.Foreground.Color -ne $settingsHeadlineBrush.Color -or
    $settingsStartupStatus.Foreground.Color -ne $settingsHintBrush.Color) {
    throw ("Settings text tokens differ: system={0}/{1}/{2}, appearance={3}, startup={4}/{5}" -f
        $systemHeading.FontSize,$systemHeading.LineHeight,
        $systemHeading.Foreground.Color.ToString(),$appearanceHeading.Foreground.Color.ToString(),
        $settingsStartupStatus.Foreground.Color.ToString(),$settingsHintBrush.Color.ToString())
}
$appearanceModeButtons = @(Get-VisualDescendants $applicationSettings.Content | Where-Object {
    if ($_ -isnot [Windows.Controls.Button]) { return $false }
    $name = [Windows.Automation.AutomationProperties]::GetName($_)
    $name -and $name.StartsWith('主题：')
})
if ($appearanceModeButtons.Count -ne 3) { throw 'Theme segmented control lost one of its three real modes' }
foreach ($appearanceModeButton in $appearanceModeButtons) {
    if ($appearanceModeButton.Content -isnot [Windows.Controls.TextBlock] -or
        $appearanceModeButton.Content.FontSize -ne 14 -or
        $appearanceModeButton.Content.LineHeight -ne 22) {
        throw 'Theme mode segment text no longer matches the official 14px/22px setting control'
    }
}
$setSettingsNavigation = $driverThemeType.GetMethod('SetSettingsNavigationState',$staticBinding)
$settingsHeadline = $driverThemeType.GetProperty('Headline',$staticBinding).GetValue($null,$null)
$settingsText = $driverThemeType.GetProperty('Text',$staticBinding).GetValue($null,$null)
$settingsAccentSoft = $driverThemeType.GetProperty('AccentSoft',$staticBinding).GetValue($null,$null)
foreach ($navigationButton in @(
    (Get-WindowField $applicationSettings '_systemNavigation'),
    (Get-WindowField $applicationSettings '_aboutNavigation'))) {
    foreach ($selected in @($true,$false,$true)) {
        $null = $setSettingsNavigation.Invoke($null,[object[]]@($navigationButton,$selected))
        $expectedWeight = if ($selected) { [Windows.FontWeights]::Bold } else { [Windows.FontWeights]::Normal }
        $expectedForeground = if ($selected) { $settingsHeadline.Color } else { $settingsText.Color }
        $expectedBackground = if ($selected) { $settingsAccentSoft.Color } else { [Windows.Media.Colors]::Transparent }
        $settingsChrome = $navigationButton.Template.LoadContent()
        if ($navigationButton.FontWeight -ne $expectedWeight -or
            $navigationButton.Background -isnot [Windows.Media.SolidColorBrush] -or
            $navigationButton.Foreground -isnot [Windows.Media.SolidColorBrush] -or
            $navigationButton.Background.Color -ne $expectedBackground -or
            $navigationButton.Foreground.Color -ne $expectedForeground -or
            [Windows.Controls.Primitives.Selector]::GetIsSelected($navigationButton) -ne $selected -or
            $settingsChrome -isnot [Windows.Controls.Border] -or
            $settingsChrome.CornerRadius.TopLeft -ne 6 -or
            $navigationButton.Background.HasAnimatedProperties -or
            $navigationButton.Foreground.HasAnimatedProperties) {
            throw 'Settings navigation lost its selected text token, background, or 6px official chrome'
        }
    }
}
$settingsSystemSection = Get-WindowField $applicationSettings '_systemSection'
$settingsAppearanceSection = Get-WindowField $applicationSettings '_appearanceSection'
$settingsAboutSection = Get-WindowField $applicationSettings '_aboutSection'
$settingsScroll = Get-WindowField $applicationSettings '_contentScroll'
$settingsColumns = $settingsScroll.Content
if ($settingsColumns.GetType().Name -ne 'SettingsColumnsPanel') {
    throw 'Settings sections lost their responsive 600px grid panel'
}
foreach ($width in @(1207,1208)) {
    $settingsColumns.Measure([Windows.Size]::new($width,720))
    $settingsColumns.Arrange([Windows.Rect]::new(0,0,$width,720))
    $systemOrigin = $settingsSystemSection.TranslatePoint([Windows.Point]::new(0,0),$settingsColumns)
    $appearanceOrigin = $settingsAppearanceSection.TranslatePoint([Windows.Point]::new(0,0),$settingsColumns)
    $aboutOrigin = $settingsAboutSection.TranslatePoint([Windows.Point]::new(0,0),$settingsColumns)
    if ($width -eq 1207) {
        if ([Math]::Abs($systemOrigin.X) -gt 1 -or
            [Math]::Abs($appearanceOrigin.X) -gt 1 -or
            [Math]::Abs($aboutOrigin.X) -gt 1 -or
            [Math]::Abs($appearanceOrigin.Y - $systemOrigin.Y - $settingsSystemSection.ActualHeight - 8) -gt 1.1 -or
            [Math]::Abs($aboutOrigin.Y - $appearanceOrigin.Y - $settingsAppearanceSection.ActualHeight - 8) -gt 1.1) {
            throw 'Narrow settings content did not fall back to one 600px column with 8px section gaps'
        }
    } else {
        $systemSpan = [Math]::Ceiling($settingsSystemSection.DesiredSize.Height + 8)
        $appearanceSpan = [Math]::Ceiling($settingsAppearanceSection.DesiredSize.Height + 8)
        $expectedAboutX = if ($systemSpan -le $appearanceSpan) { 0 } else { 608 }
        $expectedAboutY = [Math]::Min($systemSpan,$appearanceSpan)
        if ([Math]::Abs($systemOrigin.X) -gt 1 -or
            [Math]::Abs($appearanceOrigin.X - 608) -gt 1 -or
            [Math]::Abs($aboutOrigin.X - $expectedAboutX) -gt 1 -or
            [Math]::Abs($aboutOrigin.Y - $expectedAboutY) -gt 1) {
            throw ("Wide settings grid positions differ: sys=({0},{1})/{2}, appearance=({3},{4})/{5}, " +
                "about=({6},{7}) expected=({8},{9})") -f
                $systemOrigin.X,$systemOrigin.Y,$systemSpan,
                $appearanceOrigin.X,$appearanceOrigin.Y,$appearanceSpan,
                $aboutOrigin.X,$aboutOrigin.Y,$expectedAboutX,$expectedAboutY
        }
    }
}
Test-OfflineView $applicationSettings ([Windows.Size]::new(1580,900)) 'ApplicationSettingsWindow-two-columns'
Test-OfflineView $applicationSettings ([Windows.Size]::new(980,720)) 'ApplicationSettingsWindow-restored-default'
$navigateSettings = $settingsType.GetMethod('NavigateTo',$binding)
$aboutSection = Get-WindowField $applicationSettings '_aboutSection'
$aboutNavigation = Get-WindowField $applicationSettings '_aboutNavigation'
$settingsScroll = Get-WindowField $applicationSettings '_contentScroll'
$aboutPositionBefore = $aboutSection.TransformToAncestor($settingsScroll).Transform(
    [Windows.Point]::new(0,0)).Y
$settingsOffsetBefore = $settingsScroll.VerticalOffset
$expectedSettingsOffset = [Math]::Max(0,[Math]::Min($settingsScroll.ScrollableHeight,
    $settingsOffsetBefore + $aboutPositionBefore - 50))
$null = $navigateSettings.Invoke($applicationSettings,[object[]]@($aboutSection,$aboutNavigation))
$applicationSettings.Content.UpdateLayout()
$aboutPosition = $aboutSection.TransformToAncestor($settingsScroll).Transform(
    [Windows.Point]::new(0,0)).Y
$expectedAboutPosition = $aboutPositionBefore + $settingsOffsetBefore - $expectedSettingsOffset
if ([Math]::Abs($aboutPosition - $expectedAboutPosition) -gt 1 -or
    [Math]::Abs($settingsScroll.VerticalOffset - $expectedSettingsOffset) -gt 1) {
    throw "Settings navigation did not respect its 50px inset and available scroll extent: $aboutPosition"
}
$settingsType.GetProperty('ColorEditorApply',$binding).SetValue(
    $applicationSettings,[Action[string,string]]{ param($mode,$color) },$null)
$editLight = @(Get-VisualDescendants $applicationSettings.Content | Where-Object {
    $_ -is [Windows.Controls.Button] -and
    [Windows.Automation.AutomationProperties]::GetName($_) -eq '编辑浅色基色'
}) | Select-Object -First 1
if (-not $editLight) { throw 'Missing official theme-color drawer entry point' }
$editLight.RaiseEvent(
    [Windows.RoutedEventArgs]::new([Windows.Controls.Primitives.ButtonBase]::ClickEvent))
$applicationSettings.Content.UpdateLayout()
$drawer = Get-WindowField $applicationSettings '_themeDrawer'
$wheel = Get-WindowField $applicationSettings '_colorWheel'
$valueSlider = Get-WindowField $applicationSettings '_valueSlider'
$presets = @(Get-WindowField $applicationSettings '_presetButtons')
if (-not $drawer -or $drawer.Width -lt 400 -or
    -not $wheel -or $wheel.Width -ne 185 -or $wheel.Height -ne 185 -or
    -not $valueSlider -or $valueSlider.Width -ne 185 -or
    $valueSlider.Height -ne 24 -or $presets.Count -ne 12) {
    throw 'Theme-color drawer did not materialize the official editor geometry'
}
foreach ($id in @(
    'SettingsThemeColorWheel','SettingsThemeColorValue','SettingsThemeColorHex',
    'SettingsThemeColorR','SettingsThemeColorG','SettingsThemeColorB',
    'SettingsThemeColorReset','SettingsThemeColorPreset0','SettingsThemeColorPreset11')) {
    $null = Get-AutomationControl $applicationSettings.Content $id
}
Test-OfflineView $applicationSettings ([Windows.Size]::new(980,720)) 'ApplicationSettingsWindow-theme-drawer'
$closeDrawer = Get-AutomationControl $applicationSettings.Content 'SettingsThemeDrawerClose'
$closeDrawer.RaiseEvent(
    [Windows.RoutedEventArgs]::new([Windows.Controls.Primitives.ButtonBase]::ClickEvent))
if (Get-WindowField $applicationSettings '_themeDrawer') {
    throw 'Theme-color drawer did not close and release its overlay'
}
Write-Host 'PASS official theme-color drawer geometry, HSV controls, presets and close route'
Test-ContextMenuTheme $main
Test-RangeControlTemplates $main
$sidebar = Get-WindowField $main '_sidebar'
$collapseSidebar = $main.GetType().GetMethod('SetSidebarCollapsed',$binding)
$navigation = Get-WindowField $main '_sectionNavigation'
$expectedMouseLabels = @('按键设置','宏设置','DPI 设置','性能设置','参数设置','配置管理','其他设置')
if (-not $collapseSidebar -or $navigation.Children.Count -ne 7) {
    throw 'Missing sidebar collapse or mouse navigation structure'
}
for ($index = 0; $index -lt $expectedMouseLabels.Count; $index++) {
    $label = $navigation.Children[$index].Content.Children[1].Text
    if ($label -ne $expectedMouseLabels[$index]) {
        throw "ATK section label $index was '$label', expected '$($expectedMouseLabels[$index])'"
    }
}
foreach ($collapsed in @($true,$false)) {
    $null = $collapseSidebar.Invoke($main,[object[]]@($collapsed,$false))
    $expectedWidth = if ($collapsed) { 56 } else { 226 }
    if ($sidebar.Width -ne $expectedWidth) { throw "Sidebar width did not settle at $expectedWidth" }
    $collapseButton = Get-WindowField $main '_collapseSidebarButton'
    $expectedTooltip = if ($collapsed) { '展开侧栏' } else { '折叠侧栏' }
    if ($collapseButton.ToolTip -ne $expectedTooltip) { throw 'Sidebar toggle tooltip did not follow its state' }
    for ($index = 0; $index -lt $navigation.Children.Count; $index++) {
        $button = $navigation.Children[$index]
        $content = $button.Content
        $icon = $content.Children[0]
        if ($icon.GetType().Name -ne 'OfficialVectorIcon' -or $icon.Width -ne 20 -or $icon.Height -ne 20) {
            throw "Sidebar item $index lost its 20px official menu icon"
        }
        if (($content.Children[1].Visibility -eq [Windows.Visibility]::Collapsed) -ne $collapsed) {
            throw "Sidebar item $index label visibility did not follow collapse state"
        }
    }
    if ($collapsed) {
        Test-OfflineView $main (Get-DefaultViewSize $main) 'MainWindow-sidebar-collapsed'
    }
}
$updateNavigation = $main.GetType().GetMethod('UpdateSectionNavigation',$binding)
if (-not $updateNavigation) { throw 'Missing sidebar selection refresh route' }
$null = $updateNavigation.Invoke($main,@())
$navigation = Get-WindowField $main '_sectionNavigation'
for ($index = 0; $index -lt $navigation.Children.Count; $index++) {
    $button = $navigation.Children[$index]
    $content = $button.Content
    $mark = $content.Children[2]
    $expectedVisible = $index -eq 0
    if (($mark.Visibility -eq [Windows.Visibility]::Visible) -ne $expectedVisible) {
        throw "Default mouse section selection mark is incorrect at $index"
    }
    $expectedStatus = if ($expectedVisible) { 'selected' } else { 'normal' }
    if ($button.Tag -ne $expectedStatus -or
        [Windows.Automation.AutomationProperties]::GetItemStatus($button) -ne $expectedStatus) {
        throw "Default mouse section item status is incorrect at $index"
    }
}
$embedded = Get-WindowField $main '_mouseEditor'
$embeddedTabs = Get-WindowField $embedded '_tabs'
$editorHost = Get-WindowField $main '_editorHost'
$preview = Get-WindowField $main '_deviceArtwork'
$selectedHotspot = $preview.GetType().GetProperty('SelectedButtonSlot',$binding)
$editorSelectedButton = $embedded.GetType().GetProperty('SelectedButtonSlot',$binding)
$showMouseLabels = $preview.GetType().GetProperty('ShowMouseLabels',$binding)
$previewColumn = Get-WindowField $main '_previewColumn'
$editorColumn = Get-WindowField $main '_editorColumn'
$contentSurface = Get-WindowField $main '_contentSurface'
$previewPanel = Get-WindowField $main '_previewPanel'
$keyboardCanvas = Get-WindowField $preview '_keyboardCanvas'
Test-AtkKeyboardBoard $keyboardCanvas 'Initial main keyboard preview' $true $true
$keyboardAssignmentHost = Get-WindowField $main '_keyboardAssignmentHost'
if ((Get-WindowField $main '_keyboardAssignmentEditor') -or
    $keyboardAssignmentHost.Children.Count -ne 0) {
    throw 'Keyboard assignment editor was created before its page was requested'
}
Invoke-LocalUiCommand $keyboardCanvas 'KeyboardKey42'
if ((Get-WindowField $main '_keyboardAssignmentEditor') -or
    $keyboardAssignmentHost.Children.Count -ne 0) {
    throw 'Inactive keyboard preview created an assignment editor'
}
if (-not $selectedHotspot -or -not $editorSelectedButton -or -not $showMouseLabels) {
    throw 'Missing mouse selection or label visibility contract'
}
if ($selectedHotspot.GetValue($preview,$null) -ne -1 -or
    $editorSelectedButton.GetValue($embedded,$null) -ne -1 -or
    -not $showMouseLabels.GetValue($preview,$null) -or
    $contentSurface.Visibility -ne [Windows.Visibility]::Visible -or
    $previewPanel.Visibility -ne [Windows.Visibility]::Visible -or
    $previewColumn.Width.GridUnitType -ne [Windows.GridUnitType]::Star -or
    $previewColumn.Width.Value -ne 1 -or
    $editorColumn.Width.Value -ne 0 -or $editorColumn.MinWidth -ne 0) {
    throw 'Mouse button page did not start with an unselected full-width preview'
}
if ($embedded.Content -or $editorHost.Children.Count -ne 1) { throw 'Mouse editor was not embedded into the main window' }
if ($embedded.Owner -or -not [Object]::ReferenceEquals((Get-WindowField $embedded '_dialogOwner'),$main)) {
    throw 'Embedded mouse editor changed native ownership instead of its dialog owner'
}
if ($embeddedTabs.Items.Count -ne 7) { throw 'Unexpected embedded editor tabs' }
$selectDevice = $main.GetType().GetMethod('SelectDevice',$binding)
if (-not $selectDevice) { throw 'Missing device selection route' }
$mainSizes = @(
    @{ Name = 'default'; Size = (Get-DefaultViewSize $main) },
    @{ Name = 'compact'; Size = [Windows.Size]::new($main.MinWidth,[Math]::Max(360,$main.MinHeight - 40)) }
)
$families = @(
    @{ Name = 'mouse'; Value = [PulseDrive.Core.Devices.DeviceFamily]::DragonflyR1Se; NavigationCount = 7; PageCount = 7 },
    @{ Name = 'keyboard'; Value = [PulseDrive.Core.Devices.DeviceFamily]::AulaF87Pro; NavigationCount = 7; PageCount = 6 }
)
$mousePageByNavigationIndex = @(1,2,0,3,4,5,6)
foreach ($family in $families) {
    # These routes only filter the unpopulated endpoint list and update UI state.
    $null = $selectDevice.Invoke($main,@($family.Value))
    $navigation = Get-WindowField $main '_sectionNavigation'
    if ($navigation.Children.Count -ne $family.NavigationCount) { throw "Unexpected $($family.Name) navigation count" }
    foreach ($index in 0..($family.PageCount - 1)) {
        $button = $navigation.Children[$index]
        $button.RaiseEvent([Windows.RoutedEventArgs]::new([Windows.Controls.Primitives.ButtonBase]::ClickEvent))
        if ($family.Name -eq 'mouse') {
            if ($embeddedTabs.SelectedIndex -ne $mousePageByNavigationIndex[$index]) {
                throw "Embedded mouse page route failed for menu item $index"
            }
            if ($editorHost.Visibility -ne [Windows.Visibility]::Visible) { throw 'Embedded mouse editor is hidden' }
            $expectsPreview = $index -eq 0
            if (($previewPanel.Visibility -eq [Windows.Visibility]::Visible) -ne $expectsPreview) {
                throw "Mouse route $index has the wrong preview visibility"
            }
            if ($index -ne 0 -and
                ($previewColumn.Width.Value -ne 0 -or $editorColumn.Width.Value -ne 1)) {
                throw "Mouse route $index did not use the full-width editor layout"
            }
        }
        else {
            $keyboardPages = Get-WindowField $main '_keyboardPages'
            if ($keyboardPages.Count -ne 7) { throw 'Unexpected keyboard pages' }
            if ($index -eq 0) {
                $sample = Get-WindowField $main '_sampleEffect'
                $choices = Get-WindowField $main '_sampleChoices'
                $deviceSource = Get-WindowField $main '_keyboardEffect'
                $originalColor = (Get-WindowField $main '_keyboardColor').Text
                $previewColor = Get-WindowField $main '_sampleColor'
                $previewMode = Get-WindowField $main '_sampleColorMode'
                $level = Get-WindowField $main '_sampleBrightness'
                $pause = Get-WindowField $main '_lightingPause'
                $clickEvent = [Windows.Controls.Button]::ClickEvent
                if ($sample.SelectedIndex -ne 3 -or $deviceSource.IsEnabled -or
                    $choices.Children[19].IsEnabled -or (Get-WindowField $main '_deviceChoices').Visibility -ne 'Collapsed') {
                    throw 'Local lighting preview did not separate the device controls from the samples'
                }
                foreach ($lightIndex in 0..18) {
                    $choices.Children[$lightIndex].RaiseEvent([Windows.RoutedEventArgs]::new($clickEvent))
                    if ($sample.SelectedIndex -ne $lightIndex -or
                        ($keyboardCanvas.Children[0].Background -is [Windows.Media.LinearGradientBrush]) -ne ($lightIndex -gt 0)) {
                        throw "Local lighting choice $lightIndex did not update the preview"
                    }
                }
                $null = $setAppearanceMode.Invoke($null,[object[]]@('dark',$false))
                $sample.SelectedIndex = 3
                Test-OfflineView $main $mainSizes[0].Size 'MainWindow-keyboard-rainbow-dark'
                $sample.SelectedIndex = 7
                Test-OfflineView $main $mainSizes[0].Size 'MainWindow-keyboard-ripple-dark'
                $null = $setAppearanceMode.Invoke($null,[object[]]@('light',$false))
                $sample.SelectedIndex = 1
                $swatches = (Get-WindowField $main '_sampleColors').Children[2]
                $swatches.Children[4].RaiseEvent([Windows.RoutedEventArgs]::new($clickEvent))
                Test-OfflineView $main $mainSizes[0].Size 'MainWindow-keyboard-single-color'
                if ($previewMode.SelectedIndex -ne 1 -or $previewColor.Text -ne '#23A7E8' -or
                    $keyboardCanvas.Children[0].BorderBrush.Color.ToString() -ne '#FF23A7E8') {
                    throw 'Local keyboard color swatch did not light the keyboard'
                }
                $previewColor.Text = '#AB'
                Test-AtkKeyboardBoard $keyboardCanvas 'Invalid color returns to neutral' $true $true
                $previewColor.Text = '#23A7E8'
                $level.SelectedIndex = 0
                Test-AtkKeyboardBoard $keyboardCanvas 'Brightness off' $true $true
                $level.SelectedIndex = 4
                $previewMode.SelectedIndex = 0
                $sample.SelectedIndex = 3
                $pause.RaiseEvent([Windows.RoutedEventArgs]::new($clickEvent))
                if (-not (Get-WindowField $main '_lightingPaused')) { throw 'Lighting preview did not pause' }
                $pause.RaiseEvent([Windows.RoutedEventArgs]::new($clickEvent))
                if ($deviceSource.SelectedIndex -ne -1 -or (Get-WindowField $main '_keyboardColor').Text -ne $originalColor -or
                    (Get-WindowField $main '_keyboardColorExplicitlySet') -or (Get-WindowField $main '_keyboardBrightness').SelectedIndex -ne -1 -or
                    (Get-WindowField $main '_keyboardSpeed').SelectedIndex -ne -1 -or (Get-WindowField $main '_keyboardColorMode').SelectedIndex -ne 0 -or
                    (Get-WindowField $main '_applyKeyboardEffectButton').IsEnabled -or (Get-WindowField $main '_endpoints').Count -ne 0) {
                    throw 'Trying local lighting changed the device draft or write gates'
                }
                Write-Host 'PASS local lighting samples, pause, swatches and device draft isolation'
            }
            foreach ($pageIndex in 0..6) {
                $expected = if ($pageIndex -eq $index) { [Windows.Visibility]::Visible } else { [Windows.Visibility]::Collapsed }
                if ($keyboardPages[$pageIndex].Visibility -ne $expected) { throw "Keyboard page route failed for $index" }
            }
            if ($index -eq 1) {
                $assignmentEditor = Get-WindowField $main '_keyboardAssignmentEditor'
                if (-not $assignmentEditor -or $assignmentEditor.Content -or $assignmentEditor.Owner -or
                    -not (Get-WindowField $assignmentEditor '_embedded') -or
                    -not [Object]::ReferenceEquals((Get-WindowField $assignmentEditor '_dialogOwner'),$main) -or
                    $keyboardAssignmentHost.Children.Count -ne 1 -or
                    -not [Object]::ReferenceEquals(
                        $keyboardAssignmentHost.Children[0],(Get-WindowField $assignmentEditor '_root'))) {
                    throw 'Keyboard assignment page did not embed its existing editor exactly once'
                }
                if (Get-WindowField $assignmentEditor '_hasPendingAssignmentEdits') {
                    throw 'Entering the keyboard assignment page marked an unchanged selection as edited'
                }
                foreach ($field in @('_headingBand','_layer','_key','_layerLabel','_keyLabel','_closeButton')) {
                    if ((Get-WindowField $assignmentEditor $field).Visibility -ne [Windows.Visibility]::Collapsed) {
                        throw "Embedded keyboard editor retained its duplicate $field control"
                    }
                }
                $categoryNames = @(
                    'Unassigned','MouseButton','Media','Builtin',
                    'Chord','Macro','OfficialRaw')
                $categoryButtons = @(Get-WindowField $assignmentEditor '_kindButtons')
                if ($categoryButtons.Count -ne $categoryNames.Count) {
                    throw 'Embedded keyboard editor lost an assignment category'
                }
                foreach ($categoryButton in $categoryButtons) {
                    $categoryId = [Windows.Automation.AutomationProperties]::GetAutomationId($categoryButton)
                    $category = if ($categoryId.StartsWith('F87AssignmentCategory_')) {
                        $categoryId.Substring('F87AssignmentCategory_'.Length)
                    } else { '' }
                    if ($categoryButton -isnot [Windows.Controls.RadioButton] -or
                        $category -notin $categoryNames -or
                        [String]::IsNullOrWhiteSpace([string]$categoryButton.Content)) {
                        throw "Embedded keyboard category control is not one of the seven supported groups: $categoryId"
                    }
                }
                $kindBar = Get-WindowField $assignmentEditor '_kindGroupBar'
                $kindCategories = Get-WindowField $assignmentEditor '_kindCategories'
                $kindCombo = Get-WindowField $assignmentEditor '_kind'
                $keyboardGroup = Get-WindowField $assignmentEditor '_keyboardKindGroupButton'
                $extendedGroup = Get-WindowField $assignmentEditor '_extendedKindGroupButton'
                $assignmentRoot = Get-WindowField $assignmentEditor '_root'
                $assignmentActions = Get-AutomationControl $assignmentRoot 'F87AssignmentEditorActions'
                $assignmentStatus = Get-WindowField $assignmentEditor '_status'
                if ($kindBar -isnot [Windows.Controls.Grid] -or
                    $kindBar.Height -ne 36 -or $kindBar.Children.Count -ne 4 -or
                    $keyboardGroup -isnot [Windows.Controls.Button] -or
                    $extendedGroup -isnot [Windows.Controls.Button] -or
                    $keyboardGroup.Content -ne '键盘按键' -or
                    $extendedGroup.Content -ne '扩展按键' -or
                    $keyboardGroup.MinHeight -ne 32 -or $extendedGroup.MinHeight -ne 32 -or
                    [Windows.Automation.AutomationProperties]::GetName($keyboardGroup) -ne '键盘按键' -or
                    [Windows.Automation.AutomationProperties]::GetName($extendedGroup) -ne '扩展按键') {
                    throw 'Embedded keyboard editor lost its official two-group assignment selector'
                }
                $originalKindIndex = $kindCombo.SelectedIndex
                $loadingField = $assignmentEditor.GetType().GetField('_loading',$binding)
                $loadingField.SetValue($assignmentEditor,$true)
                try {
                    $keyboardGroup.RaiseEvent(
                        [Windows.RoutedEventArgs]::new([Windows.Controls.Primitives.ButtonBase]::ClickEvent))
                    $extendedGroup.RaiseEvent(
                        [Windows.RoutedEventArgs]::new([Windows.Controls.Primitives.ButtonBase]::ClickEvent))
                    if ($kindCombo.SelectedIndex -eq 1 -or
                        $kindCategories.Visibility -ne [Windows.Visibility]::Visible) {
                        throw 'Extended assignment group did not reveal the existing F87 categories'
                    }
                    $selectedExtendedCategory = @($categoryButtons | Where-Object {
                        [int]$_.Tag -eq $kindCombo.SelectedIndex
                    })
                    if ($selectedExtendedCategory.Count -ne 1 -or
                        -not $selectedExtendedCategory[0].IsChecked) {
                        $checked = if ($selectedExtendedCategory.Count -eq 1) {
                            $selectedExtendedCategory[0].IsChecked
                        } else { '<missing>' }
                        throw ("Extended assignment group did not retain its selected subcategory: " +
                            "kind=$($kindCombo.SelectedIndex), matches=$($selectedExtendedCategory.Count), checked=$checked")
                    }
                    $keyboardGroup.RaiseEvent(
                        [Windows.RoutedEventArgs]::new([Windows.Controls.Primitives.ButtonBase]::ClickEvent))
                    if ($kindCombo.SelectedIndex -ne 1 -or
                        $kindCategories.Visibility -ne [Windows.Visibility]::Collapsed) {
                        throw 'Keyboard assignment group did not restore the keyboard-key editor'
                    }
                    $kindCombo.SelectedIndex = $originalKindIndex
                }
                finally {
                    $loadingField.SetValue($assignmentEditor,$false)
                }
                $assignmentValue = Get-WindowField $assignmentEditor '_value'
                $stableAssignmentText = $assignmentValue.Text
                foreach ($mode in @('dark','light')) {
                    $null = $setAppearanceMode.Invoke($null,[object[]]@($mode,$false))
                    if ($kindCombo.SelectedIndex -ne $originalKindIndex -or
                        $assignmentValue.Text -ne $stableAssignmentText) {
                        throw ("Theme refresh changed the keyboard assignment while switching to {0}: " +
                            "kind={1}/{2}, value=<{3}>/<{4}>") -f
                            $mode,$kindCombo.SelectedIndex,$originalKindIndex,
                            $assignmentValue.Text,$stableAssignmentText
                    }
                    $themeFill = $driverThemeType.GetProperty('Fill',$staticBinding).GetValue($null,$null)
                    $themeAccent = $driverThemeType.GetProperty('Accent',$staticBinding).GetValue($null,$null)
                    $groupTrack = $kindBar.Children[0]
                    $groupIndicator = Get-WindowField $assignmentEditor '_kindGroupIndicator'
                    if ($groupTrack.Background -isnot [Windows.Media.SolidColorBrush] -or
                        $groupTrack.Background.Color -ne $themeFill.Color -or
                        $groupIndicator.Background -isnot [Windows.Media.SolidColorBrush] -or
                        $groupIndicator.Background.Color -ne $themeAccent.Color) {
                        throw "Keyboard assignment selector did not refresh its $mode palette"
                    }
                    foreach ($view in $mainSizes) {
                        Test-OfflineView $main $view.Size (
                            "MainWindow-keyboard-assignment-$mode-$($view.Name)")
                        if ($kindBar.ActualHeight -ne 36 -or $kindBar.ActualWidth -lt 200) {
                            throw "Keyboard assignment selector was clipped at $mode/$($view.Name)"
                        }
                        $actionsBounds = $assignmentActions.TransformToAncestor(
                            $assignmentRoot).TransformBounds(
                                [Windows.Rect]::new(
                                    0,0,$assignmentActions.ActualWidth,$assignmentActions.ActualHeight))
                        $statusBounds = $assignmentStatus.TransformToAncestor(
                            $assignmentRoot).TransformBounds(
                                [Windows.Rect]::new(
                                    0,0,$assignmentStatus.ActualWidth,$assignmentStatus.ActualHeight))
                        if (-not (Test-LayoutShown $assignmentActions $assignmentRoot) -or
                            $assignmentActions.ActualWidth -lt 200 -or
                            $assignmentActions.ActualHeight -lt 20 -or
                            $actionsBounds.Bottom -gt $statusBounds.Top + 0.5) {
                            throw ("Keyboard assignment actions were clipped or overlap status at " +
                                "$mode/$($view.Name): visible=$($assignmentActions.IsVisible), " +
                                "size=$($assignmentActions.ActualWidth)x$($assignmentActions.ActualHeight), " +
                                "actionsBottom=$($actionsBounds.Bottom), statusTop=$($statusBounds.Top)")
                        }
                        $actionButtons = @(
                            Get-VisualDescendants $assignmentActions |
                                Where-Object {
                                    $_ -is [Windows.Controls.Button] -and
                                    $_.Visibility -eq [Windows.Visibility]::Visible
                                })
                        if ($actionButtons.Count -ne 4) {
                            throw "Keyboard assignment lost a visible action button at $mode/$($view.Name)"
                        }
                        foreach ($actionButton in $actionButtons) {
                            $buttonBounds = $actionButton.TransformToAncestor(
                                $assignmentRoot).TransformBounds(
                                    [Windows.Rect]::new(
                                        0,0,$actionButton.ActualWidth,$actionButton.ActualHeight))
                            if ($buttonBounds.Left -lt $actionsBounds.Left - 0.5 -or
                                $buttonBounds.Top -lt $actionsBounds.Top - 0.5 -or
                                $buttonBounds.Right -gt $actionsBounds.Right + 0.5 -or
                                $buttonBounds.Bottom -gt $actionsBounds.Bottom + 0.5) {
                                throw "Keyboard assignment action is outside its fixed row at $mode/$($view.Name)"
                            }
                        }
                    }
                }
                $setAssignmentOperationState = $assignmentEditor.GetType().GetMethod(
                    'SetOperationState',$binding)
                if (-not $setAssignmentOperationState) {
                    throw 'Missing keyboard assignment operation-state route'
                }
                $null = $setAssignmentOperationState.Invoke(
                    $assignmentEditor,[object[]]@($true))
                if ($assignmentActions.IsEnabled) {
                    throw 'Keyboard assignment actions remained enabled during a device operation'
                }
                $null = $setAssignmentOperationState.Invoke(
                    $assignmentEditor,[object[]]@($false))
                if (-not $assignmentActions.IsEnabled) {
                    throw 'Keyboard assignment actions did not restore after the device operation'
                }
            }
        }
        $navigation = Get-WindowField $main '_sectionNavigation'
        for ($navIndex = 0; $navIndex -lt $navigation.Children.Count; $navIndex++) {
            $button = $navigation.Children[$navIndex]
            if ($family.Name -eq 'mouse' -and
                ($button.Height -ne 40 -or $button.MinHeight -ne 40 -or
                $button.Padding.Top -ne 8 -or $button.Padding.Bottom -ne 8)) {
                throw 'Shared driver sidebar item dimensions changed'
            }
            if ($family.Name -eq 'mouse' -and $button.Template.LoadContent().CornerRadius.TopLeft -ne 8) {
                throw 'ATK sidebar menu lost its official 8px corners'
            }
            $mark = $button.Content.Children[2]
            $expectedSelected = $navIndex -eq $index
            $expectedVisible = $expectedSelected
            if (($mark.Visibility -eq [Windows.Visibility]::Visible) -ne $expectedVisible) {
                throw "$($family.Name) section selection marker is incorrect at $navIndex after selecting $index"
            }
            $expectedStatus = if ($expectedSelected) { 'selected' } else { 'normal' }
            if ($button.Tag -ne $expectedStatus -or
                [Windows.Automation.AutomationProperties]::GetItemStatus($button) -ne $expectedStatus) {
                throw "$($family.Name) section item status is incorrect at $navIndex after selecting $index"
            }
        }
        foreach ($view in $mainSizes) {
            $savedImageDirectory = $ImageDirectory
            if ($family.Name -eq 'keyboard' -and $index -eq 2) {
                $ImageDirectory = $null
            }
            try {
                Test-OfflineView $main $view.Size (
                    "MainWindow-{0}-{1:00}-{2}" -f $family.Name,$index,$view.Name)
            }
            finally {
                $ImageDirectory = $savedImageDirectory
            }
            if ($family.Name -eq 'keyboard') {
                Test-SharedDriverShell $main $false 7
                if ($index -eq 1 -and
                    (Get-WindowField $assignmentEditor '_hasPendingAssignmentEdits')) {
                    throw "Measuring the unchanged embedded keyboard editor created pending edits at $($view.Name) size"
                }
            }
            if ($family.Name -eq 'mouse' -and $index -eq 3) {
                $performanceMouse = Get-WindowField $embedded '_performanceMouse'
                if ($performanceMouse.ActualHeight -lt 180 -or $performanceMouse.ActualWidth -lt 90) {
                    throw "Embedded performance artwork did not fill its half-height preview at $($view.Name) size"
                }
            }
            if ($family.Name -eq 'mouse' -and $index -eq 0) {
                $artworkViewport = Get-WindowField $preview '_mouseArtworkView'
                $artworkCanvas = Get-WindowField $preview '_mouseArtworkCanvas'
                $scale = $artworkCanvas.RenderTransform
                $expectedScale = [Math]::Min([double]1,[Math]::Min(
                    [double]$artworkViewport.ActualWidth / 800.0,
                    [double]$artworkViewport.ActualHeight / 600.0))
                if ($scale -isnot [Windows.Media.ScaleTransform] -or $expectedScale -le 0 -or
                    [Math]::Abs($scale.ScaleX - $expectedScale) -gt 0.001 -or
                    [Math]::Abs($scale.ScaleY - $expectedScale) -gt 0.001 -or
                    $scale.HasAnimatedProperties) {
                    throw "Mouse artwork scale did not reach its bounded offline endpoint at $($view.Name) size (viewport=$($artworkViewport.ActualWidth)x$($artworkViewport.ActualHeight), expected=$expectedScale, actual=$($scale.ScaleX)x$($scale.ScaleY), animated=$($scale.HasAnimatedProperties))"
                }
                $commandPanel = Get-WindowField $embedded '_commands'
                if ($commandPanel.Children.Count -ne 4) { throw 'Mouse command toolbar did not use the compact command groups' }
                $localMenu = $commandPanel.Children[0].ContextMenu
                $backupMenu = $commandPanel.Children[1].ContextMenu
                if ($localMenu.Items.Count -ne 3 -or $backupMenu.Items.Count -ne 2) {
                    throw 'Mouse toolbar overflow menus lost a configuration or backup command'
                }
                $tops = @(
                    foreach ($child in $commandPanel.Children) {
                        $child.TranslatePoint([Windows.Point]::new(0,0),$commandPanel).Y
                    }
                )
                if (($tops | Measure-Object -Maximum).Maximum -gt ($tops | Measure-Object -Minimum).Minimum + 1) {
                    throw "Mouse command toolbar wrapped at $($view.Name) size"
                }
            }
        }
    }
}
$null = $selectDevice.Invoke($main,@([PulseDrive.Core.Devices.DeviceFamily]::AulaF87Pro))
$keyboardNavigation = Get-WindowField $main '_sectionNavigation'
$keyboardNavigation.Children[1].RaiseEvent(
    [Windows.RoutedEventArgs]::new([Windows.Controls.Primitives.ButtonBase]::ClickEvent))
$assignmentEditor = Get-WindowField $main '_keyboardAssignmentEditor'
$assignmentSelectedKey = $assignmentEditor.GetType().GetProperty('SelectedKeyNumber',$binding)
$assignmentSelectedLayer = $assignmentEditor.GetType().GetProperty('SelectedLayer',$binding)
foreach ($number in @(42,87,1)) {
    Invoke-LocalUiCommand $keyboardCanvas "KeyboardKey$number"
    if ($assignmentSelectedKey.GetValue($assignmentEditor,$null) -ne $number -or
        (Get-WindowField $main '_selectedKeyboardKeyNumber') -ne $number -or
        [Windows.Automation.AutomationProperties]::GetItemStatus(
            (Get-AutomationControl $keyboardCanvas "KeyboardKey$number")) -ne 'selected') {
        throw "Keyboard preview selection did not reach the embedded editor for key $number"
    }
}
foreach ($layer in @(
    @{ Id = 'KeyboardLayerFn1'; Value = [PulseDrive.Core.Profiles.F87KeyAssignmentLayer]::Fn1 },
    @{ Id = 'KeyboardLayerKey'; Value = [PulseDrive.Core.Profiles.F87KeyAssignmentLayer]::Key })) {
    Invoke-LocalUiCommand (Get-WindowField $main '_keyboardLayerTools') $layer.Id
    if ($assignmentSelectedLayer.GetValue($assignmentEditor,$null) -ne $layer.Value -or
        (Get-WindowField $main '_selectedKeyboardLayer') -ne $layer.Value -or
        [Windows.Automation.AutomationProperties]::GetItemStatus(
            (Get-AutomationControl $main.Content $layer.Id)) -ne 'selected') {
        throw "Keyboard layer switch $($layer.Id) did not reach the embedded editor"
    }
}
foreach ($view in $mainSizes) {
    Test-OfflineView $main $view.Size ("MainWindow-keyboard-01-selected-{0}" -f $view.Name)
    Test-SharedDriverShell $main $false 7
}
if ((Get-WindowField $main '_endpoints').Count -ne 0 -or
    (Get-WindowField $main '_busy') -or
    $assignmentEditor.GetType().GetProperty('IsOperating',$binding).GetValue($assignmentEditor,$null) -or
    (Get-WindowField $assignmentEditor '_hasPendingAssignmentEdits') -or
    (Test-Path -LiteralPath $keyboardUiDataRoot)) {
    throw 'Keyboard selection or layer switching started device work, edited a draft, or wrote local data'
}
Write-Host 'PASS keyboard assignment lazy embedding, category controls, 87-key selection and KEY/FN1 switching without device or draft writes'
foreach ($mouseNavigationIndex in 0..6) {
    $null = $selectDevice.Invoke($main,@([PulseDrive.Core.Devices.DeviceFamily]::DragonflyR1Se))
    $mouseNavigation = Get-WindowField $main '_sectionNavigation'
    $mouseNavigation.Children[$mouseNavigationIndex].RaiseEvent(
        [Windows.RoutedEventArgs]::new([Windows.Controls.Primitives.ButtonBase]::ClickEvent))
    $null = $selectDevice.Invoke($main,@([PulseDrive.Core.Devices.DeviceFamily]::AulaF87Pro))
    foreach ($keyboardNavigationIndex in 0..6) {
        $keyboardNavigation = Get-WindowField $main '_sectionNavigation'
        $keyboardNavigation.Children[$keyboardNavigationIndex].RaiseEvent(
            [Windows.RoutedEventArgs]::new([Windows.Controls.Primitives.ButtonBase]::ClickEvent))
        Test-SharedDriverShell $main $false 7
        if ((Get-WindowField $main '_keyboardPageIndex') -ne $keyboardNavigationIndex -or
            (Get-WindowField $main '_mousePageIndex') -ne $mousePageByNavigationIndex[$mouseNavigationIndex]) {
            throw "Keyboard route $keyboardNavigationIndex depended on or changed mouse route $mouseNavigationIndex"
        }
    }
}
Write-Host 'PASS all seven mouse pages switch to every keyboard page without carrying over the mouse layout'
$musicNavigation = Get-WindowField $main '_aulaMusicNavigation'
$musicNavigation.RaiseEvent(
    [Windows.RoutedEventArgs]::new([Windows.Controls.Primitives.ButtonBase]::ClickEvent))
$keyboardPages = Get-WindowField $main '_keyboardPages'
$musicEditor = Get-WindowField $main '_keyboardMusicEditor'
$musicOperating = $musicEditor.GetType().GetProperty('IsOperating',$binding)
if ((Get-WindowField $main '_keyboardPageIndex') -ne 6 -or
    $musicEditor.Content -or $musicEditor.Owner -or
    -not $musicOperating -or $musicOperating.GetValue($musicEditor,$null)) {
    throw 'F87 music route did not embed its existing inactive workflow'
}
foreach ($pageIndex in 0..6) {
    $expected = if ($pageIndex -eq 6) { [Windows.Visibility]::Visible } else { [Windows.Visibility]::Collapsed }
    if ($keyboardPages[$pageIndex].Visibility -ne $expected) {
        throw "F87 music route left the wrong page visible: $pageIndex"
    }
}
foreach ($view in $mainSizes) {
    Test-OfflineView $main $view.Size ("MainWindow-keyboard-06-{0}" -f $view.Name)
    Test-SharedDriverShell $main $false 7
    if ($musicNavigation.Tag -ne 'selected' -or
        [Windows.Automation.AutomationProperties]::GetItemStatus($musicNavigation) -ne 'selected') {
        throw 'Keyboard music item did not use the shared navigation selection state'
    }
}
$refreshAppearance = $main.GetType().GetMethod('OnAppearanceChanged',$binding)
if (-not $refreshAppearance) {
    throw 'Missing AULA appearance refresh route'
}
foreach ($mode in @('dark','light')) {
    $null = $setAppearanceMode.Invoke($null,[object[]]@($mode,$false))
    $null = $refreshAppearance.Invoke($main,[object[]]@())
    Test-SharedDriverShell $main $false 7
    $windowBrush = $main.Background
    if ($mode -eq 'dark' -and $windowBrush.Color.ToString() -ne '#FF0F0F0F') {
        throw 'Dark appearance did not refresh the shared driver window color'
    }
    if ($mode -eq 'light' -and $windowBrush.Color.ToString() -ne '#FFEDEEF3') {
        throw 'Light appearance did not refresh the shared driver window color'
    }
}
foreach ($collapsed in @($true,$false)) {
    $null = $collapseSidebar.Invoke($main,[object[]]@($collapsed,$false))
    Test-SharedDriverShell $main $collapsed 7
    $name = if ($collapsed) { 'collapsed' } else { 'expanded' }
    Test-OfflineView $main $mainSizes[0].Size "MainWindow-keyboard-music-$name"
}
if ((Get-WindowField $main '_endpoints').Count -ne 0 -or
    $musicOperating.GetValue($musicEditor,$null)) {
    throw 'F87 music navigation unexpectedly started device or audio work'
}
Write-Host 'PASS shared ATK-style keyboard shell, cards, light/dark themes, navigation and embedded music page'
$preview = Get-WindowField $main '_deviceArtwork'
$null = $selectDevice.Invoke($main,@([PulseDrive.Core.Devices.DeviceFamily]::DragonflyR1Se))
$buildDevicePicker = $main.GetType().GetMethod('BuildDevicePicker',$binding)
$buildProfilePicker = $main.GetType().GetMethod('BuildProfilePicker',$binding)
$buildKeyboardProfilePicker = $main.GetType().GetMethod('BuildKeyboardProfilePicker',$binding)
$buildSettingsWindow = $main.GetType().GetMethod('BuildApplicationSettingsWindow',$binding)
if (-not $buildDevicePicker -or -not $buildProfilePicker -or
    -not $buildKeyboardProfilePicker -or -not $buildSettingsWindow) {
    throw 'Missing picker or settings-window construction-only routes'
}
$endpointsBeforePickers = (Get-WindowField $main '_endpoints').Count
$editorBeforePickers = Get-WindowField $main '_mouseEditor'
$appearanceButtons = @(Get-WindowField $editorBeforePickers '_appearanceButtons')
$mouseImageLoader = $main.GetType().GetMethods($staticBinding) |
    Where-Object { $_.Name -eq 'LoadMouseImage' -and $_.GetParameters().Count -eq 1 } |
    Select-Object -First 1
if ($appearanceButtons.Count -ne 2 -or -not $mouseImageLoader) {
    throw 'Missing black/white appearance controls or preview image loader'
}
$blackAppearance = $appearanceButtons | Where-Object { $_.Tag -eq 'black' } | Select-Object -First 1
$whiteAppearance = $appearanceButtons | Where-Object { $_.Tag -eq 'white' } | Select-Object -First 1
if (-not $blackAppearance -or -not $whiteAppearance) { throw 'Mouse appearance choices are incomplete' }
$blackAppearance.RaiseEvent(
    [Windows.RoutedEventArgs]::new([Windows.Controls.Primitives.ButtonBase]::ClickEvent))
$blackArtwork = $mouseImageLoader.Invoke($null,[object[]]@('black'))
$railThumbnail = Get-WindowField $main '_railDeviceThumbnail'
if (-not [Object]::ReferenceEquals($preview.MouseImage,$blackArtwork) -or
    -not [Object]::ReferenceEquals($railThumbnail.Source,$blackArtwork)) {
    throw 'Black mouse appearance did not update the main preview and sidebar thumbnail'
}
$isEditorOperating = $editorBeforePickers.GetType().GetProperty('IsOperating',$binding)
$loadedEditorProfile = $editorBeforePickers.GetType().GetProperty('LoadedBoardProfileIndex',$binding)
$selectEditorProfile = $editorBeforePickers.GetType().GetMethod('SelectBoardProfile',$binding)
if (-not $isEditorOperating -or -not $loadedEditorProfile -or -not $selectEditorProfile) {
    throw 'Missing local profile target or device operation state contract'
}
$loadedProfileBeforePickers = $loadedEditorProfile.GetValue($editorBeforePickers,$null)
$selectedDeviceBefore = Get-WindowField $main '_selectedDevice'
$devicePicker = $buildDevicePicker.Invoke($main,@())
$deviceChoices = Test-UnopenedPicker $devicePicker 'Device picker'
if ($deviceChoices.Children.Count -ne 2) { throw 'Device picker is missing a supported device choice' }
if ($devicePicker.Child.Height -ne $devicePicker.Child.MaxHeight -or
    $devicePicker.Child.CornerRadius.TopLeft -ne 8 -or -not $devicePicker.Child.Effect) {
    throw 'ATK device picker lost its full-height list surface or rounded menu style'
}
Test-PickerView $devicePicker ([Windows.Size]::new(280,$devicePicker.Child.Height)) 'MainWindow-mouse-device-picker'
$mouseChoiceImage = $deviceChoices.Children[0].Content.Children[0].Child
if ($mouseChoiceImage -isnot [Windows.Controls.Image] -or
    -not [Object]::ReferenceEquals($mouseChoiceImage.Source,$blackArtwork)) {
    throw 'Device picker did not keep the selected black mouse appearance'
}
$whiteAppearance.RaiseEvent(
    [Windows.RoutedEventArgs]::new([Windows.Controls.Primitives.ButtonBase]::ClickEvent))
if (-not [Object]::ReferenceEquals(
        $preview.MouseImage,$mouseImageLoader.Invoke($null,[object[]]@('white'))) -or
    -not [Object]::ReferenceEquals($railThumbnail.Source,$preview.MouseImage)) {
    throw 'White mouse appearance did not restore the main preview and sidebar thumbnail'
}
if ((Get-WindowField $main '_endpoints').Count -ne $endpointsBeforePickers -or
    $isEditorOperating.GetValue($editorBeforePickers,$null) -or
    $loadedEditorProfile.GetValue($editorBeforePickers,$null) -ne $loadedProfileBeforePickers -or
    (Get-WindowField $main '_selectedDevice') -ne $selectedDeviceBefore) {
    throw 'Building the device picker changed device selection or started a device operation'
}
$mouseProfilePicker = $buildProfilePicker.Invoke($main,@())
$mouseProfileChoices = Test-UnopenedPicker $mouseProfilePicker 'Mouse profile picker'
Test-PickerView $mouseProfilePicker ([Windows.Size]::new(260,300)) 'MainWindow-mouse-profile-picker'
$mouseProfileButtons = @($mouseProfileChoices.Children | Where-Object { $_ -is [Windows.Controls.Button] })
if ($mouseProfileButtons.Count -ne 5) { throw 'Mouse profile picker should have four targets and one management command' }
for ($index = 0; $index -lt 4; $index++) {
    if ($mouseProfileButtons[$index].Content -ne "板载档案 $($index + 1)") {
        throw "Mouse profile target $index is mislabeled"
    }
}
$null = $selectEditorProfile.Invoke($editorBeforePickers,[object[]]@([int]3))
if ($isEditorOperating.GetValue($editorBeforePickers,$null) -or
    $loadedEditorProfile.GetValue($editorBeforePickers,$null) -ne $loadedProfileBeforePickers -or
    (Get-WindowField $main '_endpoints').Count -ne $endpointsBeforePickers) {
    throw 'Selecting a local board-profile target started a device operation'
}
$null = $selectDevice.Invoke($main,@([PulseDrive.Core.Devices.DeviceFamily]::AulaF87Pro))
$aulaDevicePicker = $buildDevicePicker.Invoke($main,@())
$null = Test-UnopenedPicker $aulaDevicePicker 'Keyboard device picker'
$driverThemeType = $app.GetType('PulseDrive.App.DriverTheme',$true)
$isAulaScope = $driverThemeType.GetMethod('IsAula',$staticBinding)
if ($aulaDevicePicker.Child.CornerRadius.TopLeft -ne 8 -or
    -not $aulaDevicePicker.Child.Effect -or
    $isAulaScope.Invoke($null,[object[]]@($aulaDevicePicker.Child))) {
    throw 'Keyboard device picker did not use the shared driver popup style'
}
Test-PickerView $aulaDevicePicker ([Windows.Size]::new(280,180)) 'MainWindow-keyboard-device-picker'
$setDropDownExpanded = $driverThemeType.GetMethod('SetDropDownExpanded',$staticBinding)
foreach ($field in @('_railDeviceChevron','_railProfileChevron')) {
    $arrow = Get-WindowField $main $field
    foreach ($expanded in @($true,$false,$true,$false)) {
        $null = $setDropDownExpanded.Invoke($null,[object[]]@($arrow,$expanded))
        if ($arrow.RenderTransform -isnot [Windows.Media.RotateTransform] -or
            $arrow.RenderTransform.Angle -ne $(if ($expanded) { 180 } else { 0 }) -or
            $arrow.RenderTransformOrigin -ne [Windows.Point]::new(.5,.5) -or
            $arrow.RenderTransform.HasAnimatedProperties) {
            throw 'Picker chevron did not settle to its centered open/closed state without a presentation source'
        }
    }
}
$keyboardProfiles = Get-WindowField $main '_keyboardProfile'
$savedKeyboardItems = @($keyboardProfiles.Items)
$savedKeyboardSelection = $keyboardProfiles.SelectedIndex
try {
    foreach ($case in @(
        @{ Name = 'default'; Count = 2 },
        @{ Name = 'scrolling'; Count = 40 })) {
        $keyboardProfiles.Items.Clear()
        foreach ($index in 1..$case.Count) {
            $item = [Windows.Controls.ComboBoxItem]::new()
            $item.Content = "Offline local profile $index"
            $null = $keyboardProfiles.Items.Add($item)
        }
        $keyboardProfiles.SelectedIndex = $case.Count - 1
        $keyboardProfilePicker = $buildKeyboardProfilePicker.Invoke($main,@())
        $keyboardProfileContent = Test-UnopenedPicker $keyboardProfilePicker 'Keyboard profile picker'
        $keyboardProfileParts = Get-KeyboardProfilePickerParts $keyboardProfileContent 'Keyboard profile picker'
        if ($keyboardProfilePicker.Child.CornerRadius.TopLeft -ne 8 -or
            -not $keyboardProfilePicker.Child.Effect -or
            $isAulaScope.Invoke($null,[object[]]@($keyboardProfilePicker.Child))) {
            throw 'Keyboard profile picker did not use the shared driver popup style'
        }
        Test-PickerView $keyboardProfilePicker ([Windows.Size]::new(280,230)) (
            "MainWindow-keyboard-profile-picker-{0}" -f $case.Name)
        $keyboardProfilePicker.Child.Measure([Windows.Size]::new(280,230))
        $keyboardProfilePicker.Child.Arrange([Windows.Rect]::new(0,0,280,230))
        $keyboardProfilePicker.Child.UpdateLayout()
        $keyboardProfileButtons = @($keyboardProfileParts.Choices.Children | Where-Object {
            $_ -is [Windows.Controls.Button]
        })
        if ($keyboardProfileButtons.Count -ne $keyboardProfiles.Items.Count) {
            throw 'Keyboard profile picker did not mirror the current local profile entries'
        }
        for ($index = 0; $index -lt $keyboardProfiles.Items.Count; $index++) {
            if ($keyboardProfileButtons[$index].Content -ne $keyboardProfiles.Items[$index].Content) {
                throw "Keyboard profile picker entry $index does not match its local profile label"
            }
        }
        $manageBounds = $keyboardProfileParts.Manage.TransformToAncestor(
            $keyboardProfilePicker.Child).TransformBounds(
                [Windows.Rect]::new([Windows.Point]::new(0,0),$keyboardProfileParts.Manage.RenderSize))
        if ($manageBounds.Top -lt 0 -or
            $manageBounds.Bottom -gt $keyboardProfilePicker.Child.ActualHeight + 1 -or
            $manageBounds.Right -gt $keyboardProfilePicker.Child.ActualWidth + 1 -or
            $keyboardProfileParts.Manage.ActualHeight -le 0 -or
            ($case.Count -gt 2 -and $keyboardProfileParts.List.ScrollableHeight -le 0)) {
            throw 'Keyboard profile picker clipped its management command or failed to scroll a long profile list'
        }
        $keyboardProfileParts.List.ScrollToEnd()
        $keyboardProfileContent.UpdateLayout()
        if ($keyboardProfileParts.Manage.TransformToAncestor(
                $keyboardProfilePicker.Child).TransformBounds(
                    [Windows.Rect]::new([Windows.Point]::new(0,0),
                        $keyboardProfileParts.Manage.RenderSize)) -ne $manageBounds) {
            throw 'Keyboard profile management command moved with the scrolling profile list'
        }
    }
    $keyboardProfileButtons[0].RaiseEvent(
        [Windows.RoutedEventArgs]::new([Windows.Controls.Primitives.ButtonBase]::ClickEvent))
    if ($keyboardProfiles.SelectedIndex -ne 0) {
        throw 'Keyboard profile picker did not select its local profile entry'
    }
    $keyboardProfileParts.Manage.RaiseEvent(
        [Windows.RoutedEventArgs]::new([Windows.Controls.Primitives.ButtonBase]::ClickEvent))
    if ((Get-WindowField $main '_keyboardPageIndex') -ne 4) {
        throw 'Keyboard profile management command did not open the configuration page'
    }
    Test-SharedDriverShell $main $false 7
    if ($isEditorOperating.GetValue($editorBeforePickers,$null) -or
        (Get-WindowField $main '_busy') -or
        (Get-WindowField $main '_endpoints').Count -ne $endpointsBeforePickers) {
        throw 'Selecting a local keyboard profile started a device operation'
    }
}
finally {
    $keyboardProfiles.Items.Clear()
    foreach ($item in $savedKeyboardItems) {
        $null = $keyboardProfiles.Items.Add($item)
    }
    $keyboardProfiles.SelectedIndex = $savedKeyboardSelection
}
$null = $selectDevice.Invoke($main,@([PulseDrive.Core.Devices.DeviceFamily]::DragonflyR1Se))
$settingsWindowFirst = $buildSettingsWindow.Invoke($main,@())
$settingsWindowSecond = $buildSettingsWindow.Invoke($main,@())
if (-not [Object]::ReferenceEquals($settingsWindowFirst,$settingsWindowSecond) -or
    $settingsWindowFirst.IsVisible -or
    (Get-WindowField $main '_endpoints').Count -ne $endpointsBeforePickers -or
    $isEditorOperating.GetValue($editorBeforePickers,$null)) {
    throw 'Repeated settings-window construction duplicated its instance or started a device operation'
}
Write-Host 'PASS unopened device/profile pickers, non-writing profile targets and reusable software settings window'
$navigation = Get-WindowField $main '_sectionNavigation'
$navigation.Children[0].RaiseEvent(
    [Windows.RoutedEventArgs]::new([Windows.Controls.Primitives.ButtonBase]::ClickEvent))
if ((Get-WindowField $main '_mousePageIndex') -ne 1 -or
    -not $showMouseLabels.GetValue($preview,$null)) {
    throw 'Mouse button navigation did not restore the labeled preview'
}
$null = Test-OfflineView $main $mainSizes[0].Size 'MainWindow-mouse-official-artwork'
$setBusy = $main.GetType().GetMethod('SetBusy',$binding)
if (-not $setBusy) { throw 'Missing visual busy-state route' }
try {
    $null = $setBusy.Invoke($main,[object[]]@($true))
    $progress = Get-WindowField $main '_operationProgress'
    if (-not (Get-WindowField $main '_busy') -or
        $progress.Visibility -ne [Windows.Visibility]::Visible -or
        -not $progress.IsIndeterminate -or
        (Get-WindowField $main '_refreshButton').IsEnabled -or
        (Get-WindowField $main '_sectionNavigation').IsEnabled -or
        (Get-WindowField $main '_endpoints').Count -ne 0 -or
        $isEditorOperating.GetValue($editorBeforePickers,$null)) {
        throw 'Visual busy state did not lock navigation without starting a device operation'
    }
    Test-OfflineView $main $mainSizes[0].Size 'MainWindow-busy'
}
finally { $null = $setBusy.Invoke($main,[object[]]@($false)) }
if ((Get-WindowField $main '_operationProgress').Visibility -ne [Windows.Visibility]::Collapsed -or
    -not (Get-WindowField $main '_refreshButton').IsEnabled -or
    -not (Get-WindowField $main '_sectionNavigation').IsEnabled) {
    throw 'Clearing visual busy state did not restore navigation'
}
$busyField = $main.GetType().GetField('_busy',$binding)
$exitRequestedField = $main.GetType().GetField('_exitRequested',$binding)
$onMainClosing = $main.GetType().GetMethod('OnClosing',$binding)
if (-not $busyField -or -not $exitRequestedField -or -not $onMainClosing -or
    (Get-WindowField $main '_wiredSnapshotCancellation') -or
    $musicOperating.GetValue($musicEditor,$null) -or
    $isEditorOperating.GetValue($editorBeforePickers,$null)) {
    throw 'Missing safe, inactive main-window closing regression route'
}
$savedMainBusy = $busyField.GetValue($main)
$savedExitRequested = $exitRequestedField.GetValue($main)
$savedFooterMessage = Get-WindowField $main '_footerMessage'
try {
    $busyField.SetValue($main,$true)
    $exitRequestedField.SetValue($main,$true)
    $closingArgs = [ComponentModel.CancelEventArgs]::new()
    $null = $onMainClosing.Invoke($main,[object[]]@($closingArgs))
    if (-not $closingArgs.Cancel -or $exitRequestedField.GetValue($main) -or
        -not $busyField.GetValue($main) -or $main.IsVisible -or
        [Windows.PresentationSource]::FromVisual($main) -or
        (Get-WindowField $main '_endpoints').Count -ne 0) {
        throw 'Blocked busy closing retained exit intent, closed its window, or started device work'
    }
}
finally {
    $busyField.SetValue($main,$savedMainBusy)
    $exitRequestedField.SetValue($main,$savedExitRequested)
    $null = $main.GetType().GetMethod('SetFooterMessage',$binding).Invoke($main,@($savedFooterMessage))
}
Write-Host 'PASS busy main-window closing is cancelled and clears pending exit intent without showing or closing a window'
$previewImage = $preview.GetType().GetProperty('MouseImage',$binding).GetValue($preview,$null)
if (-not $previewImage -or $previewImage.Width -le 0 -or $previewImage.Height -le 0) { throw 'Main mouse preview image is empty' }
$mouseArtwork = Get-WindowField $preview '_mouseImage'
$mouseCanvas = Get-WindowField $preview '_mouseArtworkCanvas'
if ($mouseArtwork.Width -ne 390 -or $mouseArtwork.Height -ne 600 -or
    $mouseCanvas.Width -ne 800 -or $mouseCanvas.Height -ne 600 -or
    [Windows.Controls.Canvas]::GetLeft($mouseArtwork) -ne 205 -or
    [Windows.Controls.Canvas]::GetTop($mouseArtwork) -ne 0) {
    throw 'Official mouse artwork dimensions or responsive callout canvas changed'
}
$hotspots = Get-WindowField $preview '_mouseHotspots'
if ($hotspots.Count -ne 6) {
    throw 'Expected six linked mouse callouts'
}
$actionCombos = Get-WindowField $embedded '_buttonActions'
$actionLabels = @($hotspots | ForEach-Object { $_.Content.Children[1] })
$expectedActionLabels = @('左键','右键','中键','后退','前进','DPI循环')
if ($actionLabels[3].Text -ne '后退' -or $actionLabels[4].Text -ne '前进' -or
    $actionLabels[5].Text -ne 'DPI循环') {
    throw 'Mouse callout default labels no longer match the official front-button mapping'
}
$actionCombos[5].SelectedIndex = 12
if ($actionLabels[5].Text -ne '禁用') {
    throw 'Mouse callout did not mirror the existing local button draft'
}
$actionCombos[5].SelectedIndex = 0
if ($actionLabels[5].Text -ne 'DPI循环') {
    throw 'Mouse callout did not restore the official default mapping label'
}
$resetEditor = $embedded.GetType().GetMethod('Reset',$binding)
if (-not $resetEditor) { throw 'Missing local mouse editor reset route' }
foreach ($index in 0..5) { $actionCombos[$index].SelectedIndex = 12 }
$null = $resetEditor.Invoke($embedded,@([PulseDrive.Core.Profiles.AtkMouseProfile]::new()))
$actionCombos = Get-WindowField $embedded '_buttonActions'
for ($index = 0; $index -lt 6; $index++) {
    if ($actionLabels[$index].Text -ne $expectedActionLabels[$index]) {
        throw "Mouse reset did not refresh callout label $index"
    }
}
for ($index = 0; $index -lt 6; $index++) {
    $button = $hotspots[$index]
    Test-MouseCallout $button $index -1 'Unselected main preview'
    $point = (Get-WindowField $button '_marker').Children[2]
    $point.RaiseEvent([Windows.RoutedEventArgs]::new([Windows.Controls.Button]::ClickEvent))
    if ($editorSelectedButton.GetValue($embedded,$null) -ne $index -or
        $selectedHotspot.GetValue($preview,$null) -ne $index) {
        throw "Artwork point $index did not select its corresponding assignment"
    }
    $point.RaiseEvent([Windows.RoutedEventArgs]::new([Windows.Controls.Button]::ClickEvent))
    if ($editorSelectedButton.GetValue($embedded,$null) -ne -1) { throw "Point $index did not toggle off" }
    $chrome = $button.Template.LoadContent()
    if ($button.Height -ne 66 -or $button.Padding.Left -ne 16 -or
        $chrome.CornerRadius.TopLeft -ne 8) {
        throw "Mouse callout $index lost its official card spacing or radius"
    }
    $button.RaiseEvent([Windows.RoutedEventArgs]::new([Windows.Controls.Primitives.ButtonBase]::ClickEvent))
    if ($selectedHotspot.GetValue($preview,$null) -ne $index -or
        (Get-WindowField $embedded '_tabs').SelectedIndex -ne 1 -or
        $editorSelectedButton.GetValue($embedded,$null) -ne $index) {
        throw "Mouse callout $index did not select the matching editor control"
    }
    if ($contentSurface.Visibility -ne [Windows.Visibility]::Visible -or
        $previewColumn.Width.GridUnitType -ne [Windows.GridUnitType]::Star -or
        [Math]::Abs($previewColumn.Width.Value - 0.65) -gt 0.001 -or
        [Math]::Abs($editorColumn.Width.Value - 0.35) -gt 0.001 -or
        $editorColumn.MinWidth -ne 300) {
        throw "Mouse callout $index did not open the official 65/35 editor layout"
    }
    $editorTranslation = Get-WindowField $main '_mouseEditorTranslation'
    if ($editorTranslation.X -ne 0 -or $editorTranslation.HasAnimatedProperties -or
        -not $editorHost.IsHitTestVisible) {
        throw "Mouse callout $index left its editor translated or noninteractive"
    }
    if ($button.Opacity -ne 1 -or ([Windows.Controls.StackPanel]$button.Content).Opacity -ne 1) {
        throw "Selected mouse callout $index dimmed its card or text"
    }
    if ($index -eq 0) {
        foreach ($view in $mainSizes) {
            Test-OfflineView $main $view.Size ("MainWindow-mouse-selected-button-{0}" -f $view.Name)
            Test-AtkButtonLayout $embedded $true ("MainWindow-selected-button-{0}" -f $view.Name)
        }
        $null = $setAppearanceMode.Invoke($null,[object[]]@('dark',$false))
        Test-OfflineView $main $mainSizes[0].Size 'MainWindow-mouse-selected-button-dark'
        $null = $setAppearanceMode.Invoke($null,[object[]]@('light',$false))
    }
    for ($other = 0; $other -lt 6; $other++) {
        if ($hotspots[$other].Opacity -ne 1) {
            throw "Mouse callout $other card opacity changed while selecting $index"
        }
        Test-MouseCallout $hotspots[$other] $other $index 'Selected main preview'
    }
    $innerIcon = Get-WindowField $button '_ring'
    if ($innerIcon.Width -ne 18 -or $innerIcon.Height -ne 18 -or
        $innerIcon.StrokeDashArray.Count -gt 0) {
        throw "Selected mouse callout $index did not use the official solid selection ring"
    }
    $button.RaiseEvent(
        [Windows.RoutedEventArgs]::new([Windows.Controls.Primitives.ButtonBase]::ClickEvent))
    if ($selectedHotspot.GetValue($preview,$null) -ne -1 -or
        $editorSelectedButton.GetValue($embedded,$null) -ne -1 -or
        $contentSurface.Visibility -ne [Windows.Visibility]::Visible -or
        $previewColumn.Width.Value -ne 1 -or $editorColumn.Width.Value -ne 0) {
        throw "Mouse callout $index could not clear selection and restore the full-width preview"
    }
    if ($editorTranslation.X -lt 300 -or $editorTranslation.HasAnimatedProperties -or
        $editorHost.IsHitTestVisible) {
        throw "Mouse callout $index left the hidden editor interactive or inside the preview"
    }
}
if ((Get-WindowField $main '_mousePageIndex') -ne 1) {
    throw 'Mouse callout did not synchronize the main navigation'
}
$rightClickArgs = [Windows.Input.MouseButtonEventArgs]::new(
    [Windows.Input.Mouse]::PrimaryDevice,0,[Windows.Input.MouseButton]::Right)
$rightClickArgs.RoutedEvent = [Windows.UIElement]::MouseRightButtonUpEvent
$hotspots[2].RaiseEvent($rightClickArgs)
if ($selectedHotspot.GetValue($preview,$null) -ne 2 -or
    $editorSelectedButton.GetValue($embedded,$null) -ne 2) {
    throw 'Right-click did not select the mouse callout'
}
$rightClickArgs = [Windows.Input.MouseButtonEventArgs]::new(
    [Windows.Input.Mouse]::PrimaryDevice,0,[Windows.Input.MouseButton]::Right)
$rightClickArgs.RoutedEvent = [Windows.UIElement]::MouseRightButtonUpEvent
$hotspots[2].RaiseEvent($rightClickArgs)
if ($selectedHotspot.GetValue($preview,$null) -ne -1 -or
    $contentSurface.Visibility -ne [Windows.Visibility]::Visible) {
    throw 'Right-click did not clear the selected mouse callout'
}
$navigation.Children[3].RaiseEvent(
    [Windows.RoutedEventArgs]::new([Windows.Controls.Primitives.ButtonBase]::ClickEvent))
if ($showMouseLabels.GetValue($preview,$null)) {
    throw 'Performance page still exposes mouse remapping labels'
}
for ($index = 0; $index -lt 6; $index++) {
    if ($hotspots[$index].Visibility -ne [Windows.Visibility]::Collapsed -or
        (Get-WindowField $hotspots[$index] '_marker').Visibility -ne [Windows.Visibility]::Collapsed -or
        (Get-WindowField $hotspots[$index] '_leader').Visibility -ne [Windows.Visibility]::Collapsed) {
        throw "Performance page left mouse callout $index visible or hit-testable"
    }
}
$navigation.Children[0].RaiseEvent(
    [Windows.RoutedEventArgs]::new([Windows.Controls.Primitives.ButtonBase]::ClickEvent))
if (-not $showMouseLabels.GetValue($preview,$null)) {
    throw 'Returning to mouse button page did not restore callout labels'
}
$desktopShell = Get-WindowField $main '_desktopShell'
if ($desktopShell.IsAvailable -or (Get-WindowField $main '_endpoints').Count -ne 0) {
    throw 'Offline navigation activated hardware discovery or the tray'
}
Test-DpiPicker
$mouse = New-OfflineWindow 'AtkProfileWindow' @($null,$null)
$liftOffBuilder = $mouse.GetType().GetMethod('BuildLiftOffControl',$binding)
if (-not $liftOffBuilder) { throw 'Missing ATK lift-off diagram builder' }
foreach ($liftOffValue in @(1,2)) {
    $liftOffProfile = [PulseDrive.Core.Profiles.AtkMouseProfile]::new()
    $liftOffProfile.LiftOff = $liftOffValue
    $liftOffLayout = $liftOffBuilder.Invoke($mouse,@($liftOffProfile))
    $liftOffLayout.Measure([Windows.Size]::new(640,180))
    $liftOffLayout.Arrange([Windows.Rect]::new(0,0,640,180))
    $liftOffLayout.UpdateLayout()
    $liftOffVisuals = Get-VisualDescendants $liftOffLayout
    $liftOffDiagram = @($liftOffVisuals | Where-Object {
        $_ -is [Windows.Controls.Border] -and $_.Width -eq 180 -and $_.Height -eq 130
    })
    $liftOffMouse = @($liftOffVisuals | Where-Object {
        $_ -is [Windows.Shapes.Path] -and $_.Width -eq 72 -and $_.Height -eq 26
    })
    $liftOffLines = @($liftOffVisuals | Where-Object { $_ -is [Windows.Shapes.Line] })
    $expectedMouseTop = if ($liftOffValue -eq 1) { 69 } else { 54 }
    $expectedHeightLineTop = if ($liftOffValue -eq 1) { 95 } else { 80 }
    if ($liftOffDiagram.Count -ne 1 -or $liftOffMouse.Count -ne 1 -or $liftOffLines.Count -ne 4 -or
        $liftOffMouse[0].Fill.Color.ToString() -ne '#D9000000' -or
        [Windows.Controls.Canvas]::GetTop($liftOffMouse[0]) -ne $expectedMouseTop -or
        $liftOffLines[0].Y1 -ne 108.5 -or $liftOffLines[0].StrokeThickness -ne 3 -or
        $liftOffLines[0].StrokeDashCap -ne [Windows.Media.PenLineCap]::Round -or
        $liftOffLines[0].Stroke.Color.ToString() -ne '#66000000' -or
        $liftOffLines[1].Y1 -ne $expectedHeightLineTop) {
        throw "ATK lift-off diagram does not match the official $liftOffValue mm artwork geometry"
    }
    if (@($liftOffVisuals | Where-Object {
        $_ -is [Windows.Controls.TextBlock] -and $_.Text -eq "$liftOffValue mm"
    }).Count -ne 1) {
        throw 'ATK lift-off diagram has an extra label outside the official segmented control'
    }
}
Write-Host 'PASS official ATK lift-off artwork color, 180px panel and 1/2mm geometry'
$tabs = Get-WindowField $mouse '_tabs'
if ($tabs.Items.Count -ne 7) { throw 'Unexpected editor tabs' }
$primaryProperty = $app.GetType('PulseDrive.App.DriverTheme',$true).GetField(
    'IsPrimaryButtonProperty',$staticBinding)
$primaryCommand = @(Get-LabeledCommand $mouse.Content '核对并应用')
$primaryValue = if ($primaryCommand.Count -eq 1 -and $primaryProperty) {
    $primaryCommand[0].GetValue($primaryProperty.GetValue($null))
}
if (-not $primaryProperty -or $primaryCommand.Count -ne 1 -or
    -not [bool]$primaryValue) {
    throw 'ATK apply command is missing its explicit primary-button state'
}
$buttonTemplate = $primaryCommand[0].Template
$primaryTriggers = @($buttonTemplate.Triggers | Where-Object {
    $_ -is [Windows.MultiTrigger] -and
    @($_.Conditions | Where-Object {
        $_.Property.Name -eq 'IsPrimaryButton' -and $_.Value -eq $true
    }).Count -eq 1
})
if ($primaryTriggers.Count -lt 3) {
    throw 'ATK primary button is missing hover, pressed and disabled states'
}
$dpiSliders = Get-WindowField $mouse '_dpiSliders'
$dpiPreserve = Get-WindowField $mouse '_dpiPreserveOriginals'
if ($dpiSliders.Count -ne 16 -or $dpiPreserve.Count -ne 16) { throw 'Expected sixteen visible DPI sliders and preserve controls' }
foreach ($slider in $dpiSliders) {
    if ($slider.Visibility -ne [Windows.Visibility]::Visible -or $slider.IsEnabled) {
        throw 'Unconfigured DPI slider should be visible and disabled while preserving the original value'
    }
    $null = $slider.ApplyTemplate()
    if (-not $slider.Template.FindName('PART_Track',$slider)) {
        throw 'DPI slider is missing its themed interactive track'
    }
}
$macroEmptyStates = Get-WindowField $mouse '_macroEmptyStates'
if ($macroEmptyStates.Count -ne 7) { throw 'Expected empty-state guidance for all seven macro slots' }
foreach ($emptyState in $macroEmptyStates) {
    if ($emptyState.Visibility -ne [Windows.Visibility]::Visible) { throw 'Empty macro slot guidance is hidden' }
}
$setDialogOwner = $mouse.GetType().GetMethod('SetDialogOwner',$binding)
$dialogOwner = $mouse.GetType().GetProperty('DialogOwner',$binding)
if ($mouse.Owner -or -not [Object]::ReferenceEquals($dialogOwner.GetValue($mouse,$null),$mouse)) {
    throw 'Standalone editor has unexpected ownership'
}
$null = $setDialogOwner.Invoke($mouse,@($main))
if ($mouse.Owner -or -not [Object]::ReferenceEquals($dialogOwner.GetValue($mouse,$null),$main)) {
    throw 'Editor dialog owner route failed'
}
$null = $setDialogOwner.Invoke($mouse,[object[]]@($null))
if ($mouse.Owner -or -not [Object]::ReferenceEquals($dialogOwner.GetValue($mouse,$null),$mouse)) {
    throw 'Clearing the editor dialog owner failed'
}
$initialTab = $mouse.GetType().GetProperty('InitialTabIndex',$binding)
$selectTab = $mouse.GetType().GetMethod('SelectInitialTab',$binding)
$mouseSizes = @(
    @{ Name = 'default'; Size = (Get-DefaultViewSize $mouse) },
    @{ Name = 'compact'; Size = [Windows.Size]::new($mouse.MinWidth,[Math]::Max(360,$mouse.MinHeight - 40)) }
)
foreach ($index in 0..6) {
    $initialTab.SetValue($mouse,$index,$null)
    $null = $selectTab.Invoke($mouse,@())
    if ($tabs.SelectedIndex -ne $index) { throw "Mouse editor route failed for tab $index" }
    foreach ($view in $mouseSizes) {
        Test-OfflineView $mouse $view.Size ("AtkProfileWindow-page-{0:00}-{1}" -f $index,$view.Name)
        if ($index -eq 0) {
            Test-AtkDpiLayout $mouse ("AtkProfileWindow-DPI-{0}" -f $view.Name)
        }
        if ($index -eq 1) {
            Test-AtkButtonLayout $mouse $false ("AtkProfileWindow-buttons-{0}" -f $view.Name)
        }
        if ($index -eq 3) {
            $performanceMouse = Get-WindowField $mouse '_performanceMouse'
            $minimumHeight = if ($view.Name -eq 'compact') { 80 } else { 150 }
            $minimumWidth = if ($view.Name -eq 'compact') { 40 } else { 75 }
            if (-not $performanceMouse.Source -or
                $performanceMouse.ActualHeight -lt $minimumHeight -or
                $performanceMouse.ActualWidth -lt $minimumWidth) {
                throw "Performance page product artwork collapsed at $($view.Name) size"
            }
        }
    }
    $tabs.SelectedItem.Content.Measure([Windows.Size]::new(600,380))
    if ($tabs.SelectedItem.Content.DesiredSize.Height -le 0) { throw "Mouse editor page $index did not measure" }
}
$selectButton = $mouse.GetType().GetMethod('SelectButton',$binding)
$selectedButton = $mouse.GetType().GetProperty('SelectedButtonSlot',$binding)
if (-not $selectedButton) { $selectedButton = $mouse.GetType().GetProperty('SelectedButtonIndex',$binding) }
if ($selectButton -or $selectedButton) {
    if (-not $selectButton -or -not $selectedButton) { throw 'Incomplete mouse button route contract' }
    foreach ($index in 0..5) {
        $null = $selectButton.Invoke($mouse,@([int]$index))
        if ($tabs.SelectedIndex -ne 1 -or $selectedButton.GetValue($mouse,$null) -ne $index) {
            throw "Mouse button route failed for $index"
        }
        Test-OfflineView $mouse $mouseSizes[0].Size ("AtkProfileWindow-button-{0:00}" -f $index)
        Test-AtkButtonLayout $mouse $false ("AtkProfileWindow-button-{0:00}" -f $index)
    }
    $lastHotspot = Get-AutomationControl (Get-WindowField $mouse '_buttonWorkspace') 'AtkButtonHotspot5'
    $lastHotspot.RaiseEvent(
        [Windows.RoutedEventArgs]::new([Windows.Controls.Primitives.ButtonBase]::ClickEvent))
    if ($selectedButton.GetValue($mouse,$null) -ne -1) {
        throw 'Clicking the selected standalone mouse label did not close its editor'
    }
    Test-OfflineView $mouse $mouseSizes[1].Size 'AtkProfileWindow-button-deselected-compact'
    Test-AtkButtonLayout $mouse $false 'AtkProfileWindow-button-deselected-compact'
}
$dpiPreserve[0].IsChecked = $false
$dpiPreserve[1].IsChecked = $false
if (-not $dpiSliders[0].IsEnabled) { throw 'Clearing preserve-original did not enable the DPI slider' }
$dpiTrack = $dpiSliders[0].Template.FindName('PART_Track',$dpiSliders[0])
$dpiTrack.Value = [Math]::Min(1,$dpiSliders[0].Maximum)
if ($dpiSliders[0].Value -ne $dpiTrack.Value) { throw 'DPI slider track did not update its value' }
$dpiSliders[1].Value = [Math]::Min(1,$dpiSliders[1].Maximum)
$null = $mouse.GetType().GetMethod('Capture',$binding).Invoke($mouse,@())
$mouseProfile = Get-WindowField $mouse '_profile'
if ($null -eq $mouseProfile.X[0]) { throw 'DPI slider movement did not update the draft' }
$dpiPreserve[0].IsChecked = $true
$dpiPreserve[1].IsChecked = $true
if ($dpiSliders[0].IsEnabled) { throw 'Restoring preserve-original did not disable the DPI slider' }
$null = $mouse.GetType().GetMethod('Capture',$binding).Invoke($mouse,@())
$mouseProfile = Get-WindowField $mouse '_profile'
if ($null -ne $mouseProfile.X[0]) { throw 'Preserve-original changed an unconfigured DPI value' }
$initialTab.SetValue($mouse,2,$null)
$null = $selectTab.Invoke($mouse,@())
$macroPage = $tabs.Items[2].Content.Content
$null = Test-OfflineView $mouse $mouseSizes[0].Size 'AtkProfileWindow-macro-empty-library'
$macroHeader = Get-AutomationControl $macroPage 'AtkMacroLibraryHeader'
$macroPrompt = Get-AutomationControl $macroPage 'AtkMacroPromptBackground'
$macroPromptHost = Get-AutomationControl $macroPage 'AtkMacroSelectPrompt'
if (Test-LayoutShown $macroHeader $macroPage) {
    throw 'Empty macro library must hide the populated-library header'
}
$macroVisuals = Get-VisualDescendants $macroPage
$newMacroButtons = @(Get-LabeledCommand $macroPage '新建宏')
if ($newMacroButtons.Count -ne 1 -or
    -not (Test-LayoutShown $newMacroButtons[0] $macroPage) -or
    -not $newMacroButtons[0].IsEnabled) {
    throw 'Empty macro library is missing its visible, enabled new-macro command'
}
$hiddenMacroCreate = @(Get-LabeledCommand $macroPage '新建')
if ($hiddenMacroCreate.Count -ne 1 -or
    (Test-LayoutShown $hiddenMacroCreate[0] $macroPage)) {
    throw 'Empty macro library still exposes the populated-library create command'
}
$newMacroButtons[0].RaiseEvent(
    [Windows.RoutedEventArgs]::new([Windows.Controls.Primitives.ButtonBase]::ClickEvent))
$macroWorkspace = $macroPage.Children | Where-Object { $_ -is [Windows.Controls.Grid] } | Select-Object -First 1
$macroOverlay = $macroWorkspace.Children | Where-Object {
    $_ -is [Windows.Controls.Grid] -and $_.Visibility -eq [Windows.Visibility]::Visible -and
    -not [Object]::ReferenceEquals($_,$macroWorkspace.Children[0])
} | Select-Object -First 1
if (-not $macroOverlay -or $macroWorkspace.Children[0].IsHitTestVisible -or
    $macroEmptyStates[0].Text -ne '暂无事件' -or
    $macroEmptyStates[0].Visibility -ne [Windows.Visibility]::Visible) {
    throw "Creating a local macro did not open the empty, non-recording editor (overlay=$($null -ne $macroOverlay), overlayVisibility=$($macroOverlay.Visibility), splitHitTest=$($macroWorkspace.Children[0].IsHitTestVisible), emptyText=$($macroEmptyStates[0].Text), emptyVisibility=$($macroEmptyStates[0].Visibility), selected=$($slots.SelectedIndex))"
}
$macroToolbar = Get-AutomationControl $macroPage 'AtkMacroToolbar1'
$macroCopy = Get-AutomationControl $macroPage 'AtkMacroCopy1'
$macroClear = Get-AutomationControl $macroPage 'AtkMacroClear1'
$macroSave = Get-AutomationControl $macroPage 'AtkMacroSave1'
$macroToolbarItems = @($macroToolbar.Children)
if ($macroToolbarItems.Count -ne 5 -or
    $macroCopy.Visibility -ne [Windows.Visibility]::Collapsed -or
    $macroClear.Visibility -ne [Windows.Visibility]::Collapsed -or
    $macroSave.Background.Color.ToString() -ne '#FF262626') {
    throw 'Empty ATK macro slot has incorrect toolbar visibility or primary save styling'
}
Test-OfflineView $mouse $mouseSizes[0].Size 'AtkProfileWindow-macro-empty-editor'
Test-OfflineView $mouse $mouseSizes[1].Size 'AtkProfileWindow-macro-empty-editor-compact'
$closeMacro = @(Get-LabeledCommand $macroOverlay '关闭宏编辑' |
    Where-Object { Test-LayoutShown $_ $macroOverlay })
if ($closeMacro.Count -ne 1) { throw 'Macro editor must have one visible close command' }
$closeMacro[0].RaiseEvent(
    [Windows.RoutedEventArgs]::new([Windows.Controls.Primitives.ButtonBase]::ClickEvent))
if ($macroOverlay.Visibility -ne [Windows.Visibility]::Collapsed -or
    -not $macroWorkspace.Children[0].IsEnabled) {
    throw 'Closing the local macro editor did not restore the macro library'
}
Test-OfflineView $mouse $mouseSizes[0].Size 'AtkProfileWindow-macro-populated-library'
$macroList = Get-AutomationControl $macroPage 'AtkMacroLibrary'
if (-not (Test-LayoutShown $macroHeader $macroPage) -or
    $macroList.Margin.Left -ne 8 -or $macroList.Margin.Right -ne 8) {
    throw 'Populated ATK macro library has incorrect header or list insets'
}
$macroHost = [Windows.Window]::GetWindow($macroWorkspace)
$macroViewportHeight = if ($macroHost -and $macroHost.ActualHeight -gt 0) {
    $macroHost.ActualHeight
} else {
    $macroWorkspace.ActualHeight
}
$expectedPromptHeight = $macroViewportHeight * 0.6
if ([Math]::Abs($macroPrompt.ActualHeight - $expectedPromptHeight) -gt 1 -or
    [Math]::Abs($macroPrompt.ActualWidth - $macroPromptHost.ActualWidth * 0.5) -gt 1 -or
    $macroViewportHeight -le 0 -or $macroPromptHost.ActualWidth -le 0) {
    throw ("ATK macro prompt background does not match the official 50% by 60vh proportions: " +
        "actual={0}x{1}, expected={2}x{3}" -f
        $macroPrompt.ActualWidth,$macroPrompt.ActualHeight,
        ($macroPromptHost.ActualWidth * 0.5),$expectedPromptHeight)
}
$macroListVisuals = Get-VisualDescendants $macroPage
$macroLists = @($macroListVisuals | Where-Object {
    $_ -is [Windows.Controls.ListBox] -and (Test-LayoutShown $_ $macroPage)
})
if ($macroLists.Count -ne 1) { throw 'Populated macro library must expose one visible list' }
$macroLists[0].SelectedIndex = 0
if ($macroOverlay.Visibility -ne [Windows.Visibility]::Visible) {
    throw 'Selecting a macro did not reopen its editor'
}
$closeMacro[0].RaiseEvent(
    [Windows.RoutedEventArgs]::new([Windows.Controls.Primitives.ButtonBase]::ClickEvent))

$showReadProgress = $mouse.GetType().GetMethod('ShowReadProgress',$binding)
$showReadFailure = $mouse.GetType().GetMethod('ShowReadFailure',$binding)
$showMacroReadFailure = $mouse.GetType().GetMethod('ShowMacroReadFailure',$binding)
if (-not $showReadProgress -or -not $showReadFailure -or -not $showMacroReadFailure) {
    throw 'Missing local operation presentation routes'
}
$overlay = Get-WindowField $mouse '_operationOverlay'
$null = $showReadProgress.Invoke($mouse,[object[]]@('正在读取设备配置','离线界面检查'))
if ($overlay.Visibility -ne [Windows.Visibility]::Visible -or
    (Get-WindowField $mouse '_overlayProgress').Visibility -ne [Windows.Visibility]::Visible -or
    (Get-WindowField $mouse '_retryRead').Visibility -ne [Windows.Visibility]::Collapsed) {
    throw 'Read-progress presentation is missing its progress indicator or exposes retry too early'
}
Test-OfflineView $mouse $mouseSizes[0].Size 'AtkProfileWindow-read-progress'
$null = $showReadFailure.Invoke($mouse,[object[]]@('离线测试：设备连接已中断'))
if ((Get-WindowField $mouse '_overlayProgress').Visibility -ne [Windows.Visibility]::Collapsed -or
    (Get-WindowField $mouse '_retryRead').Visibility -ne [Windows.Visibility]::Visible -or
    (Get-WindowField $mouse '_returnToDraft').Visibility -ne [Windows.Visibility]::Visible) {
    throw 'Read-failure presentation is missing retry or return-to-draft'
}
Test-OfflineView $mouse $mouseSizes[0].Size 'AtkProfileWindow-read-failure'
$returnToDraft = Get-WindowField $mouse '_returnToDraft'
$returnToDraft.RaiseEvent(
    [Windows.RoutedEventArgs]::new([Windows.Controls.Primitives.ButtonBase]::ClickEvent))
if ($overlay.Visibility -ne [Windows.Visibility]::Collapsed -or -not $tabs.IsEnabled) {
    throw 'Returning from read failure did not restore local editing'
}
$null = $showMacroReadFailure.Invoke($mouse,[object[]]@('离线测试：宏快照读取超时'))
if ((Get-WindowField $mouse '_retryMacroRead').Visibility -ne [Windows.Visibility]::Visible -or
    (Get-WindowField $mouse '_returnToMacroPage').Visibility -ne [Windows.Visibility]::Visible) {
    throw 'Macro read failure is missing its own retry or return command'
}
Test-OfflineView $mouse $mouseSizes[0].Size 'AtkProfileWindow-macro-read-failure'
$returnToMacro = Get-WindowField $mouse '_returnToMacroPage'
$returnToMacro.RaiseEvent(
    [Windows.RoutedEventArgs]::new([Windows.Controls.Primitives.ButtonBase]::ClickEvent))
if ($overlay.Visibility -ne [Windows.Visibility]::Collapsed -or -not $tabs.IsEnabled -or
    $mouse.GetType().GetProperty('IsOperating',$binding).GetValue($mouse,$null)) {
    throw 'Local error-state checks left the editor blocked or started an operation'
}
Write-Host 'PASS visible macro empty-state command, editor close/reopen, read progress and independent failure/return states'

$initialTab.SetValue($mouse,4,$null)
$null = $selectTab.Invoke($mouse,@())
$parameterPage = $tabs.Items[4].Content.Content
$parameterWideSize = $mouseSizes[0].Size
Test-OfflineView $mouse $parameterWideSize 'AtkProfileWindow-parameters-wide'
$parameterGrid = $parameterPage.Children | Where-Object { $_ -is [Windows.Controls.Grid] } | Select-Object -First 1
if (-not $parameterGrid) { throw 'Parameter page is missing its responsive columns' }
$parameterRight = $parameterGrid.Children | Where-Object {
    $_ -is [Windows.Controls.StackPanel] -and [Windows.Controls.Grid]::GetColumn($_) -eq 1
} | Select-Object -First 1
if (-not $parameterRight) { throw 'Parameter page is missing the right-hand controls' }
$indicatorSurface = $parameterRight.Children | Where-Object {
    $_ -is [Windows.Controls.Border] -and $_.Child -is [Windows.Controls.StackPanel] -and
    $_.Child.Children.Count -gt 0 -and $_.Child.Children[0] -is [Windows.Controls.TextBlock] -and
    $_.Child.Children[0].Text -eq 'DPI 指示灯'
} | Select-Object -First 1
if (-not $indicatorSurface) { throw 'DPI indicator panel is missing' }
$indicatorPanel = $indicatorSurface.Child
$indicatorGroups = @($indicatorPanel.Children | Where-Object {
    $_ -is [Windows.Controls.StackPanel] -and $_.Children.Count -gt 1 -and
    $_.Children[0] -is [Windows.Controls.TextBlock]
})
$modeGroup = $indicatorGroups | Where-Object { $_.Children[0].Text -eq '灯光模式' } | Select-Object -First 1
$brightnessGroup = $indicatorGroups | Where-Object { $_.Children[0].Text -eq '亮度' } | Select-Object -First 1
$speedGroup = $indicatorGroups | Where-Object { $_.Children[0].Text -eq '速度' } | Select-Object -First 1
if (-not $modeGroup -or -not $brightnessGroup -or -not $speedGroup) {
    throw 'DPI indicator mode, brightness or speed controls are missing'
}
$parameterCompactSize = $mouseSizes[1].Size
Test-OfflineView $mouse $parameterCompactSize 'AtkProfileWindow-parameters-compact'
if ([Windows.Controls.Grid]::GetColumn($parameterRight) -ne 0 -or
    [Windows.Controls.Grid]::GetRow($parameterRight) -ne 1) {
    throw 'Parameter page did not stack the right-hand controls below the general settings when narrow'
}
$modeControl = $modeGroup.Children[1]
$modePreserve = $modeControl.Children[0]
$modeBar = $modeControl.Children[1]
$modeButtons = @($modeBar.Children | Where-Object { $_ -is [Windows.Controls.Button] })
$brightnessControl = $brightnessGroup.Children[1]
$speedControl = $speedGroup.Children[1]
if ($modeButtons.Count -ne 3 -or $modePreserve.IsChecked -ne $true -or
    $modeBar.IsEnabled -or $brightnessControl.IsEnabled -or $speedControl.IsEnabled) {
    throw 'Unconfigured DPI indicator should preserve its value and disable dependent controls'
}
$modeButtons[0].RaiseEvent(
    [Windows.RoutedEventArgs]::new([Windows.Controls.Primitives.ButtonBase]::ClickEvent))
if ($modePreserve.IsChecked -ne $false -or $brightnessControl.IsEnabled -or $speedControl.IsEnabled) {
    throw 'DPI indicator off mode did not disable brightness and speed'
}
$modeButtons[1].RaiseEvent(
    [Windows.RoutedEventArgs]::new([Windows.Controls.Primitives.ButtonBase]::ClickEvent))
if (-not $brightnessControl.IsEnabled -or $speedControl.IsEnabled) {
    throw 'DPI indicator steady mode did not enable only brightness'
}
$modeButtons[2].RaiseEvent(
    [Windows.RoutedEventArgs]::new([Windows.Controls.Primitives.ButtonBase]::ClickEvent))
if ($brightnessControl.IsEnabled -or -not $speedControl.IsEnabled) {
    throw 'DPI indicator breathing mode did not enable only speed'
}
$modePreserve.IsChecked = $true
if ($modeBar.IsEnabled -or $brightnessControl.IsEnabled -or $speedControl.IsEnabled) {
    throw 'Preserving the DPI indicator did not disable mode, brightness and speed controls'
}
$parameterWideSize = [Windows.Size]::new(960,620)
$parameterCompactSize = [Windows.Size]::new(700,620)
Test-OfflineView $mouse $parameterWideSize 'AtkProfileWindow-parameters-wide'
if ($parameterGrid.ColumnDefinitions[1].Width.Value -ne 1 -or
    $parameterGrid.RowDefinitions.Count -ne 0) {
    throw 'Wide parameter page did not retain its two-column layout'
}
Test-OfflineView $mouse $parameterCompactSize 'AtkProfileWindow-parameters-compact'
if ($parameterGrid.ColumnDefinitions[1].Width.Value -ne 0 -or
    $parameterGrid.RowDefinitions.Count -ne 2) {
    throw 'Compact parameter page did not stack its columns'
}

$initialTab.SetValue($mouse,5,$null)
$null = $selectTab.Invoke($mouse,@())
$boardPage = $tabs.Items[5].Content.Content
$boardWideSize = [Windows.Size]::new(960,620)
$boardCompactSize = [Windows.Size]::new(700,620)
$boardNarrowSize = [Windows.Size]::new(520,620)
Test-OfflineView $mouse $boardWideSize 'AtkProfileWindow-board-profiles-wide'
$boardColumns = $boardPage.Children | Where-Object { $_ -is [Windows.Controls.Grid] } | Select-Object -First 1
$boardVisuals = Get-VisualDescendants $boardPage
$boardChoices = $boardVisuals | Where-Object {
    $_ -is [Windows.Controls.Primitives.UniformGrid]
} | Select-Object -First 1
if (-not $boardColumns -or -not $boardChoices -or $boardChoices.Children.Count -ne 4 -or
    $boardColumns.ColumnDefinitions[1].Width.Value -ne 1 -or $boardChoices.Columns -ne 2) {
    throw 'Wide board-profile page did not show its two-column selector layout'
}
$boardButtons = @($boardChoices.Children | Where-Object { $_ -is [Windows.Controls.Button] })
if ($boardButtons.Count -ne 4) { throw 'Board-profile selector does not expose four local targets' }
$boardSelector = Get-WindowField $mouse '_selectBoardProfile'
$boardState = Get-WindowField $mouse '_boardProfileState'
$accentField = $mouse.GetType().GetField('AccentBrush',$staticBinding)
if (-not $accentField) { throw 'Missing shared selected-state brush' }
$accentBrush = $accentField.GetValue($null)
if ($null -ne $mouse.GetType().GetProperty('LoadedBoardProfileIndex',$binding).GetValue($mouse,$null)) {
    throw 'Offline profile unexpectedly has a loaded board slot'
}
for ($index = 0; $index -lt 4; $index++) {
    $null = $boardSelector.Invoke([int]$index)
    if ($boardState.Text -ne '当前板载档案  ·  未载入' -or
        -not [Object]::ReferenceEquals($boardButtons[$index].BorderBrush,$accentBrush)) {
        throw "Selecting local board-profile target $index did not show the un-loaded selected state"
    }
    for ($other = 0; $other -lt 4; $other++) {
        $state = $boardButtons[$other].Tag
        if ($state -isnot [Windows.Controls.TextBlock] -or $state.Text -ne '尚未载入') {
            throw "Board-profile target $other incorrectly claims a loaded device state"
        }
        if ($other -ne $index -and [Object]::ReferenceEquals($boardButtons[$other].BorderBrush,$accentBrush)) {
            throw "Selecting board-profile target $index left target $other highlighted"
        }
    }
}
$localName = Get-WindowField $mouse '_localProfileName'
$localDetail = Get-WindowField $mouse '_localProfileDetail'
if ($localName.Text -ne '当前草稿' -or $localDetail.Text -ne '尚未保存到文件') {
    throw 'Board-profile page did not distinguish the local draft from a saved file'
}
Test-OfflineView $mouse $boardCompactSize 'AtkProfileWindow-board-profiles-compact'
if ($boardColumns.ColumnDefinitions[1].Width.Value -ne 0 -or $boardChoices.Columns -ne 2) {
    throw 'Compact board-profile page did not stack local and device configuration sections'
}
Test-OfflineView $mouse $boardNarrowSize 'AtkProfileWindow-board-profiles-narrow'
if ($boardChoices.Columns -ne 1) {
    throw 'Narrow board-profile page did not stack its four slot targets into one column'
}

$initialTab.SetValue($mouse,6,$null)
$null = $selectTab.Invoke($mouse,@())
$otherPage = $tabs.Items[6].Content.Content
$otherWideSize = [Windows.Size]::new(1120,700)
$otherCompactSize = [Windows.Size]::new(700,620)
Test-OfflineView $mouse $otherWideSize 'AtkProfileWindow-other-wide'
$otherColumns = $otherPage.Children | Where-Object { $_ -is [Windows.Controls.Grid] } | Select-Object -First 1
if (-not $otherColumns -or $otherColumns.ColumnDefinitions[1].Width.Value -ne 120 -or
    $otherColumns.RowDefinitions.Count -ne 0) {
    throw 'Wide other-settings page did not retain its three-column composition'
}
$otherConnection = Get-WindowField $mouse '_otherConnection'
$otherBattery = Get-WindowField $mouse '_otherBattery'
$otherCharge = Get-WindowField $mouse '_otherCharge'
$otherPower = Get-WindowField $mouse '_otherPower'
if ($otherConnection.Text -ne '未连接' -or
    $otherBattery.Visibility -ne [Windows.Visibility]::Collapsed -or
    $otherCharge.Visibility -ne [Windows.Visibility]::Collapsed -or
    $otherPower.Visibility -ne [Windows.Visibility]::Collapsed) {
    throw 'Unavailable wireless battery or charging state was not omitted from the other-settings page'
}
$setDeviceStatus = $mouse.GetType().GetMethod('SetDeviceStatus',$binding)
if (-not $setDeviceStatus) { throw 'Missing local device-status display route' }
$null = $setDeviceStatus.Invoke($mouse,[object[]]@('离线测试连接','离线测试电量','离线测试充电'))
if ($otherConnection.Text -ne '离线测试连接' -or $otherBattery.Text -ne '离线测试电量' -or
    $otherCharge.Text -ne '离线测试充电' -or
    $otherBattery.Visibility -ne [Windows.Visibility]::Visible -or
    $otherCharge.Visibility -ne [Windows.Visibility]::Visible -or
    $otherPower.Visibility -ne [Windows.Visibility]::Visible) {
    throw 'Other-settings page did not display available battery and charging observations'
}
$null = $setDeviceStatus.Invoke($mouse,[object[]]@('离线测试连接',$null,$null))
if ($otherBattery.Visibility -ne [Windows.Visibility]::Collapsed -or
    $otherCharge.Visibility -ne [Windows.Visibility]::Collapsed -or
    $otherPower.Visibility -ne [Windows.Visibility]::Collapsed) {
    throw 'Other-settings page did not hide unavailable battery and charging observations'
}
$appearanceButtons = Get-WindowField $mouse '_appearanceButtons'
if ($appearanceButtons.Count -ne 2 -or $appearanceButtons[0].Tag -ne 'white' -or
    $appearanceButtons[1].Tag -ne 'black') {
    throw 'Other-settings page is missing its two mouse appearance choices'
}
foreach ($appearanceButton in $appearanceButtons) {
    $appearanceButton.RaiseEvent(
        [Windows.RoutedEventArgs]::new([Windows.Controls.Primitives.ButtonBase]::ClickEvent))
    $otherMouse = Get-WindowField $mouse '_otherMouse'
    if (-not $otherMouse.Source) { throw 'Mouse appearance selection produced an empty preview' }
}
$null = $mouse.GetType().GetMethod('SetMouseAppearance',$binding).Invoke($mouse,@('white'))
Test-OfflineView $mouse $otherCompactSize 'AtkProfileWindow-other-compact'
if ($otherColumns.ColumnDefinitions[1].Width.Value -ne 0 -or
    $otherColumns.RowDefinitions.Count -ne 2) {
    throw 'Compact other-settings page did not stack its preview and options'
}
$populated = New-OfflineWindow 'AtkProfileWindow' @($null,$null)
$populatedProfile = [PulseDrive.Core.Profiles.AtkMouseProfile]::new()
$populatedProfile.Count = 4
$populatedProfile.Current = 2
$populatedProfile.Rate = 1000
foreach ($index in 0..3) {
    $value = [int](800 * [Math]::Pow(2,$index))
    $populatedProfile.X[$index] = $value
    $populatedProfile.Y[$index] = $value
    $populatedProfile.Colors[$index] = @(0xF24E4E,0x68B55E,0x4B8FDE,0xD6A843)[$index]
}
$populatedProfile.Y[2] = 4800
$contrastColor = $populated.GetType().GetMethod('DpiTrackColor',$staticBinding)
if ($contrastColor.Invoke($null,@(0xFFFFFF)).R -gt 181 -or $contrastColor.Invoke($null,@(0)).R -ne 0) {
    throw 'Darkening a white track on a light card lost the original black track'
}
$macroEvents = [System.Collections.Generic.List[PulseDrive.Core.Profiles.AtkMouseStep]]::new()
foreach ($down in @($true,$false)) {
    $step = [PulseDrive.Core.Profiles.AtkMouseStep]::new()
    $step.Key = 4
    $step.Down = $down
    $step.Delay = 50
    $macroEvents.Add($step)
}
$populatedProfile.Macros[0] = $macroEvents
$populatedProfile.Validate()
$resetPopulated = $populated.GetType().GetMethod('Reset',$binding)
$null = $resetPopulated.Invoke($populated,[object[]]@($populatedProfile))
$populated.GetType().GetMethod('SelectPage',$binding).Invoke($populated,[object[]]@([int]0)) | Out-Null
$populatedWide = [Windows.Size]::new(1080,760)
$populatedCompact = [Windows.Size]::new(700,680)
foreach ($size in @(
    @{ Name = 'wide'; Size = $populatedWide },
    @{ Name = 'compact'; Size = $populatedCompact })) {
    Test-OfflineView $populated $size.Size ("AtkProfileWindow-dpi-populated-{0}" -f $size.Name)
    Test-AtkDpiLayout $populated ("AtkProfileWindow-DPI-populated-{0}" -f $size.Name)
}
$dpiCards = @(Get-WindowField $populated '_dpiCards')
if (@($dpiCards | Where-Object { $_.Visibility -eq [Windows.Visibility]::Visible }).Count -ne 4) {
    throw 'Populated DPI page did not show exactly four stages'
}
$populatedTabs = Get-WindowField $populated '_tabs'
$dpiPage = $populatedTabs.Items[0].Content.Content
$addDpi = Get-WindowField $populated '_dpiAddButton'
$addLabel = @(Get-LabeledCommand $dpiPage '添加 DPI')
if ($addLabel.Count -ne 1 -or -not [Object]::ReferenceEquals($addLabel[0],$addDpi) -or
    -not $addDpi.IsEnabled -or $addDpi.Content -isnot [Windows.Controls.Panel] -or
    @($addDpi.Content.Children | Where-Object {
        $_ -is [Windows.Controls.TextBlock] -and $_.Text -eq '添加 DPI'
    }).Count -ne 1) {
    throw 'DPI creation command is missing its official icon-and-text label'
}
foreach ($index in 4..7) {
    $addDpi.RaiseEvent(
        [Windows.RoutedEventArgs]::new([Windows.Controls.Primitives.ButtonBase]::ClickEvent))
}
if ($addDpi.IsEnabled -or
    @($dpiCards | Where-Object { $_.Visibility -eq [Windows.Visibility]::Visible }).Count -ne 8) {
    throw 'DPI creation did not stop at eight stages'
}
$null = $populated.GetType().GetMethod('Capture',$binding).Invoke($populated,@())
if ((Get-WindowField $populated '_profile').Count -ne 8) {
    throw 'Local DPI stage changes did not survive draft capture'
}
Test-OfflineView $populated $populatedWide 'AtkProfileWindow-dpi-eight-stages'
Test-AtkDpiLayout $populated 'AtkProfileWindow-DPI-eight-stages'
$populatedProfile.Count = 1
$populatedProfile.Current = 1
$null = $resetPopulated.Invoke($populated,[object[]]@($populatedProfile))
$populated.GetType().GetMethod('SelectPage',$binding).Invoke($populated,[object[]]@([int]0)) | Out-Null
Test-OfflineView $populated $populatedWide 'AtkProfileWindow-dpi-single-stage'
Test-AtkDpiLayout $populated 'AtkProfileWindow-DPI-single-stage'
$dpiCards = @(Get-WindowField $populated '_dpiCards')
if (@($dpiCards | Where-Object { $_.Visibility -eq [Windows.Visibility]::Visible }).Count -ne 1 -or
    $dpiCards[0].ActualWidth -lt 600) {
    throw 'Single-stage DPI layout did not use the available width'
}
$populated.GetType().GetMethod('SelectPage',$binding).Invoke($populated,[object[]]@([int]2)) | Out-Null
Test-OfflineView $populated $populatedWide 'AtkProfileWindow-macro-two-events-library'
$macroPage = $populatedTabs.Items[2].Content.Content
$visibleMacroList = @(Get-VisualDescendants $macroPage | Where-Object {
    $_ -is [Windows.Controls.ListBox] -and (Test-LayoutShown $_ $macroPage)
})
if ($visibleMacroList.Count -ne 1) { throw 'Synthetic populated macro library is missing its list' }
$visibleMacroList[0].SelectedIndex = 0
Test-OfflineView $populated $populatedWide 'AtkProfileWindow-macro-two-events-editor'
Test-MacroSegment $macroPage 1 0
Test-MacroSegment $macroPage 2 1
Test-OfflineView $populated $populatedCompact 'AtkProfileWindow-macro-two-events-editor-compact'
foreach ($index in @(1,0)) {
    $bar = Get-AutomationControl $macroPage 'AtkMacroEventState1_1'
    $bar.Children[$index].RaiseEvent([Windows.RoutedEventArgs]::new([Windows.Controls.Button]::ClickEvent))
    $populated.Content.UpdateLayout()
    Test-MacroSegment $macroPage 1 $index
    Test-MacroSegment $macroPage 2 1
}
Invoke-LocalUiCommand $macroPage 'AtkMacroSave1'
Invoke-LocalUiCommand $macroPage 'AtkMacroCopy1'
$copiedEvents = Get-AutomationControl $macroPage 'AtkMacroEvents2'
if ($copiedEvents.Items.Count -ne 2 -or
    (Get-AutomationControl $macroPage 'AtkMacroEditor2').Visibility -ne [Windows.Visibility]::Visible) {
    throw 'Macro copy did not populate and open the first empty slot'
}
Invoke-LocalUiCommand $macroPage 'AtkMacroSave2'
$copiedEvents.SelectedIndex = 0
(Get-AutomationControl $macroPage 'AtkMacroDelay2').Text = '99'
Invoke-LocalUiCommand $macroPage 'AtkMacroEditEvent2'
Invoke-LocalUiCommand $macroPage 'AtkMacroSave2'
$macroProfile = Get-WindowField $populated '_profile'
if ($macroProfile.Macros[0][0].Delay -ne 50 -or $macroProfile.Macros[1][0].Delay -ne 99 -or
    [Object]::ReferenceEquals($macroProfile.Macros[0][0],$macroProfile.Macros[1][0])) {
    throw 'Editing a copied macro mutated its source or did not save the local slot'
}
$copiedEvents.SelectedIndex = 1
Invoke-LocalUiCommand $macroPage 'AtkMacroRemoveEvent2'
Invoke-LocalUiCommand $macroPage 'AtkMacroSave2'
Invoke-LocalUiCommand $macroPage 'AtkMacroCopy2'
if ($macroProfile.Macros[1].Count -ne 2 -or $null -ne $macroProfile.Macros[2]) {
    throw 'Unpaired macro actions were saved or copied into a new slot'
}
Invoke-LocalUiCommand $macroPage 'AtkMacroReset2'
if ($copiedEvents.Items.Count -ne 2) { throw 'Macro reset did not restore the saved pair' }
Invoke-LocalUiCommand $macroPage 'AtkMacroClear2'
if ($copiedEvents.Items.Count -ne 0 -or
    (Get-AutomationControl $macroPage 'AtkMacroReplace2').IsChecked -ne $true -or
    $macroProfile.Macros[1].Count -ne 2) {
    throw 'Clearing macro events lost explicit replacement semantics or modified the saved draft early'
}
Invoke-LocalUiCommand $macroPage 'AtkMacroReset2'
if ($copiedEvents.Items.Count -ne 2) { throw 'Reset after clearing lost the last saved actions' }
Invoke-LocalUiCommand $macroPage 'AtkMacroClear2'
Invoke-LocalUiCommand $macroPage 'AtkMacroSave2'
if ($null -eq $macroProfile.Macros[1] -or $macroProfile.Macros[1].Count -ne 0) {
    throw 'Saving an explicitly cleared macro converted it to preserve-original'
}
Invoke-LocalUiCommand $macroPage 'AtkMacroClose2'
$visibleMacroList[0].SelectedIndex = 0
Invoke-LocalUiCommand $macroPage 'AtkMacroClear1'
Invoke-LocalUiCommand $macroPage 'AtkMacroClose1'
$visibleMacroList[0].SelectedIndex = 0
if ((Get-AutomationControl $macroPage 'AtkMacroEvents1').Items.Count -ne 0 -or
    $macroProfile.Macros[0].Count -ne 2) {
    throw 'Closing and reopening macro editor discarded its unsaved local draft'
}
Invoke-LocalUiCommand $macroPage 'AtkMacroReset1'
if ((Get-AutomationControl $macroPage 'AtkMacroEvents1').Items.Count -ne 2) {
    throw 'Macro reset did not restore its saved source after reopening'
}
Test-OfflineView $populated $populatedWide 'AtkProfileWindow-macro-toolbar-saved'
$validateMacro = $populated.GetType().GetMethod('ValidateMacroSteps',$staticBinding)
if (-not $validateMacro) { throw 'Missing local macro toolbar validation route' }
$emptySteps = [System.Collections.Generic.List[PulseDrive.Core.Profiles.AtkMouseStep]]::new()
$validateEmptyArguments = [object[]]::new(1)
$validateEmptyArguments[0] = $emptySteps
$null = $validateMacro.Invoke($null,$validateEmptyArguments)
$tooManySteps = [System.Collections.Generic.List[PulseDrive.Core.Profiles.AtkMouseStep]]::new()
foreach ($index in 0..69) {
    $step = [PulseDrive.Core.Profiles.AtkMouseStep]::new()
    $step.Key = 4
    $step.Down = $index % 2 -eq 0
    $step.Delay = 50
    $tooManySteps.Add($step)
}
$rejected = $false
try {
    $validateTooManyArguments = [object[]]::new(1)
    $validateTooManyArguments[0] = $tooManySteps
    $null = $validateMacro.Invoke($null,$validateTooManyArguments)
}
catch { $rejected = $true }
if (-not $rejected) { throw 'Macro toolbar accepted more than 69 actions' }
$allSlotsProfile = [PulseDrive.Core.Profiles.AtkMouseProfile]::new()
foreach ($slotIndex in 0..6) {
    $slotSteps = [System.Collections.Generic.List[PulseDrive.Core.Profiles.AtkMouseStep]]::new()
    foreach ($down in @($true,$false)) {
        $step = [PulseDrive.Core.Profiles.AtkMouseStep]::new()
        $step.Key = 4
        $step.Down = $down
        $step.Delay = 50
        $slotSteps.Add($step)
    }
    $allSlotsProfile.Macros[$slotIndex] = $slotSteps
}
$null = $resetPopulated.Invoke($populated,[object[]]@($allSlotsProfile))
$null = $populated.GetType().GetMethod('SelectPage',$binding).Invoke($populated,[object[]]@([int]2))
Test-OfflineView $populated $populatedWide 'AtkProfileWindow-macro-seven-slots'
$fullMacroPage = (Get-WindowField $populated '_tabs').Items[2].Content.Content
$fullMacroList = @(Get-VisualDescendants $fullMacroPage | Where-Object {
    $_ -is [Windows.Controls.ListBox] -and (Test-LayoutShown $_ $fullMacroPage)
})
$fullMacroList[0].SelectedIndex = 0
Invoke-LocalUiCommand $fullMacroPage 'AtkMacroCopy1'
if ((Get-WindowField $populated '_status').Text -ne '没有可用的空宏槽。' -or
    @($allSlotsProfile.Macros | Where-Object { $_.Count -ne 2 }).Count -ne 0) {
    throw 'Copy with seven populated slots failed to reject without modifying a slot'
}
if ($populated.GetType().GetProperty('IsOperating',$binding).GetValue($populated,$null)) {
    throw 'Populated UI checks unexpectedly started a device operation'
}
Write-Host 'PASS populated DPI, eight-stage boundary, single-stage layout and synthetic macro event rows without device access'
Write-Host 'PASS local macro toolbar copy isolation, validation, clear/save/reset, close/reopen and seven-slot boundaries'
$populatedProfile.Count = 4
$populatedProfile.Current = 2
$null = $resetPopulated.Invoke($populated,[object[]]@($populatedProfile))
$refreshCount = (Get-WindowField $populated '_themeRefresh').Count
$null = $resetPopulated.Invoke($populated,[object[]]@($populatedProfile))
if ((Get-WindowField $populated '_themeRefresh').Count -ne $refreshCount) {
    throw 'Rebuilding ATK pages retained obsolete theme-refresh callbacks'
}
$refreshPopulated = $populated.GetType().GetMethod('RefreshAppearance',$binding)
$null = $themeMode.Invoke($null,[object[]]@('dark',$false))
$null = $refreshPopulated.Invoke($populated,@())
foreach ($pageIndex in 0..6) {
    $null = $populated.GetType().GetMethod('SelectPage',$binding).Invoke(
        $populated,[object[]]@([int]$pageIndex))
    Test-OfflineView $populated $populatedWide ("AtkProfileWindow-dark-page-{0:00}" -f $pageIndex)
    if ($pageIndex -eq 0) {
        Test-AtkDpiLayout $populated 'AtkProfileWindow-dark-DPI'
        if ($contrastColor.Invoke($null,@(0)).R -lt 105 -or $contrastColor.Invoke($null,@(0xFFFFFF)).R -ne 255) {
            throw 'Dark appearance did not preserve light tracks and lift black tracks'
        }
        $currentCard = Get-AutomationControl $populated.Content 'AtkDpiCard2'
        if ($currentCard.BorderBrush.Color.ToString() -ne '#D9FFFFFF') {
            throw 'Dark DPI current stage did not retain the official 85-percent white border'
        }
    }
}
$null = $populated.GetType().GetMethod('SelectPage',$binding).Invoke($populated,[object[]]@([int]2))
$darkMacroPage = (Get-WindowField $populated '_tabs').Items[2].Content.Content
(Get-AutomationControl $darkMacroPage 'AtkMacroLibrary').SelectedIndex = 0
Test-OfflineView $populated $populatedWide 'AtkProfileWindow-dark-macro-editor'
$darkSave = Get-AutomationControl $darkMacroPage 'AtkMacroSave1'
if ($darkSave.Background.Color.ToString() -ne '#FFFFFFFF' -or
    $darkSave.Foreground.Color.ToString() -ne '#FF000000') {
    throw 'Dark macro save command did not invert its primary surface and text'
}
$null = $setThemeColor.Invoke($null,[object[]]@('dark','#387AC8',$false))
$null = $refreshPopulated.Invoke($populated,@())
$null = $populated.GetType().GetMethod('SelectPage',$binding).Invoke($populated,[object[]]@([int]0))
Test-OfflineView $populated $populatedWide 'AtkProfileWindow-custom-base-DPI'
Test-AtkDpiLayout $populated 'AtkProfileWindow-custom-base-DPI'
if ((Get-AutomationControl $populated.Content 'AtkDpiCard2').BorderBrush.Color.ToString() -ne '#D9387AC8') {
    throw 'Custom base color did not propagate to the current DPI border'
}
$null = $setThemeColor.Invoke($null,[object[]]@('dark',$null,$false))
$null = $themeMode.Invoke($null,[object[]]@('light',$false))
$null = $refreshPopulated.Invoke($populated,@())
Write-Host 'PASS all seven dark mouse pages, macro save contrast, live custom base and stable refresh callback lifetime'
$service = [PulseDrive.Core.Devices.Atk.DragonflyR1SeConfigurationService]::new(
    [PulseDrive.Windows.WindowsHidTransport]::new(),$root)
$null = New-OfflineWindow 'AtkMouseRecoveryWindow' @($service,$null)
$f87MusicService = [PulseDrive.Core.Devices.Aula.F87BoardService]::new(
    [PulseDrive.Windows.WindowsHidTransport]::new(),$root)
$music = New-OfflineWindow 'F87MusicWindow' @($f87MusicService,$null)
$musicToolbar = Get-AutomationControl $music.Content 'F87MusicToolbar'
$musicButton = Get-AutomationControl $music.Content 'F87MusicRunButton'
$musicWorkspaceScroll = Get-AutomationControl $music.Content 'F87MusicWorkspaceScroll'
$musicWorkspace = Get-AutomationControl $music.Content 'F87MusicWorkspace'
$musicParameters = Get-AutomationControl $music.Content 'F87MusicParameters'
$musicMonitor = Get-AutomationControl $music.Content 'F87MusicMonitor'
if ($music.Content.RowDefinitions[0].Height.Value -ne 52 -or
    $musicWorkspace.ColumnDefinitions[1].Width.Value -ne 300 -or
    $musicButton.Content -ne '开启' -or
    [Windows.Automation.AutomationProperties]::GetName($musicButton) -ne '开启或停止音乐律动') {
    throw 'F87 music page lost its official-height toolbar, 300px parameter rail or safe idle action'
}
foreach ($id in @('F87MusicEffect','F87MusicColor','F87MusicGain','F87MusicSmoothing',
    'F87MusicPeakLevel','F87MusicSpectrum','F87MusicSpectrumViewport','F87MusicMonitorStatus',
    'F87MusicCanvasState','F87MusicCanvasIcon','F87MusicCanvasTitle','F87MusicCanvasHint','F87MusicStatus')) {
    $null = Get-AutomationControl $music.Content $id
}
$musicCanvasState = Get-AutomationControl $music.Content 'F87MusicCanvasState'
$musicCanvasTitle = Get-AutomationControl $music.Content 'F87MusicCanvasTitle'
$musicCanvasHint = Get-AutomationControl $music.Content 'F87MusicCanvasHint'
if ($musicCanvasState.Visibility -ne [Windows.Visibility]::Visible -or
    $musicCanvasTitle.Text -ne '实时频谱待命' -or
    $musicCanvasHint.Text -ne '音频监视：未启动' -or
    (Get-WindowField $music '_spectrumPanel').Visibility -ne [Windows.Visibility]::Collapsed) {
    throw 'F87 music idle canvas does not show the actual stopped state'
}
Test-ContainedLayout $musicCanvasState $musicMonitor 'F87 music canvas state'
Test-OfflineView $music ([Windows.Size]::new(760,620)) 'F87MusicWindow-idle-light'
$null = $themeMode.Invoke($null,[object[]]@('dark',$false))
$applyWindowTheme = $driverThemeType.GetMethod(
    'Apply',$staticBinding,$null,[type[]]@([Windows.Window],[bool]),$null)
if (-not $applyWindowTheme) { throw 'Missing window appearance application route' }
$null = $applyWindowTheme.Invoke($null,[object[]]@($music,$false))
Test-OfflineView $music ([Windows.Size]::new(760,620)) 'F87MusicWindow-idle-dark'
if ($musicCanvasState.Visibility -ne [Windows.Visibility]::Visible) {
    throw 'F87 music idle state disappeared in dark appearance'
}
$null = $themeMode.Invoke($null,[object[]]@('light',$false))
$null = $applyWindowTheme.Invoke($null,[object[]]@($music,$false))
$setCanvasState = $music.GetType().GetMethod('SetMonitorCanvasState',$binding)
$null = $setCanvasState.Invoke($music,[object[]]@(
    '实时频谱不可用','当前仅显示系统输出峰值',$false))
Test-OfflineView $music ([Windows.Size]::new(760,620)) 'F87MusicWindow-spectrum-unavailable'
if ($musicCanvasTitle.Text -ne '实时频谱不可用' -or
    $musicCanvasHint.Text -ne '当前仅显示系统输出峰值' -or
    $musicCanvasState.Visibility -ne [Windows.Visibility]::Visible) {
    throw 'F87 music fallback canvas does not communicate the available peak-only state'
}
$null = $setCanvasState.Invoke($music,[object[]]@(
    '实时频谱待命','音频监视：未启动',$false))
Test-OfflineView $music ([Windows.Size]::new(620,500)) 'F87MusicWindow-idle-compact'
foreach ($index in 0..22) {
    $bandId = 'F87MusicBand' + $index.ToString('00')
    $band = Get-AutomationControl $music.Content $bandId
    if ($band.Orientation -ne [Windows.Controls.Orientation]::Vertical -or
        [Windows.Automation.AutomationProperties]::GetName($band) -notlike '* Hz') {
        throw "F87 music spectrum lost its stable accessible band $bandId"
    }
}
Test-ContainedLayout $musicToolbar $music.Content 'F87 music toolbar'
Test-ContainedLayout $musicWorkspaceScroll $music.Content 'F87 music workspace viewport'
$spectrum = Get-WindowField $music '_spectrumPanel'
$bands = Get-WindowField $music '_bands'
$level = Get-WindowField $music '_level'
$null = $setCanvasState.Invoke($music,[object[]]@('', '', $true))
if ($musicCanvasState.Visibility -ne [Windows.Visibility]::Collapsed -or
    $spectrum.Visibility -ne [Windows.Visibility]::Visible) {
    throw 'F87 music live spectrum did not replace its idle canvas'
}
$spectrumPixels = @{}
foreach ($percent in @(0,25,50,100)) {
    foreach ($band in $bands) { $band.Value = $percent }
    $level.Value = $level.Maximum * $percent / 100
    Test-OfflineView $music ([Windows.Size]::new(760,620)) ("F87MusicWindow-spectrum-{0}" -f $percent)
    if ([Math]::Abs($musicWorkspace.ActualWidth -
            ($musicMonitor.ActualWidth + $musicParameters.ActualWidth)) -gt 2 -or
        [Math]::Abs($musicParameters.ActualWidth - 300) -gt 1) {
        throw "Wide F87 music layout lost its fixed 300px right parameter rail at $percent percent"
    }
    $monitorOrigin = $musicMonitor.TranslatePoint([Windows.Point]::new(0,0),$musicWorkspace)
    $parametersOrigin = $musicParameters.TranslatePoint([Windows.Point]::new(0,0),$musicWorkspace)
    if ($monitorOrigin.X -ge $parametersOrigin.X) {
        throw "Wide F87 music monitor moved to the right of its parameters at $percent percent"
    }
    $spectrumViewport = Get-AutomationControl $music.Content 'F87MusicSpectrumViewport'
    Test-ContainedLayout $spectrum $spectrumViewport "Wide F87 spectrum at $percent percent"
    foreach ($band in $bands) {
        $indicator = $band.Template.FindName('PART_Indicator',$band)
        $track = $band.Template.FindName('PART_Track',$band)
        if (-not $indicator -or -not $track -or
            [Math]::Abs($indicator.ActualWidth - 231 * $percent / 100) -gt 1 -or
            [Math]::Abs($indicator.ActualHeight - 11) -gt 1 -or
            $indicator.Children[0].Height -ne 11 -or $indicator.Children[0].Width -ne 231 -or
            [Math]::Abs($band.ActualWidth - 11) -gt 1 -or
            [Math]::Abs($band.ActualHeight - 231) -gt 1) {
            $width = if ($indicator) { $indicator.ActualWidth } else { -1 }
            $height = if ($indicator) { $indicator.ActualHeight } else { -1 }
            $child = if ($indicator -and $indicator.Children.Count) { $indicator.Children[0] } else { $null }
            $fillHeight = if ($child) { $child.Height } else { -1 }
            $fillWidth = if ($child) { $child.Width } else { -1 }
            throw "Official audio bar geometry mismatch at $percent percent: indicator=$width x $height, fill=$fillWidth x $fillHeight"
        }
    }
    $indicator = $level.Template.FindName('PART_Indicator',$level)
    $track = $level.Template.FindName('PART_Track',$level)
    if (-not $indicator -or -not $track -or
        [Math]::Abs($indicator.ActualWidth - $track.ActualWidth * $percent / 100) -gt 1) {
        throw "Audio peak meter lost its range-driven fill at $percent percent"
    }
    $bitmap = [Windows.Media.Imaging.RenderTargetBitmap]::new(
        11,231,96,96,[Windows.Media.PixelFormats]::Pbgra32)
    $bitmap.Render($bands[0])
    $pixels = [byte[]]::new(11 * 231 * 4)
    $bitmap.CopyPixels($pixels,44,0)
    $spectrumPixels[$percent] = $pixels
}
foreach ($percent in @(0,25,50,100)) {
    $pixels = $spectrumPixels[$percent]
    $boundary = 231 * (1 - $percent / 100)
    foreach ($y in 4..226) {
        $offset = $y * 44 + 5 * 4
        if ($y -lt $boundary - 2) {
            if ($pixels[$offset + 3] -ne 0) {
                throw "Audio bar has visible pixels above its $percent percent level at row $y"
            }
        }
        elseif ($y -gt $boundary + 2) {
            if ($pixels[$offset + 3] -eq 0) { throw "Audio bar is blank at $percent percent, row $y" }
            foreach ($channel in 0..3) {
                if ([Math]::Abs([int]$pixels[$offset + $channel] -
                        [int]$spectrumPixels[100][$offset + $channel]) -gt 2) {
                    throw "Audio bar stretched its official gradient at $percent percent, row $y"
                }
            }
        }
    }
}
Test-OfflineView $music ([Windows.Size]::new(620,500)) 'F87MusicWindow-spectrum-compact'
$stackedMonitorOrigin = $musicMonitor.TranslatePoint([Windows.Point]::new(0,0),$musicWorkspace)
$stackedParametersOrigin = $musicParameters.TranslatePoint([Windows.Point]::new(0,0),$musicWorkspace)
if ([Math]::Abs($musicWorkspace.ColumnDefinitions[1].ActualWidth) -gt 0.1 -or
    [Windows.Controls.Grid]::GetRow($musicMonitor) -ne 0 -or
    [Windows.Controls.Grid]::GetRow($musicParameters) -ne 1 -or
    $stackedMonitorOrigin.Y + $musicMonitor.ActualHeight -gt $stackedParametersOrigin.Y + 1) {
    throw 'Compact F87 music layout did not stack monitoring above the parameter controls'
}
foreach ($band in $bands) { $band.Value = 0 }
$level.Value = 0
$null = $setCanvasState.Invoke($music,[object[]]@(
    '实时频谱待命','音频监视：未启动',$false))
if ($music.GetType().GetProperty('IsOperating',$binding).GetValue($music,$null)) {
    throw 'Synthetic spectrum checks unexpectedly started audio or a device operation'
}
Write-Host 'PASS official 52px music toolbar, 300px parameter rail, responsive stacked monitor and zero/partial/full spectrum without audio activation'
Write-Host 'PASS centered ATK-style music canvas idle, dark appearance and peak-only fallback states without audio activation'
$macroEditorWindow = New-OfflineWindow 'F87ProMacroWindow' @()
$macroEditorIds = @(
    'F87MacroHeader','F87MacroCloseEditor','F87MacroName','F87MacroOpen',
    'F87MacroRecord','F87MacroSave','F87MacroDefinition','F87MacroDuration',
    'F87MacroLoopMode','F87MacroExecutionCount','F87MacroTriggerKey',
    'F87MacroEventTools','F87MacroEventTime','F87MacroEventKey',
    'F87MacroEventValue','F87MacroEventAction','F87MacroSaveEvent',
    'F87MacroNewEvent','F87MacroDeleteSelected','F87MacroPreview',
    'F87MacroEventList','F87MacroStatus')
foreach ($id in $macroEditorIds) { $null = Get-AutomationControl $macroEditorWindow.Content $id }
$macroPreviewList = Get-WindowField $macroEditorWindow '_previewView'
if ([Windows.Automation.AutomationProperties]::GetAutomationId($macroPreviewList) -ne
    'F87MacroPreviewList') {
    throw 'F87 macro preview list lost its stable automation identity'
}
$macroHeader = Get-AutomationControl $macroEditorWindow.Content 'F87MacroHeader'
$macroHeaderCommands = Get-AutomationControl $macroHeader 'F87MacroHeaderCommands'
$macroClose = Get-AutomationControl $macroHeader 'F87MacroCloseEditor'
$macroName = Get-AutomationControl $macroHeader 'F87MacroName'
$macroOpen = Get-AutomationControl $macroHeader 'F87MacroOpen'
$macroRecord = Get-AutomationControl $macroHeader 'F87MacroRecord'
$macroSave = Get-AutomationControl $macroHeader 'F87MacroSave'
if ($macroName.Width -ne 240 -or $macroName.MaxLength -ne
    $core.GetType('PulseDrive.Core.Profiles.F87Macro',$true).GetField(
        'MaximumNameLength',[Reflection.BindingFlags]'Public,Static').GetRawConstantValue() -or
    [Windows.Automation.AutomationProperties]::GetName($macroRecord) -ne '开始或停止本机宏录制' -or
    [Windows.Controls.Grid]::GetColumn($macroHeaderCommands) -ne 1) {
    throw 'F87 macro header lost its bounded name or existing open/record/save operations'
}
foreach ($control in @($macroClose,$macroName,$macroOpen,$macroRecord,$macroSave)) {
    Test-ContainedLayout $control $macroHeader "F87 macro header $([Windows.Automation.AutomationProperties]::GetAutomationId($control))"
}
Test-OfflineView $macroEditorWindow ([Windows.Size]::new(580,500)) 'F87ProMacroWindow-compact'
if ([Windows.Controls.Grid]::GetRow($macroHeaderCommands) -ne 1) {
    throw 'Compact F87 macro editor did not move its commands below the name'
}
foreach ($control in @($macroClose,$macroName,$macroOpen,$macroRecord,$macroSave)) {
    Test-ContainedLayout $control $macroHeader "Compact F87 macro header $([Windows.Automation.AutomationProperties]::GetAutomationId($control))"
}
$macroDefinition = Get-AutomationControl $macroEditorWindow.Content 'F87MacroDefinition'
if ($macroDefinition -isnot [Windows.Controls.WrapPanel] -or
    $macroRecord.Content.Children.Count -ne 2 -or
    $macroRecord.Content.Children[1].Text -ne '开始录制') {
    throw 'F87 macro timing and loop settings lost their responsive wrapped row'
}
Write-Host 'PASS F87 macro header actions, wrapping definition controls and stable accessible editors in wide and compact states'
$temporary = Join-Path ([IO.Path]::GetTempPath()) ([Guid]::NewGuid().ToString('N'))
try {
    $library = [PulseDrive.Core.Devices.Aula.F87BoardLibrary]::new($temporary)
    $boardProfiles = New-OfflineWindow 'F87BoardProfilesWindow' @($null,$null,$library)
    $profileCommands = Get-WindowField $boardProfiles '_commands'
    $profileIcons = @{
        '导入' = [char]0xE8B5
        '导出' = [char]0xE8B7
        '复制' = [char]0xE8C8
        '重命名' = [char]0xE8AC
        '删除' = [char]0xE74D
    }
    foreach ($label in $profileIcons.Keys) {
        $buttons = @(Get-LabeledCommand $profileCommands $label)
        if ($buttons.Count -ne 1) { throw "Missing F87 board-profile command: $label" }
        $icons = @($buttons[0].Content.Children | Where-Object {
            $_ -is [Windows.Controls.TextBlock] -and $_.FontFamily.Source -eq 'Segoe MDL2 Assets'
        })
        if ($icons.Count -ne 1 -or $icons[0].FontSize -ne 13 -or
            $icons[0].Text -ne [string]$profileIcons[$label] -or
            $buttons[0].ToolTip -ne $label -or
            [Windows.Automation.AutomationProperties]::GetName($buttons[0]) -ne $label) {
            throw "F87 board-profile command did not use its shared driver icon and accessible name: $label"
        }
    }
    Test-OfflineView $boardProfiles ([Windows.Size]::new(650,420)) 'F87BoardProfilesWindow-compact'
    $profileList = Get-AutomationControl $boardProfiles.Content 'F87BoardProfileList'
    $profileEmpty = Get-AutomationControl $boardProfiles.Content 'F87BoardProfilesEmptyState'
    $profileWorkspace = Get-AutomationControl $boardProfiles.Content 'F87BoardProfilesWorkspace'
    $profileListSurface = Get-AutomationControl $boardProfiles.Content 'F87BoardProfileListSurface'
    $profileActionsSurface = Get-AutomationControl $boardProfiles.Content 'F87BoardProfileActionsSurface'
    if ($profileWorkspace -isnot [Windows.Controls.Grid] -or
        $profileWorkspace.ColumnDefinitions.Count -ne 3 -or
        $profileWorkspace.ColumnDefinitions[1].Width.GridUnitType -ne [Windows.GridUnitType]::Pixel -or
        $profileWorkspace.ColumnDefinitions[1].Width.Value -ne 2 -or
        $profileListSurface -isnot [Windows.Controls.Border] -or
        $profileActionsSurface -isnot [Windows.Controls.Border] -or
        $profileListSurface.CornerRadius.TopLeft -ne 8 -or
        $profileActionsSurface.CornerRadius.TopLeft -ne 8 -or
        $profileListSurface.Child.Margin -ne [Windows.Thickness]::new(24,20,24,20) -or
        $profileActionsSurface.Padding -ne [Windows.Thickness]::new(24,20,24,20) -or
        [Math]::Abs($profileListSurface.ActualWidth - $profileActionsSurface.ActualWidth) -gt 1) {
        throw 'F87 board-profile surfaces lost the equal-width, 2px-gutter ATK visual layout'
    }
    $refreshProfiles = $boardProfiles.GetType().GetMethod('Refresh',$binding)
    if ($profileList.Items.Count -ne 0 -or
        $profileList.Visibility -ne [Windows.Visibility]::Collapsed -or
        $profileEmpty.Visibility -ne [Windows.Visibility]::Visible -or
        $profileEmpty.IsHitTestVisible -or
        @(Get-VisualDescendants $profileEmpty | Where-Object {
            $_ -is [Windows.Controls.TextBlock] -and $_.Text -eq '暂无本机配置档'
        }).Count -ne 1) {
        throw 'Empty board-profile library did not show its nonblocking empty state'
    }
    $boardType = $core.GetType('PulseDrive.Core.Devices.Aula.F87Board',$true)
    $boardConstructor = $boardType.GetConstructors($binding) | Where-Object {
        $_.GetParameters().Length -eq 2 -and
        $_.GetParameters()[0].ParameterType -eq [byte[]]
    } | Select-Object -First 1
    if (-not $boardConstructor) { throw 'Missing synthetic board-profile constructor' }
    $boardBlocks = [byte[][]]::new(6)
    $boardSizes = $boardType.GetField('Sizes',$staticBinding).GetValue($null)
    foreach ($index in 0..5) { $boardBlocks[$index] = [byte[]]::new($boardSizes[$index]) }
    foreach ($index in @(1,2,4,5)) {
        $signature = if ($index -eq 4) { 506 } else { $boardBlocks[$index].Length - 2 }
        $boardBlocks[$index][$signature] = 90
        $boardBlocks[$index][$signature + 1] = 165
    }
    $sampleBoard = $boardConstructor.Invoke([object[]]@([byte[]]::new(32),$boardBlocks))
    $sampleProfileName = '离线界面样例'
    $library.Add($sampleProfileName,$sampleBoard)
    $null = $refreshProfiles.Invoke($boardProfiles,[object[]]@($sampleProfileName))
    if ($profileList.Items.Count -ne 1 -or $profileList.SelectedItem.Name -ne $sampleProfileName -or
        $profileList.Visibility -ne [Windows.Visibility]::Visible -or
        $profileEmpty.Visibility -ne [Windows.Visibility]::Collapsed -or
        (Get-WindowField $boardProfiles '_name').Text -ne $sampleProfileName) {
        throw 'Synthetic profile creation did not replace the empty state and select its details'
    }
    $profileNameInput = Get-WindowField $boardProfiles '_name'
    $profileContentHost = $profileNameInput.Template.FindName('PART_ContentHost',$profileNameInput)
    $profileTextViews = @(Get-VisualDescendants $profileNameInput | Where-Object {
        $_.GetType().Name -eq 'TextBoxView'
    })
    $profileViewportHeight = if ($profileContentHost -is [Windows.Controls.ScrollViewer]) {
        $profileContentHost.ViewportHeight
    } else { 0 }
    $profileTextHeight = if ($profileTextViews.Count -eq 1) {
        $profileTextViews[0].ActualHeight
    } else { 0 }
    if ($profileContentHost -isnot [Windows.Controls.ScrollViewer] -or
        $profileViewportHeight -lt 15 -or
        $profileTextHeight -lt 15) {
        throw "F87 profile-name glyphs are vertically clipped: viewport=$profileViewportHeight, text=$profileTextHeight"
    }
    $profileCommands = Get-WindowField $boardProfiles '_commands'
    $profileSaveButton = @(Get-LabeledCommand $profileCommands '保存当前设备')[0]
    $profileSaveLabel = @($profileSaveButton.Content.Children | Where-Object {
        $_ -is [Windows.Controls.TextBlock] -and $_.Text -eq '保存当前设备'
    })[0]
    $themeTextBrush = $driverThemeType.GetProperty('Text',$staticBinding)
    $themeSurfaceBrush = $driverThemeType.GetProperty('Surface',$staticBinding)
    $themeInputBorderBrush = $driverThemeType.GetProperty('InputBorder',$staticBinding)
    foreach ($mode in @('dark','light','dark')) {
        $null = $setAppearanceMode.Invoke($null,[object[]]@($mode,$false))
        $boardProfiles.UpdateLayout()
        $expectedText = $themeTextBrush.GetValue($null,$null).Color
        $expectedSurface = $themeSurfaceBrush.GetValue($null,$null).Color
        $expectedInputBorder = $themeInputBorderBrush.GetValue($null,$null).Color
        if ($profileNameInput.Foreground -isnot [Windows.Media.SolidColorBrush] -or
            $profileNameInput.Foreground.Color -ne $expectedText -or
            $profileNameInput.Background -isnot [Windows.Media.SolidColorBrush] -or
            $profileNameInput.Background.Color -ne $expectedSurface -or
            $profileNameInput.BorderBrush -isnot [Windows.Media.SolidColorBrush] -or
            $profileNameInput.BorderBrush.Color -ne $expectedInputBorder -or
            $profileSaveButton.Foreground -isnot [Windows.Media.SolidColorBrush] -or
            $profileSaveButton.Foreground.Color -ne $expectedText -or
            $profileSaveLabel.Foreground -isnot [Windows.Media.SolidColorBrush] -or
            $profileSaveLabel.Foreground.Color -ne $expectedText) {
            $actualText = if ($profileNameInput.Foreground -is [Windows.Media.SolidColorBrush]) {
                $profileNameInput.Foreground.Color.ToString()
            } else { '<not solid>' }
            $actualSurface = if ($profileNameInput.Background -is [Windows.Media.SolidColorBrush]) {
                $profileNameInput.Background.Color.ToString()
            } else { '<not solid>' }
            $actualInputBorder = if ($profileNameInput.BorderBrush -is [Windows.Media.SolidColorBrush]) {
                $profileNameInput.BorderBrush.Color.ToString()
            } else { '<not solid>' }
            $actualButtonText = if ($profileSaveButton.Foreground -is [Windows.Media.SolidColorBrush]) {
                $profileSaveButton.Foreground.Color.ToString()
            } else { '<not solid>' }
            $actualLabelText = if ($profileSaveLabel.Foreground -is [Windows.Media.SolidColorBrush]) {
                $profileSaveLabel.Foreground.Color.ToString()
            } else { '<not solid>' }
            throw ("Board-profile colors after switching to {0}: input foreground={1}/{2}, background={3}/{4}, " +
                "border={5}/{6}, button foreground={7}/{2}, label foreground={8}/{2}") -f
                $mode,$actualText,$expectedText.ToString(),$actualSurface,$expectedSurface.ToString(),
                $actualInputBorder,$expectedInputBorder.ToString(),$actualButtonText,$actualLabelText
        }
    }
    foreach ($mode in @('light','dark')) {
        $null = $setAppearanceMode.Invoke($null,[object[]]@($mode,$false))
        foreach ($size in @([Windows.Size]::new(880,580),[Windows.Size]::new(650,420))) {
            Test-OfflineView $boardProfiles $size "F87BoardProfilesWindow-populated-$mode-$([int]$size.Width)"
            Test-ContainedLayout $profileList $boardProfiles.Content "Populated $mode board profiles"
        }
    }
    $library.Delete($sampleProfileName)
    $null = $refreshProfiles.Invoke($boardProfiles,[object[]]@($null))
    if ($profileList.Items.Count -ne 0 -or
        $profileList.Visibility -ne [Windows.Visibility]::Collapsed -or
        $profileEmpty.Visibility -ne [Windows.Visibility]::Visible) {
        throw 'Removing the synthetic profile did not restore its empty state'
    }
    Test-OfflineView $boardProfiles ([Windows.Size]::new(650,420)) 'F87BoardProfilesWindow-empty-dark-compact'
    Test-ContainedLayout $profileEmpty $boardProfiles.Content 'Restored empty board profiles'
    $null = $setAppearanceMode.Invoke($null,[object[]]@('light',$false))
    Write-Host 'PASS F87 profile command icons and synthetic empty/populated/empty state transitions in both appearances'
}
finally {
    if (Test-Path -LiteralPath $temporary) {
        $resolvedProfileDirectory = (Resolve-Path -LiteralPath $temporary).ProviderPath
        $profileTempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\')
        if ([IO.Path]::GetDirectoryName($resolvedProfileDirectory).TrimEnd('\') -ne $profileTempRoot -or
            [IO.Path]::GetFileName($resolvedProfileDirectory) -notmatch '^[0-9a-f]{32}$' -or
            ((Get-Item -LiteralPath $resolvedProfileDirectory).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw 'Refusing cleanup outside the uniquely created synthetic profile test directory'
        }
        Remove-Item -LiteralPath $resolvedProfileDirectory -Recurse -Force
    }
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
Write-Host 'PASS official ATK artwork, 32px mouse icons, live button labels, compact toolbar, DPI preserve controls, empty macro states, 20 effects, 91 palette slots, 7 R1 pages and 7 keyboard pages'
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

$identityType = $core.GetType('PulseDrive.Core.Protocols.Atk.DragonflyR1SeDeviceIdentity', $true)
$syntheticIdentityCtor = $identityType.GetConstructors($binding) |
    Where-Object { $_.GetParameters().Length -eq 3 } |
    Select-Object -First 1
$syntheticIdentity = $syntheticIdentityCtor.Invoke([object[]]@([byte]0x02, [byte]0x1F, [byte]0))
$syntheticEndpoint = [PulseDrive.Core.Transport.HidEndpoint]::new(
    'offline-ui-only', [UInt16]0x3554, [UInt16]0xF58F, [UInt16]0xFF02, [UInt16]0x0002,
    17, 17, 0, [byte[]]@([byte]0x08), [byte[]]@([byte]0x08), [byte[]]@())

$mainBlock = [byte[]]::new([PulseDrive.Core.Protocols.Atk.DragonflyR1SeMouseSettingsCodec]::MainLength)
$mainBlock[2] = 8
$mainBlock[4] = 0
$dpiBlocks = [byte[][]]@(
    [byte[]]::new(8), [byte[]]::new(8), [byte[]]::new(8), [byte[]]::new(8)
)
$dpiConfigType = $core.GetType('PulseDrive.Core.Devices.Atk.DragonflyR1SeMouseDpiConfiguration', $true)
$dpiConfigCtor = $dpiConfigType.GetConstructors($binding) |
    Where-Object { $_.GetParameters().Length -eq 3 } |
    Select-Object -First 1
$dpiConfiguration = $dpiConfigCtor.Invoke([object[]]@($syntheticIdentity, $mainBlock, $dpiBlocks))
$dpiService = [PulseDrive.Core.Devices.Atk.DragonflyR1SeMouseDpiSettingsService]::new(
    [PulseDrive.Windows.WindowsHidTransport]::new(),
    (Join-Path ([IO.Path]::GetTempPath()) 'pulsedrive-offline-ui'))
$null = New-OfflineWindow 'AtkMouseDpiWindow' @($dpiService, $syntheticEndpoint, $dpiConfiguration)

$syntheticMacros = [System.Collections.Generic.List[PulseDrive.Core.Protocols.Atk.DragonflyR1SeMouseMacro]]::new()
for ($slotIndex = 0; $slotIndex -lt 7; $slotIndex++) {
    $rawSlot = [byte[]]::new([PulseDrive.Core.Protocols.Atk.DragonflyR1SeMouseMacroCodec]::SlotLength)
    $rawSlot[[PulseDrive.Core.Protocols.Atk.DragonflyR1SeMouseMacroCodec]::ActionsOffset] = 0x55
    $macro = $null
    if (-not [PulseDrive.Core.Protocols.Atk.DragonflyR1SeMouseMacroCodec]::TryParseSlotData(
        $slotIndex, $rawSlot, [ref]$macro)) {
        throw "Could not create synthetic empty ATK macro slot $slotIndex"
    }
    $syntheticMacros.Add($macro)
}
$syntheticMacroBlocks =
    [System.Collections.Generic.List[PulseDrive.Core.Devices.Atk.DragonflyR1SeMouseMacroBlockObservation]]::new()
$macroObservationType = $core.GetType('PulseDrive.Core.Devices.Atk.DragonflyR1SeMouseMacroObservation', $true)
$macroObservationCtor = $macroObservationType.GetConstructors($binding) |
    Where-Object { $_.GetParameters().Length -eq 3 } |
    Select-Object -First 1
$macroObservation = $macroObservationCtor.Invoke(
    [object[]]@($syntheticIdentity, $syntheticMacros, $syntheticMacroBlocks))
$null = New-OfflineWindow 'AtkMouseMacroWindow' @(
    $macroObservation, $syntheticEndpoint, [DateTimeOffset]::UtcNow
)
$null = New-OfflineWindow 'AtkCommandEvidenceCatalogWindow' @()
$null = New-OfflineWindow 'AtkOfficialFeatureCatalogWindow' @()
$null = New-OfflineWindow 'F87ProAssignmentCatalogWindow' @()
$keyboardLayoutWindow = New-OfflineWindow 'F87ProKeyboardLayoutWindow' @()
$null = New-OfflineWindow 'F87ProLightingCatalogWindow' @()
$null = New-OfflineWindow 'F87ProMusicCatalogWindow' @()
$null = New-OfflineWindow 'F87ProOfficialFeatureCatalogWindow' @()
$perKeyLightingWindow = New-OfflineWindow 'F87ProPerKeyLightingWindow' @(
    [PulseDrive.Core.Protocols.Aula.F87RgbColor]::new([byte]0xFF, [byte]0x69, [byte]0x00)
)
$layoutLayers = @(Get-VisualDescendants $keyboardLayoutWindow.Content | Where-Object {
    $_ -is [Windows.Controls.TabControl]
}) | Select-Object -First 1
if (-not $layoutLayers -or $layoutLayers.Items.Count -ne 4) {
    throw 'Keyboard layout lost its KEY/FN1 and evidence-only layer tabs'
}
$sharedKeyBrush = $app.GetType('PulseDrive.App.F87ProKeyboardLayoutWindow',$true).GetProperty(
    'KeyboardKeyBrush',$staticBinding).GetValue($null,$null)
foreach ($mode in @('dark','light')) {
    $null = $setAppearanceMode.Invoke($null,[object[]]@($mode,$false))
    $expectedKeyColor = if ($mode -eq 'dark') { '#FF121317' } else { '#FFF4F4F6' }
    if ($sharedKeyBrush.Color.ToString() -ne $expectedKeyColor) {
        throw "Shared keyboard key brush did not refresh for $mode appearance"
    }
    foreach ($layer in @(
        @{ Index = 0; Field = '_keyButtons'; Name = 'KEY'; Value = [PulseDrive.Core.Profiles.F87KeyAssignmentLayer]::Key },
        @{ Index = 1; Field = '_fn1Buttons'; Name = 'FN1'; Value = [PulseDrive.Core.Profiles.F87KeyAssignmentLayer]::Fn1 })) {
        $layoutLayers.SelectedIndex = $layer.Index
        $keys = Get-WindowField $keyboardLayoutWindow $layer.Field
        if ($keys.Count -ne 87 -or
            $keyboardLayoutWindow.GetType().GetProperty(
                'SelectedLayer',$binding).GetValue($keyboardLayoutWindow,$null) -ne $layer.Value) {
            throw "Keyboard layout lost its 87-key $($layer.Name) selection layer"
        }
        foreach ($size in @(
            (Get-DefaultViewSize $keyboardLayoutWindow),
            [Windows.Size]::new($keyboardLayoutWindow.MinWidth,$keyboardLayoutWindow.MinHeight))) {
            $viewName = "F87ProKeyboardLayoutWindow-$($layer.Name)-$mode-$([int]$size.Width)"
            Test-OfflineView $keyboardLayoutWindow $size $viewName
            Test-AtkKeyboardBoard $keys[1].Parent $viewName
            Test-F87LayerSelector $keyboardLayoutWindow $viewName
        }
        if ($layer.Index -eq 0 -and
            -not [Object]::ReferenceEquals($keys[2].Background,$sharedKeyBrush)) {
            throw 'Keyboard layout neutral KEY keycaps did not use the shared live theme brush'
        }
    }
    foreach ($index in @(2,3)) {
        $layoutLayers.SelectedIndex = $index
        $viewName = "F87ProKeyboardLayoutWindow-evidence-$index-$mode"
        Test-OfflineView $keyboardLayoutWindow (
            [Windows.Size]::new($keyboardLayoutWindow.MinWidth,$keyboardLayoutWindow.MinHeight)) $viewName
        Test-F87LayerSelector $keyboardLayoutWindow $viewName
        if (@(Get-VisualDescendants $layoutLayers.SelectedContent | Where-Object {
            $_ -is [Windows.Controls.Button]
        }).Count -ne 0) {
            throw "$viewName added an operation to an evidence-only layer"
        }
    }
    foreach ($size in @(
        (Get-DefaultViewSize $perKeyLightingWindow),
        [Windows.Size]::new($perKeyLightingWindow.MinWidth,$perKeyLightingWindow.MinHeight))) {
        $viewName = "F87ProPerKeyLightingWindow-$mode-$([int]$size.Width)"
        Test-OfflineView $perKeyLightingWindow $size $viewName
        Test-AtkKeyboardBoard (Get-WindowField $perKeyLightingWindow '_board') $viewName
        Test-F87PerKeyEditor $perKeyLightingWindow $viewName
        $colors = Get-WindowField $perKeyLightingWindow '_keyButtons'
        if ($colors.Count -ne 87 -or @($colors.Values | Where-Object {
            $_.Background -isnot [Windows.Media.SolidColorBrush] -or
            $_.Background.Color.ToString() -ne '#FFFF6900'
        }).Count -ne 0) {
            throw 'Per-key lighting changed the synthetic key colors while switching appearance'
        }
    }
}
$layoutLayers.SelectedIndex = 0
$selectAllKeys = @(Get-LabeledCommand $perKeyLightingWindow.Content '全选键位')[0]
$selectAllKeys.RaiseEvent([Windows.RoutedEventArgs]::new([Windows.Controls.Primitives.ButtonBase]::ClickEvent))
if ((Get-WindowField $perKeyLightingWindow '_selectedKeyNumbers').Count -ne 87) {
    throw 'Per-key select-all UI did not select the 87 physical keys'
}
$localColorInput = Get-WindowField $perKeyLightingWindow '_colorText'
$localColorInput.Text = '#32A8D6'
$applySelectedColor = @(Get-LabeledCommand $perKeyLightingWindow.Content '设为选中键')[0]
$applySelectedColor.RaiseEvent([Windows.RoutedEventArgs]::new([Windows.Controls.Primitives.ButtonBase]::ClickEvent))
$syntheticColors = Get-WindowField $perKeyLightingWindow '_keyButtons'
if (@($syntheticColors.Values | Where-Object {
    $_.Background.Color.ToString() -ne '#FF32A8D6'
}).Count -ne 0 -or $perKeyLightingWindow.GetType().GetProperty(
    'Colors',$binding).GetValue($perKeyLightingWindow,$null)) {
    throw 'Per-key UI failed to update only its local draft before acceptance'
}
$clearSelectedKeys = @(Get-LabeledCommand $perKeyLightingWindow.Content '清除选择')[0]
$clearSelectedKeys.RaiseEvent([Windows.RoutedEventArgs]::new([Windows.Controls.Primitives.ButtonBase]::ClickEvent))
if ((Get-WindowField $perKeyLightingWindow '_selectedKeyNumbers').Count -ne 0 -or
    (Get-WindowField $perKeyLightingWindow '_selectionStatus').Text -ne '未选择按键') {
    throw 'Per-key clear-selection UI did not restore its unselected state'
}
Write-Host 'PASS standalone 136px layers, evidence-only tabs, 87 ATK keycaps and three-column local color interactions in both appearances'
$diagnosticArguments = [object[]]@(
    $null,$null,$null,$null,$null,$null,$null,$null,$null,$null,$null,
    $null,$null,$false,$null,$null,$null,$false,$null
)
$null = New-OfflineWindow 'PulseDriveDiagnosticsWindow' $diagnosticArguments
$diagnosticArguments[2] = 'Offline synthetic scan error'
$diagnosticArguments[13] = $true
$diagnosticArguments[14] = 'Offline stale mouse snapshot'
$diagnosticArguments[17] = $true
$diagnosticArguments[18] = 'Offline stale keyboard snapshot'
$diagnosticType = $app.GetType('PulseDrive.App.PulseDriveDiagnosticsWindow',$true)
$diagnosticConstructor = $diagnosticType.GetConstructors($binding) |
    Where-Object { $_.GetParameters().Length -eq $diagnosticArguments.Length } |
    Select-Object -First 1
$diagnosticError = $diagnosticConstructor.Invoke($diagnosticArguments)
Test-OfflineView $diagnosticError (Get-DefaultViewSize $diagnosticError) 'PulseDriveDiagnosticsWindow-scan-error'
$diagnosticDocument = Get-WindowField $diagnosticError '_document'
if ($diagnosticDocument.ScanError -ne $diagnosticArguments[2] -or
    $diagnosticDocument.Endpoints.Length -ne 0 -or
    $diagnosticDocument.MouseSettings.Freshness -ne 'Stale' -or
    $diagnosticDocument.KeyboardSettings.Freshness -ne 'Stale') {
    throw 'Synthetic diagnostic error or stale observation state was not retained'
}

$fingerprint = [byte[]]::new([PulseDrive.Core.Protocols.Aula.F87ProWiredFeatureCodec]::FingerprintLength)
$ledData = [byte[]]::new([PulseDrive.Core.Protocols.Aula.F87ProWiredFeatureCodec]::LedLength)
$rgbData = [byte[]]::new([PulseDrive.Core.Protocols.Aula.F87ProWiredFeatureCodec]::RgbLength)
$matrixLayers = [System.Collections.Generic.List[byte[]]]::new()
$snapshotType = $core.GetType('PulseDrive.Core.Devices.Aula.F87ProWiredReadSnapshot', $true)
$snapshotCtor = $snapshotType.GetConstructors($binding) |
    Where-Object { $_.GetParameters().Length -eq 5 } |
    Select-Object -First 1
# The header and footer both render local time. Keep this synthetic capture reproducible.
$snapshotTime = [DateTimeOffset]::new([DateTime]::new(2026,12,20,12,34,56,[DateTimeKind]::Local))
$syntheticSnapshot = $snapshotCtor.Invoke(
    [object[]]@($fingerprint, $ledData, $rgbData, $matrixLayers, $snapshotTime.ToUniversalTime()))
$null = New-OfflineWindow 'F87ProWiredSnapshotWindow' @($syntheticSnapshot)

$localData = [Environment]::GetFolderPath([Environment+SpecialFolder]::LocalApplicationData)
$macroDirectory = Join-Path $localData 'PulseDrive\macros'
$assignmentDirectory = Join-Path $localData 'PulseDrive\keyboard'
$profileDirectory = Join-Path $assignmentDirectory 'profiles'
$hasLocalMacroData = (Test-Path -LiteralPath $macroDirectory) -and
    @(Get-ChildItem -LiteralPath $macroDirectory -File -Filter '*.pdm' -ErrorAction Stop).Count -gt 0
$hasLocalAssignmentData = (Test-Path -LiteralPath (Join-Path $assignmentDirectory 'current.pdassign')) -or
    ((Test-Path -LiteralPath $profileDirectory) -and
        @(Get-ChildItem -LiteralPath $profileDirectory -File -Filter '*.pdassign' -ErrorAction Stop).Count -gt 0)
if ($hasLocalMacroData -or $hasLocalAssignmentData) {
    $savedImageDirectory = $ImageDirectory
    $ImageDirectory = $null
    try {
        $null = New-OfflineWindow 'F87ProMacroLibraryWindow' @()
        $null = New-OfflineWindow 'F87ProAssignmentDraftWindow' @($null, $null, $null)
    }
    finally {
        $ImageDirectory = $savedImageDirectory
    }
    Write-Host 'PASS F87 local-data windows measured without screenshots to avoid copying saved user macros or assignments'
}
else {
    $null = New-OfflineWindow 'F87ProMacroLibraryWindow' @()
    $null = New-OfflineWindow 'F87ProAssignmentDraftWindow' @($null, $null, $null)
}
Write-Host 'PASS remaining offline window layouts using synthetic ATK and F87 data (no device operations)'
$macroUiDirectory = Join-Path ([IO.Path]::GetTempPath()) (
    'PulseDrive-MacroUi-' + [Guid]::NewGuid().ToString('N'))
$macroUiWindow = $null
$macroUiPopulatedWindow = $null
$macroUiOwner = $null
try {
    $macroUiWindow = New-OfflineWindow 'F87ProMacroLibraryWindow' @([string]$macroUiDirectory)
    $emptyMacroEntries = Get-WindowField $macroUiWindow '_entries'
    $emptyMacroColumns = (Get-WindowField $macroUiWindow '_contentGrid').ColumnDefinitions
    if ($emptyMacroEntries.Count -ne 0 -or
        $emptyMacroColumns[0].Width.Value -ne 1 -or
        $emptyMacroColumns[1].Width.Value -ne 0 -or
        (Get-WindowField $macroUiWindow '_emptyState').Visibility -ne [Windows.Visibility]::Visible) {
        throw 'Synthetic empty macro library did not expand the list into the full page'
    }
    if (@(Get-LabeledCommand $macroUiWindow.Content '新建宏').Count -ne 1) {
        throw 'Synthetic empty macro library is missing its centered create command'
    }

    $macroType = $core.GetType('PulseDrive.Core.Profiles.F87Macro',$true)
    $macroModeType = $core.GetType('PulseDrive.Core.Profiles.F87MacroLoopMode',$true)
    $macroEventType = $core.GetType('PulseDrive.Core.Profiles.F87MacroEvent',$true)
    $macroEvents = [System.Collections.Generic.List[PulseDrive.Core.Profiles.F87MacroEvent]]::new()
    $macroEventsType = $macroEvents.GetType()
    $macroMode = [Enum]::Parse($macroModeType,'Once')
    $macroConstructor = $macroType.GetConstructors($binding) |
        Where-Object {
            $_.GetParameters().Length -eq 5 -and
            $_.GetParameters()[4].ParameterType.IsAssignableFrom($macroEventsType)
        } | Select-Object -First 1
    if (-not $macroConstructor) { throw 'Missing synthetic macro constructor' }
    $syntheticMacro = $macroConstructor.Invoke(
        [object[]]@('离线界面样例',1200,$macroMode,1,$macroEvents))
    $libraryType = $core.GetType('PulseDrive.Core.Profiles.F87MacroLibrary',$true)
    $libraryConstructor = $libraryType.GetConstructors($binding) |
        Where-Object {
            $_.GetParameters().Length -eq 1 -and
            $_.GetParameters()[0].ParameterType -eq [string]
        } | Select-Object -First 1
    if (-not $libraryConstructor) { throw 'Missing synthetic macro library constructor' }
    $syntheticLibrary = $libraryConstructor.Invoke([object[]]@([string]$macroUiDirectory))
    $null = $libraryType.GetMethod('Create').Invoke(
        $syntheticLibrary,[object[]]@($syntheticMacro))
    $macroUiPopulatedWindow = New-OfflineWindow 'F87ProMacroLibraryWindow' @([string]$macroUiDirectory)
    $populatedMacroEntries = Get-WindowField $macroUiPopulatedWindow '_entries'
    $populatedMacroColumns = (Get-WindowField $macroUiPopulatedWindow '_contentGrid').ColumnDefinitions
    if ($populatedMacroEntries.Count -ne 1 -or
        $populatedMacroColumns[0].Width.Value -ne 2 -or
        $populatedMacroColumns[1].Width.Value -ne 3 -or
        (Get-WindowField $macroUiPopulatedWindow '_detailPane').Visibility -ne [Windows.Visibility]::Visible) {
        throw 'Synthetic populated macro library did not render its 40/60 list and details layout'
    }
    $detailArtworkFrame = Get-WindowField $macroUiPopulatedWindow '_detailArtworkFrame'
    $detailArtwork = Get-WindowField $macroUiPopulatedWindow '_detailArtwork'
    if ($detailArtworkFrame.Visibility -ne [Windows.Visibility]::Visible -or
        -not $detailArtwork.Source -or
        $detailArtwork.Source.PixelWidth -ne 320 -or
        $detailArtwork.Source.PixelHeight -ne 348) {
        throw 'Synthetic populated macro library is missing the official edit artwork'
    }
    $null = $setAppearanceMode.Invoke($null,[object[]]@('dark',$false))
    if ($detailArtwork.Source.PixelWidth -ne 192 -or
        $detailArtwork.Source.PixelHeight -ne 260) {
        throw 'Macro edit artwork did not switch to the official dark variant'
    }
    $null = $setAppearanceMode.Invoke($null,[object[]]@('light',$false))
    if ($detailArtwork.Source.PixelWidth -ne 320 -or
        $detailArtwork.Source.PixelHeight -ne 348) {
        throw 'Macro edit artwork did not restore the official light variant'
    }

    $macroUiOwner = [Windows.Window]::new()
    $ownerHost = [Windows.Controls.Grid]::new()
    $detachContent = $macroUiPopulatedWindow.GetType().GetMethod(
        'DetachContentForEmbedding',$binding)
    if (-not $detachContent) { throw 'Missing F87 macro content embedding path' }
    $macroUiContent = $detachContent.Invoke(
        $macroUiPopulatedWindow,[object[]]@($macroUiOwner))
    $ownerHost.Children.Add($macroUiContent) | Out-Null
    $macroUiOwner.Content = $ownerHost
    Test-OfflineView $macroUiOwner ([Windows.Size]::new(980,620)) 'F87ProMacroLibraryWindow-populated'

    $entriesView = Get-WindowField $macroUiPopulatedWindow '_entriesView'
    $entriesView.SelectedIndex = 0
    $entryClick = [Windows.Input.MouseButtonEventArgs]::new(
        [Windows.Input.Mouse]::PrimaryDevice,
        [Environment]::TickCount,
        [Windows.Input.MouseButton]::Left)
    $entryClick.RoutedEvent = [Windows.Input.Mouse]::MouseUpEvent
    ([Windows.Controls.ListViewItem]$entriesView.Items[0]).RaiseEvent($entryClick)
    $macroOverlay = Get-WindowField $macroUiPopulatedWindow '_editorOverlay'
    $pageRoot = Get-WindowField $macroUiPopulatedWindow '_pageContentRoot'
    $embeddedEditor = Get-WindowField $macroUiPopulatedWindow '_embeddedEditor'
    if ($macroOverlay.Visibility -ne [Windows.Visibility]::Visible -or
        $pageRoot.IsEnabled -or -not $embeddedEditor) {
        throw 'A single click on a synthetic macro row did not open its editor overlay'
    }
    Test-OfflineView $macroUiOwner ([Windows.Size]::new(980,620)) 'F87ProMacroLibraryWindow-row-click-editor-overlay'
    $closeLibraryEditor = $macroUiPopulatedWindow.GetType().GetMethod('CloseEmbeddedEditor',$binding)
    if (-not $closeLibraryEditor) { throw 'Missing embedded macro-editor close route' }
    $null = $closeLibraryEditor.Invoke($macroUiPopulatedWindow,@())
    if ($macroOverlay.Visibility -ne [Windows.Visibility]::Collapsed -or
        -not $pageRoot.IsEnabled -or (Get-WindowField $macroUiPopulatedWindow '_embeddedEditor')) {
        throw 'Closing the row-opened macro editor did not restore the library page'
    }

    $editCommand = Get-WindowField $macroUiPopulatedWindow '_edit'
    if (-not $editCommand.IsEnabled) { throw 'Synthetic macro did not enable editing' }
    $editCommand.RaiseEvent(
        [Windows.RoutedEventArgs]::new([Windows.Controls.Primitives.ButtonBase]::ClickEvent))
    $macroOverlay = Get-WindowField $macroUiPopulatedWindow '_editorOverlay'
    $pageRoot = Get-WindowField $macroUiPopulatedWindow '_pageContentRoot'
    $embeddedEditor = Get-WindowField $macroUiPopulatedWindow '_embeddedEditor'
    if ($macroOverlay.Visibility -ne [Windows.Visibility]::Visible -or
        $pageRoot.IsEnabled -or -not $embeddedEditor) {
        throw 'Opening a synthetic macro did not show a blocking embedded editor overlay'
    }
    Test-OfflineView $macroUiOwner ([Windows.Size]::new(980,620)) 'F87ProMacroLibraryWindow-editor-overlay'
    $eventsView = Get-WindowField $embeddedEditor '_eventsView'
    $emptyEvents = Get-AutomationControl $macroOverlay 'F87MacroEmptyEvents'
    foreach ($mode in @('light','dark')) {
        $null = $setAppearanceMode.Invoke($null,[object[]]@($mode,$false))
        Test-OfflineView $macroUiOwner ([Windows.Size]::new(980,620)) "F87ProMacroLibraryWindow-empty-editor-$mode"
        if ($eventsView.Items.Count -ne 0 -or $emptyEvents.Text -ne '暂无事件' -or
            -not (Test-LayoutShown $emptyEvents $macroOverlay)) {
            throw "Synthetic empty macro editor lost its visible empty-event state in $mode appearance"
        }
    }

    $eventMacroEvents = [System.Collections.Generic.List[PulseDrive.Core.Profiles.F87MacroEvent]]::new()
    $eventMacroEvents.Add([PulseDrive.Core.Profiles.F87MacroEvent]::new(
        125,[PulseDrive.Core.Profiles.F87MacroAction]::Wait,40))
    $syntheticEventMacro = $macroConstructor.Invoke(
        [object[]]@('离线事件样例',1200,$macroMode,1,$eventMacroEvents))
    $loadMacroForUi = $embeddedEditor.GetType().GetMethod('LoadMacro',$binding)
    if (-not $loadMacroForUi) { throw 'Missing synthetic macro-editor loading route' }
    $null = $loadMacroForUi.Invoke($embeddedEditor,[object[]]@($syntheticEventMacro))
    foreach ($mode in @('light','dark')) {
        $null = $setAppearanceMode.Invoke($null,[object[]]@($mode,$false))
        Test-OfflineView $macroUiOwner ([Windows.Size]::new(980,620)) "F87ProMacroLibraryWindow-event-editor-$mode"
        if ($eventsView.Items.Count -ne 1 -or
            $emptyEvents.Visibility -ne [Windows.Visibility]::Collapsed) {
            throw "Synthetic populated macro editor did not replace its empty state with one event in $mode appearance"
        }
        $eventRow = $eventsView.Items[0].Content
        $deleteEvent = Get-AutomationControl $macroOverlay 'F87MacroDeleteEvent0'
        if ($eventRow -isnot [Windows.Controls.Grid] -or $eventRow.Children.Count -ne 3 -or
            $eventRow.Children[0].Text -ne '125 ms' -or
            $eventRow.Children[1].Text -notlike '*等待*40*' -or
            [Windows.Controls.Grid]::GetColumn($eventRow.Children[1]) -ne 1 -or
            [Windows.Controls.Grid]::GetColumn($deleteEvent) -ne 2 -or
            [Windows.Automation.AutomationProperties]::GetName($deleteEvent) -ne '删除事件' -or
            $deleteEvent.ToolTip -ne '删除事件' -or
            -not $deleteEvent.IsEnabled -or
            -not (Test-LayoutShown $deleteEvent $macroOverlay)) {
            throw "Synthetic macro event lost its time, action or accessible delete command in $mode appearance"
        }
    }
    $null = $setAppearanceMode.Invoke($null,[object[]]@('light',$false))
    Test-OfflineView $macroUiOwner ([Windows.Size]::new(760,540)) 'F87ProMacroLibraryWindow-event-editor-compact'
    $deleteEvent.RaiseEvent(
        [Windows.RoutedEventArgs]::new([Windows.Controls.Primitives.ButtonBase]::ClickEvent))
    if ($eventsView.Items.Count -ne 0 -or
        (Get-WindowField $embeddedEditor '_events').Count -ne 0 -or
        -not (Test-LayoutShown $emptyEvents $macroOverlay)) {
        throw 'Deleting the synthetic macro event did not remove its row and restore the empty state'
    }
    if (-not (Get-WindowField $embeddedEditor '_dirty')) {
        throw 'Deleting the synthetic macro event did not mark its local editor dirty'
    }
    $onOwnerClosing = $embeddedEditor.GetType().GetMethod('OnInteractionOwnerClosing',$binding)
    if (-not $onOwnerClosing) { throw 'Missing embedded macro-editor owner-closing route' }
    $cancelledOwnerClosing = [ComponentModel.CancelEventArgs]::new($true)
    $null = $onOwnerClosing.Invoke(
        $embeddedEditor,[object[]]@($macroUiOwner,$cancelledOwnerClosing))
    if (-not $cancelledOwnerClosing.Cancel -or
        -not (Get-WindowField $embeddedEditor '_dirty') -or
        $macroOverlay.Visibility -ne [Windows.Visibility]::Visible -or
        $pageRoot.IsEnabled -or
        -not [Object]::ReferenceEquals(
            (Get-WindowField $macroUiPopulatedWindow '_embeddedEditor'),$embeddedEditor)) {
        throw 'An already-cancelled owner close modified the dirty embedded macro editor'
    }
    $null = $loadMacroForUi.Invoke($embeddedEditor,[object[]]@($syntheticMacro))
    $closeEditor = Get-AutomationControl $macroOverlay 'F87MacroCloseEditor'
    $closeEditor.RaiseEvent(
        [Windows.RoutedEventArgs]::new([Windows.Controls.Primitives.ButtonBase]::ClickEvent))
    if ($macroOverlay.Visibility -ne [Windows.Visibility]::Collapsed -or
        -not $pageRoot.IsEnabled -or
        (Get-WindowField $macroUiPopulatedWindow '_embeddedEditor')) {
        throw 'Closing a clean embedded macro editor did not restore the library page'
    }
    Write-Host 'PASS synthetic macro library, light/dark editor states, event delete, cancelled owner close and editor close without reading or saving user macro data'
}
finally {
    if ($macroUiOwner) { $macroUiOwner.Content = $null }
    if ($macroUiWindow) { $macroUiWindow.Close() }
    if ($macroUiPopulatedWindow) { $macroUiPopulatedWindow.Close() }
    if (Test-Path -LiteralPath $macroUiDirectory) {
        $resolvedMacroUiDirectory = (Resolve-Path -LiteralPath $macroUiDirectory).ProviderPath
        $macroUiTempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\')
        if ([IO.Path]::GetDirectoryName($resolvedMacroUiDirectory).TrimEnd('\') -ne $macroUiTempRoot -or
            [IO.Path]::GetFileName($resolvedMacroUiDirectory) -notmatch '^PulseDrive-MacroUi-[0-9a-f]{32}$' -or
            ((Get-Item -LiteralPath $resolvedMacroUiDirectory).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw 'Refusing cleanup outside the uniquely created synthetic macro test directory'
        }
        Remove-Item -LiteralPath $macroUiDirectory -Recurse -Force
    }
}
if ($ImageDirectory) {
    $imageNames = @($renderedViews.ToArray() | ForEach-Object { $_.Image })
    if ($imageNames.Count -ne @($imageNames | Sort-Object -Unique).Count) {
        throw 'Offline render receipt contains duplicate image paths'
    }
    foreach ($imageName in $imageNames) {
        if (-not (Test-Path -LiteralPath (Join-Path $ImageDirectory $imageName) -PathType Leaf)) {
            throw "Offline render receipt points to a missing screenshot: $imageName"
        }
    }
    $workspace = Split-Path -Parent $PSScriptRoot
    $sourceInputs = @(
        Get-Item -LiteralPath (Join-Path $workspace 'build.cmd'),$PSCommandPath
        Get-ChildItem -LiteralPath (Join-Path $workspace 'app\PulseDrive.App') -Recurse -File
    )
    $sourceHashes = @(
        foreach ($file in ($sourceInputs | Sort-Object -Property FullName -Unique)) {
            [pscustomobject]@{
                Path = $file.FullName.Substring($workspace.Length + 1).Replace('\','/')
                SHA256 = (Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash
            }
        }
    )
    $receipt = [ordered]@{
        GeneratedAtUtc = [DateTime]::UtcNow.ToString('o')
        Mode = 'Detached WPF layout; no device operations, Loaded handlers, audio, input hooks or tray'
        ExecutableSHA256 = (Get-FileHash -LiteralPath (Join-Path $root 'PulseDrive.exe') -Algorithm SHA256).Hash
        SourceFiles = $sourceHashes
        Views = @($renderedViews.ToArray())
    }
    $receipt | ConvertTo-Json -Depth 6 |
        Set-Content -LiteralPath (Join-Path $ImageDirectory 'render-receipt.json') -Encoding UTF8
    Write-Host "PASS rendered $($renderedViews.Count) views with executable and source hashes"
}
