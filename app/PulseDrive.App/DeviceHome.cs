using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using PulseDrive.Core.Devices;

namespace PulseDrive.App
{
    internal sealed class DeviceHome : Grid
    {
        private readonly DeviceTile _mouse;
        private readonly DeviceTile _keyboard;
        private readonly Grid _devices;
        private readonly Button _intro;
        private readonly StackPanel _pulse;
        private readonly TextBlock _notice;

        internal DeviceHome(ImageSource mouse, ImageSource keyboard, Action<DeviceFamily> select)
        {
            AutomationProperties.SetAutomationId(this, "DeviceHome");
            _devices = new Grid { Visibility = Visibility.Collapsed };
            Children.Add(_devices);
            _mouse = new DeviceTile("HomeMouse", "ATK / VXE R1 SE+", "鼠标", "device-mouse", mouse);
            _keyboard = new DeviceTile("HomeKeyboard", "AULA F87 Pro", "键盘", "device-keyboard", keyboard);
            _mouse.Click += delegate { select(DeviceFamily.DragonflyR1Se); };
            _keyboard.Click += delegate { select(DeviceFamily.AulaF87Pro); };
            Grid shelf = new Grid
            {
                VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(56, 0, 56, 44),
                MaxWidth = 1360
            };
            shelf.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            shelf.RowDefinitions.Add(new RowDefinition());
            shelf.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(35, GridUnitType.Star) });
            shelf.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(24) });
            shelf.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(65, GridUnitType.Star) });
            Grid heading = new Grid { Margin = new Thickness(2, 0, 2, 24), Height = 44 };
            heading.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            heading.ColumnDefinitions.Add(new ColumnDefinition());
            heading.Children.Add(new TextBlock
            {
                Text = "我的设备", FontSize = 28, FontWeight = FontWeights.SemiBold,
                VerticalAlignment = VerticalAlignment.Center, Foreground = DriverTheme.Headline
            });
            _notice = new TextBlock
            {
                HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(24, 0, 0, 0), FontSize = 14, Foreground = DriverTheme.Secondary60,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            AutomationProperties.SetAutomationId(_notice, "HomeStatus");
            Grid.SetColumn(_notice, 1);
            heading.Children.Add(_notice);
            Grid.SetColumnSpan(heading, 3);
            shelf.Children.Add(heading);
            Grid.SetRow(_mouse, 1);
            Grid.SetRow(_keyboard, 1);
            Grid.SetColumn(_keyboard, 2);
            shelf.Children.Add(_mouse);
            shelf.Children.Add(_keyboard);
            _devices.Children.Add(shelf);
            _devices.SizeChanged += delegate
            {
                double height = Math.Min(560, Math.Min(_devices.ActualHeight * .62,
                    (_devices.ActualWidth - 112) * .43));
                shelf.RowDefinitions[1].Height = new GridLength(Math.Max(310, Math.Round(height)));
            };

            StackPanel mark = new StackPanel
            {
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 0, 48)
            };
            _pulse = PulseMark(DriverTheme.Accent);
            _pulse.Margin = new Thickness(0, 0, 0, 14);
            mark.Children.Add(_pulse);
            mark.Children.Add(new TextBlock
            {
                Text = "PulseDrive", FontSize = 36, FontWeight = FontWeights.SemiBold,
                FontFamily = new FontFamily("Segoe UI"), Foreground = DriverTheme.Headline
            });
            _intro = new Button
            {
                Content = new Grid { Background = DriverTheme.Window, Children = { mark } },
                Template = SurfaceTemplate(), Style = null, Cursor = Cursors.Hand
            };
            AutomationProperties.SetAutomationId(_intro, "LaunchScreen");
            AutomationProperties.SetName(_intro, "跳过启动动画");
            _intro.Click += delegate { FinishIntro(); };
            Children.Add(_intro);
            Loaded += delegate { StartIntro(); };
            Unloaded += delegate { FinishIntro(); };
        }

        internal static StackPanel PulseMark(Brush brush)
        {
            StackPanel bars = new StackPanel
            {
                Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center,
                Height = 76
            };
            foreach (int height in new[] { 16, 32, 54, 76, 44, 26, 12 })
            {
                bars.Children.Add(new Border
                {
                    Width = 8, Height = height, CornerRadius = new CornerRadius(4),
                    Margin = new Thickness(3, 0, 3, 0), Background = brush,
                    RenderTransformOrigin = new Point(.5, .5), RenderTransform = new ScaleTransform()
                });
            }
            return bars;
        }

        private static ControlTemplate SurfaceTemplate()
        {
            return new ControlTemplate(typeof(Button))
            {
                VisualTree = new FrameworkElementFactory(typeof(ContentPresenter))
            };
        }

        internal bool Launching { get { return _intro.Visibility == Visibility.Visible; } }

        private void StartIntro()
        {
            if (!Launching) return;
            if (!DriverTheme.CanAnimate(this, true, 960)) { FinishIntro(); return; }
            int index = 0;
            foreach (Border bar in _pulse.Children)
            {
                DoubleAnimationUsingKeyFrames beat = new DoubleAnimationUsingKeyFrames();
                int delay = index++ * 52;
                beat.KeyFrames.Add(new DiscreteDoubleKeyFrame(.14, TimeSpan.Zero));
                if (delay > 0)
                    beat.KeyFrames.Add(new DiscreteDoubleKeyFrame(.14, TimeSpan.FromMilliseconds(delay)));
                beat.KeyFrames.Add(new EasingDoubleKeyFrame(1.12, TimeSpan.FromMilliseconds(delay + 220),
                    new DriverTheme.CssBezierEase(0, 0, .38, .9)));
                beat.KeyFrames.Add(new EasingDoubleKeyFrame(1, TimeSpan.FromMilliseconds(delay + 400)));
                bar.RenderTransform.BeginAnimation(ScaleTransform.ScaleYProperty, beat);
            }
            DoubleAnimation fade = new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(160))
            {
                BeginTime = TimeSpan.FromMilliseconds(800), FillBehavior = FillBehavior.Stop
            };
            fade.Completed += delegate { FinishIntro(); };
            _intro.BeginAnimation(OpacityProperty, fade);
        }

        internal void FinishIntro()
        {
            if (!Launching) return;
            _intro.Visibility = Visibility.Collapsed;
            _intro.BeginAnimation(OpacityProperty, null);
            foreach (Border bar in _pulse.Children)
                bar.RenderTransform.BeginAnimation(ScaleTransform.ScaleYProperty, null);
            _devices.Visibility = Visibility.Visible;
            if (IsVisible) Enter();
        }

        internal void Enter()
        {
            _mouse.Enter(0);
            _keyboard.Enter(48);
        }

        internal void Update(string mouse, string keyboard, BatteryObservation mouseBattery,
            BatteryObservation keyboardBattery, bool busy, string message, ImageSource mouseImage)
        {
            _mouse.Update(mouse, mouseBattery, busy);
            _keyboard.Update(keyboard, keyboardBattery, busy);
            _mouse.Artwork.Source = mouseImage;
            _notice.Text = message;
        }

        internal void RefreshAppearance()
        {
            _mouse.Highlight(false);
            _keyboard.Highlight(false);
        }

        private sealed class DeviceTile : Button
        {
            internal readonly Image Artwork;
            private readonly Border _signal;
            private readonly TextBlock _status;
            private readonly TextBlock _battery;
            private readonly SolidColorBrush _outline = new SolidColorBrush();
            private readonly TranslateTransform _arrow = new TranslateTransform();
            private readonly TranslateTransform _lift = new TranslateTransform();
            private readonly TranslateTransform _offset = new TranslateTransform();
            private readonly DropShadowEffect _shadow;
            private readonly TranslateTransform _entrance = new TranslateTransform();

            internal DeviceTile(string id, string name, string type, string icon, ImageSource image)
            {
                AutomationProperties.SetAutomationId(this, id);
                AutomationProperties.SetName(this, name);
                Style = null;
                Template = SurfaceTemplate();
                Cursor = Cursors.Hand;
                RenderTransform = _entrance;
                _shadow = new DropShadowEffect
                {
                    ShadowDepth = 6, BlurRadius = 24, Direction = 270, Color = Color.FromRgb(13, 20, 32)
                };
                Border frame = new Border
                {
                    Background = DriverTheme.ModalSurface, BorderBrush = _outline, BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(16), Effect = _shadow
                };
                Grid content = new Grid();
                content.RowDefinitions.Add(new RowDefinition { Height = new GridLength(64) });
                content.RowDefinitions.Add(new RowDefinition());
                content.RowDefinitions.Add(new RowDefinition { Height = new GridLength(84) });
                Grid header = new Grid { Margin = new Thickness(26, 6, 26, 0) };
                StackPanel kind = new StackPanel
                {
                    Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Left,
                    VerticalAlignment = VerticalAlignment.Center
                };
                kind.Children.Add(new OfficialVectorIcon(icon)
                {
                    Width = 20, Height = 20, Foreground = DriverTheme.Secondary,
                    Margin = new Thickness(0, 0, 8, 0)
                });
                kind.Children.Add(new TextBlock
                {
                    Text = type, FontSize = 14, FontWeight = FontWeights.Medium,
                    Foreground = DriverTheme.Secondary, VerticalAlignment = VerticalAlignment.Center
                });
                header.Children.Add(kind);
                StackPanel details = new StackPanel
                {
                    Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right,
                    VerticalAlignment = VerticalAlignment.Center
                };
                _signal = new Border
                {
                    Width = 7, Height = 7, CornerRadius = new CornerRadius(4),
                    Margin = new Thickness(0, 0, 7, 0)
                };
                details.Children.Add(_signal);
                _status = new TextBlock { VerticalAlignment = VerticalAlignment.Center, FontSize = 13 };
                AutomationProperties.SetAutomationId(_status, id + "Status");
                details.Children.Add(_status);
                _battery = new TextBlock
                {
                    VerticalAlignment = VerticalAlignment.Center, FontSize = 13, FontWeight = FontWeights.SemiBold,
                    Foreground = DriverTheme.Text, Margin = new Thickness(12, 0, 0, 0)
                };
                details.Children.Add(_battery);
                header.Children.Add(details);
                content.Children.Add(header);
                TransformGroup transforms = new TransformGroup();
                transforms.Children.Add(_lift);
                transforms.Children.Add(_offset);
                Artwork = new Image
                {
                    Source = image, Stretch = Stretch.Uniform, RenderTransform = transforms,
                    HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                    Effect = new DropShadowEffect
                    {
                        Direction = 270, ShadowDepth = 8, BlurRadius = 18,
                        Color = Color.FromRgb(15, 20, 28), Opacity = .18
                    }
                };
                RenderOptions.SetBitmapScalingMode(Artwork, BitmapScalingMode.HighQuality);
                AutomationProperties.SetAutomationId(Artwork, id + "Artwork");
                Grid cover = new Grid { Background = Brushes.Transparent, Children = { Artwork } };
                cover.SizeChanged += delegate
                {
                    Artwork.Width = cover.ActualWidth * .81;
                    Artwork.Height = cover.ActualHeight * .82;
                };
                cover.MouseMove += delegate(object sender, MouseEventArgs e)
                {
                    if (!DriverTheme.CanAnimate(this, true, 200)) return;
                    Point point = e.GetPosition(cover);
                    Move((point.X / Math.Max(1, cover.ActualWidth) - .5) * 12,
                        (point.Y / Math.Max(1, cover.ActualHeight) - .5) * 8, true);
                };
                cover.MouseLeave += delegate { Move(0, 0, true); };
                Grid.SetRow(cover, 1);
                content.Children.Add(cover);
                Grid footer = new Grid { Margin = new Thickness(26, 0, 26, 8) };
                footer.ColumnDefinitions.Add(new ColumnDefinition());
                footer.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(40) });
                TextBlock title = new TextBlock
                {
                    Text = name, FontFamily = new FontFamily("Segoe UI"), FontSize = 23,
                    FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center,
                    Foreground = DriverTheme.Headline, TextTrimming = TextTrimming.CharacterEllipsis
                };
                AutomationProperties.SetAutomationId(title, id + "Title");
                footer.Children.Add(title);
                TextBlock arrow = (TextBlock)DriverTheme.Icon("\uE72A", 19);
                arrow.Foreground = DriverTheme.Text;
                arrow.RenderTransform = _arrow;
                Grid.SetColumn(arrow, 1);
                footer.Children.Add(arrow);
                Grid.SetRow(footer, 2);
                content.Children.Add(footer);
                // Keep the shadow on the static surface rather than re-rendering the moving artwork.
                Content = new Grid { Children = { frame, content } };
                foreach (DependencyObject target in new DependencyObject[]
                    { _outline, _shadow, _lift, _offset, _entrance, _arrow })
                    DriverTheme.OwnMotionTarget(this, target);
                MouseEnter += delegate { Highlight(true); };
                MouseLeave += delegate { Highlight(true); };
                IsKeyboardFocusedChanged += delegate { Highlight(true); };
                IsEnabledChanged += delegate { Highlight(false); };
                IsVisibleChanged += delegate
                {
                    if (IsVisible) return;
                    DriverTheme.TransitionDouble(this, OpacityProperty, 1, 0, false, false);
                    DriverTheme.TransitionDouble(_entrance, TranslateTransform.YProperty, 0, 0, false, false);
                    Move(0, 0, false);
                    Highlight(false);
                };
                Highlight(false);
            }

            internal void Update(string status, BatteryObservation observation, bool busy)
            {
                IsEnabled = !busy;
                _status.Text = status;
                bool connected = status.Contains("已连接");
                _status.Foreground = connected ? DriverTheme.Success :
                    status == "扫描失败" ? DriverTheme.Warning : DriverTheme.Secondary60;
                _signal.Background = connected || status == "扫描失败" ? _status.Foreground : DriverTheme.Hint40;
                _battery.Text = connected && observation != null && observation.Freshness == BatteryFreshness.Fresh &&
                    observation.Percent.HasValue ? observation.Percent.Value + "%" : String.Empty;
                _battery.Visibility = _battery.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
                AutomationProperties.SetItemStatus(this, (status + " " + _battery.Text).TrimEnd());
            }

            internal void Enter(int delay)
            {
                DriverTheme.EnterDeviceTile(this, _entrance, delay);
            }

            private void Move(double x, double y, bool animate)
            {
                DriverTheme.TransitionDouble(_offset, TranslateTransform.XProperty, x, 200, animate, false);
                DriverTheme.TransitionDouble(_offset, TranslateTransform.YProperty, y, 200, animate, false);
            }

            internal void Highlight(bool animate)
            {
                bool active = IsVisible && IsEnabled && (IsMouseOver || IsKeyboardFocused);
                DriverTheme.TransitionColor(_outline,
                    ((SolidColorBrush)(IsKeyboardFocused ? DriverTheme.Accent :
                        active ? DriverTheme.FocusBorder : DriverTheme.Line)).Color, 200, animate);
                DriverTheme.TransitionDouble(_shadow, DropShadowEffect.OpacityProperty, active ? .14 : .055,
                    300, animate, false);
                DriverTheme.TransitionDouble(_arrow, TranslateTransform.XProperty, active ? 5 : 0,
                    180, animate, false);
                DriverTheme.TransitionDeviceLift(_lift, active, animate);
            }
        }
    }
}
