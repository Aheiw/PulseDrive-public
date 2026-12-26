using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using PulseDrive.Core.Protocols.Aula;
using PulseDrive.Core.Devices.Aula;

using MessageBox = PulseDrive.App.DriverDialog;

namespace PulseDrive.App
{
    internal sealed class F87WiredSettingsWindow : Window
    {
        private readonly byte[] _led;
        private readonly ComboBox _effect = new ComboBox();
        private readonly ComboBox _debounce = new ComboBox();
        private readonly ComboBox _sleep = new ComboBox();
        private readonly ComboBox _speed = new ComboBox();
        private readonly ComboBox _brightness = new ComboBox();
        private readonly ComboBox _color = new ComboBox();
        private readonly StackPanel _tuning = new StackPanel();
        private readonly int[] _seconds = { 60, 90, 120, 180, 240, 300, 600, 900, 1200 };
        internal byte[] Result { get; private set; }
        internal byte[] Palette { get; private set; }
        private readonly ComboBox _paletteSlot = new ComboBox();
        private readonly TextBox _rgb = new TextBox { MaxLength = 6, Width = 100, Padding = new Thickness(6) };
        private readonly Border _sample = new Border { Width = 30, Height = 30, Margin = new Thickness(8, 0, 8, 0),
            BorderThickness = new Thickness(1), BorderBrush = AulaF87Theme.InputBorder };
        private int _shownEffect = -1;

        internal F87WiredSettingsWindow(byte[] led, byte[] palette)
        {
            _led = (byte[])led.Clone();
            Palette = (byte[])palette.Clone();
            Title = "F87 Pro  ·  USB 有线设置";
            AulaF87Theme.Apply(this);
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            Width = 780;
            Height = Math.Min(690, SystemParameters.WorkArea.Height - 36);
            MinWidth = 610;

            Grid root = new Grid { Margin = new Thickness(18) };
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            Content = root;
            Border heading = new Border
            {
                Background = Brushes.Transparent,
                BorderBrush = AulaF87Theme.Line,
                BorderThickness = new Thickness(0, 0, 0, 1),
                Padding = new Thickness(0, 0, 0, 12),
                Margin = new Thickness(0, 0, 0, 12)
            };
            Grid headingLayout = new Grid();
            headingLayout.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            headingLayout.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            StackPanel headingText = new StackPanel();
            headingText.Children.Add(new TextBlock
            {
                Text = "键盘灯效",
                FontSize = 16,
                FontWeight = FontWeights.SemiBold
            });
            headingLayout.Children.Add(headingText);
            TextBlock safety = new TextBlock
            {
                Text = "应用前将读取并备份板载配置",
                FontSize = 11,
                Foreground = AulaF87Theme.Secondary,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(16, 0, 0, 0)
            };
            Grid.SetColumn(safety, 1);
            headingLayout.Children.Add(safety);
            heading.Child = headingLayout;
            Grid.SetRow(heading, 0);
            root.Children.Add(heading);

            Grid work = new Grid();
            work.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.1, GridUnitType.Star) });
            work.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0.9, GridUnitType.Star) });
            ScrollViewer scroller = new ScrollViewer
            {
                Content = work,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
            };
            Grid.SetRow(scroller, 1);
            root.Children.Add(scroller);

            StackPanel lighting = new StackPanel { Margin = new Thickness(0, 0, 8, 0) };
            StackPanel settings = new StackPanel { Margin = new Thickness(8, 0, 0, 0) };
            work.Children.Add(lighting);
            Grid.SetColumn(settings, 1);
            work.Children.Add(settings);
            AddSectionHeading(lighting, "灯效与动态参数", "选择官方预设并调整可用参数");
            int selected = -1;
            foreach (F87ProOfficialLightingOption item in F87ProOfficialLightingCatalog.All)
            {
                _effect.Items.Add(item.Name);
                if (led[10] == item.HardwareId && led[9] == (item.IsCustom ? 1 : 0)) selected = item.Index - 1;
            }
            for (int i = 0; i <= 4; i++)
            {
                _debounce.Items.Add("档位 " + i);
                _speed.Items.Add("档位 " + i);
                _brightness.Items.Add("档位 " + i);
            }
            for (int i = 0; i < 7; i++) _color.Items.Add("单色  ·  色槽 " + (i + 1));
            _color.Items.Add("混色");
            foreach (int seconds in _seconds)
                _sleep.Items.Add(seconds == 90 ? "90 秒" : seconds / 60 + " 分钟");
            Add(lighting, "灯效", _effect, selected);
            lighting.Children.Add(_tuning);
            _effect.SelectionChanged += delegate { ShowEffect(); };
            ShowEffect();

            AddSectionHeading(settings, "按键与节能", "独立调整防抖和自动休眠");
            Add(settings, "按键去抖", _debounce, led[3]);
            Add(settings, "休眠", _sleep, led[24] == 0 ? _seconds.Length : Array.IndexOf(_seconds, led[24] * 30));

            AddSectionHeading(settings, "颜色组", "共 91 个颜色槽，按 13 组组织");
            for (int i = 0; i < F87ProWiredRgbLightingService.RgbSlotCount; i++)
                _paletteSlot.Items.Add("第 " + (i / 7 + 1) + " 组  ·  色槽 " + (i % 7 + 1));
            _paletteSlot.SelectionChanged += delegate
            {
                int pos = 21 + 3 * _paletteSlot.SelectedIndex;
                _rgb.Text = BitConverter.ToString(Palette, pos, 3).Replace("-", "");
            };
            _rgb.TextChanged += delegate
            {
                int rgb;
                if (_rgb.Text.Length != 6 || !Int32.TryParse(_rgb.Text, System.Globalization.NumberStyles.AllowHexSpecifier,
                    System.Globalization.CultureInfo.InvariantCulture, out rgb))
                {
                    _sample.Background = Brushes.Transparent;
                    return;
                }
                F87RgbColor color = new F87RgbColor((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
                _sample.Background = new SolidColorBrush(Color.FromRgb(color.Red, color.Green, color.Blue));
                Palette = F87ProWiredRgbLightingService.CreateCandidate(Palette, _paletteSlot.SelectedIndex, color);
            };
            Add(settings, "颜色槽", _paletteSlot, 0);
            Border rgbPanel = new Border
            {
                Padding = new Thickness(0, 0, 0, 6),
                Background = Brushes.Transparent,
                Margin = new Thickness(0, 0, 0, 12),
            };
            StackPanel rgbRow = new StackPanel { Orientation = Orientation.Horizontal };
            rgbRow.Children.Add(new TextBlock { Text = "RGB  #", VerticalAlignment = VerticalAlignment.Center });
            rgbRow.Children.Add(_rgb);
            rgbRow.Children.Add(_sample);
            rgbPanel.Child = rgbRow;
            settings.Children.Add(rgbPanel);

            Border actionBar = new Border
            {
                Background = Brushes.Transparent,
                BorderBrush = AulaF87Theme.Line,
                BorderThickness = new Thickness(0, 1, 0, 0),
                Padding = new Thickness(0, 10, 0, 0),
                Margin = new Thickness(0, 12, 0, 0)
            };
            Grid.SetRow(actionBar, 2);
            root.Children.Add(actionBar);
            StackPanel actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            Button apply = new Button
            {
                Content = "备份并应用",
                Padding = new Thickness(14, 3, 14, 3)
            };
            apply.Click += Apply;
            actions.Children.Add(apply);
            actionBar.Child = actions;
        }

        private static void AddSectionHeading(Panel panel, string title, string subtitle)
        {
            Border divider = new Border
            {
                BorderBrush = AulaF87Theme.Line,
                BorderThickness = new Thickness(0, 0, 0, 1),
                Padding = new Thickness(0, 8, 0, 9),
                Margin = new Thickness(0, 4, 0, 8)
            };
            StackPanel content = new StackPanel();
            content.Children.Add(new TextBlock { Text = title, FontWeight = FontWeights.SemiBold, FontSize = 13 });
            content.Children.Add(new TextBlock
            {
                Text = subtitle,
                Foreground = AulaF87Theme.Muted,
                FontSize = 11,
                Margin = new Thickness(0, 3, 0, 0)
            });
            divider.Child = content;
            panel.Children.Add(divider);
        }

        private void ShowEffect()
        {
            SaveEffect();
            _tuning.Children.Clear();
            int row = _effect.SelectedIndex;
            _shownEffect = row;
            _speed.SelectedIndex = _brightness.SelectedIndex = _color.SelectedIndex = -1;
            if (row < 0 || row >= 18) return;
            F87ProOfficialLightingOption option = F87ProOfficialLightingCatalog.All[row];
            int offset = 0x3A + 2 * row;
            if (option.Speed != 0) Add(_tuning, "速度", _speed, _led[offset]);
            if (option.Light != 0) Add(_tuning, "亮度", _brightness, _led[offset + 1] >> 4);
            if (option.Color != 0) Add(_tuning, "颜色", _color, _led[offset + 1] & 15);
        }

        private void SaveEffect()
        {
            if (_shownEffect < 0 || _shownEffect >= 18) return;
            int offset = 58 + 2 * _shownEffect;
            if (_speed.SelectedIndex >= 0) _led[offset] = (byte)_speed.SelectedIndex;
            if (_brightness.SelectedIndex >= 0)
                _led[offset + 1] = (byte)((_led[offset + 1] & 15) | _brightness.SelectedIndex << 4);
            if (_color.SelectedIndex >= 0)
                _led[offset + 1] = (byte)((_led[offset + 1] & 240) | _color.SelectedIndex);
        }

        private static int? Value(ComboBox field)
        {
            return field.SelectedIndex < 0 ? (int?)null : field.SelectedIndex;
        }

        private static void Add(Panel body, string name, ComboBox field, int index)
        {
            body.Children.Add(new TextBlock { Text = name, FontWeight = FontWeights.SemiBold });
            field.SelectedIndex = index >= 0 && index < field.Items.Count ? index : -1;
            field.Padding = new Thickness(8, 0, 24, 0);
            field.Margin = new Thickness(0, 6, 0, 18);
            body.Children.Add(field);
        }

        private void Apply(object sender, RoutedEventArgs args)
        {
            try
            {
                SaveEffect();
                if (_sample.Background == Brushes.Transparent) throw new FormatException("请输入六位十六进制颜色。");
                decimal? sleep = _sleep.SelectedIndex >= 0 && _sleep.SelectedIndex < _seconds.Length
                    ? _seconds[_sleep.SelectedIndex] / 60m : (decimal?)null;
                Result = F87ProWiredLightingService.CreateCandidate(_led, Value(_debounce), null, sleep);
                if (_effect.SelectedIndex >= 0)
                    Result = F87ProWiredLightingService.EditEffect(Result, _effect.SelectedIndex + 1,
                        Value(_speed), Value(_brightness), Value(_color), _sleep.SelectedIndex == _seconds.Length);
                if (MessageBox.Show(this, "将修改键盘板载设置并回读。实际灯光效果尚待验证，继续应用？",
                    Title, MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No)
                    == MessageBoxResult.Yes) DialogResult = true;
            }
            catch (Exception error) { MessageBox.Show(this, error.Message, Title); }
        }
    }

    internal static class AulaF87Theme
    {
        internal static Brush Window { get { return DriverTheme.Window; } }
        internal static Brush Surface { get { return DriverTheme.OpaqueSurface; } }
        internal static Brush Fill { get { return DriverTheme.Fill; } }
        internal static Brush Line { get { return DriverTheme.Line; } }
        internal static Brush InputBorder { get { return DriverTheme.InputBorder; } }
        internal static Brush Text { get { return DriverTheme.Text; } }
        internal static Brush Secondary { get { return DriverTheme.Secondary; } }
        internal static Brush Muted { get { return DriverTheme.Muted; } }
        internal static Brush Accent { get { return DriverTheme.Accent; } }
        internal static Brush AccentSoft { get { return DriverTheme.AccentSoft; } }
        internal static Brush KeyHover { get { return DriverTheme.Fill; } }
        internal static Brush KeyPressed { get { return DriverTheme.Accent; } }
        internal static Brush HoverText { get { return DriverTheme.HoverText; } }

        internal static void Apply(Window window)
        {
            if (window == null) throw new ArgumentNullException("window");
            DriverTheme.Apply(window, false);
        }

        internal static bool IsApplied(Window window)
        {
            return DriverTheme.IsAula(window);
        }
    }
}
