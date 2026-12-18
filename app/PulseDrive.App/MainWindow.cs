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
        private static readonly Brush WindowBrush = Brush("#F3F6F4");
        private static readonly Brush WhiteBrush = Brush("#FFFFFF");
        private static readonly Brush TextBrush = Brush("#1E2924");
        private static readonly Brush MutedBrush = Brush("#66736C");
        private static readonly Brush BorderColorBrush = Brush("#DCE4DF");
        private static readonly Brush AccentBrush = Brush("#16845B");
        private static readonly Brush AccentSoftBrush = Brush("#E1F1E9");
        private static readonly Brush RailBrush = Brush("#18251F");
        private static readonly Brush RailMutedBrush = Brush("#AAB8B0");
        private static readonly Brush WarningBrush = Brush("#9A5C13");

        private readonly WindowsHidTransport _transport = new WindowsHidTransport();
        private readonly StartupRegistration _startupRegistration = new StartupRegistration();
        private readonly DragonflyR1SeBatteryReader _mouseBattery;
        private readonly DragonflyR1SeDeviceInfoReader _mouseDeviceInfo;
        private readonly DragonflyR1SeMouseMacroReader _mouseMacroReader;
        private readonly F87ProWirelessBatteryReader _keyboardBattery;
        private readonly F87ProWirelessControlService _keyboardControl;
        private readonly F87ProWiredReadService _keyboardWiredRead;
        private readonly F87ProfileLibrary _keyboardProfiles;
        private readonly DragonflyR1SeMouseSettingsService _mouseSettings;
        private readonly DragonflyR1SeMouseDpiSettingsService _mouseDpiSettings;
        private readonly DesktopShellController _desktopShell;
        private readonly DispatcherTimer _batteryRefreshTimer;
        private readonly Button _mouseNavigation;
        private readonly Button _keyboardNavigation;
        private readonly Button _refreshButton;
        private readonly Button _readBatteryButton;
        private readonly Button _readSettingsButton;
        private readonly Button _readWiredSnapshotButton;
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
        private readonly StackPanel _keyboardSettingsPanel;
        private readonly StackPanel _mouseSettingsPanel;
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
        private DeviceFamily _selectedDevice = DeviceFamily.AulaF87Pro;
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
            _mouseDpiSettings = new DragonflyR1SeMouseDpiSettingsService(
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
            Width = 1060;
            Height = 720;
            MinWidth = 860;
            MinHeight = 580;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Background = WindowBrush;
            FontFamily = new FontFamily("Segoe UI");
            Foreground = TextBrush;

            Grid root = new Grid();
            root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(224) });
            root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            Content = root;

            Grid rail = new Grid { Background = RailBrush };
            rail.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            rail.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            rail.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            rail.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            Grid.SetColumn(rail, 0);
            root.Children.Add(rail);

            TextBlock brand = new TextBlock
            {
                Text = "PulseDrive",
                FontSize = 20,
                FontWeight = FontWeights.SemiBold,
                Foreground = WhiteBrush,
                Margin = new Thickness(24, 24, 18, 28)
            };
            Grid.SetRow(brand, 0);
            rail.Children.Add(brand);

            TextBlock devicesHeading = new TextBlock
            {
                Text = "设备",
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                Foreground = RailMutedBrush,
                Margin = new Thickness(24, 0, 18, 10)
            };
            Grid.SetRow(devicesHeading, 1);
            rail.Children.Add(devicesHeading);

            StackPanel deviceNavigation = new StackPanel { Margin = new Thickness(12, 0, 12, 0) };
            Grid.SetRow(deviceNavigation, 2);
            rail.Children.Add(deviceNavigation);

            _mouseNavigation = CreateNavigationButton("ATK 蜻蜓 R1 SE 长续航版", delegate
            {
                SelectDevice(DeviceFamily.DragonflyR1Se);
            });
            _keyboardNavigation = CreateNavigationButton("狼蛛 AULA F87 Pro", delegate
            {
                SelectDevice(DeviceFamily.AulaF87Pro);
            });
            deviceNavigation.Children.Add(_mouseNavigation);
            deviceNavigation.Children.Add(_keyboardNavigation);

            StackPanel startupPanel = new StackPanel
            {
                VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(20, 0, 18, 20)
            };
            _startupCheckBox = new CheckBox
            {
                Content = new TextBlock
                {
                    Text = "登录 Windows 时启动 PulseDrive",
                    TextWrapping = TextWrapping.Wrap,
                    Foreground = WhiteBrush
                },
                Foreground = WhiteBrush,
                FontSize = 12,
                ToolTip = "仅修改当前 Windows 用户的 PulseDrive 启动项"
            };
            _startupCheckBox.Checked += delegate { SetStartupEnabled(true); };
            _startupCheckBox.Unchecked += delegate { SetStartupEnabled(false); };
            startupPanel.Children.Add(_startupCheckBox);
            _startupPathStatus = new TextBlock
            {
                Text = "未启用",
                FontSize = 10,
                Foreground = RailMutedBrush,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Margin = new Thickness(20, 6, 0, 0)
            };
            startupPanel.Children.Add(_startupPathStatus);
            Grid.SetRow(startupPanel, 3);
            rail.Children.Add(startupPanel);

            Grid main = new Grid { Margin = new Thickness(30, 24, 30, 18) };
            main.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            main.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            main.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            main.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            Grid.SetColumn(main, 1);
            root.Children.Add(main);

            Grid header = new Grid { Margin = new Thickness(0, 0, 0, 22) };
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            Grid.SetRow(header, 0);
            main.Children.Add(header);

            StackPanel heading = new StackPanel();
            _pageTitle = new TextBlock
            {
                Text = "狼蛛 AULA F87 Pro",
                FontSize = 25,
                FontWeight = FontWeights.SemiBold,
                Foreground = TextBrush
            };
            heading.Children.Add(_pageTitle);
            _pageSubtitle = new TextBlock
            {
                Text = "无线接收器状态与只读配置快照",
                FontSize = 13,
                Foreground = MutedBrush,
                Margin = new Thickness(0, 5, 0, 0)
            };
            heading.Children.Add(_pageSubtitle);
            Grid.SetColumn(heading, 0);
            header.Children.Add(heading);

            StackPanel headerActions = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Top
            };
            _refreshButton = CreateActionButton("刷新设备", AccentBrush, WhiteBrush);
            _refreshButton.Margin = new Thickness(12, 2, 0, 0);
            _refreshButton.Click += async delegate { await RefreshDevicesAsync(); };
            headerActions.Children.Add(_refreshButton);
            Button diagnosticsButton = CreateActionButton(
                "诊断与证据",
                WhiteBrush,
                AccentBrush);
            diagnosticsButton.Margin = new Thickness(8, 2, 0, 0);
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
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(16, 12, 16, 12),
                Margin = new Thickness(0, 0, 0, 20)
            };
            Grid statusGrid = new Grid();
            statusGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            statusGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            _deviceStatus = new TextBlock
            {
                Text = "尚未扫描",
                FontSize = 14,
                FontWeight = FontWeights.SemiBold,
                VerticalAlignment = VerticalAlignment.Center
            };
            statusGrid.Children.Add(_deviceStatus);
            _updatedValue = new TextBlock
            {
                Text = "未扫描",
                FontSize = 12,
                Foreground = MutedBrush,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(_updatedValue, 1);
            statusGrid.Children.Add(_updatedValue);
            statusRow.Child = statusGrid;
            Grid.SetRow(statusRow, 1);
            main.Children.Add(statusRow);

            StackPanel contentPanel = new StackPanel();
            ScrollViewer content = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Content = contentPanel
            };
            Grid.SetRow(content, 2);
            main.Children.Add(content);

            Grid batteryPanel = new Grid { Margin = new Thickness(0, 4, 0, 24) };
            batteryPanel.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            batteryPanel.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            StackPanel batteryInfo = new StackPanel();
            TextBlock batteryLabel = new TextBlock
            {
                Text = "电量",
                FontSize = 13,
                Foreground = MutedBrush
            };
            batteryInfo.Children.Add(batteryLabel);
            _batteryValue = new TextBlock
            {
                Text = "--%",
                FontSize = 48,
                FontWeight = FontWeights.SemiBold,
                Foreground = TextBrush,
                Margin = new Thickness(0, 8, 0, 0)
            };
            batteryInfo.Children.Add(_batteryValue);
            _batteryStatus = new TextBlock
            {
                Text = "尚未读取",
                FontSize = 13,
                Foreground = MutedBrush,
                Margin = new Thickness(0, 2, 0, 0)
            };
            batteryInfo.Children.Add(_batteryStatus);
            Grid.SetColumn(batteryInfo, 0);
            batteryPanel.Children.Add(batteryInfo);

            StackPanel readActions = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };
            _readBatteryButton = CreateActionButton("读取电量", AccentSoftBrush, AccentBrush);
            _readBatteryButton.VerticalAlignment = VerticalAlignment.Center;
            _readBatteryButton.Click += async delegate { await ReadSelectedBatteryAsync(); };
            readActions.Children.Add(_readBatteryButton);

            _readSettingsButton = CreateActionButton("读取键盘设置", WhiteBrush, AccentBrush);
            _readSettingsButton.Margin = new Thickness(8, 0, 0, 0);
            _readSettingsButton.BorderBrush = BorderColorBrush;
            _readSettingsButton.BorderThickness = new Thickness(1);
            _readSettingsButton.Click += async delegate { await ReadKeyboardSettingsAsync(); };
            readActions.Children.Add(_readSettingsButton);

            _readWiredSnapshotButton = CreateActionButton(
                "读取有线快照",
                WhiteBrush,
                AccentBrush);
            _readWiredSnapshotButton.Margin = new Thickness(8, 0, 0, 0);
            _readWiredSnapshotButton.BorderBrush = BorderColorBrush;
            _readWiredSnapshotButton.BorderThickness = new Thickness(1);
            _readWiredSnapshotButton.ToolTip =
                "只读取型号指纹、灯效块、RGB 表和四层键位；不保存或写入";
            _readWiredSnapshotButton.Click +=
                async delegate { await ReadWiredKeyboardSnapshotAsync(); };
            readActions.Children.Add(_readWiredSnapshotButton);
            Grid.SetColumn(readActions, 1);
            batteryPanel.Children.Add(readActions);
            contentPanel.Children.Add(batteryPanel);

            _settingsInfo = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Margin = new Thickness(0, 0, 0, 16)
            };
            TextBlock settingsLabel = new TextBlock
            {
                Text = "配置快照（只读）",
                FontSize = 13,
                Foreground = MutedBrush,
                Margin = new Thickness(0, 0, 12, 0)
            };
            _settingsInfo.Children.Add(settingsLabel);
            _settingsStatus = new TextBlock
            {
                Text = _settingsObservationMessage,
                FontSize = 13,
                Foreground = MutedBrush,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            _settingsInfo.Children.Add(_settingsStatus);
            contentPanel.Children.Add(_settingsInfo);

            _keyboardSettingsPanel = new StackPanel
            {
                Visibility = Visibility.Collapsed,
                Margin = new Thickness(0, 0, 0, 18)
            };
            TextBlock keyboardSettingsHeading = new TextBlock
            {
                Text = "无线参数 · 社区协议候选",
                FontSize = 15,
                FontWeight = FontWeights.SemiBold,
                Margin = new Thickness(0, 0, 0, 4)
            };
            _keyboardSettingsPanel.Children.Add(keyboardSettingsHeading);
            _keyboardLayoutButton = CreateActionButton("查看键盘布局", WhiteBrush, AccentBrush);
            _keyboardLayoutButton.BorderBrush = BorderColorBrush;
            _keyboardLayoutButton.BorderThickness = new Thickness(1);
            _keyboardLayoutButton.HorizontalAlignment = HorizontalAlignment.Left;
            _keyboardLayoutButton.Margin = new Thickness(0, 8, 0, 8);
            _keyboardLayoutButton.Click += delegate
            {
                F87ProKeyboardLayoutWindow window = new F87ProKeyboardLayoutWindow
                {
                    Owner = this
                };
                window.ShowDialog();
            };
            _keyboardSettingsPanel.Children.Add(_keyboardLayoutButton);
            Button assignmentCatalogButton = CreateActionButton(
                "官方指派目录",
                WhiteBrush,
                AccentBrush);
            assignmentCatalogButton.BorderBrush = BorderColorBrush;
            assignmentCatalogButton.BorderThickness = new Thickness(1);
            assignmentCatalogButton.HorizontalAlignment = HorizontalAlignment.Left;
            assignmentCatalogButton.Margin = new Thickness(0, 0, 0, 8);
            assignmentCatalogButton.ToolTip =
                "只读查看官方键位指派类别和素材文件名；不执行映射";
            assignmentCatalogButton.Click += delegate
            {
                F87ProAssignmentCatalogWindow window =
                    new F87ProAssignmentCatalogWindow
                    {
                        Owner = this
                    };
                window.ShowDialog();
            };
            _keyboardSettingsPanel.Children.Add(assignmentCatalogButton);
            Button assignmentDraftButton = CreateActionButton(
                "键位指派草稿",
                WhiteBrush,
                AccentBrush);
            assignmentDraftButton.BorderBrush = BorderColorBrush;
            assignmentDraftButton.BorderThickness = new Thickness(1);
            assignmentDraftButton.HorizontalAlignment = HorizontalAlignment.Left;
            assignmentDraftButton.Margin = new Thickness(0, 0, 0, 8);
            assignmentDraftButton.ToolTip =
                "离线编辑 KEY / FN1 键位草稿；不会写入键盘";
            assignmentDraftButton.Click += delegate
            {
                F87ProAssignmentDraftWindow window =
                    new F87ProAssignmentDraftWindow
                    {
                        Owner = this
                    };
                window.ShowDialog();
            };
            _keyboardSettingsPanel.Children.Add(assignmentDraftButton);
            Button keyboardMacroButton = CreateActionButton("本地宏库", WhiteBrush, AccentBrush);
            keyboardMacroButton.BorderBrush = BorderColorBrush;
            keyboardMacroButton.BorderThickness = new Thickness(1);
            keyboardMacroButton.HorizontalAlignment = HorizontalAlignment.Left;
            keyboardMacroButton.Margin = new Thickness(0, 0, 0, 8);
            keyboardMacroButton.ToolTip = "新建、管理和编辑本机宏；不会写入键盘";
            keyboardMacroButton.Click += delegate
            {
                F87ProMacroLibraryWindow window = new F87ProMacroLibraryWindow
                {
                    Owner = this
                };
                window.ShowDialog();
            };
            _keyboardSettingsPanel.Children.Add(keyboardMacroButton);
            TextBlock keyboardSettingsNote = new TextBlock
            {
                Text = "仅限唯一匹配的 2.4G 接收器。灯效名称来自官方列表；协议映射待核对项不可选。颜色数据不可读回；写入前会复核并备份可读配置。",
                FontSize = 12,
                Foreground = MutedBrush,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 8)
            };
            _keyboardSettingsPanel.Children.Add(keyboardSettingsNote);

            Grid keyboardSettingsRows = new Grid();
            keyboardSettingsRows.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(150) });
            keyboardSettingsRows.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            for (int row = 0; row < 7; row++)
            {
                keyboardSettingsRows.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            }

            _keyboardEffect = new ComboBox { MinWidth = 320, Height = 32 };
            for (int effectId = 0; effectId <= 18; effectId++)
            {
                bool supported = effectId == 0 ||
                    F87ProWirelessControlCodec.IsSupportedEffect(effectId);
                IList<F87ProOfficialLightingOption> officialMatches =
                    F87ProOfficialLightingCatalog.FindByEffectId(effectId);
                _keyboardEffect.Items.Add(new ComboBoxItem
                {
                    Content = String.Format(
                        CultureInfo.InvariantCulture,
                        "{0}{1}",
                        FormatProtocolEffectLabel(
                            effectId,
                            officialMatches),
                        supported ? String.Empty : "（协议待核对）"),
                    Tag = effectId,
                    IsEnabled = supported,
                    ToolTip = officialMatches.Count == 0
                        ? "当前无线候选值没有静态 LedOpt 同值项；不能从官方目录推断名称"
                        : "官方 effect 列仅作静态对照，不能证明它就是无线帧字段"
                });
            }
            _keyboardEffect.Items.Add(new ComboBoxItem
            {
                Content = "候选值 21 · 官方自定义模式（字段不同，映射未确认）",
                Tag = F87ProWirelessControlCodec.CustomEffectId,
                IsEnabled = false,
                ToolTip = "通过“逐键配色”入口编辑；设备字段映射仍待真机验证"
            });
            _keyboardEffect.SelectedIndex = -1;

            _keyboardBrightness = new ComboBox { MinWidth = 160, Height = 32 };
            _keyboardSpeed = new ComboBox { MinWidth = 160, Height = 32 };
            for (int value = 0; value <= 4; value++)
            {
                _keyboardBrightness.Items.Add(value);
                _keyboardSpeed.Items.Add(value);
            }
            _keyboardBrightness.SelectedIndex = -1;
            _keyboardSpeed.SelectedIndex = -1;

            _keyboardColorMode = new ComboBox { MinWidth = 160, Height = 32 };
            _keyboardColorMode.Items.Add("频谱");
            _keyboardColorMode.Items.Add("单色");
            _keyboardColorMode.SelectedIndex = 0;
            _keyboardColor = new TextBox
            {
                Text = "#FFFFFF",
                MinWidth = 160,
                Height = 32,
                VerticalContentAlignment = VerticalAlignment.Center,
                MaxLength = 7
            };
            _keyboardSleep = new ComboBox { MinWidth = 160, Height = 32 };
            for (int minutes = 0; minutes <= 60; minutes++)
            {
                _keyboardSleep.Items.Add(minutes + " 分钟");
            }
            _keyboardSleep.SelectedIndex = -1;
            _keyboardDebounce = new ComboBox { MinWidth = 160, Height = 32 };
            for (int milliseconds = 1; milliseconds <= 5; milliseconds++)
            {
                _keyboardDebounce.Items.Add(milliseconds + " ms");
            }
            _keyboardDebounce.SelectedIndex = -1;

            AddSettingsControlRow(keyboardSettingsRows, 0, "灯效编号", _keyboardEffect);
            AddSettingsControlRow(keyboardSettingsRows, 1, "亮度", _keyboardBrightness);
            AddSettingsControlRow(keyboardSettingsRows, 2, "速度", _keyboardSpeed);
            AddSettingsControlRow(keyboardSettingsRows, 3, "颜色模式", _keyboardColorMode);
            AddSettingsControlRow(keyboardSettingsRows, 4, "单色值", _keyboardColor);
            AddSettingsControlRow(keyboardSettingsRows, 5, "休眠时间", _keyboardSleep);
            AddSettingsControlRow(keyboardSettingsRows, 6, "按键防抖", _keyboardDebounce);
            _keyboardSettingsPanel.Children.Add(keyboardSettingsRows);

            WrapPanel keyboardLightActions = new WrapPanel
            {
                Margin = new Thickness(150, 8, 0, 0)
            };
            _applyKeyboardEffectButton = CreateActionButton("应用灯效", AccentBrush, WhiteBrush);
            _applyKeyboardEffectButton.Click += async delegate { await ApplyKeyboardEffectAsync(); };
            keyboardLightActions.Children.Add(_applyKeyboardEffectButton);
            _applyKeyboardAllKeysButton = CreateActionButton("全键设为单色", WhiteBrush, AccentBrush);
            _applyKeyboardAllKeysButton.Margin = new Thickness(8, 0, 0, 0);
            _applyKeyboardAllKeysButton.BorderBrush = BorderColorBrush;
            _applyKeyboardAllKeysButton.BorderThickness = new Thickness(1);
            _applyKeyboardAllKeysButton.Click += async delegate { await ApplyKeyboardAllKeysColorAsync(); };
            keyboardLightActions.Children.Add(_applyKeyboardAllKeysButton);
            _applyKeyboardPerKeyButton = CreateActionButton("逐键配色", WhiteBrush, AccentBrush);
            _applyKeyboardPerKeyButton.Margin = new Thickness(8, 0, 0, 0);
            _applyKeyboardPerKeyButton.BorderBrush = BorderColorBrush;
            _applyKeyboardPerKeyButton.BorderThickness = new Thickness(1);
            _applyKeyboardPerKeyButton.Click += async delegate { await ApplyKeyboardPerKeyColorsAsync(); };
            keyboardLightActions.Children.Add(_applyKeyboardPerKeyButton);
            Button lightingCatalogButton = CreateActionButton("官方灯效目录", WhiteBrush, AccentBrush);
            lightingCatalogButton.Margin = new Thickness(8, 0, 0, 0);
            lightingCatalogButton.BorderBrush = BorderColorBrush;
            lightingCatalogButton.BorderThickness = new Thickness(1);
            lightingCatalogButton.ToolTip = "只读查看官方 LedOpt1..20；不读取或写入设备";
            lightingCatalogButton.Click += delegate
            {
                F87ProLightingCatalogWindow window =
                    new F87ProLightingCatalogWindow
                    {
                        Owner = this
                    };
                window.ShowDialog();
            };
            keyboardLightActions.Children.Add(lightingCatalogButton);

            Button musicCatalogButton = CreateActionButton("官方音乐目录", WhiteBrush, AccentBrush);
            musicCatalogButton.Margin = new Thickness(8, 0, 0, 0);
            musicCatalogButton.BorderBrush = BorderColorBrush;
            musicCatalogButton.BorderThickness = new Thickness(1);
            musicCatalogButton.ToolTip = "只读查看官方音乐灯效模式；不采集音频或写入设备";
            musicCatalogButton.Click += delegate
            {
                F87ProMusicCatalogWindow window =
                    new F87ProMusicCatalogWindow
                    {
                        Owner = this
                    };
                window.ShowDialog();
            };
            keyboardLightActions.Children.Add(musicCatalogButton);

            Button featureCatalogButton = CreateActionButton("官方能力目录", WhiteBrush, AccentBrush);
            featureCatalogButton.Margin = new Thickness(8, 0, 0, 0);
            featureCatalogButton.BorderBrush = BorderColorBrush;
            featureCatalogButton.BorderThickness = new Thickness(1);
            featureCatalogButton.ToolTip = "只读查看官方 UI 能力与当前复刻边界";
            featureCatalogButton.Click += delegate
            {
                F87ProOfficialFeatureCatalogWindow window =
                    new F87ProOfficialFeatureCatalogWindow
                    {
                        Owner = this
                    };
                window.ShowDialog();
            };
            keyboardLightActions.Children.Add(featureCatalogButton);
            _keyboardSettingsPanel.Children.Add(keyboardLightActions);

            StackPanel keyboardParameterActions = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Margin = new Thickness(150, 8, 0, 0)
            };
            _applyKeyboardSleepButton = CreateActionButton("应用休眠", WhiteBrush, AccentBrush);
            _applyKeyboardSleepButton.BorderBrush = BorderColorBrush;
            _applyKeyboardSleepButton.BorderThickness = new Thickness(1);
            _applyKeyboardSleepButton.Click += async delegate { await ApplyKeyboardSleepAsync(); };
            keyboardParameterActions.Children.Add(_applyKeyboardSleepButton);
            _applyKeyboardDebounceButton = CreateActionButton("应用防抖", WhiteBrush, AccentBrush);
            _applyKeyboardDebounceButton.Margin = new Thickness(8, 0, 0, 0);
            _applyKeyboardDebounceButton.BorderBrush = BorderColorBrush;
            _applyKeyboardDebounceButton.BorderThickness = new Thickness(1);
            _applyKeyboardDebounceButton.Click += async delegate { await ApplyKeyboardDebounceAsync(); };
            keyboardParameterActions.Children.Add(_applyKeyboardDebounceButton);
            _keyboardSettingsPanel.Children.Add(keyboardParameterActions);

            StackPanel profilePanel = new StackPanel
            {
                Margin = new Thickness(0, 12, 0, 0)
            };
            TextBlock profileHeading = new TextBlock
            {
                Text = "配置档 · PulseDrive 格式",
                FontSize = 13,
                FontWeight = FontWeights.SemiBold,
                Margin = new Thickness(0, 0, 0, 6)
            };
            profilePanel.Children.Add(profileHeading);
            _keyboardProfile = new ComboBox { Height = 32, MinWidth = 220 };
            _keyboardProfile.SelectionChanged += delegate
            {
                if (!_updatingKeyboardProfiles)
                {
                    UpdateSelectedDevice();
                }
            };
            profilePanel.Children.Add(_keyboardProfile);

            WrapPanel profileActions = new WrapPanel
            {
                Margin = new Thickness(0, 6, 0, 0)
            };
            _saveKeyboardProfileButton = CreateProfileButton("保存当前", AccentBrush, WhiteBrush);
            _saveKeyboardProfileButton.Click += delegate { SaveCurrentKeyboardProfile(); };
            profileActions.Children.Add(_saveKeyboardProfileButton);
            _applyKeyboardProfileButton = CreateProfileButton("应用档案", AccentBrush, WhiteBrush);
            _applyKeyboardProfileButton.Margin = new Thickness(6, 0, 0, 0);
            _applyKeyboardProfileButton.Click += async delegate { await ApplySelectedKeyboardProfileAsync(); };
            profileActions.Children.Add(_applyKeyboardProfileButton);
            _importKeyboardProfileButton = CreateProfileButton("导入", WhiteBrush, AccentBrush);
            _importKeyboardProfileButton.Margin = new Thickness(6, 0, 0, 0);
            _importKeyboardProfileButton.Click += delegate { ImportKeyboardProfile(); };
            profileActions.Children.Add(_importKeyboardProfileButton);
            _exportKeyboardProfileButton = CreateProfileButton("导出", WhiteBrush, AccentBrush);
            _exportKeyboardProfileButton.Margin = new Thickness(6, 0, 0, 0);
            _exportKeyboardProfileButton.Click += delegate { ExportSelectedKeyboardProfile(); };
            profileActions.Children.Add(_exportKeyboardProfileButton);
            _copyKeyboardProfileButton = CreateProfileButton("复制", WhiteBrush, AccentBrush);
            _copyKeyboardProfileButton.Margin = new Thickness(6, 0, 0, 0);
            _copyKeyboardProfileButton.Click += delegate { CopySelectedKeyboardProfile(); };
            profileActions.Children.Add(_copyKeyboardProfileButton);
            _renameKeyboardProfileButton = CreateProfileButton("重命名", WhiteBrush, AccentBrush);
            _renameKeyboardProfileButton.Margin = new Thickness(6, 0, 0, 0);
            _renameKeyboardProfileButton.Click += delegate { RenameSelectedKeyboardProfile(); };
            profileActions.Children.Add(_renameKeyboardProfileButton);
            _deleteKeyboardProfileButton = CreateProfileButton("删除", WhiteBrush, WarningBrush);
            _deleteKeyboardProfileButton.Margin = new Thickness(6, 0, 0, 0);
            _deleteKeyboardProfileButton.Click += delegate { DeleteSelectedKeyboardProfile(); };
            profileActions.Children.Add(_deleteKeyboardProfileButton);
            profilePanel.Children.Add(profileActions);
            _keyboardProfileStatus = new TextBlock
            {
                Text = "尚无配置档",
                FontSize = 12,
                Foreground = MutedBrush,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 5, 0, 0)
            };
            profilePanel.Children.Add(_keyboardProfileStatus);
            _keyboardSettingsPanel.Children.Add(profilePanel);

            _keyboardSettingsStatus = new TextBlock
            {
                Text = _keyboardControlMessage,
                FontSize = 12,
                Foreground = MutedBrush,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(150, 8, 0, 0)
            };
            _keyboardSettingsPanel.Children.Add(_keyboardSettingsStatus);
            contentPanel.Children.Add(_keyboardSettingsPanel);

            _mouseSettingsPanel = new StackPanel
            {
                Visibility = Visibility.Collapsed,
                Margin = new Thickness(0, 2, 0, 18)
            };
            TextBlock mouseSettingsHeading = new TextBlock
            {
                Text = "鼠标参数",
                FontSize = 15,
                FontWeight = FontWeights.SemiBold,
                Margin = new Thickness(0, 0, 0, 8)
            };
            _mouseSettingsPanel.Children.Add(mouseSettingsHeading);

            Grid mouseSettingsRows = new Grid();
            mouseSettingsRows.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(160) });
            mouseSettingsRows.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            for (int row = 0; row < 4; row++)
            {
                mouseSettingsRows.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            }

            _mouseReportRate = new ComboBox { MinWidth = 160, Height = 32 };
            _mouseReportRate.Items.Add("125 Hz");
            _mouseReportRate.Items.Add("250 Hz");
            _mouseReportRate.Items.Add("500 Hz");
            _mouseReportRate.Items.Add("1000 Hz");
            _mouseReportRate.SelectedIndex = -1;
            _mouseDpiStage = new ComboBox { MinWidth = 160, Height = 32 };
            _mouseDpiStage.SelectedIndex = -1;
            _mouseDebounce = new ComboBox { MinWidth = 160, Height = 32 };
            for (int milliseconds = 0; milliseconds <= 30; milliseconds++)
            {
                _mouseDebounce.Items.Add(milliseconds + " ms");
            }
            _mouseDebounce.SelectedIndex = -1;
            AddSettingsControlRow(mouseSettingsRows, 0, "回报率", _mouseReportRate);
            AddSettingsControlRow(mouseSettingsRows, 1, "当前 DPI 档位", _mouseDpiStage);
            AddSettingsControlRow(mouseSettingsRows, 2, "按键防抖", _mouseDebounce);

            TextBlock mousePerformanceNotice = new TextBlock
            {
                Text = "Motion Sync、直线修正、波纹控制：官方功能已确认，设备字段映射待核实，暂不开放写入",
                TextWrapping = TextWrapping.Wrap,
                Foreground = WarningBrush,
                VerticalAlignment = VerticalAlignment.Center
            };
            AddSettingsControlRow(mouseSettingsRows, 3, "其他性能项", mousePerformanceNotice);
            _mouseSettingsPanel.Children.Add(mouseSettingsRows);

            WrapPanel mouseSettingActions = new WrapPanel
            {
                Margin = new Thickness(160, 8, 0, 0)
            };
            _readMouseSettingsButton = CreateActionButton("读取设备参数", WhiteBrush, AccentBrush);
            _readMouseSettingsButton.BorderBrush = BorderColorBrush;
            _readMouseSettingsButton.BorderThickness = new Thickness(1);
            _readMouseSettingsButton.Click += async delegate { await ReadMouseSettingsAsync(); };
            mouseSettingActions.Children.Add(_readMouseSettingsButton);
            _editMouseDpiButton = CreateActionButton("逐档 DPI", WhiteBrush, AccentBrush);
            _editMouseDpiButton.Margin = new Thickness(8, 0, 0, 0);
            _editMouseDpiButton.BorderBrush = BorderColorBrush;
            _editMouseDpiButton.BorderThickness = new Thickness(1);
            _editMouseDpiButton.ToolTip = "读取并编辑每一档 DPI 数值";
            _editMouseDpiButton.Click += async delegate { await OpenMouseDpiWindowAsync(); };
            mouseSettingActions.Children.Add(_editMouseDpiButton);
            _readMouseMacrosButton = CreateActionButton("读取宏槽", WhiteBrush, AccentBrush);
            _readMouseMacrosButton.Margin = new Thickness(8, 0, 0, 0);
            _readMouseMacrosButton.BorderBrush = BorderColorBrush;
            _readMouseMacrosButton.BorderThickness = new Thickness(1);
            _readMouseMacrosButton.Click += async delegate { await ReadMouseMacrosAsync(); };
            mouseSettingActions.Children.Add(_readMouseMacrosButton);
            Button mouseFeatureCatalogButton = CreateActionButton(
                "官方能力目录",
                WhiteBrush,
                AccentBrush);
            mouseFeatureCatalogButton.Margin = new Thickness(8, 0, 0, 0);
            mouseFeatureCatalogButton.BorderBrush = BorderColorBrush;
            mouseFeatureCatalogButton.BorderThickness = new Thickness(1);
            mouseFeatureCatalogButton.ToolTip =
                "只读查看 ATK HUB 官方能力与当前复刻边界";
            mouseFeatureCatalogButton.Click += delegate
            {
                AtkOfficialFeatureCatalogWindow window =
                    new AtkOfficialFeatureCatalogWindow
                    {
                        Owner = this
                    };
                window.ShowDialog();
            };
            mouseSettingActions.Children.Add(mouseFeatureCatalogButton);
            _applyMouseSettingsButton = CreateActionButton("应用设备参数", AccentBrush, WhiteBrush);
            _applyMouseSettingsButton.Margin = new Thickness(8, 0, 0, 0);
            _applyMouseSettingsButton.Click += async delegate { await ApplyMouseSettingsAsync(); };
            mouseSettingActions.Children.Add(_applyMouseSettingsButton);
            _mouseSettingsPanel.Children.Add(mouseSettingActions);

            _mouseSettingsStatus = new TextBlock
            {
                Text = _mouseSettingsMessage,
                FontSize = 12,
                Foreground = MutedBrush,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(160, 8, 0, 0)
            };
            _mouseSettingsPanel.Children.Add(_mouseSettingsStatus);
            _mouseIdentityStatus = new TextBlock
            {
                Text = "型号身份尚未读取 · 设备回包待验证",
                FontSize = 12,
                Foreground = MutedBrush,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(160, 4, 0, 0)
            };
            _mouseSettingsPanel.Children.Add(_mouseIdentityStatus);
            _mouseDeviceInfoStatus = new TextBlock
            {
                Text = "固件版本与当前档案索引尚未读取",
                FontSize = 12,
                Foreground = MutedBrush,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(160, 4, 0, 0)
            };
            _mouseSettingsPanel.Children.Add(_mouseDeviceInfoStatus);
            contentPanel.Children.Add(_mouseSettingsPanel);

            Border divider = new Border
            {
                Height = 1,
                Background = BorderColorBrush,
                Margin = new Thickness(0, 0, 0, 16)
            };
            contentPanel.Children.Add(divider);

            TextBlock detailsHeading = new TextBlock
            {
                Text = "连接信息",
                FontSize = 15,
                FontWeight = FontWeights.SemiBold,
                Margin = new Thickness(0, 0, 0, 8)
            };
            contentPanel.Children.Add(detailsHeading);

            Grid details = new Grid();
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
            contentPanel.Children.Add(details);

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

        private static Button CreateNavigationButton(string text, Action action)
        {
            Button button = new Button
            {
                Content = new TextBlock
                {
                    Text = text,
                    TextWrapping = TextWrapping.Wrap
                },
                Background = Brushes.Transparent,
                Foreground = RailMutedBrush,
                BorderThickness = new Thickness(0),
                HorizontalContentAlignment = HorizontalAlignment.Left,
                Padding = new Thickness(12, 12, 10, 12),
                FontSize = 13,
                Cursor = System.Windows.Input.Cursors.Hand,
                Margin = new Thickness(0, 0, 0, 4),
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
            border.SetValue(Border.CornerRadiusProperty, new CornerRadius(4));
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
                    ? "发现有线键盘 · 设备协议待核对"
                    : String.Format("{0} 个匹配接口", count)
                : "扫描失败：" + _scanError);
        }

        private void UpdateNavigation()
        {
            SetNavigationState(_mouseNavigation, _selectedDevice == DeviceFamily.DragonflyR1Se);
            SetNavigationState(_keyboardNavigation, _selectedDevice == DeviceFamily.AulaF87Pro);
        }

        private static void SetNavigationState(Button button, bool selected)
        {
            button.Background = selected ? Brush("#2B3D34") : Brushes.Transparent;
            button.Foreground = selected ? WhiteBrush : RailMutedBrush;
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
            _pageTitle.Text = keyboard ? "狼蛛 AULA F87 Pro" : "ATK 蜻蜓 R1 SE 长续航版";
            _pageSubtitle.Text = keyboard
                ? "无线候选控制 · USB 有线只读快照"
                : "电量与候选板载参数";
            _readBatteryButton.Visibility = Visibility.Visible;
            _readSettingsButton.Visibility = keyboard ? Visibility.Visible : Visibility.Collapsed;
            _readWiredSnapshotButton.Visibility =
                keyboard ? Visibility.Visible : Visibility.Collapsed;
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
                            : "只读型号指纹、灯效块、RGB 表和四层键位；不保存或写入";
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
            _applyKeyboardEffectButton.IsEnabled =
                keyboardBaselineMatches &&
                !_busy &&
                _keyboardEffect.SelectedItem != null &&
                F87ProWirelessControlCodec.IsSupportedEffect(SelectedKeyboardEffectId()) &&
                _keyboardColorMode.SelectedIndex >= 0 &&
                (SelectedKeyboardEffectId() == 0 ||
                    (_keyboardBrightness.SelectedIndex >= 0 &&
                    _keyboardSpeed.SelectedIndex >= 0));
            _applyKeyboardAllKeysButton.IsEnabled =
                keyboardBaselineMatches && !_busy;
            _applyKeyboardPerKeyButton.IsEnabled =
                keyboardBaselineMatches && !_busy;
            _applyKeyboardSleepButton.IsEnabled =
                keyboardBaselineMatches && !_busy && _keyboardSleep.SelectedIndex >= 0;
            _applyKeyboardDebounceButton.IsEnabled =
                keyboardBaselineMatches && !_busy && _keyboardDebounce.SelectedIndex >= 0;
            bool profileHasStandardMode = _keyboardSettingsBaseline != null &&
                _keyboardSettingsBaseline.IsStandardLightingMode;
            bool canCreateProfile = keyboardBaselineMatches &&
                profileHasStandardMode &&
                SelectedKeyboardEffectId() >= 0 &&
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
                keyboard && !_busy && keyboardBaselineMatches && hasSelectedProfile;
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
                _mouseIdentity.Model == DragonflyR1SeModel.R1Se &&
                mouseSettingsCandidates.Count == 1 &&
                mouseSettingsCandidates[0].ProductId == 0xF58F;
            bool mouseDpiEndpointAvailable =
                !keyboard &&
                !_busy &&
                _scanError == null &&
                mouseSettingsCandidates.Count == 1 &&
                mouseSettingsCandidates[0].ProductId == 0xF58F &&
                mouseSettingsCandidates[0].FeatureReportLength == 0;
            _editMouseDpiButton.IsEnabled = mouseDpiEndpointAvailable;
            _editMouseDpiButton.ToolTip = _busy
                ? "设备操作进行中"
                : _scanError != null
                    ? "扫描失败，请刷新设备后再读取"
                    : mouseSettingsCandidates.Count == 0
                        ? "未发现候选接口，请连接设备并刷新"
                        : mouseSettingsCandidates.Count > 1
                            ? "发现多个候选接口，为避免选错设备已禁用读取"
                            : mouseSettingsCandidates[0].ProductId != 0xF58F
                                ? "无线接收器的逐档 DPI 映射尚未验证，当前仅开放 F58F 有线候选"
                            : mouseSettingsCandidates[0].FeatureReportLength != 0
                                ? "此接口同时声明 Feature Report，当前协议证据不覆盖该接口"
                                : "读取并编辑 ATK R1 SE / R1 SE+ 的逐档 DPI";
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
            bool mouseSettingsEditable = mouseBaselineMatches && mouseIdentityMatches;
            _mouseReportRate.IsEnabled = mouseSettingsEditable && !_busy;
            _mouseDpiStage.IsEnabled = mouseSettingsEditable && !_busy;
            _mouseDebounce.IsEnabled = mouseSettingsEditable && !_busy;
            _applyMouseSettingsButton.IsEnabled =
                mouseSettingsEditable &&
                !_busy &&
                _mouseReportRate.SelectedIndex >= 0 &&
                _mouseDpiStage.SelectedIndex >= 0 &&
                _mouseDebounce.SelectedIndex >= 0;
            _applyMouseSettingsButton.ToolTip = _mouseSettingsStale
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
            if (keyboard && candidates.Count == 0 && wiredKeyboardEvidence.Count > 0)
            {
                _deviceStatus.Text = "已发现有线设备 · 协议待核对";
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
                    ? "USB 有线设备已发现 · 设备协议待核对"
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
                        ? "未发现候选设备"
                        : candidates.Count > 1
                            ? "接口不唯一，读取已禁用"
                            : "尚未读取";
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
                    TimeSpan.FromMilliseconds(1800),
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
                "此候选协议尚未在目标键盘验证。操作会通过 SetFeatureReport 发送社区逆向资料中的 Get 请求，再读取指纹、灯效、RGB 和四层键位回包；未知固件可能有未预期反应。不会发送配置/固件写入命令，读取内容只在窗口显示，不自动保存或导出。仍要继续？",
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
                    "候选快照读取失败：" + error.GetType().Name +
                    "。不会自动重试；读取期间可能已发送社区候选 Get 请求，但没有发送配置或固件写入命令。",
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
            _settingsObservationMessage = "正在读取";
            _keyboardControlMessage = "正在读取候选参数";
            _settingsStatus.Text = _settingsObservationMessage;
            _keyboardSettingsStatus.Text = _keyboardControlMessage;
            _settingsStatus.Foreground = MutedBrush;
            _keyboardSettingsStatus.Foreground = MutedBrush;
            SetFooterMessage("正在读取配置快照");
            SetBusy(true);

            try
            {
                F87ProWirelessConfiguration configuration = await _keyboardControl.ReadAsync(
                    endpoint,
                    TimeSpan.FromSeconds(8),
                    CancellationToken.None);
                _keyboardSettingsBaseline = configuration;
                PopulateKeyboardSettings(configuration);
                _settingsObservationMessage = String.Format(
                    "设置帧已校验 · 10 帧 · {0}",
                    DateTimeOffset.Now.ToString("HH:mm:ss"));
                _keyboardControlMessage = "候选参数已读取 · 写入协议尚未在本机真机验证";
                SetFooterMessage("键盘候选参数读取完成");
            }
            catch (TimeoutException)
            {
                _settingsObservationMessage = "读取超时";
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
            _keyboardSleep.SelectedIndex = configuration.SleepMinutes.HasValue
                ? configuration.SleepMinutes.Value
                : -1;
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
                    _keyboardSpeed.SelectedIndex < 0)) ||
                _keyboardColorMode.SelectedIndex < 0 ||
                candidates.Count != 1)
            {
                return;
            }

            int effectId = (int)effectItem.Tag;
            F87RgbColor color = null;
            bool spectrumMode = _keyboardColorMode.SelectedIndex == 0;
            if (effectId != 0 && !spectrumMode && !TryReadKeyboardColor(out color))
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
                "该操作将通过社区逆向的 2.4G 协议修改灯效。本机尚未验证写入；颜色写入不可读回，备份仅包含可读配置。继续？",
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

        private async System.Threading.Tasks.Task ApplyKeyboardAllKeysColorAsync()
        {
            List<HidEndpoint> candidates = GetKeyboardCandidates();
            if (candidates.Count != 1)
            {
                return;
            }

            F87RgbColor color;
            if (!TryReadKeyboardColor(out color))
            {
                _keyboardControlMessage = "颜色格式无效，请输入 #RRGGBB";
                UpdateSelectedDevice();
                return;
            }

            Dictionary<int, F87RgbColor> colors = new Dictionary<int, F87RgbColor>();
            for (int ledIndex = 0; ledIndex <= F87ProWirelessControlCodec.MaximumLedIndex; ledIndex++)
            {
                colors.Add(ledIndex, color);
            }

            HidEndpoint endpoint = candidates[0];
            F87ProWirelessConfiguration baseline = _keyboardSettingsBaseline;
            await ApplyKeyboardTransactionAsync(
                "该操作将把协议候选的 126 个 LED 索引设为同一颜色，并切换到自定义灯效。颜色帧不可读回；本机尚未验证写入。继续？",
                delegate
                {
                    return _keyboardControl.ApplyPerKeyColorsAsync(
                        endpoint,
                        baseline,
                        colors,
                        TimeSpan.FromSeconds(30),
                        CancellationToken.None);
                },
                "候选全键单色数据已发送；设备无法读回确认颜色");
        }

        private async System.Threading.Tasks.Task ApplyKeyboardPerKeyColorsAsync()
        {
            List<HidEndpoint> candidates = GetKeyboardCandidates();
            if (candidates.Count != 1 ||
                _keyboardSettingsBaseline == null ||
                _keyboardSettingsStale)
            {
                return;
            }

            F87RgbColor initialColor;
            if (!TryReadKeyboardColor(out initialColor))
            {
                _keyboardControlMessage = "颜色格式无效，请输入 #RRGGBB";
                UpdateSelectedDevice();
                return;
            }

            F87ProPerKeyLightingWindow editor =
                new F87ProPerKeyLightingWindow(initialColor)
                {
                    Owner = this
                };
            if (editor.ShowDialog() != true)
            {
                return;
            }

            IDictionary<int, F87RgbColor> colors = editor.Colors;
            if (colors == null ||
                colors.Count != F87ProWirelessControlCodec.MaximumLedIndex + 1)
            {
                _keyboardControlMessage = "逐键颜色矩阵不完整，已取消写入";
                UpdateSelectedDevice();
                return;
            }

            HidEndpoint endpoint = candidates[0];
            F87ProWirelessConfiguration baseline = _keyboardSettingsBaseline;
            await ApplyKeyboardTransactionAsync(
                "将把逐键编辑器中的完整 126 个 LED 索引颜色发送到唯一候选接收器，并切换到自定义灯效。" +
                "\n\n颜色数据无法从设备读回；物理按键与 LED 索引的对应关系来自官方 KB.ini，但无线写入映射尚未在目标键盘验证。" +
                "\n写入前会重新读取并备份可读配置。继续？",
                delegate
                {
                    return _keyboardControl.ApplyPerKeyColorsAsync(
                        endpoint,
                        baseline,
                        colors,
                        TimeSpan.FromSeconds(30),
                        CancellationToken.None);
                },
                "逐键颜色数据已发送；设备无法读回确认颜色");
        }

        private async System.Threading.Tasks.Task ApplyKeyboardSleepAsync()
        {
            List<HidEndpoint> candidates = GetKeyboardCandidates();
            if (candidates.Count != 1 || _keyboardSleep.SelectedIndex < 0)
            {
                return;
            }

            int minutes = _keyboardSleep.SelectedIndex;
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
            bool applied = await ApplyKeyboardTransactionAsync(
                "将把配置档中的已知参数写入唯一匹配的 F87 Pro 2.4G 接收器。\n\n" +
                "这是 PulseDrive 自有格式，不兼容 AULA 官方配置档。写入会先复核并备份可读配置；" +
                "单色颜色不能从设备读回验证。继续？",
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
                _keyboardSleep.SelectedIndex,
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

        private static string FormatProtocolEffectLabel(
            int effectId,
            IList<F87ProOfficialLightingOption> officialMatches)
        {
            if (officialMatches == null || officialMatches.Count == 0)
            {
                return String.Format(
                    CultureInfo.InvariantCulture,
                    "协议候选值 {0} · 官方 LedOpt 映射未确认",
                    effectId);
            }

            List<string> names = new List<string>(officialMatches.Count);
            for (int index = 0; index < officialMatches.Count; index++)
            {
                names.Add(
                    String.Format(
                        CultureInfo.InvariantCulture,
                        "第 {0} 项 {1}",
                        officialMatches[index].Index,
                        officialMatches[index].Name));
            }

            return String.Format(
                CultureInfo.InvariantCulture,
                "协议候选值 {0} · 官方 effect 同值：{1}（映射未确认）",
                effectId,
                String.Join(" / ", names.ToArray()));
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
                    return "型号候选：R1 SE · " + ids +
                        " · 官方型号表映射，设备回包未作本机验证";
                case DragonflyR1SeModel.R1SePlus:
                    return "型号候选：R1 SE+ · " + ids +
                        " · 官方型号表映射，设备回包未作本机验证";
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
                _mouseIdentity == null ||
                _mouseIdentity.Model != DragonflyR1SeModel.R1Se ||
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
            IList<DragonflyR1SeMouseMacro> macros;
            try
            {
                macros = await _mouseMacroReader.ReadAsync(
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
                macros,
                endpoint,
                _mouseIdentity,
                DateTimeOffset.UtcNow)
            {
                Owner = this
            };
            window.ShowDialog();
            SetFooterMessage("宏槽读取完成 · 原始数据未保存");
        }

        private async System.Threading.Tasks.Task OpenMouseDpiWindowAsync()
        {
            List<HidEndpoint> candidates = GetMouseCandidates();
            if (_busy ||
                _scanError != null ||
                candidates.Count != 1 ||
                candidates[0].ProductId != 0xF58F ||
                candidates[0].FeatureReportLength != 0)
            {
                return;
            }

            MessageBoxResult confirmation = MessageBox.Show(
                this,
                "将读取设备身份及逐档 DPI EEPROM 数据。DPI 编码依据来自官方程序静态代码，但该接口映射和回包尚未在目标鼠标真机验证。继续读取？",
                "确认读取 ATK 逐档 DPI",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning);
            if (confirmation != MessageBoxResult.Yes)
            {
                return;
            }

            HidEndpoint endpoint = candidates[0];
            DragonflyR1SeMouseDpiConfiguration configuration;
            SetBusy(true);
            SetFooterMessage("正在读取 ATK 逐档 DPI 候选数据");
            try
            {
                configuration = await _mouseDpiSettings.ReadAsync(
                    endpoint,
                    TimeSpan.FromSeconds(12),
                    CancellationToken.None);
            }
            catch (Exception error)
            {
                SetFooterMessage("ATK 逐档 DPI 读取失败 · " + error.GetType().Name);
                MessageBox.Show(
                    this,
                    "读取失败：" + error.GetType().Name +
                    "。未执行任何设备写入。",
                    "ATK 逐档 DPI",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
                return;
            }
            finally
            {
                SetBusy(false);
                UpdateSelectedDevice();
            }

            _mouseIdentity = configuration.Identity;
            _mouseIdentityObservationPath = endpoint.DevicePath;
            _mouseIdentityStatus.Text = FormatMouseIdentity(configuration.Identity);
            _mouseIdentityStatus.Foreground =
                configuration.Identity.Model == DragonflyR1SeModel.Unknown
                    ? WarningBrush
                    : MutedBrush;

            AtkMouseDpiWindow window = new AtkMouseDpiWindow(
                _mouseDpiSettings,
                endpoint,
                configuration)
            {
                Owner = this
            };
            window.ShowDialog();
            if (window.RequiresSettingsRefresh)
            {
                _mouseSettingsBaseline = null;
                _mouseSettingsStale = true;
                _mouseSettingsMessage = window.Changed
                    ? "逐档 DPI 已写入并读回验证 · 请重新读取其他参数"
                    : "逐档 DPI 操作结果不确定 · 请重新读取其他参数";
                SetFooterMessage(window.Changed
                    ? "逐档 DPI 已写入 · 其他鼠标参数基线已失效"
                    : "逐档 DPI 操作未完全回滚 · 其他鼠标参数基线已失效");
            }
            else
            {
                SetFooterMessage("逐档 DPI 查看结束");
            }
            UpdateSelectedDevice();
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
            int debounce = _mouseDebounce.SelectedIndex;
            SetFooterMessage("正在应用鼠标参数");
            SetBusy(true);
            try
            {
                MouseSettingsApplyResult result = await _mouseSettings.ApplyAsync(
                    candidates[0],
                    _mouseSettingsBaseline,
                    rate,
                    stage,
                    debounce,
                    TimeSpan.FromSeconds(12),
                    CancellationToken.None);
                _mouseSettingsBaseline = result.Settings;
                _mouseSettingsStale = false;
                _mouseSettingsMessage = result.Changed
                    ? "参数已应用 · 本地备份已保存"
                    : "参数与当前值相同 · 未写入或生成备份";
                PopulateMouseSettings(result.Settings);
                SetFooterMessage(result.Changed
                    ? "鼠标参数已读回验证"
                    : "鼠标设置未变化，未执行写入");
            }
            catch (MouseSettingsApplyException error)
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
                _mouseSettingsMessage = "应用失败 · " + error.GetType().Name;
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
            _mouseDebounce.SelectedIndex = settings.DebounceMilliseconds;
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
                    : observation.IsCharging == false ? "电池供电 · " : "充电状态未知 · ";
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
                    _batteryStatus.Text = "可能休眠，按键唤醒后刷新";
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
            return _endpoints.Where(delegate(HidEndpoint endpoint)
            {
                return endpoint.VendorId == 0x3554 &&
                       (endpoint.ProductId == 0xF58E || endpoint.ProductId == 0xF58F) &&
                       endpoint.UsagePage == 0xFF02 &&
                       endpoint.Usage == 0x0002 &&
                       endpoint.InputReportLength == 17 &&
                       endpoint.OutputReportLength == 17;
            }).ToList();
        }

        private List<HidEndpoint> GetMouseBatteryCandidates()
        {
            return _endpoints.Where(delegate(HidEndpoint endpoint)
            {
                return endpoint.VendorId == 0x3554 &&
                       (endpoint.ProductId == 0xF58E || endpoint.ProductId == 0xF58F) &&
                       endpoint.UsagePage == 0xFF02 &&
                       endpoint.Usage == 0x0002 &&
                       endpoint.InputReportLength == 17 &&
                       endpoint.OutputReportLength == 17;
            }).ToList();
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
    }
}
