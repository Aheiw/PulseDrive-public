using System;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using Hsv = PulseDrive.App.ApplicationSettingsWindow.ThemeColorControl;

namespace PulseDrive.App
{
    // A local draft, isolated from the stage until explicit confirmation.
    internal sealed class DpiColorPicker : Border
    {
        private readonly Action<int?> _choose;
        private readonly TextBox[] _fields = new TextBox[4];
        private readonly SolidColorBrush _preview = new SolidColorBrush();
        private readonly SolidColorBrush _pureHue = new SolidColorBrush();
        private readonly Grid _plane;
        private readonly Grid _strip;
        private readonly Button _apply;
        private double _hue, _saturation, _value;
        private bool _syncing;

        internal DpiColorPicker(int? initial, Action<int?> choose, Action cancel)
        {
            _choose = choose;
            DriverTheme.ApplyScope(this, false);
            Background = DriverTheme.OpaqueSurface;
            BorderBrush = DriverTheme.InputBorder;
            BorderThickness = new Thickness(1);
            CornerRadius = new CornerRadius(6);
            Width = 272;
            Padding = new Thickness(12);
            AutomationProperties.SetAutomationId(this, "DpiPicker");
            KeyboardNavigation.SetTabNavigation(this, KeyboardNavigationMode.Cycle);
            StackPanel body = new StackPanel();
            Child = body;

            _plane = Track(false, 146);
            _plane.Background = _pureHue;
            _plane.Children.Insert(0, new Rectangle
            {
                Fill = new LinearGradientBrush(Colors.White, Colors.Transparent, 0)
            });
            _plane.Children.Insert(1, new Rectangle
            {
                Fill = new LinearGradientBrush(Color.FromArgb(0, 0, 0, 0), Colors.Black, 90)
            });
            body.Children.Add(_plane);
            DockPanel hue = new DockPanel { Margin = new Thickness(0, 12, 0, 12) };
            hue.Children.Add(new Ellipse
            {
                Width = 32, Height = 32, Stroke = DriverTheme.InputBorder, Fill = _preview,
                Margin = new Thickness(0, 0, 12, 0)
            });
            _strip = Track(true, 16);
            LinearGradientBrush spectrum = new LinearGradientBrush { EndPoint = new Point(1, 0) };
            for (int i = 0; i <= 6; i++)
                spectrum.GradientStops.Add(new GradientStop(Hsv.HsvToRgb(i * 60, 1, 1), i / 6d));
            _strip.Background = spectrum;
            hue.Children.Add(_strip);
            body.Children.Add(hue);

            DockPanel fields = new DockPanel { LastChildFill = false };
            string[] channels = { "R", "G", "B", "HEX" };
            for (int i = 0; i < channels.Length; i++)
            {
                int index = i;
                StackPanel column = new StackPanel { Width = i == 3 ? 90 : 52 };
                TextBox box = new TextBox
                {
                    Width = i == 3 ? 86 : 46, MinWidth = 0, Height = 30, MinHeight = 30,
                    Padding = new Thickness(2), FontSize = 12, TextAlignment = TextAlignment.Center,
                    VerticalContentAlignment = VerticalAlignment.Center, CharacterCasing = CharacterCasing.Upper,
                    MaxLength = i == 3 ? 7 : 3, ToolTip = i == 3 ? "#RRGGBB" : "0 - 255"
                };
                AutomationProperties.SetAutomationId(box, "DpiPicker" + channels[i]);
                AutomationProperties.SetName(box, channels[i]);
                _fields[i] = box;
                box.TextChanged += delegate { if (!_syncing) ReadFields(index); };
                column.Children.Add(box);
                column.Children.Add(new TextBlock
                {
                    Text = channels[i], Foreground = DriverTheme.Secondary, FontSize = 11,
                    TextAlignment = TextAlignment.Center, Margin = new Thickness(0, 3, 0, 0)
                });
                fields.Children.Add(column);
            }
            body.Children.Add(fields);
            Grid actions = new Grid { Margin = new Thickness(0, 12, 0, 0) };
            Button preserve = new Button { Content = "保持原值", HorizontalAlignment = HorizontalAlignment.Left };
            AutomationProperties.SetAutomationId(preserve, "DpiPickerPreserve");
            preserve.Click += delegate { _choose(null); };
            actions.Children.Add(preserve);
            _apply = new Button
            {
                Content = "确定", MinWidth = 80, HorizontalAlignment = HorizontalAlignment.Right,
                Background = DriverTheme.Headline, Foreground = DriverTheme.OnAccent
            };
            DriverTheme.MarkPrimary(_apply);
            AutomationProperties.SetAutomationId(_apply, "DpiPickerApply");
            _apply.Click += delegate { Commit(); };
            actions.Children.Add(_apply);
            body.Children.Add(actions);
            PreviewKeyDown += delegate(object sender, KeyEventArgs e)
            {
                if (e.Key == Key.Escape) cancel();
                else if (e.Key == Key.Enter && !(e.OriginalSource is Button)) Commit();
                else return;
                e.Handled = true;
            };
            int rgb = initial.GetValueOrDefault();
            FromColor(Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb), -1);
        }

        internal void FocusPlane() { _plane.Focus(); }

        private void Commit()
        {
            if (!_apply.IsEnabled) return;
            Color color = _preview.Color;
            _choose((color.R << 16) | (color.G << 8) | color.B);
        }

        private Grid Track(bool hue, double height)
        {
            Grid track = new Grid
            {
                Height = height, Focusable = true, Cursor = Cursors.Cross,
                VerticalAlignment = VerticalAlignment.Center
            };
            AutomationProperties.SetAutomationId(track, hue ? "DpiPickerHue" : "DpiPickerPlane");
            AutomationProperties.SetName(track, hue ? "色相" : "饱和度和明度");
            Border handle = new Border
            {
                Width = 14, Height = 14, CornerRadius = new CornerRadius(7),
                HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
                BorderBrush = Brushes.Black, BorderThickness = new Thickness(1), IsHitTestVisible = false,
                Child = new Border
                {
                    BorderBrush = Brushes.White, BorderThickness = new Thickness(2), CornerRadius = new CornerRadius(6)
                }
            };
            track.Children.Add(handle);
            track.SizeChanged += delegate { PositionHandles(); };
            track.MouseLeftButtonDown += delegate(object sender, MouseButtonEventArgs e)
            {
                track.Focus();
                track.CaptureMouse();
                Pick(track, e.GetPosition(track));
                e.Handled = true;
            };
            track.MouseMove += delegate(object sender, MouseEventArgs e)
            {
                if (track.IsMouseCaptured && e.LeftButton == MouseButtonState.Pressed)
                    Pick(track, e.GetPosition(track));
            };
            track.MouseLeftButtonUp += delegate(object sender, MouseButtonEventArgs e)
            {
                if (!track.IsMouseCaptured) return;
                Pick(track, e.GetPosition(track));
                track.ReleaseMouseCapture();
                e.Handled = true;
            };
            track.KeyDown += delegate(object sender, KeyEventArgs e)
            {
                int dx = e.Key == Key.Left ? -1 : e.Key == Key.Right ? 1 : 0;
                int dy = e.Key == Key.Down ? -1 : e.Key == Key.Up ? 1 : 0;
                if (dx == 0 && dy == 0) return;
                if (hue) _hue = Math.Max(0, Math.Min(360, _hue + dx + dy));
                else
                {
                    _saturation = Clamp(_saturation + dx * .01);
                    _value = Clamp(_value + dy * .01);
                }
                Refresh(-1);
                e.Handled = true;
            };
            return track;
        }

        private static double Clamp(double channel) { return Math.Max(0, Math.Min(1, channel)); }

        private void Pick(Grid track, Point point)
        {
            double x = Clamp(point.X / Math.Max(1, track.ActualWidth));
            if (track == _strip) _hue = 360 * x;
            else
            {
                _saturation = x;
                _value = 1 - Clamp(point.Y / Math.Max(1, track.ActualHeight));
            }
            Refresh(-1);
        }

        private void PositionHandles()
        {
            _plane.Children[2].RenderTransform = new TranslateTransform(
                _saturation * _plane.ActualWidth - 7, (1 - _value) * _plane.ActualHeight - 7);
            _strip.Children[0].RenderTransform = new TranslateTransform(
                _hue / 360 * _strip.ActualWidth - 7, _strip.ActualHeight / 2 - 7);
        }

        private void ReadFields(int index)
        {
            int rgb;
            byte r, g, b;
            string hex = _fields[3].Text;
            if (hex.StartsWith("#", StringComparison.Ordinal)) hex = hex.Substring(1);
            if (index == 3 && hex.Length == 6 && Int32.TryParse(hex, NumberStyles.AllowHexSpecifier,
                CultureInfo.InvariantCulture, out rgb))
                FromColor(Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb), index);
            else if (index != 3 && Byte.TryParse(_fields[0].Text, NumberStyles.None, CultureInfo.InvariantCulture, out r)
                && Byte.TryParse(_fields[1].Text, NumberStyles.None, CultureInfo.InvariantCulture, out g)
                && Byte.TryParse(_fields[2].Text, NumberStyles.None, CultureInfo.InvariantCulture, out b))
                FromColor(Color.FromRgb(r, g, b), index);
            else
            {
                _apply.IsEnabled = false;
                _fields[index].BorderBrush = DriverTheme.Danger;
            }
        }

        private void FromColor(Color color, int editing)
        {
            double hue = _hue;
            Hsv.RgbToHsv(color, ref hue, out _saturation, out _value);
            if (_saturation > 0) _hue = hue;
            Refresh(editing);
        }

        private void Refresh(int editing)
        {
            _syncing = true;
            try
            {
                Color color = Hsv.HsvToRgb(_hue, _saturation, _value);
                _preview.Color = color;
                _pureHue.Color = Hsv.HsvToRgb(_hue, 1, 1);
                PositionHandles();
                string[] values = { color.R.ToString(), color.G.ToString(), color.B.ToString(),
                    String.Format("#{0:X2}{1:X2}{2:X2}", color.R, color.G, color.B) };
                for (int i = 0; i < values.Length; i++)
                {
                    if (i != editing) _fields[i].Text = values[i];
                    _fields[i].ClearValue(Control.BorderBrushProperty);
                }
                _apply.IsEnabled = true;
            }
            finally { _syncing = false; }
        }
    }
}
