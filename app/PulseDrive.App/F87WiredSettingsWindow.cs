using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using PulseDrive.Core.Protocols.Aula;
using PulseDrive.Core.Devices.Aula;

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
            BorderThickness = new Thickness(1), BorderBrush = Brushes.Gray };
        private int _shownEffect = -1;

        internal F87WiredSettingsWindow(byte[] led, byte[] palette)
        {
            _led = (byte[])led.Clone();
            Palette = (byte[])palette.Clone();
            Title = "F87 Pro  ·  USB 有线设置";
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            Width = 430;
            Height = Math.Min(624, SystemParameters.WorkArea.Height - 24);
            MinWidth = 340;
            StackPanel body = new StackPanel { Margin = new Thickness(24) };
            Content = new ScrollViewer { Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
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
            foreach (int seconds in _seconds) _sleep.Items.Add(seconds == 90 ? "90 秒" : seconds / 60 + " 分钟");
            _sleep.Items.Add("不休眠");
            Add(body, "灯效", _effect, selected);
            body.Children.Add(_tuning);
            _effect.SelectionChanged += delegate { ShowEffect(); };
            ShowEffect();
            Add(body, "按键防抖", _debounce, led[3]);
            Add(body, "休眠时间", _sleep, led[24] == 0 ? _seconds.Length : Array.IndexOf(_seconds, led[24] * 30));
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
            Add(body, "板载调色板", _paletteSlot, 0);
            StackPanel rgbRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 16) };
            rgbRow.Children.Add(new TextBlock { Text = "RGB  #", VerticalAlignment = VerticalAlignment.Center });
            rgbRow.Children.Add(_rgb);
            rgbRow.Children.Add(_sample);
            body.Children.Add(rgbRow);
            Button apply = new Button { Content = "备份并应用", Padding = new Thickness(12, 8, 12, 8) };
            apply.Click += Apply;
            body.Children.Add(apply);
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
            field.Padding = new Thickness(8);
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
                else if (_sleep.SelectedIndex == _seconds.Length) Result[24] = 0;
                if (MessageBox.Show(this, "将修改键盘板载设置并回读。实际灯光效果尚待验证，继续应用？",
                    Title, MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No)
                    == MessageBoxResult.Yes) DialogResult = true;
            }
            catch (Exception error) { MessageBox.Show(this, error.Message, Title); }
        }
    }
}
