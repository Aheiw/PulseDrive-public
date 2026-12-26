using System;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using PulseDrive.Core.Devices.Aula;
using PulseDrive.Core.Transport;

namespace PulseDrive.App
{
    internal sealed class F87MusicWindow : Window
    {
        private readonly F87BoardService _service;
        private HidEndpoint _endpoint;
        private bool _endpointAssigned;
        private bool _contentDetached;
        private readonly ComboBox _mode = new ComboBox { ItemsSource = new[]
            { "音频轻舞 - 轻柔", "光彩夺目 - 摇滚", "云起雪飞 - 常规", "光场变化 - 人声",
                "溪水潺潺 - 常规", "百花争艳 - 激情", "珠落玉盘 - 摇滚", "彩云逐月 - 激情",
                "高山流水 - 激情", "飘雨如丝 - 常规", "跑马测试" }, SelectedIndex = 0 };
        private readonly ComboBox _color = new ComboBox { ItemsSource = new[] { "混色", "红", "橙", "黄", "绿", "青", "蓝", "紫", "白" },
            SelectedIndex = 0 };
        private readonly Slider _gain = new Slider { Maximum = 8, Value = 2 };
        private readonly Slider _smooth = new Slider { Maximum = .98, Value = .45 };
        private readonly ProgressBar _level = new ProgressBar { Maximum = 1, Height = 8 };
        private readonly TextBlock _status = new TextBlock { TextWrapping = TextWrapping.Wrap };
        private readonly Button _button = new Button { Content = "开启", Padding = new Thickness(8) };
        private readonly StackPanel _controls = new StackPanel();
        private readonly Grid _workspace;
        private readonly Border _controlsSurface;
        private readonly Border _monitorSurface;
        private readonly ProgressBar[] _bands = new ProgressBar[F87OfficialSpectrumProcessor.OfficialBandsHz.Length];
        private readonly StackPanel _spectrumPanel = new StackPanel { Visibility = Visibility.Collapsed };
        private readonly Border _monitorCanvasState;
        private readonly TextBlock _monitorCanvasTitle;
        private readonly TextBlock _monitorCanvasHint;
        private readonly TextBlock _monitorStatus = new TextBlock();
        private CancellationTokenSource _stop;
        private bool _closing;
        private static readonly Brush SpectrumBrush = LoadSpectrumBrush();
        internal event Action<bool> OperationStateChanged;

        public F87MusicWindow(F87BoardService service, HidEndpoint endpoint)
        {
            if (service == null) throw new ArgumentNullException("service");
            _service = service;
            _endpoint = endpoint;
            Title = "F87 Pro  ·  音乐律动";
            AulaF87Theme.Apply(this);
            Width = 760;
            Height = Math.Min(560, SystemParameters.WorkArea.Height - 36);
            MinWidth = 620;
            MinHeight = Math.Min(440, Height);
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            Grid root = new Grid { ClipToBounds = true };
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(52) });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            AutomationProperties.SetAutomationId(root, "F87MusicPage");
            Content = root;

            Border toolbar = new Border
            {
                Background = DriverTheme.Surface,
                BorderBrush = DriverTheme.Line,
                BorderThickness = new Thickness(0, 0, 0, 1),
                Padding = new Thickness(20, 0, 20, 0)
            };
            AutomationProperties.SetAutomationId(toolbar, "F87MusicToolbar");
            Grid toolbarContent = new Grid();
            toolbarContent.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            toolbarContent.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            toolbarContent.Children.Add(new TextBlock
            {
                Text = "音乐律动",
                FontSize = 14,
                FontWeight = FontWeights.SemiBold,
                VerticalAlignment = VerticalAlignment.Center,
                Foreground = DriverTheme.Headline
            });
            _button.MinWidth = 64;
            _button.Height = _button.MinHeight = 32;
            _button.FontSize = 12;
            _button.Padding = new Thickness(12, 6, 12, 6);
            _button.VerticalAlignment = VerticalAlignment.Center;
            AutomationProperties.SetName(_button, "开启或停止音乐律动");
            AutomationProperties.SetAutomationId(_button, "F87MusicRunButton");
            Grid.SetColumn(_button, 1);
            toolbarContent.Children.Add(_button);
            toolbar.Child = toolbarContent;
            root.Children.Add(toolbar);

            Grid workspace = new Grid { ClipToBounds = true };
            _workspace = workspace;
            workspace.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            workspace.RowDefinitions.Add(new RowDefinition { Height = new GridLength(0) });
            workspace.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            workspace.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(300) });
            AutomationProperties.SetAutomationId(workspace, "F87MusicWorkspace");
            ScrollViewer workspaceScroll = new ScrollViewer
            {
                Content = workspace,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
                VerticalContentAlignment = VerticalAlignment.Stretch
            };
            AutomationProperties.SetAutomationId(workspaceScroll, "F87MusicWorkspaceScroll");
            Grid.SetRow(workspaceScroll, 1);
            root.Children.Add(workspaceScroll);

            Border controlsSurface = new Border
            {
                Background = DriverTheme.Surface,
                BorderBrush = DriverTheme.Line,
                BorderThickness = new Thickness(1, 0, 0, 0),
                ClipToBounds = true
            };
            _controlsSurface = controlsSurface;
            AutomationProperties.SetAutomationId(controlsSurface, "F87MusicParameters");
            controlsSurface.Child = _controls;
            Grid.SetColumn(controlsSurface, 1);
            workspace.Children.Add(controlsSurface);
            StackPanel effectControls = AddSection("灯光效果", "F87MusicEffectSection", true);
            Add(effectControls, "效果", _mode, "F87MusicEffect");
            Add(effectControls, "颜色", _color, "F87MusicColor");
            StackPanel audioControls = AddSection("音频", "F87MusicAudioSection", false);
            Add(audioControls, "增益系数", _gain, "F87MusicGain");
            Add(audioControls, "平滑", _smooth, "F87MusicSmoothing");

            Border monitorSurface = new Border
            {
                Background = DriverTheme.Surface,
                Padding = new Thickness(20),
                MinHeight = 336,
                ClipToBounds = true
            };
            _monitorSurface = monitorSurface;
            AutomationProperties.SetAutomationId(monitorSurface, "F87MusicMonitor");
            Grid monitor = new Grid();
            monitor.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            monitor.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            monitor.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            monitor.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            StackPanel monitorHeading = new StackPanel();
            monitorHeading.Children.Add(new TextBlock
            {
                Text = "音频监视",
                FontSize = 13,
                FontWeight = FontWeights.SemiBold,
                Foreground = DriverTheme.Headline
            });
            _monitorStatus.Text = "等待开始";
            _monitorStatus.Foreground = DriverTheme.Muted;
            _monitorStatus.FontSize = 12;
            _monitorStatus.TextWrapping = TextWrapping.Wrap;
            _monitorStatus.Margin = new Thickness(0, 4, 0, 10);
            AutomationProperties.SetAutomationId(_monitorStatus, "F87MusicMonitorStatus");
            monitorHeading.Children.Add(_monitorStatus);
            monitor.Children.Add(monitorHeading);
            Border levelTrack = new Border
            {
                Background = Brushes.Transparent,
                Padding = new Thickness(0),
                Margin = new Thickness(0, 0, 0, 12)
            };
            StackPanel levelContent = new StackPanel();
            levelContent.Children.Add(new TextBlock
            {
                Text = "系统输出峰值",
                FontSize = 12,
                Foreground = DriverTheme.Secondary,
                Margin = new Thickness(0, 0, 0, 7)
            });
            _level.Background = DriverTheme.Line;
            _level.Foreground = DriverTheme.Accent;
            _level.Template = CreateMeterTemplate(false);
            AutomationProperties.SetName(_level, "系统输出峰值");
            AutomationProperties.SetAutomationId(_level, "F87MusicPeakLevel");
            levelContent.Children.Add(_level);
            levelTrack.Child = levelContent;
            Grid.SetRow(levelTrack, 1);
            monitor.Children.Add(levelTrack);
            _spectrumPanel.Orientation = Orientation.Horizontal;
            _spectrumPanel.VerticalAlignment = VerticalAlignment.Bottom;
            _spectrumPanel.HorizontalAlignment = HorizontalAlignment.Center;
            _spectrumPanel.Width = _bands.Length * 11;
            _spectrumPanel.Height = 231;
            _spectrumPanel.Background = Brushes.Transparent;
            AutomationProperties.SetAutomationId(_spectrumPanel, "F87MusicSpectrum");
            for (int i = 0; i < _bands.Length; i++)
            {
                _bands[i] = new ProgressBar
                {
                    Minimum = 0,
                    Maximum = 100,
                    Value = 0,
                    Orientation = Orientation.Vertical,
                    Width = 11,
                    Height = 231,
                    Margin = new Thickness(0),
                    VerticalAlignment = VerticalAlignment.Bottom,
                    Background = Brushes.Transparent,
                    Foreground = SpectrumBrush,
                    Template = CreateMeterTemplate(true),
                    ToolTip = F87OfficialSpectrumProcessor.OfficialBandsHz[i].ToString() + " Hz"
                };
                AutomationProperties.SetName(_bands[i],
                    F87OfficialSpectrumProcessor.OfficialBandsHz[i].ToString() + " Hz");
                AutomationProperties.SetAutomationId(_bands[i], "F87MusicBand" + i.ToString("00"));
                _spectrumPanel.Children.Add(_bands[i]);
            }
            Viewbox spectrumViewport = new Viewbox
            {
                Child = _spectrumPanel,
                Stretch = Stretch.Uniform,
                StretchDirection = StretchDirection.DownOnly,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                VerticalAlignment = VerticalAlignment.Center,
                ClipToBounds = true
            };
            AutomationProperties.SetAutomationId(spectrumViewport, "F87MusicSpectrumViewport");
            Grid.SetRow(spectrumViewport, 2);
            monitor.Children.Add(spectrumViewport);
            StackPanel canvasState = new StackPanel
            {
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(16),
                IsHitTestVisible = false
            };
            OfficialVectorIcon musicIcon = new OfficialVectorIcon("music")
            {
                Width = 48,
                Height = 48,
                Foreground = DriverTheme.Muted,
                Opacity = .6,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 0, 0, 12)
            };
            AutomationProperties.SetAutomationId(musicIcon, "F87MusicCanvasIcon");
            canvasState.Children.Add(musicIcon);
            _monitorCanvasTitle = new TextBlock
            {
                Text = "实时频谱待命",
                FontSize = 18,
                FontWeight = FontWeights.SemiBold,
                Foreground = DriverTheme.Headline,
                TextAlignment = TextAlignment.Center
            };
            AutomationProperties.SetAutomationId(_monitorCanvasTitle, "F87MusicCanvasTitle");
            canvasState.Children.Add(_monitorCanvasTitle);
            _monitorCanvasHint = new TextBlock
            {
                Text = "音频监视：未启动",
                FontSize = 13,
                Foreground = DriverTheme.Secondary,
                TextAlignment = TextAlignment.Center,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 8, 0, 0)
            };
            AutomationProperties.SetAutomationId(_monitorCanvasHint, "F87MusicCanvasHint");
            canvasState.Children.Add(_monitorCanvasHint);
            Border monitorCanvasState = new Border
            {
                Background = Brushes.Transparent,
                Child = canvasState,
                IsHitTestVisible = false
            };
            _monitorCanvasState = monitorCanvasState;
            AutomationProperties.SetAutomationId(monitorCanvasState, "F87MusicCanvasState");
            Grid.SetRow(monitorCanvasState, 2);
            monitor.Children.Add(monitorCanvasState);
            TextBlock frequencyCaption = new TextBlock
            {
                Text = "23 频段",
                FontSize = 11,
                Foreground = DriverTheme.Muted,
                HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(0, 6, 0, 0)
            };
            frequencyCaption.SetBinding(UIElement.VisibilityProperty,
                new Binding("Visibility") { Source = _spectrumPanel });
            Grid.SetRow(frequencyCaption, 3);
            monitor.Children.Add(frequencyCaption);
            monitorSurface.Child = monitor;
            workspace.Children.Add(monitorSurface);
            workspace.SizeChanged += delegate { UpdateEmbeddedLayout(); };

            Border statusBar = new Border
            {
                Background = DriverTheme.Surface,
                BorderBrush = DriverTheme.Line,
                BorderThickness = new Thickness(0, 1, 0, 0),
                Padding = new Thickness(14, 8, 14, 8)
            };
            _status.Text = "默认播放设备  ·  未开始";
            _status.FontSize = 11;
            _status.Foreground = DriverTheme.Secondary;
            AutomationProperties.SetAutomationId(_status, "F87MusicStatus");
            statusBar.Child = _status;
            Grid.SetRow(statusBar, 2);
            root.Children.Add(statusBar);
            _button.Click += async delegate
            {
                if (_stop != null) { _stop.Cancel(); return; }
                if (_endpoint == null) { _status.Text = "请通过 USB 连接一台 F87 Pro 并刷新。"; return; }
                _stop = new CancellationTokenSource();
                if (OperationStateChanged != null) OperationStateChanged(true);
                _controls.IsEnabled = false;
                _button.Content = "关闭";
                _monitorStatus.Text = "正在启动音频监视";
                SetMonitorCanvasState("正在启动音频监视", "正在检测系统音频输出", false);
                DispatcherTimer timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(30) };
                try
                {
                    int[] colors = { 0, 0xFF1818, 0xFF6600, 0xFFDD00, 0x00FF44, 0x11CCFF, 0x2255FF, 0xAA22FF, 0xFFFFFF };
                    F87Music music = new F87Music(_mode.SelectedIndex + 1,
                        _color.SelectedIndex == 0 ? (int?)null : colors[_color.SelectedIndex], _gain.Value, _smooth.Value);
                    int windowFrames = Math.Max(1, Math.Min(12, 1 + (int)Math.Round(_smooth.Value * 10)));
                    F87OfficialSpectrumProcessor processor = new F87OfficialSpectrumProcessor(_gain.Value, windowFrames);
                    using (OutputMeter meter = new OutputMeter())
                    using (LoopbackSpectrumReader loopback = LoopbackSpectrumReader.TryCreate(processor))
                    {
                        _monitorStatus.Text = loopback == null
                            ? "系统频谱不可用 · 显示输出峰值"
                            : "实时系统音频 · 23 频段";
                        SetMonitorCanvasState(
                            loopback == null ? "实时频谱不可用" : String.Empty,
                            loopback == null ? "当前仅显示系统输出峰值" : String.Empty,
                            loopback != null);
                        double peak = 0;
                        int[] bands = new int[F87OfficialSpectrumProcessor.OfficialBandsHz.Length];
                        string audioError = null;
                        timer.Tick += delegate
                        {
                            try
                            {
                                double currentPeak = meter.Read();
                                Volatile.Write(ref peak, currentPeak);
                                _level.Value = currentPeak;
                                if (loopback != null)
                                {
                                    int[] next = loopback.ReadBands();
                                    Volatile.Write(ref bands, next);
                                    for (int i = 0; i < _bands.Length && i < next.Length; i++)
                                        _bands[i].Value = next[i];
                                }
                            }
                            catch (COMException error)
                            {
                                timer.Stop();
                                audioError = error.Message;
                                _stop.Cancel();
                            }
                        };
                        timer.Start();
                        _status.Text = "备份并核对配置后开始播放";
                        if (loopback != null)
                            await _service.PlayMusicAsync(_endpoint, music, () => Volatile.Read(ref bands), _stop.Token);
                        else
                            await _service.PlayMusicAsync(_endpoint, music, () => Volatile.Read(ref peak), _stop.Token);
                        _status.Text = audioError == null ? "已停止，板载配置核对一致" :
                            "播放设备不可用，板载配置已核对：" + audioError;
                    }
                }
                catch (OperationCanceledException) { _status.Text = "已取消"; }
                catch (Exception ex) { _status.Text = ex.Message; }
                finally
                {
                    timer.Stop();
                    _stop.Dispose();
                    _stop = null;
                    _controls.IsEnabled = true;
                    _button.Content = "开启";
                    _level.Value = 0;
                    SetMonitorCanvasState(
                        "实时频谱待命",
                        "音频监视：未启动",
                        false);
                    _monitorStatus.Text = "等待开始";
                    if (OperationStateChanged != null) OperationStateChanged(false);
                    if (_closing) Close();
                }
            };
            Closing += delegate(object sender, System.ComponentModel.CancelEventArgs args)
            {
                if (_stop == null) return;
                args.Cancel = _closing = true;
                _stop.Cancel();
            };
        }

        internal UIElement DetachContent()
        {
            if (_contentDetached)
                throw new InvalidOperationException("Music page content was already detached.");
            UIElement content = Content as UIElement;
            if (content == null)
                throw new InvalidOperationException("Music page content is unavailable.");
            Content = null;
            ((FrameworkElement)content).Margin = new Thickness(0);
            _contentDetached = true;
            return content;
        }

        internal void SetEndpoint(HidEndpoint endpoint)
        {
            if (_stop != null)
                throw new InvalidOperationException("Cannot change the keyboard endpoint while music is running.");
            bool sameEndpoint = Object.ReferenceEquals(_endpoint, endpoint) ||
                (_endpoint != null && endpoint != null &&
                String.Equals(_endpoint.DevicePath, endpoint.DevicePath, StringComparison.OrdinalIgnoreCase));
            _endpoint = endpoint;
            if (_endpointAssigned && sameEndpoint) return;
            _endpointAssigned = true;
            _status.Text = endpoint == null
                ? "请通过 USB 连接一台 F87 Pro 并刷新。"
                : "默认播放设备  ·  未开始";
        }

        internal bool IsOperating
        {
            get { return _stop != null; }
        }

        internal bool CancelOperation()
        {
            if (_stop == null) return false;
            _stop.Cancel();
            return true;
        }

        private void UpdateEmbeddedLayout()
        {
            bool stacked = _workspace.ActualWidth < 640;
            _workspace.RowDefinitions[0].Height = stacked
                ? GridLength.Auto
                : new GridLength(1, GridUnitType.Star);
            _workspace.RowDefinitions[1].Height = stacked
                ? GridLength.Auto
                : new GridLength(0);
            _workspace.ColumnDefinitions[0].Width = new GridLength(1, GridUnitType.Star);
            _workspace.ColumnDefinitions[1].Width = stacked
                ? new GridLength(0)
                : new GridLength(300);
            Grid.SetColumn(_controlsSurface, stacked ? 0 : 1);
            Grid.SetRow(_controlsSurface, stacked ? 1 : 0);
            Grid.SetColumnSpan(_controlsSurface, stacked ? 2 : 1);
            Grid.SetColumn(_monitorSurface, 0);
            Grid.SetRow(_monitorSurface, 0);
            Grid.SetColumnSpan(_monitorSurface, stacked ? 2 : 1);
            _controlsSurface.BorderThickness = stacked
                ? new Thickness(0, 1, 0, 0)
                : new Thickness(1, 0, 0, 0);
        }

        private void SetMonitorCanvasState(string title, string hint, bool hasLiveSpectrum)
        {
            _monitorCanvasTitle.Text = title;
            _monitorCanvasHint.Text = hint;
            _monitorCanvasState.Visibility = hasLiveSpectrum
                ? Visibility.Collapsed
                : Visibility.Visible;
            _spectrumPanel.Visibility = hasLiveSpectrum
                ? Visibility.Visible
                : Visibility.Collapsed;
        }

        private static Brush LoadSpectrumBrush()
        {
            using (System.IO.Stream stream = typeof(F87MusicWindow).Assembly.GetManifestResourceStream(
                "PulseDrive.App.Assets.OfficialAula.audio_bar.png"))
            {
                if (stream == null) return AulaF87Theme.Accent;
                BitmapImage image = new BitmapImage();
                image.BeginInit();
                image.CacheOption = BitmapCacheOption.OnLoad;
                image.StreamSource = stream;
                image.EndInit();
                image.Freeze();
                ImageBrush brush = new ImageBrush(image)
                {
                    Stretch = Stretch.Fill,
                    RelativeTransform = new RotateTransform(90, .5, .5)
                };
                brush.Freeze();
                return brush;
            }
        }

        private static ControlTemplate CreateMeterTemplate(bool vertical)
        {
            ControlTemplate template = new ControlTemplate(typeof(ProgressBar));
            FrameworkElementFactory root = new FrameworkElementFactory(typeof(Grid));
            root.SetValue(UIElement.ClipToBoundsProperty, true);
            if (vertical)
                root.SetValue(FrameworkElement.LayoutTransformProperty, new RotateTransform(270));
            FrameworkElementFactory track = new FrameworkElementFactory(typeof(Border));
            track.Name = "PART_Track";
            track.SetValue(Border.BackgroundProperty,
                new TemplateBindingExtension(Control.BackgroundProperty));
            root.AppendChild(track);
            FrameworkElementFactory indicator = new FrameworkElementFactory(typeof(Grid));
            indicator.Name = "PART_Indicator";
            indicator.SetValue(UIElement.ClipToBoundsProperty, true);
            indicator.SetValue(FrameworkElement.HorizontalAlignmentProperty,
                HorizontalAlignment.Left);
            indicator.SetValue(FrameworkElement.VerticalAlignmentProperty,
                VerticalAlignment.Stretch);
            FrameworkElementFactory fill = new FrameworkElementFactory(typeof(Border));
            fill.SetValue(Border.BackgroundProperty,
                new TemplateBindingExtension(Control.ForegroundProperty));
            if (vertical)
            {
                // ProgressBar sizes PART_Indicator horizontally; rotate the complete meter.
                fill.SetValue(FrameworkElement.WidthProperty, 231.0);
                fill.SetValue(FrameworkElement.HeightProperty, 11.0);
                fill.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Left);
            }
            indicator.AppendChild(fill);
            root.AppendChild(indicator);
            template.VisualTree = root;
            return template;
        }

        private StackPanel AddSection(string title, string automationId, bool separator)
        {
            StackPanel section = new StackPanel();
            section.Children.Add(new TextBlock
            {
                Text = title,
                Foreground = DriverTheme.Headline,
                FontSize = 13,
                FontWeight = FontWeights.SemiBold,
                Margin = new Thickness(14, 12, 14, 12)
            });
            StackPanel body = new StackPanel { Margin = new Thickness(14, 0, 14, 14) };
            section.Children.Add(body);
            Border surface = new Border
            {
                BorderBrush = DriverTheme.Line,
                BorderThickness = new Thickness(0, 0, 0, separator ? 1 : 0),
                Child = section
            };
            AutomationProperties.SetAutomationId(surface, automationId);
            _controls.Children.Add(surface);
            return body;
        }

        private static void Add(StackPanel parent, string title, Control control, string automationId)
        {
            TextBlock label = new TextBlock
            {
                Text = title,
                Foreground = DriverTheme.Secondary,
                FontSize = 12
            };
            parent.Children.Add(label);
            AutomationProperties.SetLabeledBy(control, label);
            AutomationProperties.SetAutomationId(control, automationId);
            control.Margin = new Thickness(0, 6, 0, 12);
            control.FontSize = 12;
            if (control is ComboBox) control.Padding = new Thickness(8, 4, 8, 4);
            control.HorizontalAlignment = HorizontalAlignment.Stretch;
            parent.Children.Add(control);
        }

        // Read only the default render endpoint's amplitude, never microphone or PCM data saved to disk.
        private sealed class OutputMeter : IDisposable
        {
            [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
            private class DeviceEnumerator { }
            [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
            internal interface IDevices
            {
                void EnumAudioEndpoints(int flow, int mask, out IntPtr collection);
                void GetDefaultAudioEndpoint(int flow, int role, out IDevice device);
            }
            [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
            internal interface IDevice
            {
                void Activate(ref Guid iid, int context, IntPtr parameters, [MarshalAs(UnmanagedType.IUnknown)] out object result);
                void OpenPropertyStore(int access, out IntPtr store);
                void GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
            }
            [ComImport, Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
            private interface IMeter { void GetPeakValue(out float peak); }
            private readonly IDevices _devices;
            private readonly Stopwatch _poll = Stopwatch.StartNew();
            private IMeter _meter;
            private string _id;
            public OutputMeter()
            {
                _devices = (IDevices)new DeviceEnumerator();
                try { Refresh(); }
                catch { Marshal.ReleaseComObject(_devices); throw; }
            }
            private void Refresh()
            {
                IDevice output = null;
                try
                {
                    _devices.GetDefaultAudioEndpoint(0, 1, out output);
                    string id;
                    output.GetId(out id);
                    _poll.Restart();
                    if (_meter != null && id == _id) return;
                    object instance;
                    Guid iid = typeof(IMeter).GUID;
                    output.Activate(ref iid, 23, IntPtr.Zero, out instance);
                    if (_meter != null) Marshal.ReleaseComObject(_meter);
                    _meter = (IMeter)instance;
                    _id = id;
                }
                finally
                {
                    if (output != null) Marshal.ReleaseComObject(output);
                }
            }
            public double Read()
            {
                if (_poll.ElapsedMilliseconds >= 1000) Refresh();
                float result;
                _meter.GetPeakValue(out result);
                return result;
            }
            public void Dispose()
            {
                if (_meter != null) { Marshal.ReleaseComObject(_meter); _meter = null; }
                Marshal.ReleaseComObject(_devices);
            }
        }

        private sealed class LoopbackSpectrumReader : IDisposable
        {
            [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
            private class DeviceEnumerator { }
            [ComImport, Guid("1CB9AD4C-DBFA-4C32-B178-C2F568A703B2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
            private interface IAudioClient
            {
                void Initialize(int shareMode, int streamFlags, long hnsBufferDuration, long hnsPeriodicity, IntPtr format, IntPtr audioSessionGuid);
                void GetBufferSize(out uint numBufferFrames);
                void GetStreamLatency(out long phnsLatency);
                void GetCurrentPadding(out uint numPaddingFrames);
                int IsFormatSupported(int shareMode, IntPtr format, out IntPtr closestMatch);
                void GetMixFormat(out IntPtr deviceFormat);
                void GetDevicePeriod(out long defaultDevicePeriod, out long minimumDevicePeriod);
                void Start();
                void Stop();
                void Reset();
                void SetEventHandle(IntPtr eventHandle);
                void GetService(ref Guid riid, [MarshalAs(UnmanagedType.IUnknown)] out object service);
            }
            [ComImport, Guid("C8ADBD64-E71E-48A0-A4DE-185C395CD317"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
            private interface IAudioCaptureClient
            {
                void GetBuffer(out IntPtr data, out uint numFramesToRead, out uint flags, out ulong devicePosition, out ulong qpcPosition);
                void ReleaseBuffer(uint numFramesRead);
                void GetNextPacketSize(out uint numFramesInNextPacket);
            }

            private readonly F87OfficialSpectrumProcessor _processor;
            private readonly IAudioClient _client;
            private readonly IAudioCaptureClient _capture;
            private readonly int _channels;
            private readonly int _sampleRate;
            private readonly int _bitsPerSample;
            private readonly float[] _scratch = new float[4096 * 2];
            private int[] _lastBands = new int[F87OfficialSpectrumProcessor.OfficialBandsHz.Length];

            private LoopbackSpectrumReader(
                F87OfficialSpectrumProcessor processor,
                IAudioClient client,
                IAudioCaptureClient capture,
                int channels,
                int sampleRate,
                int bitsPerSample)
            {
                _processor = processor;
                _client = client;
                _capture = capture;
                _channels = channels;
                _sampleRate = sampleRate;
                _bitsPerSample = bitsPerSample;
            }

            public static LoopbackSpectrumReader TryCreate(F87OfficialSpectrumProcessor processor)
            {
                OutputMeter.IDevices devices = null;
                OutputMeter.IDevice output = null;
                IntPtr formatPtr = IntPtr.Zero;
                try
                {
                    devices = (OutputMeter.IDevices)new DeviceEnumerator();
                    devices.GetDefaultAudioEndpoint(0, 1, out output);
                    object clientObj;
                    Guid clientIid = typeof(IAudioClient).GUID;
                    output.Activate(ref clientIid, 23, IntPtr.Zero, out clientObj);
                    IAudioClient client = (IAudioClient)clientObj;
                    client.GetMixFormat(out formatPtr);
                    int channels = Marshal.ReadInt16(formatPtr, 2);
                    int sampleRate = Marshal.ReadInt32(formatPtr, 4);
                    int bitsPerSample = Marshal.ReadInt16(formatPtr, 14);
                    const int AudclntStreamFlagsLoopback = 0x00020000;
                    client.Initialize(0, AudclntStreamFlagsLoopback, 10000000, 0, formatPtr, IntPtr.Zero);
                    object captureObj;
                    Guid captureIid = typeof(IAudioCaptureClient).GUID;
                    client.GetService(ref captureIid, out captureObj);
                    IAudioCaptureClient capture = (IAudioCaptureClient)captureObj;
                    client.Start();
                    return new LoopbackSpectrumReader(processor, client, capture, channels, sampleRate, bitsPerSample);
                }
                catch
                {
                    return null;
                }
                finally
                {
                    if (formatPtr != IntPtr.Zero) Marshal.FreeCoTaskMem(formatPtr);
                    if (output != null) Marshal.ReleaseComObject(output);
                    if (devices != null) Marshal.ReleaseComObject(devices);
                }
            }

            public int[] ReadBands()
            {
                int totalSamples = 0;
                uint nextPacket;
                _capture.GetNextPacketSize(out nextPacket);
                while (nextPacket > 0)
                {
                    IntPtr data;
                    uint frames;
                    uint flags;
                    ulong devPos;
                    ulong qpcPos;
                    _capture.GetBuffer(out data, out frames, out flags, out devPos, out qpcPos);
                    try
                    {
                        bool silent = (flags & 0x2) != 0;
                        int count = (int)frames * _channels;
                        if (!silent && _bitsPerSample == 32 && count > 0)
                        {
                            int copy = Math.Min(count, _scratch.Length);
                            Marshal.Copy(data, _scratch, 0, copy);
                            totalSamples = copy;
                        }
                    }
                    finally
                    {
                        _capture.ReleaseBuffer(frames);
                    }
                    _capture.GetNextPacketSize(out nextPacket);
                }
                if (totalSamples > 0)
                    _lastBands = _processor.ProcessPcmFloat(_scratch, totalSamples, _channels, _sampleRate);
                return _lastBands;
            }

            public void Dispose()
            {
                try { _client.Stop(); } catch { }
                if (_capture != null) Marshal.ReleaseComObject(_capture);
                if (_client != null) Marshal.ReleaseComObject(_client);
            }
        }
    }
}
