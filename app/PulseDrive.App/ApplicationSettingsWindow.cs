using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace PulseDrive.App
{
    internal sealed class ApplicationSettingsWindow : Window
    {
        private readonly Func<bool> _readStartupEnabled;
        private readonly Func<string> _readStartupStatus;
        private readonly Action<bool> _setStartupEnabled;
        private readonly Func<string> _readAppearanceMode;
        private readonly Action<string> _setAppearanceMode;
        private readonly Func<bool> _readBatteryAutoRefreshEnabled;
        private readonly Action<bool> _setBatteryAutoRefreshEnabled;
        private readonly ToggleButton _startupToggle;
        private readonly ToggleButton _batteryRefreshToggle;
        private readonly TextBlock _startupStatus;
        private readonly TextBlock _batteryRefreshStatus;
        private TextBlock _appearanceStatus;
        private readonly List<Button> _appearanceButtons = new List<Button>();
        private readonly ScrollViewer _contentScroll;
        private readonly FrameworkElement _systemSection;
        private readonly FrameworkElement _appearanceSection;
        private readonly FrameworkElement _aboutSection;
        private readonly Button _systemNavigation;
        private readonly Button _appearanceNavigation;
        private readonly Button _aboutNavigation;
        private readonly List<FrameworkElement> _systemRows = new List<FrameworkElement>();
        private readonly List<FrameworkElement> _appearanceRows = new List<FrameworkElement>();
        private readonly List<FrameworkElement> _aboutRows = new List<FrameworkElement>();
        private readonly Grid _windowRoot;
        private readonly Grid _settingsRoot;
        private readonly DispatcherTimer _sectionScrollTimer;
        private readonly DispatcherTimer _colorApplyTimer;
        private readonly System.Diagnostics.Stopwatch _sectionScrollClock =
            new System.Diagnostics.Stopwatch();
        private double _sectionScrollStart;
        private double _sectionScrollTarget;
        private bool _systemRevealed;
        private bool _appearanceRevealed;
        private bool _aboutRevealed;
        private bool _updating;
        private Grid _drawerOverlay;
        private Border _drawerMask;
        private Border _themeDrawer;
        private TranslateTransform _drawerTranslation;
        private StackPanel _drawerContent;
        private TextBlock _colorLabel;
        private Grid _colorValueRow;
        private Grid _hexValuePanel;
        private Grid _rgbValuePanel;
        private Button _hexModeButton;
        private Button _rgbModeButton;
        private readonly List<Button> _drawerAppearanceButtons = new List<Button>();
        private readonly List<Button> _presetButtons = new List<Button>();
        private ThemeColorControl _colorWheel;
        private ThemeColorControl _valueSlider;
        private TextBox _hexField;
        private TextBox[] _rgbFields;
        private TextBlock _colorStatus;
        private string _editingColorMode;
        private string _colorValueMode = "RGB";
        private string _pendingColorMode;
        private Color _pendingColor;
        private double _editorHue;
        private double _editorSaturation;
        private double _editorValue;
        private bool _updatingColorEditor;
        private bool _drawerClosing;
        private IInputElement _focusBeforeDrawer;

        internal Action<string, string> ColorEditorApply { get; set; }

        internal ApplicationSettingsWindow(
            Func<bool> readStartupEnabled,
            Func<string> readStartupStatus,
            Action<bool> setStartupEnabled,
            Func<bool> readBatteryAutoRefreshEnabled,
            Action<bool> setBatteryAutoRefreshEnabled)
            : this(
                readStartupEnabled,
                readStartupStatus,
                setStartupEnabled,
                delegate { return DriverTheme.AppearanceMode; },
                delegate(string mode) { DriverTheme.SetAppearanceMode(mode, true); },
                readBatteryAutoRefreshEnabled,
                setBatteryAutoRefreshEnabled)
        {
        }

        internal ApplicationSettingsWindow(
            Func<bool> readStartupEnabled,
            Func<string> readStartupStatus,
            Action<bool> setStartupEnabled,
            Func<string> readAppearanceMode,
            Action<string> setAppearanceMode,
            Func<bool> readBatteryAutoRefreshEnabled,
            Action<bool> setBatteryAutoRefreshEnabled)
        {
            _readStartupEnabled = Require(readStartupEnabled, "readStartupEnabled");
            _readStartupStatus = Require(readStartupStatus, "readStartupStatus");
            _setStartupEnabled = Require(setStartupEnabled, "setStartupEnabled");
            _readAppearanceMode = Require(readAppearanceMode, "readAppearanceMode");
            _setAppearanceMode = Require(setAppearanceMode, "setAppearanceMode");
            _readBatteryAutoRefreshEnabled =
                Require(readBatteryAutoRefreshEnabled, "readBatteryAutoRefreshEnabled");
            _setBatteryAutoRefreshEnabled =
                Require(setBatteryAutoRefreshEnabled, "setBatteryAutoRefreshEnabled");
            ColorEditorApply = delegate(string mode, string color)
            {
                DriverTheme.SetBaseColor(mode, color, true);
            };

            Title = "设置";
            double workWidth = Math.Max(760, SystemParameters.WorkArea.Width - 32);
            double workHeight = Math.Max(520, SystemParameters.WorkArea.Height - 32);
            Width = Math.Min(980, workWidth);
            Height = Math.Min(720, workHeight);
            MinWidth = Math.Min(760, Width);
            MinHeight = Math.Min(520, Height);
            ResizeMode = ResizeMode.CanResize;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            UseLayoutRounding = true;
            SnapsToDevicePixels = true;
            DriverTheme.Apply(this);

            Grid root = new Grid { Margin = new Thickness(24) };
            _settingsRoot = root;
            _windowRoot = new Grid { ClipToBounds = true };
            _windowRoot.Children.Add(root);
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            root.Children.Add(CreateBackButton());

            Grid body = new Grid { Margin = new Thickness(0, 24, 0, 0) };
            body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(200) });
            body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(62) });
            body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            Grid.SetRow(body, 1);
            root.Children.Add(body);

            StackPanel navigation = new StackPanel { Width = 200, VerticalAlignment = VerticalAlignment.Top };
            _systemNavigation = CreateNavigationButton("系统");
            _appearanceNavigation = CreateNavigationButton("外观");
            _aboutNavigation = CreateNavigationButton("关于");
            navigation.Children.Add(_systemNavigation);
            navigation.Children.Add(_appearanceNavigation);
            navigation.Children.Add(_aboutNavigation);
            Grid.SetColumn(navigation, 0);
            body.Children.Add(navigation);

            SettingsColumnsPanel content = new SettingsColumnsPanel();
            _systemSection = BuildSystemSection(
                out _startupToggle,
                out _batteryRefreshToggle,
                out _startupStatus,
                out _batteryRefreshStatus);
            _appearanceSection = BuildAppearanceSection();
            _aboutSection = BuildAboutSection();
            content.Children.Add(_systemSection);
            content.Children.Add(_appearanceSection);
            content.Children.Add(_aboutSection);
            _contentScroll = new ScrollViewer
            {
                Content = content,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Padding = new Thickness(0, 0, 8, 48)
            };
            _sectionScrollTimer = new DispatcherTimer(DispatcherPriority.Render)
            {
                Interval = TimeSpan.FromMilliseconds(16)
            };
            _sectionScrollTimer.Tick += OnSectionScrollTick;
            _colorApplyTimer = new DispatcherTimer(DispatcherPriority.Background)
            {
                Interval = TimeSpan.FromMilliseconds(300)
            };
            _colorApplyTimer.Tick += delegate { ApplyPendingEditorColor(); };
            Grid.SetColumn(_contentScroll, 2);
            body.Children.Add(_contentScroll);

            _systemNavigation.Click += delegate { NavigateTo(_systemSection, _systemNavigation); };
            _appearanceNavigation.Click += delegate { NavigateTo(_appearanceSection, _appearanceNavigation); };
            _aboutNavigation.Click += delegate { NavigateTo(_aboutSection, _aboutNavigation); };
            _contentScroll.ScrollChanged += OnContentScrollChanged;
            _contentScroll.PreviewMouseWheel += delegate { StopSectionScroll(); };
            _contentScroll.PreviewMouseDown += delegate { StopSectionScroll(); };
            _startupToggle.Checked += delegate { UpdateStartup(true); };
            _startupToggle.Unchecked += delegate { UpdateStartup(false); };
            _batteryRefreshToggle.Checked += delegate { UpdateBatteryRefresh(true); };
            _batteryRefreshToggle.Unchecked += delegate { UpdateBatteryRefresh(false); };
            DriverTheme.AppearanceChanged += OnThemeChanged;
            _windowRoot.SizeChanged += delegate { UpdateDrawerSize(); };
            PreviewKeyDown += delegate(object sender, KeyEventArgs args)
            {
                if (_drawerOverlay == null || args.Key != Key.Escape) return;
                args.Handled = true;
                CloseColorEditor();
            };
            Unloaded += delegate { RemoveColorEditor(); };
            RefreshAppearanceChoices();
            Loaded += delegate { RefreshValues(); RevealVisibleSections(); };
            Closed += delegate
            {
                DriverTheme.AppearanceChanged -= OnThemeChanged;
                StopSectionScroll();
                RemoveColorEditor();
            };

            Content = _windowRoot;
            SetActiveNavigation(_systemNavigation);
            RefreshValues();
        }

        private static T Require<T>(T value, string parameterName) where T : class
        {
            if (value == null) throw new ArgumentNullException(parameterName);
            return value;
        }

        private Button CreateBackButton()
        {
            StackPanel label = new StackPanel { Orientation = Orientation.Horizontal };
            label.Children.Add(DriverTheme.Icon("\uE72B", 14));
            label.Children.Add(new TextBlock
            {
                Text = "返回", FontSize = 14, VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(6, 0, 0, 0)
            });
            Button button = new Button
            {
                Content = label, HorizontalAlignment = HorizontalAlignment.Left,
                MinWidth = 68, MinHeight = 32, Padding = new Thickness(8, 4, 8, 4),
                Background = Brushes.Transparent, BorderThickness = new Thickness(0),
                Foreground = DriverTheme.Secondary
            };
            AutomationProperties.SetName(button, "返回");
            button.Click += delegate { Close(); };
            return button;
        }

        private static Button CreateNavigationButton(string text)
        {
            Button button = new Button
            {
                Content = new TextBlock
                {
                    Text = text, FontSize = 14, LineHeight = 28,
                    VerticalAlignment = VerticalAlignment.Center
                },
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Left,
                MinHeight = 36, Padding = new Thickness(14, 4, 14, 4),
                Margin = new Thickness(0, 2, 0, 2), Background = Brushes.Transparent,
                Foreground = DriverTheme.Text, BorderThickness = new Thickness(0),
                FontSize = 14
            };
            ControlTemplate template = new ControlTemplate(typeof(Button));
            FrameworkElementFactory chrome = new FrameworkElementFactory(typeof(Border));
            chrome.Name = "SettingsNavigationChrome";
            chrome.SetValue(Border.CornerRadiusProperty, new CornerRadius(6));
            chrome.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
            chrome.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Control.PaddingProperty));
            chrome.SetValue(TextBlock.ForegroundProperty, new TemplateBindingExtension(Control.ForegroundProperty));
            FrameworkElementFactory presenter = new FrameworkElementFactory(typeof(ContentPresenter));
            presenter.SetValue(FrameworkElement.HorizontalAlignmentProperty,
                new TemplateBindingExtension(Control.HorizontalContentAlignmentProperty));
            presenter.SetValue(FrameworkElement.VerticalAlignmentProperty,
                new TemplateBindingExtension(Control.VerticalContentAlignmentProperty));
            chrome.AppendChild(presenter);
            template.VisualTree = chrome;
            MultiTrigger hover = new MultiTrigger();
            hover.Conditions.Add(new Condition { Property = Selector.IsSelectedProperty, Value = false });
            hover.Conditions.Add(new Condition { Property = UIElement.IsMouseOverProperty, Value = true });
            hover.Setters.Add(new Setter(Border.BackgroundProperty, DriverTheme.Fill, chrome.Name));
            template.Triggers.Add(hover);
            button.Template = template;
            AutomationProperties.SetName(button, "设置：" + text);
            return button;
        }

        private FrameworkElement BuildSystemSection(
            out ToggleButton startupToggle,
            out ToggleButton batteryRefreshToggle,
            out TextBlock startupStatus,
            out TextBlock batteryRefreshStatus)
        {
            StackPanel section = new StackPanel();
            section.Children.Add(CreateSectionHeading("系统"));
            startupToggle = DriverTheme.BinarySwitch(false, "开机自启动");
            startupToggle.Margin = new Thickness(16, 2, 0, 0);
            AutomationProperties.SetName(startupToggle, "开机自启动");
            startupStatus = new TextBlock
            {
                FontSize = 12, LineHeight = 20, Foreground = DriverTheme.Secondary60,
                TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0)
            };
            FrameworkElement startupRow = CreateOptionRow(
                "开机自启动", "Windows 用户登录时启动 PulseDrive。", startupToggle, startupStatus);
            section.Children.Add(startupRow);
            _systemRows.Add(startupRow);
            section.Children.Add(CreateSeparator());

            batteryRefreshToggle = DriverTheme.BinarySwitch(false, "托盘电量自动刷新");
            batteryRefreshToggle.Margin = new Thickness(16, 2, 0, 0);
            AutomationProperties.SetName(batteryRefreshToggle, "托盘电量自动刷新");
            batteryRefreshStatus = new TextBlock
            {
                FontSize = 12, LineHeight = 20, TextWrapping = TextWrapping.Wrap,
                Foreground = DriverTheme.Orange, Margin = new Thickness(0, 8, 0, 0),
                Visibility = Visibility.Collapsed
            };
            FrameworkElement batteryRow = CreateOptionRow(
                "托盘电量自动刷新", "按 2 分钟间隔刷新已连接设备的电量状态。",
                batteryRefreshToggle, batteryRefreshStatus);
            section.Children.Add(batteryRow);
            _systemRows.Add(batteryRow);
            section.Children.Add(CreateSeparator());

            FrameworkElement closeRow = CreateReadOnlyRow(
                "关闭主窗口", "系统托盘可用时隐藏到托盘；托盘菜单提供退出操作。",
                "由系统托盘状态决定");
            section.Children.Add(closeRow);
            _systemRows.Add(closeRow);
            return section;
        }

        private FrameworkElement BuildAppearanceSection()
        {
            StackPanel section = new StackPanel();
            section.Children.Add(CreateSectionHeading("外观"));
            _appearanceStatus = new TextBlock
            {
                FontSize = 12, LineHeight = 20, Foreground = DriverTheme.Orange,
                TextWrapping = TextWrapping.Wrap, Visibility = Visibility.Collapsed,
                Margin = new Thickness(0, 0, 0, 8)
            };
            section.Children.Add(_appearanceStatus);
            FrameworkElement modeRow = CreateAppearanceModeRow();
            section.Children.Add(modeRow);
            _appearanceRows.Add(modeRow);
            section.Children.Add(CreateSeparator());
            FrameworkElement lightColorRow = BuildColorEditorRow("浅色基色", "light");
            FrameworkElement darkColorRow = CreateColorEditorRow("深色基色", "dark");
            section.Children.Add(lightColorRow);
            section.Children.Add(darkColorRow);
            _appearanceRows.Add(lightColorRow);
            _appearanceRows.Add(darkColorRow);
            return section;
        }

        private FrameworkElement CreateAppearanceModeRow()
        {
            Grid row = new Grid { MinHeight = 64, Margin = new Thickness(0, 4, 0, 12) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            StackPanel text = new StackPanel { Margin = new Thickness(0, 0, 20, 0) };
            text.Children.Add(new TextBlock
            {
                Text = "主题", FontSize = 14, LineHeight = 22, Foreground = DriverTheme.Text
            });
            text.Children.Add(new TextBlock
            {
                Text = "浅色、深色或跟随 Windows 设置。", FontSize = 12, LineHeight = 20,
                Foreground = DriverTheme.Secondary60, Margin = new Thickness(0, 4, 0, 0),
                TextWrapping = TextWrapping.Wrap
            });
            row.Children.Add(text);
            Grid choices = new Grid
            {
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Right, MinWidth = 246
            };
            string[] labels = { "浅色", "深色", "跟随系统" };
            string[] values = { "light", "dark", "system" };
            choices.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(70) });
            choices.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(70) });
            choices.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(106) });
            for (int index = 0; index < labels.Length; index++)
            {
                int selectedIndex = index;
                Button choice = new Button
                {
                    Content = new TextBlock
                    {
                        Text = labels[index], FontSize = 14, LineHeight = 22,
                        VerticalAlignment = VerticalAlignment.Center
                    },
                    Height = 32, MinHeight = 32,
                    Padding = new Thickness(8, 4, 8, 4),
                    Margin = new Thickness(index == 0 ? 0 : -1, 0, 0, 0),
                    BorderThickness = new Thickness(1), FontSize = 14
                };
                AutomationProperties.SetName(choice, "主题：" + labels[index]);
                choice.Click += delegate { SelectAppearance(values[selectedIndex]); };
                _appearanceButtons.Add(choice);
                Grid.SetColumn(choice, index);
                choices.Children.Add(choice);
            }
            Grid.SetColumn(choices, 1);
            row.Children.Add(choices);
            return row;
        }

        private FrameworkElement BuildColorEditorRow(string title, string mode)
        {
            Grid row = new Grid { MinHeight = 56, Margin = new Thickness(0, 4, 0, 12) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            StackPanel text = new StackPanel { Margin = new Thickness(0, 0, 20, 0) };
            text.Children.Add(new TextBlock
            {
                Text = title, FontSize = 14, LineHeight = 22, Foreground = DriverTheme.Text
            });
            text.Children.Add(new TextBlock
            {
                Text = "自定义文字、边框和品牌基色，不改变页面底色。",
                FontSize = 12, LineHeight = 20, Foreground = DriverTheme.Secondary60,
                Margin = new Thickness(0, 4, 0, 0), TextWrapping = TextWrapping.Wrap
            });
            Button edit = new Button
            {
                Content = "编辑", MinWidth = 72, Height = 32, Padding = new Thickness(10, 4, 10, 4)
            };
            AutomationProperties.SetName(edit, "编辑" + title);
            edit.Click += delegate { ShowColorEditor(mode, title); };
            Grid.SetColumn(edit, 1);
            row.Children.Add(text);
            row.Children.Add(edit);
            return row;
        }

        private FrameworkElement CreateColorEditorRow(string title, string mode)
        {
            return BuildColorEditorRow(title, mode);
        }

        private void ShowColorEditor(string mode, string title)
        {
            RemoveColorEditor();
            _editingColorMode = mode;
            _colorValueMode = "RGB";
            _focusBeforeDrawer = Keyboard.FocusedElement;
            string current = DriverTheme.GetBaseColor(mode);
            _drawerOverlay = new Grid { ClipToBounds = true };
            AutomationProperties.SetAutomationId(_drawerOverlay, "SettingsThemeDrawerOverlay");
            _drawerMask = new Border
            {
                Background = new SolidColorBrush(Color.FromArgb(178, 0, 0, 0)),
                Cursor = Cursors.Arrow
            };
            AutomationProperties.SetAutomationId(_drawerMask, "SettingsThemeDrawerMask");
            _drawerMask.MouseLeftButtonDown += delegate(object sender, MouseButtonEventArgs args)
            {
                args.Handled = true;
                CloseColorEditor();
            };
            _drawerOverlay.Children.Add(_drawerMask);
            _drawerTranslation = new TranslateTransform();
            _drawerContent = new StackPanel
            {
                MaxWidth = 374,
                HorizontalAlignment = HorizontalAlignment.Left
            };
            ScrollViewer scroll = new ScrollViewer
            {
                Content = _drawerContent,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto
            };
            _themeDrawer = new Border
            {
                Background = DriverTheme.ModalSurface,
                Padding = new Thickness(22, 24, 22, 24),
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Stretch,
                Width = 418,
                RenderTransform = _drawerTranslation,
                Child = scroll,
                Effect = new DropShadowEffect
                {
                    Color = Colors.Black, BlurRadius = 24, ShadowDepth = 8,
                    Direction = 180, Opacity = DriverTheme.IsDarkAppearance ? 0.35 : 0.18
                }
            };
            AutomationProperties.SetAutomationId(_themeDrawer, "SettingsThemeDrawer");
            _drawerOverlay.Children.Add(_themeDrawer);
            Grid heading = new Grid { Margin = new Thickness(0, 0, 0, 2) };
            heading.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            heading.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            heading.Children.Add(new TextBlock
            {
                Text = "主题色", FontSize = 18, FontWeight = FontWeights.SemiBold,
                LineHeight = 24, VerticalAlignment = VerticalAlignment.Center
            });
            Button close = DriverTheme.IconButton("\uE8BB", "关闭主题色");
            close.Width = 28;
            close.Height = 28;
            close.MinWidth = 28;
            close.MinHeight = 28;
            close.HorizontalAlignment = HorizontalAlignment.Right;
            close.VerticalAlignment = VerticalAlignment.Center;
            AutomationProperties.SetName(close, "关闭主题色");
            AutomationProperties.SetAutomationId(close, "SettingsThemeDrawerClose");
            close.Click += delegate { CloseColorEditor(); };
            Grid.SetColumn(close, 1);
            heading.Children.Add(close);
            _drawerContent.Children.Add(heading);

            StackPanel modeSection = new StackPanel { Margin = new Thickness(0, 18, 0, 0) };
            modeSection.Children.Add(CreateDrawerLabel("主题模式"));
            Grid modes = new Grid { Width = 230, Height = 30, HorizontalAlignment = HorizontalAlignment.Left };
            _drawerAppearanceButtons.Clear();
            string[] labels = { "浅色", "深色", "跟随系统" };
            string[] values = { "light", "dark", "system" };
            for (int index = 0; index < values.Length; index++)
            {
                modes.ColumnDefinitions.Add(new ColumnDefinition());
                string value = values[index];
                Button choice = new Button
                {
                    Content = labels[index], Height = 30, MinHeight = 30,
                    Padding = new Thickness(4, 2, 4, 2),
                    Margin = new Thickness(index == 0 ? 0 : -1, 0, 0, 0),
                    BorderThickness = new Thickness(1), FontSize = 12
                };
                AutomationProperties.SetName(choice, "主题：" + labels[index]);
                AutomationProperties.SetAutomationId(choice, "SettingsDrawerTheme-" + value);
                choice.Click += delegate
                {
                    _colorApplyTimer.Stop();
                    SelectAppearance(value);
                    if (_drawerOverlay == null) return;
                    _editingColorMode = DriverTheme.IsDarkAppearance ? "dark" : "light";
                    UpdateColorEditorPreview(DriverTheme.GetBaseColor(_editingColorMode));
                };
                Grid.SetColumn(choice, index);
                modes.Children.Add(choice);
                _drawerAppearanceButtons.Add(choice);
            }
            modeSection.Children.Add(modes);
            _drawerContent.Children.Add(modeSection);

            StackPanel colorSection = new StackPanel { Margin = new Thickness(0, 24, 0, 0) };
            Grid labelRow = new Grid { Margin = new Thickness(0, 0, 0, 10) };
            labelRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            labelRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            _colorLabel = CreateDrawerLabel(String.Empty);
            _colorLabel.Margin = new Thickness(0);
            labelRow.Children.Add(_colorLabel);
            TextBlock help = new TextBlock
            {
                Text = "?", FontSize = 10, Foreground = DriverTheme.Secondary60,
                TextAlignment = TextAlignment.Center, VerticalAlignment = VerticalAlignment.Center
            };
            Border helpBorder = new Border
            {
                Width = 12, Height = 12, CornerRadius = new CornerRadius(6),
                BorderBrush = DriverTheme.Secondary60, BorderThickness = new Thickness(1),
                Margin = new Thickness(4, 0, 0, 0), Child = help,
                ToolTip = "文字、边框和品牌颜色"
            };
            Grid.SetColumn(helpBorder, 1);
            labelRow.Children.Add(helpBorder);
            colorSection.Children.Add(labelRow);
            colorSection.Children.Add(BuildColorPicker(current));
            _colorStatus = new TextBlock
            {
                FontSize = 12, LineHeight = 20, Foreground = DriverTheme.Orange,
                Margin = new Thickness(0, 8, 0, 0), TextWrapping = TextWrapping.Wrap,
                Visibility = Visibility.Collapsed
            };
            AutomationProperties.SetAutomationId(_colorStatus, "SettingsThemeColorStatus");
            colorSection.Children.Add(_colorStatus);
            _drawerContent.Children.Add(colorSection);
            _settingsRoot.IsEnabled = false;
            _windowRoot.Children.Add(_drawerOverlay);
            UpdateDrawerSize();
            UpdateColorEditorPreview(current);
            RefreshAppearanceChoices();
            RefreshDrawerAppearanceChoices();
            Border openingDrawer = _themeDrawer;
            _themeDrawer.Loaded += delegate
            {
                if (!ReferenceEquals(_themeDrawer, openingDrawer)) return;
                UpdateDrawerSize();
                DriverTheme.TransitionDouble(_drawerMask, UIElement.OpacityProperty, 0, 0, false, false);
                DriverTheme.TransitionDouble(_drawerMask, UIElement.OpacityProperty, 1, 200, true, false);
                DriverTheme.TransitionThemeDrawer(_themeDrawer, _drawerTranslation, true, null);
                if (_rgbFields != null) _rgbFields[0].Focus();
            };
        }

        private Grid BuildColorPicker(string color)
        {
            Grid picker = new Grid { HorizontalAlignment = HorizontalAlignment.Left, Width = 374 };
            picker.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            picker.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            Grid top = new Grid();
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(296) });
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(73) });
            _colorValueRow = new Grid { Height = 30, HorizontalAlignment = HorizontalAlignment.Left };
            _colorValueRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(88) });
            _colorValueRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(10) });
            _colorValueRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(198) });
            Grid format = new Grid { Height = 30, Width = 88 };
            format.ColumnDefinitions.Add(new ColumnDefinition());
            format.ColumnDefinitions.Add(new ColumnDefinition());
            _hexModeButton = CreateColorFormatButton("HEX", 0, format);
            _rgbModeButton = CreateColorFormatButton("RGB", 1, format);
            _colorValueRow.Children.Add(format);
            _hexValuePanel = new Grid { Width = 190, Height = 30, HorizontalAlignment = HorizontalAlignment.Left };
            _hexField = new TextBox
            {
                Height = 30, Padding = new Thickness(8, 4, 8, 4), FontSize = 12,
                MaxLength = 7
            };
            AutomationProperties.SetName(_hexField, "十六进制颜色");
            AutomationProperties.SetAutomationId(_hexField, "SettingsThemeColorHex");
            _hexField.LostKeyboardFocus += delegate { CommitHexColor(); };
            _hexField.KeyDown += delegate(object sender, KeyEventArgs args)
            {
                if (args.Key != Key.Enter) return;
                args.Handled = true;
                CommitHexColor();
            };
            _hexValuePanel.Children.Add(_hexField);
            Grid.SetColumn(_hexValuePanel, 2);
            _colorValueRow.Children.Add(_hexValuePanel);
            _rgbValuePanel = new Grid
            {
                Width = 198, Height = 30, Background = DriverTheme.Fill,
                HorizontalAlignment = HorizontalAlignment.Left
            };
            _rgbFields = new TextBox[3];
            string[] channels = { "R", "G", "B" };
            for (int index = 0; index < 3; index++)
            {
                int channel = index;
                _rgbValuePanel.ColumnDefinitions.Add(new ColumnDefinition());
                Grid group = new Grid { Margin = new Thickness(index == 0 ? 6 : 2, 3, 4, 3) };
                group.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(10) });
                group.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                group.Children.Add(new TextBlock
                {
                    Text = channels[index], FontSize = 12, Foreground = DriverTheme.Secondary60,
                    VerticalAlignment = VerticalAlignment.Center
                });
                TextBox field = new TextBox
                {
                    Height = 24, MinHeight = 24, Padding = new Thickness(2, 2, 2, 2),
                    FontSize = 12, TextAlignment = TextAlignment.Center, MaxLength = 8
                };
                AutomationProperties.SetName(field, channels[index] + " 颜色值");
                AutomationProperties.SetAutomationId(field, "SettingsThemeColor" + channels[index]);
                field.LostKeyboardFocus += delegate { CommitRgbColor(channel); };
                field.KeyDown += delegate(object sender, KeyEventArgs args)
                {
                    if (args.Key != Key.Enter) return;
                    args.Handled = true;
                    CommitRgbColor(channel);
                };
                _rgbFields[index] = field;
                Grid.SetColumn(field, 1);
                group.Children.Add(field);
                Grid.SetColumn(group, index);
                _rgbValuePanel.Children.Add(group);
            }
            Grid.SetColumn(_rgbValuePanel, 2);
            _colorValueRow.Children.Add(_rgbValuePanel);
            top.Children.Add(_colorValueRow);
            Button reset = new Button
            {
                Content = "重置", Width = 73, Height = 30, MinHeight = 30,
                Padding = new Thickness(4, 2, 4, 2), FontSize = 14
            };
            AutomationProperties.SetAutomationId(reset, "SettingsThemeColorReset");
            reset.Click += delegate { ResetEditorColors(); };
            Grid.SetColumn(reset, 2);
            top.Children.Add(reset);
            picker.Children.Add(top);

            Grid palette = new Grid
            {
                HorizontalAlignment = HorizontalAlignment.Left,
                Margin = new Thickness(0, 18, 0, 0)
            };
            palette.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(185) });
            palette.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(34) });
            palette.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            StackPanel controls = new StackPanel { Width = 185 };
            _colorWheel = new ThemeColorControl(false) { Width = 185, Height = 185 };
            _valueSlider = new ThemeColorControl(true)
            {
                Width = 185, Height = 24, Margin = new Thickness(0, 12, 0, 0)
            };
            AutomationProperties.SetName(_colorWheel, "色相与饱和度");
            AutomationProperties.SetAutomationId(_colorWheel, "SettingsThemeColorWheel");
            AutomationProperties.SetHelpText(_colorWheel, "左右调整色相，上下调整饱和度。");
            AutomationProperties.SetName(_valueSlider, "颜色亮度");
            AutomationProperties.SetAutomationId(_valueSlider, "SettingsThemeColorValue");
            AutomationProperties.SetHelpText(_valueSlider, "方向键调整亮度。");
            _colorWheel.ColorChanged += OnColorControlChanged;
            _valueSlider.ColorChanged += OnColorControlChanged;
            controls.Children.Add(_colorWheel);
            controls.Children.Add(_valueSlider);
            palette.Children.Add(controls);
            Grid swatches = new Grid { Margin = new Thickness(8) };
            swatches.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(18) });
            swatches.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(14) });
            swatches.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(18) });
            string[] colors =
            {
                "#F5222D", "#1677FF", "#FA8C16", "#722ED1", "#FADB14", "#EB2F96",
                "#8BBB11", "#37FF00", "#52C41A", "#FFFFFF", "#13C2C2", "#000000"
            };
            _presetButtons.Clear();
            for (int index = 0; index < colors.Length; index++)
            {
                if (index % 2 == 0)
                {
                    if (index > 0) swatches.RowDefinitions.Add(new RowDefinition { Height = new GridLength(12) });
                    swatches.RowDefinitions.Add(new RowDefinition { Height = new GridLength(18) });
                }
                string preset = colors[index];
                Button swatch = CreatePresetSwatch(preset);
                AutomationProperties.SetAutomationId(swatch, "SettingsThemeColorPreset" + index);
                swatch.Click += delegate
                {
                    UpdateColorEditorPreview(preset);
                    QueueEditorColor();
                };
                Grid.SetColumn(swatch, index % 2 == 0 ? 0 : 2);
                Grid.SetRow(swatch, (index / 2) * 2);
                swatches.Children.Add(swatch);
                _presetButtons.Add(swatch);
            }
            Grid.SetColumn(swatches, 2);
            palette.Children.Add(swatches);
            Grid.SetRow(palette, 1);
            picker.Children.Add(palette);
            UpdateColorFormat();
            return picker;
        }

        private void UpdateColorEditorPreview(string value)
        {
            try
            {
                Color color = ParseColor(value);
                ThemeColorControl.RgbToHsv(color, ref _editorHue, out _editorSaturation, out _editorValue);
                SynchronizeColorEditor();
            }
            catch (Exception error)
            {
                ShowColorError(error.Message);
            }
        }

        private void ApplyColorEditor()
        {
            CommitHexColor();
        }

        private static TextBlock CreateDrawerLabel(string text)
        {
            return new TextBlock
            {
                Text = text, FontSize = 12, LineHeight = 18,
                Foreground = DriverTheme.Secondary60, Margin = new Thickness(0, 0, 0, 10)
            };
        }

        private Button CreateColorFormatButton(string mode, int column, Grid parent)
        {
            Button button = new Button
            {
                Content = mode, Height = 30, MinHeight = 30, FontSize = 12,
                Padding = new Thickness(2), BorderThickness = new Thickness(1),
                Margin = new Thickness(column == 0 ? 0 : -1, 0, 0, 0)
            };
            AutomationProperties.SetName(button, "颜色格式：" + mode);
            AutomationProperties.SetAutomationId(button, "SettingsThemeColorFormat" + mode);
            button.Click += delegate
            {
                _colorValueMode = mode;
                UpdateColorFormat();
            };
            Grid.SetColumn(button, column);
            parent.Children.Add(button);
            return button;
        }

        private static Button CreatePresetSwatch(string color)
        {
            FrameworkElementFactory face = new FrameworkElementFactory(typeof(Border));
            face.SetValue(Border.BackgroundProperty, BrushFromHex(color));
            face.SetValue(Border.BorderBrushProperty, new SolidColorBrush(Color.FromArgb(102, 255, 255, 255)));
            face.SetValue(Border.BorderThicknessProperty, new Thickness(2));
            face.SetValue(Border.CornerRadiusProperty, new CornerRadius(4));
            Button swatch = new Button
            {
                Width = 18, Height = 18, MinWidth = 18, MinHeight = 18,
                Padding = new Thickness(0), ToolTip = color,
                Template = new ControlTemplate(typeof(Button)) { VisualTree = face },
                RenderTransformOrigin = new Point(0.5, 0.5),
                RenderTransform = new ScaleTransform(1, 1)
            };
            AutomationProperties.SetName(swatch, "预设颜色 " + color);
            ScaleTransform scale = (ScaleTransform)swatch.RenderTransform;
            swatch.MouseEnter += delegate
            {
                DriverTheme.TransitionDouble(scale, ScaleTransform.ScaleXProperty, 1.1, 150, true, false);
                DriverTheme.TransitionDouble(scale, ScaleTransform.ScaleYProperty, 1.1, 150, true, false);
            };
            swatch.MouseLeave += delegate
            {
                DriverTheme.TransitionDouble(scale, ScaleTransform.ScaleXProperty, 1, 150, true, false);
                DriverTheme.TransitionDouble(scale, ScaleTransform.ScaleYProperty, 1, 150, true, false);
            };
            swatch.Unloaded += delegate
            {
                scale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
                scale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
                scale.ScaleX = scale.ScaleY = 1;
            };
            return swatch;
        }

        private void UpdateColorFormat()
        {
            if (_hexModeButton == null || _rgbModeButton == null) return;
            bool hex = _colorValueMode == "HEX";
            _hexValuePanel.Visibility = hex ? Visibility.Visible : Visibility.Collapsed;
            _rgbValuePanel.Visibility = hex ? Visibility.Collapsed : Visibility.Visible;
            Button[] buttons = { _hexModeButton, _rgbModeButton };
            for (int index = 0; index < buttons.Length; index++)
            {
                bool selected = index == (hex ? 0 : 1);
                buttons[index].Background = selected ? Brushes.White : DriverTheme.Fill;
                buttons[index].Foreground = selected
                    ? new SolidColorBrush(Color.FromRgb(31, 31, 31)) : DriverTheme.Secondary60;
                buttons[index].BorderBrush = DriverTheme.Line;
            }
        }

        private void RefreshDrawerAppearanceChoices()
        {
            if (_drawerAppearanceButtons.Count == 0) return;
            string selected;
            try { selected = _readAppearanceMode(); }
            catch { selected = "light"; }
            string[] values = { "light", "dark", "system" };
            for (int index = 0; index < _drawerAppearanceButtons.Count; index++)
            {
                bool active = String.Equals(selected, values[index], StringComparison.Ordinal);
                Button button = _drawerAppearanceButtons[index];
                button.Background = active ? DriverTheme.Accent : DriverTheme.Fill;
                button.Foreground = active ? DriverTheme.OnAccent : DriverTheme.Secondary;
                button.BorderBrush = active ? DriverTheme.Accent : DriverTheme.Line;
                button.FontWeight = active ? FontWeights.SemiBold : FontWeights.Normal;
            }
        }

        private void SynchronizeColorEditor()
        {
            _updatingColorEditor = true;
            try
            {
                Color color = ThemeColorControl.HsvToRgb(_editorHue, _editorSaturation, _editorValue);
                if (_colorWheel != null) _colorWheel.SetHsv(_editorHue, _editorSaturation, _editorValue);
                if (_valueSlider != null) _valueSlider.SetHsv(_editorHue, _editorSaturation, _editorValue);
                if (_hexField != null) _hexField.Text = ColorText(color);
                if (_rgbFields != null)
                {
                    _rgbFields[0].Text = color.R.ToString(CultureInfo.InvariantCulture);
                    _rgbFields[1].Text = color.G.ToString(CultureInfo.InvariantCulture);
                    _rgbFields[2].Text = color.B.ToString(CultureInfo.InvariantCulture);
                }
                if (_colorLabel != null)
                    _colorLabel.Text = (_editingColorMode == "dark" ? "深色" : "浅色") + "文字颜色";
                ShowColorError(null);
            }
            finally { _updatingColorEditor = false; }
        }

        private void OnColorControlChanged(object sender, EventArgs args)
        {
            if (_updatingColorEditor || _drawerClosing) return;
            ThemeColorControl control = (ThemeColorControl)sender;
            _editorHue = control.Hue;
            _editorSaturation = control.Saturation;
            _editorValue = control.Value;
            SynchronizeColorEditor();
            QueueEditorColor();
        }

        private void CommitHexColor()
        {
            if (_updatingColorEditor || _drawerClosing || _hexField == null) return;
            try
            {
                Color color = ParseColor(_hexField.Text);
                ThemeColorControl.RgbToHsv(color, ref _editorHue, out _editorSaturation, out _editorValue);
                SynchronizeColorEditor();
                QueueEditorColor();
            }
            catch
            {
                SynchronizeColorEditor();
                ShowColorError("请输入六位十六进制颜色。");
            }
        }

        private void CommitRgbColor(int channel)
        {
            if (_updatingColorEditor || _drawerClosing || _rgbFields == null) return;
            int parsed;
            if (!Int32.TryParse(_rgbFields[channel].Text, NumberStyles.Integer,
                CultureInfo.InvariantCulture, out parsed))
            {
                SynchronizeColorEditor();
                ShowColorError("颜色值应为 0 到 255 的整数。");
                return;
            }
            Color color = ThemeColorControl.HsvToRgb(_editorHue, _editorSaturation, _editorValue);
            byte value = (byte)Math.Max(0, Math.Min(255, parsed));
            if (channel == 0) color.R = value;
            else if (channel == 1) color.G = value;
            else color.B = value;
            ThemeColorControl.RgbToHsv(color, ref _editorHue, out _editorSaturation, out _editorValue);
            SynchronizeColorEditor();
            QueueEditorColor();
        }

        private void QueueEditorColor()
        {
            if (_drawerOverlay == null || _drawerClosing) return;
            _pendingColorMode = _editingColorMode;
            _pendingColor = ThemeColorControl.HsvToRgb(_editorHue, _editorSaturation, _editorValue);
            _colorApplyTimer.Stop();
            _colorApplyTimer.Start();
        }

        private void ApplyPendingEditorColor()
        {
            _colorApplyTimer.Stop();
            if (_drawerOverlay == null || _drawerClosing || String.IsNullOrEmpty(_pendingColorMode)) return;
            try
            {
                ColorEditorApply(_pendingColorMode, ColorText(_pendingColor));
                ShowColorError(null);
            }
            catch (Exception error) { ShowColorError("保存主题色失败 · " + error.Message); }
        }

        private void ResetEditorColors()
        {
            _colorApplyTimer.Stop();
            try
            {
                ColorEditorApply("light", "#000000");
                ColorEditorApply("dark", "#FFFFFF");
                UpdateColorEditorPreview(_editingColorMode == "dark" ? "#FFFFFF" : "#000000");
            }
            catch (Exception error) { ShowColorError("重置主题色失败 · " + error.Message); }
        }

        private void ShowColorError(string message)
        {
            if (_colorStatus == null) return;
            _colorStatus.Text = message ?? String.Empty;
            _colorStatus.Visibility = String.IsNullOrEmpty(message) ? Visibility.Collapsed : Visibility.Visible;
        }

        private void UpdateDrawerSize()
        {
            if (_themeDrawer == null) return;
            double available = _windowRoot.ActualWidth > 0 ? _windowRoot.ActualWidth : Width;
            double preferred = Math.Min(440, available * 0.42);
            // The fixed official editor needs 374px plus drawer padding to remain usable.
            _themeDrawer.Width = Math.Max(Math.Min(418, available), preferred);
            _drawerContent.Width = Math.Max(0, Math.Min(374, _themeDrawer.Width - 44));
        }

        private void CloseColorEditor()
        {
            if (_drawerOverlay == null || _drawerClosing) return;
            _drawerClosing = true;
            _colorApplyTimer.Stop();
            if (_colorWheel != null) _colorWheel.EndInput();
            if (_valueSlider != null) _valueSlider.EndInput();
            Border closing = _themeDrawer;
            closing.IsHitTestVisible = false;
            DriverTheme.TransitionDouble(_drawerMask, UIElement.OpacityProperty, 0, 200, true, false);
            DriverTheme.TransitionThemeDrawer(closing, _drawerTranslation, false, delegate
            {
                if (ReferenceEquals(closing, _themeDrawer)) RemoveColorEditor();
            });
        }

        private void RemoveColorEditor()
        {
            _colorApplyTimer.Stop();
            if (_colorWheel != null) _colorWheel.EndInput();
            if (_valueSlider != null) _valueSlider.EndInput();
            if (_drawerOverlay != null) _windowRoot.Children.Remove(_drawerOverlay);
            _drawerOverlay = null;
            _drawerMask = null;
            _themeDrawer = null;
            _drawerTranslation = null;
            _drawerContent = null;
            _colorWheel = null;
            _valueSlider = null;
            _hexField = null;
            _rgbFields = null;
            _colorStatus = null;
            _colorLabel = null;
            _hexModeButton = null;
            _rgbModeButton = null;
            _pendingColorMode = null;
            _drawerAppearanceButtons.Clear();
            _presetButtons.Clear();
            _drawerClosing = false;
            _settingsRoot.IsEnabled = true;
            IInputElement previous = _focusBeforeDrawer;
            _focusBeforeDrawer = null;
            if (IsVisible && previous != null) Keyboard.Focus(previous);
        }

        private static string ColorText(Color color)
        {
            return String.Format(CultureInfo.InvariantCulture, "#{0:X2}{1:X2}{2:X2}",
                color.R, color.G, color.B);
        }

        private static Color ParseColor(string value)
        {
            string text = (value ?? String.Empty).Trim().TrimStart('#');
            if (text.Length != 6) throw new InvalidOperationException("请输入六位十六进制颜色。");
            byte r = Byte.Parse(text.Substring(0, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            byte g = Byte.Parse(text.Substring(2, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            byte b = Byte.Parse(text.Substring(4, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            return Color.FromRgb(r, g, b);
        }

        private static SolidColorBrush BrushFromHex(string value)
        {
            return new SolidColorBrush(ParseColor(value));
        }

        private void SelectAppearance(string mode)
        {
            try
            {
                _setAppearanceMode(mode);
                _appearanceStatus.Text = String.Empty;
                _appearanceStatus.Visibility = Visibility.Collapsed;
            }
            catch (Exception error)
            {
                _appearanceStatus.Text = "保存外观设置失败 · " + error.Message;
                _appearanceStatus.Visibility = Visibility.Visible;
            }
            RefreshAppearanceChoices();
        }

        private void RefreshAppearanceChoices()
        {
            string selected;
            try { selected = _readAppearanceMode(); }
            catch { selected = "light"; }
            string[] values = { "light", "dark", "system" };
            for (int index = 0; index < _appearanceButtons.Count; index++)
            {
                bool active = String.Equals(selected, values[index], StringComparison.Ordinal);
                Button button = _appearanceButtons[index];
                button.Background = active ? DriverTheme.Accent : DriverTheme.Fill;
                button.Foreground = active ? DriverTheme.OnAccent : DriverTheme.Secondary;
                button.BorderBrush = active ? DriverTheme.Accent : DriverTheme.Line;
                button.FontWeight = active ? FontWeights.SemiBold : FontWeights.Normal;
            }
        }

        private void OnThemeChanged()
        {
            DriverTheme.RefreshScopeAppearance(this);
            Background = DriverTheme.Window;
            if (_themeDrawer != null)
            {
                _themeDrawer.Background = DriverTheme.ModalSurface;
                RefreshDrawerAppearanceChoices();
            }
            RefreshAppearanceChoices();
        }

        internal void RefreshAppearance()
        {
            DriverTheme.RefreshScopeAppearance(this);
            Background = DriverTheme.Window;
            if (_themeDrawer != null)
            {
                _themeDrawer.Background = DriverTheme.ModalSurface;
                RefreshDrawerAppearanceChoices();
            }
            RefreshAppearanceChoices();
            SetActiveNavigation(_systemNavigation);
        }

        private FrameworkElement BuildAboutSection()
        {
            StackPanel section = new StackPanel();
            section.Children.Add(CreateSectionHeading("关于"));
            Version version = Assembly.GetExecutingAssembly().GetName().Version;
            string value = version == null ? "版本信息不可用" :
                String.Format("{0}.{1}.{2}.{3}", version.Major, version.Minor,
                    version.Build < 0 ? 0 : version.Build, version.Revision < 0 ? 0 : version.Revision);
            FrameworkElement row = CreateReadOnlyRow("PulseDrive", "当前应用版本", value);
            section.Children.Add(row);
            _aboutRows.Add(row);
            return section;
        }

        private static TextBlock CreateSectionHeading(string text)
        {
            return new TextBlock
            {
                Text = text, FontSize = 16, FontWeight = FontWeights.SemiBold,
                LineHeight = 24, Foreground = DriverTheme.Headline, Margin = new Thickness(0, 0, 0, 16)
            };
        }

        private static FrameworkElement CreateOptionRow(
            string title, string description, ToggleButton toggle, TextBlock status)
        {
            Grid row = new Grid { MinHeight = 58, Margin = new Thickness(0, 4, 0, 12) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            StackPanel text = new StackPanel { Margin = new Thickness(0, 0, 20, 0) };
            text.Children.Add(new TextBlock
            {
                Text = title, FontSize = 14, LineHeight = 22, Foreground = DriverTheme.Text,
                TextWrapping = TextWrapping.Wrap
            });
            text.Children.Add(new TextBlock
            {
                Text = description, FontSize = 12, LineHeight = 20, Foreground = DriverTheme.Secondary60,
                TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0)
            });
            if (status != null) text.Children.Add(status);
            row.Children.Add(text);
            Grid.SetColumn(toggle, 1);
            row.Children.Add(toggle);
            return row;
        }

        private static FrameworkElement CreateReadOnlyRow(string title, string description, string value)
        {
            Grid row = new Grid { MinHeight = 58, Margin = new Thickness(0, 4, 0, 12) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            StackPanel text = new StackPanel { Margin = new Thickness(0, 0, 20, 0) };
            text.Children.Add(new TextBlock { Text = title, FontSize = 14, LineHeight = 22, Foreground = DriverTheme.Text });
            text.Children.Add(new TextBlock
            {
                Text = description, FontSize = 12, LineHeight = 20, Foreground = DriverTheme.Secondary60,
                TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0)
            });
            TextBlock valueText = new TextBlock
            {
                Text = value, FontSize = 12, Foreground = DriverTheme.Secondary,
                VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap,
                MaxWidth = 150, TextAlignment = TextAlignment.Right
            };
            row.Children.Add(text);
            Grid.SetColumn(valueText, 1);
            row.Children.Add(valueText);
            return row;
        }

        private static FrameworkElement CreateSeparator()
        {
            return new Border
            {
                Height = 1, Background = DriverTheme.Line,
                Margin = new Thickness(0, 4, 0, 12)
            };
        }

        private void NavigateTo(FrameworkElement section, Button navigationButton)
        {
            SetActiveNavigation(navigationButton);
            Point position;
            try { position = section.TransformToAncestor(_contentScroll).Transform(new Point(0, 0)); }
            catch (InvalidOperationException) { section.BringIntoView(); return; }
            double target = Math.Max(0, Math.Min(_contentScroll.ScrollableHeight,
                _contentScroll.VerticalOffset + position.Y - 50));
            StopSectionScroll();
            _sectionScrollStart = _contentScroll.VerticalOffset;
            _sectionScrollTarget = target;
            if (Math.Abs(target - _sectionScrollStart) < 0.5) return;
            if (!_contentScroll.IsLoaded || !IsLoaded || !SystemParameters.ClientAreaAnimation)
            {
                _contentScroll.ScrollToVerticalOffset(target);
                return;
            }
            _sectionScrollClock.Restart();
            _sectionScrollTimer.Start();
        }

        private void OnSectionScrollTick(object sender, EventArgs args)
        {
            double progress = Math.Min(1, _sectionScrollClock.Elapsed.TotalMilliseconds / 180);
            double eased = 1 - Math.Pow(1 - progress, 3);
            _contentScroll.ScrollToVerticalOffset(
                _sectionScrollStart + (_sectionScrollTarget - _sectionScrollStart) * eased);
            if (progress >= 1) StopSectionScroll(true);
        }

        private void StopSectionScroll(bool complete = false)
        {
            if (!_sectionScrollTimer.IsEnabled) return;
            _sectionScrollTimer.Stop();
            _sectionScrollClock.Stop();
            if (complete) _contentScroll.ScrollToVerticalOffset(_sectionScrollTarget);
        }

        private void OnContentScrollChanged(object sender, ScrollChangedEventArgs args)
        {
            if (_contentScroll == null || !_contentScroll.IsLoaded) return;
            RevealVisibleSections();
            FrameworkElement selected = _systemSection;
            try
            {
                Point about = _aboutSection.TransformToAncestor(_contentScroll).Transform(new Point(0, 0));
                Point appearance = _appearanceSection.TransformToAncestor(_contentScroll).Transform(new Point(0, 0));
                if (about.Y <= 120) selected = _aboutSection;
                else if (appearance.Y <= 120) selected = _appearanceSection;
            }
            catch (InvalidOperationException) { return; }
            SetActiveNavigation(selected == _systemSection ? _systemNavigation :
                selected == _appearanceSection ? _appearanceNavigation : _aboutNavigation);
        }

        private void SetActiveNavigation(Button selected)
        {
            DriverTheme.SetSettingsNavigationState(_systemNavigation, selected == _systemNavigation);
            DriverTheme.SetSettingsNavigationState(_appearanceNavigation, selected == _appearanceNavigation);
            DriverTheme.SetSettingsNavigationState(_aboutNavigation, selected == _aboutNavigation);
        }

        private void RevealVisibleSections()
        {
            RevealSection(_systemSection, _systemRows, ref _systemRevealed);
            RevealSection(_appearanceSection, _appearanceRows, ref _appearanceRevealed);
            RevealSection(_aboutSection, _aboutRows, ref _aboutRevealed);
        }

        private void RevealSection(
            FrameworkElement section, IList<FrameworkElement> rows, ref bool revealed)
        {
            if (revealed || !_contentScroll.IsLoaded || section.ActualHeight <= 0) return;
            Rect bounds = section.TransformToAncestor(_contentScroll).TransformBounds(
                new Rect(new Point(), section.RenderSize));
            Rect viewport = new Rect(0, 0, _contentScroll.ViewportWidth, _contentScroll.ViewportHeight);
            if (!bounds.IntersectsWith(viewport)) return;
            revealed = true;
            DriverTheme.EnterSettingsSection(section, rows);
        }

        private void UpdateStartup(bool enabled)
        {
            if (_updating) return;
            Exception failure = null;
            try { _setStartupEnabled(enabled); }
            catch (Exception error) { failure = error; }
            RefreshValues();
            if (failure != null)
            {
                _startupStatus.Text = "设置启动项失败 · " + failure.Message;
                _startupStatus.Foreground = DriverTheme.Orange;
            }
        }

        private void UpdateBatteryRefresh(bool enabled)
        {
            if (_updating) return;
            Exception failure = null;
            try { _setBatteryAutoRefreshEnabled(enabled); }
            catch (Exception error) { failure = error; }
            RefreshValues();
            if (failure != null)
            {
                _batteryRefreshStatus.Text = "设置电量刷新失败 · " + failure.Message;
                _batteryRefreshStatus.Visibility = Visibility.Visible;
            }
        }

        private void RefreshValues()
        {
            _updating = true;
            try
            {
                try
                {
                    _startupToggle.IsChecked = _readStartupEnabled();
                    _startupToggle.IsEnabled = true;
                    _startupStatus.Text = SafeRead(_readStartupStatus, "无法读取启动设置");
                    _startupStatus.Foreground = DriverTheme.Secondary60;
                }
                catch (Exception error)
                {
                    _startupToggle.IsEnabled = false;
                    _startupStatus.Text = "读取启动设置失败 · " + error.Message;
                    _startupStatus.Foreground = DriverTheme.Orange;
                }
                try
                {
                    _batteryRefreshToggle.IsChecked = _readBatteryAutoRefreshEnabled();
                    _batteryRefreshToggle.IsEnabled = true;
                    _batteryRefreshStatus.Text = String.Empty;
                    _batteryRefreshStatus.Visibility = Visibility.Collapsed;
                }
                catch (Exception error)
                {
                    _batteryRefreshToggle.IsEnabled = false;
                    _batteryRefreshStatus.Text = "读取电量刷新设置失败 · " + error.Message;
                    _batteryRefreshStatus.Visibility = Visibility.Visible;
                }
            }
            finally { _updating = false; }
        }

        private static string SafeRead(Func<string> read, string fallback)
        {
            try
            {
                string value = read();
                return String.IsNullOrWhiteSpace(value) ? fallback : value;
            }
            catch (Exception error) { return "无法读取启动设置 · " + error.Message; }
        }

        private sealed class SettingsColumnsPanel : Panel
        {
            private const double ColumnWidth = 600;
            private const double Gap = 8;
            private sealed class Placement
            {
                internal int StartRow;
                internal int EndRow;
                internal int Column;
            }

            protected override Size MeasureOverride(Size availableSize)
            {
                double width = Double.IsInfinity(availableSize.Width)
                    ? ColumnWidth : Math.Max(0, availableSize.Width);
                double columnWidth = Math.Min(ColumnWidth, width);
                foreach (UIElement child in InternalChildren)
                    child.Measure(new Size(columnWidth, Double.PositiveInfinity));
                return LayoutSections(width, false);
            }

            protected override Size ArrangeOverride(Size finalSize)
            {
                LayoutSections(finalSize.Width, true);
                return finalSize;
            }

            private Size LayoutSections(double width, bool arrange)
            {
                int visibleCount = 0;
                foreach (UIElement child in InternalChildren)
                    if (child.Visibility != Visibility.Collapsed) visibleCount++;
                if (visibleCount == 0) return new Size();

                int columns = Math.Max(1, Math.Min(visibleCount,
                    (int)Math.Floor((width + Gap) / (ColumnWidth + Gap))));
                double columnWidth = Math.Min(ColumnWidth, width);
                List<Placement>[] occupied = new List<Placement>[columns];
                for (int index = 0; index < columns; index++)
                    occupied[index] = new List<Placement>();
                int cursorRow = 0;
                int cursorColumn = 0;
                int bottomRow = 0;
                foreach (UIElement child in InternalChildren)
                {
                    if (child.Visibility == Visibility.Collapsed) continue;
                    int rowSpan = Math.Max(1, (int)Math.Ceiling(child.DesiredSize.Height + Gap));
                    while (true)
                    {
                        if (cursorColumn >= columns)
                        {
                            cursorColumn = 0;
                            cursorRow++;
                        }
                        bool overlaps = false;
                        foreach (Placement prior in occupied[cursorColumn])
                        {
                            if (cursorRow < prior.EndRow && cursorRow + rowSpan > prior.StartRow)
                            {
                                overlaps = true;
                                break;
                            }
                        }
                        if (!overlaps) break;
                        cursorColumn++;
                    }

                    Placement placement = new Placement
                    {
                        Column = cursorColumn,
                        StartRow = cursorRow,
                        EndRow = cursorRow + rowSpan
                    };
                    occupied[cursorColumn].Add(placement);
                    bottomRow = Math.Max(bottomRow, placement.EndRow);
                    if (arrange)
                        child.Arrange(new Rect(
                            placement.Column * (ColumnWidth + Gap),
                            placement.StartRow, columnWidth, child.DesiredSize.Height));
                    cursorColumn++;
                }
                return new Size(width, bottomRow);
            }
        }

        internal sealed class ThemeColorControl : FrameworkElement
        {
            private readonly bool _valueOnly;
            private bool _dragging;
            private double _hue;
            private double _saturation;
            private double _value = 1;

            internal ThemeColorControl(bool valueOnly)
            {
                _valueOnly = valueOnly;
                Focusable = true;
                SnapsToDevicePixels = true;
                UseLayoutRounding = true;
                Cursor = Cursors.Cross;
                PreviewMouseLeftButtonDown += OnMouseDown;
                PreviewMouseMove += OnMouseMove;
                PreviewMouseLeftButtonUp += OnMouseUp;
                KeyDown += OnKeyDown;
            }

            internal double Hue { get { return _hue; } }
            internal double Saturation { get { return _saturation; } }
            internal double Value { get { return _value; } }
            internal event EventHandler ColorChanged;

            internal void SetHsv(double hue, double saturation, double value)
            {
                _hue = NormalizeHue(hue);
                _saturation = Clamp01(saturation);
                _value = Clamp01(value);
                InvalidateVisual();
            }

            internal void EndInput()
            {
                _dragging = false;
                ReleaseMouseCapture();
            }

            internal static void RgbToHsv(
                Color color, ref double hue, out double saturation, out double value)
            {
                double r = color.R / 255d;
                double g = color.G / 255d;
                double b = color.B / 255d;
                double max = Math.Max(r, Math.Max(g, b));
                double min = Math.Min(r, Math.Min(g, b));
                double delta = max - min;
                value = max;
                saturation = max <= 0 ? 0 : delta / max;
                if (delta <= 0)
                {
                    hue = 0;
                    return;
                }
                if (max == r) hue = 60 * (((g - b) / delta) % 6);
                else if (max == g) hue = 60 * (((b - r) / delta) + 2);
                else hue = 60 * (((r - g) / delta) + 4);
                hue = NormalizeHue(hue);
            }

            internal static Color HsvToRgb(double hue, double saturation, double value)
            {
                hue = NormalizeHue(hue);
                saturation = Clamp01(saturation);
                value = Clamp01(value);
                double chroma = value * saturation;
                double x = chroma * (1 - Math.Abs((hue / 60d) % 2 - 1));
                double m = value - chroma;
                double r = 0, g = 0, b = 0;
                if (hue < 60) { r = chroma; g = x; }
                else if (hue < 120) { r = x; g = chroma; }
                else if (hue < 180) { g = chroma; b = x; }
                else if (hue < 240) { g = x; b = chroma; }
                else if (hue < 300) { r = x; b = chroma; }
                else { r = chroma; b = x; }
                return Color.FromRgb(
                    (byte)Math.Round((r + m) * 255),
                    (byte)Math.Round((g + m) * 255),
                    (byte)Math.Round((b + m) * 255));
            }

            protected override void OnRender(DrawingContext drawingContext)
            {
                base.OnRender(drawingContext);
                double width = Math.Max(1, ActualWidth);
                double height = Math.Max(1, ActualHeight);
                if (_valueOnly)
                {
                    DrawValueSlider(drawingContext, width, height);
                    DrawHandle(drawingContext, _value * Math.Max(0, width - 24) + 12, height / 2);
                    return;
                }

                double size = Math.Min(width, height);
                double cx = size / 2;
                double cy = size / 2;
                double colorRadius = Math.Max(1, size / 2 - 2);
                double handleRange = Math.Max(1, size / 2 - 6 - 8 - 2);
                int pixels = Math.Max(1, (int)Math.Ceiling(size));
                byte[] data = new byte[pixels * pixels * 4];
                for (int y = 0; y < pixels; y++)
                {
                    for (int x = 0; x < pixels; x++)
                    {
                        double dx = x + .5 - cx;
                        double dy = y + .5 - cy;
                        double distance = Math.Sqrt(dx * dx + dy * dy);
                        int offset = (y * pixels + x) * 4;
                        if (distance > colorRadius)
                        {
                            data[offset + 3] = 0;
                            continue;
                        }
                        double saturation = Math.Min(1, distance / handleRange);
                        double angle = Math.Atan2(-dy, -dx) * 180 / Math.PI;
                        Color color = HsvToRgb(
                            NormalizeHue(angle + 180), saturation, _value);
                        data[offset] = color.B;
                        data[offset + 1] = color.G;
                        data[offset + 2] = color.R;
                        data[offset + 3] = 255;
                    }
                }
                WriteableBitmap bitmap = new WriteableBitmap(
                    pixels, pixels, 96, 96, PixelFormats.Bgra32, null);
                bitmap.WritePixels(new Int32Rect(0, 0, pixels, pixels), data, pixels * 4, 0);
                drawingContext.DrawImage(bitmap, new Rect(0, 0, size, size));
                double radians = (_hue - 180) * Math.PI / 180;
                DrawHandle(
                    drawingContext,
                    cx - Math.Cos(radians) * handleRange * _saturation,
                    cy - Math.Sin(radians) * handleRange * _saturation);
            }

            private void DrawValueSlider(DrawingContext context, double width, double height)
            {
                LinearGradientBrush gradient = new LinearGradientBrush
                {
                    StartPoint = new Point(0, .5),
                    EndPoint = new Point(1, .5)
                };
                gradient.GradientStops.Add(new GradientStop(Colors.Black, 0));
                gradient.GradientStops.Add(
                    new GradientStop(HsvToRgb(_hue, _saturation, 1), 1));
                context.DrawRoundedRectangle(
                    gradient, null, new Rect(0, 0, width, height), 4, 4);
            }

            private static void DrawHandle(DrawingContext context, double x, double y)
            {
                context.DrawEllipse(Brushes.Black, null, new Point(x, y), 8, 8);
                context.DrawEllipse(null, new Pen(Brushes.White, 2), new Point(x, y), 6, 6);
            }

            private void OnMouseDown(object sender, MouseButtonEventArgs args)
            {
                Focus();
                _dragging = true;
                CaptureMouse();
                UpdateFromPoint(args.GetPosition(this));
                args.Handled = true;
            }

            private void OnMouseMove(object sender, MouseEventArgs args)
            {
                if (!_dragging || args.LeftButton != MouseButtonState.Pressed) return;
                UpdateFromPoint(args.GetPosition(this));
                args.Handled = true;
            }

            private void OnMouseUp(object sender, MouseButtonEventArgs args)
            {
                if (!_dragging) return;
                _dragging = false;
                ReleaseMouseCapture();
                UpdateFromPoint(args.GetPosition(this));
                args.Handled = true;
            }

            private void OnKeyDown(object sender, KeyEventArgs args)
            {
                double step = args.KeyboardDevice.Modifiers.HasFlag(ModifierKeys.Shift) ? .1 : .02;
                bool changed = false;
                if (_valueOnly)
                {
                    if (args.Key == Key.Left) { _value -= step; changed = true; }
                    if (args.Key == Key.Right) { _value += step; changed = true; }
                }
                else
                {
                    if (args.Key == Key.Left) { _hue -= 3; changed = true; }
                    if (args.Key == Key.Right) { _hue += 3; changed = true; }
                    if (args.Key == Key.Up) { _saturation -= step; changed = true; }
                    if (args.Key == Key.Down) { _saturation += step; changed = true; }
                }
                if (!changed) return;
                _hue = NormalizeHue(_hue);
                _saturation = Clamp01(_saturation);
                _value = Clamp01(_value);
                InvalidateVisual();
                RaiseChanged();
                args.Handled = true;
            }

            private void UpdateFromPoint(Point point)
            {
                if (_valueOnly)
                {
                    _value = Clamp01((point.X - 12) / Math.Max(1, ActualWidth - 24));
                }
                else
                {
                    double size = Math.Min(ActualWidth, ActualHeight);
                    double cx = size / 2;
                    double cy = size / 2;
                    double dx = point.X - cx;
                    double dy = point.Y - cy;
                    double handleRange = Math.Max(1, size / 2 - 6 - 8 - 2);
                    double distance = Math.Min(handleRange, Math.Sqrt(dx * dx + dy * dy));
                    _saturation = Clamp01(distance / handleRange);
                    _hue = NormalizeHue(Math.Atan2(-dy, -dx) * 180 / Math.PI + 180);
                }
                InvalidateVisual();
                RaiseChanged();
            }

            private void RaiseChanged()
            {
                EventHandler handler = ColorChanged;
                if (handler != null) handler(this, EventArgs.Empty);
            }

            private static double Clamp01(double value)
            {
                return Math.Max(0, Math.Min(1, value));
            }

            private static double NormalizeHue(double value)
            {
                value %= 360;
                return value < 0 ? value + 360 : value;
            }
        }
    }
}
