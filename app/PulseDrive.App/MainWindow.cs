using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using PulseDrive.Core.Devices;
using PulseDrive.Core.Devices.Aula;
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
        private readonly F87ProWirelessBatteryReader _keyboardBattery;
        private readonly Button _mouseNavigation;
        private readonly Button _keyboardNavigation;
        private readonly Button _refreshButton;
        private readonly Button _readBatteryButton;
        private readonly TextBlock _pageTitle;
        private readonly TextBlock _deviceStatus;
        private readonly TextBlock _connectionValue;
        private readonly TextBlock _interfaceValue;
        private readonly TextBlock _batteryValue;
        private readonly TextBlock _batteryStatus;
        private readonly TextBlock _updatedValue;
        private readonly TextBlock _footerStatus;

        private IList<HidEndpoint> _endpoints = new List<HidEndpoint>();
        private DeviceFamily _selectedDevice = DeviceFamily.AulaF87Pro;
        private BatteryObservation _keyboardObservation;
        private string _keyboardObservationPath;
        private DateTimeOffset? _lastScan;
        private bool _busy;
        private string _scanError;
        private string _footerMessage = "就绪";

        public MainWindow()
        {
            _keyboardBattery = new F87ProWirelessBatteryReader(_transport);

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
            TextBlock pageSubtitle = new TextBlock
            {
                Text = "无线接收器状态",
                FontSize = 13,
                Foreground = MutedBrush,
                Margin = new Thickness(0, 5, 0, 0)
            };
            heading.Children.Add(pageSubtitle);
            Grid.SetColumn(heading, 0);
            header.Children.Add(heading);

            _refreshButton = CreateActionButton("刷新设备", AccentBrush, WhiteBrush);
            _refreshButton.Margin = new Thickness(12, 2, 0, 0);
            _refreshButton.Click += async delegate { await RefreshDevicesAsync(); };
            Grid.SetColumn(_refreshButton, 1);
            header.Children.Add(_refreshButton);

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

            StackPanel content = new StackPanel();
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

            _readBatteryButton = CreateActionButton("读取电量", AccentSoftBrush, AccentBrush);
            _readBatteryButton.VerticalAlignment = VerticalAlignment.Center;
            _readBatteryButton.Click += async delegate { await ReadKeyboardBatteryAsync(); };
            Grid.SetColumn(_readBatteryButton, 1);
            batteryPanel.Children.Add(_readBatteryButton);
            content.Children.Add(batteryPanel);

            Border divider = new Border
            {
                Height = 1,
                Background = BorderColorBrush,
                Margin = new Thickness(0, 0, 0, 16)
            };
            content.Children.Add(divider);

            TextBlock detailsHeading = new TextBlock
            {
                Text = "连接信息",
                FontSize = 15,
                FontWeight = FontWeights.SemiBold,
                Margin = new Thickness(0, 0, 0, 8)
            };
            content.Children.Add(detailsHeading);

            Grid details = new Grid();
            details.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            details.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            details.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            _connectionValue = new TextBlock { Text = "未扫描", FontSize = 13, Foreground = TextBrush };
            _interfaceValue = new TextBlock { Text = "未扫描", FontSize = 13, Foreground = TextBrush };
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
            content.Children.Add(details);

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
            Loaded += async delegate { await RefreshDevicesAsync(); };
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

        private void SelectDevice(DeviceFamily device)
        {
            _selectedDevice = device;
            UpdateNavigation();
            UpdateSelectedDevice();
            int count = device == DeviceFamily.AulaF87Pro
                ? GetKeyboardCandidates().Count
                : GetMouseCandidates().Count;
            SetFooterMessage(_scanError == null
                ? String.Format("{0} 个匹配接口", count)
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
            bool keyboard = _selectedDevice == DeviceFamily.AulaF87Pro;
            List<HidEndpoint> candidates = keyboard ? GetKeyboardCandidates() : GetMouseCandidates();
            _pageTitle.Text = keyboard ? "狼蛛 AULA F87 Pro" : "ATK 蜻蜓 R1 SE 长续航版";
            _readBatteryButton.Visibility = keyboard ? Visibility.Visible : Visibility.Collapsed;
            _readBatteryButton.IsEnabled =
                keyboard && !_busy && _scanError == null && candidates.Count == 1;
            _readBatteryButton.ToolTip = GetBatteryButtonHelp(candidates.Count);
            _deviceStatus.Text = CandidateStatus(candidates.Count);
            _deviceStatus.Foreground = candidates.Count > 0 ? AccentBrush : MutedBrush;
            if (_scanError != null)
            {
                _deviceStatus.Text = "扫描失败";
                _deviceStatus.Foreground = WarningBrush;
            }
            _connectionValue.Text = _scanError != null
                ? "扫描失败 · 设备状态未知"
                : candidates.Count > 0 ? "2.4G 接收器候选" : "未发现候选接口";
            _interfaceValue.Text = _scanError != null
                ? "扫描结果不可用"
                : FormatCandidateEndpoints(candidates);

            if (keyboard && _keyboardObservation != null)
            {
                ShowBattery(_keyboardObservation);
            }
            else
            {
                _batteryValue.Text = "--%";
                _batteryValue.Foreground = TextBrush;
                _batteryStatus.Text = !keyboard
                    ? "协议待验证"
                    : _scanError != null
                        ? "扫描失败，无法确认设备"
                        : candidates.Count == 0
                            ? "未发现候选设备"
                            : candidates.Count > 1
                                ? "接口不唯一，读取已禁用"
                                : "尚未读取";
                _batteryStatus.Foreground = MutedBrush;
            }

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
                _deviceStatus.Text = CandidateStatus(
                    _selectedDevice == DeviceFamily.AulaF87Pro
                        ? GetKeyboardCandidates().Count
                        : GetMouseCandidates().Count);
                int count = _selectedDevice == DeviceFamily.AulaF87Pro
                    ? GetKeyboardCandidates().Count
                    : GetMouseCandidates().Count;
                SetFooterMessage(String.Format("扫描完成 · {0} 个匹配接口", count));
            }
            catch (Exception error)
            {
                _endpoints = new List<HidEndpoint>();
                MarkKeyboardObservationStale("扫描失败，设备状态未确认");
                _scanError = error.Message;
                SetFooterMessage(error.Message);
            }
            finally
            {
                SetBusy(false);
                UpdateSelectedDevice();
            }
        }

        private async System.Threading.Tasks.Task ReadKeyboardBatteryAsync()
        {
            List<HidEndpoint> candidates = GetKeyboardCandidates();
            if (_busy || candidates.Count != 1)
            {
                return;
            }

            _keyboardObservationPath = candidates[0].DevicePath;
            SetFooterMessage("正在读取");
            SetBusy(true);
            _batteryStatus.Text = "正在读取";
            _batteryStatus.Foreground = MutedBrush;
            try
            {
                _keyboardObservation = await _keyboardBattery.ReadAsync(
                    candidates[0],
                    TimeSpan.FromMilliseconds(1800),
                    CancellationToken.None);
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
                _keyboardObservation = BatteryObservation.Unknown(
                    DeviceFamily.AulaF87Pro,
                    DateTimeOffset.UtcNow,
                    error.GetType().Name);
                ShowBattery(_keyboardObservation);
                SetFooterMessage(error.Message);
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
                _batteryStatus.Text = observation.Detail.IndexOf(
                    "timed out",
                    StringComparison.OrdinalIgnoreCase) >= 0
                    ? "查询超时"
                    : "电量未知";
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
            return "只读取候选接口的电量，不修改设备设置";
        }

        private List<HidEndpoint> GetKeyboardCandidates()
        {
            return _endpoints.Where(delegate(HidEndpoint endpoint)
            {
                return endpoint.VendorId == 0x3554 &&
                       endpoint.ProductId == 0xFA09 &&
                       endpoint.UsagePage == 0xFF02 &&
                       endpoint.Usage == 0x0002 &&
                       endpoint.InputReportLength == 20 &&
                       endpoint.OutputReportLength == 20;
            }).ToList();
        }

        private List<HidEndpoint> GetMouseCandidates()
        {
            return _endpoints.Where(delegate(HidEndpoint endpoint)
            {
                return endpoint.VendorId == 0x3554 &&
                       (endpoint.ProductId == 0xF58E || endpoint.ProductId == 0xF58F) &&
                       (endpoint.UsagePage == 0xFF02 || endpoint.UsagePage == 0xFF04) &&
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

        private void SetFooterMessage(string message)
        {
            _footerMessage = message ?? String.Empty;
            _footerStatus.Text = _footerMessage;
            _footerStatus.ToolTip = _footerMessage;
        }
    }
}
