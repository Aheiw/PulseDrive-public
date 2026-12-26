using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace PulseDrive.App
{
    // One controllable timeline per visible feature page, shared by all of its rows.
    internal sealed class HubReveal
    {
        private enum Mode { Feature, KeyboardPage, KeyboardBox }

        private static readonly DependencyProperty PhaseProperty = DependencyProperty.RegisterAttached(
            "Phase", typeof(int), typeof(HubReveal), new PropertyMetadata(-2));
        private static readonly IEasingFunction Entrance = new DriverTheme.CssBezierEase(0, 0, .38, .9);
        private readonly FrameworkElement _root;
        private readonly List<Action> _detach = new List<Action>();
        private DispatcherOperation _pending;
        private ClockGroup _clock;

        internal HubReveal(FrameworkElement root)
        {
            _root = root;
            root.Unloaded += delegate { Stop(); };
            root.IsVisibleChanged += delegate { if (!root.IsVisible) Stop(); };
            root.PreviewMouseDown += delegate { Respond(); };
            root.PreviewMouseWheel += delegate { Respond(); };
            root.PreviewGotKeyboardFocus += delegate { Respond(); };
        }

        internal static void Mark(FrameworkElement element, int phase = 0)
        {
            element.SetValue(PhaseProperty, phase);
        }

        internal void Request(bool keyboard)
        {
            Queue(keyboard ? Mode.KeyboardPage : Mode.Feature);
        }

        internal static void AttachKeyboardBox(Canvas board)
        {
            HubReveal reveal = new HubReveal(board);
            // An unselected layer can load before it is visible or has a layout.
            board.Loaded += reveal.OnBoardReady;
            board.SizeChanged += reveal.OnBoardReady;
            board.IsVisibleChanged += reveal.OnBoardVisibilityChanged;
        }

        private void OnBoardVisibilityChanged(object sender, DependencyPropertyChangedEventArgs e)
        {
            if (_root.IsVisible) OnBoardReady(sender, EventArgs.Empty);
        }

        private void OnBoardReady(object sender, EventArgs e)
        {
            if (!_root.IsLoaded || !_root.IsVisible || _pending != null) return;
            Queue(Mode.KeyboardBox);
        }

        private void Queue(Mode mode)
        {
            Stop();
            if (mode != Mode.KeyboardBox && !DriverTheme.CanAnimate(_root, true, 240)) return;
            _pending = _root.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(delegate
            {
                _pending = null;
                if (!_root.IsLoaded || !_root.IsVisible) return;
                if (mode == Mode.KeyboardBox)
                {
                    if (_root.ActualWidth <= 0 || _root.ActualHeight <= 0) return;
                    _root.Loaded -= OnBoardReady;
                    _root.SizeChanged -= OnBoardReady;
                    _root.IsVisibleChanged -= OnBoardVisibilityChanged;
                }
                if (DriverTheme.CanAnimate(_root, true, 240)) Play(mode);
            }));
        }

        internal void Stop()
        {
            if (_pending != null) _pending.Abort();
            _pending = null;
            if (_clock == null) return;
            SystemParameters.StaticPropertyChanged -= OnMotionPreferenceChanged;
            _clock.Completed -= Completed;
            _clock.Controller.Remove();
            _clock = null;
            foreach (Action detach in _detach) detach();
            _detach.Clear();
        }

        private void Completed(object sender, EventArgs e)
        {
            if (Object.ReferenceEquals(sender, _clock)) Stop();
        }

        private void OnMotionPreferenceChanged(object sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == "ClientAreaAnimation" && !SystemParameters.ClientAreaAnimation) Stop();
        }

        private void Respond()
        {
            if (_pending != null || (_clock != null && !_clock.CurrentTime.HasValue)) Stop();
            if (_clock == null) return;
            double remaining = (_clock.NaturalDuration.TimeSpan - _clock.CurrentTime.Value).TotalMilliseconds;
            _clock.Controller.SpeedRatio = Math.Max(_clock.Controller.SpeedRatio, remaining / 90);
        }

        private sealed class Item
        {
            internal FrameworkElement Element;
            internal int Phase;
            internal Rect Bounds;
        }

        private void Collect(DependencyObject node, Rect clip, List<Item> items)
        {
            FrameworkElement element = node as FrameworkElement;
            if (element != null && element != _root)
            {
                if (element.Visibility != Visibility.Visible) return;
                int phase = (int)element.GetValue(PhaseProperty);
                if (phase >= -1 || element.ClipToBounds || element is ScrollViewer)
                {
                    Rect bounds = element.TransformToAncestor(_root).TransformBounds(new Rect(element.RenderSize));
                    if (!bounds.IntersectsWith(clip) || bounds.Width <= 0 || bounds.Height <= 0) return;
                    if (phase >= -1)
                    {
                        items.Add(new Item { Element = element, Phase = phase, Bounds = bounds });
                        return;
                    }
                    clip.Intersect(bounds);
                }
            }
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++)
                Collect(VisualTreeHelper.GetChild(node, i), clip, items);
        }

        // The official row curve reaches .82 at 60% of eased progress, not at 180 ms.
        private sealed class RowEase : EasingFunctionBase
        {
            internal RowEase() { EasingMode = EasingMode.EaseIn; }
            protected override double EaseInCore(double t)
            {
                double x = Entrance.Ease(t);
                return (x <= .6 ? x * .44 / .6 : .44 + (x - .6) * .18 / .4) / .62;
            }
            protected override Freezable CreateInstanceCore() { return new RowEase(); }
        }

        private static DoubleAnimationUsingKeyFrames Track(
            double from, double to, double delay, double duration, IEasingFunction ease)
        {
            DoubleAnimationUsingKeyFrames track = new DoubleAnimationUsingKeyFrames
            {
                FillBehavior = FillBehavior.Stop
            };
            track.KeyFrames.Add(new DiscreteDoubleKeyFrame(from, KeyTime.FromTimeSpan(TimeSpan.Zero)));
            if (delay > 0)
                track.KeyFrames.Add(new DiscreteDoubleKeyFrame(from, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(delay))));
            track.KeyFrames.Add(new EasingDoubleKeyFrame(to,
                KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(delay + duration)), ease));
            return track;
        }

        private void Play(Mode mode)
        {
            bool keyboard = mode != Mode.Feature;
            List<Item> visible = new List<Item>();
            Collect(_root, new Rect(_root.RenderSize), visible);
            if (visible.Count == 0) return;
            ParallelTimeline timeline = new ParallelTimeline { FillBehavior = FillBehavior.Stop };
            List<Action<ClockGroup>> attach = new List<Action<ClockGroup>>();
            int index = 0;
            double stagger = Math.Min(24, 120.0 / Math.Max(1, Math.Min(24, visible.Count) - 1));
            foreach (var group in visible.GroupBy(item => item.Phase).OrderBy(group => group.Key))
            {
                List<List<Item>> rows = new List<List<Item>>();
                foreach (Item item in group.OrderBy(i => i.Bounds.Top))
                {
                    if (rows.Count == 0 || item.Bounds.Top - rows.Last()[0].Bounds.Top >= 8)
                        rows.Add(new List<Item>());
                    rows.Last().Add(item);
                }
                for (int row = 0; row < rows.Count; row++)
                {
                    double delay = Math.Max(0, group.Key) * 72 + row * Math.Min(18, 90.0 / Math.Max(1, rows.Count - 1));
                    if (group.Key == -1)
                    {
                        int track = timeline.Children.Count;
                        if (mode == Mode.KeyboardBox)
                        {
                            double step = Math.Min(24, 120.0 / Math.Max(1, rows.Count - 1));
                            timeline.Children.Add(Track(0, 1, row * step, 300, Entrance));
                        }
                        else timeline.Children.Add(Track(.38, 1, Math.Min(180, delay), 300, new RowEase()));
                        foreach (Item key in rows[row])
                            attach.Add(clocks => Apply(key.Element, (AnimationClock)clocks.Children[track]));
                        continue;
                    }
                    foreach (Item item in rows[row].OrderBy(i => i.Bounds.Left))
                    {
                        if (index >= (keyboard ? 64 : 24)) break;
                        double start = keyboard ? Math.Min(240, delay) : index * stagger;
                        index++;
                        FrameworkElement target = item.Element;
                        int track = timeline.Children.Count;
                        timeline.Children.Add(Track(keyboard ? .2 : .08, target.Opacity, start, 240, Entrance));
                        timeline.Children.Add(Track(keyboard ? 2 : 4, 0, start, 240, Entrance));
                        attach.Add(clocks =>
                        {
                            Apply(target, (AnimationClock)clocks.Children[track]);
                            Transform prior = target.RenderTransform;
                            TranslateTransform slide = new TranslateTransform();
                            TransformGroup transforms = new TransformGroup();
                            if (prior != null) transforms.Children.Add(prior);
                            transforms.Children.Add(slide);
                            target.SetCurrentValue(UIElement.RenderTransformProperty, transforms);
                            slide.ApplyAnimationClock(TranslateTransform.YProperty, (AnimationClock)clocks.Children[track + 1]);
                            _detach.Add(delegate
                            {
                                if (target.RenderTransform == transforms)
                                    target.SetCurrentValue(UIElement.RenderTransformProperty, prior);
                            });
                        });
                    }
                }
            }
            _clock = (ClockGroup)timeline.CreateClock(true);
            _clock.Completed += Completed;
            SystemParameters.StaticPropertyChanged += OnMotionPreferenceChanged;
            foreach (var bind in attach) bind(_clock);
            _clock.Controller.Begin();
        }

        private void Apply(FrameworkElement target, AnimationClock clock)
        {
            target.ApplyAnimationClock(UIElement.OpacityProperty, clock);
            _detach.Add(delegate { target.ApplyAnimationClock(UIElement.OpacityProperty, null); });
        }
    }
}
