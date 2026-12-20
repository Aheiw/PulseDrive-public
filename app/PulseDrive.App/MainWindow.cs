using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;
using EllipseShape = System.Windows.Shapes.Ellipse;
using LineShape = System.Windows.Shapes.Line;
using PathShape = System.Windows.Shapes.Path;
using PulseDrive.Core.Devices.Atk;
using PulseDrive.Core.Devices;
using PulseDrive.Core.Devices.Aula;
using PulseDrive.Core.Profiles;
using PulseDrive.Core.Protocols.Aula;
using PulseDrive.Core.Protocols.Atk;
using PulseDrive.Core.Transport;
using PulseDrive.Windows;

namespace PulseDrive.App
{
    internal sealed class MainWindow : Window
    {
        private static readonly Brush WindowBrush = Brush("#EAECF0");
        private static readonly Brush WhiteBrush = Brush("#F7F8FA");
        private static readonly Brush SoftSurfaceBrush = Brush("#E4E6EB");
        private static readonly Brush TextBrush = Brush("#20232A");
        private static readonly Brush MutedBrush = Brush("#6D727C");
        private static readonly Brush BorderColorBrush = Brush("#D5D8DF");
        private static readonly Brush AccentBrush = Brush("#D86F2A");
        private static readonly Brush AccentSoftBrush = Brush("#F6E9E0");
        private static readonly Brush RailBrush = Brush("#E4E6EB");
        private static readonly Brush RailCardBrush = Brush("#F0F1F4");
        private static readonly Brush RailMutedBrush = Brush("#727781");
        private static readonly Brush WarningBrush = Brush("#A95B20");

        private readonly WindowsHidTransport _transport = new WindowsHidTransport();
        private F87BoardService BoardService()
        {
            return new F87BoardService(_transport, Path.Combine(Environment.GetFolderPath(
                Environment.SpecialFolder.LocalApplicationData), "PulseDrive", "backups"));
        }
        private readonly StartupRegistration _startupRegistration = new StartupRegistration();
        private readonly DragonflyR1SeBatteryReader _mouseBattery;
        private readonly DragonflyR1SeDeviceInfoReader _mouseDeviceInfo;
        private readonly DragonflyR1SeMouseMacroReader _mouseMacroReader;
        private readonly F87ProWirelessBatteryReader _keyboardBattery;
        private readonly F87ProWirelessControlService _keyboardControl;
        private readonly F87ProWiredReadService _keyboardWiredRead;
        private readonly F87ProWiredKeyAssignmentService _keyboardWiredAssignment;
        private readonly F87ProfileLibrary _keyboardProfiles;
        private readonly DragonflyR1SeMouseSettingsService _mouseSettings;
        private readonly DesktopShellController _desktopShell;
        private readonly DispatcherTimer _batteryRefreshTimer;
        private readonly Button _mouseNavigation;
        private readonly Button _keyboardNavigation;
        private readonly Button _refreshButton;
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
        private readonly Button _readMouseSettingsButton;
        private readonly Button _readMouseMacrosButton;
        private readonly Button _editMouseDpiButton;
        private readonly Button _applyMouseSettingsButton;
        private readonly StackPanel _sectionNavigation;
        private readonly StackPanel _keyboardSettingsPanel;
        private readonly StackPanel _mouseSettingsPanel;
        private readonly List<UIElement> _keyboardPages = new List<UIElement>();
        private readonly List<UIElement> _mousePages = new List<UIElement>();
        private readonly DevicePreviewElement _deviceArtwork;
        private readonly TextBlock _previewDeviceName;
        private int _keyboardPageIndex;
        private int _mousePageIndex;
        private readonly ComboBox _keyboardEffect;
        private readonly ComboBox _keyboardBrightness;
        private readonly ComboBox _keyboardSpeed;
        private readonly ComboBox _keyboardColorMode;
        private readonly ComboBox _keyboardSleep;
        private readonly ComboBox _keyboardDebounce;
        private readonly ComboBox _keyboardProfile;
        private readonly TextBox _keyboardColor;
        private readonly TextBlock _keyboardSettingsStatus;
        private readonly TextBlock _keyboardProfileStatus;
        private readonly ComboBox _mouseReportRate;
        private readonly ComboBox _mouseDpiStage;
        private readonly ComboBox _mouseDebounce;
        private readonly TextBlock _mouseSettingsStatus;
        private readonly TextBlock _mouseIdentityStatus;
        private readonly TextBlock _mouseDeviceInfoStatus;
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
        private readonly CheckBox _startupCheckBox;
        private readonly TextBlock _startupPathStatus;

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
        private DragonflyR1SeDeviceIdentity _mouseIdentity;
        private string _mouseIdentityObservationPath;
        private DragonflyR1SeDeviceInfo _mouseDeviceInfoObservation;
        private string _mouseDeviceInfoObservationPath;
        private DragonflyR1SeMouseSettings _mouseSettingsBaseline;
        private string _mouseSettingsObservationPath;
        private bool _mouseSettingsStale;
        private string _mouseSettingsMessage = "尚未读取";
        private DateTimeOffset? _lastScan;
        private bool _busy;
        private bool _batteryRefreshRunning;
        private bool _initialBatteryRefreshStarted;
        private bool _updatingStartupUi;
        private bool _keyboardColorExplicitlySet;
        private bool _updatingKeyboardProfiles;
        private bool _exitRequested;
        private string _scanError;
        private string _footerMessage = "就绪";
        private CancellationTokenSource _wiredSnapshotCancellation;

        public MainWindow()
        {
            _mouseBattery = new DragonflyR1SeBatteryReader(_transport);
            _mouseDeviceInfo = new DragonflyR1SeDeviceInfoReader(_transport);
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
            _mouseSettings = new DragonflyR1SeMouseSettingsService(
                _transport,
                Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "PulseDrive",
                    "backups"));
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
            Width = 1360;
            Height = 840;
            MinWidth = 1080;
            MinHeight = 660;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Background = WindowBrush;
            FontFamily = new FontFamily("Microsoft YaHei UI, Segoe UI");
            Foreground = TextBrush;

            Grid root = new Grid();
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(50) });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            Content = root;

            Border appBar = new Border
            {
                Background = Brush("#F0F1F4"),
                BorderBrush = BorderColorBrush,
                BorderThickness = new Thickness(0, 0, 0, 1)
            };
            Grid appBarLayout = new Grid { Margin = new Thickness(18, 0, 18, 0) };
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
                CornerRadius = new CornerRadius(7),
                Child = new TextBlock
                {
                    Text = "P",
                    FontSize = 18,
                    FontWeight = FontWeights.Bold,
                    Foreground = WhiteBrush,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                }
            };
            brandPanel.Children.Add(brandMark);
            brandPanel.Children.Add(new TextBlock
            {
                Text = "PulseDrive",
                FontSize = 15,
                FontWeight = FontWeights.SemiBold,
                Foreground = TextBrush,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(9, 0, 0, 0)
            });
            Grid.SetColumn(brandPanel, 0);
            appBarLayout.Children.Add(brandPanel);

            StackPanel deviceNavigation = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            _mouseNavigation = CreateNavigationButton("\uE962", "ATK / VXE R1 SE+", delegate
            {
                SelectDevice(DeviceFamily.DragonflyR1Se);
            });
            _keyboardNavigation = CreateNavigationButton("\uE765", "AULA F87 Pro", delegate
            {
                SelectDevice(DeviceFamily.AulaF87Pro);
            });
            deviceNavigation.Children.Add(_mouseNavigation);
            deviceNavigation.Children.Add(_keyboardNavigation);
            Grid.SetColumn(deviceNavigation, 1);
            appBarLayout.Children.Add(deviceNavigation);

            TextBlock appBarVersion = new TextBlock
            {
                Text = "外设控制中心",
                FontSize = 11,
                Foreground = MutedBrush,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(appBarVersion, 2);
            appBarLayout.Children.Add(appBarVersion);
            appBar.Child = appBarLayout;
            Grid.SetRow(appBar, 0);
            root.Children.Add(appBar);

            Grid workspace = new Grid();
            workspace.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(226) });
            workspace.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            Grid.SetRow(workspace, 1);
            root.Children.Add(workspace);

            Grid rail = new Grid { Background = RailBrush };
            rail.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            rail.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            Grid.SetColumn(rail, 0);
            workspace.Children.Add(rail);

            StackPanel sidebarContent = new StackPanel { Margin = new Thickness(10, 18, 10, 10) };
            TextBlock devicesHeading = new TextBlock
            {
                Text = "设备功能",
                FontSize = 11,
                FontWeight = FontWeights.SemiBold,
                Foreground = RailMutedBrush,
                Margin = new Thickness(13, 0, 12, 10)
            };
            sidebarContent.Children.Add(devicesHeading);
            _sectionNavigation = new StackPanel();
            sidebarContent.Children.Add(_sectionNavigation);
            Grid.SetRow(sidebarContent, 0);
            rail.Children.Add(sidebarContent);

            Border startupCard = new Border
            {
                Background = RailCardBrush,
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(12, 10, 12, 10),
                VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(12, 0, 12, 12)
            };
            StackPanel startupPanel = new StackPanel();
            _startupCheckBox = new CheckBox
            {
                Content = new TextBlock
                {
                    Text = "开机自动启动",
                    TextWrapping = TextWrapping.Wrap,
                    Foreground = TextBrush
                },
                Foreground = TextBrush,
                FontSize = 12,
                ToolTip = "仅修改当前 Windows 用户的 PulseDrive 启动项"
            };
            _startupCheckBox.Checked += delegate { SetStartupEnabled(true); };
            _startupCheckBox.Unchecked += delegate { SetStartupEnabled(false); };
            startupPanel.Children.Add(_startupCheckBox);
            _startupPathStatus = new TextBlock
            {
                Text = "未启用",
                FontSize = 10.5,
                Foreground = MutedBrush,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Margin = new Thickness(19, 4, 0, 0)
            };
            startupPanel.Children.Add(_startupPathStatus);
            startupCard.Child = startupPanel;
            Grid.SetRow(startupCard, 1);
            rail.Children.Add(startupCard);

            Grid main = new Grid { Margin = new Thickness(24, 18, 24, 14) };
            main.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            main.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            main.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            main.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            Grid.SetColumn(main, 1);
            workspace.Children.Add(main);

            Grid header = new Grid { Margin = new Thickness(0, 0, 0, 16) };
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            Grid.SetRow(header, 0);
            main.Children.Add(header);

            StackPanel heading = new StackPanel();
            _pageTitle = new TextBlock
            {
                Text = "狼蛛 AULA F87 Pro",
                FontSize = 24,
                FontWeight = FontWeights.Bold,
                Foreground = TextBrush
            };
            heading.Children.Add(_pageTitle);
            _pageSubtitle = new TextBlock
            {
                Text = "USB 有线 · KEY / FN1 · 灯光与无线设置",
                FontSize = 12.5,
                Foreground = MutedBrush,
                Margin = new Thickness(0, 4, 0, 0)
            };
            heading.Children.Add(_pageSubtitle);
            Grid.SetColumn(heading, 0);
            header.Children.Add(heading);

            StackPanel headerActions = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };
            _refreshButton = CreateIconActionButton("\uE72C", "刷新设备", AccentBrush, WhiteBrush);
            _refreshButton.Margin = new Thickness(12, 0, 0, 0);
            _refreshButton.Click += async delegate { await RefreshDevicesAsync(); };
            headerActions.Children.Add(_refreshButton);
            Button diagnosticsButton = CreateIconActionButton(
                "\uE9D9",
                "诊断与证据",
                WhiteBrush,
                TextBrush);
            diagnosticsButton.Margin = new Thickness(8, 0, 0, 0);
            diagnosticsButton.BorderBrush = BorderColorBrush;
            diagnosticsButton.BorderThickness = new Thickness(1);
            diagnosticsButton.ToolTip =
                "查看当前 HID 端点和已验证只读观测；导出内容会脱敏设备路径";
            diagnosticsButton.Click += delegate
            {
                ShowDiagnostics();
            };
            headerActions.Children.Add(diagnosticsButton);
            Grid.SetColumn(headerActions, 1);
            header.Children.Add(headerActions);

            Border statusRow = new Border
            {
                Background = WhiteBrush,
                BorderBrush = BorderColorBrush,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(18, 14, 18, 14),
                Margin = new Thickness(0, 0, 0, 14)
            };
            Grid statusGrid = new Grid();
            statusGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            statusGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            StackPanel statusLeft = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            _deviceStatus = new TextBlock
            {
                Text = "尚未扫描",
                FontSize = 14.5,
                FontWeight = FontWeights.SemiBold,
                VerticalAlignment = VerticalAlignment.Center
            };
            statusLeft.Children.Add(_deviceStatus);
            _updatedValue = new TextBlock
            {
                Text = "未扫描",
                FontSize = 12,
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
                Text = "--%",
                FontSize = 28,
                FontWeight = FontWeights.Bold,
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

            _readBatteryButton = CreateIconActionButton("\uE83F", "读取电量", AccentSoftBrush, AccentBrush);
            _readBatteryButton.VerticalAlignment = VerticalAlignment.Center;
            _readBatteryButton.Click += async delegate { await ReadSelectedBatteryAsync(); };
            batteryRight.Children.Add(_readBatteryButton);
            Grid.SetColumn(batteryRight, 1);
            statusGrid.Children.Add(batteryRight);
            statusRow.Child = statusGrid;
            Grid.SetRow(statusRow, 1);
            main.Children.Add(statusRow);

            Grid contentWorkspace = new Grid();
            contentWorkspace.ColumnDefinitions.Add(new ColumnDefinition
            {
                Width = new GridLength(0.86, GridUnitType.Star)
            });
            contentWorkspace.ColumnDefinitions.Add(new ColumnDefinition
            {
                Width = new GridLength(1.65, GridUnitType.Star)
            });

            StackPanel previewPanel = new StackPanel
            {
                Margin = new Thickness(0, 2, 18, 0),
                VerticalAlignment = VerticalAlignment.Top
            };
            _previewDeviceName = new TextBlock
            {
                Text = "AULA F87 Pro",
                FontSize = 14,
                FontWeight = FontWeights.SemiBold,
                Foreground = TextBrush,
                Margin = new Thickness(8, 8, 8, 2)
            };
            previewPanel.Children.Add(_previewDeviceName);
            TextBlock previewCaption = new TextBlock
            {
                Text = "设备预览",
                FontSize = 11,
                Foreground = MutedBrush,
                Margin = new Thickness(8, 0, 8, 8)
            };
            previewPanel.Children.Add(previewCaption);
            Grid artworkStage = new Grid
            {
                Height = 390,
                Background = Brushes.Transparent,
                ClipToBounds = true
            };
            _deviceArtwork = new DevicePreviewElement
            {
                Width = 290,
                Height = 350,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            artworkStage.Children.Add(_deviceArtwork);
            previewPanel.Children.Add(artworkStage);
            Grid.SetColumn(previewPanel, 0);
            contentWorkspace.Children.Add(previewPanel);

            StackPanel contentPanel = new StackPanel();
            ScrollViewer content = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Content = contentPanel
            };
            Grid.SetColumn(content, 1);
            contentWorkspace.Children.Add(content);
            Grid.SetRow(contentWorkspace, 2);
            main.Children.Add(contentWorkspace);

            _keyboardSettingsPanel = new StackPanel
            {
                Visibility = Visibility.Collapsed,
                Margin = new Thickness(0, 0, 0, 14)
            };

            // Keyboard page content is routed through the device navigation rail.
            StackPanel kbTabKeysPage = new StackPanel();
            StackPanel kbTabLightPage = new StackPanel { Visibility = Visibility.Collapsed };
            StackPanel kbTabSettingsPage = new StackPanel { Visibility = Visibility.Collapsed };
            StackPanel kbTabBackupPage = new StackPanel { Visibility = Visibility.Collapsed };

            // --- Keyboard Tab 1: 键位与宏 ---
            StackPanel kbKeyCardBody = new StackPanel();
            kbKeyCardBody.Children.Add(CreateCardHeading("按键映射与设备宏", "支持 KEY / FN1 双层改键、组合键、设备宏上传与本地宏库管理"));
            WrapPanel keyboardPrimaryTools = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };

            Button assignmentDraftButton = CreateIconActionButton("\uE765", "键位编辑与 FN1 映射", AccentBrush, WhiteBrush);
            assignmentDraftButton.Margin = new Thickness(0, 0, 8, 8);
            assignmentDraftButton.ToolTip = "编辑 KEY / FN1 键位并核对有线回读";
            assignmentDraftButton.Click += delegate
            {
                List<HidEndpoint> wiredCandidates = GetWiredKeyboardFeatureCandidates();
                F87ProAssignmentDraftWindow window =
                    new F87ProAssignmentDraftWindow(
                        _keyboardWiredAssignment,
                        wiredCandidates.Count == 1 ? wiredCandidates[0] : null,
                        BoardService())
                    { Owner = this };
                window.ShowDialog();
            };
            keyboardPrimaryTools.Children.Add(assignmentDraftButton);

            Button keyboardMacroButton = CreateIconActionButton("\uE7B8", "本地宏库与录制", WhiteBrush, TextBrush);
            keyboardMacroButton.BorderBrush = BorderColorBrush;
            keyboardMacroButton.BorderThickness = new Thickness(1);
            keyboardMacroButton.Margin = new Thickness(0, 0, 8, 8);
            keyboardMacroButton.ToolTip = "新建、管理和编辑本机宏；不会写入键盘";
            keyboardMacroButton.Click += delegate
            {
                new F87ProMacroLibraryWindow { Owner = this }.ShowDialog();
            };
            keyboardPrimaryTools.Children.Add(keyboardMacroButton);

            _keyboardLayoutButton = CreateIconActionButton("\uE8A9", "默认键位布局", WhiteBrush, TextBrush);
            _keyboardLayoutButton.BorderBrush = BorderColorBrush;
            _keyboardLayoutButton.BorderThickness = new Thickness(1);
            _keyboardLayoutButton.Margin = new Thickness(0, 0, 8, 8);
            _keyboardLayoutButton.Click += delegate
            {
                new F87ProKeyboardLayoutWindow { Owner = this }.ShowDialog();
            };
            keyboardPrimaryTools.Children.Add(_keyboardLayoutButton);

            Button assignmentCatalogButton = CreateIconActionButton("\uE82D", "官方指派目录 (只读)", WhiteBrush, MutedBrush);
            assignmentCatalogButton.BorderBrush = BorderColorBrush;
            assignmentCatalogButton.BorderThickness = new Thickness(1);
            assignmentCatalogButton.Margin = new Thickness(0, 0, 0, 8);
            assignmentCatalogButton.ToolTip = "只读查看官方键位指派类别和素材文件名；不执行映射";
            assignmentCatalogButton.Click += delegate
            {
                new F87ProAssignmentCatalogWindow { Owner = this }.ShowDialog();
            };
            keyboardPrimaryTools.Children.Add(assignmentCatalogButton);
            kbKeyCardBody.Children.Add(keyboardPrimaryTools);
            kbTabKeysPage.Children.Add(CreateCard(kbKeyCardBody));

            StackPanel kbSnapCardBody = new StackPanel();
            kbSnapCardBody.Children.Add(CreateCardHeading("有线快照与整机备份", "读取 6 块配置指纹、管理板载完整配置档或恢复出厂前备份"));
            WrapPanel kbSnapTools = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
            _readWiredSnapshotButton = CreateIconActionButton("\uE72C", "读取有线快照", WhiteBrush, AccentBrush);
            _readWiredSnapshotButton.Margin = new Thickness(0, 0, 8, 8);
            _readWiredSnapshotButton.BorderBrush = BorderColorBrush;
            _readWiredSnapshotButton.BorderThickness = new Thickness(1);
            _readWiredSnapshotButton.ToolTip = "读取型号指纹、灯效块、调色板和 KEY / FN1";
            _readWiredSnapshotButton.Click += async delegate { await ReadWiredKeyboardSnapshotAsync(); };
            kbSnapTools.Children.Add(_readWiredSnapshotButton);

            Button fullProfiles = CreateIconActionButton("\uE8F1", "完整配置档", WhiteBrush, TextBrush);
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

            Button recover = CreateIconActionButton("\uE777", "备份与恢复", WhiteBrush, TextBrush);
            recover.Margin = new Thickness(0, 0, 0, 8);
            recover.BorderBrush = BorderColorBrush;
            recover.BorderThickness = new Thickness(1);
            recover.Click += async delegate { await WiredToolsAsync(true); };
            kbSnapTools.Children.Add(recover);
            kbSnapCardBody.Children.Add(kbSnapTools);
            kbTabBackupPage.Children.Add(CreateCard(kbSnapCardBody));
            // --- Keyboard Tab 2: 灯光与律动 ---
            StackPanel kbLightQuickBody = new StackPanel();
            kbLightQuickBody.Children.Add(CreateCardHeading("逐键灯效与官方音乐律动", "USB 有线模式下支持逐键 RGB 配色、20 种预设灯效与 23 频段官方音乐律动"));
            WrapPanel kbLightQuickTools = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };

            _applyKeyboardPerKeyButton = CreateIconActionButton("\uE790", "逐键 RGB 配色", AccentBrush, WhiteBrush);
            _applyKeyboardPerKeyButton.Margin = new Thickness(0, 0, 8, 8);
            _applyKeyboardPerKeyButton.Click += async delegate { await EditWiredColorsAsync(); };
            kbLightQuickTools.Children.Add(_applyKeyboardPerKeyButton);

            Button musicCatalogButton = CreateIconActionButton("\uE8D6", "官方音乐律动", AccentSoftBrush, AccentBrush);
            musicCatalogButton.Margin = new Thickness(0, 0, 8, 8);
            musicCatalogButton.ToolTip = "USB 有线 · 跟随系统播放音量";
            musicCatalogButton.Click += delegate
            {
                List<HidEndpoint> candidates = GetWiredKeyboardFeatureCandidates();
                new F87MusicWindow(BoardService(), candidates.Count == 1 ? candidates[0] : null) { Owner = this }.ShowDialog();
            };
            kbLightQuickTools.Children.Add(musicCatalogButton);

            Button wiredSettings = CreateIconActionButton("\uE793", "20 种灯效与 91 调色槽", WhiteBrush, TextBrush);
            wiredSettings.Margin = new Thickness(0, 0, 8, 8);
            wiredSettings.BorderBrush = BorderColorBrush;
            wiredSettings.BorderThickness = new Thickness(1);
            wiredSettings.Click += async delegate { await WiredToolsAsync(false); };
            kbLightQuickTools.Children.Add(wiredSettings);

            _applyKeyboardAllKeysButton = CreateIconActionButton("\uE7B3", "全键设为单色", WhiteBrush, TextBrush);
            _applyKeyboardAllKeysButton.Margin = new Thickness(0, 0, 8, 8);
            _applyKeyboardAllKeysButton.BorderBrush = BorderColorBrush;
            _applyKeyboardAllKeysButton.BorderThickness = new Thickness(1);
            _applyKeyboardAllKeysButton.Click += async delegate { await EditWiredColorsAsync(true); };
            kbLightQuickTools.Children.Add(_applyKeyboardAllKeysButton);

            _wiredColorsButton = CreateIconActionButton("\uE70F", "有线逐键颜色", WhiteBrush, TextBrush);
            _wiredColorsButton.Margin = new Thickness(0, 0, 8, 8);
            _wiredColorsButton.BorderBrush = BorderColorBrush;
            _wiredColorsButton.BorderThickness = new Thickness(1);
            _wiredColorsButton.Click += async delegate { await EditWiredColorsAsync(); };
            kbLightQuickTools.Children.Add(_wiredColorsButton);

            Button lightingCatalogButton = CreateIconActionButton("\uE82D", "官方灯效目录 (只读)", WhiteBrush, MutedBrush);
            lightingCatalogButton.Margin = new Thickness(0, 0, 0, 8);
            lightingCatalogButton.BorderBrush = BorderColorBrush;
            lightingCatalogButton.BorderThickness = new Thickness(1);
            lightingCatalogButton.ToolTip = "只读查看官方 LedOpt1..20；不读取或写入设备";
            lightingCatalogButton.Click += delegate
            {
                new F87ProLightingCatalogWindow { Owner = this }.ShowDialog();
            };
            kbLightQuickTools.Children.Add(lightingCatalogButton);
            kbLightQuickBody.Children.Add(kbLightQuickTools);
            kbTabLightPage.Children.Add(CreateCard(kbLightQuickBody));

            StackPanel kbLightFormBody = new StackPanel();
            kbLightFormBody.Children.Add(CreateCardHeading("快速灯效参数 (2.4G / 在线)", "2.4G 设置需先读取设备；单色和逐键配色请使用 USB 有线连接"));
            Grid keyboardSettingsRows = new Grid { Margin = new Thickness(0, 8, 0, 0) };
            keyboardSettingsRows.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(120) });
            keyboardSettingsRows.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            for (int row = 0; row < 5; row++)
            {
                keyboardSettingsRows.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            }

            _keyboardEffect = new ComboBox { Width = 260, Height = 34, HorizontalAlignment = HorizontalAlignment.Left };
            foreach (F87ProOfficialLightingOption option in
                F87ProOfficialLightingCatalog.All.OrderBy(item => item.HardwareId))
            {
                int effectId = option.HardwareId;
                bool supported = F87ProWirelessControlCodec.IsSupportedEffect(effectId);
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

            _keyboardBrightness = new ComboBox { Width = 200, Height = 34, HorizontalAlignment = HorizontalAlignment.Left };
            _keyboardSpeed = new ComboBox { Width = 200, Height = 34, HorizontalAlignment = HorizontalAlignment.Left };
            for (int value = 0; value <= 4; value++)
            {
                _keyboardBrightness.Items.Add(value);
                _keyboardSpeed.Items.Add(value);
            }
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

            AddSettingsControlRow(keyboardSettingsRows, 0, "灯效模式", _keyboardEffect);
            AddSettingsControlRow(keyboardSettingsRows, 1, "亮度档位", _keyboardBrightness);
            AddSettingsControlRow(keyboardSettingsRows, 2, "灯效速度", _keyboardSpeed);
            AddSettingsControlRow(keyboardSettingsRows, 3, "颜色模式", _keyboardColorMode);
            AddSettingsControlRow(keyboardSettingsRows, 4, "单色值", _keyboardColor);
            kbLightFormBody.Children.Add(keyboardSettingsRows);

            WrapPanel keyboardLightActions = new WrapPanel { Margin = new Thickness(120, 10, 0, 0) };
            _readSettingsButton = CreateIconActionButton("\uE72C", "读取键盘设置", WhiteBrush, AccentBrush);
            _readSettingsButton.BorderBrush = BorderColorBrush;
            _readSettingsButton.BorderThickness = new Thickness(1);
            _readSettingsButton.Margin = new Thickness(0, 0, 8, 0);
            _readSettingsButton.Click += async delegate { await ReadKeyboardSettingsAsync(); };
            keyboardLightActions.Children.Add(_readSettingsButton);

            _applyKeyboardEffectButton = CreateIconActionButton("\uE73E", "应用灯效", AccentBrush, WhiteBrush);
            _applyKeyboardEffectButton.Click += async delegate { await ApplyKeyboardEffectAsync(); };
            keyboardLightActions.Children.Add(_applyKeyboardEffectButton);
            kbLightFormBody.Children.Add(keyboardLightActions);
            kbTabLightPage.Children.Add(CreateCard(kbLightFormBody));

            // --- Keyboard Tab 3: 设置与配置档 ---
            StackPanel kbPerfBody = new StackPanel();
            kbPerfBody.Children.Add(CreateCardHeading("休眠与按键防抖", "调整键盘无操作自动休眠时长与按键去抖时间"));
            Grid keyboardPerfRows = new Grid { Margin = new Thickness(0, 8, 0, 0) };
            keyboardPerfRows.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(120) });
            keyboardPerfRows.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            keyboardPerfRows.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            keyboardPerfRows.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            _keyboardSleep = new ComboBox { Width = 200, Height = 34, HorizontalAlignment = HorizontalAlignment.Left, SelectedValuePath = "Tag" };
            for (int minutes = 0; minutes <= 60; minutes++)
            {
                _keyboardSleep.Items.Add(new ComboBoxItem { Content = minutes + " 分钟", Tag = (decimal)minutes });
                if (minutes == 1)
                    _keyboardSleep.Items.Add(new ComboBoxItem { Content = "90 秒", Tag = 1.5m });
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
            _applyKeyboardSleepButton = CreateIconActionButton("\uE708", "应用休眠", WhiteBrush, AccentBrush);
            _applyKeyboardSleepButton.BorderBrush = BorderColorBrush;
            _applyKeyboardSleepButton.BorderThickness = new Thickness(1);
            _applyKeyboardSleepButton.Click += async delegate { await ApplyKeyboardSleepAsync(); };
            keyboardParameterActions.Children.Add(_applyKeyboardSleepButton);
            _applyKeyboardDebounceButton = CreateIconActionButton("\uE945", "应用防抖", WhiteBrush, AccentBrush);
            _applyKeyboardDebounceButton.Margin = new Thickness(8, 0, 0, 0);
            _applyKeyboardDebounceButton.BorderBrush = BorderColorBrush;
            _applyKeyboardDebounceButton.BorderThickness = new Thickness(1);
            _applyKeyboardDebounceButton.Click += async delegate { await ApplyKeyboardDebounceAsync(); };
            keyboardParameterActions.Children.Add(_applyKeyboardDebounceButton);
            kbPerfBody.Children.Add(keyboardParameterActions);
            kbTabSettingsPage.Children.Add(CreateCard(kbPerfBody));

            StackPanel profilePanel = new StackPanel();
            profilePanel.Children.Add(CreateCardHeading("2.4G 灯效配置档", "保存、切换、导入或导出当前 2.4G 灯效预设"));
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
            _saveKeyboardProfileButton = CreateProfileButton("保存当前", AccentBrush, WhiteBrush);
            _saveKeyboardProfileButton.Margin = new Thickness(0, 0, 6, 6);
            _saveKeyboardProfileButton.Click += delegate { SaveCurrentKeyboardProfile(); };
            profileActions.Children.Add(_saveKeyboardProfileButton);
            _applyKeyboardProfileButton = CreateProfileButton("应用档案", AccentBrush, WhiteBrush);
            _applyKeyboardProfileButton.Margin = new Thickness(0, 0, 6, 6);
            _applyKeyboardProfileButton.Click += async delegate { await ApplySelectedKeyboardProfileAsync(); };
            profileActions.Children.Add(_applyKeyboardProfileButton);
            _importKeyboardProfileButton = CreateProfileButton("导入", WhiteBrush, AccentBrush);
            _importKeyboardProfileButton.Margin = new Thickness(0, 0, 6, 6);
            _importKeyboardProfileButton.Click += delegate { ImportKeyboardProfile(); };
            profileActions.Children.Add(_importKeyboardProfileButton);
            _exportKeyboardProfileButton = CreateProfileButton("导出", WhiteBrush, AccentBrush);
            _exportKeyboardProfileButton.Margin = new Thickness(0, 0, 6, 6);
            _exportKeyboardProfileButton.Click += delegate { ExportSelectedKeyboardProfile(); };
            profileActions.Children.Add(_exportKeyboardProfileButton);
            _copyKeyboardProfileButton = CreateProfileButton("复制", WhiteBrush, AccentBrush);
            _copyKeyboardProfileButton.Margin = new Thickness(0, 0, 6, 6);
            _copyKeyboardProfileButton.Click += delegate { CopySelectedKeyboardProfile(); };
            profileActions.Children.Add(_copyKeyboardProfileButton);
            _renameKeyboardProfileButton = CreateProfileButton("重命名", WhiteBrush, AccentBrush);
            _renameKeyboardProfileButton.Margin = new Thickness(0, 0, 6, 6);
            _renameKeyboardProfileButton.Click += delegate { RenameSelectedKeyboardProfile(); };
            profileActions.Children.Add(_renameKeyboardProfileButton);
            _deleteKeyboardProfileButton = CreateProfileButton("删除", WhiteBrush, WarningBrush);
            _deleteKeyboardProfileButton.Margin = new Thickness(0, 0, 0, 6);
            _deleteKeyboardProfileButton.Click += delegate { DeleteSelectedKeyboardProfile(); };
            profileActions.Children.Add(_deleteKeyboardProfileButton);
            profilePanel.Children.Add(profileActions);
            _keyboardProfileStatus = new TextBlock
            {
                Text = "尚无配置档",
                FontSize = 12,
                Foreground = MutedBrush,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 4, 0, 0)
            };
            profilePanel.Children.Add(_keyboardProfileStatus);
            kbTabSettingsPage.Children.Add(CreateCard(profilePanel));

            StackPanel kbCatalogBody = new StackPanel();
            kbCatalogBody.Children.Add(CreateCardHeading("只读能力清单", "查看目标型号与官方驱动能力的对应边界"));
            Button featureCatalogButton = CreateIconActionButton("\uE82D", "官方能力目录 (只读)", WhiteBrush, MutedBrush);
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
            kbTabSettingsPage.Children.Add(CreateCard(kbCatalogBody));

            _keyboardSettingsStatus = new TextBlock
            {
                Text = _keyboardControlMessage,
                FontSize = 12,
                Foreground = MutedBrush,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(2, 2, 0, 0)
            };
            _keyboardPages.Add(kbTabKeysPage);
            _keyboardPages.Add(kbTabLightPage);
            _keyboardPages.Add(kbTabSettingsPage);
            _keyboardPages.Add(kbTabBackupPage);
            foreach (UIElement page in _keyboardPages)
            {
                _keyboardSettingsPanel.Children.Add(page);
            }
            _keyboardSettingsPanel.Children.Add(_keyboardSettingsStatus);
            contentPanel.Children.Add(_keyboardSettingsPanel);

            _mouseSettingsPanel = new StackPanel
            {
                Visibility = Visibility.Collapsed,
                Margin = new Thickness(0, 0, 0, 14)
            };

            StackPanel mouseButtonsPage = new StackPanel();
            StackPanel mouseShortcutsPage = new StackPanel { Visibility = Visibility.Collapsed };
            StackPanel mouseDpiPage = new StackPanel { Visibility = Visibility.Collapsed };
            StackPanel mousePerformancePage = new StackPanel { Visibility = Visibility.Collapsed };
            StackPanel mouseParametersPage = new StackPanel { Visibility = Visibility.Collapsed };
            StackPanel mouseProfilesPage = new StackPanel { Visibility = Visibility.Collapsed };
            StackPanel mouseOtherPage = new StackPanel { Visibility = Visibility.Collapsed };

            StackPanel mouseButtonsBody = new StackPanel();
            mouseButtonsBody.Children.Add(CreateCardHeading("按键设置", "查看六个实体按键的映射与板载配置"));
            Button mouseButtonEditor = CreateIconActionButton("\uE70F", "打开按键映射编辑器", AccentBrush, WhiteBrush);
            mouseButtonEditor.Margin = new Thickness(0, 10, 0, 0);
            mouseButtonEditor.HorizontalAlignment = HorizontalAlignment.Left;
            mouseButtonEditor.Click += delegate { OpenMouseConfigurationWindow(1); };
            mouseButtonsBody.Children.Add(mouseButtonEditor);
            mouseButtonsPage.Children.Add(CreateCard(mouseButtonsBody));

            StackPanel mouseShortcutsBody = new StackPanel();
            mouseShortcutsBody.Children.Add(CreateCardHeading("快捷指令", "读取七个设备宏槽的原始动作；不执行、不写回"));
            _readMouseMacrosButton = CreateIconActionButton("\uE7B8", "读取宏槽", WhiteBrush, TextBrush);
            _readMouseMacrosButton.Margin = new Thickness(0, 10, 0, 0);
            _readMouseMacrosButton.HorizontalAlignment = HorizontalAlignment.Left;
            _readMouseMacrosButton.BorderBrush = BorderColorBrush;
            _readMouseMacrosButton.BorderThickness = new Thickness(1);
            _readMouseMacrosButton.Click += async delegate { await ReadMouseMacrosAsync(); };
            mouseShortcutsBody.Children.Add(_readMouseMacrosButton);
            Button mouseShortcutEditor = CreateIconActionButton("\uE70F", "宏槽与快捷键编辑", WhiteBrush, TextBrush);
            mouseShortcutEditor.Margin = new Thickness(0, 8, 0, 0);
            mouseShortcutEditor.HorizontalAlignment = HorizontalAlignment.Left;
            mouseShortcutEditor.BorderBrush = BorderColorBrush;
            mouseShortcutEditor.BorderThickness = new Thickness(1);
            mouseShortcutEditor.ToolTip = "打开宏槽编辑页；设备应用仍需通过完整备份与回读门禁";
            mouseShortcutEditor.Click += delegate { OpenMouseConfigurationWindow(2); };
            mouseShortcutsBody.Children.Add(mouseShortcutEditor);
            mouseShortcutsPage.Children.Add(CreateCard(mouseShortcutsBody));

            StackPanel mouseDpiBody = new StackPanel();
            mouseDpiBody.Children.Add(CreateCardHeading("DPI 设置", "逐档查看八档 DPI，并分别保留 X / Y 数值"));
            _editMouseDpiButton = CreateIconActionButton("\uE9D9", "编辑八档 DPI", AccentBrush, WhiteBrush);
            _editMouseDpiButton.Margin = new Thickness(0, 10, 0, 0);
            _editMouseDpiButton.HorizontalAlignment = HorizontalAlignment.Left;
            _editMouseDpiButton.ToolTip = "打开板载配置编辑器；不可识别的原始字段会保留";
            _editMouseDpiButton.Click += delegate { OpenMouseConfigurationWindow(0); };
            mouseDpiBody.Children.Add(_editMouseDpiButton);
            mouseDpiPage.Children.Add(CreateCard(mouseDpiBody));

            StackPanel mousePerformanceBody = new StackPanel();
            mousePerformanceBody.Children.Add(CreateCardHeading(
                "性能设置",
                "回报率、当前 DPI 档位与按键防抖；高级项仅在已验证的编辑流程中开放"));
            Grid mouseSettingsRows = new Grid { Margin = new Thickness(0, 10, 0, 0) };
            mouseSettingsRows.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(136) });
            mouseSettingsRows.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            for (int row = 0; row < 4; row++)
            {
                mouseSettingsRows.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            }

            _mouseReportRate = new ComboBox { MinWidth = 160, Height = 32, Margin = new Thickness(0, 4, 0, 4) };
            _mouseReportRate.Items.Add("125 Hz");
            _mouseReportRate.Items.Add("250 Hz");
            _mouseReportRate.Items.Add("500 Hz");
            _mouseReportRate.Items.Add("1000 Hz");
            _mouseReportRate.SelectedIndex = -1;
            _mouseDpiStage = new ComboBox { MinWidth = 160, Height = 32, Margin = new Thickness(0, 4, 0, 4) };
            _mouseDpiStage.SelectedIndex = -1;
            _mouseDebounce = new ComboBox { MinWidth = 160, Height = 32, Margin = new Thickness(0, 4, 0, 4) };
            foreach (int milliseconds in DragonflyR1SeMouseSettingsCodec.SupportedDebounceMilliseconds)
            {
                _mouseDebounce.Items.Add(milliseconds + " ms");
            }
            _mouseDebounce.SelectedIndex = -1;
            AddSettingsControlRow(mouseSettingsRows, 0, "回报率", _mouseReportRate);
            AddSettingsControlRow(mouseSettingsRows, 1, "当前 DPI 档位", _mouseDpiStage);
            AddSettingsControlRow(mouseSettingsRows, 2, "按键防抖", _mouseDebounce);

            TextBlock mousePerformanceNotice = new TextBlock
            {
                Text = "Motion Sync、直线修正、波纹控制、抬起高度、休眠和超远距离模式可在完整性能页编辑",
                TextWrapping = TextWrapping.Wrap,
                Foreground = MutedBrush,
                FontSize = 12,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 4, 0, 4)
            };
            AddSettingsControlRow(mouseSettingsRows, 3, "高级参数", mousePerformanceNotice);
            mousePerformanceBody.Children.Add(mouseSettingsRows);

            WrapPanel mousePerformanceActions = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
            _applyMouseSettingsButton = CreateIconActionButton("\uE73E", "应用参数", AccentBrush, WhiteBrush);
            _applyMouseSettingsButton.Margin = new Thickness(0, 0, 8, 8);
            _applyMouseSettingsButton.Click += async delegate { await ApplyMouseSettingsAsync(); };
            mousePerformanceActions.Children.Add(_applyMouseSettingsButton);
            Button advancedMouseEditor = CreateIconActionButton("\uE70F", "完整性能与休眠设置", WhiteBrush, TextBrush);
            advancedMouseEditor.Margin = new Thickness(0, 0, 8, 8);
            advancedMouseEditor.BorderBrush = BorderColorBrush;
            advancedMouseEditor.BorderThickness = new Thickness(1);
            advancedMouseEditor.Click += delegate { OpenMouseConfigurationWindow(3); };
            mousePerformanceActions.Children.Add(advancedMouseEditor);
            mousePerformanceBody.Children.Add(mousePerformanceActions);
            mousePerformancePage.Children.Add(CreateCard(mousePerformanceBody));

            StackPanel mouseParametersBody = new StackPanel();
            mouseParametersBody.Children.Add(CreateCardHeading("参数设置", "读取接口状态、设备身份与基础参数"));
            _readMouseSettingsButton = CreateIconActionButton("\uE72C", "读取设备参数", WhiteBrush, AccentBrush);
            _readMouseSettingsButton.Margin = new Thickness(0, 10, 0, 0);
            _readMouseSettingsButton.HorizontalAlignment = HorizontalAlignment.Left;
            _readMouseSettingsButton.BorderBrush = BorderColorBrush;
            _readMouseSettingsButton.BorderThickness = new Thickness(1);
            _readMouseSettingsButton.Click += async delegate { await ReadMouseSettingsAsync(); };
            mouseParametersBody.Children.Add(_readMouseSettingsButton);
            _mouseSettingsStatus = new TextBlock
            {
                Text = _mouseSettingsMessage,
                FontSize = 12,
                Foreground = MutedBrush,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 12, 0, 0)
            };
            mouseParametersBody.Children.Add(_mouseSettingsStatus);
            _mouseIdentityStatus = new TextBlock
            {
                Text = "型号身份尚未读取 · 设备回包待验证",
                FontSize = 12,
                Foreground = MutedBrush,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 5, 0, 0)
            };
            mouseParametersBody.Children.Add(_mouseIdentityStatus);
            _mouseDeviceInfoStatus = new TextBlock
            {
                Text = "固件版本与当前档案索引尚未读取",
                FontSize = 12,
                Foreground = MutedBrush,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 5, 0, 0)
            };
            mouseParametersBody.Children.Add(_mouseDeviceInfoStatus);
            mouseParametersPage.Children.Add(CreateCard(mouseParametersBody));

            StackPanel mouseProfilesBody = new StackPanel();
            mouseProfilesBody.Children.Add(CreateCardHeading("配置管理", "管理本地草稿、板载档案与完整原始备份"));
            WrapPanel mouseProfileActions = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
            Button mouseEditor = CreateIconActionButton("\uE70F", "板载档案管理", AccentBrush, WhiteBrush);
            mouseEditor.Margin = new Thickness(0, 0, 8, 8);
            mouseEditor.Click += delegate { OpenMouseConfigurationWindow(5); };
            mouseProfileActions.Children.Add(mouseEditor);
            Button mouseRecoveryButton = CreateIconActionButton("\uE777", "备份与恢复", WhiteBrush, TextBrush);
            mouseRecoveryButton.Margin = new Thickness(0, 0, 8, 8);
            mouseRecoveryButton.BorderBrush = BorderColorBrush;
            mouseRecoveryButton.BorderThickness = new Thickness(1);
            mouseRecoveryButton.Click += delegate
            {
                if (_busy) return;
                List<HidEndpoint> candidates = GetMouseCandidates();
                DragonflyR1SeConfigurationService service = new DragonflyR1SeConfigurationService(
                    _transport, Path.Combine(Environment.GetFolderPath(
                        Environment.SpecialFolder.LocalApplicationData), "PulseDrive", "backups"));
                SetBusy(true);
                try
                {
                    new AtkMouseRecoveryWindow(service,
                        _scanError == null && candidates.Count == 1 ? candidates[0] : null)
                        { Owner = this }.ShowDialog();
                }
                finally { SetBusy(false); UpdateSelectedDevice(); }
            };
            mouseProfileActions.Children.Add(mouseRecoveryButton);
            mouseProfilesBody.Children.Add(mouseProfileActions);
            mouseProfilesPage.Children.Add(CreateCard(mouseProfilesBody));

            StackPanel mouseOtherBody = new StackPanel();
            mouseOtherBody.Children.Add(CreateCardHeading("其他设置", "诊断与只读能力资料"));
            WrapPanel mouseOtherActions = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
            Button mouseFeatureCatalogButton = CreateIconActionButton(
                "\uE82D", "官方能力目录 (只读)", WhiteBrush, TextBrush);
            mouseFeatureCatalogButton.Margin = new Thickness(0, 0, 8, 8);
            mouseFeatureCatalogButton.BorderBrush = BorderColorBrush;
            mouseFeatureCatalogButton.BorderThickness = new Thickness(1);
            mouseFeatureCatalogButton.ToolTip = "只读查看 ATK HUB 官方能力与当前复刻边界";
            mouseFeatureCatalogButton.Click += delegate
            {
                new AtkOfficialFeatureCatalogWindow { Owner = this }.ShowDialog();
            };
            mouseOtherActions.Children.Add(mouseFeatureCatalogButton);
            Button mouseDiagnosticsButton = CreateIconActionButton("\uE9D9", "诊断与证据", WhiteBrush, TextBrush);
            mouseDiagnosticsButton.Margin = new Thickness(0, 0, 8, 8);
            mouseDiagnosticsButton.BorderBrush = BorderColorBrush;
            mouseDiagnosticsButton.BorderThickness = new Thickness(1);
            mouseDiagnosticsButton.Click += delegate { ShowDiagnostics(); };
            mouseOtherActions.Children.Add(mouseDiagnosticsButton);
            mouseOtherBody.Children.Add(mouseOtherActions);
            mouseOtherPage.Children.Add(CreateCard(mouseOtherBody));

            _mousePages.Add(mouseButtonsPage);
            _mousePages.Add(mouseShortcutsPage);
            _mousePages.Add(mouseDpiPage);
            _mousePages.Add(mousePerformancePage);
            _mousePages.Add(mouseParametersPage);
            _mousePages.Add(mouseProfilesPage);
            _mousePages.Add(mouseOtherPage);
            foreach (UIElement page in _mousePages)
            {
                _mouseSettingsPanel.Children.Add(page);
            }
            contentPanel.Children.Add(_mouseSettingsPanel);

            StackPanel detailsCardBody = new StackPanel();
            detailsCardBody.Children.Add(CreateCardHeading(
                "连接信息",
                "当前设备接口、枚举状态与底层通信摘要"));

            Grid details = new Grid { Margin = new Thickness(0, 6, 0, 0) };
            details.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            details.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            details.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            _connectionValue = new TextBlock { Text = "未扫描", FontSize = 13, Foreground = TextBrush };
            _interfaceValue = new TextBlock
            {
                Text = "未扫描",
                FontSize = 13,
                Foreground = TextBrush,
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
            AddDetailRow(details, 2, "状态", _footerStatus);
            detailsCardBody.Children.Add(details);
            contentPanel.Children.Add(CreateCard(detailsCardBody));

            TextBlock footer = new TextBlock
            {
                Text = "PulseDrive",
                FontSize = 11,
                Foreground = MutedBrush,
                Margin = new Thickness(0, 10, 0, 0)
            };
            Grid.SetRow(footer, 3);
            main.Children.Add(footer);

            UpdateNavigation();
            UpdateSelectedDevice();
            Closing += delegate(object sender, CancelEventArgs eventArgs)
            {
                if (_busy)
                {
                    if (CancelWiredSnapshotIfRunning())
                    {
                        eventArgs.Cancel = true;
                        return;
                    }
                    eventArgs.Cancel = true;
                    SetFooterMessage("设备操作结束后才能关闭");
                    return;
                }
                if (!_exitRequested && _desktopShell.IsAvailable)
                {
                    eventArgs.Cancel = true;
                    Hide();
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
                RefreshStartupControl();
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
                Background = WhiteBrush,
                BorderBrush = BorderColorBrush,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(18, 16, 18, 16),
                Margin = new Thickness(0, 0, 0, 14),
                Child = child
            };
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
                    buttons[i].Foreground = active ? WhiteBrush : TextBrush;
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

        private static Button CreateNavigationButton(string glyph, string text, Action action)
        {
            Grid content = new Grid();
            content.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            content.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            TextBlock icon = new TextBlock
            {
                Text = glyph,
                FontFamily = new FontFamily("Segoe MDL2 Assets"),
                FontSize = 15,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 10, 0)
            };
            Grid.SetColumn(icon, 0);
            content.Children.Add(icon);

            TextBlock label = new TextBlock
            {
                Text = text,
                TextWrapping = TextWrapping.Wrap,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(label, 1);
            content.Children.Add(label);

            Button button = new Button
            {
                Content = content,
                Background = Brushes.Transparent,
                Foreground = MutedBrush,
                BorderBrush = Brushes.Transparent,
                BorderThickness = new Thickness(1),
                HorizontalContentAlignment = HorizontalAlignment.Center,
                Padding = new Thickness(14, 6, 14, 6),
                FontSize = 12,
                MinHeight = 34,
                FontWeight = FontWeights.Medium,
                Cursor = System.Windows.Input.Cursors.Hand,
                Margin = new Thickness(5, 0, 5, 0),
                FocusVisualStyle = null
            };
            ApplyButtonTemplate(button);
            button.Click += delegate { action(); };
            return button;
        }

        private static Button CreateSectionNavigationButton(string glyph, string text, Action action)
        {
            Grid content = new Grid();
            content.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            content.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            TextBlock icon = new TextBlock
            {
                Text = glyph,
                FontFamily = new FontFamily("Segoe MDL2 Assets"),
                FontSize = 14,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 10, 0)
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

            Button button = new Button
            {
                Content = content,
                Background = Brushes.Transparent,
                Foreground = RailMutedBrush,
                BorderThickness = new Thickness(0),
                HorizontalContentAlignment = HorizontalAlignment.Left,
                Padding = new Thickness(12, 8, 10, 8),
                FontSize = 12.5,
                MinHeight = 36,
                Cursor = System.Windows.Input.Cursors.Hand,
                Margin = new Thickness(0, 1, 0, 1),
                FocusVisualStyle = null
            };
            ApplyButtonTemplate(button);
            button.Click += delegate { action(); };
            return button;
        }

        private static void ApplyButtonTemplate(Button button)
        {
            ControlTemplate template = new ControlTemplate(typeof(Button));
            FrameworkElementFactory border = new FrameworkElementFactory(typeof(Border));
            border.Name = "ButtonBorder";
            border.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
            border.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(Control.BorderBrushProperty));
            border.SetValue(Border.BorderThicknessProperty, new TemplateBindingExtension(Control.BorderThicknessProperty));
            border.SetValue(Border.CornerRadiusProperty, new CornerRadius(6));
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

            Trigger hover = new Trigger
            {
                Property = UIElement.IsMouseOverProperty,
                Value = true
            };
            hover.Setters.Add(new Setter(UIElement.OpacityProperty, 0.88, "ButtonBorder"));
            template.Triggers.Add(hover);

            Trigger pressed = new Trigger
            {
                Property = System.Windows.Controls.Primitives.ButtonBase.IsPressedProperty,
                Value = true
            };
            pressed.Setters.Add(new Setter(UIElement.OpacityProperty, 0.74, "ButtonBorder"));
            template.Triggers.Add(pressed);

            Trigger disabled = new Trigger
            {
                Property = UIElement.IsEnabledProperty,
                Value = false
            };
            disabled.Setters.Add(new Setter(UIElement.OpacityProperty, 0.50, "ButtonBorder"));
            template.Triggers.Add(disabled);

            Trigger focused = new Trigger
            {
                Property = UIElement.IsKeyboardFocusedProperty,
                Value = true
            };
            focused.Setters.Add(new Setter(Border.BorderBrushProperty, AccentBrush, "ButtonBorder"));
            focused.Setters.Add(new Setter(Border.BorderThicknessProperty, new Thickness(1), "ButtonBorder"));
            template.Triggers.Add(focused);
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
                Foreground = MutedBrush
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
                Foreground = MutedBrush,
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
                    _mouseIdentity,
                    _mouseIdentityObservationPath,
                    _mouseDeviceInfoObservation,
                    _mouseDeviceInfoObservationPath,
                    _mouseSettingsBaseline,
                    _mouseSettingsObservationPath,
                    _mouseSettingsStale,
                    _mouseSettingsMessage,
                    _keyboardSettingsBaseline,
                    _settingsObservationPath,
                    _keyboardSettingsStale,
                    _settingsObservationMessage)
                {
                    Owner = this
                };
            window.ShowDialog();
        }

        private void SelectDevice(DeviceFamily device)
        {
            _selectedDevice = device;
            UpdateNavigation();
            UpdateSelectedDevice();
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
            SetNavigationState(_mouseNavigation, _selectedDevice == DeviceFamily.DragonflyR1Se);
            SetNavigationState(_keyboardNavigation, _selectedDevice == DeviceFamily.AulaF87Pro);
            UpdateSectionNavigation();
            SetPageVisibility(
                _selectedDevice == DeviceFamily.AulaF87Pro ? _keyboardPages : _mousePages,
                _selectedDevice == DeviceFamily.AulaF87Pro ? _keyboardPageIndex : _mousePageIndex);
        }

        private static void SetNavigationState(Button button, bool selected)
        {
            button.Background = selected ? WhiteBrush : Brushes.Transparent;
            button.Foreground = selected ? TextBrush : MutedBrush;
            button.BorderBrush = selected ? BorderColorBrush : Brushes.Transparent;
            button.BorderThickness = selected ? new Thickness(1) : new Thickness(1);
        }

        private void UpdateSectionNavigation()
        {
            _sectionNavigation.Children.Clear();
            bool keyboard = _selectedDevice == DeviceFamily.AulaF87Pro;
            string[] titles = keyboard
                ? new[] { "键位与宏", "灯光与律动", "设置与配置档", "备份与恢复" }
                : new[] { "改键设置", "快捷指令", "DPI 设置", "性能设置", "参数设置", "配置管理", "其他设置" };
            string[] glyphs = keyboard
                ? new[] { "\uE765", "\uE793", "\uE713", "\uE777" }
                : new[] { "\uE70F", "\uE7B8", "\uE9D9", "\uE945", "\uE713", "\uE8F1", "\uE82D" };
            int selectedIndex = keyboard ? _keyboardPageIndex : _mousePageIndex;

            for (int i = 0; i < titles.Length; i++)
            {
                int index = i;
                Button item = CreateSectionNavigationButton(glyphs[i], titles[i], delegate
                {
                    if (keyboard)
                    {
                        _keyboardPageIndex = index;
                    }
                    else
                    {
                        _mousePageIndex = index;
                    }
                    SetPageVisibility(keyboard ? _keyboardPages : _mousePages, index);
                    UpdateSectionNavigation();
                });
                SetSectionNavigationState(item, i == selectedIndex);
                _sectionNavigation.Children.Add(item);
            }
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
            button.Background = selected ? Brush("#D5D7DD") : Brushes.Transparent;
            button.Foreground = selected ? TextBrush : RailMutedBrush;
        }

        private void UpdateSelectedDevice()
        {
            _desktopShell.UpdateBattery(_mouseObservation, _keyboardObservation);
            bool keyboard = _selectedDevice == DeviceFamily.AulaF87Pro;
            List<HidEndpoint> candidates = keyboard ? GetKeyboardCandidates() : GetMouseBatteryCandidates();
            List<HidEndpoint> wiredKeyboardEvidence = keyboard
                ? GetWiredKeyboardEvidenceCandidates()
                : new List<HidEndpoint>();
            List<HidEndpoint> wiredFeatureCandidates = keyboard
                ? GetWiredKeyboardFeatureCandidates()
                : new List<HidEndpoint>();
            List<HidEndpoint> mouseSettingsCandidates = GetMouseCandidates();
            _pageTitle.Text = keyboard ? "狼蛛 AULA F87 Pro" : "ATK / VXE R1 SE+ 长续航版";
            _pageSubtitle.Text = keyboard
                ? "USB 有线 · KEY / FN1 · 灯光与无线设置"
                : "按键 · DPI · 性能 · 板载配置";
            _previewDeviceName.Text = keyboard ? "AULA F87 Pro" : "ATK / VXE R1 SE+";
            _deviceArtwork.IsKeyboard = keyboard;
            _deviceArtwork.InvalidateVisual();
            _readBatteryButton.Visibility = Visibility.Visible;
            _readSettingsButton.Visibility = keyboard ? Visibility.Visible : Visibility.Collapsed;
            _readWiredSnapshotButton.Visibility =
                keyboard ? Visibility.Visible : Visibility.Collapsed;
            _wiredColorsButton.Visibility = keyboard ? Visibility.Visible : Visibility.Collapsed;
            _wiredColorsButton.IsEnabled = keyboard && !_busy && _scanError == null &&
                wiredFeatureCandidates.Count == 1;
            _settingsInfo.Visibility = keyboard ? Visibility.Visible : Visibility.Collapsed;
            _keyboardSettingsPanel.Visibility = keyboard ? Visibility.Visible : Visibility.Collapsed;
            _mouseSettingsPanel.Visibility = keyboard ? Visibility.Collapsed : Visibility.Visible;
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
            _keyboardSettingsStatus.Foreground = _keyboardSettingsStale
                ? WarningBrush
                : _keyboardControlMessage.StartsWith("候选参数已读取", StringComparison.Ordinal) ||
                  _keyboardControlMessage.StartsWith("候选参数已应用", StringComparison.Ordinal)
                    ? AccentBrush
                    : MutedBrush;
            _readMouseSettingsButton.IsEnabled =
                !keyboard && !_busy && _scanError == null && candidates.Count == 1;
            _readMouseSettingsButton.ToolTip = _busy
                ? "设备操作进行中"
                : _scanError != null
                    ? "扫描失败，请刷新设备后再读取"
                    : candidates.Count == 0
                        ? "未发现候选接口，请连接设备并刷新"
                        : candidates.Count > 1
                            ? "发现多个候选接口，为避免选错设备已禁用读取"
                            : "读取回报率、当前 DPI 档位和防抖参数";
            bool mouseBaselineMatches =
                _mouseSettingsBaseline != null &&
                !_mouseSettingsStale &&
                mouseSettingsCandidates.Count == 1 &&
                String.Equals(
                    _mouseSettingsObservationPath,
                    mouseSettingsCandidates[0].DevicePath,
                    StringComparison.OrdinalIgnoreCase);
            bool mouseIdentityMatches =
                _mouseIdentity != null &&
                DragonflyR1SeIdentityCodec.IsSupportedSettingsIdentity(_mouseIdentity) &&
                mouseSettingsCandidates.Count == 1 &&
                String.Equals(
                    _mouseIdentityObservationPath,
                    mouseSettingsCandidates[0].DevicePath,
                    StringComparison.OrdinalIgnoreCase);
            bool mouseMacroEndpointMatches =
                mouseIdentityMatches &&
                DragonflyR1SeIdentityCodec.IsSupportedSettingsIdentity(_mouseIdentity) &&
                mouseSettingsCandidates.Count == 1 &&
                mouseSettingsCandidates[0].ProductId == 0xF58F;
            _editMouseDpiButton.IsEnabled = !keyboard && !_busy;
            _editMouseDpiButton.ToolTip = "打开完整板载编辑器，配置八档 DPI 与独立 X/Y";
            _readMouseMacrosButton.IsEnabled =
                !keyboard && !_busy && _scanError == null && mouseMacroEndpointMatches;
            _readMouseMacrosButton.ToolTip = _busy
                ? "设备操作进行中"
                : _scanError != null
                    ? "扫描失败，请刷新设备后再读取"
                    : mouseSettingsCandidates.Count != 1
                        ? "需要唯一匹配的 ATK 接口"
                        : mouseSettingsCandidates[0].ProductId != 0xF58F
                            ? "当前官方 getter 仅映射到 F58F 有线候选接口；无线映射待确认"
                            : !mouseIdentityMatches
                                ? "请先读取设备参数并确认 R1 SE 型号候选"
                                : "读取七个宏槽的原始动作；默认仅显示，导出需在查看器中再次确认，不写入";
            bool mouseWritePathVerified = mouseSettingsCandidates.Count == 1 &&
                DragonflyR1SeConfigurationService.CanUseWiredTransaction(mouseSettingsCandidates[0]);
            bool mouseSettingsEditable = mouseBaselineMatches && mouseIdentityMatches &&
                mouseWritePathVerified;
            _mouseReportRate.IsEnabled = mouseSettingsEditable && !_busy;
            _mouseDpiStage.IsEnabled = mouseSettingsEditable && !_busy;
            _mouseDebounce.IsEnabled = mouseSettingsEditable && !_busy;
            _applyMouseSettingsButton.IsEnabled =
                mouseSettingsEditable &&
                !_busy &&
                _mouseReportRate.SelectedIndex >= 0 &&
                _mouseDpiStage.SelectedIndex >= 0 &&
                _mouseDebounce.SelectedIndex >= 0;
            _applyMouseSettingsButton.ToolTip = !mouseWritePathVerified
                ? "当前鼠标接口、设备回读与恢复路径尚未确认，设备写入已关闭"
                : _mouseSettingsStale
                ? "设备参数已过期，请重新读取后再应用"
                : mouseSettingsEditable
                    ? "写入前会复核设备参数，并在本地保存恢复备份"
                    : mouseBaselineMatches
                    ? "当前接口未匹配 R1 SE / R1 SE+ 候选身份，设置写入已禁用"
                        : "请先从唯一匹配接口读取设备参数";
            _mouseSettingsStatus.Text = _mouseSettingsStale && _mouseSettingsBaseline != null
                ? "上次读取已过期 · " + _mouseSettingsMessage
                : _mouseSettingsMessage;
            _mouseSettingsStatus.Foreground = _mouseSettingsStale
                ? WarningBrush
                : _mouseSettingsMessage.StartsWith("参数已读取", StringComparison.Ordinal) ||
                  _mouseSettingsMessage.StartsWith("参数已应用", StringComparison.Ordinal)
                    ? AccentBrush
                    : MutedBrush;
            _deviceStatus.Text = CandidateStatus(candidates.Count);
            _deviceStatus.Foreground = candidates.Count > 0 ? AccentBrush : MutedBrush;
            if (keyboard && wiredFeatureCandidates.Count == 1)
            {
                _deviceStatus.Text = candidates.Count == 1
                    ? "USB 有线已就绪 · 2.4G 接收器待机"
                    : "已发现 USB 有线接口";
                _deviceStatus.Foreground = AccentBrush;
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
                _batteryValue.Text = "--%";
                _batteryValue.Foreground = TextBrush;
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
                if (_mouseSettingsObservationPath != null &&
                    !GetMouseCandidates().Any(delegate(HidEndpoint endpoint)
                    {
                        return String.Equals(
                            endpoint.DevicePath,
                            _mouseSettingsObservationPath,
                            StringComparison.OrdinalIgnoreCase);
                    }))
                {
                    MarkMouseSettingsStale("扫描结果中已不存在原接口");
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
                MarkMouseSettingsStale("扫描失败，设备状态未确认");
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
            _keyboardSettingsStatus.Foreground = MutedBrush;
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
            color = null;
            string value = _keyboardColor.Text == null
                ? String.Empty
                : _keyboardColor.Text.Trim();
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
                    _keyboardProfileStatus.Foreground = MutedBrush;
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
                _keyboardProfileStatus.Foreground = warning ? WarningBrush : AccentBrush;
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
                Background = WhiteBrush,
                ShowInTaskbar = false
            };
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
            Button accept = CreateProfileButton("确定", AccentBrush, WhiteBrush);
            accept.IsDefault = true;
            accept.Click += delegate { prompt.DialogResult = true; };
            Button cancel = CreateProfileButton("取消", WhiteBrush, TextBrush);
            cancel.Margin = new Thickness(8, 0, 0, 0);
            cancel.IsCancel = true;
            buttons.Children.Add(accept);
            buttons.Children.Add(cancel);
            Grid.SetRow(buttons, 2);
            layout.Children.Add(buttons);
            prompt.Content = layout;
            prompt.Loaded += delegate
            {
                input.Focus();
                input.SelectAll();
            };
            return prompt.ShowDialog() == true ? input.Text : null;
        }

        private async System.Threading.Tasks.Task ReadMouseSettingsAsync()
        {
            List<HidEndpoint> candidates = GetMouseCandidates();
            if (_busy || candidates.Count != 1 || _scanError != null)
            {
                return;
            }

            HidEndpoint endpoint = candidates[0];
            _mouseSettingsObservationPath = endpoint.DevicePath;
            _mouseSettingsStale = false;
            _mouseSettingsBaseline = null;
            _mouseIdentity = null;
            _mouseIdentityObservationPath = null;
            _mouseDeviceInfoObservation = null;
            _mouseDeviceInfoObservationPath = null;
            _mouseSettingsMessage = "正在读取参数";
            _mouseIdentityStatus.Text = "正在读取只读型号身份";
            _mouseIdentityStatus.Foreground = MutedBrush;
            _mouseDeviceInfoStatus.Text = "正在读取固件版本与当前档案索引";
            _mouseDeviceInfoStatus.Foreground = MutedBrush;
            SetFooterMessage("正在读取鼠标参数");
            SetBusy(true);
            try
            {
                try
                {
                    DragonflyR1SeDeviceIdentity identity = await _mouseSettings.ReadIdentityAsync(
                        endpoint,
                        TimeSpan.FromMilliseconds(1500),
                        CancellationToken.None);
                    _mouseIdentity = identity;
                    _mouseIdentityObservationPath = endpoint.DevicePath;
                    _mouseIdentityStatus.Text = FormatMouseIdentity(identity);
                    _mouseIdentityStatus.Foreground = identity.Model == DragonflyR1SeModel.R1Se
                        ? WarningBrush
                        : MutedBrush;
                }
                catch (Exception identityError)
                {
                    _mouseIdentityStatus.Text =
                        "型号身份未确认 · " + identityError.GetType().Name +
                        " · " + identityError.Message +
                        " · 参数可读取，写入保持禁用";
                    _mouseIdentityStatus.Foreground = MutedBrush;
                }

                try
                {
                    DragonflyR1SeDeviceInfo info = await _mouseDeviceInfo.ReadAsync(
                        endpoint,
                        TimeSpan.FromSeconds(3),
                        CancellationToken.None);
                    _mouseDeviceInfoObservation = info;
                    _mouseDeviceInfoObservationPath = endpoint.DevicePath;
                    _mouseDeviceInfoStatus.Text = String.Format(
                        "只读信息 · 固件 {0} · 当前档案索引 0x{1:X2}（原始值） · " +
                        "版本状态 0x{2:X2} · 档案状态 0x{3:X2}（均为原始值）",
                        info.FirmwareVersion,
                        info.CurrentConfigIndex,
                        info.FirmwareRawStatusCode,
                        info.CurrentConfigRawStatusCode);
                    _mouseDeviceInfoStatus.Foreground = AccentBrush;
                }
                catch (Exception infoError)
                {
                    _mouseDeviceInfoStatus.Text =
                        "固件/档案信息未读取 · " + infoError.GetType().Name +
                        " · " + infoError.Message;
                    _mouseDeviceInfoStatus.Foreground = MutedBrush;
                }

                DragonflyR1SeMouseSettings settings = await _mouseSettings.ReadAsync(
                    endpoint,
                    TimeSpan.FromSeconds(8),
                    CancellationToken.None);
                _mouseSettingsBaseline = settings;
                _mouseSettingsMessage = String.Format(
                    "参数已读取 · {0:HH:mm:ss}",
                    DateTimeOffset.Now);
                PopulateMouseSettings(settings);
                SetFooterMessage("鼠标参数读取完成");
            }
            catch (Exception error)
            {
                _mouseSettingsBaseline = null;
                _mouseSettingsStale = true;
                _mouseSettingsMessage =
                    "读取失败 · " + error.GetType().Name + " · " + error.Message;
                SetFooterMessage("鼠标参数读取失败");
            }
            finally
            {
                SetBusy(false);
                UpdateSelectedDevice();
            }
        }

        private static string FormatMouseIdentity(DragonflyR1SeDeviceIdentity identity)
        {
            string ids = String.Format(
                "CID {0:X2} / MID {1:X2}",
                identity.Cid,
                identity.Mid);
            switch (identity.Model)
            {
                case DragonflyR1SeModel.R1Se:
                    return "R1 SE · " + ids + " · 当前接口身份已读取";
                case DragonflyR1SeModel.R1SePlus:
                    return "R1 SE+ 长续航版 · " + ids + " · 当前接口身份已读取";
                default:
                    return "设备身份未知 · " + ids +
                        " · 不据此开放型号专属功能";
            }
        }

        private async System.Threading.Tasks.Task ReadMouseMacrosAsync()
        {
            List<HidEndpoint> candidates = GetMouseCandidates();
            if (_busy ||
                _scanError != null ||
                candidates.Count != 1 ||
                candidates[0].ProductId != 0xF58F ||
                !DragonflyR1SeIdentityCodec.IsSupportedSettingsIdentity(_mouseIdentity) ||
                !String.Equals(
                    _mouseIdentityObservationPath,
                    candidates[0].DevicePath,
                    StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            MessageBoxResult confirmation = MessageBox.Show(
                this,
                "读取会查看当前鼠标七个宏槽中的原始动作数据，可能包含个人按键配置。默认只在内存中显示；查看器提供需再次确认的本机只读快照导出，不支持导入、执行或写回设备。该读取路径尚未在目标鼠标真机验证。继续读取？",
                "确认只读宏槽",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning);
            if (confirmation != MessageBoxResult.Yes)
            {
                return;
            }

            HidEndpoint endpoint = candidates[0];
            SetFooterMessage("正在读取 ATK 宏槽候选数据");
            SetBusy(true);
            DragonflyR1SeMouseMacroObservation observation;
            try
            {
                observation = await _mouseMacroReader.ReadObservationAsync(
                    endpoint,
                    TimeSpan.FromSeconds(60),
                    CancellationToken.None);
            }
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
                return;
            }
            finally
            {
                SetBusy(false);
                UpdateSelectedDevice();
            }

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

        private void OpenMouseConfigurationWindow(int initialTabIndex = 0)
        {
            if (_busy) return;
            List<HidEndpoint> candidates = GetMouseCandidates();
            HidEndpoint endpoint = _scanError == null && candidates.Count == 1 ? candidates[0] : null;
            DragonflyR1SeConfigurationService service = new DragonflyR1SeConfigurationService(_transport,
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PulseDrive", "backups"));
            SetBusy(true);
            try
            {
                new AtkProfileWindow(service, endpoint)
                {
                    Owner = this,
                    LoadOnOpen = endpoint != null,
                    InitialTabIndex = initialTabIndex
                }.ShowDialog();
                _mouseSettingsBaseline = null;
                _mouseSettingsStale = true;
                _mouseSettingsMessage = "板载配置查看结束，请刷新设备参数";
                SetFooterMessage("板载配置编辑器已关闭");
            }
            finally
            {
                SetBusy(false);
                UpdateSelectedDevice();
            }
        }

        private async System.Threading.Tasks.Task ApplyMouseSettingsAsync()
        {
            List<HidEndpoint> candidates = GetMouseCandidates();
            if (_busy ||
                candidates.Count != 1 ||
                _mouseSettingsBaseline == null ||
                _mouseSettingsStale ||
                _mouseIdentity == null ||
                !DragonflyR1SeIdentityCodec.IsSupportedSettingsIdentity(_mouseIdentity) ||
                !String.Equals(
                    _mouseIdentityObservationPath,
                    candidates[0].DevicePath,
                    StringComparison.OrdinalIgnoreCase) ||
                _mouseReportRate.SelectedIndex < 0 ||
                _mouseDpiStage.SelectedIndex < 0 ||
                _mouseDebounce.SelectedIndex < 0)
            {
                return;
            }

            MessageBoxResult confirmation = MessageBox.Show(
                this,
                "这会修改鼠标板载参数。写入前会保存本地备份；如果设备未响应，可能需要重新读取或手动恢复。继续应用？",
                "确认应用鼠标参数",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning);
            if (confirmation != MessageBoxResult.Yes)
            {
                return;
            }

            int[] rates = new int[] { 125, 250, 500, 1000 };
            int rate = rates[_mouseReportRate.SelectedIndex];
            int stage = _mouseDpiStage.SelectedIndex + 1;
            int debounce = DragonflyR1SeMouseSettingsCodec.SupportedDebounceMilliseconds[
                _mouseDebounce.SelectedIndex];
            SetFooterMessage("正在应用鼠标参数");
            SetBusy(true);
            try
            {
                DragonflyR1SeConfigurationService service = new DragonflyR1SeConfigurationService(_transport,
                    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PulseDrive", "backups"));
                TimeSpan limit = TimeSpan.FromMinutes(2);
                DragonflyR1SeRawBackup raw = await service.ReadCompleteAsync(candidates[0], limit, CancellationToken.None);
                if (!raw.CopyRegion(0).SequenceEqual(_mouseSettingsBaseline.CopyMainBlock()) ||
                    !raw.CopyRegion(0xA9).SequenceEqual(_mouseSettingsBaseline.CopyPerformanceBlock()) ||
                    raw.Identity.Cid != _mouseIdentity.Cid || raw.Identity.Mid != _mouseIdentity.Mid)
                    throw new InvalidOperationException("设备或设置已改变，请重新读取。");
                DragonflyR1SeConfigurationDraft draft = new DragonflyR1SeConfigurationDraft(raw);
                draft.SetReportRate(rate);
                draft.SetCurrentStage(stage);
                draft.SetDebounce(debounce);
                DragonflyR1SeConfigurationResult result = await service.ApplyAsync(candidates[0], draft, limit, CancellationToken.None);
                _mouseSettingsStale = result.Changed;
                _mouseSettingsMessage = result.Changed
                    ? "参数已应用 · 本地备份 " + result.BackupPath
                    : "参数与当前值相同 · 未写入或生成备份";
                SetFooterMessage(result.Changed
                    ? "鼠标参数已读回验证"
                    : "鼠标设置未变化，未执行写入");
            }
            catch (DragonflyR1SeConfigurationException error)
            {
                _mouseSettingsBaseline = null;
                _mouseSettingsStale = true;
                _mouseSettingsMessage = error.RollbackComplete
                    ? "应用失败 · 已尝试回滚 · 备份：" + error.BackupPath
                    : "应用失败 · 可能部分生效 · 备份：" + error.BackupPath;
                SetFooterMessage(error.RollbackComplete
                    ? "写入失败，已尝试回滚"
                    : "写入失败，可能部分生效");
            }
            catch (Exception error)
            {
                _mouseSettingsBaseline = null;
                _mouseSettingsStale = true;
                _mouseSettingsMessage = "应用失败 · " + error.Message;
                SetFooterMessage("鼠标参数应用失败");
            }
            finally
            {
                SetBusy(false);
                UpdateSelectedDevice();
            }
        }

        private void PopulateMouseSettings(DragonflyR1SeMouseSettings settings)
        {
            int[] rates = new int[] { 125, 250, 500, 1000 };
            _mouseReportRate.SelectedIndex = Array.IndexOf(rates, settings.ReportRateHertz);
            _mouseDpiStage.Items.Clear();
            for (int stage = 1; stage <= settings.DpiStageCount; stage++)
            {
                _mouseDpiStage.Items.Add("第 " + stage + " 档");
            }
            _mouseDpiStage.SelectedIndex = settings.CurrentDpiStage - 1;
            _mouseDebounce.SelectedIndex =
                DragonflyR1SeMouseSettingsCodec.SupportedDebounceMilliseconds.IndexOf(settings.DebounceMilliseconds);
            _mouseDebounce.ToolTip = _mouseDebounce.SelectedIndex < 0
                ? "设备原始防抖值：" + settings.DebounceMilliseconds + " ms"
                : null;
        }

        private void MarkMouseSettingsStale(string reason)
        {
            if (_mouseSettingsBaseline == null)
            {
                return;
            }

            _mouseSettingsStale = true;
            _mouseSettingsMessage = reason;
        }

        private void ShowBattery(BatteryObservation observation)
        {
            if (observation.Freshness == BatteryFreshness.Fresh)
            {
                _batteryValue.Text = observation.Percent.Value + "%";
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
                    : "--%";
                _batteryValue.Foreground = MutedBrush;
                _batteryStatus.Text = "已过期 · 上次读取 " +
                    observation.ObservedAtUtc.ToLocalTime().ToString("HH:mm:ss");
                _batteryStatus.Foreground = WarningBrush;
            }
            else
            {
                _batteryValue.Text = "--%";
                _batteryValue.Foreground = TextBrush;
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
            _refreshButton.IsEnabled = !busy;
            UpdateSelectedDevice();
        }

        private void RefreshStartupControl()
        {
            try
            {
                string registeredCommand = _startupRegistration.RegisteredCommand;
                _updatingStartupUi = true;
                _startupCheckBox.IsChecked = !String.IsNullOrWhiteSpace(registeredCommand);
                if (String.IsNullOrWhiteSpace(registeredCommand))
                {
                    _startupPathStatus.Text = "当前用户未启用";
                    _startupPathStatus.ToolTip = null;
                }
                else
                {
                    string currentExecutable;
                    using (Process process = Process.GetCurrentProcess())
                    {
                        currentExecutable = process.MainModule.FileName;
                    }
                    bool currentPath = _startupRegistration.IsEnabledFor(currentExecutable);
                    _startupPathStatus.Text = currentPath
                        ? "启动路径：" + registeredCommand
                        : "启动项指向其他路径：" + registeredCommand;
                    _startupPathStatus.ToolTip = registeredCommand;
                }
            }
            catch (Exception error)
            {
                _updatingStartupUi = true;
                _startupCheckBox.IsEnabled = false;
                _startupPathStatus.Text = "无法读取启动设置";
                _startupPathStatus.ToolTip = error.Message;
            }
            finally
            {
                _updatingStartupUi = false;
            }
        }

        private void SetStartupEnabled(bool enabled)
        {
            if (_updatingStartupUi)
            {
                return;
            }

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

                RefreshStartupControl();
                SetFooterMessage(enabled ? "已启用 PulseDrive 开机启动" : "已关闭 PulseDrive 开机启动");
            }
            catch (Exception error)
            {
                _updatingStartupUi = true;
                _startupCheckBox.IsChecked = !enabled;
                _updatingStartupUi = false;
                _startupPathStatus.Text = "设置启动项失败";
                _startupPathStatus.ToolTip = error.Message;
                SetFooterMessage("开机启动设置失败 · " + error.Message);
            }
        }

        private void SetFooterMessage(string message)
        {
            _footerMessage = message ?? String.Empty;
            _footerStatus.Text = _footerMessage;
            _footerStatus.ToolTip = _footerMessage;
        }

        private sealed class DevicePreviewElement : Grid
        {
            private static readonly Brush ShellBrush = Brush("#C8CBD2");
            private static readonly Brush ShellLightBrush = Brush("#E0E2E7");
            private static readonly Brush KeyBrush = Brush("#F4F5F7");
            private static readonly Brush DetailBrush = Brush("#8B9099");
            private static readonly Brush AccentDetailBrush = Brush("#D86F2A");
            private readonly Canvas _mouseCanvas;
            private readonly Canvas _keyboardCanvas;

            public bool IsKeyboard
            {
                get { return _keyboardCanvas.Visibility == Visibility.Visible; }
                set
                {
                    _keyboardCanvas.Visibility = value ? Visibility.Visible : Visibility.Collapsed;
                    _mouseCanvas.Visibility = value ? Visibility.Collapsed : Visibility.Visible;
                }
            }

            public DevicePreviewElement()
            {
                Width = 290;
                Height = 350;
                _mouseCanvas = new Canvas
                {
                    Width = 290,
                    Height = 350,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                };
                _keyboardCanvas = new Canvas
                {
                    Width = 290,
                    Height = 350,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                    Visibility = Visibility.Collapsed
                };
                BuildMouse();
                BuildKeyboard();
                Children.Add(_mouseCanvas);
                Children.Add(_keyboardCanvas);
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
                AddAt(_keyboardCanvas, new EllipseShape
                {
                    Width = 264,
                    Height = 30,
                    Fill = Brush("#D9DBE0")
                }, 13, 248);
                AddAt(_keyboardCanvas, new Border
                {
                    Width = 266,
                    Height = 174,
                    Background = ShellBrush,
                    BorderBrush = Brush("#9DA2AB"),
                    BorderThickness = new Thickness(2),
                    CornerRadius = new CornerRadius(13)
                }, 12, 70);
                AddAt(_keyboardCanvas, new Border
                {
                    Width = 250,
                    Height = 158,
                    Background = ShellLightBrush,
                    CornerRadius = new CornerRadius(9)
                }, 20, 78);

                const double keyWidth = 11;
                const double keyHeight = 19;
                const double gapX = 4;
                const double gapY = 5;
                for (int row = 0; row < 5; row++)
                {
                    for (int column = 0; column < 16; column++)
                    {
                        double x = 26 + column * (keyWidth + gapX);
                        double y = 89 + row * (keyHeight + gapY);
                        if (x + keyWidth > 264) continue;
                        AddAt(_keyboardCanvas, new Border
                        {
                            Width = keyWidth,
                            Height = keyHeight,
                            Background = row == 4 && column == 7 ? AccentDetailBrush : KeyBrush,
                            BorderBrush = Brush("#AEB2BA"),
                            BorderThickness = new Thickness(0.8),
                            CornerRadius = new CornerRadius(2)
                        }, x, y);
                    }
                }
                AddAt(_keyboardCanvas, new Border
                {
                    Width = 68,
                    Height = 14,
                    Background = KeyBrush,
                    BorderBrush = Brush("#AEB2BA"),
                    BorderThickness = new Thickness(0.8),
                    CornerRadius = new CornerRadius(2)
                }, 111, 209);
                AddAt(_keyboardCanvas, new LineShape
                {
                    X1 = 18,
                    Y1 = 252,
                    X2 = 272,
                    Y2 = 252,
                    Stroke = Brush("#AEB2BA"),
                    StrokeThickness = 0.8
                }, 0, 0);
            }

            private static void AddAt(Canvas canvas, UIElement child, double left, double top)
            {
                Canvas.SetLeft(child, left);
                Canvas.SetTop(child, top);
                canvas.Children.Add(child);
            }
        }
    }
}
