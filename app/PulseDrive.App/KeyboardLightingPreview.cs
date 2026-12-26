using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Hsv = PulseDrive.App.ApplicationSettingsWindow.ThemeColorControl;

namespace PulseDrive.App
{
    // A local illustration of the lighting options, independent of any device or input hooks.
    internal sealed class KeyboardLightingPreview
    {
        private sealed class KeyLight
        {
            internal Button Key;
            internal double X, Y, Radius, Angle, Seed;
            internal readonly SolidColorBrush Edge = new SolidColorBrush();
            internal readonly LinearGradientBrush Face = new LinearGradientBrush
            {
                EndPoint = new Point(0, 1),
                GradientStops = new GradientStopCollection {
                    new GradientStop(Colors.Transparent, 0), new GradientStop(Colors.Transparent, .84),
                    new GradientStop(Colors.Transparent, 1)
                }
            };
        }

        private readonly List<KeyLight> _lights = new List<KeyLight>();
        private readonly DispatcherTimer _timer = new DispatcherTimer(DispatcherPriority.Background);
        private readonly Stopwatch _elapsed = new Stopwatch();
        private readonly Canvas _board;
        private int _effect, _brightness, _speed;
        private Color? _single;
        private bool _paused;
        private double _phase;

        internal KeyboardLightingPreview(Canvas board)
        {
            _board = board;
            foreach (Button key in board.Children)
            {
                double x = (Canvas.GetLeft(key) + key.Width / 2) / board.Width;
                double y = (Canvas.GetTop(key) + key.Height / 2) / board.Height;
                double dx = x - .5, dy = (y - .5) * board.Height / board.Width;
                _lights.Add(new KeyLight {
                    Key = key, X = x, Y = y, Radius = Math.Sqrt(dx * dx + dy * dy),
                    Angle = Math.Atan2(dy, dx) / (2 * Math.PI), Seed = Fraction((int)key.Tag * .618034)
                });
            }
            _timer.Interval = TimeSpan.FromMilliseconds(40);
            _timer.Tick += delegate
            {
                if (!ShouldAnimate()) { UpdateClock(); return; }
                _phase = Fraction(_phase + _elapsed.Elapsed.TotalSeconds * (.08 + .045 * _speed));
                _elapsed.Restart();
                Paint();
            };
            board.Loaded += delegate { UpdateClock(); };
            board.IsVisibleChanged += delegate { UpdateClock(); };
            board.Unloaded += delegate { _timer.Stop(); _elapsed.Reset(); };
        }

        internal bool Active { get { return _effect > 0 && _effect <= 18 && _brightness > 0; } }

        internal void Configure(int effect, int brightness, int speed, Color? single, bool paused)
        {
            if (_effect != effect) _phase = 0;
            _effect = effect;
            _brightness = brightness;
            _speed = speed;
            _single = single;
            _paused = paused;
            if (Active)
            {
                Paint();
                foreach (KeyLight lamp in _lights)
                {
                    lamp.Key.Background = lamp.Face;
                    lamp.Key.BorderBrush = lamp.Edge;
                }
            }
            UpdateClock();
        }

        private bool ShouldAnimate()
        {
            return Active && _effect != 1 && !_paused && _board.IsLoaded && _board.IsVisible &&
                SystemParameters.ClientAreaAnimation;
        }

        private void UpdateClock()
        {
            if (ShouldAnimate())
            {
                if (_timer.IsEnabled) return;
                _elapsed.Restart();
                _timer.Start();
            }
            else
            {
                _timer.Stop();
                _elapsed.Reset();
            }
        }

        private static double Fraction(double n) { return n - Math.Floor(n); }
        private static double Wave(double n) { return .5 + .5 * Math.Cos(n * 2 * Math.PI); }
        private static double Beam(double offset) { return Math.Exp(-offset * offset * 55); }

        private static Color Mix(Color from, Color to, double weight)
        {
            return Color.FromRgb((byte)(from.R + (to.R - from.R) * weight),
                (byte)(from.G + (to.G - from.G) * weight), (byte)(from.B + (to.B - from.B) * weight));
        }

        private void Paint()
        {
            bool dark = DriverTheme.IsDarkAppearance;
            Color neutral = ((SolidColorBrush)F87ProKeyboardLayoutWindow.KeyboardKeyBrush).Color;
            double t = _phase;
            foreach (KeyLight lamp in _lights)
            {
                double x = lamp.X, y = lamp.Y, r = lamp.Radius, a = lamp.Angle;
                double hue = .94 - .86 * x - .08 * y + t;
                double intensity = 1;
                switch (_effect)
                {
                    case 1: hue -= t; break;
                    case 2: intensity = .08 + .92 * Wave(t); break;
                    case 3: intensity = .78 + .22 * Wave(x - t); break;
                    case 4: intensity = Math.Pow(Wave(lamp.Seed - t), 16); break;
                    case 5: intensity = Math.Pow(Wave(y * .68 - t + .45 * Math.Sin(x * 35)), 4); break;
                    case 6: hue = a - t; break;
                    case 7: intensity = Math.Pow(Wave(2 * r - t), 3); break;
                    case 8: intensity = Math.Pow(Wave(lamp.Seed * 5 - t), 6); hue = lamp.Seed; break;
                    case 9: intensity = 1 - Math.Pow(Wave(x + .3 * y - t), 5); break;
                    case 10: intensity = Wave(2 * x - t); break;
                    case 11: intensity = Wave(x - t + .25 * Math.Sin(6 * y)); break;
                    case 12: intensity = Math.Exp(-4 * Fraction(t - x - y * .18)); break;
                    case 13: intensity = Beam(y - .5 - .29 * Math.Sin(2 * Math.PI * (x - t))); break;
                    case 14: intensity = Beam(x - Wave(t)); break;
                    case 15: hue = a - t; intensity = .15 + .85 * Wave(4 * a - t); break;
                    case 16: hue = y * .8 - t; intensity = .6 + .4 * Wave(y - t); break;
                    case 17: hue = r * 2 - t; intensity = Wave(r * 2 - t + .15 * Math.Cos(12 * Math.PI * a)); break;
                    case 18: hue = a + 2 * r - t; intensity = .15 + .85 * Wave(2 * hue); break;
                }
                Color light = _single ?? Hsv.HsvToRgb(360 * Fraction(hue), .79, 1);
                double amount = intensity * _brightness / 4d;
                GradientStopCollection stops = lamp.Face.GradientStops;
                stops[0].Color = Mix(neutral, light, amount * (dark ? .16 : .12));
                stops[1].Color = Mix(neutral, light, amount * (dark ? .38 : .42));
                stops[2].Color = Mix(neutral, light, amount * .88);
                lamp.Edge.Color = Mix(dark ? Color.FromRgb(68, 69, 74) : Color.FromRgb(197, 199, 207), light, amount);
            }
        }
    }
}
