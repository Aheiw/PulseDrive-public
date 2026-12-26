using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Automation;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Windows.Shell;
using System.Xml;
using Microsoft.Win32;
using EllipseShape = System.Windows.Shapes.Ellipse;
using LineShape = System.Windows.Shapes.Line;
using PathShape = System.Windows.Shapes.Path;
using PulseDrive.Core.Devices.Atk;
using PulseDrive.Core.Devices;
using PulseDrive.Core.Devices.Aula;
using PulseDrive.Core.Profiles;
using PulseDrive.Core.Protocols.Aula;
using PulseDrive.Core.Transport;
using PulseDrive.Windows;
using MessageBox = PulseDrive.App.DriverDialog;

namespace PulseDrive.App
{
    internal sealed class MainWindow : Window
    {
        private static readonly Brush WindowBrush = DriverTheme.Window;
        private static readonly Brush WhiteBrush = DriverTheme.OpaqueSurface;
        private static readonly Brush SoftSurfaceBrush = DriverTheme.Fill;
        private static readonly Brush TextBrush = DriverTheme.Text;
        private static readonly Brush MutedBrush = DriverTheme.Muted;
        private static readonly Brush BorderColorBrush = DriverTheme.Line;
        private static readonly Brush AccentBrush = DriverTheme.Accent;
        private static readonly Brush AccentSoftBrush = DriverTheme.AccentSoft;
        private static readonly Brush RailBrush = Brushes.Transparent;
        private static readonly Brush RailCardBrush = DriverTheme.Fill;
        private static readonly Brush RailMutedBrush = DriverTheme.Secondary;
        private static readonly Brush WarningBrush = DriverTheme.Warning;
        private static readonly ConditionalWeakTable<Button, ShellNavigationVisualState>
            ShellNavigationVisualStates =
                new ConditionalWeakTable<Button, ShellNavigationVisualState>();

        private sealed class ShellNavigationVisualState
        {
            internal bool IsTab;
            internal bool Selected;
            internal readonly SolidColorBrush Background = new SolidColorBrush(Colors.Transparent);
            internal readonly SolidColorBrush Foreground = new SolidColorBrush(Colors.Transparent);
            internal readonly SolidColorBrush Border = new SolidColorBrush(Colors.Transparent);
        }

        private static BitmapImage _mouseWhiteArtwork;
        private static BitmapImage _mouseBlackArtwork;
        private string _mouseAppearance = "white";

        private readonly WindowsHidTransport _transport = new WindowsHidTransport();
        private F87BoardService BoardService()
        {
            return new F87BoardService(_transport, Path.Combine(Environment.GetFolderPath(
                Environment.SpecialFolder.LocalApplicationData), "PulseDrive", "backups"));
        }
        private readonly StartupRegistration _startupRegistration = new StartupRegistration();
        private readonly DragonflyR1SeBatteryReader _mouseBattery;
        private readonly DragonflyR1SeMouseMacroReader _mouseMacroReader;
        private readonly F87ProWirelessBatteryReader _keyboardBattery;
        private readonly F87ProWirelessControlService _keyboardControl;
        private readonly F87ProWiredReadService _keyboardWiredRead;
        private readonly F87ProWiredKeyAssignmentService _keyboardWiredAssignment;
        private readonly F87ProfileLibrary _keyboardProfiles;
        private readonly DesktopShellController _desktopShell;
        private readonly DispatcherTimer _batteryRefreshTimer;
        private readonly Button _mouseNavigation;
        private readonly Button _keyboardNavigation;
        private readonly StackPanel _deviceNavigation;
        private readonly Button _homeButton;
        private readonly Button _homeSettingsButton;
        private readonly Button _themeButton;
        private readonly DeviceHome _deviceHome;
        private readonly Grid _deviceWorkspace;
        private readonly Button _refreshButton;
        private readonly Button _mouseRecoveryButton;
        private readonly Button _readBatteryButton;
        private readonly Button _readSettingsButton;
        private readonly Button _readWiredSnapshotButton;
        private readonly Button _wiredColorsButton;
        private readonly Button _applyKeyboardEffectButton;
        private readonly Button _applyKeyboardAllKeysButton;
        private readonly Button _applyKeyboardPerKeyButton;
        private readonly Button _applyKeyboardSleepButton;
        private readonly Button _applyKeyboardDebounceButton;
        private readonly Button _keyboardLayoutButton;
        private readonly Button _saveKeyboardProfileButton;
        private readonly Button _applyKeyboardProfileButton;
        private readonly Button _importKeyboardProfileButton;
        private readonly Button _exportKeyboardProfileButton;
        private readonly Button _copyKeyboardProfileButton;
        private readonly Button _renameKeyboardProfileButton;
        private readonly Button _deleteKeyboardProfileButton;
        private readonly StackPanel _sectionNavigation;
        private DeviceFamily? _navigationFamily;
        private readonly StackPanel _sidebarContent;
        private readonly ScrollViewer _sidebarScroll;
        private readonly Button _aulaMusicNavigation;
        private readonly Grid _shellRoot;
        private readonly RowDefinition _shellHeaderRow;
        private readonly Border _mainSurface;
        private readonly Border _appBar;
        private readonly Border _brandMark;
        private readonly TextBlock _brandName;
        private readonly StackPanel _headerActions;
        private readonly TextBlock _footerBrand;
        private readonly Grid _sidebar;
        private readonly Button _deviceCard;
        private readonly Button _profileCard;
        private readonly TextBlock _railDeviceName;
        private readonly TextBlock _railDeviceStatus;
        private readonly TextBlock _railProfileName;
        private readonly TextBlock _railSectionHeading;
        private readonly StackPanel _railDeviceText;
        private readonly Image _railDeviceThumbnail;
        private readonly OfficialVectorIcon _railDeviceIcon;
        private readonly OfficialVectorIcon _railProfileIcon;
        private readonly TextBlock _railDeviceChevron;
        private readonly TextBlock _railProfileChevron;
        private readonly Button _collapseSidebarButton;
        private readonly Button _applicationSettingsButton;
        private Popup _devicePicker;
        private Popup _profilePicker;
        private ApplicationSettingsWindow _applicationSettingsWindow;
        private bool _sidebarCollapsed;
        private bool _lastAutomaticSidebarCollapse;
        private int _selectedBoardProfile;
        private readonly StackPanel _keyboardSettingsPanel;
        private readonly List<UIElement> _keyboardPages = new List<UIElement>();
        private readonly DevicePreviewElement _deviceArtwork;
        private readonly ColumnDefinition _previewColumn;
        private readonly ColumnDefinition _editorColumn;
        private readonly RowDefinition _keyboardPreviewRow;
        private readonly RowDefinition _keyboardEditorRow;
        private readonly Grid _contentWorkspace;
        private readonly HubReveal _keyboardReveal;
        private readonly Grid _contentSurface;
        private readonly Grid _previewPanel;
        private readonly TextBlock _previewDeviceName;
        private readonly Grid _editorHost;
        private readonly Grid _keyboardAssignmentHost;
        private readonly StackPanel _keyboardLayerTools;
        private readonly Button _keyboardDefaultLayerButton;
        private readonly Button _keyboardFn1LayerButton;
        private F87ProAssignmentDraftWindow _keyboardAssignmentEditor;
        private string _keyboardEditorLocalDataRoot = null;
        private int _selectedKeyboardKeyNumber = 1;
        private F87KeyAssignmentLayer _selectedKeyboardLayer;
        private readonly TranslateTransform _mouseEditorTranslation = new TranslateTransform();
        private bool? _mouseEditorSelectionVisible;
        private double _mouseEditorSlideTarget;
        private readonly UIElement _overviewContent;
        private readonly Border _deviceDetails;
        private readonly ProgressBar _operationProgress;
        private readonly AtkProfileWindow _mouseEditor;
        private readonly F87MusicWindow _keyboardMusicEditor;
        private readonly TextBlock _sectionTitle;
        private int _keyboardPageIndex;
        private int _mousePageIndex = 1;
        private readonly ComboBox _keyboardEffect;
        private readonly ComboBox _keyboardBrightness;
        private readonly ComboBox _keyboardSpeed;
        private readonly ComboBox _keyboardColorMode;
        private readonly ComboBox _sampleEffect = new ComboBox();
        private readonly ComboBox _sampleBrightness = new ComboBox();
        private readonly ComboBox _sampleSpeed = new ComboBox();
        private readonly ComboBox _sampleColorMode = new ComboBox();
        private readonly TextBox _sampleColor = new TextBox { Text = "#23A7E8", MaxLength = 7, Height = 34 };
        private readonly StackPanel _sampleLevels = new StackPanel(), _deviceLevels = new StackPanel();
        private readonly StackPanel _sampleColors = new StackPanel(), _deviceColors = new StackPanel();
        private readonly TextBlock _deviceColorModeLabel, _deviceColorValueLabel;
        private readonly FrameworkElement _sampleChoices, _deviceChoices;
        private readonly TextBlock _lightingStatus = new TextBlock { FontSize = 12, Foreground = DriverTheme.Secondary,
            VerticalAlignment = VerticalAlignment.Center };
        private readonly Button _lightingPause = DriverTheme.IconButton("\uE769", "暂停灯效预览");
        private bool _lightingPaused, _useSampleLighting;
        private readonly ComboBox _keyboardSleep;
        private readonly ComboBox _keyboardDebounce;
        private readonly ComboBox _keyboardProfile;
        private readonly TextBox _keyboardColor;
        private readonly TextBlock _keyboardSettingsStatus;
        private readonly TextBlock _keyboardProfileStatus;
        private readonly TextBlock _pageTitle;
        private readonly TextBlock _pageSubtitle;
        private readonly TextBlock _deviceStatus;
        private readonly TextBlock _connectionValue;
        private readonly TextBlock _interfaceValue;
        private readonly TextBlock _batteryValue;
        private readonly TextBlock _batteryStatus;
        private readonly TextBlock _settingsStatus;
        private readonly StackPanel _settingsInfo;
        private readonly TextBlock _updatedValue;
        private readonly TextBlock _footerStatus;

        private IList<HidEndpoint> _endpoints = new List<HidEndpoint>();
        private DeviceFamily _selectedDevice = DeviceFamily.DragonflyR1Se;
        private BatteryObservation _mouseObservation;
        private BatteryObservation _keyboardObservation;
        private string _mouseObservationPath;
        private string _keyboardObservationPath;
        private string _settingsObservationPath;
        private bool _settingsObservationStale;
        private string _settingsObservationMessage = "尚未读取";
        private F87ProWirelessConfiguration _keyboardSettingsBaseline;
        private bool _keyboardSettingsStale;
        private string _keyboardControlMessage = "尚未读取";
        private DateTimeOffset? _lastScan;
        private bool _busy;
        private bool _batteryRefreshRunning;
        private bool _initialBatteryRefreshStarted;
        private bool _mouseInitialLoadScheduled;
        private bool _keyboardColorExplicitlySet;
        private bool _updatingKeyboardProfiles;
        private bool _exitRequested;
        private bool _contentLayoutAnimated;
        private string _scanError;
        private string _footerMessage = "就绪";
        private CancellationTokenSource _wiredSnapshotCancellation;

        public MainWindow()
        {
            _mouseBattery = new DragonflyR1SeBatteryReader(_transport);
            _mouseMacroReader = new DragonflyR1SeMouseMacroReader(_transport);
            _keyboardBattery = new F87ProWirelessBatteryReader(_transport);
            _keyboardControl = new F87ProWirelessControlService(
                _transport,
                Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "PulseDrive",
                    "backups"));
            _keyboardWiredRead = new F87ProWiredReadService(_transport);
            _keyboardWiredAssignment = new F87ProWiredKeyAssignmentService(
                _transport,
                Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "PulseDrive",
                    "candidates"));
            _keyboardProfiles = new F87ProfileLibrary(
                Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "PulseDrive",
                    "profiles"));
            _desktopShell = new DesktopShellController(this);
            _batteryRefreshTimer = new DispatcherTimer
            {
                Interval = TimeSpan.FromMinutes(2)
            };
            _batteryRefreshTimer.Tick += async delegate
            {
                await RefreshBatteryObservationsAsync(true);
            };
            _desktopShell.TopmostChanged += delegate(bool value)
            {
                Topmost = value;
            };
            _desktopShell.BatteryAutoRefreshChanged += delegate(bool enabled)
            {
                if (enabled)
                {
                    _batteryRefreshTimer.Start();
                    SetFooterMessage("已启用托盘电量自动刷新");
                    Dispatcher.BeginInvoke(new Action(async delegate
                    {
                        await RefreshBatteryObservationsAsync(false);
                    }), DispatcherPriority.Background);
                }
                else
                {
                    _batteryRefreshTimer.Stop();
                    SetFooterMessage("托盘电量自动刷新已暂停");
                }
            };
            _desktopShell.ExitRequested += delegate
            {
                if (_busy)
                {
                    if (_keyboardMusicEditor != null && _keyboardMusicEditor.CancelOperation())
                    {
                        SetFooterMessage("正在停止律动并恢复原配置");
                        return;
                    }
                    if (CancelWiredSnapshotIfRunning())
                    {
                        return;
                    }
                    SetFooterMessage("设备操作结束后才能退出");
                    return;
                }

                _exitRequested = true;
                Close();
            };

            Title = "PulseDrive";
            Width = 1440;
            Height = 900;
            MinWidth = 1180;
            MinHeight = 720;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            WindowStyle = WindowStyle.None;
            WindowChrome.SetWindowChrome(this, new WindowChrome
            {
                CaptionHeight = 48,
                ResizeBorderThickness = new Thickness(6),
                CornerRadius = new CornerRadius(8),
                GlassFrameThickness = new Thickness(0),
                UseAeroCaptionButtons = false
            });
            Background = WindowBrush;
            FontFamily = new FontFamily("OPPO Sans 4.0, HarmonyOS Sans SC, Microsoft YaHei UI, Segoe UI");
            Foreground = TextBrush;
            DriverTheme.Apply(this);

            Grid root = new Grid { Margin = new Thickness(2) };
            _shellRoot = root;
            _shellHeaderRow = new RowDefinition { Height = new GridLength(48) };
            root.RowDefinitions.Add(_shellHeaderRow);
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(226) });
            root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            Content = root;

            Border appBar = new Border
            {
                Background = Brush("#05000000"),
                CornerRadius = new CornerRadius(8),
                Margin = new Thickness(0, 0, 0, 2)
            };
            _appBar = appBar;
            Grid appBarLayout = new Grid { Margin = new Thickness(16, 0, 10, 0) };
            appBarLayout.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            appBarLayout.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            appBarLayout.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            StackPanel brandPanel = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };
            Border brandMark = new Border
            {
                Width = 28,
                Height = 28,
                Background = AccentBrush,
                CornerRadius = new CornerRadius(6),
                Child = new Viewbox
                {
                    Width = 21, Height = 18, Stretch = Stretch.Uniform,
                    Child = DeviceHome.PulseMark(DriverTheme.OnAccent),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                }
            };
            _brandMark = brandMark;
            brandPanel.Children.Add(brandMark);
            _brandName = new TextBlock
            {
                Text = "PulseDrive",
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = 16,
                FontWeight = FontWeights.SemiBold,
                Foreground = TextBrush,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(9, 0, 0, 0)
            };
            brandPanel.Children.Add(_brandName);
            Grid.SetColumn(brandPanel, 0);
            WindowChrome.SetIsHitTestVisibleInChrome(brandPanel, true);
            appBarLayout.Children.Add(brandPanel);

            StackPanel deviceNavigation = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(8, 0, 0, 0)
            };
            _deviceNavigation = deviceNavigation;
            _homeButton = DriverTheme.IconButton("\uE80F", "返回我的设备");
            AutomationProperties.SetAutomationId(_homeButton, "BackToDevices");
            _homeButton.Margin = new Thickness(0, 0, 8, 0);
            _homeButton.Click += delegate { ReturnToDevices(); };
            deviceNavigation.Children.Add(_homeButton);
            _mouseNavigation = CreateNavigationButton("ATK / VXE R1 SE+", delegate
            {
                SelectDevice(DeviceFamily.DragonflyR1Se);
            });
            _keyboardNavigation = CreateNavigationButton("AULA F87 Pro", delegate
            {
                SelectDevice(DeviceFamily.AulaF87Pro);
            });
            deviceNavigation.Children.Add(_mouseNavigation);
            deviceNavigation.Children.Add(_keyboardNavigation);
            Grid.SetColumn(deviceNavigation, 1);
            WindowChrome.SetIsHitTestVisibleInChrome(deviceNavigation, true);
            appBarLayout.Children.Add(deviceNavigation);

            StackPanel headerActions = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };
            _headerActions = headerActions;
            _themeButton = DriverTheme.IconButton("\uE708", "切换主题");
            AutomationProperties.SetAutomationId(_themeButton, "ToggleTheme");
            _themeButton.Margin = new Thickness(3, 0, 3, 0);
            _themeButton.Click += delegate { ToggleTheme(true); };
            headerActions.Children.Add(_themeButton);
            _refreshButton = DriverTheme.IconButton("\uE72C", "刷新设备");
            _refreshButton.Margin = new Thickness(3, 0, 3, 0);
            _refreshButton.Click += async delegate { await RefreshDevicesAsync(); };
            headerActions.Children.Add(_refreshButton);
            _mouseRecoveryButton = DriverTheme.IconButton("\uE777", "备份与恢复");
            _mouseRecoveryButton.Margin = new Thickness(3, 0, 3, 0);
            _mouseRecoveryButton.Click += delegate { OpenMouseRecovery(); };
            headerActions.Children.Add(_mouseRecoveryButton);
            Button diagnosticsButton = DriverTheme.IconButton("\uE946", "设备信息与诊断");
            diagnosticsButton.Margin = new Thickness(3, 0, 3, 0);
            diagnosticsButton.ToolTip =
                "查看当前 HID 端点和已验证只读观测；导出内容会脱敏设备路径";
            diagnosticsButton.Click += delegate { ShowDiagnostics(); };
            headerActions.Children.Add(diagnosticsButton);
            _homeSettingsButton = DriverTheme.IconButton("\uE713", "软件设置");
            _homeSettingsButton.Margin = new Thickness(3, 0, 3, 0);
            _homeSettingsButton.Click += delegate { ShowApplicationSettings(); };
            headerActions.Children.Add(_homeSettingsButton);
            headerActions.Children.Add(new Border
            {
                Width = 1, Height = 18, Margin = new Thickness(9, 0, 9, 0),
                Background = DriverTheme.StrongLine
            });
            Button minimizeButton = DriverTheme.IconButton("\uE921", "最小化");
            minimizeButton.Margin = new Thickness(3, 0, 3, 0);
            minimizeButton.Click += delegate { WindowState = WindowState.Minimized; };
            headerActions.Children.Add(minimizeButton);
            Button maximizeButton = DriverTheme.IconButton("\uE922", "最大化或还原");
            maximizeButton.Margin = new Thickness(3, 0, 3, 0);
            maximizeButton.Click += delegate
            {
                WindowState = WindowState == WindowState.Maximized
                    ? WindowState.Normal
                    : WindowState.Maximized;
            };
            headerActions.Children.Add(maximizeButton);
            Button closeButton = DriverTheme.IconButton("\uE8BB", "关闭");
            closeButton.Margin = new Thickness(3, 0, 3, 0);
            closeButton.Click += delegate { Close(); };
            headerActions.Children.Add(closeButton);
            Grid.SetColumn(headerActions, 2);
            WindowChrome.SetIsHitTestVisibleInChrome(headerActions, true);
            appBarLayout.Children.Add(headerActions);
            appBar.Child = appBarLayout;
            Grid.SetRow(appBar, 0);
            Grid.SetColumnSpan(appBar, 2);
            root.Children.Add(appBar);

            Grid workspace = new Grid();
            _deviceWorkspace = workspace;
            workspace.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            workspace.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            Grid.SetRow(workspace, 1);
            Grid.SetColumnSpan(workspace, 2);
            root.Children.Add(workspace);

            Grid rail = new Grid { Background = RailBrush, Width = 226, ClipToBounds = true };
            _sidebar = rail;
            rail.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            rail.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            rail.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0) });
            rail.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            Grid.SetColumn(rail, 0);
            workspace.Children.Add(rail);

            StackPanel sidebarContent = new StackPanel { Margin = new Thickness(8, 0, 8, 10) };
            _sidebarContent = sidebarContent;
            _railDeviceName = new TextBlock
            {
                FontSize = 14, FontWeight = FontWeights.SemiBold,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            _railDeviceStatus = new TextBlock
            {
                FontSize = 12, Foreground = DriverTheme.Secondary60,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Margin = new Thickness(0, 3, 0, 0)
            };
            _railDeviceText = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            _railDeviceText.Children.Add(_railDeviceName);
            _railDeviceText.Children.Add(_railDeviceStatus);
            _railDeviceThumbnail = new Image
            {
                Source = LoadMouseImage(), Width = 46, Height = 40,
                Stretch = Stretch.Uniform, Margin = new Thickness(0, 0, 8, 0)
            };
            _railDeviceIcon = new OfficialVectorIcon("device-mouse")
            {
                Width = 24,
                Height = 24,
                Foreground = RailMutedBrush
            };
            _railDeviceIcon.Visibility = Visibility.Collapsed;
            _railDeviceChevron = (TextBlock)DriverTheme.Icon("\uE70D", 10);
            _deviceCard = CreateSidebarCard(
                _railDeviceThumbnail, _railDeviceText, _railDeviceChevron, 56);
            Grid deviceCardContent = (Grid)_deviceCard.Content;
            deviceCardContent.Children.Add(_railDeviceIcon);
            _deviceCard.Click += delegate { ShowDevicePicker(); };
            sidebarContent.Children.Add(_deviceCard);

            _railProfileName = new TextBlock
            {
                Text = "未载入配置", FontSize = 14,
                TextTrimming = TextTrimming.CharacterEllipsis,
                VerticalAlignment = VerticalAlignment.Center
            };
            _railProfileIcon = new OfficialVectorIcon("config-selector")
            {
                Width = 20,
                Height = 20,
                Foreground = RailMutedBrush,
                Margin = new Thickness(0, 0, 12, 0)
            };
            _railProfileChevron = (TextBlock)DriverTheme.Icon("\uE70D", 10);
            _profileCard = CreateSidebarCard(
                _railProfileIcon, _railProfileName, _railProfileChevron, 48);
            _profileCard.ToolTip = "配置管理";
            _profileCard.Click += delegate { ShowProfilePicker(); };
            sidebarContent.Children.Add(_profileCard);

            _railSectionHeading = new TextBlock
            {
                Text = "设备设置",
                FontSize = 12,
                Foreground = RailMutedBrush,
                Margin = new Thickness(12, 20, 12, 8)
            };
            sidebarContent.Children.Add(_railSectionHeading);
            _sectionNavigation = new StackPanel();
            sidebarContent.Children.Add(_sectionNavigation);
            ScrollViewer sidebarScroll = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Content = sidebarContent
            };
            _sidebarScroll = sidebarScroll;
            Grid.SetRow(sidebarScroll, 0);
            Grid.SetColumn(sidebarScroll, 1);
            rail.Children.Add(sidebarScroll);
            _aulaMusicNavigation = CreateSectionNavigationButton(
                "music", "音乐律动", OpenKeyboardMusic);
            AutomationProperties.SetName(_aulaMusicNavigation, "音乐律动");

            Grid sidebarFooter = new Grid
            {
                Margin = new Thickness(16, 8, 16, 16),
                Height = 28
            };
            sidebarFooter.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            sidebarFooter.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            _applicationSettingsButton = DriverTheme.IconButton("\uE713", "软件设置");
            _applicationSettingsButton.Width = 24;
            _applicationSettingsButton.Height = 24;
            _applicationSettingsButton.MinWidth = 24;
            _applicationSettingsButton.MinHeight = 24;
            _applicationSettingsButton.HorizontalAlignment = HorizontalAlignment.Left;
            _applicationSettingsButton.Click += delegate { ShowApplicationSettings(); };
            sidebarFooter.Children.Add(_applicationSettingsButton);
            _collapseSidebarButton = DriverTheme.IconButton("\uE76B", "折叠侧栏");
            _collapseSidebarButton.Width = 24;
            _collapseSidebarButton.Height = 24;
            _collapseSidebarButton.MinWidth = 24;
            _collapseSidebarButton.MinHeight = 24;
            _collapseSidebarButton.Click += delegate { SetSidebarCollapsed(!_sidebarCollapsed, true); };
            Grid.SetColumn(_collapseSidebarButton, 1);
            sidebarFooter.Children.Add(_collapseSidebarButton);
            Grid.SetRow(sidebarFooter, 1);
            Grid.SetColumnSpan(sidebarFooter, 2);
            rail.Children.Add(sidebarFooter);

            Grid main = new Grid { Margin = new Thickness(20, 14, 20, 12) };
            main.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            main.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            main.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            main.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            _mainSurface = new Border { Child = main };
            Grid.SetColumn(_mainSurface, 1);
            workspace.Children.Add(_mainSurface);

            Grid header = new Grid { Margin = new Thickness(0, 0, 0, 10), Visibility = Visibility.Collapsed };
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            Grid.SetRow(header, 0);
            main.Children.Add(header);

            StackPanel heading = new StackPanel();
            _pageTitle = new TextBlock
            {
                Text = "狼蛛 AULA F87 Pro",
                FontSize = 17,
                FontWeight = FontWeights.SemiBold,
                Foreground = TextBrush
            };
            heading.Children.Add(_pageTitle);
            _pageSubtitle = new TextBlock
            {
                Text = "USB 有线 · KEY / FN1 · 灯光与无线设置",
                FontSize = 12,
                Foreground = MutedBrush,
                Margin = new Thickness(0, 4, 0, 0)
            };
            heading.Children.Add(_pageSubtitle);
            Grid.SetColumn(heading, 0);
            header.Children.Add(heading);

            Border statusRow = new Border
            {
                Visibility = Visibility.Collapsed,
                Background = Brushes.Transparent,
                BorderBrush = BorderColorBrush,
                BorderThickness = new Thickness(0, 0, 0, 1),
                Padding = new Thickness(0, 0, 0, 10),
                Margin = new Thickness(0, 0, 0, 12)
            };
            Grid statusGrid = new Grid();
            statusGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            statusGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            StackPanel statusLeft = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            _deviceStatus = new TextBlock
            {
                Text = "尚未扫描",
                FontSize = 12,
                FontWeight = FontWeights.Medium,
                VerticalAlignment = VerticalAlignment.Center
            };
            statusLeft.Children.Add(_deviceStatus);
            _updatedValue = new TextBlock
            {
                Text = "未扫描",
                FontSize = 11,
                Foreground = MutedBrush,
                Margin = new Thickness(0, 4, 0, 0)
            };
            statusLeft.Children.Add(_updatedValue);
            _settingsInfo = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Margin = new Thickness(0, 4, 0, 0)
            };
            TextBlock settingsLabel = new TextBlock
            {
                Text = "快照：",
                FontSize = 12,
                Foreground = MutedBrush
            };
            _settingsInfo.Children.Add(settingsLabel);
            _settingsStatus = new TextBlock
            {
                Text = _settingsObservationMessage,
                FontSize = 12,
                Foreground = MutedBrush,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            _settingsInfo.Children.Add(_settingsStatus);
            statusLeft.Children.Add(_settingsInfo);
            Grid.SetColumn(statusLeft, 0);
            statusGrid.Children.Add(statusLeft);

            StackPanel batteryRight = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(16, 0, 0, 0)
            };
            StackPanel batteryTextStack = new StackPanel
            {
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 14, 0),
                HorizontalAlignment = HorizontalAlignment.Right
            };
            _batteryValue = new TextBlock
            {
                Text = "--",
                FontSize = 18,
                FontWeight = FontWeights.SemiBold,
                Foreground = TextBrush,
                HorizontalAlignment = HorizontalAlignment.Right
            };
            batteryTextStack.Children.Add(_batteryValue);
            _batteryStatus = new TextBlock
            {
                Text = "尚未读取",
                FontSize = 11.5,
                Foreground = MutedBrush,
                HorizontalAlignment = HorizontalAlignment.Right
            };
            batteryTextStack.Children.Add(_batteryStatus);
            batteryRight.Children.Add(batteryTextStack);

            _readBatteryButton = DriverTheme.IconButton("\uE83F", "刷新电量");
            _readBatteryButton.VerticalAlignment = VerticalAlignment.Center;
            _readBatteryButton.Click += async delegate { await ReadSelectedBatteryAsync(); };
            batteryRight.Children.Add(_readBatteryButton);
            Grid.SetColumn(batteryRight, 1);
            statusGrid.Children.Add(batteryRight);
            statusRow.Child = statusGrid;
            Grid.SetRow(statusRow, 1);
            main.Children.Add(statusRow);

            _contentWorkspace = new Grid();
            _keyboardReveal = new HubReveal(_contentWorkspace);
            _previewColumn = new ColumnDefinition
            {
                Width = new GridLength(0.65, GridUnitType.Star),
                MinWidth = 0
            };
            _editorColumn = new ColumnDefinition
            {
                Width = new GridLength(0.35, GridUnitType.Star),
                MinWidth = 300
            };
            _contentWorkspace.ColumnDefinitions.Add(_previewColumn);
            _contentWorkspace.ColumnDefinitions.Add(_editorColumn);
            _keyboardPreviewRow = new RowDefinition { Height = new GridLength(1, GridUnitType.Star) };
            _keyboardEditorRow = new RowDefinition { Height = new GridLength(0) };
            _contentWorkspace.RowDefinitions.Add(_keyboardPreviewRow);
            _contentWorkspace.RowDefinitions.Add(_keyboardEditorRow);

            _previewPanel = new KeyboardStage { VerticalAlignment = VerticalAlignment.Stretch };
            _previewPanel.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            _previewPanel.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            _previewPanel.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            _previewPanel.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            _previewPanel.SizeChanged += delegate { UpdateKeyboardPreviewClip(); };
            _previewDeviceName = new TextBlock
            {
                Visibility = Visibility.Collapsed,
                Text = "AULA F87 Pro",
                FontSize = 15,
                FontWeight = FontWeights.Medium,
                Foreground = TextBrush,
                Margin = new Thickness(8, 8, 8, 2)
            };
            _previewPanel.Children.Add(_previewDeviceName);
            _sectionTitle = new TextBlock
            {
                Visibility = Visibility.Collapsed,
                Text = "改键设置",
                FontSize = 12,
                Foreground = MutedBrush,
                Margin = new Thickness(8, 0, 8, 8)
            };
            Grid.SetRow(_sectionTitle, 1);
            _previewPanel.Children.Add(_sectionTitle);
            Grid artworkStage = new Grid
            {
                Background = Brushes.Transparent
            };
            artworkStage.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            artworkStage.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            Grid.SetRow(artworkStage, 2);
            _deviceArtwork = new DevicePreviewElement
            {
                Height = Double.NaN,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                VerticalAlignment = VerticalAlignment.Stretch
            };
            artworkStage.Children.Add(_deviceArtwork);
            _deviceArtwork.KeyboardKeySelected += SelectKeyboardKey;
            _keyboardLayerTools = new StackPanel
            {
                Width = 136,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 24, 24, 24),
                Visibility = Visibility.Collapsed
            };
            AutomationProperties.SetAutomationId(_keyboardLayerTools, "KeyboardLayerTools");
            _keyboardDefaultLayerButton = CreateKeyboardLayerButton("默认层", F87KeyAssignmentLayer.Key);
            _keyboardFn1LayerButton = CreateKeyboardLayerButton("FN1", F87KeyAssignmentLayer.Fn1);
            _keyboardLayerTools.Children.Add(_keyboardDefaultLayerButton);
            _keyboardLayerTools.Children.Add(_keyboardFn1LayerButton);
            Button restoreKeyboardKey = DriverTheme.IconButton("\uE777", "还原所选键");
            restoreKeyboardKey.Margin = new Thickness(0, 16, 0, 0);
            restoreKeyboardKey.HorizontalAlignment = HorizontalAlignment.Center;
            restoreKeyboardKey.Click += delegate
            {
                if (!_busy && _keyboardAssignmentEditor != null)
                    _keyboardAssignmentEditor.RestoreSelectedKeys();
            };
            _keyboardLayerTools.Children.Add(restoreKeyboardKey);
            foreach (FrameworkElement tool in _keyboardLayerTools.Children) HubReveal.Mark(tool, 1);
            Grid.SetColumn(_keyboardLayerTools, 1);
            artworkStage.Children.Add(_keyboardLayerTools);
            _previewPanel.Children.Add(artworkStage);
            Grid.SetColumn(_previewPanel, 0);
            _contentWorkspace.Children.Add(_previewPanel);

            StackPanel contentPanel = new StackPanel();
            ScrollViewer content = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Content = contentPanel
            };
            _overviewContent = content;
            _contentSurface = new Grid();
            _contentSurface.ClipToBounds = true;
            Grid.SetColumn(_contentSurface, 1);
            _contentWorkspace.Children.Add(_contentSurface);
            _contentSurface.Children.Add(content);
            _editorHost = new Grid { Background = Brushes.Transparent };
            _editorHost.RenderTransform = _mouseEditorTranslation;
            _editorHost.Unloaded += delegate
            {
                DriverTheme.TransitionDouble(
                    _mouseEditorTranslation, TranslateTransform.XProperty,
                    _mouseEditorSlideTarget, 0, false, true);
            };
            _contentSurface.Children.Add(_editorHost);
            DragonflyR1SeConfigurationService editorService =
                new DragonflyR1SeConfigurationService(_transport, Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "PulseDrive", "backups"));
            _mouseEditor = new AtkProfileWindow(editorService, null);
            _mouseEditor.SetDialogOwner(this);
            _mouseEditor.SetEmbeddedMode(true);
            _mouseEditor.ReadMacroSnapshotRequested += ReadMouseMacrosAsync;
            for (int slot = 0; slot < 6; slot++)
            {
                _deviceArtwork.SetMouseActionLabel(
                    slot,
                    _mouseEditor.GetButtonActionDisplayLabel(slot));
            }
            _mouseEditor.ButtonActionDisplayChanged += delegate(int slot, string action)
            {
                _deviceArtwork.SetMouseActionLabel(slot, action);
            };
            _mouseEditor.MouseAppearanceChanged += delegate(string appearance)
            {
                _mouseAppearance = appearance;
                ImageSource artwork = LoadMouseImage(appearance);
                _deviceArtwork.MouseImage = artwork;
                _railDeviceThumbnail.Source = artwork;
            };
            _deviceArtwork.ButtonSelected += delegate(int slot)
            {
                _mousePageIndex = 1;
                _mouseEditor.SelectButton(slot);
                _sectionTitle.Text = "按键与快捷键";
                UpdateContentLayout();
                UpdateSectionNavigation();
            };
            _mouseEditor.ButtonSelectionChanged += delegate(int slot)
            {
                _deviceArtwork.SelectedButtonSlot = slot;
                _mousePageIndex = 1;
                _sectionTitle.Text = "按键与快捷键";
                UpdateContentLayout();
                UpdateSectionNavigation();
            };
            _mouseEditor.OperationStateChanged += delegate(bool operating)
            {
                SetBusy(operating);
                if (!operating) UpdateSidebarStatus();
            };
            _editorHost.Children.Add(_mouseEditor.DetachEditorContent());
            _editorHost.Visibility = Visibility.Collapsed;
            Grid.SetRow(_contentWorkspace, 2);
            main.Children.Add(_contentWorkspace);

            _keyboardSettingsPanel = new StackPanel
            {
                Visibility = Visibility.Collapsed,
                Background = Brushes.Transparent
            };
            DriverTheme.ApplyScope(_keyboardSettingsPanel, false);

            // Keyboard page content is routed through the device navigation rail.
            Grid kbTabKeysPage = new Grid
            {
                Background = Brushes.Transparent,
                Visibility = Visibility.Collapsed
            };
            StackPanel kbTabLightPage = new StackPanel
            {
                Background = Brushes.Transparent,
                Visibility = Visibility.Collapsed
            };
            StackPanel kbTabSettingsPage = new StackPanel
            {
                Background = Brushes.Transparent,
                Visibility = Visibility.Collapsed
            };
            StackPanel kbTabBackupPage = new StackPanel
            {
                Background = Brushes.Transparent,
                Visibility = Visibility.Collapsed
            };
            StackPanel kbTabMacroPage = new StackPanel { Visibility = Visibility.Collapsed };
            StackPanel kbTabProfilesPage = new StackPanel { Visibility = Visibility.Collapsed };
            StackPanel kbTabOtherPage = new StackPanel { Visibility = Visibility.Collapsed };

            _keyboardAssignmentHost = new Grid();
            AutomationProperties.SetAutomationId(_keyboardAssignmentHost, "KeyboardAssignmentHost");
            kbTabKeysPage.Children.Add(CreateAulaCard(_keyboardAssignmentHost));
            _contentSurface.Children.Add(kbTabKeysPage);

            F87ProMacroLibraryWindow keyboardMacroLibrary = new F87ProMacroLibraryWindow();
            FrameworkElement keyboardMacroContent =
                keyboardMacroLibrary.DetachContentForEmbedding(this);
            Grid keyboardMacroBody = new Grid
            {
                Height = 520,
                MinHeight = 420
            };
            keyboardMacroBody.Children.Add(keyboardMacroContent);
            kbTabMacroPage.Children.Add(CreateAulaCard(keyboardMacroBody));

            _keyboardLayoutButton = CreateAulaIconActionButton("\uE8A9", "默认键位布局");
            _keyboardLayoutButton.BorderBrush = BorderColorBrush;
            _keyboardLayoutButton.BorderThickness = new Thickness(1);
            _keyboardLayoutButton.Margin = new Thickness(0, 0, 8, 8);
            _keyboardLayoutButton.Click += delegate
            {
                new F87ProKeyboardLayoutWindow { Owner = this }.ShowDialog();
            };
            Button assignmentCatalogButton = CreateAulaIconActionButton("\uE82D", "官方指派目录 (只读)");
            assignmentCatalogButton.BorderBrush = BorderColorBrush;
            assignmentCatalogButton.BorderThickness = new Thickness(1);
            assignmentCatalogButton.Margin = new Thickness(0, 0, 0, 8);
            assignmentCatalogButton.ToolTip = "只读查看官方键位指派类别和素材文件名；不执行映射";
            assignmentCatalogButton.Click += delegate
            {
                new F87ProAssignmentCatalogWindow { Owner = this }.ShowDialog();
            };

            StackPanel kbSnapCardBody = new StackPanel();
            kbSnapCardBody.Children.Add(CreateAulaCardHeading("备份与恢复", null));
            WrapPanel kbSnapTools = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
            _readWiredSnapshotButton = CreateAulaIconActionButton("\uE72C", "读取有线快照");
            _readWiredSnapshotButton.Margin = new Thickness(0, 0, 8, 8);
            _readWiredSnapshotButton.BorderBrush = BorderColorBrush;
            _readWiredSnapshotButton.BorderThickness = new Thickness(1);
            _readWiredSnapshotButton.ToolTip = "读取型号指纹、灯效块、调色板和 KEY / FN1";
            _readWiredSnapshotButton.Click += async delegate { await ReadWiredKeyboardSnapshotAsync(); };
            kbSnapTools.Children.Add(_readWiredSnapshotButton);

            Button fullProfiles = CreateAulaIconActionButton("\uE8F1", "完整配置档");
            fullProfiles.Margin = new Thickness(0, 0, 8, 8);
            fullProfiles.BorderBrush = BorderColorBrush;
            fullProfiles.BorderThickness = new Thickness(1);
            fullProfiles.Click += delegate
            {
                if (_busy) return;
                List<HidEndpoint> candidates = GetWiredKeyboardFeatureCandidates();
                F87BoardLibrary library = new F87BoardLibrary(Path.Combine(Environment.GetFolderPath(
                    Environment.SpecialFolder.LocalApplicationData), "PulseDrive", "board-profiles"));
                SetBusy(true);
                try
                {
                    new F87BoardProfilesWindow(BoardService(), _scanError == null && candidates.Count == 1 ?
                        candidates[0] : null, library) { Owner = this }.ShowDialog();
                }
                finally { SetBusy(false); UpdateSelectedDevice(); }
            };
            kbSnapTools.Children.Add(fullProfiles);

            Button recover = CreateAulaIconActionButton("\uE777", "备份与恢复");
            recover.Margin = new Thickness(0, 0, 0, 8);
            recover.BorderBrush = BorderColorBrush;
            recover.BorderThickness = new Thickness(1);
            recover.Click += async delegate { await WiredToolsAsync(true); };
            kbSnapTools.Children.Add(recover);
            kbSnapCardBody.Children.Add(kbSnapTools);
            kbTabBackupPage.Children.Add(CreateAulaCard(kbSnapCardBody));
            kbTabBackupPage.Visibility = Visibility.Visible;
            // --- Keyboard Tab 2: 灯光与律动 ---
            StackPanel kbLightQuickBody = new StackPanel();
            DockPanel lightTitle = new DockPanel();
            _lightingPause.Height = _lightingPause.MinHeight = 24;
            _lightingPause.Width = _lightingPause.MinWidth = 28;
            _lightingPause.Margin = new Thickness(6, 0, 0, 0);
            AutomationProperties.SetAutomationId(_lightingPause, "PauseKeyboardLighting");
            _lightingPause.Click += delegate
            {
                _lightingPaused = !_lightingPaused;
                ((TextBlock)_lightingPause.Content).Text = _lightingPaused ? "\uE768" : "\uE769";
                _lightingPause.ToolTip = _lightingPaused ? "继续灯效预览" : "暂停灯效预览";
                AutomationProperties.SetName(_lightingPause, (string)_lightingPause.ToolTip);
                UpdateLightingPreview();
            };
            DockPanel.SetDock(_lightingPause, Dock.Right);
            DockPanel.SetDock(_lightingStatus, Dock.Right);
            lightTitle.Children.Add(_lightingPause);
            lightTitle.Children.Add(_lightingStatus);
            lightTitle.Children.Add(CreateAulaCardHeading("灯光设置", null));
            kbLightQuickBody.Children.Add(lightTitle);
            WrapPanel kbLightQuickTools = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
            StackPanel kbLightColorBody = new StackPanel();
            kbLightColorBody.Children.Add(CreateAulaCardHeading("颜色", null));
            WrapPanel kbColorTools = new WrapPanel { Margin = new Thickness(0, 16, 0, 0) };

            _applyKeyboardPerKeyButton = CreateAulaIconActionButton("\uE790", "逐键 RGB 配色", true);
            _applyKeyboardPerKeyButton.Margin = new Thickness(0, 0, 8, 8);
            _applyKeyboardPerKeyButton.Click += async delegate { await EditWiredColorsAsync(); };
            kbColorTools.Children.Add(_applyKeyboardPerKeyButton);

            Button musicCatalogButton = CreateAulaIconActionButton("\uE8D6", "官方音乐律动");
            musicCatalogButton.Margin = new Thickness(0, 0, 8, 8);
            musicCatalogButton.ToolTip = "USB 有线 · 跟随系统播放音量";
            musicCatalogButton.Click += delegate { OpenKeyboardMusic(); };
            kbColorTools.Children.Add(musicCatalogButton);

            Button wiredSettings = CreateAulaIconActionButton("\uE793", "20 种灯效与 91 调色槽");
            wiredSettings.Margin = new Thickness(0, 0, 8, 8);
            wiredSettings.BorderBrush = BorderColorBrush;
            wiredSettings.BorderThickness = new Thickness(1);
            wiredSettings.Click += async delegate { await WiredToolsAsync(false); };
            kbLightQuickTools.Children.Add(wiredSettings);

            _applyKeyboardAllKeysButton = CreateAulaIconActionButton("\uE7B3", "全键设为单色");
            _applyKeyboardAllKeysButton.Margin = new Thickness(0, 0, 8, 8);
            _applyKeyboardAllKeysButton.BorderBrush = BorderColorBrush;
            _applyKeyboardAllKeysButton.BorderThickness = new Thickness(1);
            _applyKeyboardAllKeysButton.Click += async delegate { await EditWiredColorsAsync(true); };
            kbColorTools.Children.Add(_applyKeyboardAllKeysButton);

            _wiredColorsButton = CreateAulaIconActionButton("\uE70F", "有线逐键颜色");
            _wiredColorsButton.Margin = new Thickness(0, 0, 8, 8);
            _wiredColorsButton.BorderBrush = BorderColorBrush;
            _wiredColorsButton.BorderThickness = new Thickness(1);
            _wiredColorsButton.Click += async delegate { await EditWiredColorsAsync(); };
            kbColorTools.Children.Add(_wiredColorsButton);

            Button lightingCatalogButton = CreateAulaIconActionButton("\uE82D", "官方灯效目录 (只读)");
            lightingCatalogButton.Margin = new Thickness(0, 0, 0, 8);
            lightingCatalogButton.BorderBrush = BorderColorBrush;
            lightingCatalogButton.BorderThickness = new Thickness(1);
            lightingCatalogButton.ToolTip = "只读查看官方 LedOpt1..20；不读取或写入设备";
            lightingCatalogButton.Click += delegate
            {
                new F87ProLightingCatalogWindow { Owner = this }.ShowDialog();
            };
            kbLightQuickTools.Children.Add(lightingCatalogButton);
            StackPanel kbLightFormBody = new StackPanel();
            kbLightFormBody.Children.Add(CreateAulaCardHeading("亮度与速度", null));

            _keyboardEffect = new ComboBox { Width = 260, Height = 34, HorizontalAlignment = HorizontalAlignment.Left };
            foreach (F87ProOfficialLightingOption option in
                F87ProOfficialLightingCatalog.All.OrderBy(item => item.HardwareId))
            {
                int effectId = option.HardwareId;
                bool supported = F87ProWirelessControlCodec.IsSupportedEffect(effectId);
                _sampleEffect.Items.Add(new ComboBoxItem
                {
                    Content = option.Name, Tag = effectId, IsEnabled = !option.IsCustom,
                    ToolTip = option.IsCustom ? "自定义模式需要逐键配色" : "本地预览 · " + option.Name
                });
                _keyboardEffect.Items.Add(new ComboBoxItem
                {
                    Content = option.Name + (supported ? String.Empty :
                        option.IsCustom ? "（逐键配色）" : "（待验证）"),
                    Tag = effectId,
                    IsEnabled = supported,
                    ToolTip = "AULA 硬件编号 " + effectId + " · 无线映射待真机核对"
                });
            }
            _keyboardEffect.SelectedIndex = -1;
            _sampleEffect.SelectedIndex = 3;

            _keyboardBrightness = new ComboBox { Width = 200, Height = 34, HorizontalAlignment = HorizontalAlignment.Left };
            _keyboardSpeed = new ComboBox { Width = 200, Height = 34, HorizontalAlignment = HorizontalAlignment.Left };
            for (int value = 0; value <= 4; value++)
            {
                _keyboardBrightness.Items.Add(value);
                _keyboardSpeed.Items.Add(value);
                _sampleBrightness.Items.Add(value);
                _sampleSpeed.Items.Add(value);
            }
            _sampleBrightness.SelectedIndex = 4;
            _sampleSpeed.SelectedIndex = 2;
            _keyboardBrightness.SelectedIndex = -1;
            _keyboardSpeed.SelectedIndex = -1;

            _keyboardColorMode = new ComboBox { Width = 200, Height = 34, HorizontalAlignment = HorizontalAlignment.Left };
            _keyboardColorMode.Items.Add("频谱");
            _keyboardColorMode.Items.Add("单色");
            _keyboardColorMode.SelectedIndex = 0;
            _keyboardColor = new TextBox
            {
                Text = "#FFFFFF",
                Width = 200,
                Height = 34,
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalContentAlignment = VerticalAlignment.Center,
                Padding = new Thickness(8, 0, 8, 0),
                MaxLength = 7
            };

            _keyboardEffect.Visibility = Visibility.Collapsed;
            kbLightQuickBody.Children.Add(_keyboardEffect);
            _deviceChoices = CreateKeyboardEffectChoices(_keyboardEffect);
            _sampleChoices = CreateKeyboardEffectChoices(_sampleEffect);
            kbLightQuickBody.Children.Add(_deviceChoices);
            kbLightQuickBody.Children.Add(_sampleChoices);
            _keyboardBrightness.Visibility = Visibility.Collapsed;
            _keyboardSpeed.Visibility = Visibility.Collapsed;
            kbLightFormBody.Children.Add(_keyboardBrightness);
            kbLightFormBody.Children.Add(_keyboardSpeed);
            AddKeyboardLightingField(_deviceLevels, "亮度",
                CreateKeyboardLevelSlider(_keyboardBrightness, "键盘灯光亮度"));
            AddKeyboardLightingField(_deviceLevels, "速度",
                CreateKeyboardLevelSlider(_keyboardSpeed, "键盘灯效速度"));
            AddKeyboardLightingField(_sampleLevels, "亮度", CreateKeyboardLevelSlider(_sampleBrightness, "预览亮度"));
            AddKeyboardLightingField(_sampleLevels, "速度", CreateKeyboardLevelSlider(_sampleSpeed, "预览速度"));
            kbLightFormBody.Children.Add(_deviceLevels);
            kbLightFormBody.Children.Add(_sampleLevels);
            _keyboardColorMode.Width = Double.NaN;
            _keyboardColorMode.HorizontalAlignment = HorizontalAlignment.Stretch;
            _keyboardColor.Width = Double.NaN;
            _keyboardColor.HorizontalAlignment = HorizontalAlignment.Stretch;
            _sampleColorMode.Items.Add("频谱");
            _sampleColorMode.Items.Add("单色");
            _sampleColorMode.SelectedIndex = 0;
            _sampleColorMode.Height = 34;
            _sampleColor.VerticalContentAlignment = VerticalAlignment.Center;
            _sampleColor.Padding = new Thickness(8, 0, 8, 0);
            AutomationProperties.SetName(_sampleColor, "预览单色值");
            AutomationProperties.SetName(_sampleColorMode, "预览颜色模式");
            AddKeyboardLightingField(_sampleColors, "颜色模式", _sampleColorMode);
            _sampleColors.Children.Add(CreateSampleSwatches());
            _sampleColors.Children.Add(_sampleColor);
            _deviceColorModeLabel = AddKeyboardLightingField(_deviceColors, "颜色模式", _keyboardColorMode);
            _deviceColorValueLabel = AddKeyboardLightingField(_deviceColors, "单色值", _keyboardColor);
            kbLightColorBody.Children.Add(_sampleColors);
            kbLightColorBody.Children.Add(_deviceColors);
            foreach (ComboBox control in new[] { _sampleEffect, _sampleBrightness, _sampleSpeed, _sampleColorMode })
                control.SelectionChanged += delegate { UpdateLightingPreview(); };
            _sampleColor.TextChanged += delegate { UpdateLightingPreview(); };
            StateChanged += delegate { UpdateLightingPreview(); };
            kbLightColorBody.Children.Add(kbColorTools);

            WrapPanel keyboardLightActions = new WrapPanel { Margin = new Thickness(0, 16, 0, 0) };
            _readSettingsButton = CreateAulaIconActionButton("\uE72C", "读取键盘设置");
            _readSettingsButton.BorderBrush = BorderColorBrush;
            _readSettingsButton.BorderThickness = new Thickness(1);
            _readSettingsButton.Margin = new Thickness(0, 0, 8, 8);
            _readSettingsButton.Click += async delegate { await ReadKeyboardSettingsAsync(); };
            keyboardLightActions.Children.Add(_readSettingsButton);

            _applyKeyboardEffectButton = CreateAulaIconActionButton("\uE73E", "应用灯效", true);
            _applyKeyboardEffectButton.Margin = new Thickness(0, 0, 0, 8);
            _applyKeyboardEffectButton.Click += async delegate { await ApplyKeyboardEffectAsync(); };
            keyboardLightActions.Children.Add(_applyKeyboardEffectButton);
            kbLightFormBody.Children.Add(keyboardLightActions);
            kbLightQuickTools.Margin = new Thickness(0);
            kbLightFormBody.Children.Add(kbLightQuickTools);
            foreach (StackPanel column in new[] { kbLightQuickBody, kbLightFormBody, kbLightColorBody })
            {
                HubReveal.Mark((FrameworkElement)column.Children[0], 1);
                for (int i = 1; i < column.Children.Count; i++)
                    HubReveal.Mark((FrameworkElement)column.Children[i], column == kbLightColorBody ? 3 : 2);
            }
            Grid keyboardLightingColumns = new Grid();
            AutomationProperties.SetAutomationId(keyboardLightingColumns, "KeyboardLightingColumns");
            keyboardLightingColumns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.5, GridUnitType.Star) });
            keyboardLightingColumns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            keyboardLightingColumns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            Border keyboardEffectsSection = CreateAulaCard(kbLightQuickBody);
            keyboardEffectsSection.Padding = new Thickness(32, 24, 32, 24);
            Border keyboardLevelsSection = CreateAulaCard(kbLightFormBody);
            Border keyboardColorSection = CreateAulaCard(kbLightColorBody);
            Grid.SetColumn(keyboardLevelsSection, 1);
            Grid.SetColumn(keyboardColorSection, 2);
            keyboardEffectsSection.Margin = new Thickness(0, 0, 2, 0);
            keyboardLevelsSection.Margin = new Thickness(0, 0, 2, 0);
            keyboardColorSection.Margin = new Thickness(0);
            keyboardLightingColumns.Children.Add(keyboardEffectsSection);
            keyboardLightingColumns.Children.Add(keyboardLevelsSection);
            keyboardLightingColumns.Children.Add(keyboardColorSection);
            kbTabLightPage.Children.Add(keyboardLightingColumns);

            // --- Keyboard Tab 3: 设置与配置档 ---
            StackPanel kbPerfBody = new StackPanel();
            kbPerfBody.Children.Add(CreateAulaCardHeading("休眠与防抖", null));
            Grid keyboardPerfRows = new Grid { Margin = new Thickness(0, 8, 0, 0) };
            keyboardPerfRows.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(120) });
            keyboardPerfRows.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            keyboardPerfRows.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            keyboardPerfRows.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            _keyboardSleep = new ComboBox { Width = 200, Height = 34, HorizontalAlignment = HorizontalAlignment.Left, SelectedValuePath = "Tag" };
            decimal[] officialSleepMinutes = { 1m, 1.5m, 2m, 3m, 4m, 5m, 10m, 15m, 20m };
            foreach (decimal minutes in officialSleepMinutes)
            {
                string label = minutes == 1.5m
                    ? "90 秒"
                    : minutes.ToString("0", CultureInfo.InvariantCulture) + " 分钟";
                _keyboardSleep.Items.Add(new ComboBoxItem
                {
                    Content = label,
                    Tag = minutes
                });
            }
            _keyboardSleep.SelectedIndex = -1;
            _keyboardDebounce = new ComboBox { Width = 200, Height = 34, HorizontalAlignment = HorizontalAlignment.Left };
            for (int milliseconds = 1; milliseconds <= 5; milliseconds++)
            {
                _keyboardDebounce.Items.Add(milliseconds + " ms");
            }
            _keyboardDebounce.SelectedIndex = -1;
            AddSettingsControlRow(keyboardPerfRows, 0, "休眠时间", _keyboardSleep);
            AddSettingsControlRow(keyboardPerfRows, 1, "按键防抖", _keyboardDebounce);
            kbPerfBody.Children.Add(keyboardPerfRows);

            StackPanel keyboardParameterActions = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(120, 10, 0, 0) };
            _applyKeyboardSleepButton = CreateAulaIconActionButton("\uE708", "应用休眠");
            _applyKeyboardSleepButton.BorderBrush = BorderColorBrush;
            _applyKeyboardSleepButton.BorderThickness = new Thickness(1);
            _applyKeyboardSleepButton.Click += async delegate { await ApplyKeyboardSleepAsync(); };
            keyboardParameterActions.Children.Add(_applyKeyboardSleepButton);
            _applyKeyboardDebounceButton = CreateAulaIconActionButton("\uE945", "应用防抖");
            _applyKeyboardDebounceButton.Margin = new Thickness(8, 0, 0, 0);
            _applyKeyboardDebounceButton.BorderBrush = BorderColorBrush;
            _applyKeyboardDebounceButton.BorderThickness = new Thickness(1);
            _applyKeyboardDebounceButton.Click += async delegate { await ApplyKeyboardDebounceAsync(); };
            keyboardParameterActions.Children.Add(_applyKeyboardDebounceButton);
            kbPerfBody.Children.Add(keyboardParameterActions);
            kbTabSettingsPage.Children.Add(CreateAulaCard(kbPerfBody));

            StackPanel profilePanel = new StackPanel();
            profilePanel.Children.Add(CreateAulaCardHeading("无线灯效配置档", null));
            _keyboardProfile = new ComboBox { Height = 34, Width = 260, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 8, 0, 0) };
            _keyboardProfile.SelectionChanged += delegate
            {
                if (!_updatingKeyboardProfiles)
                {
                    UpdateSelectedDevice();
                }
            };
            profilePanel.Children.Add(_keyboardProfile);

            WrapPanel profileActions = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
            _saveKeyboardProfileButton = CreateAulaProfileButton("\uE74E", "保存当前", true);
            _saveKeyboardProfileButton.Margin = new Thickness(0, 0, 6, 6);
            _saveKeyboardProfileButton.Click += delegate { SaveCurrentKeyboardProfile(); };
            profileActions.Children.Add(_saveKeyboardProfileButton);
            _applyKeyboardProfileButton = CreateAulaProfileButton("\uE73E", "应用档案", true);
            _applyKeyboardProfileButton.Margin = new Thickness(0, 0, 6, 6);
            _applyKeyboardProfileButton.Click += async delegate { await ApplySelectedKeyboardProfileAsync(); };
            profileActions.Children.Add(_applyKeyboardProfileButton);
            _importKeyboardProfileButton = CreateAulaProfileButton("\uE8B5", "导入");
            _importKeyboardProfileButton.Margin = new Thickness(0, 0, 6, 6);
            _importKeyboardProfileButton.Click += delegate { ImportKeyboardProfile(); };
            profileActions.Children.Add(_importKeyboardProfileButton);
            _exportKeyboardProfileButton = CreateAulaProfileButton("\uE74D", "导出");
            _exportKeyboardProfileButton.Margin = new Thickness(0, 0, 6, 6);
            _exportKeyboardProfileButton.Click += delegate { ExportSelectedKeyboardProfile(); };
            profileActions.Children.Add(_exportKeyboardProfileButton);
            _copyKeyboardProfileButton = CreateAulaProfileButton("\uE8C8", "复制");
            _copyKeyboardProfileButton.Margin = new Thickness(0, 0, 6, 6);
            _copyKeyboardProfileButton.Click += delegate { CopySelectedKeyboardProfile(); };
            profileActions.Children.Add(_copyKeyboardProfileButton);
            _renameKeyboardProfileButton = CreateAulaProfileButton("\uE70F", "重命名");
            _renameKeyboardProfileButton.Margin = new Thickness(0, 0, 6, 6);
            _renameKeyboardProfileButton.Click += delegate { RenameSelectedKeyboardProfile(); };
            profileActions.Children.Add(_renameKeyboardProfileButton);
            _deleteKeyboardProfileButton = CreateAulaProfileButton("\uE74D", "删除");
            _deleteKeyboardProfileButton.Margin = new Thickness(0, 0, 0, 6);
            _deleteKeyboardProfileButton.Click += delegate { DeleteSelectedKeyboardProfile(); };
            profileActions.Children.Add(_deleteKeyboardProfileButton);
            profilePanel.Children.Add(profileActions);
            _keyboardProfileStatus = new TextBlock
            {
                Text = "尚无配置档",
                FontSize = 12,
                Foreground = DriverTheme.Text,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 4, 0, 0)
            };
            profilePanel.Children.Add(_keyboardProfileStatus);
            kbTabProfilesPage.Children.Add(CreateAulaCard(profilePanel));
            kbTabProfilesPage.Children.Add(kbTabBackupPage);

            StackPanel kbCatalogBody = new StackPanel();
            kbCatalogBody.Children.Add(CreateAulaCardHeading("设备资料", null));
            Button featureCatalogButton = CreateAulaIconActionButton("\uE82D", "官方能力目录 (只读)");
            featureCatalogButton.Margin = new Thickness(0, 8, 0, 0);
            featureCatalogButton.HorizontalAlignment = HorizontalAlignment.Left;
            featureCatalogButton.BorderBrush = BorderColorBrush;
            featureCatalogButton.BorderThickness = new Thickness(1);
            featureCatalogButton.ToolTip = "只读查看官方 UI 能力与当前复刻边界";
            featureCatalogButton.Click += delegate
            {
                new F87ProOfficialFeatureCatalogWindow { Owner = this }.ShowDialog();
            };
            kbCatalogBody.Children.Add(featureCatalogButton);
            WrapPanel keyboardReferenceTools = new WrapPanel { Margin = new Thickness(0, 12, 0, 0) };
            keyboardReferenceTools.Children.Add(_keyboardLayoutButton);
            keyboardReferenceTools.Children.Add(assignmentCatalogButton);
            kbCatalogBody.Children.Add(keyboardReferenceTools);
            kbTabOtherPage.Children.Add(CreateAulaCard(kbCatalogBody));

            _keyboardSettingsStatus = new TextBlock
            {
                Text = _keyboardControlMessage,
                FontSize = 12,
                Foreground = DriverTheme.Text,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(2, 2, 0, 0)
            };
            _keyboardPages.Add(kbTabLightPage);
            _keyboardPages.Add(kbTabKeysPage);
            _keyboardPages.Add(kbTabMacroPage);
            _keyboardPages.Add(kbTabSettingsPage);
            _keyboardPages.Add(kbTabProfilesPage);
            _keyboardPages.Add(kbTabOtherPage);
            _keyboardMusicEditor = new F87MusicWindow(BoardService(), null);
            _keyboardMusicEditor.OperationStateChanged += delegate(bool operating)
            {
                SetBusy(operating);
                if (!operating) UpdateSidebarStatus();
            };
            UIElement musicPage = _keyboardMusicEditor.DetachContent();
            musicPage.Visibility = Visibility.Collapsed;
            DriverTheme.ApplyScope((FrameworkElement)musicPage, false);
            _keyboardPages.Add(musicPage);
            foreach (UIElement page in _keyboardPages)
            {
                if (!Object.ReferenceEquals(page, kbTabKeysPage))
                    _keyboardSettingsPanel.Children.Add(page);
            }
            _keyboardSettingsPanel.Children.Add(_keyboardSettingsStatus);
            contentPanel.Children.Add(_keyboardSettingsPanel);

            StackPanel detailsCardBody = new StackPanel();
            detailsCardBody.Children.Add(CreateAulaCardHeading("连接信息", null));

            Grid details = new Grid { Margin = new Thickness(0, 6, 0, 0) };
            details.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            details.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            _connectionValue = new TextBlock
            {
                Text = "未扫描",
                FontSize = 13,
                Foreground = DriverTheme.Text
            };
            _interfaceValue = new TextBlock
            {
                Text = "未扫描",
                FontSize = 13,
                Foreground = DriverTheme.Text,
                TextWrapping = TextWrapping.Wrap
            };
            _footerStatus = new TextBlock
            {
                Text = "就绪",
                FontSize = 12,
                Foreground = MutedBrush,
                TextTrimming = TextTrimming.CharacterEllipsis,
                ToolTip = "就绪"
            };
            AddDetailRow(details, 0, "连接", _connectionValue);
            AddDetailRow(details, 1, "候选接口", _interfaceValue);
            detailsCardBody.Children.Add(details);
            _deviceDetails = CreateAulaCard(detailsCardBody);
            kbTabOtherPage.Children.Insert(0, _deviceDetails);

            Grid footer = new Grid
            {
                Margin = new Thickness(0, 10, 0, 0)
            };
            footer.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            footer.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            footer.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            footer.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            _operationProgress = new ProgressBar
            {
                Height = 2,
                IsIndeterminate = true,
                Visibility = Visibility.Collapsed,
                VerticalAlignment = VerticalAlignment.Top
            };
            Grid.SetColumnSpan(_operationProgress, 2);
            footer.Children.Add(_operationProgress);
            _footerStatus.Margin = new Thickness(0, 8, 16, 0);
            Grid.SetRow(_footerStatus, 1);
            footer.Children.Add(_footerStatus);
            TextBlock footerBrand = new TextBlock
            {
                Text = "PulseDrive",
                Foreground = MutedBrush,
                FontSize = 10,
                HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(0, 8, 0, 0)
            };
            _footerBrand = footerBrand;
            Grid.SetColumn(footerBrand, 1);
            Grid.SetRow(footerBrand, 1);
            footer.Children.Add(footerBrand);
            Grid.SetRow(footer, 3);
            main.Children.Add(footer);

            _deviceHome = new DeviceHome(LoadMouseImage(_mouseAppearance),
                F87ProKeyboardLayoutWindow.LoadOfficialKeyboardArtwork(), SelectDevice);
            Grid.SetRow(_deviceHome, 1);
            Grid.SetColumnSpan(_deviceHome, 2);
            root.Children.Add(_deviceHome);
            PreviewKeyDown += delegate(object sender, System.Windows.Input.KeyEventArgs e)
            {
                if (_deviceHome.Launching && e.Key == System.Windows.Input.Key.Escape)
                {
                    _deviceHome.FinishIntro();
                    e.Handled = true;
                }
            };
            SetHomeVisible(true);
            UpdateThemeButton();
            UpdateNavigation();
            UpdateSelectedDevice();
            Closing += delegate(object sender, CancelEventArgs eventArgs)
            {
                if (_keyboardMusicEditor.CancelOperation())
                {
                    eventArgs.Cancel = true;
                    _exitRequested = false;
                    SetFooterMessage("正在停止律动并恢复原配置");
                    return;
                }
                if (_mouseEditor.IsOperating)
                {
                    eventArgs.Cancel = true;
                    _exitRequested = false;
                    _mouseEditor.CancelOperation();
                    SetFooterMessage("正在取消操作并等待设备恢复");
                    return;
                }
                if (_busy)
                {
                    if (CancelWiredSnapshotIfRunning())
                    {
                        eventArgs.Cancel = true;
                        _exitRequested = false;
                        return;
                    }
                    eventArgs.Cancel = true;
                    _exitRequested = false;
                    SetFooterMessage("设备操作结束后才能关闭");
                    return;
                }
                if (!_exitRequested && _desktopShell.IsAvailable)
                {
                    eventArgs.Cancel = true;
                    Hide();
                    return;
                }
                if (_keyboardAssignmentEditor != null && !_keyboardAssignmentEditor.TryCloseEditor())
                {
                    eventArgs.Cancel = true;
                    _exitRequested = false;
                }
            };
            _keyboardEffect.SelectionChanged += delegate { UpdateSelectedDevice(); };
            _keyboardBrightness.SelectionChanged += delegate { UpdateSelectedDevice(); };
            _keyboardSpeed.SelectionChanged += delegate { UpdateSelectedDevice(); };
            _keyboardColorMode.SelectionChanged += delegate { UpdateSelectedDevice(); };
            _keyboardColor.TextChanged += delegate
            {
                _keyboardColorExplicitlySet = true;
                UpdateSelectedDevice();
            };
            _keyboardSleep.SelectionChanged += delegate { UpdateSelectedDevice(); };
            _keyboardDebounce.SelectionChanged += delegate { UpdateSelectedDevice(); };
            Loaded += async delegate
            {
                _contentLayoutAnimated = true;
                RefreshKeyboardProfiles(null);
                if (_initialBatteryRefreshStarted)
                {
                    return;
                }
                _initialBatteryRefreshStarted = true;
                await RefreshDevicesAsync();
                if (_desktopShell.BatteryAutoRefreshEnabled)
                {
                    _batteryRefreshTimer.Start();
                    await RefreshBatteryObservationsAsync(false);
                }
            };
            Closed += delegate
            {
                _batteryRefreshTimer.Stop();
                CloseSidebarPopups();
                DriverTheme.AppearanceChanged -= OnAppearanceChanged;
            };
            DriverTheme.AppearanceChanged += OnAppearanceChanged;
            SizeChanged += delegate
            {
                bool compact = ActualWidth < 1200;
                if (compact != _lastAutomaticSidebarCollapse)
                {
                    _lastAutomaticSidebarCollapse = compact;
                    SetSidebarCollapsed(compact, IsLoaded);
                }
            };
        }

        private static Brush Brush(string value)
        {
            return new SolidColorBrush((Color)ColorConverter.ConvertFromString(value));
        }

        private static Border CreateCard(UIElement child)
        {
            return new Border
            {
                Background = DriverTheme.Surface,
                BorderBrush = BorderColorBrush,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(18, 16, 18, 16),
                Margin = new Thickness(0, 0, 0, 14),
                Child = child
            };
        }

        private static Border CreateAulaCard(UIElement child)
        {
            return new Border
            {
                Background = DriverTheme.Surface,
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(24),
                Margin = new Thickness(0, 0, 0, 2),
                Child = child
            };
        }

        private static StackPanel CreateAulaCardHeading(string title, string subtitle)
        {
            return CreateCardHeading(title, subtitle);
        }

        private static TextBlock AddKeyboardLightingField(StackPanel panel, string label, FrameworkElement field)
        {
            TextBlock caption = new TextBlock
            {
                Text = label,
                FontSize = 14,
                Foreground = TextBrush,
                Margin = new Thickness(0, 16, 0, 8)
            };
            panel.Children.Add(caption);
            panel.Children.Add(field);
            return caption;
        }

        private FrameworkElement CreateSampleSwatches()
        {
            UniformGrid palette = new UniformGrid { Columns = 7, Margin = new Thickness(0, 10, 0, 10) };
            foreach (string hex in new[] { "#FD5268", "#FF952E", "#F2CC40", "#18CE92", "#23A7E8", "#8C71FF", "#F159B4" })
            {
                string color = hex;
                Button swatch = DriverTheme.IconButton("", "预览 " + color);
                swatch.Width = swatch.MinWidth = 24;
                swatch.Height = swatch.MinHeight = 28;
                swatch.Content = new EllipseShape { Width = 18, Height = 18, Fill = Brush(color),
                    StrokeThickness = 1, Stroke = DriverTheme.Line };
                swatch.Click += delegate { _sampleColor.Text = color; _sampleColorMode.SelectedIndex = 1; };
                palette.Children.Add(swatch);
            }
            return palette;
        }

        private void UpdateLightingPreview()
        {
            bool local = _useSampleLighting;
            ComboBoxItem selected = (local ? _sampleEffect : _keyboardEffect).SelectedItem as ComboBoxItem;
            int effect = selected == null ? -1 : (int)selected.Tag;
            int brightness = (local ? _sampleBrightness : _keyboardBrightness).SelectedIndex;
            int speed = (local ? _sampleSpeed : _keyboardSpeed).SelectedIndex;
            bool single = (local ? _sampleColorMode : _keyboardColorMode).SelectedIndex == 1;
            _sampleColor.Visibility = single ? Visibility.Visible : Visibility.Collapsed;
            Color? color = null;
            if (single)
            {
                F87RgbColor rgb;
                if (TryParseKeyboardColor(local ? _sampleColor.Text : _keyboardColor.Text, out rgb))
                    color = Color.FromRgb(rgb.Red, rgb.Green, rgb.Blue);
                else effect = -1;
                if (local) _sampleColor.BorderBrush = color.HasValue ? DriverTheme.InputBorder : DriverTheme.Danger;
            }
            _lightingStatus.Text = local ? "本地预览" : "灯效预览";
            _lightingPause.IsEnabled = !_busy && effect > 1 && effect <= 18 && brightness > 0 &&
                SystemParameters.ClientAreaAnimation;
            _deviceArtwork.ConfigureKeyboardLightingPreview(
                _selectedDevice == DeviceFamily.AulaF87Pro && _keyboardPageIndex == 0 ? effect : 0,
                brightness, Math.Max(0, speed), color, _lightingPaused || _busy || WindowState == WindowState.Minimized);
        }

        private static FrameworkElement CreateKeyboardEffectChoices(ComboBox source)
        {
            UniformGrid choices = new UniformGrid
            {
                Columns = 3,
                Margin = new Thickness(0, 8, -8, 0)
            };
            foreach (ComboBoxItem option in source.Items)
            {
                ComboBoxItem selectedOption = option;
                string label = Convert.ToString(option.Content, CultureInfo.CurrentCulture)
                    .Replace("（逐键配色）", String.Empty).Replace("（待验证）", String.Empty);
                Button choice = new Button
                {
                    Content = label,
                    Background = DriverTheme.Fill6,
                    Foreground = DriverTheme.Text,
                    BorderBrush = Brushes.Transparent,
                    BorderThickness = new Thickness(0),
                    Padding = new Thickness(16, 0, 4, 0),
                    FontSize = 14,
                    FontWeight = FontWeights.Normal,
                    Cursor = System.Windows.Input.Cursors.Hand,
                    FocusVisualStyle = null,
                    Template = CreateKeyboardEffectChoiceTemplate()
                };
                choice.Height = 32;
                choice.MinHeight = 32;
                choice.HorizontalContentAlignment = HorizontalAlignment.Stretch;
                choice.Margin = new Thickness(0, 0, 8, 8);
                choice.ToolTip = option.ToolTip;
                AutomationProperties.SetName(choice, label);
                Grid content = new Grid();
                content.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                content.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                OfficialVectorIcon icon = new OfficialVectorIcon(GetKeyboardEffectIconName(label))
                {
                    Width = 12,
                    Height = 12,
                    Foreground = DriverTheme.Text,
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(0, 0, 8, 0)
                };
                content.Children.Add(icon);
                TextBlock text = new TextBlock
                {
                    Text = label,
                    FontSize = 14,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    TextWrapping = TextWrapping.NoWrap,
                    VerticalAlignment = VerticalAlignment.Center
                };
                Grid.SetColumn(text, 1);
                content.Children.Add(text);
                choice.Content = content;
                Action refresh = delegate
                {
                    bool selected = Object.ReferenceEquals(source.SelectedItem, selectedOption);
                    choice.Background = selected ? DriverTheme.Headline : DriverTheme.Fill6;
                    choice.Foreground = selected ? DriverTheme.OnAccent : DriverTheme.Text;
                    text.Foreground = selected ? DriverTheme.OnAccent : DriverTheme.Text;
                    icon.Foreground = selected ? DriverTheme.OnAccent : DriverTheme.Text;
                    choice.IsEnabled = source.IsEnabled && selectedOption.IsEnabled;
                };
                Action refreshOutline = delegate
                {
                    if (!choice.IsLoaded) return;
                    Border outline = choice.Template.FindName(
                        "KeyboardEffectStateOutline", choice) as Border;
                    SolidColorBrush outlineBrush = outline == null
                        ? null : outline.BorderBrush as SolidColorBrush;
                    if (outline == null) return;
                    if (outlineBrush == null || outlineBrush.IsFrozen)
                    {
                        outlineBrush = new SolidColorBrush(Colors.Transparent);
                        outline.BorderBrush = outlineBrush;
                    }
                    Color target = !choice.IsEnabled ? Colors.Transparent :
                        choice.IsKeyboardFocused ? ((SolidColorBrush)DriverTheme.Orange).Color :
                        choice.IsPressed ? ((SolidColorBrush)DriverTheme.Accent).Color :
                        choice.IsMouseOver ? ((SolidColorBrush)DriverTheme.InputBorder).Color :
                        Colors.Transparent;
                    DriverTheme.TransitionColor(
                        outlineBrush,
                        target,
                        120,
                        choice.IsLoaded && SystemParameters.ClientAreaAnimation);
                };
                choice.Click += delegate
                {
                    source.SelectedItem = selectedOption;
                    refreshOutline();
                };
                choice.Loaded += delegate { refreshOutline(); };
                choice.MouseEnter += delegate { refreshOutline(); };
                choice.MouseLeave += delegate { refreshOutline(); };
                choice.IsKeyboardFocusedChanged += delegate { refreshOutline(); };
                choice.PreviewMouseLeftButtonDown += delegate { refreshOutline(); };
                choice.PreviewMouseLeftButtonUp += delegate { refreshOutline(); };
                choice.LostMouseCapture += delegate { refreshOutline(); };
                choice.PreviewKeyDown += delegate { refreshOutline(); };
                choice.PreviewKeyUp += delegate { refreshOutline(); };
                DependencyPropertyDescriptor.FromProperty(
                    ButtonBase.IsPressedProperty, typeof(ButtonBase)).AddValueChanged(
                        choice, delegate { refreshOutline(); });
                choice.IsEnabledChanged += delegate { choice.Opacity = choice.IsEnabled ? 1 : .48; refreshOutline(); };
                source.SelectionChanged += delegate { refresh(); };
                source.IsEnabledChanged += delegate
                {
                    refresh();
                    refreshOutline();
                };
                refresh();
                choices.Children.Add(choice);
            }
            return choices;
        }

        private static ControlTemplate CreateKeyboardEffectChoiceTemplate()
        {
            ControlTemplate template = new ControlTemplate(typeof(Button));
            FrameworkElementFactory root = new FrameworkElementFactory(typeof(Grid));
            FrameworkElementFactory chrome = new FrameworkElementFactory(typeof(Border));
            chrome.Name = "KeyboardEffectChoiceChrome";
            chrome.SetValue(
                Border.BackgroundProperty,
                new TemplateBindingExtension(Control.BackgroundProperty));
            chrome.SetValue(
                Border.BorderBrushProperty,
                new TemplateBindingExtension(Control.BorderBrushProperty));
            chrome.SetValue(
                Border.BorderThicknessProperty,
                new TemplateBindingExtension(Control.BorderThicknessProperty));
            chrome.SetValue(Border.CornerRadiusProperty, new CornerRadius(4));
            root.AppendChild(chrome);

            FrameworkElementFactory content = new FrameworkElementFactory(typeof(Border));
            content.SetValue(Border.BackgroundProperty, Brushes.Transparent);
            content.SetValue(
                Border.PaddingProperty,
                new TemplateBindingExtension(Control.PaddingProperty));
            content.SetValue(Border.CornerRadiusProperty, new CornerRadius(4));
            FrameworkElementFactory presenter = new FrameworkElementFactory(typeof(ContentPresenter));
            presenter.SetValue(
                ContentPresenter.ContentProperty,
                new TemplateBindingExtension(ContentControl.ContentProperty));
            presenter.SetValue(
                ContentPresenter.HorizontalAlignmentProperty,
                new TemplateBindingExtension(Control.HorizontalContentAlignmentProperty));
            presenter.SetValue(
                ContentPresenter.VerticalAlignmentProperty,
                new TemplateBindingExtension(Control.VerticalContentAlignmentProperty));
            content.AppendChild(presenter);
            root.AppendChild(content);

            FrameworkElementFactory outline = new FrameworkElementFactory(typeof(Border));
            outline.Name = "KeyboardEffectStateOutline";
            outline.SetValue(Border.BorderBrushProperty, new SolidColorBrush(Colors.Transparent));
            outline.SetValue(Border.BorderThicknessProperty, new Thickness(1));
            outline.SetValue(Border.CornerRadiusProperty, new CornerRadius(4));
            outline.SetValue(UIElement.IsHitTestVisibleProperty, false);
            outline.SetValue(Panel.ZIndexProperty, 1);
            root.AppendChild(outline);
            template.VisualTree = root;
            return template;
        }

        private static string GetKeyboardEffectIconName(string label)
        {
            // This maps labels to visual assets only; effect IDs and behavior remain unchanged.
            switch (label)
            {
                case "关闭":
                    return "effect:off";
                case "常亮模式":
                    return "effect:neon";
                case "呼吸模式":
                    return "effect:breath";
                case "梦幻彩虹":
                    return "effect:normal";
                case "雨中漫步":
                    return "effect:rain";
                case "踏雪无痕":
                    return "effect:snow";
                case "川流不息":
                case "随波逐流":
                case "正弦光波":
                    return "effect:wave";
                case "左右扫描":
                    return "effect:scan";
                case "旋转风车":
                case "花开富贵":
                    return "effect:flowers";
                case "自定义模式":
                    return "effect:wind";
                default:
                    return "light";
            }
        }

        private static FrameworkElement CreateKeyboardLevelSlider(ComboBox source, string name)
        {
            Grid row = new Grid();
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(32) });
            Slider slider = new Slider
            {
                Minimum = 0,
                Maximum = 4,
                Template = DriverTheme.LevelSliderTemplate,
                BorderBrush = DriverTheme.ModalSurface,
                IsMoveToPointEnabled = true,
                TickFrequency = 1,
                IsSnapToTickEnabled = true,
                SmallChange = 1,
                LargeChange = 1,
                VerticalAlignment = VerticalAlignment.Center
            };
            AutomationProperties.SetName(slider, name);
            TextBlock value = new TextBlock
            {
                Foreground = DriverTheme.Secondary,
                FontWeight = FontWeights.SemiBold,
                TextAlignment = TextAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(value, 1);
            row.Children.Add(slider);
            row.Children.Add(value);
            bool updating = false;
            Action refresh = delegate
            {
                updating = true;
                slider.IsEnabled = source.IsEnabled;
                slider.Value = Math.Max(0, source.SelectedIndex);
                value.Text = source.SelectedIndex < 0 ? "--" : source.SelectedIndex.ToString(CultureInfo.InvariantCulture);
                updating = false;
            };
            slider.ValueChanged += delegate
            {
                if (!updating) source.SelectedIndex = (int)Math.Round(slider.Value);
            };
            source.SelectionChanged += delegate { refresh(); };
            source.IsEnabledChanged += delegate { refresh(); };
            refresh();
            return row;
        }

        private void OpenKeyboardMusic()
        {
            if (_busy || !CanLeaveKeyboardAssignmentEditor()) return;
            int previousPage = _keyboardPageIndex;
            _keyboardPageIndex = 6;
            _sectionTitle.Text = "音乐律动";
            SetPageVisibility(_keyboardPages, 6);
            UpdateContentLayout();
            UpdateSectionNavigation();
            if (previousPage != 6) EnterDevicePage(false);
        }

        private Button CreateKeyboardLayerButton(string label, F87KeyAssignmentLayer layer)
        {
            Button button = new Button
            {
                Content = new TextBlock { Text = label, Width = 70, TextAlignment = TextAlignment.Left },
                Height = 32,
                MinHeight = 32,
                Width = 120,
                Padding = new Thickness(8, 0, 8, 0),
                Margin = new Thickness(0, 0, 0, 8),
                HorizontalAlignment = HorizontalAlignment.Center,
                Background = DriverTheme.Fill,
                Foreground = TextBrush,
                BorderThickness = new Thickness(1),
                BorderBrush = Brushes.Transparent
            };
            AutomationProperties.SetAutomationId(button,
                layer == F87KeyAssignmentLayer.Key ? "KeyboardLayerKey" : "KeyboardLayerFn1");
            AutomationProperties.SetName(button, label);
            ApplyButtonTemplate(button, keyboardGlass: true);
            button.Click += delegate
            {
                if (_busy || _keyboardAssignmentEditor == null) return;
                _keyboardAssignmentEditor.SelectKey(_selectedKeyboardKeyNumber, layer);
                UpdateKeyboardAssignmentSelection();
            };
            return button;
        }

        private void EnsureKeyboardAssignmentEditor()
        {
            if (_keyboardAssignmentEditor != null) return;
            List<HidEndpoint> candidates = GetWiredKeyboardFeatureCandidates();
            _keyboardAssignmentEditor = new F87ProAssignmentDraftWindow(
                _keyboardWiredAssignment,
                _scanError == null && candidates.Count == 1 ? candidates[0] : null,
                BoardService(),
                _keyboardEditorLocalDataRoot);
            _keyboardAssignmentHost.Children.Add(_keyboardAssignmentEditor.DetachEditorContent(this));
            _keyboardAssignmentEditor.SelectionChanged += delegate(int keyNumber, F87KeyAssignmentLayer layer)
            {
                UpdateKeyboardAssignmentSelection();
            };
            _keyboardAssignmentEditor.OperationStateChanged += delegate(bool operating)
            {
                SetBusy(operating);
                if (!operating) UpdateSidebarStatus();
            };
            UpdateKeyboardAssignmentSelection();
        }

        private void SelectKeyboardKey(int keyNumber)
        {
            if (_busy || _selectedDevice != DeviceFamily.AulaF87Pro || _keyboardPageIndex != 1)
                return;
            EnsureKeyboardAssignmentEditor();
            _keyboardAssignmentEditor.SelectKey(keyNumber, _selectedKeyboardLayer);
            UpdateKeyboardAssignmentSelection();
        }

        private void UpdateKeyboardAssignmentSelection()
        {
            if (_keyboardAssignmentEditor != null)
            {
                _selectedKeyboardKeyNumber = _keyboardAssignmentEditor.SelectedKeyNumber;
                _selectedKeyboardLayer = _keyboardAssignmentEditor.SelectedLayer;
            }
            _deviceArtwork.SelectedKeyboardKeyNumber = _selectedKeyboardKeyNumber;
            bool primary = _selectedKeyboardLayer == F87KeyAssignmentLayer.Key;
            SetKeyboardLayerState(_keyboardDefaultLayerButton, primary);
            SetKeyboardLayerState(_keyboardFn1LayerButton, !primary);
        }

        private static void SetKeyboardLayerState(Button button, bool selected)
        {
            button.Background = selected ? DriverTheme.Headline : DriverTheme.Fill;
            button.Foreground = selected ? DriverTheme.OnAccent : TextBrush;
            button.SetValue(DriverTheme.IsPrimaryButtonProperty, selected);
            AutomationProperties.SetItemStatus(button, selected ? "selected" : "normal");
        }

        private bool CanLeaveKeyboardAssignmentEditor()
        {
            return _selectedDevice != DeviceFamily.AulaF87Pro || _keyboardPageIndex != 1 ||
                _keyboardAssignmentEditor == null || _keyboardAssignmentEditor.CanLeaveEditor();
        }

        private static StackPanel CreateCardHeading(string title, string subtitle)
        {
            StackPanel panel = new StackPanel();
            panel.Children.Add(new TextBlock
            {
                Text = title,
                FontSize = 15,
                FontWeight = FontWeights.SemiBold,
                Foreground = TextBrush
            });
            if (!String.IsNullOrWhiteSpace(subtitle))
            {
                panel.Children.Add(new TextBlock
                {
                    Text = subtitle,
                    FontSize = 12,
                    Foreground = MutedBrush,
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(0, 3, 0, 0)
                });
            }
            return panel;
        }

        private static UIElement CreateSubTabStrip(string[] titles, UIElement[] pages)
        {
            StackPanel container = new StackPanel();
            WrapPanel strip = new WrapPanel { Margin = new Thickness(0, 0, 0, 12) };
            Button[] buttons = new Button[titles.Length];

            Action<int> selectTab = delegate(int selectedIndex)
            {
                for (int i = 0; i < buttons.Length; i++)
                {
                    bool active = i == selectedIndex;
                    buttons[i].Background = active ? AccentBrush : WhiteBrush;
                    buttons[i].Foreground = active ? DriverTheme.OnAccent : TextBrush;
                    buttons[i].BorderBrush = active ? AccentBrush : BorderColorBrush;
                    pages[i].Visibility = active ? Visibility.Visible : Visibility.Collapsed;
                }
            };

            for (int i = 0; i < titles.Length; i++)
            {
                int index = i;
                string raw = titles[i] ?? String.Empty;
                string glyph = String.Empty;
                string label = raw;
                if (raw.Length > 2 && raw[0] >= '\uE000' && raw[0] <= '\uF8FF' && raw[1] == ' ')
                {
                    glyph = raw.Substring(0, 1);
                    label = raw.Substring(2).TrimStart();
                }
                Button tabButton = String.IsNullOrEmpty(glyph)
                    ? CreateActionButton(label, WhiteBrush, TextBrush)
                    : CreateIconActionButton(glyph, label, WhiteBrush, TextBrush);
                tabButton.Padding = new Thickness(14, 7, 14, 7);
                tabButton.MinHeight = 34;
                tabButton.FontSize = 12.5;
                tabButton.BorderThickness = new Thickness(1);
                tabButton.Margin = new Thickness(0, 0, 8, 6);
                tabButton.Click += delegate { selectTab(index); };
                buttons[i] = tabButton;
                strip.Children.Add(tabButton);
            }

            container.Children.Add(strip);
            for (int i = 0; i < pages.Length; i++)
            {
                container.Children.Add(pages[i]);
            }

            if (buttons.Length > 0)
            {
                selectTab(0);
            }
            return container;
        }

        private static Button CreateActionButton(string text, Brush background, Brush foreground)
        {
            Button button = new Button
            {
                Content = text,
                Background = background,
                Foreground = foreground,
                BorderThickness = new Thickness(0),
                Padding = new Thickness(16, 9, 16, 9),
                FontSize = 13,
                FontWeight = FontWeights.SemiBold,
                Cursor = System.Windows.Input.Cursors.Hand,
                MinHeight = 36,
                FocusVisualStyle = null
            };
            ApplyButtonTemplate(button);
            return button;
        }

        private static Button CreateIconActionButton(string glyph, string text, Brush background, Brush foreground)
        {
            StackPanel content = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };
            content.Children.Add(new TextBlock
            {
                Text = glyph,
                FontFamily = new FontFamily("Segoe MDL2 Assets"),
                FontSize = 13.5,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 1, 7, 0)
            });
            content.Children.Add(new TextBlock
            {
                Text = text,
                VerticalAlignment = VerticalAlignment.Center
            });
            Button button = new Button
            {
                Content = content,
                Background = background,
                Foreground = foreground,
                BorderThickness = new Thickness(0),
                Padding = new Thickness(14, 8, 14, 8),
                FontSize = 13,
                FontWeight = FontWeights.SemiBold,
                Cursor = System.Windows.Input.Cursors.Hand,
                MinHeight = 36,
                FocusVisualStyle = null
            };
            ApplyButtonTemplate(button);
            return button;
        }

        private static Button CreateAulaIconActionButton(
            string glyph, string text, bool primary = false)
        {
            Button button = CreateIconActionButton(
                glyph,
                text,
                primary ? DriverTheme.PrimaryButtonSurface : DriverTheme.Surface,
                primary ? DriverTheme.OnAccent : TextBrush);
            button.BorderBrush = primary ? DriverTheme.PrimaryButtonSurface : BorderColorBrush;
            button.BorderThickness = new Thickness(1);
            if (primary) DriverTheme.MarkPrimary(button);
            button.IsEnabledChanged += delegate
            {
                button.Foreground = button.IsEnabled ? (primary ? DriverTheme.OnAccent : TextBrush) : DriverTheme.FocusBorder;
                button.BorderBrush = primary && button.IsEnabled ? DriverTheme.PrimaryButtonSurface : BorderColorBrush;
            };
            ApplyButtonTemplate(button);
            return button;
        }

        private static Button CreateProfileButton(string text, Brush background, Brush foreground)
        {
            Button button = CreateActionButton(text, background, foreground);
            button.Padding = new Thickness(10, 7, 10, 7);
            button.FontSize = 12;
            button.MinHeight = 32;
            button.BorderBrush = BorderColorBrush;
            button.BorderThickness = new Thickness(1);
            return button;
        }

        private static Button CreateAulaProfileButton(
            string glyph, string text, bool primary = false)
        {
            Button button = CreateIconActionButton(
                glyph,
                text,
                primary ? DriverTheme.PrimaryButtonSurface : DriverTheme.Surface,
                primary ? DriverTheme.OnAccent : TextBrush);
            button.Padding = new Thickness(10, 7, 10, 7);
            button.FontSize = 12;
            button.MinHeight = 32;
            button.BorderBrush = primary ? DriverTheme.PrimaryButtonSurface : BorderColorBrush;
            button.BorderThickness = new Thickness(1);
            ApplyButtonTemplate(button);
            return button;
        }

        private static Button CreateNavigationButton(string text, Action action)
        {
            TextBlock label = new TextBlock
            {
                Text = text,
                TextTrimming = TextTrimming.CharacterEllipsis,
                VerticalAlignment = VerticalAlignment.Center
            };
            Button button = new Button
            {
                Content = label,
                Background = Brushes.Transparent,
                Foreground = MutedBrush,
                BorderBrush = Brushes.Transparent,
                BorderThickness = new Thickness(1),
                HorizontalContentAlignment = HorizontalAlignment.Center,
                Padding = new Thickness(20, 6, 16, 6),
                FontSize = 14,
                MinHeight = 28,
                Height = 28,
                MaxWidth = 160,
                FontWeight = FontWeights.Medium,
                Cursor = System.Windows.Input.Cursors.Hand,
                Margin = new Thickness(0, 0, 4, 0),
                FocusVisualStyle = null
            };
            ApplyShellNavigationTemplate(button, true);
            button.Click += delegate { action(); };
            return button;
        }

        private static Button CreateSectionNavigationButton(string iconName, string text, Action action)
        {
            Grid content = new Grid();
            content.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            content.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            FrameworkElement icon = new OfficialVectorIcon(iconName)
            {
                Width = 20,
                Height = 20,
                Foreground = RailMutedBrush,
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 0, 12, 0)
            };
            Grid.SetColumn(icon, 0);
            content.Children.Add(icon);
            TextBlock label = new TextBlock
            {
                Text = text,
                VerticalAlignment = VerticalAlignment.Center,
                TextWrapping = TextWrapping.Wrap
            };
            Grid.SetColumn(label, 1);
            content.Children.Add(label);
            Border selectionMark = new Border
            {
                Width = 3,
                Height = 20,
                CornerRadius = new CornerRadius(2),
                Background = new SolidColorBrush(ShellBackgroundColor(.25)),
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Center,
                Visibility = Visibility.Collapsed,
                IsHitTestVisible = false,
                Margin = new Thickness(-16, 0, 0, 0)
            };
            Grid.SetColumnSpan(selectionMark, 2);
            content.Children.Add(selectionMark);

            Button button = new Button
            {
                Content = content,
                Background = Brushes.Transparent,
                Foreground = RailMutedBrush,
                BorderThickness = new Thickness(0),
                HorizontalContentAlignment = HorizontalAlignment.Left,
                Padding = new Thickness(16, 8, 16, 8),
                FontSize = 14,
                Height = 40,
                MinHeight = 40,
                Cursor = System.Windows.Input.Cursors.Hand,
                Margin = new Thickness(0),
                FocusVisualStyle = null,
                ToolTip = null
            };
            ApplyShellNavigationTemplate(button, false);
            button.Click += delegate { action(); };
            return button;
        }

        private static Button CreateSidebarCard(
            UIElement leading, UIElement title, UIElement trailing, double height)
        {
            Grid content = new Grid();
            content.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            content.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            content.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            Grid.SetColumn(leading, 0);
            content.Children.Add(leading);
            Grid.SetColumn(title, 1);
            content.Children.Add(title);
            Grid.SetColumn(trailing, 2);
            content.Children.Add(trailing);
            Button button = new Button
            {
                Content = content,
                Height = height,
                MinHeight = height,
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
                VerticalContentAlignment = VerticalAlignment.Center,
                Padding = new Thickness(12, 4, 10, 4),
                Background = RailCardBrush,
                Foreground = TextBrush,
                BorderBrush = BorderColorBrush,
                BorderThickness = new Thickness(1),
                Margin = new Thickness(0, 0, 0, 2),
                Cursor = System.Windows.Input.Cursors.Hand,
                FocusVisualStyle = null
            };
            AutomationProperties.SetName(button, "设备或配置选择");
            ApplySidebarCardPalette(button);
            return button;
        }

        private static void ApplySidebarCardPalette(Button button)
        {
            button.Background = RailCardBrush;
            button.Foreground = TextBrush;
            button.BorderBrush = BorderColorBrush;
            button.BorderThickness = new Thickness(1);
            ControlTemplate template = new ControlTemplate(typeof(Button));
            FrameworkElementFactory border = new FrameworkElementFactory(typeof(Border));
            border.Name = "ButtonBorder";
            DriverTheme.BindButtonColors(border);
            border.SetValue(Border.BorderThicknessProperty,
                new TemplateBindingExtension(Control.BorderThicknessProperty));
            border.SetValue(Border.CornerRadiusProperty, new CornerRadius(8));
            border.SetValue(Border.PaddingProperty,
                new TemplateBindingExtension(Control.PaddingProperty));
            FrameworkElementFactory presenter = new FrameworkElementFactory(typeof(ContentPresenter));
            presenter.SetValue(ContentPresenter.HorizontalAlignmentProperty,
                new TemplateBindingExtension(Control.HorizontalContentAlignmentProperty));
            presenter.SetValue(ContentPresenter.VerticalAlignmentProperty,
                new TemplateBindingExtension(Control.VerticalContentAlignmentProperty));
            border.AppendChild(presenter);
            template.VisualTree = border;
            Trigger hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            hover.Setters.Add(new Setter(
                DriverTheme.ButtonBackgroundProperty,
                DriverTheme.Fill,
                "ButtonBorder"));
            hover.Setters.Add(new Setter(
                DriverTheme.ButtonForegroundProperty,
                DriverTheme.HoverText,
                "ButtonBorder"));
            template.Triggers.Add(hover);
            Trigger pressed = new Trigger { Property = ButtonBase.IsPressedProperty, Value = true };
            pressed.Setters.Add(new Setter(
                DriverTheme.ButtonBackgroundProperty,
                DriverTheme.AccentSoft,
                "ButtonBorder"));
            pressed.Setters.Add(new Setter(
                DriverTheme.ButtonForegroundProperty,
                TextBrush,
                "ButtonBorder"));
            template.Triggers.Add(pressed);
            button.Template = template;
        }

        private static Border CreatePickerSurface(
            UIElement content, double width, double height)
        {
            Border surface = new Border
            {
                Width = width,
                MaxHeight = Math.Min(height, Math.Max(144, SystemParameters.WorkArea.Height - 100)),
                Background = DriverTheme.OpaqueSurface,
                BorderBrush = BorderColorBrush,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(8),
                Child = content
            };
            surface.Effect = new System.Windows.Media.Effects.DropShadowEffect
            {
                Color = Colors.Black,
                BlurRadius = 18,
                ShadowDepth = 5,
                Opacity = 0.14
            };
            DriverTheme.ApplyScope(surface, false);
            return surface;
        }

        private void ShowDevicePicker()
        {
            CloseSidebarPopups();
            _devicePicker = BuildDevicePicker();
            OpenSidebarPopup(_devicePicker);
        }

        private Popup BuildDevicePicker()
        {
            StackPanel choices = new StackPanel();
            choices.Children.Add(CreateDevicePickerItem(
                DeviceFamily.DragonflyR1Se, "\uE962", "ATK / VXE R1 SE+",
                "PAW3395SE  ·  长续航版"));
            choices.Children.Add(CreateDevicePickerItem(
                DeviceFamily.AulaF87Pro, "\uE765", "AULA F87 Pro",
                "USB 有线  ·  2.4G"));
            Border surface = CreatePickerSurface(choices, 280, 430);
            surface.Height = surface.MaxHeight;
            Popup picker = new Popup
            {
                PlacementTarget = _deviceCard,
                Placement = PlacementMode.Right,
                StaysOpen = false,
                AllowsTransparency = true,
                Child = surface
            };
            AttachSidebarPopupMotion(picker, _railDeviceChevron);
            return picker;
        }

        private Button CreateDevicePickerItem(
            DeviceFamily device, string glyph, string name, string details)
        {
            StackPanel text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            text.Children.Add(new TextBlock
            {
                Text = name,
                FontSize = 14,
                FontWeight = FontWeights.Medium,
                TextTrimming = TextTrimming.CharacterEllipsis
            });
            text.Children.Add(new TextBlock
            {
                Text = details,
                FontSize = 11,
                Foreground = MutedBrush,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Margin = new Thickness(0, 3, 0, 0)
            });
            text.Children.Add(new TextBlock
            {
                Text = GetDevicePickerStatus(device),
                FontSize = 11,
                Foreground = GetDevicePickerStatusBrush(device),
                Margin = new Thickness(0, 3, 0, 0)
            });
            Grid content = new Grid { Height = 56 };
            content.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(80) });
            content.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            content.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            ImageSource image = device == DeviceFamily.DragonflyR1Se
                ? (ImageSource)LoadMouseImage(_mouseAppearance)
                : F87ProKeyboardLayoutWindow.LoadOfficialKeyboardArtwork();
            UIElement thumbnail;
            if (image != null)
            {
                thumbnail = new Image
                {
                    Source = image,
                    Width = 72,
                    Height = 48,
                    Stretch = Stretch.Uniform
                };
            }
            else
            {
                thumbnail = DriverTheme.Icon(glyph, 20);
            }
            Border imageFrame = new Border
            {
                Width = 80,
                Height = 56,
                CornerRadius = new CornerRadius(6),
                Background = WhiteBrush,
                Child = thumbnail
            };
            Grid.SetColumn(imageFrame, 0);
            content.Children.Add(imageFrame);
            Grid.SetColumn(text, 1);
            content.Children.Add(text);
            TextBlock selected = (TextBlock)DriverTheme.Icon("\uE73E", 14);
            selected.Foreground = AccentBrush;
            selected.Visibility = device == _selectedDevice ? Visibility.Visible : Visibility.Collapsed;
            Grid.SetColumn(selected, 2);
            content.Children.Add(selected);
            Button item = new Button
            {
                Content = content,
                Height = 72,
                MinHeight = 72,
                Padding = new Thickness(12, 6, 12, 6),
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
                Background = device == _selectedDevice
                    ? AccentSoftBrush
                    : Brushes.Transparent,
                Foreground = TextBrush,
                BorderThickness = new Thickness(0),
                ToolTip = name + "  ·  " + details
            };
            AutomationProperties.SetName(item, name + "，" + details);
            item.Click += delegate
            {
                _devicePicker.IsOpen = false;
                SelectDevice(device);
            };
            return item;
        }

        private string GetDevicePickerStatus(DeviceFamily device)
        {
            if (_scanError != null) return "扫描失败";
            if (device == DeviceFamily.AulaF87Pro)
            {
                if (GetKeyboardCandidates().Count > 0) return "已连接";
                if (GetWiredKeyboardEvidenceCandidates().Count > 0) return "USB 已连接";
                return "未连接";
            }
            return GetMouseCandidates().Count > 0 ? "已连接" : "未连接";
        }

        private Brush GetDevicePickerStatusBrush(DeviceFamily device)
        {
            string status = GetDevicePickerStatus(device);
            return status.IndexOf("已连接", StringComparison.Ordinal) >= 0
                ? DriverTheme.Success
                : _scanError != null ? WarningBrush : MutedBrush;
        }

        private void ShowProfilePicker()
        {
            CloseSidebarPopups();
            _profilePicker = BuildProfilePicker();
            OpenSidebarPopup(_profilePicker);
        }

        private Popup BuildProfilePicker()
        {
            if (_selectedDevice == DeviceFamily.AulaF87Pro)
            {
                return BuildKeyboardProfilePicker();
            }
            StackPanel choices = new StackPanel();
            TextBlock heading = new TextBlock
            {
                Text = "板载配置",
                FontSize = 13,
                FontWeight = FontWeights.SemiBold,
                Margin = new Thickness(10, 4, 10, 8)
            };
            choices.Children.Add(heading);
            for (int slot = 0; slot < 4; slot++)
            {
                int index = slot;
                Button item = new Button
                {
                    Content = "板载档案 " + (index + 1),
                    HorizontalContentAlignment = HorizontalAlignment.Left,
                    Height = 40,
                    MinHeight = 40,
                    Padding = new Thickness(12, 6, 12, 6),
                    Margin = new Thickness(0, 1, 0, 1),
                    Background = index == _selectedBoardProfile ? AccentSoftBrush : Brushes.Transparent,
                    Foreground = TextBrush,
                    BorderThickness = new Thickness(0)
                };
                AutomationProperties.SetName(item, "选择板载档案 " + (index + 1));
                item.Click += delegate
                {
                    _selectedBoardProfile = index;
                    _mouseEditor.SelectBoardProfile(index);
                    UpdateSidebarStatus();
                    if (_profilePicker != null) _profilePicker.IsOpen = false;
                };
                choices.Children.Add(item);
            }
            Border divider = new Border
            {
                Height = 1,
                Background = BorderColorBrush,
                Margin = new Thickness(8, 8, 8, 8)
            };
            choices.Children.Add(divider);
            Button manage = new Button
            {
                Content = "配置管理",
                HorizontalContentAlignment = HorizontalAlignment.Left,
                Padding = new Thickness(12, 6, 12, 6),
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0)
            };
            manage.Click += delegate
            {
                if (_profilePicker != null) _profilePicker.IsOpen = false;
                if (_selectedDevice == DeviceFamily.DragonflyR1Se)
                {
                    _mouseEditor.SelectPage(5);
                    _mousePageIndex = 5;
                    UpdateContentLayout();
                    UpdateSectionNavigation();
                }
                else
                {
                    if (!CanLeaveKeyboardAssignmentEditor()) return;
                    _keyboardPageIndex = 4;
                    SetPageVisibility(_keyboardPages, 4);
                    UpdateContentLayout();
                    UpdateSectionNavigation();
                }
            };
            choices.Children.Add(manage);
            Popup picker = new Popup
            {
                PlacementTarget = _profileCard,
                Placement = PlacementMode.Right,
                StaysOpen = false,
                AllowsTransparency = true,
                Child = CreatePickerSurface(choices, 260, 300)
            };
            AttachSidebarPopupMotion(picker, _railProfileChevron);
            return picker;
        }

        private Popup BuildKeyboardProfilePicker()
        {
            StackPanel choices = new StackPanel();
            choices.Children.Add(new TextBlock
            {
                Text = "本地配置",
                FontSize = 13,
                FontWeight = FontWeights.SemiBold,
                Foreground = DriverTheme.Text,
                Margin = new Thickness(10, 4, 10, 8)
            });
            for (int index = 0; index < _keyboardProfile.Items.Count; index++)
            {
                int profileIndex = index;
                ComboBoxItem source = _keyboardProfile.Items[index] as ComboBoxItem;
                if (source == null) continue;
                Button item = new Button
                {
                    Content = source.Content,
                    HorizontalContentAlignment = HorizontalAlignment.Left,
                    Height = 40,
                    MinHeight = 40,
                    Padding = new Thickness(12, 6, 12, 6),
                    Margin = new Thickness(0, 1, 0, 1),
                    Background = profileIndex == _keyboardProfile.SelectedIndex
                        ? DriverTheme.AccentSoft : Brushes.Transparent,
                    Foreground = DriverTheme.Text,
                    BorderThickness = new Thickness(0)
                };
                item.Click += delegate
                {
                    _keyboardProfile.SelectedIndex = profileIndex;
                    if (_profilePicker != null) _profilePicker.IsOpen = false;
                };
                choices.Children.Add(item);
            }
            Border divider = new Border
            {
                Height = 1,
                Background = BorderColorBrush,
                Margin = new Thickness(8, 8, 8, 8)
            };
            choices.Children.Add(divider);
            Button manage = new Button
            {
                Content = "配置管理",
                HorizontalContentAlignment = HorizontalAlignment.Left,
                Padding = new Thickness(12, 6, 12, 6),
                Background = DriverTheme.Surface,
                Foreground = DriverTheme.Text,
                BorderThickness = new Thickness(0)
            };
            manage.Click += delegate
            {
                if (_profilePicker != null) _profilePicker.IsOpen = false;
                if (!CanLeaveKeyboardAssignmentEditor()) return;
                _keyboardPageIndex = 4;
                SetPageVisibility(_keyboardPages, 4);
                UpdateContentLayout();
                UpdateSectionNavigation();
            };
            choices.Children.Add(manage);
            Popup picker = new Popup
            {
                PlacementTarget = _profileCard,
                Placement = PlacementMode.Right,
                StaysOpen = false,
                AllowsTransparency = true,
                Child = CreatePickerSurface(CreateKeyboardProfilePickerContent(choices, manage), 280, 360)
            };
            AttachSidebarPopupMotion(picker, _railProfileChevron);
            return picker;
        }

        private static UIElement CreateKeyboardProfilePickerContent(StackPanel choices, Button manage)
        {
            choices.Children.Remove(manage);
            if (choices.Children.Count > 0 && choices.Children[choices.Children.Count - 1] is Border)
                choices.Children.RemoveAt(choices.Children.Count - 1);
            Grid content = new Grid();
            content.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            content.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            ScrollViewer list = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Content = choices,
                MaxHeight = Math.Max(64, Math.Min(280, SystemParameters.WorkArea.Height - 180))
            };
            AutomationProperties.SetAutomationId(list, "KeyboardProfileList");
            Grid.SetRow(manage, 1);
            AutomationProperties.SetAutomationId(manage, "KeyboardProfileManage");
            manage.Margin = new Thickness(0, 8, 0, 0);
            content.Children.Add(list);
            content.Children.Add(manage);
            return content;
        }

        private void ShowApplicationSettings()
        {
            CloseSidebarPopups();
            ApplicationSettingsWindow settings = BuildApplicationSettingsWindow();
            if (settings.IsVisible)
            {
                settings.Activate();
                return;
            }

            settings.Owner = this;
            settings.Show();
        }

        private ApplicationSettingsWindow BuildApplicationSettingsWindow()
        {
            if (_applicationSettingsWindow != null) return _applicationSettingsWindow;
            _applicationSettingsWindow = new ApplicationSettingsWindow(
                delegate { return !String.IsNullOrWhiteSpace(_startupRegistration.RegisteredCommand); },
                ReadStartupStatus,
                delegate(bool enabled) { SetStartupEnabled(enabled); },
                delegate { return _desktopShell.BatteryAutoRefreshEnabled; },
                delegate(bool enabled)
                {
                    if (_desktopShell.BatteryAutoRefreshEnabled == enabled)
                    {
                        return;
                    }
                    _desktopShell.SetBatteryAutoRefreshEnabled(enabled);
                });
            _applicationSettingsWindow.Closed += delegate
            {
                _applicationSettingsWindow = null;
            };
            return _applicationSettingsWindow;
        }

        private static void OpenSidebarPopup(Popup popup)
        {
            popup.IsOpen = true;
        }

        private static void AttachSidebarPopupMotion(Popup popup, FrameworkElement chevron)
        {
            popup.Opened += delegate
            {
                DriverTheme.SetDropDownExpanded(chevron, true);
                FrameworkElement surface = popup.Child as FrameworkElement;
                if (surface != null) DriverTheme.EnterMenu(surface);
            };
            popup.Closed += delegate { DriverTheme.SetDropDownExpanded(chevron, false); };
        }

        private void CloseSidebarPopups()
        {
            if (_devicePicker != null) _devicePicker.IsOpen = false;
            if (_profilePicker != null) _profilePicker.IsOpen = false;
        }

        private void SetSidebarCollapsed(bool collapsed, bool animate)
        {
            _sidebarCollapsed = collapsed;
            DriverTheme.TransitionSidebarWidth(
                _sidebar, collapsed ? 56 : 226, animate);
            _sidebar.Background = RailBrush;
            _sidebarScroll.Visibility = Visibility.Visible;
            _railDeviceText.Visibility = collapsed ? Visibility.Collapsed : Visibility.Visible;
            _railDeviceThumbnail.Visibility = collapsed ? Visibility.Collapsed : Visibility.Visible;
            _railDeviceIcon.Visibility = collapsed ? Visibility.Visible : Visibility.Collapsed;
            _railDeviceChevron.Visibility = collapsed ? Visibility.Collapsed : Visibility.Visible;
            _railProfileName.Visibility = collapsed ? Visibility.Collapsed : Visibility.Visible;
            _railProfileChevron.Visibility = collapsed ? Visibility.Collapsed : Visibility.Visible;
            _railSectionHeading.Visibility = collapsed ? Visibility.Collapsed : Visibility.Visible;
            _deviceCard.Padding = collapsed ? new Thickness(0, 4, 0, 4) : new Thickness(12, 4, 10, 4);
            _profileCard.Padding = collapsed ? new Thickness(0, 4, 0, 4) : new Thickness(12, 4, 10, 4);
            CenterCollapsedSidebarCard(_deviceCard, _railDeviceIcon, collapsed);
            CenterCollapsedSidebarCard(_profileCard, _railProfileIcon, collapsed);
            _applicationSettingsButton.ToolTip = "软件设置";
            _collapseSidebarButton.ToolTip = collapsed ? "展开侧栏" : "折叠侧栏";
            ((TextBlock)_collapseSidebarButton.Content).Text = collapsed ? "\uE76C" : "\uE76B";
            _sidebarFooterMargin(collapsed);
            foreach (UIElement element in _sectionNavigation.Children)
            {
                Button button = element as Button;
                Grid content = button == null ? null : button.Content as Grid;
                if (content == null || content.Children.Count < 2) continue;
                FrameworkElement icon = content.Children[0] as FrameworkElement;
                if (icon == null) continue;
                UIElement label = content.Children[1];
                bool iconsOnly = collapsed;
                label.Visibility = iconsOnly ? Visibility.Collapsed : Visibility.Visible;
                icon.Margin = iconsOnly ? new Thickness(0) : new Thickness(0, 0, 12, 0);
                Grid.SetColumn(icon, iconsOnly ? 1 : 0);
                if (content.Children.Count > 2)
                    ((FrameworkElement)content.Children[2]).Margin = iconsOnly
                        ? new Thickness(2, 0, 0, 0)
                        : new Thickness(-16, 0, 0, 0);
                if (content.Children.Count > 2)
                    ((FrameworkElement)content.Children[2]).Height = iconsOnly ? 16 : 20;
                button.HorizontalContentAlignment = iconsOnly
                    ? HorizontalAlignment.Center : HorizontalAlignment.Left;
                button.Padding = collapsed
                    ? new Thickness(0, 8, 0, 8)
                    : new Thickness(16, 8, 16, 8);
                button.ToolTip = iconsOnly
                    ? AutomationProperties.GetName(button) : null;
                ToolTipService.SetPlacement(button, PlacementMode.Right);
            }
            UpdateSidebarStatus();
        }

        private static void CenterCollapsedSidebarCard(
            Button button, FrameworkElement leading, bool collapsed)
        {
            Grid content = button.Content as Grid;
            if (content == null) return;
            Grid.SetColumn(leading, collapsed ? 1 : 0);
            leading.Margin = collapsed ? new Thickness(0) : new Thickness(0, 0, 12, 0);
            content.ColumnDefinitions[0].Width = GridLength.Auto;
            content.ColumnDefinitions[1].Width = collapsed
                ? GridLength.Auto : new GridLength(1, GridUnitType.Star);
            content.ColumnDefinitions[2].Width = GridLength.Auto;
            content.HorizontalAlignment = collapsed
                ? HorizontalAlignment.Center : HorizontalAlignment.Stretch;
            button.HorizontalContentAlignment = collapsed
                ? HorizontalAlignment.Center : HorizontalAlignment.Stretch;
        }

        private void _sidebarFooterMargin(bool collapsed)
        {
            Grid footer = _collapseSidebarButton.Parent as Grid;
            if (footer == null) return;
            footer.Margin = collapsed
                ? new Thickness(0, 8, 0, 16)
                : new Thickness(16, 8, 16, 16);
            _applicationSettingsButton.Visibility = collapsed ? Visibility.Collapsed : Visibility.Visible;
            _collapseSidebarButton.HorizontalAlignment = collapsed
                ? HorizontalAlignment.Center : HorizontalAlignment.Right;
        }

        private void UpdateSidebarStatus()
        {
            bool keyboard = _selectedDevice == DeviceFamily.AulaF87Pro;
            _railDeviceName.Text = keyboard ? "AULA F87 Pro" : "VXE R1 SE+";
            _railDeviceThumbnail.Source = keyboard
                ? (ImageSource)F87ProKeyboardLayoutWindow.LoadOfficialKeyboardArtwork()
                : LoadMouseImage(_mouseAppearance);
            _railDeviceIcon.IconName = keyboard ? "device-keyboard" : "device-mouse";
            _railDeviceIcon.Foreground = keyboard
                ? DriverTheme.Text
                : _sidebarCollapsed ? TextBrush : RailMutedBrush;
            _railProfileIcon.Foreground = keyboard
                ? DriverTheme.Text
                : _sidebarCollapsed ? TextBrush : RailMutedBrush;
            BatteryObservation observation = keyboard ? _keyboardObservation : _mouseObservation;
            string deviceStatus = _scanError != null ? "扫描失败" : _deviceStatus.Text;
            if (observation != null && observation.Percent.HasValue)
            {
                deviceStatus = observation.Percent.Value.ToString(CultureInfo.InvariantCulture) + "%";
                if (observation.Freshness == BatteryFreshness.Stale)
                    deviceStatus += " · 上次读取";
                else if (observation.IsCharging == true)
                    deviceStatus += " · 充电中";
            }
            _railDeviceStatus.Text = deviceStatus;
            _railDeviceStatus.Foreground = _scanError != null
                ? WarningBrush
                : _deviceStatus.Foreground == WarningBrush ? WarningBrush : DriverTheme.Secondary60;
            int? loadedProfile = !keyboard ? _mouseEditor.LoadedBoardProfileIndex : null;
            ComboBoxItem selectedKeyboardProfile = keyboard
                ? _keyboardProfile.SelectedItem as ComboBoxItem : null;
            _railProfileName.Text = keyboard
                ? selectedKeyboardProfile == null ? "本地配置档" : selectedKeyboardProfile.Content as string
                : loadedProfile.HasValue
                    ? "板载档案 " + (loadedProfile.Value + 1)
                    : "选择板载配置";
            _railProfileCardToolTip(loadedProfile, keyboard);
            _railDeviceThumbnail.Visibility = _sidebarCollapsed ? Visibility.Collapsed : Visibility.Visible;
            _railDeviceIcon.Visibility = _sidebarCollapsed ? Visibility.Visible : Visibility.Collapsed;
        }

        private void _railProfileCardToolTip(int? loadedProfile, bool keyboard)
        {
            _profileCard.ToolTip = keyboard
                ? "选择本地配置档；管理和设备应用在“设置与配置档”"
                : loadedProfile.HasValue
                    ? "最近读取：板载档案 " + (loadedProfile.Value + 1) +
                        "；点击选择目标槽，不会在此处写入"
                    : "选择鼠标板载槽；不会在此处写入设备";
        }

        private static void ApplyButtonTemplate(Button button, double cornerRadius = 6, bool keyboardGlass = false)
        {
            ControlTemplate template = new ControlTemplate(typeof(Button));
            FrameworkElementFactory border = new FrameworkElementFactory(keyboardGlass ? typeof(KeyboardGlass) : typeof(Border));
            border.Name = "ButtonBorder";
            DriverTheme.BindButtonColors(border);
            border.SetValue(Border.BorderThicknessProperty, new TemplateBindingExtension(Control.BorderThicknessProperty));
            border.SetValue(Border.CornerRadiusProperty, new CornerRadius(cornerRadius));
            border.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Control.PaddingProperty));

            FrameworkElementFactory presenter = new FrameworkElementFactory(typeof(ContentPresenter));
            presenter.SetValue(
                ContentPresenter.HorizontalAlignmentProperty,
                new TemplateBindingExtension(Control.HorizontalContentAlignmentProperty));
            presenter.SetValue(
                ContentPresenter.VerticalAlignmentProperty,
                new TemplateBindingExtension(Control.VerticalContentAlignmentProperty));
            border.AppendChild(presenter);
            template.VisualTree = border;

            DriverTheme.AddButtonStateTriggers(template, "ButtonBorder");
            button.Template = template;
        }

        private static void AddDetailRow(Grid grid, int row, string label, TextBlock value)
        {
            Grid line = new Grid { Margin = new Thickness(0, 10, 0, 10) };
            line.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(150) });
            line.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            TextBlock labelBlock = new TextBlock
            {
                Text = label,
                FontSize = 13,
                Foreground = DriverTheme.Text
            };
            line.Children.Add(labelBlock);
            Grid.SetColumn(value, 1);
            line.Children.Add(value);
            Grid.SetRow(line, row);
            grid.Children.Add(line);
        }

        private static void AddSettingsControlRow(
            Grid grid,
            int row,
            string label,
            UIElement control)
        {
            TextBlock labelBlock = new TextBlock
            {
                Text = label,
                FontSize = 13,
                Foreground = DriverTheme.Text,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 4, 12, 4)
            };
            Grid.SetRow(labelBlock, row);
            grid.Children.Add(labelBlock);
            Grid.SetRow(control, row);
            Grid.SetColumn(control, 1);
            grid.Children.Add(control);
        }

        private void ShowDiagnostics()
        {
            PulseDriveDiagnosticsWindow window =
                new PulseDriveDiagnosticsWindow(
                    _endpoints,
                    _lastScan,
                    _scanError,
                    _mouseObservation,
                    _mouseObservationPath,
                    _keyboardObservation,
                    _keyboardObservationPath,
                null,
                null,
                null,
                null,
                null,
                null,
                false,
                "ATK 完整配置由编辑器维护；主窗口不缓存鼠标配置状态",
                    _keyboardSettingsBaseline,
                    _settingsObservationPath,
                    _keyboardSettingsStale,
                    _settingsObservationMessage)
                {
                    Owner = this
                };
            window.ShowDialog();
        }

        private bool AtHome { get { return _deviceHome.Visibility == Visibility.Visible; } }

        private void SetHomeVisible(bool home)
        {
            Visibility editor = home ? Visibility.Collapsed : Visibility.Visible;
            _deviceNavigation.Visibility = editor;
            _homeSettingsButton.Visibility = home ? Visibility.Visible : Visibility.Collapsed;
            _mouseRecoveryButton.Visibility = editor;
            _deviceWorkspace.Visibility = editor;
            _deviceHome.Visibility = home ? Visibility.Visible : Visibility.Collapsed;
        }

        private void ReturnToDevices()
        {
            if (_busy || AtHome || !CanLeaveKeyboardAssignmentEditor()) return;
            CloseSidebarPopups();
            _keyboardReveal.Stop();
            SetHomeVisible(true);
            UpdateHome();
            _deviceHome.Enter();
        }

        private void UpdateHome()
        {
            if (!AtHome) return;
            bool pending = !_lastScan.HasValue && _scanError == null;
            string status = _busy ? "正在扫描" : "未扫描";
            _deviceHome.Update(
                pending ? status : GetDevicePickerStatus(DeviceFamily.DragonflyR1Se),
                pending ? status : GetDevicePickerStatus(DeviceFamily.AulaF87Pro),
                _mouseObservation, _keyboardObservation, _busy,
                _busy ? _footerMessage : _scanError != null ? "扫描失败，仍可查看本地配置" : String.Empty,
                LoadMouseImage(_mouseAppearance));
        }

        private void SelectDevice(DeviceFamily device)
        {
            if (_busy || _deviceHome.Launching) return;
            bool fromHome = AtHome;
            bool changed = _selectedDevice != device;
            if (!fromHome && changed && !CanLeaveKeyboardAssignmentEditor()) return;
            if (fromHome) SetHomeVisible(false);
            _selectedDevice = device;
            if (changed) _mouseEditor.SelectButton(-1);
            UpdateNavigation();
            UpdateSelectedDevice();
            if (changed || fromHome) EnterDevicePage(false);
            int count = device == DeviceFamily.AulaF87Pro
                ? GetKeyboardCandidates().Count
                : GetMouseBatteryCandidates().Count;
            bool wiredKeyboardDetected = device == DeviceFamily.AulaF87Pro &&
                count == 0 &&
                GetWiredKeyboardEvidenceCandidates().Count > 0;
            SetFooterMessage(_scanError == null
                ? wiredKeyboardDetected
                    ? "发现 USB 有线键盘 · 可读取 KEY / FN1 和板载配置"
                    : String.Format("{0} 个匹配接口", count)
                : "扫描失败：" + _scanError);
        }

        private void UpdateNavigation()
        {
            bool observationAvailable = _lastScan.HasValue && _scanError == null;
            bool mouseAvailable = !observationAvailable || GetMouseBatteryCandidates().Count > 0;
            bool keyboardAvailable = !observationAvailable ||
                GetKeyboardCandidates().Count > 0 ||
                GetWiredKeyboardEvidenceCandidates().Count > 0;
            SetNavigationState(
                _mouseNavigation,
                _selectedDevice == DeviceFamily.DragonflyR1Se,
                mouseAvailable);
            SetNavigationState(
                _keyboardNavigation,
                _selectedDevice == DeviceFamily.AulaF87Pro,
                keyboardAvailable);
            UpdateSectionNavigation();
            if (_selectedDevice == DeviceFamily.AulaF87Pro)
            {
                SetPageVisibility(_keyboardPages, _keyboardPageIndex);
            }
        }

        private static void SetNavigationState(Button button, bool selected, bool available)
        {
            ShellNavigationVisualStates.GetValue(
                button, delegate { return new ShellNavigationVisualState { IsTab = true }; }).Selected = selected;
            RefreshShellNavigationVisual(button, button.IsLoaded);
            SetDeviceNavigationAvailability(button, available);
        }

        private void ApplyShellPalette()
        {
            DriverTheme.ApplyScope(this, false);
            Background = WindowBrush;
            Foreground = TextBrush;
            ApplyShellLayout();
            _brandMark.Background = AccentBrush;
            _brandName.Foreground = TextBrush;
            _pageTitle.Foreground = TextBrush;
            _pageSubtitle.Foreground = MutedBrush;
            _previewDeviceName.Foreground = TextBrush;
            _sectionTitle.Foreground = MutedBrush;
            _railSectionHeading.Foreground = RailMutedBrush;
            _railDeviceName.Foreground = TextBrush;
            _deviceCard.Background = RailCardBrush;
            _profileCard.Background = RailCardBrush;
            _deviceCard.BorderBrush = BorderColorBrush;
            _profileCard.BorderBrush = BorderColorBrush;
            ApplySidebarCardPalette(_deviceCard);
            ApplySidebarCardPalette(_profileCard);
            ApplyShellNavigationPalette(_mouseNavigation);
            ApplyShellNavigationPalette(_keyboardNavigation);
            foreach (UIElement element in _sectionNavigation.Children)
            {
                Button button = element as Button;
                if (button != null) RefreshShellNavigationVisual(button, false);
            }
            foreach (UIElement element in _headerActions.Children)
            {
                Button button = element as Button;
                if (button != null)
                    button.Foreground = DriverTheme.Secondary;
            }
            _applicationSettingsButton.Foreground = DriverTheme.Secondary;
            _collapseSidebarButton.Foreground = DriverTheme.Secondary;
            _footerStatus.Foreground = DriverTheme.Secondary60;
            _footerBrand.Foreground = DriverTheme.Secondary60;
        }

        private void ToggleTheme(bool persist)
        {
            try { DriverTheme.SetAppearanceMode(DriverTheme.IsDarkAppearance ? "light" : "dark", persist); }
            catch (Exception error)
            {
                MessageBox.Show(this, "保存外观设置失败：" + error.Message,
                    "外观设置", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private void UpdateThemeButton()
        {
            bool dark = DriverTheme.IsDarkAppearance;
            string label = dark ? "切换到浅色模式" : "切换到深色模式";
            ((TextBlock)_themeButton.Content).Text = dark ? "\uE706" : "\uE708";
            _themeButton.ToolTip = label;
            AutomationProperties.SetName(_themeButton, label);
        }

        private void OnAppearanceChanged()
        {
            ApplyShellPalette();
            UpdateThemeButton();
            _deviceHome.RefreshAppearance();
            _mouseEditor.RefreshAppearance();
            _deviceArtwork.RefreshAppearance();
            UpdateLightingPreview();
            if (_applicationSettingsWindow != null)
                _applicationSettingsWindow.RefreshAppearance();
        }

        private void ApplyShellLayout()
        {
            _shellHeaderRow.Height = new GridLength(48);
            WindowChrome chrome = WindowChrome.GetWindowChrome(this);
            if (chrome != null) chrome.CaptionHeight = 48;
            _shellRoot.Background = Brushes.Transparent;
            _appBar.Background = WindowBrush;
            _appBar.CornerRadius = new CornerRadius(0);
            _appBar.BorderBrush = DriverTheme.Line;
            _appBar.BorderThickness = new Thickness(0, 0, 0, 1);
            _appBar.Margin = new Thickness(0, 0, 0, 2);
            _sidebar.Background = RailBrush;
            _mainSurface.Background = Brushes.Transparent;
            _sidebar.ColumnDefinitions[0].Width = new GridLength(0);
            _sidebarContent.Margin = new Thickness(8, 0, 8, 10);
            _railSectionHeading.Margin = new Thickness(12, 20, 12, 8);
            _railSectionHeading.FontSize = 12;
            _railSectionHeading.FontWeight = FontWeights.Normal;
            _aulaMusicNavigation.Visibility = Visibility.Visible;
            if (!_sidebarContent.Children.Contains(_sectionNavigation))
                _sidebarContent.Children.Add(_sectionNavigation);
            SetSidebarCollapsed(_sidebarCollapsed, false);
        }

        private static void ApplyShellNavigationPalette(Button button)
        {
            RefreshShellNavigationVisual(button, false);
        }

        private static void ApplyShellNavigationTemplate(Button button, bool tab)
        {
            ShellNavigationVisualState state = ShellNavigationVisualStates.GetValue(
                button, delegate { return new ShellNavigationVisualState(); });
            state.IsTab = tab;
            button.Background = state.Background;
            button.Foreground = state.Foreground;
            button.BorderBrush = state.Border;

            ControlTemplate template = new ControlTemplate(typeof(Button));
            FrameworkElementFactory border = new FrameworkElementFactory(typeof(Border));
            border.Name = "ButtonBorder";
            border.SetValue(Border.BackgroundProperty,
                new TemplateBindingExtension(Control.BackgroundProperty));
            border.SetValue(TextElement.ForegroundProperty,
                new TemplateBindingExtension(Control.ForegroundProperty));
            border.SetValue(Border.BorderBrushProperty,
                new TemplateBindingExtension(Control.BorderBrushProperty));
            border.SetValue(Border.BorderThicknessProperty,
                new TemplateBindingExtension(Control.BorderThicknessProperty));
            border.SetValue(Border.CornerRadiusProperty, new CornerRadius(tab ? 30 : 8));
            border.SetValue(Border.PaddingProperty,
                new TemplateBindingExtension(Control.PaddingProperty));
            FrameworkElementFactory presenter = new FrameworkElementFactory(typeof(ContentPresenter));
            presenter.SetValue(ContentPresenter.HorizontalAlignmentProperty,
                new TemplateBindingExtension(Control.HorizontalContentAlignmentProperty));
            presenter.SetValue(ContentPresenter.VerticalAlignmentProperty,
                new TemplateBindingExtension(Control.VerticalContentAlignmentProperty));
            border.AppendChild(presenter);
            template.VisualTree = border;
            button.Template = template;
            button.MouseEnter += delegate { RefreshShellNavigationVisual(button, true); };
            button.MouseLeave += delegate { RefreshShellNavigationVisual(button, true); };
            button.IsEnabledChanged += delegate { RefreshShellNavigationVisual(button, true); };
            button.Loaded += delegate { RefreshShellNavigationVisual(button, false); };
            button.Unloaded += delegate { RefreshShellNavigationVisual(button, false); };
            RefreshShellNavigationVisual(button, false);
        }

        private static Color ShellBackgroundColor(double opacity)
        {
            byte channel = DriverTheme.IsDarkAppearance ? (byte)255 : (byte)0;
            return Color.FromArgb((byte)Math.Round(opacity * 255), channel, channel, channel);
        }

        private static void RefreshShellNavigationVisual(Button button, bool animate)
        {
            ShellNavigationVisualState state;
            if (!ShellNavigationVisualStates.TryGetValue(button, out state)) return;
            bool hover = button.IsEnabled && button.IsMouseOver;
            Color background = state.IsTab
                ? state.Selected ? ShellBackgroundColor(.20)
                    : hover ? ShellPrimaryColor(.40) : ShellBackgroundColor(.08)
                : !button.IsEnabled ? Colors.Transparent
                    : ShellBackgroundColor(state.Selected ? .08 : hover ? .06 : 0);
            Color foreground = state.IsTab && state.Selected
                ? ShellTextHeadColor()
                : ((SolidColorBrush)DriverTheme.Text).Color;
            Color border = state.IsTab && state.Selected
                ? ShellBackgroundColor(.16) : Colors.Transparent;
            double milliseconds = state.IsTab ? 150 : 160;
            bool run = animate && button.IsLoaded;
            DriverTheme.TransitionColor(state.Background, background, milliseconds, run);
            DriverTheme.TransitionColor(state.Foreground, foreground, milliseconds, run);
            DriverTheme.TransitionColor(state.Border, border, milliseconds, run);
            button.Opacity = button.IsEnabled ? 1 : .45;
            button.Cursor = button.IsEnabled
                ? System.Windows.Input.Cursors.Hand : System.Windows.Input.Cursors.No;
            Grid content = button.Content as Grid;
            if (state.IsTab || content == null || content.Children.Count < 3) return;
            OfficialVectorIcon icon = content.Children[0] as OfficialVectorIcon;
            if (icon != null) icon.Foreground = state.Foreground;
            Border mark = content.Children[2] as Border;
            SolidColorBrush markBrush = mark == null ? null : mark.Background as SolidColorBrush;
            if (markBrush != null) markBrush.Color = ShellBackgroundColor(.25);
            else if (mark != null) mark.Background = new SolidColorBrush(ShellBackgroundColor(.25));
        }

        private static Color ShellPrimaryColor(double opacity)
        {
            Color baseColor = ((SolidColorBrush)DriverTheme.Accent).Color;
            return Color.FromArgb(
                (byte)Math.Round(opacity * 255), baseColor.R, baseColor.G, baseColor.B);
        }

        private static Color ShellTextHeadColor()
        {
            return ((SolidColorBrush)DriverTheme.Headline).Color;
        }

        private static void SetDeviceNavigationAvailability(Button button, bool available)
        {
            TextBlock label = button.Content as TextBlock;
            if (label == null) return;
            label.Opacity = available ? 1 : 0.45;
            label.TextDecorations = available ? null : TextDecorations.Strikethrough;
            button.ToolTip = available ? null : "最近扫描未发现该设备，仍可查看本地配置";
        }

        private void EnterDevicePage(bool reverse)
        {
            _keyboardReveal.Stop();
            DriverTheme.EnterPage(_previewPanel, reverse);
            DriverTheme.EnterPage(_contentSurface, reverse);
            if (_selectedDevice == DeviceFamily.AulaF87Pro && _keyboardPageIndex <= 1)
                _keyboardReveal.Request(true);
        }

        private void UpdateSectionNavigation()
        {
            bool keyboard = _selectedDevice == DeviceFamily.AulaF87Pro;
            string[] titles = keyboard
                ? new[] { "灯光设置", "按键设置", "宏设置", "性能设置", "配置管理", "其他设置" }
                : new[] { "按键设置", "宏设置", "DPI 设置", "性能设置", "参数设置", "配置管理", "其他设置" };
            string[] icons = keyboard
                ? new[] { "light", "keyboard-key", "macro", "params", "config", "other" }
                : new[] { "key", "macro", "dpi", "performance", "params", "config", "other" };
            int[] mousePageByNavigationIndex = { 1, 2, 0, 3, 4, 5, 6 };
            int selectedIndex = keyboard
                ? _keyboardPageIndex
                : Array.IndexOf(mousePageByNavigationIndex, _mousePageIndex);

            // Keep the actual buttons alive for focus and the 160 ms menu transition.
            _railSectionHeading.Text = keyboard
                ? _keyboardPageIndex == 6 ? "音乐律动" : titles[_keyboardPageIndex]
                : "设备设置";
            if (_navigationFamily == _selectedDevice)
            {
                for (int i = 0; i < _sectionNavigation.Children.Count; i++)
                    SetSectionNavigationState((Button)_sectionNavigation.Children[i], i == selectedIndex);
                return;
            }
            _navigationFamily = _selectedDevice;
            _sectionNavigation.Children.Clear();
            for (int i = 0; i < titles.Length; i++)
            {
                int index = i;
                int pageIndex = keyboard ? index : mousePageByNavigationIndex[index];
                Button item = CreateSectionNavigationButton(icons[i], titles[i], delegate
                {
                    int previousPage = keyboard ? _keyboardPageIndex : _mousePageIndex;
                    if (keyboard && previousPage != pageIndex && !CanLeaveKeyboardAssignmentEditor())
                        return;
                    if (keyboard)
                    {
                        _keyboardPageIndex = pageIndex;
                    }
                    else
                    {
                        if (pageIndex != 1 && _mouseEditor.SelectedButtonSlot >= 0)
                            _mouseEditor.SelectButton(-1);
                        _mousePageIndex = pageIndex;
                        if (_mouseEditor != null)
                        {
                            _mouseEditor.SelectPage(pageIndex);
                            if (pageIndex == 0 || pageIndex == 2 || pageIndex == 3 || pageIndex == 5)
                            {
                                _mouseEditor.SetEndpoint(GetCurrentMouseEditorEndpoint());
                            }
                        }
                    }
                    _sectionTitle.Text = keyboard
                        ? titles[pageIndex]
                        : new[] { "DPI 设置", "按键设置", "宏设置", "性能设置", "参数设置", "配置管理", "其他设置" }[pageIndex];
                    if (keyboard)
                    {
                        SetPageVisibility(_keyboardPages, pageIndex);
                    }
                    else
                    {
                        _deviceArtwork.ShowMouseLabels = pageIndex == 1;
                        _deviceArtwork.InvalidateVisual();
                    }
                    UpdateContentLayout();
                    if (previousPage != pageIndex)
                    {
                        int previousIndex = keyboard ? previousPage :
                            Array.IndexOf(mousePageByNavigationIndex, previousPage);
                        EnterDevicePage(index < previousIndex);
                    }
                    UpdateSectionNavigation();
                });
                AutomationProperties.SetName(item, titles[i]);
                SetSectionNavigationState(item, i == selectedIndex);
                _sectionNavigation.Children.Add(item);
            }
            if (keyboard) _sectionNavigation.Children.Add(_aulaMusicNavigation);
            SetSectionNavigationState(_aulaMusicNavigation, keyboard && _keyboardPageIndex == 6);
            if (_sidebarCollapsed) SetSidebarCollapsed(true, false);
        }

        private static void SetPageVisibility(IList<UIElement> pages, int selectedIndex)
        {
            for (int i = 0; i < pages.Count; i++)
            {
                pages[i].Visibility = i == selectedIndex ? Visibility.Visible : Visibility.Collapsed;
            }
        }

        private static void SetSectionNavigationState(Button button, bool selected)
        {
            ShellNavigationVisualStates.GetValue(
                button, delegate { return new ShellNavigationVisualState(); }).Selected = selected;
            button.BorderThickness = new Thickness(0);
            Grid content = button.Content as Grid;
            if (content == null || content.Children.Count < 3) return;
            content.Children[2].Visibility = selected ? Visibility.Visible : Visibility.Collapsed;
            button.Tag = selected ? "selected" : "normal";
            AutomationProperties.SetItemStatus(button, selected ? "selected" : "normal");
            RefreshShellNavigationVisual(button, button.IsLoaded);
        }

        private void UpdateContentLayout()
        {
            bool keyboard = _selectedDevice == DeviceFamily.AulaF87Pro;
            bool keyboardAssignment = keyboard && _keyboardPageIndex == 1;
            _overviewContent.Visibility = keyboard && !keyboardAssignment ? Visibility.Visible : Visibility.Collapsed;
            _keyboardPages[1].Visibility = keyboardAssignment ? Visibility.Visible : Visibility.Collapsed;
            _keyboardLayerTools.Visibility = keyboardAssignment ? Visibility.Visible : Visibility.Collapsed;
            _keyboardLayerTools.IsEnabled = !_busy;
            _deviceArtwork.KeyboardSelectionEnabled = keyboardAssignment && !_busy;
            UpdateLightingPreview();
            if (keyboardAssignment) EnsureKeyboardAssignmentEditor();
            bool emptyMouseSelection = !keyboard && _mousePageIndex == 1 &&
                _mouseEditor.SelectedButtonSlot < 0;
            UpdateMouseEditorTranslation(!keyboard && _mousePageIndex == 1, !emptyMouseSelection);
            _contentSurface.Visibility = Visibility.Visible;
            if (keyboard)
            {
                bool showKeyboardPreview = _keyboardPageIndex == 0 || _keyboardPageIndex == 1;
                _keyboardPreviewRow.Height = new GridLength(showKeyboardPreview ? 1 : 0, GridUnitType.Star);
                _keyboardEditorRow.Height = new GridLength(1, GridUnitType.Star);
                _editorColumn.MinWidth = 0;
                _previewPanel.Visibility = showKeyboardPreview ? Visibility.Visible : Visibility.Collapsed;
                _previewPanel.Background = DriverTheme.Surface;
                _previewPanel.Margin = new Thickness(0, 0, 0, 2);
                _previewPanel.ClipToBounds = true;
                UpdateKeyboardPreviewClip();
                Grid.SetRow(_previewPanel, 0);
                Grid.SetColumn(_previewPanel, 0);
                Grid.SetColumnSpan(_previewPanel, 2);
                Grid.SetRow(_contentSurface, 1);
                Grid.SetColumn(_contentSurface, 0);
                Grid.SetColumnSpan(_contentSurface, 2);
                SetContentColumnWidths(1, 0);
                return;
            }
            _keyboardPreviewRow.Height = new GridLength(1, GridUnitType.Star);
            _keyboardEditorRow.Height = new GridLength(0);
            _previewPanel.Background = Brushes.Transparent;
            _previewPanel.Margin = new Thickness(0);
            UpdateKeyboardPreviewClip();
            Grid.SetRow(_previewPanel, 0);
            Grid.SetColumn(_previewPanel, 0);
            Grid.SetColumnSpan(_previewPanel, 1);
            Grid.SetRow(_contentSurface, 0);
            _editorColumn.MinWidth = emptyMouseSelection ? 0 : 300;
            bool showMouseArtwork = _mousePageIndex == 1;
            if (!showMouseArtwork)
            {
                _previewPanel.Visibility = Visibility.Collapsed;
                SetContentColumnWidths(0, 1);
                Grid.SetColumn(_contentSurface, 0);
                Grid.SetColumnSpan(_contentSurface, 2);
                return;
            }

            _previewPanel.Visibility = Visibility.Visible;
            double previewShare = emptyMouseSelection
                    ? 1
                    : _mousePageIndex == 1
                        ? 0.65
                        : 0.60;
            SetContentColumnWidths(previewShare, 1 - previewShare);
            Grid.SetColumn(_contentSurface, 1);
            Grid.SetColumnSpan(_contentSurface, 1);
        }

        private void UpdateKeyboardPreviewClip()
        {
            if (_selectedDevice != DeviceFamily.AulaF87Pro ||
                _previewPanel.ActualWidth <= 0 || _previewPanel.ActualHeight <= 0)
            {
                _previewPanel.Clip = null;
                return;
            }

            _previewPanel.Clip = new RectangleGeometry(
                new Rect(0, 0, _previewPanel.ActualWidth, _previewPanel.ActualHeight), 6, 6);
        }

        private void UpdateMouseEditorTranslation(bool mouseKeyPage, bool visible)
        {
            if (!mouseKeyPage)
            {
                _mouseEditorSelectionVisible = null;
                _mouseEditorSlideTarget = 0;
                _editorHost.IsHitTestVisible = true;
                DriverTheme.TransitionDouble(
                    _mouseEditorTranslation, TranslateTransform.XProperty, 0, 0, false, true);
                return;
            }
            if (_mouseEditorSelectionVisible == visible) return;
            bool animate = IsLoaded && _contentLayoutAnimated;
            double width = Math.Max(300, _contentWorkspace.ActualWidth * 0.35);
            if (visible && animate && _mouseEditorSelectionVisible != true)
                DriverTheme.TransitionDouble(
                    _mouseEditorTranslation, TranslateTransform.XProperty, width, 0, false, true);
            _mouseEditorSelectionVisible = visible;
            _mouseEditorSlideTarget = visible ? 0 : width;
            _editorHost.IsHitTestVisible = visible;
            DriverTheme.TransitionDouble(
                _mouseEditorTranslation, TranslateTransform.XProperty,
                _mouseEditorSlideTarget, 150, animate, true);
        }

        private void SetContentColumnWidths(double previewShare, double editorShare)
        {
            GridLength preview = new GridLength(previewShare, GridUnitType.Star);
            GridLength editor = new GridLength(editorShare, GridUnitType.Star);
            if (_previewColumn.Width.Value == preview.Value &&
                _editorColumn.Width.Value == editor.Value)
                return;

            bool animate = IsLoaded && _contentLayoutAnimated &&
                _selectedDevice != DeviceFamily.AulaF87Pro;
            DriverTheme.TransitionGridLength(
                _previewColumn, ColumnDefinition.WidthProperty, preview, 150, animate);
            DriverTheme.TransitionGridLength(
                _editorColumn, ColumnDefinition.WidthProperty, editor, 150, animate);
        }

        private void UpdateSelectedDevice()
        {
            _desktopShell.UpdateBattery(_mouseObservation, _keyboardObservation);
            bool keyboard = _selectedDevice == DeviceFamily.AulaF87Pro;
            ApplyShellPalette();
            _overviewContent.Visibility = keyboard && _keyboardPageIndex != 1
                ? Visibility.Visible : Visibility.Collapsed;
            _editorHost.Visibility = keyboard ? Visibility.Collapsed : Visibility.Visible;
            _deviceDetails.Visibility = keyboard ? Visibility.Visible : Visibility.Collapsed;
            if (!keyboard && !_mouseEditor.IsOperating)
            {
                HidEndpoint endpoint = GetCurrentMouseEditorEndpoint();
                _mouseEditor.SetEndpoint(endpoint);
                _mouseEditor.SelectPage(_mousePageIndex);
                ScheduleMouseInitialLoad(endpoint);
            }
            List<HidEndpoint> candidates = keyboard ? GetKeyboardCandidates() : GetMouseBatteryCandidates();
            List<HidEndpoint> wiredKeyboardEvidence = keyboard
                ? GetWiredKeyboardEvidenceCandidates()
                : new List<HidEndpoint>();
            List<HidEndpoint> wiredFeatureCandidates = keyboard
                ? GetWiredKeyboardFeatureCandidates()
                : new List<HidEndpoint>();
            if (!_keyboardMusicEditor.IsOperating)
                _keyboardMusicEditor.SetEndpoint(
                    keyboard && _scanError == null && wiredFeatureCandidates.Count == 1
                        ? wiredFeatureCandidates[0]
                        : null);
            if (_keyboardAssignmentEditor != null && !_keyboardAssignmentEditor.IsOperating)
                _keyboardAssignmentEditor.SetEndpoint(
                    keyboard && _scanError == null && wiredFeatureCandidates.Count == 1
                        ? wiredFeatureCandidates[0]
                        : null);
            _pageTitle.Text = keyboard ? "狼蛛 AULA F87 Pro" : "ATK / VXE R1 SE+ 长续航版";
            _pageSubtitle.Text = keyboard
                ? "USB 有线 · KEY / FN1 · 灯光与无线设置"
                : "按键 · DPI · 性能 · 板载配置";
            _previewDeviceName.Text = keyboard ? "AULA F87 Pro" : "ATK / VXE R1 SE+";
            _deviceArtwork.IsKeyboard = keyboard;
            _deviceArtwork.ShowMouseLabels = !keyboard && _mousePageIndex == 1;
            _deviceArtwork.MouseImage = keyboard ? null : LoadMouseImage(_mouseAppearance);
            _deviceArtwork.InvalidateVisual();
            _sectionTitle.Text = keyboard
                ? new[] { "灯光设置", "按键设置", "宏设置", "性能设置", "配置管理", "其他设置", "音乐律动" }[
                    Math.Min(_keyboardPageIndex, 6)]
                : new[] { "DPI", "按键", "宏", "性能", "参数", "配置", "其它" }[
                    Math.Min(_mousePageIndex, 6)];
            UpdateContentLayout();
            _readBatteryButton.Visibility = Visibility.Visible;
            _readSettingsButton.Visibility = keyboard ? Visibility.Visible : Visibility.Collapsed;
            _readWiredSnapshotButton.Visibility =
                keyboard ? Visibility.Visible : Visibility.Collapsed;
            _wiredColorsButton.Visibility = keyboard ? Visibility.Visible : Visibility.Collapsed;
            _wiredColorsButton.IsEnabled = keyboard && !_busy && _scanError == null &&
                wiredFeatureCandidates.Count == 1;
            _settingsInfo.Visibility = keyboard ? Visibility.Visible : Visibility.Collapsed;
            _keyboardSettingsPanel.Visibility = keyboard ? Visibility.Visible : Visibility.Collapsed;
            _readBatteryButton.IsEnabled =
                !_busy && _scanError == null && candidates.Count == 1;
            _readBatteryButton.ToolTip = GetBatteryButtonHelp(candidates.Count);
            _readSettingsButton.IsEnabled =
                keyboard && !_busy && _scanError == null && candidates.Count == 1;
            _readSettingsButton.ToolTip = GetSettingsButtonHelp(candidates.Count);
            _readWiredSnapshotButton.IsEnabled =
                keyboard &&
                !_busy &&
                _scanError == null &&
                wiredFeatureCandidates.Count == 1;
            _readWiredSnapshotButton.ToolTip = _busy
                ? "设备操作进行中"
                : _scanError != null
                    ? "扫描失败，请刷新设备后再读取"
                    : wiredFeatureCandidates.Count == 0
                        ? "需要唯一的 258A:010C、FF00:0001、520 字节 Feature 接口"
                        : wiredFeatureCandidates.Count > 1
                            ? "发现多个有线 Feature 接口，为避免选错设备已禁用读取"
                            : "读取型号指纹、灯效块、调色板和 KEY / FN1";
            bool keyboardBaselineMatches =
                _keyboardSettingsBaseline != null &&
                !_keyboardSettingsStale &&
                candidates.Count == 1 &&
                String.Equals(
                    _settingsObservationPath,
                    candidates[0].DevicePath,
                    StringComparison.OrdinalIgnoreCase);
            _keyboardEffect.IsEnabled = keyboardBaselineMatches && !_busy;
            _keyboardBrightness.IsEnabled = keyboardBaselineMatches && !_busy;
            _keyboardSpeed.IsEnabled = keyboardBaselineMatches && !_busy;
            _keyboardColorMode.IsEnabled = keyboardBaselineMatches && !_busy;
            _keyboardColor.IsEnabled = keyboardBaselineMatches && !_busy;
            _keyboardSleep.IsEnabled = keyboardBaselineMatches && !_busy;
            _keyboardDebounce.IsEnabled = keyboardBaselineMatches && !_busy;
            bool verifiedWirelessSettings = keyboard && _scanError == null && keyboardBaselineMatches &&
                F87ProConnectionClassifier.HasConfirmedWirelessReportIds(candidates[0]);
            bool verifiedWirelessLighting = verifiedWirelessSettings &&
                (_keyboardColorMode.SelectedIndex == 0 || SelectedKeyboardEffectId() == 0);
            _applyKeyboardEffectButton.IsEnabled =
                verifiedWirelessLighting &&
                keyboardBaselineMatches &&
                !_busy &&
                _keyboardEffect.SelectedItem != null &&
                F87ProWirelessControlCodec.IsSupportedEffect(SelectedKeyboardEffectId()) &&
                (SelectedKeyboardEffectId() == 0 ||
                    (_keyboardColorMode.SelectedIndex >= 0 &&
                    (_keyboardColorMode.SelectedIndex == 0 || (_keyboardColorExplicitlySet && HasValidKeyboardColor())) &&
                    _keyboardBrightness.SelectedIndex >= 0 &&
                    _keyboardSpeed.SelectedIndex >= 0));
            _applyKeyboardAllKeysButton.IsEnabled = _applyKeyboardPerKeyButton.IsEnabled =
                keyboard && _scanError == null && wiredFeatureCandidates.Count == 1 && !_busy;
            _keyboardColor.IsEnabled = (keyboardBaselineMatches || _applyKeyboardAllKeysButton.IsEnabled) && !_busy;
            // The offline controls never populate the values used by an apply or profile command.
            _useSampleLighting = !keyboardBaselineMatches;
            _sampleEffect.IsEnabled = _sampleLevels.IsEnabled = _sampleColors.IsEnabled = !_busy;
            _sampleChoices.Visibility = _sampleLevels.Visibility = _sampleColors.Visibility =
                _useSampleLighting ? Visibility.Visible : Visibility.Collapsed;
            _deviceChoices.Visibility = _deviceLevels.Visibility =
                _useSampleLighting ? Visibility.Collapsed : Visibility.Visible;
            _deviceColors.Visibility = !_useSampleLighting || _applyKeyboardAllKeysButton.IsEnabled
                ? Visibility.Visible : Visibility.Collapsed;
            _deviceColorModeLabel.Visibility = _keyboardColorMode.Visibility = _deviceChoices.Visibility;
            _deviceColorValueLabel.Text = _useSampleLighting ? "有线全键单色值" : "单色值";
            UpdateLightingPreview();
            _applyKeyboardSleepButton.IsEnabled =
                verifiedWirelessSettings &&
                keyboardBaselineMatches && !_busy && _keyboardSleep.SelectedIndex >= 0;
            _applyKeyboardDebounceButton.IsEnabled =
                verifiedWirelessSettings &&
                keyboardBaselineMatches && !_busy && _keyboardDebounce.SelectedIndex >= 0;
            bool profileHasStandardMode = _keyboardSettingsBaseline != null &&
                _keyboardSettingsBaseline.IsStandardLightingMode;
            bool canCreateProfile = keyboardBaselineMatches &&
                profileHasStandardMode &&
                F87ProWirelessControlCodec.IsSupportedEffect(SelectedKeyboardEffectId()) &&
                _keyboardSleep.SelectedIndex >= 0 &&
                _keyboardDebounce.SelectedIndex >= 0 &&
                (SelectedKeyboardEffectId() == 0 ||
                    (_keyboardBrightness.SelectedIndex >= 0 &&
                    _keyboardSpeed.SelectedIndex >= 0 &&
                    _keyboardColorMode.SelectedIndex >= 0 &&
                    (_keyboardColorMode.SelectedIndex == 0 ||
                    (_keyboardColorExplicitlySet && HasValidKeyboardColor()))));
            bool hasSelectedProfile = SelectedKeyboardProfile() != null;
            bool hasSelectedProfileEntry = SelectedKeyboardProfileEntry() != null;
            _keyboardProfile.IsEnabled = keyboard && !_busy;
            _saveKeyboardProfileButton.IsEnabled = keyboard && !_busy && canCreateProfile;
            _applyKeyboardProfileButton.IsEnabled =
                verifiedWirelessSettings &&
                keyboard && !_busy && keyboardBaselineMatches && hasSelectedProfile;
            foreach (Button blocked in new[] {
                _applyKeyboardEffectButton, _applyKeyboardAllKeysButton,
                _applyKeyboardPerKeyButton, _applyKeyboardSleepButton,
                _applyKeyboardDebounceButton, _applyKeyboardProfileButton })
                if (!blocked.IsEnabled)
                    blocked.ToolTip = "当前连接方式尚未通过目标设备的身份、配置回读及恢复验证";
            _importKeyboardProfileButton.IsEnabled = keyboard && !_busy;
            _exportKeyboardProfileButton.IsEnabled = keyboard && !_busy && hasSelectedProfile;
            _copyKeyboardProfileButton.IsEnabled = keyboard && !_busy && hasSelectedProfile;
            _renameKeyboardProfileButton.IsEnabled = keyboard && !_busy && hasSelectedProfile;
            _deleteKeyboardProfileButton.IsEnabled =
                keyboard && !_busy && hasSelectedProfileEntry;
            if (keyboardBaselineMatches && !profileHasStandardMode)
            {
                _saveKeyboardProfileButton.ToolTip = "当前灯效模式未知，不能保存为配置档";
            }
            else if (keyboardBaselineMatches && !canCreateProfile)
            {
                _saveKeyboardProfileButton.ToolTip = "请先读取并选择可解释的灯效、休眠和防抖参数";
            }
            else
            {
                _saveKeyboardProfileButton.ToolTip = null;
            }
            _keyboardSettingsStatus.Text = _keyboardSettingsStale && _keyboardSettingsBaseline != null
                ? "上次读取已过期 · " + _keyboardControlMessage
                : _keyboardControlMessage;
            _keyboardSettingsStatus.Visibility = _keyboardSettingsStatus.Text == "尚未读取"
                ? Visibility.Collapsed : Visibility.Visible;
            _keyboardSettingsStatus.Foreground = _keyboardSettingsStale
                ? WarningBrush
                : _keyboardControlMessage.StartsWith("候选参数已读取", StringComparison.Ordinal) ||
                  _keyboardControlMessage.StartsWith("候选参数已应用", StringComparison.Ordinal)
                    ? DriverTheme.Accent
                    : DriverTheme.Text;
            _deviceStatus.Text = CandidateStatus(candidates.Count);
            _deviceStatus.Foreground = candidates.Count > 0
                ? keyboard ? DriverTheme.Accent : AccentBrush
                : keyboard ? DriverTheme.Text : MutedBrush;
            if (keyboard && wiredFeatureCandidates.Count == 1)
            {
                _deviceStatus.Text = candidates.Count == 1
                    ? "USB 有线已就绪 · 2.4G 接收器待机"
                    : "已发现 USB 有线接口";
                _deviceStatus.Foreground = DriverTheme.Accent;
            }
            else if (keyboard && candidates.Count == 0 && wiredKeyboardEvidence.Count > 0)
            {
                _deviceStatus.Text = "已发现有线设备 · 控制接口待确认";
                _deviceStatus.Foreground = WarningBrush;
            }
            if (_scanError != null)
            {
                _deviceStatus.Text = "扫描失败";
                _deviceStatus.Foreground = WarningBrush;
            }
            _connectionValue.Text = _scanError != null
                ? "扫描失败 · 设备状态未知"
                : keyboard && candidates.Count == 0 && wiredKeyboardEvidence.Count > 0
                    ? wiredFeatureCandidates.Count == 1
                        ? "USB 有线 · 板载配置"
                        : "USB 有线 · 控制接口待确认"
                : GetConnectionDescription(keyboard, candidates);
            _interfaceValue.Text = _scanError != null
                ? "扫描结果不可用"
                : keyboard && candidates.Count == 0 && wiredKeyboardEvidence.Count > 0
                    ? FormatCandidateEndpoints(wiredKeyboardEvidence)
                : FormatCandidateEndpoints(candidates);

            BatteryObservation selectedObservation = keyboard ? _keyboardObservation : _mouseObservation;
            if (selectedObservation != null)
            {
                ShowBattery(selectedObservation);
            }
            else
            {
                _batteryValue.Text = String.Empty;
                _batteryValue.Visibility = Visibility.Collapsed;
                _batteryStatus.Text = _scanError != null
                    ? "扫描失败，无法确认设备"
                    : candidates.Count == 0
                        ? (keyboard && wiredFeatureCandidates.Count == 1
                            ? "USB 有线模式不报电量，请切到 2.4G 读取"
                            : "未发现候选设备")
                        : candidates.Count > 1
                            ? "接口不唯一，读取已禁用"
                            : (keyboard && wiredFeatureCandidates.Count == 1
                                ? "USB 有线模式不报电量，请切到 2.4G 唤醒后读取"
                                : "尚未读取");
                _batteryStatus.Foreground = MutedBrush;
            }
            List<HidEndpoint> mouseCandidatesForStatus = GetMouseCandidates();
            BatteryObservation mouseObservation = _mouseObservation;
            string mouseBattery = mouseObservation != null && mouseObservation.Percent.HasValue
                ? mouseObservation.Percent.Value.ToString(CultureInfo.InvariantCulture) + "%" +
                    (mouseObservation.Freshness == BatteryFreshness.Stale ? " · 上次读取" : "")
                : null;
            string mouseCharge = mouseObservation != null &&
                mouseObservation.Freshness == BatteryFreshness.Fresh &&
                mouseObservation.IsCharging == true
                    ? "充电中"
                    : null;
            _mouseEditor.SetDeviceStatus(
                _scanError == null
                    ? GetConnectionDescription(false, mouseCandidatesForStatus)
                    : "扫描失败 · 状态未知",
                mouseBattery,
                mouseCharge);
            _settingsStatus.Text = _settingsObservationStale
                ? "上次读取已过期 · " + _settingsObservationMessage
                : _settingsObservationMessage;
            _settingsStatus.Foreground = _settingsObservationStale
                ? WarningBrush
                : _settingsObservationMessage.StartsWith("设置帧已校验", StringComparison.Ordinal)
                    ? AccentBrush
                    : MutedBrush;

            SetFooterMessage(_footerMessage);
            _updatedValue.Text = _scanError != null
                ? _lastScan.HasValue
                    ? "最近成功扫描 " + _lastScan.Value.ToLocalTime().ToString("HH:mm:ss")
                    : "扫描失败"
                : _lastScan.HasValue
                    ? "扫描于 " + _lastScan.Value.ToLocalTime().ToString("HH:mm:ss")
                    : "未扫描";
            UpdateSidebarStatus();
            bool observationAvailable = _lastScan.HasValue && _scanError == null;
            SetDeviceNavigationAvailability(
                _mouseNavigation,
                !observationAvailable || GetMouseBatteryCandidates().Count > 0);
            SetDeviceNavigationAvailability(
                _keyboardNavigation,
                !observationAvailable ||
                    GetKeyboardCandidates().Count > 0 ||
                    GetWiredKeyboardEvidenceCandidates().Count > 0);
        }

        private HidEndpoint GetCurrentMouseEditorEndpoint()
        {
            List<HidEndpoint> candidates = GetMouseCandidates();
            return _scanError == null && candidates.Count == 1 ? candidates[0] : null;
        }

        private void ScheduleMouseInitialLoad(HidEndpoint endpoint)
        {
            if (AtHome || _busy || endpoint == null || _mouseInitialLoadScheduled) return;

            _mouseInitialLoadScheduled = true;
            Dispatcher.BeginInvoke(new Action(async delegate
            {
                try
                {
                    List<HidEndpoint> candidates = GetMouseCandidates();
                    if (!AtHome && !_busy && _selectedDevice == DeviceFamily.DragonflyR1Se &&
                        _scanError == null &&
                        candidates.Count == 1 &&
                        String.Equals(
                            candidates[0].DevicePath,
                            endpoint.DevicePath,
                            StringComparison.OrdinalIgnoreCase))
                    {
                        await _mouseEditor.LoadEndpointAsync();
                    }
                }
                finally
                {
                    _mouseInitialLoadScheduled = false;
                }
            }), DispatcherPriority.Background);
        }

        private static BitmapImage LoadMouseImage()
        {
            return LoadMouseImage("white");
        }

        private static BitmapImage LoadMouseImage(string appearance)
        {
            bool black = String.Equals(appearance, "black", StringComparison.OrdinalIgnoreCase);
            BitmapImage cached = black ? _mouseBlackArtwork : _mouseWhiteArtwork;
            if (cached != null) return cached;
            string resource = black
                ? "PulseDrive.App.Assets.OfficialAtk.r1-black.png"
                : "PulseDrive.App.Assets.OfficialAtk.r1-white.png";
            using (Stream stream = typeof(MainWindow).Assembly.GetManifestResourceStream(resource))
            {
                if (stream == null) return null;
                BitmapImage image = new BitmapImage();
                image.BeginInit();
                image.CacheOption = BitmapCacheOption.OnLoad;
                image.StreamSource = stream;
                image.DecodePixelWidth = 240;
                image.EndInit();
                image.Freeze();
                if (black) _mouseBlackArtwork = image;
                else _mouseWhiteArtwork = image;
                return image;
            }
        }

        private async System.Threading.Tasks.Task RefreshDevicesAsync()
        {
            if (_busy)
            {
                return;
            }

            SetFooterMessage("正在扫描");
            SetBusy(true);
            try
            {
                _endpoints = await _transport.EnumerateAsync(CancellationToken.None);
                _lastScan = DateTimeOffset.UtcNow;
                _scanError = null;
                if (_keyboardObservation != null &&
                    _keyboardObservation.Freshness == BatteryFreshness.Fresh &&
                    !GetKeyboardCandidates().Any(delegate(HidEndpoint endpoint)
                    {
                        return String.Equals(
                            endpoint.DevicePath,
                            _keyboardObservationPath,
                            StringComparison.OrdinalIgnoreCase);
                    }))
                {
                    MarkKeyboardObservationStale("扫描结果中已不存在原接口");
                }
                if (_mouseObservation != null &&
                    _mouseObservation.Freshness == BatteryFreshness.Fresh &&
                    !GetMouseBatteryCandidates().Any(delegate(HidEndpoint endpoint)
                    {
                        return String.Equals(
                            endpoint.DevicePath,
                            _mouseObservationPath,
                            StringComparison.OrdinalIgnoreCase);
                    }))
                {
                    MarkMouseObservationStale("扫描结果中已不存在原接口");
                }
                if (_settingsObservationPath != null &&
                    !GetKeyboardCandidates().Any(delegate(HidEndpoint endpoint)
                    {
                        return String.Equals(
                            endpoint.DevicePath,
                            _settingsObservationPath,
                            StringComparison.OrdinalIgnoreCase);
                    }))
                {
                    _settingsObservationStale = true;
                    _keyboardSettingsStale = true;
                }
                _deviceStatus.Text = CandidateStatus(
                    _selectedDevice == DeviceFamily.AulaF87Pro
                        ? GetKeyboardCandidates().Count
                        : GetMouseBatteryCandidates().Count);
                int count = _selectedDevice == DeviceFamily.AulaF87Pro
                    ? GetKeyboardCandidates().Count
                    : GetMouseBatteryCandidates().Count;
                SetFooterMessage(String.Format("扫描完成 · {0} 个匹配接口", count));
            }
            catch (Exception error)
            {
                _endpoints = new List<HidEndpoint>();
                MarkKeyboardObservationStale("扫描失败，设备状态未确认");
                MarkMouseObservationStale("扫描失败，设备状态未确认");
                if (_settingsObservationPath != null)
                {
                    _settingsObservationStale = true;
                    _keyboardSettingsStale = true;
                }
                _scanError = error.Message;
                SetFooterMessage(error.Message);
            }
            finally
            {
                SetBusy(false);
                UpdateSelectedDevice();
            }
        }

        private async System.Threading.Tasks.Task ReadSelectedBatteryAsync()
        {
            if (_selectedDevice == DeviceFamily.AulaF87Pro)
            {
                await ReadKeyboardBatteryAsync();
            }
            else
            {
                await ReadMouseBatteryAsync();
            }
        }

        private async System.Threading.Tasks.Task RefreshBatteryObservationsAsync(bool refreshDevices)
        {
            if (_batteryRefreshRunning || _busy)
            {
                return;
            }

            _batteryRefreshRunning = true;
            try
            {
                if (refreshDevices)
                {
                    await RefreshDevicesAsync();
                }
                if (_scanError == null)
                {
                    await ReadKeyboardBatteryAsync();
                    await ReadMouseBatteryAsync();
                }
            }
            catch (Exception error)
            {
                SetFooterMessage("托盘电量刷新失败 · " + error.GetType().Name);
            }
            finally
            {
                _batteryRefreshRunning = false;
            }
        }

        private async System.Threading.Tasks.Task ReadKeyboardBatteryAsync()
        {
            List<HidEndpoint> candidates = GetKeyboardCandidates();
            if (_busy || candidates.Count != 1)
            {
                return;
            }

            HidEndpoint endpoint = candidates[0];
            string requestedPath = endpoint.DevicePath;
            SetFooterMessage("正在读取");
            SetBusy(true);
            _batteryStatus.Text = "正在读取";
            _batteryStatus.Foreground = MutedBrush;
            try
            {
                BatteryObservation next = await _keyboardBattery.ReadAsync(
                    endpoint,
                    TimeSpan.FromSeconds(4),
                    CancellationToken.None);
                _keyboardObservation =
                    BatteryObservationPolicy.PreserveLastKnownForEndpoint(
                        _keyboardObservation,
                        _keyboardObservationPath,
                        requestedPath,
                        next);
                _keyboardObservationPath = requestedPath;
                ShowBattery(_keyboardObservation);
                SetFooterMessage(_keyboardObservation.Freshness == BatteryFreshness.Fresh
                    ? "读取完成"
                    : _keyboardObservation.Detail.IndexOf(
                        "timed out",
                        StringComparison.OrdinalIgnoreCase) >= 0
                        ? "查询超时"
                        : "电量未知");
            }
            catch (Exception error)
            {
                BatteryObservation unknown = BatteryObservation.Unknown(
                    DeviceFamily.AulaF87Pro,
                    DateTimeOffset.UtcNow,
                    error.GetType().Name);
                _keyboardObservation =
                    BatteryObservationPolicy.PreserveLastKnownForEndpoint(
                        _keyboardObservation,
                        _keyboardObservationPath,
                        requestedPath,
                        unknown);
                _keyboardObservationPath = requestedPath;
                ShowBattery(_keyboardObservation);
                SetFooterMessage(error.Message);
            }
            finally
            {
                SetBusy(false);
                UpdateSelectedDevice();
            }
        }

        private async System.Threading.Tasks.Task ReadMouseBatteryAsync()
        {
            List<HidEndpoint> candidates = GetMouseBatteryCandidates();
            if (_busy || candidates.Count != 1)
            {
                return;
            }

            HidEndpoint endpoint = candidates[0];
            string requestedPath = endpoint.DevicePath;
            SetFooterMessage("正在读取鼠标电量");
            SetBusy(true);
            _batteryStatus.Text = "正在读取";
            _batteryStatus.Foreground = MutedBrush;
            try
            {
                BatteryObservation next = await _mouseBattery.ReadAsync(
                    endpoint,
                    TimeSpan.FromMilliseconds(1800),
                    CancellationToken.None);
                _mouseObservation =
                    BatteryObservationPolicy.PreserveLastKnownForEndpoint(
                        _mouseObservation,
                        _mouseObservationPath,
                        requestedPath,
                        next);
                _mouseObservationPath = requestedPath;
                ShowBattery(_mouseObservation);
                SetFooterMessage(_mouseObservation.Freshness == BatteryFreshness.Fresh
                    ? "鼠标电量读取完成"
                    : _mouseObservation.Freshness == BatteryFreshness.Stale
                        ? "鼠标电量暂未更新"
                        : "鼠标电量未知");
            }
            catch (Exception error)
            {
                BatteryObservation unknown = BatteryObservation.Unknown(
                    DeviceFamily.DragonflyR1Se,
                    DateTimeOffset.UtcNow,
                    error.GetType().Name);
                _mouseObservation =
                    BatteryObservationPolicy.PreserveLastKnownForEndpoint(
                        _mouseObservation,
                        _mouseObservationPath,
                        requestedPath,
                        unknown);
                _mouseObservationPath = requestedPath;
                ShowBattery(_mouseObservation);
                SetFooterMessage("鼠标电量读取失败");
            }
            finally
            {
                SetBusy(false);
                UpdateSelectedDevice();
            }
        }

        private async System.Threading.Tasks.Task ReadWiredKeyboardSnapshotAsync()
        {
            List<HidEndpoint> candidates = GetWiredKeyboardFeatureCandidates();
            if (_busy ||
                _scanError != null ||
                candidates.Count != 1)
            {
                return;
            }

            MessageBoxResult confirmation = MessageBox.Show(
                this,
                "读取型号指纹、灯效、调色板和 KEY / FN1 当前映射。读取结果仅在窗口显示；保存完整备份请使用“备份与恢复”。继续读取？",
                "确认读取有线键盘",
                MessageBoxButton.YesNo,
                MessageBoxImage.Information);
            if (confirmation != MessageBoxResult.Yes)
            {
                return;
            }

            SetFooterMessage("正在读取有线键盘快照");
            SetBusy(true);
            CancellationTokenSource cancellation = new CancellationTokenSource();
            _wiredSnapshotCancellation = cancellation;
            F87ProWiredReadSnapshot snapshot;
            try
            {
                snapshot = await _keyboardWiredRead.ReadAsync(
                    candidates[0],
                    TimeSpan.FromSeconds(20),
                    cancellation.Token);
            }
            catch (OperationCanceledException)
            {
                SetFooterMessage("有线键盘快照读取已取消");
                return;
            }
            catch (Exception error)
            {
                SetFooterMessage(
                    "有线键盘快照读取失败 · " + error.GetType().Name);
                MessageBox.Show(
                    this,
                    "快照读取失败：" + error.Message +
                    "\n本次只发送了配置读取请求。",
                    "F87 Pro 有线快照",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
                return;
            }
            finally
            {
                if (Object.ReferenceEquals(
                    _wiredSnapshotCancellation,
                    cancellation))
                {
                    _wiredSnapshotCancellation = null;
                }
                cancellation.Dispose();
                SetBusy(false);
                UpdateSelectedDevice();
                if (_exitRequested)
                {
                    DispatcherOperation pendingClose = Dispatcher.BeginInvoke(
                        new Action(Close),
                        DispatcherPriority.Background);
                }
            }

            F87ProWiredSnapshotWindow window =
                new F87ProWiredSnapshotWindow(snapshot)
                {
                    Owner = this
                };
            window.ShowDialog();
            SetFooterMessage("有线键盘只读快照已显示 · 未保存");
        }

        private bool CancelWiredSnapshotIfRunning()
        {
            CancellationTokenSource cancellation = _wiredSnapshotCancellation;
            if (cancellation == null)
            {
                return false;
            }

            try
            {
                cancellation.Cancel();
            }
            catch (ObjectDisposedException)
            {
                return false;
            }
            SetFooterMessage("正在取消有线键盘快照读取");
            return true;
        }

        private async System.Threading.Tasks.Task ReadKeyboardSettingsAsync()
        {
            List<HidEndpoint> candidates = GetKeyboardCandidates();
            if (_busy || _scanError != null || candidates.Count != 1)
            {
                return;
            }

            HidEndpoint endpoint = candidates[0];
            _settingsObservationPath = endpoint.DevicePath;
            _settingsObservationStale = false;
            _keyboardSettingsStale = false;
            _keyboardSettingsBaseline = null;
            _settingsObservationMessage = "正在等待键盘响应，请轻按 Shift 唤醒";
            _keyboardControlMessage = "正在读取候选参数";
            _settingsStatus.Text = _settingsObservationMessage;
            _keyboardSettingsStatus.Text = _keyboardControlMessage;
            _settingsStatus.Foreground = MutedBrush;
            _keyboardSettingsStatus.Foreground = DriverTheme.Text;
            SetFooterMessage("正在读取配置快照");
            SetBusy(true);

            try
            {
                F87ProWirelessConfiguration configuration = await _keyboardControl.ReadWhileWakingAsync(
                    endpoint,
                    CancellationToken.None);
                _keyboardSettingsBaseline = configuration;
                _keyboardColorExplicitlySet = false;
                PopulateKeyboardSettings(configuration);
                _settingsObservationMessage = String.Format(
                    "设置帧已校验 · 10 帧 · {0}",
                    DateTimeOffset.Now.ToString("HH:mm:ss"));
                _keyboardControlMessage = "候选参数已读取 · 写入协议尚未在本机真机验证";
                SetFooterMessage("键盘候选参数读取完成");
            }
            catch (TimeoutException)
            {
                _settingsObservationMessage = "接收器未响应，请确认 2.4G 模式并唤醒键盘";
                _keyboardSettingsBaseline = null;
                _keyboardSettingsStale = true;
                _keyboardControlMessage = "读取超时 · 本机设备尚无有效配置基线";
                SetFooterMessage("配置读取超时");
            }
            catch (Exception error)
            {
                _settingsObservationMessage = "读取失败 · " + error.GetType().Name;
                _keyboardSettingsBaseline = null;
                _keyboardSettingsStale = true;
                _keyboardControlMessage = "读取失败 · " + error.GetType().Name;
                SetFooterMessage("键盘参数读取失败");
            }
            finally
            {
                SetBusy(false);
                UpdateSelectedDevice();
            }
        }

        private void PopulateKeyboardSettings(F87ProWirelessConfiguration configuration)
        {
            _keyboardEffect.SelectedIndex = -1;
            for (int index = 0; index < _keyboardEffect.Items.Count; index++)
            {
                ComboBoxItem item = _keyboardEffect.Items[index] as ComboBoxItem;
                if (item != null && (int)item.Tag == configuration.EffectId)
                {
                    _keyboardEffect.SelectedIndex = index;
                    break;
                }
            }

            _keyboardBrightness.SelectedIndex = configuration.Brightness.HasValue
                ? configuration.Brightness.Value
                : -1;
            _keyboardSpeed.SelectedIndex = configuration.Speed.HasValue
                ? configuration.Speed.Value
                : -1;
            _keyboardColorMode.SelectedIndex = configuration.IsSpectrumMode.HasValue
                ? configuration.IsSpectrumMode.Value ? 0 : 1
                : -1;
            _keyboardSleep.SelectedValue = configuration.SleepMinutes;
            _keyboardDebounce.SelectedIndex =
                configuration.DebounceMilliseconds.HasValue &&
                configuration.DebounceMilliseconds.Value >= 1 &&
                configuration.DebounceMilliseconds.Value <= 5
                    ? configuration.DebounceMilliseconds.Value - 1
                    : -1;
        }

        private async System.Threading.Tasks.Task ApplyKeyboardEffectAsync()
        {
            List<HidEndpoint> candidates = GetKeyboardCandidates();
            ComboBoxItem effectItem = _keyboardEffect.SelectedItem as ComboBoxItem;
            int selectedEffect = effectItem == null ? -1 : (int)effectItem.Tag;
            if (effectItem == null ||
                !F87ProWirelessControlCodec.IsSupportedEffect(selectedEffect) ||
                (selectedEffect != 0 &&
                    (_keyboardBrightness.SelectedIndex < 0 ||
                    _keyboardSpeed.SelectedIndex < 0 ||
                    _keyboardColorMode.SelectedIndex < 0)) ||
                candidates.Count != 1)
            {
                return;
            }

            int effectId = (int)effectItem.Tag;
            F87RgbColor color = null;
            bool spectrumMode = effectId == 0 || _keyboardColorMode.SelectedIndex == 0;
            if (!spectrumMode && (!_keyboardColorExplicitlySet || !TryReadKeyboardColor(out color)))
            {
                _keyboardControlMessage = "颜色格式无效，请输入 #RRGGBB";
                UpdateSelectedDevice();
                return;
            }

            int brightness = _keyboardBrightness.SelectedIndex < 0
                ? 0
                : _keyboardBrightness.SelectedIndex;
            int speed = _keyboardSpeed.SelectedIndex < 0
                ? 0
                : _keyboardSpeed.SelectedIndex;
            F87ProWirelessConfiguration baseline = _keyboardSettingsBaseline;
            HidEndpoint endpoint = candidates[0];
            await ApplyKeyboardTransactionAsync(
                "将备份并核对 2.4G 配置后修改灯效参数。无线效果还需真机验证。继续？",
                delegate
                {
                    return _keyboardControl.ApplyEffectAsync(
                        endpoint,
                        baseline,
                        effectId,
                        brightness,
                        speed,
                        spectrumMode,
                        color,
                        TimeSpan.FromSeconds(20),
                        CancellationToken.None);
                },
                "候选灯效参数已应用");
        }

        private System.Threading.Tasks.Task ApplyKeyboardAllKeysColorAsync()
        {
            List<HidEndpoint> candidates = GetKeyboardCandidates();
            if (candidates.Count != 1)
            {
                return System.Threading.Tasks.Task.FromResult(0);
            }

            _keyboardControlMessage = "无线模式不可读回颜色数据，已禁止盲写；请连接 USB 有线接口进行全键单色或逐键配色。";
            UpdateSelectedDevice();
            return System.Threading.Tasks.Task.FromResult(0);
        }

        private async System.Threading.Tasks.Task WiredToolsAsync(bool recovery)
        {
            if (_busy) return;
            string root = Path.Combine(Environment.GetFolderPath(
                Environment.SpecialFolder.LocalApplicationData), "PulseDrive");
            string backups = Path.Combine(root, "backups");
            SetBusy(true);
            try
            {
                List<HidEndpoint> candidates = GetWiredKeyboardFeatureCandidates();
                if (recovery && _scanError == null)
                {
                    candidates.AddRange(GetKeyboardCandidates());
                    List<HidEndpoint> pending = candidates.Where(e => File.Exists(DeviceWriteRecovery.GetPath(e))).ToList();
                    if (pending.Count > 1) throw new InvalidOperationException("多台设备需要恢复，请单独连接目标设备。");
                    if (pending.Count == 1) candidates = pending;
                    else candidates = GetWiredKeyboardFeatureCandidates();
                }
                if (_scanError != null || candidates.Count != 1)
                    throw new InvalidOperationException(recovery ? "请连接待恢复的键盘并刷新。" : "需要唯一的 F87 Pro 有线接口，请检查连接后刷新。");
                HidEndpoint endpoint = candidates[0];
                F87RecoveryService service = new F87RecoveryService(_transport, Path.Combine(root, "candidates"), backups);
                F87RecoveryKind kind = service.Inspect(endpoint);
                if (kind != F87RecoveryKind.None)
                {
                    string label = kind == F87RecoveryKind.Board ? "键盘完整配置" :
                        kind == F87RecoveryKind.Keys ? "KEY / FN1" :
                        kind == F87RecoveryKind.Wireless ? "无线设置" :
                        kind == F87RecoveryKind.Lighting ? "灯效与设置" :
                        kind == F87RecoveryKind.Palette ? "调色板" : "逐键颜色";
                    if (MessageBox.Show(this, "检测到中断的" + label + "事务。恢复原始备份并逐字节核对？",
                        "F87 Pro 恢复", MessageBoxButton.YesNo, MessageBoxImage.Warning,
                        MessageBoxResult.No) != MessageBoxResult.Yes) return;
                    await service.RecoverAsync(endpoint, kind, TimeSpan.FromSeconds(35), CancellationToken.None);
                    SetFooterMessage(label + "恢复完成，回读一致");
                    return;
                }
                F87BoardService board = BoardService();
                TimeSpan limit = TimeSpan.FromSeconds(35);
                F87Board target = null;
                const string filter = "F87 板载配置 (*.pdf87raw)|*.pdf87raw";
                if (recovery)
                {
                    MessageBoxResult action = MessageBox.Show(this, "是：保存当前配置\n否：从已有备份恢复",
                        "F87 Pro 备份与恢复", MessageBoxButton.YesNoCancel, MessageBoxImage.Question);
                    if (action == MessageBoxResult.Cancel) return;
                    if (action == MessageBoxResult.Yes)
                    {
                        SaveFileDialog save = new SaveFileDialog { Filter = filter, DefaultExt = ".pdf87raw",
                            FileName = "F87-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") };
                        if (save.ShowDialog(this) != true) return;
                        if (File.Exists(save.FileName)) throw new IOException("请使用新文件名，已有备份不会被覆盖。");
                        (await board.ReadAsync(endpoint, limit, CancellationToken.None)).Save(save.FileName);
                        SetFooterMessage("已保存并校验 " + save.FileName);
                        return;
                    }
                    OpenFileDialog open = new OpenFileDialog { Filter = filter };
                    if (open.ShowDialog(this) != true) return;
                    target = F87Board.Load(open.FileName);
                }
                F87Board baseline = await board.ReadAsync(endpoint, limit, CancellationToken.None);
                if (!recovery)
                {
                    F87WiredSettingsWindow editor = new F87WiredSettingsWindow(baseline.Led, baseline.Palette) { Owner = this };
                    if (editor.ShowDialog() != true) return;
                    target = baseline.WithLed(editor.Result).WithPalette(editor.Palette);
                }
                else if (MessageBox.Show(this, "恢复以下配置并保留当前备份？\n" +
                    String.Join("、", baseline.Changes(target)), "核对恢复内容", MessageBoxButton.YesNo,
                    MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
                string path = await board.ApplyAsync(endpoint, baseline, target, limit, CancellationToken.None);
                SetFooterMessage(path == null ? "配置没有变化" : "键盘完整回读一致，备份 " + path);
            }
            catch (Exception error)
            {
                MessageBox.Show(this, error.Message, "F87 Pro", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            finally { SetBusy(false); UpdateSelectedDevice(); }
        }

        private async System.Threading.Tasks.Task EditWiredColorsAsync(bool uniform = false)
        {
            List<HidEndpoint> endpoints = GetWiredKeyboardFeatureCandidates();
            if (_busy || endpoints.Count != 1) return;
            HidEndpoint endpoint = endpoints[0];
            SetBusy(true);
            try
            {
                F87BoardService board = BoardService();
                F87Board state = await board.ReadAsync(endpoint, TimeSpan.FromSeconds(35), CancellationToken.None);
                byte[] baseline = state.Colors;
                F87ProPerKeyLightingWindow editor =
                    new F87ProPerKeyLightingWindow(new F87RgbColor(0, 0, 0)) { Owner = this };
                IDictionary<int, F87RgbColor> colors;
                if (uniform)
                {
                    F87RgbColor chosen;
                    if (!TryReadKeyboardColor(out chosen)) throw new InvalidDataException("请输入 #RRGGBB 格式的单色值。");
                    colors = F87ProKeyboardLayout.Official.Keys.ToDictionary(k => k.LedIndex, k => chosen);
                }
                else
                {
                    editor.LoadDeviceColors(baseline);
                    if (editor.ShowDialog() != true) return;
                    colors = editor.Colors;
                }
                if (MessageBox.Show(this,
                    "将备份完整配置、应用逐键颜色并切换到自定义灯效。" +
                    "失败时自动恢复；恢复未确认会禁止继续写入。实际灯光效果尚待集中验收。继续？",
                    "F87 Pro 有线逐键颜色", MessageBoxButton.YesNo,
                    MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
                string backup = await board.ApplyAsync(endpoint, state, state.WithColors(colors, true),
                    TimeSpan.FromSeconds(35), CancellationToken.None);
                SetFooterMessage(backup == null ? "逐键颜色没有变化" :
                    "逐键颜色回读一致；实际效果待验收。备份：" + backup);
            }
            catch (Exception error)
            {
                MessageBox.Show(this, error.Message, "有线逐键颜色",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            finally
            {
                SetBusy(false);
                UpdateSelectedDevice();
            }
        }

        private System.Threading.Tasks.Task ApplyKeyboardPerKeyColorsAsync()
        {
            List<HidEndpoint> candidates = GetKeyboardCandidates();
            if (candidates.Count != 1 ||
                _keyboardSettingsBaseline == null ||
                _keyboardSettingsStale)
            {
                return System.Threading.Tasks.Task.FromResult(0);
            }

            _keyboardControlMessage = "无线模式不可读回颜色数据，已禁止盲写；请连接 USB 有线接口进行逐键配色。";
            UpdateSelectedDevice();
            return System.Threading.Tasks.Task.FromResult(0);
        }

        private async System.Threading.Tasks.Task ApplyKeyboardSleepAsync()
        {
            List<HidEndpoint> candidates = GetKeyboardCandidates();
            if (candidates.Count != 1 || _keyboardSleep.SelectedIndex < 0)
            {
                return;
            }

            decimal minutes = (decimal)_keyboardSleep.SelectedValue;
            HidEndpoint endpoint = candidates[0];
            F87ProWirelessConfiguration baseline = _keyboardSettingsBaseline;
            await ApplyKeyboardTransactionAsync(
                "该操作将修改键盘无线休眠时间。写入协议来自社区逆向，尚未在本机真机验证。继续？",
                delegate
                {
                    return _keyboardControl.ApplySleepAsync(
                        endpoint,
                        baseline,
                        minutes,
                        TimeSpan.FromSeconds(12),
                        CancellationToken.None);
                },
                "候选休眠时间已应用");
        }

        private async System.Threading.Tasks.Task ApplyKeyboardDebounceAsync()
        {
            List<HidEndpoint> candidates = GetKeyboardCandidates();
            if (candidates.Count != 1 || _keyboardDebounce.SelectedIndex < 0)
            {
                return;
            }

            int milliseconds = _keyboardDebounce.SelectedIndex + 1;
            HidEndpoint endpoint = candidates[0];
            F87ProWirelessConfiguration baseline = _keyboardSettingsBaseline;
            await ApplyKeyboardTransactionAsync(
                "该操作将修改键盘按键防抖。写入协议来自社区逆向，尚未在本机真机验证。继续？",
                delegate
                {
                    return _keyboardControl.ApplyDebounceAsync(
                        endpoint,
                        baseline,
                        milliseconds,
                        TimeSpan.FromSeconds(12),
                        CancellationToken.None);
                },
                "候选防抖参数已应用");
        }

        private async System.Threading.Tasks.Task<bool> ApplyKeyboardTransactionAsync(
            string confirmationMessage,
            Func<System.Threading.Tasks.Task<F87WirelessApplyResult>> operation,
            string successMessage)
        {
            if (_busy ||
                _scanError != null ||
                _keyboardSettingsBaseline == null ||
                _keyboardSettingsStale ||
                GetKeyboardCandidates().Count != 1)
            {
                return false;
            }

            MessageBoxResult confirmation = MessageBox.Show(
                this,
                confirmationMessage,
                "确认修改键盘参数",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning);
            if (confirmation != MessageBoxResult.Yes)
            {
                return false;
            }

            SetFooterMessage("正在写入候选键盘参数");
            SetBusy(true);
            bool succeeded = false;
            try
            {
                F87WirelessApplyResult result = await operation();
                _keyboardSettingsBaseline = result.Configuration;
                _keyboardSettingsStale = false;
                PopulateKeyboardSettings(result.Configuration);
                bool writeOnlyColor = result.PaletteWritten || result.KeyColorsWritten;
                _keyboardControlMessage = successMessage + " · " +
                    (writeOnlyColor
                        ? "可读参数已校验；颜色仅确认发送，无法读回"
                        : "可读参数已读回校验") +
                    (result.Changed
                        ? " · 备份：" + result.BackupPath
                        : " · 与当前可读值一致，未写入设备或创建备份");
                SetFooterMessage(!result.Changed
                    ? "当前可读参数已一致，未写入设备"
                    : writeOnlyColor
                        ? "可读参数已校验，颜色数据无法读回"
                        : "候选键盘参数已读回校验");
                succeeded = true;
            }
            catch (F87WirelessApplyException error)
            {
                _keyboardSettingsBaseline = null;
                _keyboardSettingsStale = true;
                _keyboardControlMessage = error.WriteOnlyDataMayHaveChanged
                    ? "写入失败 · 颜色数据可能已部分改变且不可读回 · 备份：" + error.BackupPath
                    : error.RollbackComplete
                        ? "写入失败 · 可读配置已回滚 · 备份：" + error.BackupPath
                        : "写入失败 · 配置可能部分生效 · 备份：" + error.BackupPath;
                SetFooterMessage(error.RollbackComplete
                    ? "写入失败，可读配置已尝试回滚"
                    : "写入失败，设备状态需重新读取");
            }
            catch (Exception error)
            {
                _keyboardSettingsBaseline = null;
                _keyboardSettingsStale = true;
                _keyboardControlMessage = "写入失败 · " + error.GetType().Name +
                    " · 请重新读取设备参数";
                SetFooterMessage("键盘参数应用失败");
            }
            finally
            {
                SetBusy(false);
                UpdateSelectedDevice();
            }
            return succeeded;
        }

        private bool TryReadKeyboardColor(out F87RgbColor color)
        {
            return TryParseKeyboardColor(_keyboardColor.Text, out color);
        }

        private static bool TryParseKeyboardColor(string text, out F87RgbColor color)
        {
            color = null;
            string value = text == null ? String.Empty : text.Trim();
            if (value.StartsWith("#", StringComparison.Ordinal))
            {
                value = value.Substring(1);
            }
            if (value.Length != 6)
            {
                return false;
            }

            int packed;
            if (!Int32.TryParse(
                value,
                NumberStyles.HexNumber,
                CultureInfo.InvariantCulture,
                out packed))
            {
                return false;
            }

            color = new F87RgbColor(
                (byte)((packed >> 16) & 0xFF),
                (byte)((packed >> 8) & 0xFF),
                (byte)(packed & 0xFF));
            return true;
        }

        private void SaveCurrentKeyboardProfile()
        {
            F87ProWirelessConfiguration baseline = _keyboardSettingsBaseline;
            List<HidEndpoint> candidates = GetKeyboardCandidates();
            if (_busy || baseline == null || _keyboardSettingsStale ||
                _scanError != null ||
                candidates.Count != 1 ||
                !baseline.IsStandardLightingMode ||
                !String.Equals(
                    _settingsObservationPath,
                    candidates[0].DevicePath,
                    StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            F87ProfileSettings settings;
            if (!TryBuildKeyboardProfileSettings(out settings))
            {
                SetKeyboardProfileMessage("当前参数含未知值，不能保存为配置档", true);
                return;
            }

            string suggestedName = "配置档 " + DateTime.Now.ToString("yyyy-MM-dd HHmm");
            string name = PromptText(this, "保存键盘配置档", suggestedName);
            if (name == null)
            {
                return;
            }

            try
            {
                F87ProfileLibraryEntry entry = _keyboardProfiles.Create(new F87Profile(name, settings));
                RefreshKeyboardProfiles(entry.Path);
                SetKeyboardProfileMessage("已保存到本机", false);
            }
            catch (Exception error)
            {
                SetKeyboardProfileMessage("保存失败 · " + error.Message, true);
            }
        }

        private async System.Threading.Tasks.Task ApplySelectedKeyboardProfileAsync()
        {
            F87ProfileLibraryEntry entry = SelectedKeyboardProfile();
            List<HidEndpoint> candidates = GetKeyboardCandidates();
            if (_busy || entry == null || _keyboardSettingsBaseline == null ||
                _keyboardSettingsStale || candidates.Count != 1 ||
                _scanError != null ||
                !String.Equals(_settingsObservationPath, candidates[0].DevicePath,
                    StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            F87Profile profile = entry.Profile;
            if (profile.Settings.EffectId != 0 && !profile.Settings.SpectrumMode)
            {
                SetKeyboardProfileMessage("该档案含单色设置，请通过 USB 有线灯效和调色板应用。", true);
                return;
            }
            bool applied = await ApplyKeyboardTransactionAsync(
                "将把配置档中的已知参数写入唯一匹配的 F87 Pro 2.4G 接收器。\n\n" +
                "将先核对并备份无线配置，应用后回读。继续？",
                delegate
                {
                    return _keyboardControl.ApplyProfileAsync(
                        candidates[0],
                        _keyboardSettingsBaseline,
                        profile.Settings,
                        TimeSpan.FromSeconds(35),
                        CancellationToken.None);
                },
                "配置档参数已应用");

            if (!applied)
            {
                return;
            }
            if (!_keyboardSettingsStale && _keyboardSettingsBaseline != null &&
                profile.Settings.Color != null)
            {
                _keyboardColor.Text = String.Format(
                    CultureInfo.InvariantCulture,
                    "#{0:X2}{1:X2}{2:X2}",
                    profile.Settings.Color.Red,
                    profile.Settings.Color.Green,
                    profile.Settings.Color.Blue);
                _keyboardColorExplicitlySet = true;
            }
            SetKeyboardProfileMessage("已处理配置档：" + profile.Name, false);
        }

        private void ImportKeyboardProfile()
        {
            OpenFileDialog dialog = new OpenFileDialog
            {
                Title = "导入 PulseDrive 键盘配置档",
                Filter = "PulseDrive 配置档 (*.pdprofile)|*.pdprofile|JSON 文件 (*.json)|*.json",
                CheckFileExists = true,
                Multiselect = false
            };
            if (dialog.ShowDialog(this) != true)
            {
                return;
            }
            try
            {
                F87ProfileLibraryEntry entry = _keyboardProfiles.Import(dialog.FileName);
                RefreshKeyboardProfiles(entry.Path);
                SetKeyboardProfileMessage("已导入到本机", false);
            }
            catch (Exception error)
            {
                SetKeyboardProfileMessage("导入失败 · " + error.Message, true);
            }
        }

        private void ExportSelectedKeyboardProfile()
        {
            F87ProfileLibraryEntry entry = SelectedKeyboardProfile();
            if (entry == null)
            {
                return;
            }
            SaveFileDialog dialog = new SaveFileDialog
            {
                Title = "导出 PulseDrive 键盘配置档",
                Filter = "PulseDrive 配置档 (*.pdprofile)|*.pdprofile",
                DefaultExt = ".pdprofile",
                AddExtension = true,
                FileName = SanitizeFileName(entry.Profile.Name) + ".pdprofile",
                OverwritePrompt = true
            };
            if (dialog.ShowDialog(this) != true)
            {
                return;
            }
            try
            {
                _keyboardProfiles.Export(entry.Path, dialog.FileName);
                SetKeyboardProfileMessage("已导出所选配置档", false);
            }
            catch (Exception error)
            {
                SetKeyboardProfileMessage("导出失败 · " + error.Message, true);
            }
        }

        private void CopySelectedKeyboardProfile()
        {
            F87ProfileLibraryEntry entry = SelectedKeyboardProfile();
            if (entry == null)
            {
                return;
            }
            string name = PromptText(this, "复制键盘配置档", entry.Profile.Name + " 副本");
            if (name == null)
            {
                return;
            }
            try
            {
                F87ProfileLibraryEntry copy = _keyboardProfiles.Copy(entry.Path, name);
                RefreshKeyboardProfiles(copy.Path);
                SetKeyboardProfileMessage("已复制配置档", false);
            }
            catch (Exception error)
            {
                SetKeyboardProfileMessage("复制失败 · " + error.Message, true);
            }
        }

        private void RenameSelectedKeyboardProfile()
        {
            F87ProfileLibraryEntry entry = SelectedKeyboardProfile();
            if (entry == null)
            {
                return;
            }
            string name = PromptText(this, "重命名键盘配置档", entry.Profile.Name);
            if (name == null)
            {
                return;
            }
            try
            {
                F87ProfileLibraryEntry renamed = _keyboardProfiles.Rename(entry.Path, name);
                RefreshKeyboardProfiles(renamed.Path);
                SetKeyboardProfileMessage("已重命名配置档", false);
            }
            catch (Exception error)
            {
                SetKeyboardProfileMessage("重命名失败 · " + error.Message, true);
            }
        }

        private void DeleteSelectedKeyboardProfile()
        {
            F87ProfileLibraryEntry entry = SelectedKeyboardProfileEntry();
            if (entry == null)
            {
                return;
            }
            string name = entry.IsValid
                ? entry.Profile.Name
                : Path.GetFileName(entry.Path);
            string warning = entry.IsValid
                ? "删除本机配置档“" + name + "”？这不会修改设备。"
                : "配置档无法读取。删除本机文件“" + name + "”？这不会修改设备。";
            if (MessageBox.Show(
                this,
                warning,
                "删除配置档",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning) != MessageBoxResult.Yes)
            {
                return;
            }
            try
            {
                _keyboardProfiles.Delete(entry.Path);
                RefreshKeyboardProfiles(null);
                SetKeyboardProfileMessage("已删除本机配置档", false);
            }
            catch (Exception error)
            {
                SetKeyboardProfileMessage("删除失败 · " + error.Message, true);
            }
        }

        private bool TryBuildKeyboardProfileSettings(out F87ProfileSettings settings)
        {
            settings = null;
            ComboBoxItem effectItem = _keyboardEffect.SelectedItem as ComboBoxItem;
            if (effectItem == null ||
                _keyboardSleep.SelectedIndex < 0 ||
                _keyboardDebounce.SelectedIndex < 0)
            {
                return false;
            }

            int effectId = (int)effectItem.Tag;
            if (!F87ProWirelessControlCodec.IsSupportedEffect(effectId))
            {
                return false;
            }

            int brightness = effectId == 0
                ? 0
                : _keyboardBrightness.SelectedIndex;
            int speed = effectId == 0
                ? 0
                : _keyboardSpeed.SelectedIndex;
            if (effectId != 0 &&
                (brightness < 0 ||
                speed < 0 ||
                _keyboardColorMode.SelectedIndex < 0))
            {
                return false;
            }

            bool spectrumMode = effectId == 0 || _keyboardColorMode.SelectedIndex == 0;
            F87RgbColor color = null;
            if (effectId != 0 && !spectrumMode &&
                (!_keyboardColorExplicitlySet || !TryReadKeyboardColor(out color)))
            {
                return false;
            }

            settings = new F87ProfileSettings(
                effectId,
                brightness,
                speed,
                spectrumMode,
                (decimal)_keyboardSleep.SelectedValue,
                _keyboardDebounce.SelectedIndex + 1,
                color);
            return true;
        }

        private bool HasValidKeyboardColor()
        {
            F87RgbColor color;
            return TryReadKeyboardColor(out color);
        }

        private int SelectedKeyboardEffectId()
        {
            ComboBoxItem effectItem = _keyboardEffect.SelectedItem as ComboBoxItem;
            return effectItem == null ? -1 : (int)effectItem.Tag;
        }

        private F87ProfileLibraryEntry SelectedKeyboardProfile()
        {
            F87ProfileLibraryEntry entry = SelectedKeyboardProfileEntry();
            return entry != null && entry.IsValid ? entry : null;
        }

        private F87ProfileLibraryEntry SelectedKeyboardProfileEntry()
        {
            ComboBoxItem item = _keyboardProfile.SelectedItem as ComboBoxItem;
            return item == null ? null : item.Tag as F87ProfileLibraryEntry;
        }

        private void RefreshKeyboardProfiles(string selectedPath)
        {
            if (_keyboardProfile == null)
            {
                return;
            }
            try
            {
                IList<F87ProfileLibraryEntry> entries = _keyboardProfiles.List();
                int validCount = entries.Count(entry => entry.IsValid);
                int firstValidIndex = -1;
                int selectedIndex = -1;
                _updatingKeyboardProfiles = true;
                _keyboardProfile.Items.Clear();
                for (int index = 0; index < entries.Count; index++)
                {
                    F87ProfileLibraryEntry entry = entries[index];
                    ComboBoxItem item = new ComboBoxItem
                    {
                        Content = entry.IsValid
                            ? entry.Profile.Name
                            : "[损坏] " + Path.GetFileName(entry.Path),
                        ToolTip = entry.IsValid ? null : entry.LoadError,
                        Tag = entry
                    };
                    _keyboardProfile.Items.Add(item);
                    if (entry.IsValid && firstValidIndex < 0)
                    {
                        firstValidIndex = index;
                    }
                    if (selectedPath != null &&
                        String.Equals(entry.Path, selectedPath, StringComparison.OrdinalIgnoreCase))
                    {
                        selectedIndex = index;
                    }
                }
                if (selectedIndex < 0)
                {
                    selectedIndex = firstValidIndex >= 0
                        ? firstValidIndex
                        : entries.Count > 0 ? 0 : -1;
                }
                _keyboardProfile.SelectedIndex = selectedIndex;
                IList<F87ProfileLibraryIssue> issues = _keyboardProfiles.LastLoadIssues;
                if (issues.Count == 0)
                {
                    _keyboardProfileStatus.Text = validCount == 0
                        ? "尚无配置档"
                        : String.Format("本机配置档：{0}", validCount);
                    _keyboardProfileStatus.ToolTip = null;
                    _keyboardProfileStatus.Foreground = DriverTheme.Text;
                }
                else
                {
                    _keyboardProfileStatus.Text = String.Format(
                        "本机可用配置档：{0} · 无法读取：{1}",
                        validCount,
                        issues.Count);
                    _keyboardProfileStatus.ToolTip = FormatProfileIssues(issues);
                    _keyboardProfileStatus.Foreground = WarningBrush;
                }
            }
            catch (Exception error)
            {
                _updatingKeyboardProfiles = true;
                _keyboardProfile.Items.Clear();
                _keyboardProfileStatus.Text = "读取配置档失败 · " + error.Message;
                _keyboardProfileStatus.ToolTip = null;
                _keyboardProfileStatus.Foreground = WarningBrush;
            }
            finally
            {
                _updatingKeyboardProfiles = false;
            }
            UpdateSelectedDevice();
        }

        private void SetKeyboardProfileMessage(string message, bool warning)
        {
            IList<F87ProfileLibraryIssue> issues = _keyboardProfiles.LastLoadIssues;
            if (issues.Count > 0)
            {
                _keyboardProfileStatus.Text = String.Format(
                    "{0} · 仍有无法读取档案：{1}",
                    message,
                    issues.Count);
                _keyboardProfileStatus.ToolTip = FormatProfileIssues(issues);
                _keyboardProfileStatus.Foreground = WarningBrush;
            }
            else
            {
                _keyboardProfileStatus.Text = message;
                _keyboardProfileStatus.ToolTip = null;
                _keyboardProfileStatus.Foreground = warning ? WarningBrush : DriverTheme.Accent;
            }
        }

        private static string FormatProfileIssues(IList<F87ProfileLibraryIssue> issues)
        {
            return String.Join(
                Environment.NewLine,
                issues.Select(issue =>
                    issue.Path + Environment.NewLine + issue.Message).ToArray());
        }

        private static string SanitizeFileName(string name)
        {
            char[] invalid = Path.GetInvalidFileNameChars();
            char[] result = name.ToCharArray();
            for (int index = 0; index < result.Length; index++)
            {
                if (Array.IndexOf(invalid, result[index]) >= 0)
                {
                    result[index] = '_';
                }
            }
            return new string(result);
        }

        private static string PromptText(Window owner, string title, string initialValue)
        {
            Window prompt = new Window
            {
                Title = title,
                Owner = owner,
                Width = 360,
                Height = 142,
                ResizeMode = ResizeMode.NoResize,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                ShowInTaskbar = false
            };
            DriverTheme.Apply(prompt);
            Grid layout = new Grid { Margin = new Thickness(16) };
            layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            layout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            TextBox input = new TextBox
            {
                Text = initialValue ?? String.Empty,
                Height = 30,
                VerticalContentAlignment = VerticalAlignment.Center,
                MaxLength = F87Profile.MaximumNameLength
            };
            Grid.SetRow(input, 0);
            layout.Children.Add(input);
            StackPanel buttons = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right
            };
            Button accept = CreateProfileButton(
                "确定", DriverTheme.PrimaryButtonSurface, DriverTheme.OnAccent);
            ApplyButtonTemplate(accept);
            accept.IsDefault = true;
            accept.Click += delegate { prompt.DialogResult = true; };
            Button cancel = CreateProfileButton("取消", DriverTheme.Surface, DriverTheme.Text);
            ApplyButtonTemplate(cancel);
            cancel.Margin = new Thickness(8, 0, 0, 0);
            cancel.IsCancel = true;
            buttons.Children.Add(accept);
            buttons.Children.Add(cancel);
            Grid.SetRow(buttons, 2);
            layout.Children.Add(buttons);
            prompt.Content = layout;
            prompt.Loaded += delegate
            {
                DriverTheme.EnterDialog(prompt);
                input.Focus();
                input.SelectAll();
            };
            return prompt.ShowDialog() == true ? input.Text : null;
        }

        private async System.Threading.Tasks.Task ReadMouseMacrosAsync(
            CancellationToken cancellationToken)
        {
            List<HidEndpoint> candidates = GetMouseCandidates();
            HidEndpoint endpoint = candidates.Count == 1 ? candidates[0] : null;
            HidEndpoint currentEndpoint = GetCurrentMouseEditorEndpoint();
            if (_busy ||
                _scanError != null ||
                endpoint == null ||
                endpoint.ProductId != 0xF58F ||
                !_mouseEditor.HasSupportedLoadedDeviceState ||
                currentEndpoint == null ||
                !String.Equals(endpoint.DevicePath, currentEndpoint.DevicePath,
                    StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException(
                    "请先载入唯一匹配的 R1 SE / R1 SE+ 有线接口，再读取设备宏快照。");
            }

            MessageBoxResult confirmation = MessageBox.Show(
                this,
                "读取会查看当前鼠标七个宏槽中的原始动作数据，可能包含个人按键配置。默认只在内存中显示；查看器提供需再次确认的本机只读快照导出，不支持导入、执行或写回设备。该读取路径尚未在目标鼠标真机验证。继续读取？",
                "确认只读宏槽",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning);
            if (confirmation != MessageBoxResult.Yes)
            {
                throw new OperationCanceledException(cancellationToken);
            }

            cancellationToken.ThrowIfCancellationRequested();
            SetFooterMessage("正在读取 ATK 宏槽候选数据");
            SetBusy(true);
            try
            {
                DragonflyR1SeMouseMacroObservation observation =
                    await _mouseMacroReader.ReadObservationAsync(
                    endpoint,
                    TimeSpan.FromSeconds(60),
                    cancellationToken);
                cancellationToken.ThrowIfCancellationRequested();
                AtkMouseMacroWindow window = new AtkMouseMacroWindow(
                    observation,
                    endpoint,
                    DateTimeOffset.UtcNow)
                {
                    Owner = this
                };
                window.ShowDialog();
                SetFooterMessage("宏槽读取完成 · 原始数据未保存");
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception error)
            {
                SetFooterMessage("宏槽读取失败（候选）· " + error.GetType().Name);
                MessageBox.Show(
                    this,
                    "宏槽读取失败：" + error.GetType().Name +
                    "。没有自动重试，也没有写入设备。",
                    "ATK 宏槽读取",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
                throw;
            }
            finally
            {
                SetBusy(false);
                UpdateSelectedDevice();
            }
        }

        private void OpenMouseRecovery()
        {
            if (_busy) return;
            List<HidEndpoint> candidates = GetMouseCandidates();
            HidEndpoint endpoint = _scanError == null && candidates.Count == 1
                ? candidates[0]
                : null;
            DragonflyR1SeConfigurationService service = new DragonflyR1SeConfigurationService(
                _transport,
                Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "PulseDrive",
                    "backups"));
            SetBusy(true);
            try
            {
                new AtkMouseRecoveryWindow(service, endpoint) { Owner = this }.ShowDialog();
            }
            finally
            {
                SetBusy(false);
                UpdateSelectedDevice();
            }
        }

        private void ShowBattery(BatteryObservation observation)
        {
            if (observation.Freshness == BatteryFreshness.Fresh)
            {
                _batteryValue.Text = observation.Percent.Value + "%";
                _batteryValue.Visibility = Visibility.Visible;
                _batteryValue.Foreground = TextBrush;
                _batteryStatus.Text = observation.IsCharging == true
                    ? "充电中 · "
                    : observation.IsCharging == false ? "电池供电 · " : "";
                _batteryStatus.Text += observation.ObservedAtUtc
                    .ToLocalTime()
                    .ToString("HH:mm:ss");
                _batteryStatus.Foreground = observation.IsCharging == true ? AccentBrush : MutedBrush;
            }
            else if (observation.Freshness == BatteryFreshness.Stale)
            {
                _batteryValue.Text = observation.Percent.HasValue
                    ? observation.Percent.Value + "%"
                    : String.Empty;
                _batteryValue.Visibility = observation.Percent.HasValue
                    ? Visibility.Visible
                    : Visibility.Collapsed;
                _batteryValue.Foreground = MutedBrush;
                _batteryStatus.Text = "已过期 · 上次读取 " +
                    observation.ObservedAtUtc.ToLocalTime().ToString("HH:mm:ss");
                _batteryStatus.Foreground = WarningBrush;
            }
            else
            {
                _batteryValue.Text = String.Empty;
                _batteryValue.Visibility = Visibility.Collapsed;
                bool timedOut = observation.Detail.IndexOf(
                    "timed out",
                    StringComparison.OrdinalIgnoreCase) >= 0;
                if (!timedOut)
                {
                    _batteryStatus.Text = "电量未知";
                }
                else if (observation.Device == DeviceFamily.DragonflyR1Se)
                {
                    _batteryStatus.Text = "可能休眠，移动鼠标后刷新";
                }
                else if (observation.Device == DeviceFamily.AulaF87Pro)
                {
                    _batteryStatus.Text = GetWiredKeyboardFeatureCandidates().Count == 1
                        ? "USB 有线模式不报电量，请切到 2.4G 唤醒后刷新"
                        : "可能休眠，按键唤醒后刷新";
                }
                else
                {
                    _batteryStatus.Text = "查询超时";
                }
                _batteryStatus.Foreground = WarningBrush;
            }
        }

        private void MarkKeyboardObservationStale(string reason)
        {
            if (_keyboardObservation == null ||
                _keyboardObservation.Freshness != BatteryFreshness.Fresh)
            {
                return;
            }

            _keyboardObservation = BatteryObservation.Stale(
                _keyboardObservation.Device,
                _keyboardObservation.Percent.Value,
                _keyboardObservation.IsCharging,
                _keyboardObservation.ObservedAtUtc,
                reason);
        }

        private void MarkMouseObservationStale(string reason)
        {
            if (_mouseObservation == null ||
                _mouseObservation.Freshness != BatteryFreshness.Fresh)
            {
                return;
            }

            _mouseObservation = BatteryObservation.Stale(
                _mouseObservation.Device,
                _mouseObservation.Percent.Value,
                _mouseObservation.IsCharging,
                _mouseObservation.ObservedAtUtc,
                reason);
        }

        private string GetBatteryButtonHelp(int candidateCount)
        {
            if (_busy)
            {
                return "设备操作进行中";
            }
            if (_scanError != null)
            {
                return "扫描失败，请刷新设备后再读取";
            }
            if (candidateCount == 0)
            {
                return "未发现候选接口，请确认接收器已连接并刷新";
            }
            if (candidateCount > 1)
            {
                return "发现多个候选接口，为避免选错设备已禁用读取";
            }
            return "只读取当前设备的电量，不修改设置";
        }

        private string GetSettingsButtonHelp(int candidateCount)
        {
            if (_busy)
            {
                return "设备操作进行中";
            }
            if (_scanError != null)
            {
                return "扫描失败，请刷新设备后再读取";
            }
            if (candidateCount == 0)
            {
                return "未发现候选接口，请确认接收器已连接并刷新";
            }
            if (candidateCount > 1)
            {
                return "发现多个候选接口，为避免选错设备已禁用读取";
            }
            return "读取并校验无线配置帧，建立本次写入前基线";
        }

        private List<HidEndpoint> GetKeyboardCandidates()
        {
            return _endpoints.Where(delegate(HidEndpoint endpoint)
            {
                return F87ProConnectionClassifier.IsWirelessReceiverEndpoint(endpoint);
            }).ToList();
        }

        private List<HidEndpoint> GetWiredKeyboardEvidenceCandidates()
        {
            return _endpoints.Where(delegate(HidEndpoint endpoint)
            {
                return F87ProConnectionClassifier.IsWiredKeyboardEvidenceEndpoint(endpoint);
            }).ToList();
        }

        private List<HidEndpoint> GetWiredKeyboardFeatureCandidates()
        {
            return _endpoints.Where(delegate(HidEndpoint endpoint)
            {
                return F87ProConnectionClassifier.IsWiredKeyboardEvidenceEndpoint(endpoint) &&
                       endpoint.UsagePage == 0xFF00 &&
                       endpoint.Usage == 0x0001 &&
                       endpoint.FeatureReportLength ==
                           F87ProWiredFeatureCodec.FullRequestLength;
            }).ToList();
        }

        private List<HidEndpoint> GetMouseCandidates()
        {
            return SelectPreferredMouseCandidates();
        }

        private List<HidEndpoint> GetMouseBatteryCandidates()
        {
            return SelectPreferredMouseCandidates();
        }

        private List<HidEndpoint> SelectPreferredMouseCandidates()
        {
            List<HidEndpoint> all = _endpoints.Where(delegate(HidEndpoint endpoint)
            {
                return endpoint.VendorId == 0x3554 &&
                       (endpoint.ProductId == 0xF58E || endpoint.ProductId == 0xF58F) &&
                       endpoint.UsagePage == 0xFF02 &&
                       endpoint.Usage == 0x0002 &&
                       endpoint.InputReportLength == 17 &&
                       endpoint.OutputReportLength == 17;
            }).ToList();

            List<HidEndpoint> wired = all.Where(delegate(HidEndpoint endpoint)
            {
                return endpoint.ProductId == 0xF58F;
            }).ToList();
            if (wired.Count == 1)
            {
                return wired;
            }

            List<HidEndpoint> wireless = all.Where(delegate(HidEndpoint endpoint)
            {
                return endpoint.ProductId == 0xF58E;
            }).ToList();
            if (wired.Count == 0 && wireless.Count == 1)
            {
                return wireless;
            }

            return all;
        }

        private static string CandidateStatus(int count)
        {
            if (count == 0)
            {
                return "未发现候选接口";
            }
            return count == 1 ? "已发现候选接口" : "发现多个候选接口";
        }

        private static string GetConnectionDescription(
            bool keyboard,
            IList<HidEndpoint> candidates)
        {
            if (candidates.Count == 0)
            {
                return "未发现候选接口";
            }
            if (candidates.Count > 1)
            {
                return "发现多个候选接口";
            }

            HidEndpoint endpoint = candidates[0];
            if (keyboard)
            {
                return "2.4G 接收器候选";
            }
            if (endpoint.ProductId == 0xF58F)
            {
                return "USB 有线候选";
            }
            return endpoint.ProductId == 0xF58E
                ? "2.4G 接收器候选"
                : "连接方式待确认";
        }

        private static string FormatCandidateEndpoints(IList<HidEndpoint> candidates)
        {
            if (candidates.Count == 0)
            {
                return "—";
            }

            List<string> identities = new List<string>();
            foreach (HidEndpoint endpoint in candidates)
            {
                identities.Add(String.Format(
                    "{0} · {1:X4}:{2:X4} · IN/OUT {3}/{4}",
                    endpoint.DescriptorIdentity,
                    endpoint.VendorId,
                    endpoint.ProductId,
                    endpoint.InputReportLength,
                    endpoint.OutputReportLength));
            }
            return String.Join("  |  ", identities.ToArray());
        }

        private void SetBusy(bool busy)
        {
            _busy = busy;
            _operationProgress.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
            _homeButton.IsEnabled = !busy;
            _homeSettingsButton.IsEnabled = !busy;
            _refreshButton.IsEnabled = !busy;
            _mouseRecoveryButton.IsEnabled = !busy;
            _deviceCard.IsEnabled = !busy;
            _profileCard.IsEnabled = !busy;
            _applicationSettingsButton.IsEnabled = !busy;
            _sectionNavigation.IsEnabled = !busy;
            _aulaMusicNavigation.IsEnabled = !busy;
            _mouseNavigation.IsEnabled = !busy;
            _keyboardNavigation.IsEnabled = !busy;
            if (busy) CloseSidebarPopups();
            UpdateSelectedDevice();
        }

        private string ReadStartupStatus()
        {
            string registeredCommand = _startupRegistration.RegisteredCommand;
            if (String.IsNullOrWhiteSpace(registeredCommand)) return "当前用户未启用";
            string currentExecutable;
            using (Process process = Process.GetCurrentProcess())
            {
                currentExecutable = process.MainModule.FileName;
            }
            return _startupRegistration.IsEnabledFor(currentExecutable)
                ? "启动路径：" + registeredCommand
                : "启动项指向其他路径：" + registeredCommand;
        }

        private void SetStartupEnabled(bool enabled)
        {
            try
            {
                if (enabled)
                {
                    using (Process process = Process.GetCurrentProcess())
                    {
                        _startupRegistration.EnableFor(process.MainModule.FileName);
                    }
                }
                else
                {
                    _startupRegistration.Disable();
                }

                SetFooterMessage(enabled ? "已启用 PulseDrive 开机启动" : "已关闭 PulseDrive 开机启动");
            }
            catch (Exception error)
            {
                SetFooterMessage("开机启动设置失败 · " + error.Message);
                throw;
            }
        }

        private void SetFooterMessage(string message)
        {
            _footerMessage = message ?? String.Empty;
            _footerStatus.Text = _footerMessage;
            _footerStatus.ToolTip = _footerMessage;
            UpdateHome();
        }

        private sealed class DevicePreviewElement : Grid
        {
            private const double OfficialMouseWidth = 390;
            private const double OfficialMouseHeight = 600;
            private const double OfficialMouseStageWidth = 800;
            private const double MouseImageLeft = 205;
            private static readonly Brush ShellBrush = Brush("#C8CBD2");
            private static readonly Brush ShellLightBrush = Brush("#E0E2E7");
            private static readonly Brush KeyBrush = Brush("#F4F5F7");
            private static readonly Brush DetailBrush = Brush("#8B9099");
            private static readonly Brush AccentDetailBrush = DriverTheme.Orange;
            private readonly Canvas _mouseCanvas;
            private readonly Canvas _keyboardCanvas;
            private readonly Viewbox _keyboardArtworkView;
            private readonly Border _keyboardFrame;
            private readonly Dictionary<int, Button> _keyboardKeys = new Dictionary<int, Button>();
            private readonly KeyboardLightingPreview _keyboardLighting;
            private bool _keyboardSelectionEnabled;
            private int _selectedKeyboardKeyNumber = 1;
            private readonly Canvas _mouseArtworkCanvas;
            private readonly MouseArtworkViewport _mouseArtworkView;
            private readonly Image _mouseImage;
            private readonly List<MouseCallout> _mouseHotspots = new List<MouseCallout>();
            private bool _showMouseLabels = true;
            private int _selectedButtonSlot = -1;

            public event Action<int> ButtonSelected;
            public event Action<int> KeyboardKeySelected;

            internal void ConfigureKeyboardLightingPreview(
                int effect, int brightness, int speed, Color? singleColor, bool paused)
            {
                bool wasActive = _keyboardLighting.Active;
                _keyboardLighting.Configure(effect, brightness, speed, singleColor, paused);
                if (wasActive && !_keyboardLighting.Active) RefreshKeyboardKeys();
            }

            public bool KeyboardSelectionEnabled
            {
                get { return _keyboardSelectionEnabled; }
                set
                {
                    if (_keyboardSelectionEnabled == value) return;
                    _keyboardSelectionEnabled = value;
                    RefreshKeyboardKeys();
                }
            }

            public int SelectedKeyboardKeyNumber
            {
                get { return _selectedKeyboardKeyNumber; }
                set
                {
                    if (value < 1 || value > 87) throw new ArgumentOutOfRangeException("value");
                    _selectedKeyboardKeyNumber = value;
                    RefreshKeyboardKeys();
                }
            }

            public int SelectedButtonSlot
            {
                get { return _selectedButtonSlot; }
                set
                {
                    if (value < -1 || value > 5) throw new ArgumentOutOfRangeException("value");
                    _selectedButtonSlot = value;
                    RefreshMouseHotspots();
                }
            }

            public ImageSource MouseImage
            {
                get { return _mouseImage.Source; }
                set
                {
                    _mouseImage.Source = value;
                    _mouseImage.Visibility = value == null ? Visibility.Collapsed : Visibility.Visible;
                    _mouseArtworkView.Visibility = value == null || IsKeyboard
                        ? Visibility.Collapsed
                        : Visibility.Visible;
                    _mouseCanvas.Visibility = value == null && !IsKeyboard
                        ? Visibility.Visible
                        : Visibility.Collapsed;
                }
            }

            public bool ShowMouseLabels
            {
                get { return _showMouseLabels; }
                set
                {
                    _showMouseLabels = value;
                    RefreshMouseHotspots();
                }
            }

            public bool IsKeyboard
            {
                get { return _keyboardCanvas.Visibility == Visibility.Visible; }
                set
                {
                    _keyboardCanvas.Visibility = value ? Visibility.Visible : Visibility.Collapsed;
                    _keyboardArtworkView.Visibility = value ? Visibility.Visible : Visibility.Collapsed;
                    _mouseArtworkView.Visibility = value || _mouseImage.Source == null
                        ? Visibility.Collapsed
                        : Visibility.Visible;
                    _mouseCanvas.Visibility = value || _mouseImage.Source != null
                        ? Visibility.Collapsed
                        : Visibility.Visible;
                    _mouseImage.Visibility = value || _mouseImage.Source == null
                        ? Visibility.Collapsed
                        : Visibility.Visible;
                }
            }

            public void SetMouseActionLabel(int slot, string action)
            {
                if (slot < 0 || slot >= _mouseHotspots.Count)
                    throw new ArgumentOutOfRangeException("slot");
                _mouseHotspots[slot].SetAction(action);
            }

            public DevicePreviewElement()
            {
                Width = Double.NaN;
                Height = Double.NaN;
                _mouseCanvas = new Canvas
                {
                    Width = 390,
                    Height = 600,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                };
                _keyboardCanvas = new Canvas
                {
                    Width = 390,
                    Height = 600,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                    Visibility = Visibility.Collapsed
                };
                BuildMouse();
                BuildKeyboard();
                _keyboardLighting = new KeyboardLightingPreview(_keyboardCanvas);
                Children.Add(_mouseCanvas);
                _keyboardFrame = F87ProKeyboardLayoutWindow.CreateAtkKeyboardFrame(_keyboardCanvas);
                _keyboardArtworkView = new Viewbox
                {
                    Stretch = Stretch.Uniform,
                    StretchDirection = StretchDirection.Both,
                    MaxWidth = 640 * 1.5,
                    MaxHeight = 259 * 1.5,
                    Margin = new Thickness(24, 16, 24, 16),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                    Visibility = Visibility.Collapsed,
                    Child = _keyboardFrame
                };
                SizeChanged += delegate
                {
                    _keyboardArtworkView.Width = Math.Max(0, Math.Min(640 * 1.5, ActualWidth * 0.75));
                };
                Children.Add(_keyboardArtworkView);
                _mouseImage = new Image
                {
                    Width = OfficialMouseWidth,
                    Height = OfficialMouseHeight,
                    Stretch = Stretch.Uniform,
                    Effect = new DropShadowEffect { BlurRadius = 20, ShadowDepth = 6, Opacity = .13 },
                    Visibility = Visibility.Collapsed
                };
                _mouseArtworkCanvas = new Canvas
                {
                    Width = OfficialMouseStageWidth,
                    Height = OfficialMouseHeight,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                };
                Canvas.SetLeft(_mouseImage, MouseImageLeft);
                Canvas.SetTop(_mouseImage, 0);
                _mouseArtworkCanvas.Children.Add(_mouseImage);
                BuildMouseHotspots();
                _mouseArtworkView = new MouseArtworkViewport
                {
                    MaxWidth = OfficialMouseStageWidth,
                    MaxHeight = OfficialMouseHeight,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                    Visibility = Visibility.Collapsed,
                    Child = _mouseArtworkCanvas
                };
                Children.Add(_mouseArtworkView);
                Loaded += delegate { RefreshMouseHotspots(false); };
                Unloaded += delegate { RefreshMouseHotspots(false); };
                RefreshMouseHotspots();
            }

            internal void RefreshAppearance()
            {
                RefreshMouseHotspots(false);
                RefreshKeyboardKeys();
            }

            private sealed class MouseArtworkViewport : Decorator
            {
                private readonly ScaleTransform _scale = new ScaleTransform();
                private double _targetScale = 1;
                private bool _hasScale;

                internal MouseArtworkViewport()
                {
                    ClipToBounds = true;
                    Loaded += delegate { InvalidateArrange(); };
                    Unloaded += delegate
                    {
                        DriverTheme.TransitionDouble(
                            _scale, ScaleTransform.ScaleXProperty, _targetScale, 0, false, false);
                        DriverTheme.TransitionDouble(
                            _scale, ScaleTransform.ScaleYProperty, _targetScale, 0, false, false);
                        _hasScale = false;
                    };
                }

                protected override Size MeasureOverride(Size availableSize)
                {
                    if (Child == null) return new Size();
                    Child.Measure(new Size(OfficialMouseStageWidth, OfficialMouseHeight));
                    double scale = ScaleFor(availableSize);
                    return new Size(OfficialMouseStageWidth * scale, OfficialMouseHeight * scale);
                }

                protected override Size ArrangeOverride(Size arrangeSize)
                {
                    if (Child == null) return arrangeSize;
                    Child.RenderTransform = _scale;
                    Child.RenderTransformOrigin = new Point(0.5, 0.5);
                    // Scale the device, leaders and labels together.
                    Child.Arrange(new Rect(
                        (arrangeSize.Width - OfficialMouseStageWidth) / 2,
                        (arrangeSize.Height - OfficialMouseHeight) / 2,
                        OfficialMouseStageWidth, OfficialMouseHeight));
                    _targetScale = ScaleFor(arrangeSize);
                    bool animate = _hasScale && IsLoaded && IsVisible;
                    DriverTheme.TransitionDouble(
                        _scale, ScaleTransform.ScaleXProperty, _targetScale, 300, animate, false);
                    DriverTheme.TransitionDouble(
                        _scale, ScaleTransform.ScaleYProperty, _targetScale, 300, animate, false);
                    _hasScale = _targetScale > 0;
                    return arrangeSize;
                }

                private static double ScaleFor(Size size)
                {
                    return Math.Max(0, Math.Min(1, Math.Min(
                        size.Width / OfficialMouseStageWidth, size.Height / OfficialMouseHeight)));
                }
            }

            private void BuildMouseHotspots()
            {
                for (int i = 0; i < 6; i++)
                {
                    int slot = i;
                    _mouseHotspots.Add(new MouseCallout(_mouseArtworkCanvas, slot, delegate
                    {
                        SelectedButtonSlot = _selectedButtonSlot == slot ? -1 : slot;
                        if (ButtonSelected != null) ButtonSelected(_selectedButtonSlot);
                    }));
                }
            }

            private void RefreshMouseHotspots(bool animate = true)
            {
                foreach (MouseCallout hotspot in _mouseHotspots)
                    hotspot.Refresh(_selectedButtonSlot, _showMouseLabels, animate);
            }

            private void BuildMouse()
            {
                AddAt(_mouseCanvas, new EllipseShape
                {
                    Width = 192,
                    Height = 26,
                    Fill = Brush("#D9DBE0")
                }, 49, 310);
                AddAt(_mouseCanvas, new PathShape
                {
                    Data = Geometry.Parse(
                        "M 145,20 C 86,20 59,57 56,112 L 51,248 C 49,307 91,338 145,340 " +
                        "C 199,338 241,307 239,248 L 234,112 C 231,57 204,20 145,20 Z"),
                    Fill = ShellBrush,
                    Stroke = Brush("#9DA2AB"),
                    StrokeThickness = 2
                }, 0, 0);
                AddAt(_mouseCanvas, new PathShape
                {
                    Data = Geometry.Parse("M 62,112 C 63,60 91,31 140,29 L 140,112 Z"),
                    Fill = ShellLightBrush,
                    Stroke = Brush("#777D87"),
                    StrokeThickness = 1.4
                }, 0, 0);
                AddAt(_mouseCanvas, new PathShape
                {
                    Data = Geometry.Parse("M 150,29 C 199,31 227,60 228,112 L 150,112 Z"),
                    Fill = ShellLightBrush,
                    Stroke = Brush("#777D87"),
                    StrokeThickness = 1.4
                }, 0, 0);
                AddAt(_mouseCanvas, new LineShape
                {
                    X1 = 145,
                    Y1 = 29,
                    X2 = 145,
                    Y2 = 113,
                    Stroke = Brush("#777D87"),
                    StrokeThickness = 1.4
                }, 0, 0);
                AddAt(_mouseCanvas, new Border
                {
                    Width = 20,
                    Height = 55,
                    Background = Brush("#747A84"),
                    CornerRadius = new CornerRadius(8)
                }, 135, 50);
                AddAt(_mouseCanvas, new Border
                {
                    Width = 6,
                    Height = 23,
                    Background = Brush("#B9BDC5"),
                    CornerRadius = new CornerRadius(3)
                }, 142, 57);
                AddAt(_mouseCanvas, new LineShape
                {
                    X1 = 56,
                    Y1 = 124,
                    X2 = 234,
                    Y2 = 124,
                    Stroke = Brush("#777D87"),
                    StrokeThickness = 1.4
                }, 0, 0);
                AddMouseSideButton(46);
                AddMouseSideButton(233);
                AddAt(_mouseCanvas, new Border
                {
                    Width = 20,
                    Height = 3,
                    Background = AccentDetailBrush,
                    CornerRadius = new CornerRadius(1.5)
                }, 135, 115);
            }

            private void AddMouseSideButton(double left)
            {
                AddAt(_mouseCanvas, new Border
                {
                    Width = 11,
                    Height = 47,
                    Background = DetailBrush,
                    CornerRadius = new CornerRadius(5)
                }, left, 135);
            }

            private void BuildKeyboard()
            {
                _keyboardCanvas.Width = 618;
                _keyboardCanvas.Height = 237;
                AutomationProperties.SetName(_keyboardCanvas, "AULA F87 Pro 87 键预览");
                foreach (F87ProKeyboardLayoutKey key in F87ProKeyboardLayout.Official.Keys)
                {
                    int keyNumber = key.KeyNumber;
                    TextBlock label = new TextBlock
                    {
                        Text = F87ProKeyboardLayoutWindow.KeyboardKeyCaption(key.Label),
                        FontSize = 9,
                        TextAlignment = TextAlignment.Center,
                        HorizontalAlignment = HorizontalAlignment.Center,
                        VerticalAlignment = VerticalAlignment.Center
                    };
                    Button keycap = new Button
                    {
                        Width = key.Width,
                        Height = key.Height,
                        MinHeight = 0,
                        Background = F87ProKeyboardLayoutWindow.KeyboardKeyBrush,
                        Foreground = DriverTheme.Headline,
                        BorderBrush = DriverTheme.InputBorder,
                        BorderThickness = new Thickness(0.5),
                        Padding = new Thickness(2),
                        Tag = key.KeyNumber,
                        ToolTip = key.Label,
                        HorizontalContentAlignment = HorizontalAlignment.Center,
                        VerticalContentAlignment = VerticalAlignment.Center,
                        FocusVisualStyle = null,
                        FontSize = 9,
                        Content = new Viewbox
                        {
                            Width = key.Width - 5,
                            Height = key.Height - 5,
                            Stretch = Stretch.Uniform,
                            StretchDirection = StretchDirection.DownOnly,
                            Child = label
                        },
                        Template = F87ProKeyboardLayoutWindow.CreateAtkKeyTemplate()
                    };
                    AutomationProperties.SetName(keycap, key.Label);
                    AutomationProperties.SetAutomationId(keycap, "KeyboardKey" + key.KeyNumber);
                    keycap.Click += delegate
                    {
                        Action<int> selected = KeyboardKeySelected;
                        if (_keyboardSelectionEnabled && selected != null) selected(keyNumber);
                    };
                    _keyboardKeys.Add(key.KeyNumber, keycap);
                    HubReveal.Mark(keycap, -1);
                    AddAt(_keyboardCanvas, keycap, key.Left, key.Top);
                }
                RefreshKeyboardKeys();
            }

            private void RefreshKeyboardKeys()
            {
                foreach (KeyValuePair<int, Button> entry in _keyboardKeys)
                {
                    Button key = entry.Value;
                    bool selected = _keyboardSelectionEnabled && entry.Key == _selectedKeyboardKeyNumber;
                    key.Background = selected ? DriverTheme.AccentSoft : F87ProKeyboardLayoutWindow.KeyboardKeyBrush;
                    key.BorderBrush = selected ? DriverTheme.Accent : DriverTheme.InputBorder;
                    key.BorderThickness = new Thickness(selected ? 1 : 0.5);
                    key.IsHitTestVisible = _keyboardSelectionEnabled;
                    key.Focusable = _keyboardSelectionEnabled;
                    AutomationProperties.SetItemStatus(key, selected ? "selected" : "normal");
                }
            }

            private static void AddAt(Canvas canvas, UIElement child, double left, double top)
            {
                Canvas.SetLeft(child, left);
                Canvas.SetTop(child, top);
                canvas.Children.Add(child);
            }
        }
    }

    internal sealed class OfficialVectorIcon : FrameworkElement
    {
        private sealed class VectorShape
        {
            internal Geometry Geometry;
            internal bool Fill;
            internal bool Stroke;
            internal double StrokeWidth;
        }

        private static readonly Dictionary<string, IList<VectorShape>> Icons =
            new Dictionary<string, IList<VectorShape>>(StringComparer.Ordinal);
        private static readonly Dictionary<string, ImageSource> EffectMasks =
            new Dictionary<string, ImageSource>(StringComparer.Ordinal);

        public static readonly DependencyProperty ForegroundProperty =
            DependencyProperty.Register(
                "Foreground",
                typeof(Brush),
                typeof(OfficialVectorIcon),
                new FrameworkPropertyMetadata(
                    null,
                    FrameworkPropertyMetadataOptions.AffectsRender));

        private string _iconName;

        internal OfficialVectorIcon(string iconName)
        {
            SnapsToDevicePixels = true;
            IconName = iconName;
        }

        public Brush Foreground
        {
            get { return (Brush)GetValue(ForegroundProperty); }
            set { SetValue(ForegroundProperty, value); }
        }

        internal string IconName
        {
            get { return _iconName; }
            set
            {
                if (String.IsNullOrWhiteSpace(value))
                    throw new ArgumentException("An official icon name is required.", "value");
                _iconName = value;
                string effectKey;
                if (TryGetEffectKey(value, out effectKey))
                {
                    if (!EffectMasks.ContainsKey(value))
                        EffectMasks.Add(value, LoadEffectMask(effectKey));
                }
                else if (!Icons.ContainsKey(value))
                {
                    Icons.Add(value, Load(value));
                }
                InvalidateVisual();
            }
        }

        protected override void OnRender(DrawingContext drawingContext)
        {
            base.OnRender(drawingContext);
            if (ActualWidth <= 0 || ActualHeight <= 0) return;
            Brush foreground = Foreground ?? DriverTheme.Secondary;
            if (_iconName.StartsWith("effect:", StringComparison.Ordinal))
            {
                drawingContext.PushOpacityMask(new ImageBrush(EffectMasks[_iconName])
                {
                    Stretch = Stretch.Fill
                });
                drawingContext.DrawRectangle(
                    foreground,
                    null,
                    new Rect(0, 0, ActualWidth, ActualHeight));
                drawingContext.Pop();
                return;
            }

            drawingContext.PushTransform(new ScaleTransform(ActualWidth / 20, ActualHeight / 20));
            foreach (VectorShape shape in Icons[_iconName])
            {
                Pen pen = shape.Stroke
                    ? new Pen(foreground, shape.StrokeWidth)
                    : null;
                drawingContext.DrawGeometry(
                    shape.Fill ? foreground : null,
                    pen,
                    shape.Geometry);
            }
            drawingContext.Pop();
        }

        private static bool TryGetEffectKey(string name, out string effectKey)
        {
            effectKey = null;
            if (!name.StartsWith("effect:", StringComparison.Ordinal)) return false;
            effectKey = name.Substring("effect:".Length);
            if (String.IsNullOrWhiteSpace(effectKey) ||
                effectKey.Any(delegate(char character)
                {
                    return !Char.IsLetterOrDigit(character) && character != '-';
                }))
                throw new ArgumentException("Invalid official ATK icon name.", "name");
            return true;
        }

        private static ImageSource LoadEffectMask(string name)
        {
            string resourceName =
                "PulseDrive.App.Assets.OfficialAtk.light-effects." + name + ".png";
            System.Reflection.Assembly assembly = typeof(OfficialVectorIcon).Assembly;
            using (System.IO.Stream stream = assembly.GetManifestResourceStream(resourceName))
            {
                if (stream == null)
                    throw new InvalidOperationException("Missing official ATK icon: " + resourceName);
                BitmapImage image = new BitmapImage();
                image.BeginInit();
                image.CacheOption = BitmapCacheOption.OnLoad;
                image.StreamSource = stream;
                image.EndInit();
                image.Freeze();
                return image;
            }
        }

        private static IList<VectorShape> Load(string name)
        {
            string resourceName = "PulseDrive.App.Assets.OfficialAtk.menu-icons." + name + ".svg";
            System.Reflection.Assembly assembly = typeof(OfficialVectorIcon).Assembly;
            using (System.IO.Stream stream = assembly.GetManifestResourceStream(resourceName))
            {
                if (stream == null)
                    throw new InvalidOperationException("Missing official ATK icon: " + resourceName);
                XmlDocument document = new XmlDocument();
                document.XmlResolver = null;
                document.Load(stream);
                XmlElement root = document.DocumentElement;
                if (root == null || root.LocalName != "svg" ||
                    root.GetAttribute("viewBox") != "0 0 20 20")
                    throw new InvalidOperationException("Invalid official ATK icon: " + resourceName);
                List<VectorShape> shapes = new List<VectorShape>();
                ReadShapes(root, "none", "none", 1, shapes);
                if (shapes.Count == 0)
                    throw new InvalidOperationException("Empty official ATK icon: " + resourceName);
                return shapes.AsReadOnly();
            }
        }

        private static void ReadShapes(
            XmlNode node,
            string inheritedFill,
            string inheritedStroke,
            double inheritedStrokeWidth,
            IList<VectorShape> shapes)
        {
            if (node.LocalName == "defs" || node.LocalName == "clipPath") return;
            string fill = GetAttribute(node, "fill", inheritedFill);
            string stroke = GetAttribute(node, "stroke", inheritedStroke);
            string strokeWidthText = GetAttribute(
                node, "stroke-width", inheritedStrokeWidth.ToString(CultureInfo.InvariantCulture));
            double strokeWidth;
            if (!Double.TryParse(
                strokeWidthText, NumberStyles.Float, CultureInfo.InvariantCulture, out strokeWidth) ||
                strokeWidth <= 0)
                strokeWidth = inheritedStrokeWidth;

            if (node.LocalName == "path")
            {
                string data = GetAttribute(node, "d", String.Empty);
                if (data.Length == 0) return;
                shapes.Add(new VectorShape
                {
                    Geometry = Geometry.Parse(data),
                    Fill = !String.Equals(fill, "none", StringComparison.OrdinalIgnoreCase),
                    Stroke = !String.Equals(stroke, "none", StringComparison.OrdinalIgnoreCase),
                    StrokeWidth = strokeWidth
                });
                return;
            }

            foreach (XmlNode child in node.ChildNodes)
            {
                if (child.NodeType == XmlNodeType.Element)
                    ReadShapes(child, fill, stroke, strokeWidth, shapes);
            }
        }

        private static string GetAttribute(XmlNode node, string name, string fallback)
        {
            XmlAttribute attribute = node.Attributes == null ? null : node.Attributes[name];
            return attribute == null ? fallback : attribute.Value;
        }
    }
}
