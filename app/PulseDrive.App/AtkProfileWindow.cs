using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Win32;
using PulseDrive.Core.Devices.Atk;
using PulseDrive.Core.Profiles;
using PulseDrive.Core.Protocols.Atk;
using PulseDrive.Core.Transport;

namespace PulseDrive.App
{
    internal sealed class AtkProfileWindow : Window
    {
        private readonly DragonflyR1SeConfigurationService _service;
        private readonly HidEndpoint _endpoint;
        private readonly TabControl _tabs = new TabControl();
        private readonly TextBlock _status = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(4, 8, 4, 8) };
        private readonly WrapPanel _commands = new WrapPanel();
        private readonly ProgressBar _busyIndicator = new ProgressBar
        {
            Height = 3,
            IsIndeterminate = true,
            Visibility = Visibility.Collapsed,
            Margin = new Thickness(0, 0, 0, 8)
        };
        private readonly Button _cancel;
        private readonly List<Action> _update = new List<Action>();
        private AtkMouseProfile _profile;
        private DragonflyR1SeRawBackup _loaded;
        private CancellationTokenSource _operation;
        private int _initialTabIndex;
        private static readonly Dictionary<int, string> KeysByCode = BuildKeys();
        private const string Filter = "ATK 鼠标配置 (*.pdatk)|*.pdatk";
        private static readonly Brush WindowBrush = Brush("#EAECF0");
        private static readonly Brush SurfaceBrush = Brush("#F7F8FA");
        private static readonly Brush SoftSurfaceBrush = Brush("#E4E6EB");
        private static readonly Brush TextBrush = Brush("#20232A");
        private static readonly Brush MutedBrush = Brush("#6D727C");
        private static readonly Brush BorderColor = Brush("#D5D8DF");
        private static readonly Brush AccentBrush = Brush("#D86F2A");
        private static readonly Brush AccentSoftBrush = Brush("#F6E9E0");

        public AtkProfileWindow(DragonflyR1SeConfigurationService service, HidEndpoint endpoint)
        {
            _service = service;
            _endpoint = endpoint;
            Title = "ATK / VXE R1 SE+  ·  配置编辑器";
            Width = 920;
            Height = Math.Min(740, SystemParameters.WorkArea.Height - 24);
            MinWidth = 660;
            MinHeight = 400;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            Background = WindowBrush;
            Foreground = TextBrush;
            FontFamily = new FontFamily("Microsoft YaHei UI, Segoe UI");
            InstallLocalStyles();
            DockPanel body = new DockPanel { Margin = new Thickness(20) };
            Content = body;
            Border commandBar = new Border
            {
                Background = SurfaceBrush,
                BorderBrush = BorderColor,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(7),
                Margin = new Thickness(0, 0, 0, 12),
                Child = _commands
            };
            DockPanel.SetDock(commandBar, Dock.Top);
            body.Children.Add(commandBar);
            _commands.Children.Add(Command("新建", delegate { Reset(new AtkMouseProfile()); }));
            _commands.Children.Add(Command("打开配置", delegate
            {
                OpenFileDialog dialog = new OpenFileDialog { Filter = Filter };
                if (dialog.ShowDialog(this) == true) Reset(AtkMouseProfile.Load(dialog.FileName));
            }));
            _commands.Children.Add(Command("保存配置", delegate
            {
                Capture();
                SaveFileDialog dialog = new SaveFileDialog { Filter = Filter, FileName = "R1-SE.pdatk", DefaultExt = ".pdatk" };
                if (dialog.ShowDialog(this) != true) return;
                _profile.Save(dialog.FileName);
                _status.Text = "已保存  " + dialog.FileName;
            }));
            _commands.Children.Add(Command("对照原始备份", delegate
            {
                Capture();
                OpenFileDialog dialog = new OpenFileDialog { Filter = "ATK 原始备份 (*.pdr1raw)|*.pdr1raw" };
                if (dialog.ShowDialog(this) != true) return;
                DragonflyR1SeRawBackup backup = DragonflyR1SeRawBackupFile.Load(dialog.FileName);
                _status.Text = "档案 " + backup.ProfileIndex + "  ·  " + _profile.CreateDraft(backup).ChangedBlockCount +
                    " 个数据块将发生变化";
            }));
            _commands.Children.Add(Command("从备份编辑", delegate
            {
                OpenFileDialog file = new OpenFileDialog { Filter = "鼠标备份 (*.pdr1raw)|*.pdr1raw" };
                if (file.ShowDialog(this) == true) Reset(AtkMouseProfile.FromBackup(DragonflyR1SeRawBackupFile.Load(file.FileName)));
            }));
            _commands.Children.Add(Command("载入设备", async delegate { await ReviewAsync(true); }));
            _commands.Children.Add(Command("核对并应用", async delegate { await ReviewAsync(false); }));
            _cancel = Command("取消操作", delegate { if (_operation != null) _operation.Cancel(); });
            _cancel.Visibility = Visibility.Collapsed;
            DockPanel.SetDock(_cancel, Dock.Bottom);
            body.Children.Add(_cancel);
            StackPanel statusContent = new StackPanel();
            statusContent.Children.Add(_busyIndicator);
            statusContent.Children.Add(_status);
            Border statusBar = new Border
            {
                Background = SurfaceBrush,
                BorderBrush = BorderBrush,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(10, 4, 10, 4),
                Margin = new Thickness(0, 10, 0, 0),
                Child = statusContent
            };
            DockPanel.SetDock(statusBar, Dock.Bottom);
            body.Children.Add(statusBar);
            body.Children.Add(_tabs);
            Closing += delegate(object sender, System.ComponentModel.CancelEventArgs e)
            {
                if (_operation != null) { e.Cancel = true; _operation.Cancel(); }
            };
            Reset(new AtkMouseProfile());
            Loaded += async delegate
            {
                if (LoadOnOpen) await ReviewAsync(true);
                else SelectInitialTab();
            };
        }

        internal int InitialTabIndex
        {
            get { return _initialTabIndex; }
            set { _initialTabIndex = Math.Max(0, value); }
        }

        private void InstallLocalStyles()
        {
            Style button = new Style(typeof(Button));
            button.Setters.Add(new Setter(Control.BackgroundProperty, SurfaceBrush));
            button.Setters.Add(new Setter(Control.ForegroundProperty, TextBrush));
            button.Setters.Add(new Setter(Control.BorderBrushProperty, BorderColor));
            button.Setters.Add(new Setter(Control.BorderThicknessProperty, new Thickness(1)));
            button.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(11, 6, 11, 6)));
            button.Setters.Add(new Setter(FrameworkElement.MinHeightProperty, 34.0));
            button.Setters.Add(new Setter(Control.FontSizeProperty, 12.0));
            button.Setters.Add(new Setter(Control.CursorProperty, Cursors.Hand));
            ControlTemplate buttonTemplate = new ControlTemplate(typeof(Button));
            FrameworkElementFactory buttonBorder = new FrameworkElementFactory(typeof(Border));
            buttonBorder.Name = "ButtonBorder";
            buttonBorder.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
            buttonBorder.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(Control.BorderBrushProperty));
            buttonBorder.SetValue(Border.BorderThicknessProperty, new TemplateBindingExtension(Control.BorderThicknessProperty));
            buttonBorder.SetValue(Border.CornerRadiusProperty, new CornerRadius(6));
            buttonBorder.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Control.PaddingProperty));
            FrameworkElementFactory buttonContent = new FrameworkElementFactory(typeof(ContentPresenter));
            buttonContent.SetValue(ContentPresenter.HorizontalAlignmentProperty,
                new TemplateBindingExtension(Control.HorizontalContentAlignmentProperty));
            buttonContent.SetValue(ContentPresenter.VerticalAlignmentProperty,
                new TemplateBindingExtension(Control.VerticalContentAlignmentProperty));
            buttonBorder.AppendChild(buttonContent);
            buttonTemplate.VisualTree = buttonBorder;
            Trigger hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            hover.Setters.Add(new Setter(UIElement.OpacityProperty, 0.88, "ButtonBorder"));
            buttonTemplate.Triggers.Add(hover);
            Trigger pressed = new Trigger
            {
                Property = System.Windows.Controls.Primitives.ButtonBase.IsPressedProperty,
                Value = true
            };
            pressed.Setters.Add(new Setter(UIElement.OpacityProperty, 0.74, "ButtonBorder"));
            buttonTemplate.Triggers.Add(pressed);
            Trigger disabled = new Trigger { Property = UIElement.IsEnabledProperty, Value = false };
            disabled.Setters.Add(new Setter(UIElement.OpacityProperty, 0.5, "ButtonBorder"));
            buttonTemplate.Triggers.Add(disabled);
            button.Setters.Add(new Setter(Control.TemplateProperty, buttonTemplate));
            Resources.Add(typeof(Button), button);

            Style tabs = new Style(typeof(TabControl));
            tabs.Setters.Add(new Setter(Control.BackgroundProperty, Brushes.Transparent));
            tabs.Setters.Add(new Setter(Control.BorderThicknessProperty, new Thickness(0)));
            tabs.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(0)));
            Resources.Add(typeof(TabControl), tabs);

            Style tabItem = new Style(typeof(TabItem));
            tabItem.Setters.Add(new Setter(Control.ForegroundProperty, MutedBrush));
            tabItem.Setters.Add(new Setter(Control.FontSizeProperty, 12.0));
            tabItem.Setters.Add(new Setter(Control.FontWeightProperty, FontWeights.Medium));
            tabItem.Setters.Add(new Setter(Control.BackgroundProperty, Brushes.Transparent));
            tabItem.Setters.Add(new Setter(Control.BorderBrushProperty, Brushes.Transparent));
            ControlTemplate tabTemplate = new ControlTemplate(typeof(TabItem));
            FrameworkElementFactory tabBorder = new FrameworkElementFactory(typeof(Border));
            tabBorder.Name = "TabBorder";
            tabBorder.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
            tabBorder.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(Control.BorderBrushProperty));
            tabBorder.SetValue(Border.BorderThicknessProperty, new TemplateBindingExtension(Control.BorderThicknessProperty));
            tabBorder.SetValue(Border.CornerRadiusProperty, new CornerRadius(6));
            tabBorder.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Control.PaddingProperty));
            FrameworkElementFactory tabContent = new FrameworkElementFactory(typeof(ContentPresenter));
            tabContent.SetValue(ContentPresenter.ContentSourceProperty, "Header");
            tabContent.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            tabContent.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            tabBorder.AppendChild(tabContent);
            tabTemplate.VisualTree = tabBorder;
            Trigger tabHover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            tabHover.Setters.Add(new Setter(Control.BackgroundProperty, SoftSurfaceBrush));
            tabTemplate.Triggers.Add(tabHover);
            Trigger selected = new Trigger { Property = TabItem.IsSelectedProperty, Value = true };
            selected.Setters.Add(new Setter(Control.BackgroundProperty, AccentSoftBrush));
            selected.Setters.Add(new Setter(Control.ForegroundProperty, AccentBrush));
            selected.Setters.Add(new Setter(Control.BorderBrushProperty, AccentBrush));
            selected.Setters.Add(new Setter(Control.BorderThicknessProperty, new Thickness(1)));
            tabTemplate.Triggers.Add(selected);
            tabItem.Setters.Add(new Setter(Control.TemplateProperty, tabTemplate));
            Resources.Add(typeof(TabItem), tabItem);

            Style textBlock = new Style(typeof(TextBlock));
            textBlock.Setters.Add(new Setter(TextBlock.ForegroundProperty, TextBrush));
            Resources.Add(typeof(TextBlock), textBlock);

            Style comboBox = new Style(typeof(ComboBox));
            comboBox.Setters.Add(new Setter(Control.BackgroundProperty, SurfaceBrush));
            comboBox.Setters.Add(new Setter(Control.ForegroundProperty, TextBrush));
            comboBox.Setters.Add(new Setter(Control.BorderBrushProperty, BorderColor));
            comboBox.Setters.Add(new Setter(Control.BorderThicknessProperty, new Thickness(1)));
            comboBox.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(7, 4, 7, 4)));
            comboBox.Setters.Add(new Setter(FrameworkElement.MinHeightProperty, 32.0));
            comboBox.Setters.Add(new Setter(Control.FontSizeProperty, 12.0));
            Resources.Add(typeof(ComboBox), comboBox);

            Style textBox = new Style(typeof(TextBox));
            textBox.Setters.Add(new Setter(Control.BackgroundProperty, SurfaceBrush));
            textBox.Setters.Add(new Setter(Control.ForegroundProperty, TextBrush));
            textBox.Setters.Add(new Setter(Control.BorderBrushProperty, BorderColor));
            textBox.Setters.Add(new Setter(Control.BorderThicknessProperty, new Thickness(1)));
            textBox.Setters.Add(new Setter(Control.FontSizeProperty, 12.0));
            Resources.Add(typeof(TextBox), textBox);

            Style listBox = new Style(typeof(ListBox));
            listBox.Setters.Add(new Setter(Control.BackgroundProperty, SurfaceBrush));
            listBox.Setters.Add(new Setter(Control.ForegroundProperty, TextBrush));
            listBox.Setters.Add(new Setter(Control.BorderBrushProperty, BorderColor));
            listBox.Setters.Add(new Setter(Control.BorderThicknessProperty, new Thickness(1)));
            Resources.Add(typeof(ListBox), listBox);

            Style expander = new Style(typeof(Expander));
            expander.Setters.Add(new Setter(Control.ForegroundProperty, TextBrush));
            expander.Setters.Add(new Setter(Control.BorderBrushProperty, BorderColor));
            Resources.Add(typeof(Expander), expander);

            Style checkBox = new Style(typeof(CheckBox));
            checkBox.Setters.Add(new Setter(Control.ForegroundProperty, TextBrush));
            checkBox.Setters.Add(new Setter(FrameworkElement.MinHeightProperty, 30.0));
            Resources.Add(typeof(CheckBox), checkBox);

            Style progressBar = new Style(typeof(ProgressBar));
            progressBar.Setters.Add(new Setter(Control.ForegroundProperty, AccentBrush));
            progressBar.Setters.Add(new Setter(Control.BackgroundProperty, SoftSurfaceBrush));
            Resources.Add(typeof(ProgressBar), progressBar);
        }

        private void SelectInitialTab()
        {
            if (_tabs.Items.Count == 0) return;
            _tabs.SelectedIndex = Math.Min(_initialTabIndex, _tabs.Items.Count - 1);
        }

        private void Capture()
        {
            foreach (Action read in _update) read();
            _profile.Validate();
        }

        internal bool LoadOnOpen { get; set; }

        private async System.Threading.Tasks.Task ReviewAsync(bool load, int switchTo = -1)
        {
            if (_operation != null) return;
            try
            {
                if (!load) Capture();
                if (_endpoint == null) throw new InvalidOperationException("请连接唯一的鼠标控制接口并刷新设备。");
                _operation = new CancellationTokenSource();
                _commands.IsEnabled = _tabs.IsEnabled = false;
                _cancel.Visibility = Visibility.Visible;
                _busyIndicator.Visibility = Visibility.Visible;
                _status.Text = "正在核对设备身份、当前配置与七个宏槽";
                TimeSpan timeout = TimeSpan.FromMinutes(2);
                DragonflyR1SeRawBackup raw = await _service.ReadCompleteAsync(_endpoint, timeout, _operation.Token);
                if (switchTo >= 0 && switchTo != raw.ProfileIndex)
                {
                    if (MessageBox.Show(this, "备份当前板载档案后切换并重新载入？未保存的本地编辑将丢失。", Title,
                        MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
                    await _service.SwitchProfileAsync(_endpoint, raw, (byte)switchTo, timeout, _operation.Token);
                    _status.Text = "已切换，正在载入新档案";
                    raw = await _service.ReadCompleteAsync(_endpoint, timeout, _operation.Token);
                }
                if (load)
                {
                    Reset(AtkMouseProfile.FromBackup(raw));
                    _loaded = raw;
                    SelectInitialTab();
                    _status.Text = "已载入板载档案 " + (raw.ProfileIndex + 1) + "，无法识别的字段保留原值";
                    return;
                }
                if (_loaded != null && !_loaded.SameDeviceState(raw))
                    throw new InvalidOperationException("载入后鼠标配置已改变，请先保存草稿并重新载入。");
                DragonflyR1SeConfigurationDraft draft = _profile.CreateDraft(raw);
                int count = draft.ChangedBlockCount;
                _status.Text = "档案 " + raw.ProfileIndex + "  ·  " + count + " 个数据块有变化";
                if (count == 0) return;
                if (!DragonflyR1SeConfigurationService.CanUseWiredTransaction(_endpoint))
                {
                    _status.Text += "  ·  此连接仅支持读取，应用需要已确认 Report 08 的有线接口";
                    return;
                }
                if (MessageBox.Show(this, _status.Text + "\n有线写入的实际效果尚待验收。备份后应用并逐块回读？",
                    Title, MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
                _status.Text = "正在备份、应用并核对完整档案";
                DragonflyR1SeConfigurationResult result = await _service.ApplyAsync(_endpoint, draft, timeout, _operation.Token);
                Reset(AtkMouseProfile.FromBackup(result.Configuration));
                _loaded = result.Configuration;
                _status.Text = "回读一致  ·  备份  " + result.BackupPath;
            }
            catch (OperationCanceledException) { _status.Text = "操作已取消"; }
            catch (Exception error) { _status.Text = error.Message; }
            finally
            {
                if (_operation != null) _operation.Dispose();
                _operation = null;
                _busyIndicator.Visibility = Visibility.Collapsed;
                _commands.IsEnabled = _tabs.IsEnabled = true;
                _cancel.Visibility = Visibility.Collapsed;
            }
        }

        private void Reset(AtkMouseProfile profile)
        {
            _update.Clear();
            _loaded = null;
            _tabs.Items.Clear();
            _profile = profile;
            _status.Text = "本地配置  ·  未指定的项目保持设备原值";
            int[] stages = Enumerable.Range(1, 8).ToArray();
            StackPanel dpi = Page("DPI");
            Row(dpi, "启用档数", Number(stages, profile.Count, value => profile.Count = value),
                Label("当前档位"), Number(stages, profile.Current, value => profile.Current = value));
            int[] choices = DragonflyR1SeMouseDpiCodec.SupportedDpiValues().ToArray();
            for (int i = 0; i < 8; i++)
            {
                int stage = i;
                Row(dpi, "档位 " + (i + 1), Label("X"), Number(choices, profile.X[i], value => profile.X[stage] = value),
                    Label("Y"), Number(choices, profile.Y[i], value => profile.Y[stage] = value),
                    ColorField(profile.Colors[i], value => profile.Colors[stage] = value));
            }
            StackPanel buttons = Page("按键与快捷键");
            string[] names = { "左键", "右键", "中键", "侧键 1", "侧键 2", "底键" };
            for (int i = 0; i < 6; i++) ButtonRow(buttons, names[i], i);
            StackPanel macros = Page("宏槽");
            for (int i = 0; i < 7; i++) MacroRow(macros, i);
            StackPanel settings = Page("性能与休眠");
            Row(settings, "回报率 (Hz)", Number(new[] { 125, 250, 500, 1000 }, profile.Rate, value => profile.Rate = value));
            Row(settings, "防抖 (ms)", Number(new[] { 0, 1, 2, 4, 8, 15, 20 }, profile.Debounce, value => profile.Debounce = value));
            Row(settings, "休眠 (秒)", Number(new[] { 10, 30, 50, 60, 120, 900, 1800 }, profile.Sleep, value => profile.Sleep = value));
            Row(settings, "Motion Sync", Toggle(profile.MotionSync, value => profile.MotionSync = value));
            Row(settings, "直线修正", Toggle(profile.Linear, value => profile.Linear = value));
            Row(settings, "波纹控制", Toggle(profile.Ripple, value => profile.Ripple = value));
            Row(settings, "抬起高度 (mm)", Number(new[] { 1, 2 }, profile.LiftOff, value => profile.LiftOff = value));
            Row(settings, "超远距离模式", Toggle(profile.FarDistance, value => profile.FarDistance = value));
            StackPanel lights = Page("DPI 指示灯");
            Row(lights, "指示灯", Toggle(profile.Indicator, value => profile.Indicator = value));
            ComboBox effect = Choice(new[] { "保持原值", "常亮", "呼吸" }, profile.IndicatorEffect ?? 0);
            _update.Add(delegate { profile.IndicatorEffect = effect.SelectedIndex == 0 ? (int?)null : effect.SelectedIndex; });
            Row(lights, "模式", effect);
            Row(lights, "常亮亮度", Number(new[] { 16, 128, 255 }, profile.Brightness, value => profile.Brightness = value));
            Row(lights, "呼吸速度", Number(new[] { 1, 3, 5 }, profile.Speed, value => profile.Speed = value));
            StackPanel profiles = Page("板载档案");
            ComboBox target = Choice(new[] { "档案 1", "档案 2", "档案 3", "档案 4 · 自定义" }, 0);
            Row(profiles, "目标档案", target, Command("切换并载入", async delegate { await ReviewAsync(true, target.SelectedIndex); }));
            SelectInitialTab();
        }

        private UIElement ColorField(int? rgb, Action<int?> save)
        {
            TextBox field = new TextBox { Text = rgb.HasValue ? rgb.Value.ToString("X6") : "",
                MaxLength = 6, Width = 84, Padding = new Thickness(6), Margin = new Thickness(4), ToolTip = "RGB 十六进制，留空保持原值" };
            Border swatch = new Border { Width = 22, Height = 22, BorderThickness = new Thickness(1), BorderBrush = Brushes.Gray };
            Func<int?> parse = delegate
            {
                int color;
                return field.Text.Length == 6 && Int32.TryParse(field.Text, System.Globalization.NumberStyles.AllowHexSpecifier,
                    System.Globalization.CultureInfo.InvariantCulture, out color) ? (int?)color : null;
            };
            Action paint = delegate
            {
                int? c = parse();
                swatch.Background = c.HasValue ? new SolidColorBrush(Color.FromRgb((byte)(c.Value >> 16),
                    (byte)(c.Value >> 8), (byte)c.Value)) : Brushes.Transparent;
            };
            field.TextChanged += delegate { paint(); };
            paint();
            _update.Add(delegate
            {
                if (field.Text.Length > 0 && !parse().HasValue) throw new InvalidDataException("颜色应为六位十六进制 RGB。");
                save(parse());
            });
            StackPanel panel = new StackPanel { Orientation = Orientation.Horizontal };
            panel.Children.Add(swatch);
            panel.Children.Add(field);
            return panel;
        }

        private void ButtonRow(StackPanel page, string name, int slot)
        {
            ComboBox action = Choice(new[] { "保持原值", "左键", "右键", "中键", "侧键 1", "侧键 2", "DPI 循环",
                "DPI 增加", "DPI 减少", "向上滚动", "向下滚动", "回报率循环", "禁用", "快捷键",
                "宏 1", "宏 2", "宏 3", "宏 4", "宏 5", "宏 6", "宏 7", "向左滚动", "向右滚动",
                "连发", "切至档案 1", "切至档案 2", "切至档案 3", "循环档案", "禁用鼠标键" }, _profile.Buttons[slot]);
            ComboBox interval = Choice(Enumerable.Range(3, 253).Select(n => n + " ms").ToArray(),
                Math.Max(0, _profile.FireInterval[slot] - 3));
            ComboBox fire = Choice(new[] { "次数 0", "1 次", "2 次", "3 次" }, _profile.FireTimes[slot]);
            WrapPanel chord = new WrapPanel();
            int[] keys = _profile.Shortcuts[slot] ?? new int[0];
            for (int j = 0; j < 3; j++) chord.Children.Add(KeyPicker(j < keys.Length ? keys[j] : 0));
            int repeat = _profile.Repeats[slot];
            ComboBox times = Choice(new[] { "松开停止", "再按停止", "任意键停止" }
                .Concat(Enumerable.Range(1, 252).Select(n => n + " 次")).ToArray(),
                repeat == 253 ? 1 : repeat == 255 ? 2 : repeat > 0 && repeat < 253 ? repeat + 2 : 0);
            Action refresh = delegate
            {
                chord.Visibility = action.SelectedIndex == 13 ? Visibility.Visible : Visibility.Collapsed;
                times.Visibility = action.SelectedIndex >= 14 && action.SelectedIndex <= 20 ? Visibility.Visible : Visibility.Collapsed;
                fire.Visibility = interval.Visibility = action.SelectedIndex == 23 ? Visibility.Visible : Visibility.Collapsed;
            };
            action.SelectionChanged += delegate { refresh(); };
            refresh();
            Row(page, name, action, chord, times, interval, fire);
            _update.Add(delegate
            {
                _profile.Buttons[slot] = action.SelectedIndex;
                _profile.FireInterval[slot] = interval.SelectedIndex + 3;
                _profile.FireTimes[slot] = fire.SelectedIndex;
                _profile.Shortcuts[slot] = chord.Children.Cast<ComboBox>().Select(box => (int)box.SelectedValue)
                    .Where(key => key != 0).ToArray();
                _profile.Repeats[slot] = times.SelectedIndex < 3 ? new[] { 254, 253, 255 }[times.SelectedIndex] : times.SelectedIndex - 2;
            });
        }

        private void MacroRow(StackPanel page, int slot)
        {
            Expander panel = new Expander { Header = "宏槽 " + (slot + 1), Padding = new Thickness(8), Margin = new Thickness(0, 6, 0, 6) };
            StackPanel section = new StackPanel();
            panel.Content = section;
            page.Children.Add(panel);
            CheckBox edit = new CheckBox { Content = "替换该槽", IsChecked = _profile.Macros[slot] != null, Margin = new Thickness(4, 8, 4, 8) };
            section.Children.Add(edit);
            List<AtkMouseStep> steps = _profile.Macros[slot] ?? new List<AtkMouseStep>();
            ListBox list = new ListBox { Height = 138, Margin = new Thickness(4) };
            section.Children.Add(list);
            ComboBox key = KeyPicker(4);
            ComboBox state = Choice(new[] { "按下", "释放" }, 0);
            TextBox delay = new TextBox { Text = "50", Width = 68, Margin = new Thickness(4), Padding = new Thickness(4) };
            Action refresh = delegate
            {
                list.Items.Clear();
                foreach (AtkMouseStep step in steps)
                    list.Items.Add(String.Format("{0,2}    {1}    {2}    {3} ms", list.Items.Count + 1, KeysByCode[step.Key],
                        step.Down ? "按下" : "释放", step.Delay));
            };
            refresh();
            list.SelectionChanged += delegate
            {
                if (list.SelectedIndex < 0 || list.SelectedIndex >= steps.Count) return;
                AtkMouseStep step = steps[list.SelectedIndex];
                key.SelectedValue = step.Key;
                state.SelectedIndex = step.Down ? 0 : 1;
                delay.Text = step.Delay.ToString();
            };
            Action<bool> change = delegate(bool add)
            {
                int ms;
                if ((int)key.SelectedValue == 0 || !Int32.TryParse(delay.Text, out ms) || ms < 1 || ms > 65535)
                    throw new InvalidDataException("请选择按键，延迟范围为 1 至 65535 毫秒。");
                if (add && steps.Count >= 69) throw new InvalidDataException("宏槽已满。");
                int index = add ? steps.Count : list.SelectedIndex;
                if (index < 0) return;
                AtkMouseStep item = new AtkMouseStep { Key = (int)key.SelectedValue, Down = state.SelectedIndex == 0, Delay = ms };
                if (add) steps.Add(item); else steps[index] = item;
                edit.IsChecked = true;
                refresh();
                list.SelectedIndex = index;
                list.ScrollIntoView(list.SelectedItem);
                if (add) state.SelectedIndex = 1 - state.SelectedIndex;
            };
            Row(section, "事件", key, state, delay, Label("ms"));
            Row(section, "", Command("录制", delegate
                {
                    List<AtkMouseStep> recording = Record();
                    if (recording == null) return;
                    steps = recording;
                    edit.IsChecked = true;
                    refresh();
                }), Command("追加", delegate { change(true); }), Command("替换", delegate { change(false); }),
                Command("移除", delegate
                {
                    if (list.SelectedIndex < 0) return;
                    steps.RemoveAt(list.SelectedIndex);
                    edit.IsChecked = true;
                    refresh();
                }));
            _update.Add(delegate { _profile.Macros[slot] = edit.IsChecked == true ? steps : null; });
        }

        private List<AtkMouseStep> Record()
        {
            if (MessageBox.Show(this, "录制会捕获其他应用中的标准键盘和五个鼠标按键事件，并保留左右修饰键。" +
                "请勿在密码框或敏感内容中录制。停止后替换当前宏槽的本机草稿，最多 69 条事件、10 分钟。",
                "本机宏录制", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No)
                != MessageBoxResult.Yes) return null;
            Window dialog = new Window { Owner = this, Title = "鼠标宏录制", Width = 430, Height = 212,
                WindowStartupLocation = WindowStartupLocation.CenterOwner };
            StackPanel body = new StackPanel { Margin = new Thickness(18) };
            dialog.Content = body;
            TextBlock hint = Label("录制中  0 / 69");
            body.Children.Add(hint);
            List<AtkMouseStep> result = new List<AtkMouseStep>();
            HashSet<int> held = new HashSet<int>();
            System.Diagnostics.Stopwatch timer = System.Diagnostics.Stopwatch.StartNew();
            System.Diagnostics.Stopwatch duration = System.Diagnostics.Stopwatch.StartNew();
            System.Windows.Threading.DispatcherTimer deadline = new System.Windows.Threading.DispatcherTimer
                { Interval = TimeSpan.FromSeconds(1) };
            Button finish = Command("结束并替换", delegate
            {
                if (result.Count == 0) { hint.Text = "尚未录到输入事件"; return; }
                foreach (int key in held.OrderBy(k => k))
                    result.Add(new AtkMouseStep { Key = key, Down = false, Delay = 1 });
                held.Clear();
                dialog.DialogResult = true;
            });
            body.Children.Add(finish);
            body.Children.Add(Command("取消", delegate { dialog.DialogResult = false; }));
            Action<F87MacroAction, string> capture = delegate(F87MacroAction action, string key)
            {
                bool down = action == F87MacroAction.KeyDown;
                int usage;
                try
                {
                    int mouse = F87MacroEvent.MouseButtons.IndexOf(key);
                    usage = mouse >= 0 ? 8192 + (1 << mouse) : F87ProWiredKeyAssignmentCodec.MacroUsage(key);
                    if (!AtkMouseProfile.SupportedKey(usage)) throw new NotSupportedException();
                }
                catch (Exception) { hint.Text = "此输入不在型号支持的宏事件范围内"; return; }
                if (down && (duration.ElapsedMilliseconds >= 600000 || result.Count + held.Count + 2 > 69))
                    { hint.Text = "已达到录制上限，请结束录制"; return; }
                if (!(down ? held.Add(usage) : held.Remove(usage))) return;
                if (result.Count > 0) result.Last().Delay = (int)Math.Max(1, Math.Min(65535, timer.ElapsedMilliseconds));
                timer.Restart();
                result.Add(new AtkMouseStep { Key = usage, Down = down, Delay = 50 });
                string label;
                hint.Text = "录制中  " + result.Count + " / 69    " +
                    (KeysByCode.TryGetValue(usage, out label) ? label : key) + (down ? " 按下" : " 释放");
            };
            GlobalKeyboardRecorder recorder = new GlobalKeyboardRecorder(capture, delegate(Exception error)
                { hint.Text = "录制错误：" + error.Message; });
            dialog.Loaded += delegate
            {
                try { recorder.Start(); deadline.Start(); }
                catch (Exception error) { hint.Text = error.Message; }
            };
            deadline.Tick += delegate
            {
                if (duration.ElapsedMilliseconds >= 600000)
                {
                    deadline.Stop();
                    try { recorder.Dispose(); }
                    catch (Exception error) { hint.Text = error.Message; return; }
                    hint.Text = "已达到 10 分钟上限，录制已停止";
                }
            };
            dialog.Closing += delegate(object sender, System.ComponentModel.CancelEventArgs e)
            {
                try { recorder.Dispose(); deadline.Stop(); }
                catch (Exception error) { e.Cancel = true; hint.Text = error.Message; }
            };
            try { return dialog.ShowDialog() == true ? result : null; }
            finally { deadline.Stop(); recorder.Dispose(); }
        }

        private StackPanel Page(string name)
        {
            StackPanel content = new StackPanel { Margin = new Thickness(14) };
            _tabs.Items.Add(new TabItem { Header = name, Padding = new Thickness(12, 8, 12, 8),
                Content = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = content } });
            return content;
        }

        private static void Row(Panel parent, string name, params UIElement[] controls)
        {
            WrapPanel row = new WrapPanel { Margin = new Thickness(0, 4, 0, 4) };
            TextBlock title = Label(name);
            title.Width = 102;
            title.FontWeight = FontWeights.SemiBold;
            row.Children.Add(title);
            foreach (UIElement control in controls) row.Children.Add(control);
            parent.Children.Add(row);
        }

        private static TextBlock Label(string text)
        {
            return new TextBlock
            {
                Text = text,
                Foreground = TextBrush,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(5)
            };
        }

        private Button Command(string text, Action handler)
        {
            StackPanel content = new StackPanel { Orientation = Orientation.Horizontal };
            TextBlock icon = new TextBlock
            {
                Text = CommandGlyph(text),
                FontFamily = new FontFamily("Segoe MDL2 Assets"),
                FontSize = 14,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 7, 0)
            };
            content.Children.Add(icon);
            content.Children.Add(new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center });
            Button button = new Button
            {
                Content = content,
                Padding = new Thickness(11, 6, 11, 6),
                Margin = new Thickness(3),
                ToolTip = text
            };
            if (text == "核对并应用")
            {
                button.Background = AccentBrush;
                button.Foreground = Brushes.White;
                button.BorderBrush = AccentBrush;
            }
            button.Click += delegate
            {
                try { handler(); }
                catch (Exception error) { _status.Text = error.Message; }
            };
            return button;
        }

        private static string CommandGlyph(string text)
        {
            switch (text)
            {
                case "新建": return "\uE710";
                case "打开配置": return "\uE8E5";
                case "保存配置": return "\uE74E";
                case "对照原始备份": return "\uE8F1";
                case "从备份编辑": return "\uE8A5";
                case "载入设备": return "\uE72C";
                case "核对并应用": return "\uE73E";
                case "取消操作": return "\uE711";
                default: return "\uE8D4";
            }
        }

        private static Brush Brush(string value)
        {
            SolidColorBrush brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(value));
            brush.Freeze();
            return brush;
        }

        private ComboBox Number(int[] values, int? selected, Action<int?> set)
        {
            ComboBox box = Choice(new[] { "保持原值" }.Concat(values.Select(n => n.ToString())).ToArray(),
                selected.HasValue ? Array.IndexOf(values, selected.Value) + 1 : 0);
            _update.Add(delegate { set(box.SelectedIndex == 0 ? (int?)null : values[box.SelectedIndex - 1]); });
            return box;
        }

        private ComboBox Toggle(bool? value, Action<bool?> set)
        {
            ComboBox box = Choice(new[] { "保持原值", "开启", "关闭" }, value == null ? 0 : value.Value ? 1 : 2);
            _update.Add(delegate { set(box.SelectedIndex == 0 ? (bool?)null : box.SelectedIndex == 1); });
            return box;
        }

        private static ComboBox Choice(string[] items, int selected)
        {
            return new ComboBox { Width = 128, Margin = new Thickness(4), Padding = new Thickness(6),
                ItemsSource = items, SelectedIndex = selected };
        }

        private static ComboBox KeyPicker(int selected)
        {
            return new ComboBox { Width = 112, Padding = new Thickness(6), Margin = new Thickness(4),
                DisplayMemberPath = "Value", SelectedValuePath = "Key", ItemsSource = KeysByCode, SelectedValue = selected };
        }

        private static Dictionary<int, string> BuildKeys()
        {
            Dictionary<int, string> keys = new Dictionary<int, string> { { 0, "未选择" } };
            string[] modifiers = { "左 Ctrl", "左 Shift", "左 Alt", "左 Win", "右 Ctrl", "右 Shift", "右 Alt", "右 Win" };
            for (int i = 0; i < 8; i++) keys.Add(0xE0 + i, modifiers[i]);
            for (int i = 0; i < 26; i++) keys.Add(4 + i, ((char)('A' + i)).ToString());
            for (int i = 0; i < 10; i++) keys.Add(30 + i, ((i + 1) % 10).ToString());
            string[] labels = { "Enter", "Esc", "退格", "Tab", "空格", "-", "=", "[", "]", "\\", "#", ";", "'", "`",
                ",", ".", "/", "大写锁定", "F1", "F2", "F3", "F4", "F5", "F6", "F7", "F8", "F9", "F10", "F11", "F12",
                "屏幕截图", "滚动锁定", "暂停", "Insert", "Home", "Page Up", "Delete", "End", "Page Down", "右", "左", "下", "上" };
            for (int i = 0; i < labels.Length; i++) keys.Add(40 + i, labels[i]);
            int[] media = { 0x6F, 0x70, 0x183, 0xB7, 0xCD, 0xB6, 0xB5, 0xE2, 0xE9, 0xEA,
                0x18A, 0x223, 0x221, 0x227, 0x22A, 0x226, 0x225, 0x224, 0x192, 0x194 };
            string[] names = { "亮度提高", "亮度降低", "媒体播放器", "停止", "播放暂停", "上一首", "下一首", "静音",
                "音量提高", "音量降低", "邮件", "主页", "搜索", "刷新", "收藏", "停止加载", "网页前进", "网页后退", "计算器", "此电脑" };
            for (int i = 0; i < media.Length; i++) keys.Add(4096 + media[i], names[i]);
            string[] mouse = { "鼠标左键", "鼠标右键", "鼠标中键", "鼠标侧键 1", "鼠标侧键 2" };
            for (int i = 0; i < mouse.Length; i++) keys.Add(8192 + (1 << i), mouse[i]);
            return keys;
        }
    }
}
