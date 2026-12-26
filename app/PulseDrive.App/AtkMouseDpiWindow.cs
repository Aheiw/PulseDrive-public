using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using PulseDrive.Core.Devices.Atk;
using PulseDrive.Core.Protocols.Atk;
using PulseDrive.Core.Transport;

using MessageBox = PulseDrive.App.DriverDialog;

namespace PulseDrive.App
{
    internal sealed class AtkMouseDpiWindow : Window
    {
        private static readonly Brush TextBrush = DriverTheme.Text;
        private static readonly Brush MutedBrush = DriverTheme.Muted;
        private static readonly Brush PanelBorderBrush = DriverTheme.Line;
        private static readonly Brush AccentBrush = DriverTheme.Accent;
        private static readonly Brush AccentSoftBrush = DriverTheme.AccentSoft;
        private static readonly Brush WarningBrush = DriverTheme.Warning;
        private static readonly Brush WhiteBrush = DriverTheme.Surface;

        private readonly DragonflyR1SeMouseDpiSettingsService _service;
        private readonly HidEndpoint _endpoint;
        private readonly List<ComboBox> _dpiInputs = new List<ComboBox>(8);
        private readonly List<FrameworkElement> _stageRows = new List<FrameworkElement>(8);
        private readonly ComboBox _stageCount;
        private readonly TextBlock _currentStage;
        private readonly TextBlock _status;
        private readonly Button _applyButton;
        private readonly Button _closeButton;
        private DragonflyR1SeMouseDpiConfiguration _baseline;
        private bool _changed;
        private bool _applying;
        private bool _baselineStale;

        internal AtkMouseDpiWindow(
            DragonflyR1SeMouseDpiSettingsService service,
            HidEndpoint endpoint,
            DragonflyR1SeMouseDpiConfiguration baseline)
        {
            if (service == null)
            {
                throw new ArgumentNullException("service");
            }
            if (endpoint == null)
            {
                throw new ArgumentNullException("endpoint");
            }
            if (baseline == null)
            {
                throw new ArgumentNullException("baseline");
            }

            _service = service;
            _endpoint = endpoint;
            _baseline = baseline;

            Title = "ATK 逐档 DPI";
            Width = 760;
            Height = 650;
            MinWidth = 500;
            MinHeight = 500;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            DriverTheme.Apply(this);

            Grid root = new Grid { Margin = new Thickness(22) };
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            Content = root;

            StackPanel heading = new StackPanel { Margin = new Thickness(0, 0, 0, 12) };
            heading.Children.Add(new TextBlock
            {
                Text = "逐档 DPI",
                FontSize = 16,
                FontWeight = FontWeights.Bold,
                Foreground = TextBrush
            });
            heading.Children.Add(new TextBlock
            {
                Text = FormatIdentity(baseline.Identity) + " · " +
                    (endpoint.ProductId == 0xF58F ? "USB" : "2.4G"),
                FontSize = 12,
                Foreground = MutedBrush,
                Margin = new Thickness(0, 3, 0, 0)
            });
            Grid.SetRow(heading, 0);
            root.Children.Add(heading);

            TextBlock evidence = new TextBlock
            {
                Text = "当前仅显示读取结果；设备写入与恢复尚未验证。",
                FontSize = 12,
                Foreground = WarningBrush,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 12)
            };
            Grid.SetRow(evidence, 1);
            root.Children.Add(evidence);

            Grid options = new Grid { Margin = new Thickness(0, 0, 0, 12) };
            options.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            options.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            options.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            options.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            options.Children.Add(new TextBlock
            {
                Text = "启用档数",
                VerticalAlignment = VerticalAlignment.Center,
                Foreground = MutedBrush,
                Margin = new Thickness(0, 0, 10, 0)
            });

            _stageCount = new ComboBox
            {
                MinWidth = 112,
                Height = 32,
                MinHeight = 0
            };
            AutomationProperties.SetName(_stageCount, "启用 DPI 档数");
            AutomationProperties.SetAutomationId(_stageCount, "AtkSnapshotDpiStageCount");
            for (int count = 1; count <= 8; count++)
            {
                _stageCount.Items.Add(count.ToString(CultureInfo.InvariantCulture) + " 档");
            }
            _stageCount.SelectedIndex = baseline.StageCount - 1;
            _stageCount.SelectionChanged += delegate { UpdateVisibleStages(); };
            Grid.SetColumn(_stageCount, 1);
            options.Children.Add(_stageCount);

            _currentStage = new TextBlock
            {
                Text = "当前档位：第 " + baseline.CurrentStage + " 档",
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Right,
                Foreground = MutedBrush
            };
            AutomationProperties.SetAutomationId(_currentStage, "AtkSnapshotDpiCurrentStage");
            Grid.SetColumn(_currentStage, 3);
            options.Children.Add(_currentStage);
            Grid.SetRow(options, 2);
            root.Children.Add(options);

            ScrollViewer scroll = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
            };
            UniformGrid rows = new UniformGrid { Columns = 2, Margin = new Thickness(0, 0, -8, 0) };
            scroll.SizeChanged += delegate
            {
                rows.Columns = _stageCount.SelectedIndex == 0 || scroll.ActualWidth < 600 ? 1 : 2;
            };
            byte[][] rawBlocks = baseline.CopyDpiBlocks();
            for (int stage = 0; stage < 8; stage++)
            {
                int stageIndex = stage;
                StackPanel editor = new StackPanel();
                Border row = new Border
                {
                    Margin = new Thickness(0, 0, 8, 8), Padding = new Thickness(24, 16, 24, 16),
                    CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(2),
                    Child = editor
                };
                AutomationProperties.SetAutomationId(row, "AtkSnapshotDpiCard" + (stage + 1));
                row.IsKeyboardFocusWithinChanged += delegate { UpdateStageAppearance(row, stageIndex); };
                TextBlock label = new TextBlock
                {
                    Text = "DPI " + (stage + 1),
                    VerticalAlignment = VerticalAlignment.Center,
                    Foreground = TextBrush, FontSize = 14, FontWeight = FontWeights.Medium
                };
                editor.Children.Add(label);
                Grid axis = new Grid { Margin = new Thickness(0, 12, 0, 0) };
                axis.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                axis.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                axis.Children.Add(new TextBlock
                {
                    Text = "X/Y", FontSize = 12, Foreground = MutedBrush,
                    VerticalAlignment = VerticalAlignment.Center
                });

                ComboBox input = new ComboBox
                {
                    IsEditable = true,
                    IsTextSearchEnabled = true,
                    Width = 106,
                    Height = 32,
                    MinHeight = 0,
                    VerticalContentAlignment = VerticalAlignment.Center
                };
                AutomationProperties.SetName(input, "第 " + (stage + 1) + " 档 DPI");
                AutomationProperties.SetAutomationId(input, "AtkSnapshotDpiInput" + (stage + 1));
                IList<int> supportedValues = DragonflyR1SeMouseDpiCodec.SupportedDpiValues();
                for (int index = 0; index < supportedValues.Count; index++)
                {
                    input.Items.Add(supportedValues[index].ToString(CultureInfo.InvariantCulture));
                }
                int? value = baseline.DpiValues[stage];
                input.Text = value.HasValue
                    ? value.Value.ToString(CultureInfo.InvariantCulture)
                    : baseline.XDpiValues[stage].HasValue && baseline.YDpiValues[stage].HasValue
                        ? "X " + baseline.XDpiValues[stage].Value + " / Y " + baseline.YDpiValues[stage].Value
                        : "未知原始码";
                input.IsEnabled = DragonflyR1SeConnectionClassifier.HasVerifiedSettingsWritePath(endpoint);
                input.ToolTip = BitConverter.ToString(rawBlocks[stage / 2], (stage % 2) * 4, 4);
                Grid.SetColumn(input, 1);
                axis.Children.Add(input);
                _dpiInputs.Add(input);
                editor.Children.Add(axis);
                TextBlock detail = new TextBlock
                {
                    Text = stage + 1 == baseline.CurrentStage ? "当前档位" : "DPI",
                    FontSize = 11,
                    VerticalAlignment = VerticalAlignment.Center,
                    Foreground = MutedBrush,
                    Margin = new Thickness(0, 10, 0, 0)
                };
                editor.Children.Add(detail);

                rows.Children.Add(row);
                _stageRows.Add(row);
            }
            scroll.Content = rows;
            Grid.SetRow(scroll, 3);
            root.Children.Add(scroll);

            _status = new TextBlock
            {
                Text = "读取完成 · 当前接口与恢复路径尚未确认，设备写入已关闭",
                Foreground = MutedBrush,
                FontSize = 12,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 10, 0, 10)
            };
            AutomationProperties.SetAutomationId(_status, "AtkSnapshotDpiStatus");
            Grid.SetRow(_status, 4);
            root.Children.Add(_status);

            StackPanel actions = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right
            };
            _applyButton = new Button
            {
                Content = "应用到设备",
                Padding = new Thickness(14, 7, 14, 7),
                Background = AccentSoftBrush,
                Foreground = AccentBrush,
                BorderBrush = PanelBorderBrush,
                BorderThickness = new Thickness(1),
                IsEnabled = DragonflyR1SeConnectionClassifier.HasVerifiedSettingsWritePath(endpoint),
                ToolTip = "当前鼠标接口、设备回读与恢复路径尚未确认"
            };
            _applyButton.Click += async delegate { await ApplyAsync(); };
            actions.Children.Add(_applyButton);

            _closeButton = new Button
            {
                Content = "关闭",
                Padding = new Thickness(14, 7, 14, 7),
                Margin = new Thickness(8, 0, 0, 0),
                Background = WhiteBrush,
                Foreground = TextBrush,
                BorderBrush = PanelBorderBrush,
                BorderThickness = new Thickness(1),
                IsCancel = true
            };
            actions.Children.Add(_closeButton);
            Grid.SetRow(actions, 5);
            root.Children.Add(actions);

            Closing += delegate(object sender, CancelEventArgs e)
            {
                if (_applying)
                {
                    e.Cancel = true;
                    SetStatus("写入仍在进行，请等待操作结果后再关闭窗口。", true);
                }
            };

            UpdateVisibleStages();
            _stageCount.IsEnabled = DragonflyR1SeConnectionClassifier.HasVerifiedSettingsWritePath(endpoint);
        }

        internal bool Changed
        {
            get { return _changed; }
        }

        internal bool RequiresSettingsRefresh
        {
            get { return _changed || _baselineStale; }
        }

        private async System.Threading.Tasks.Task ApplyAsync()
        {
            if (_applying)
            {
                return;
            }

            int stageCount = _stageCount.SelectedIndex + 1;
            if (stageCount < 1 || stageCount > _dpiInputs.Count)
            {
                SetStatus("请选择有效档数。", true);
                return;
            }

            List<int> dpiValues = new List<int>(stageCount);
            for (int stage = 0; stage < stageCount; stage++)
            {
                int dpi;
                byte[] encoded;
                if (!Int32.TryParse(
                        _dpiInputs[stage].Text,
                        NumberStyles.None,
                        CultureInfo.InvariantCulture,
                        out dpi) ||
                    !DragonflyR1SeMouseDpiCodec.TryEncodeStage(dpi, out encoded))
                {
                    SetStatus(
                        "第 " + (stage + 1) +
                        " 档不是官方支持的 DPI 值，请从列表选择或输入有效值。",
                        true);
                    _dpiInputs[stage].Focus();
                    return;
                }
                dpiValues.Add(dpi);
            }

            string stageChangeNotice = stageCount < _baseline.CurrentStage
                ? "\n当前使用的第 " + _baseline.CurrentStage +
                    " 档将被移除，设备会切换到第 " + stageCount + " 档。"
                : String.Empty;
            MessageBoxResult confirmation = MessageBox.Show(
                this,
                "这会修改鼠标板载 DPI 档位。写入前会复核当前数据并保存本地备份，写入后会逐块读回验证。" +
                stageChangeNotice +
                "\n此候选协议尚未在目标设备真机验证；若设备回包与候选不符，操作会停止并尝试回滚。继续？",
                "确认写入逐档 DPI",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning);
            if (confirmation != MessageBoxResult.Yes)
            {
                return;
            }

            _applying = true;
            _applyButton.IsEnabled = false;
            _closeButton.IsEnabled = false;
            _stageCount.IsEnabled = false;
            for (int stage = 0; stage < _dpiInputs.Count; stage++)
            {
                _dpiInputs[stage].IsEnabled = false;
            }
            SetStatus("正在复核设备数据并应用 DPI…", false);
            try
            {
                DragonflyR1SeMouseDpiApplyResult result = await _service.ApplyAsync(
                    _endpoint,
                    _baseline,
                    stageCount,
                    dpiValues,
                    TimeSpan.FromSeconds(30),
                    System.Threading.CancellationToken.None);
                _baseline = result.Configuration;
                _changed = _changed || result.Changed;
                _currentStage.Text = "当前档位：第 " + _baseline.CurrentStage + " 档";
                for (int stage = 0; stage < _dpiInputs.Count; stage++)
                {
                    int? dpi = _baseline.DpiValues[stage];
                    _dpiInputs[stage].Text = dpi.HasValue
                        ? dpi.Value.ToString(CultureInfo.InvariantCulture)
                        : String.Empty;
                }
                _stageCount.SelectedIndex = _baseline.StageCount - 1;
                SetStatus(
                    result.Changed
                        ? "已写入并逐块读回验证 · 本地备份：" + result.BackupPath
                        : "设置与设备当前值相同 · 未写入、未生成备份",
                    false);
            }
            catch (DragonflyR1SeMouseDpiApplyException error)
            {
                _baselineStale = !error.RollbackComplete;
                SetStatus(
                    error.RollbackComplete
                        ? "应用失败 · 已尝试回滚。备份：" + error.BackupPath
                        : "应用失败 · 设备可能部分变更，请保留备份并关闭窗口后重新读取：" + error.BackupPath,
                    true);
            }
            catch (Exception error)
            {
                _baselineStale = true;
                SetStatus("应用失败 · " + error.GetType().Name, true);
            }
            finally
            {
                _applying = false;
                _applyButton.IsEnabled = !_baselineStale &&
                    DragonflyR1SeConnectionClassifier.HasVerifiedSettingsWritePath(_endpoint);
                _closeButton.IsEnabled = true;
                bool canEdit = !_baselineStale &&
                    DragonflyR1SeConnectionClassifier.HasVerifiedSettingsWritePath(_endpoint);
                _stageCount.IsEnabled = canEdit;
                for (int stage = 0; stage < _dpiInputs.Count; stage++)
                {
                    _dpiInputs[stage].IsEnabled = canEdit;
                }
                if (_baselineStale)
                {
                    _applyButton.ToolTip = "基线已失效，请关闭窗口并重新读取设备";
                }
            }
        }

        private void UpdateVisibleStages()
        {
            int visibleCount = _stageCount.SelectedIndex + 1;
            for (int stage = 0; stage < _stageRows.Count; stage++)
            {
                _stageRows[stage].Visibility = stage < visibleCount
                    ? Visibility.Visible
                    : Visibility.Collapsed;
                Border card = (Border)_stageRows[stage];
                UpdateStageAppearance(card, stage);
            }
            UniformGrid rows = _stageRows.Count == 0 ? null : _stageRows[0].Parent as UniformGrid;
            if (rows != null)
                rows.Columns = visibleCount == 1 || rows.ActualWidth < 600 ? 1 : 2;
        }

        private void UpdateStageAppearance(Border card, int stage)
        {
            bool current = stage + 1 == _baseline.CurrentStage;
            card.BorderBrush = current ? AccentBrush :
                card.IsKeyboardFocusWithin ? DriverTheme.FocusBorder : Brushes.Transparent;
            card.Background = current ? AccentSoftBrush : DriverTheme.Fill;
        }

        private void SetStatus(string message, bool warning)
        {
            _status.Text = message;
            _status.Foreground = warning ? WarningBrush : MutedBrush;
        }

        private static string FormatIdentity(DragonflyR1SeDeviceIdentity identity)
        {
            string model = identity.Model == DragonflyR1SeModel.R1SePlus
                ? "R1 SE+"
                : identity.Model == DragonflyR1SeModel.R1Se
                    ? "R1 SE"
                    : "未知型号";
            return model + " · CID " + identity.Cid.ToString("X2", CultureInfo.InvariantCulture) +
                " / MID " + identity.Mid.ToString("X2", CultureInfo.InvariantCulture);
        }

        private static Brush Brush(string value)
        {
            return new SolidColorBrush((Color)ColorConverter.ConvertFromString(value));
        }
    }
}
