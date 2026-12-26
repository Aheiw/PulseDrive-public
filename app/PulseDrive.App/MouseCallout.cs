using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;

namespace PulseDrive.App
{
    // All coordinates are in the common 800 x 600 artwork space, independent of label length.
    internal sealed class MouseCallout : Button
    {
        private static readonly Point[] Anchors = {
            new Point(315, 92), new Point(490, 190), new Point(400, 127),
            new Point(251, 316), new Point(247, 231), new Point(468, 418)
        };
        private static readonly int[] Rows = { 0, 1, 0, 2, 1, 2 };
        private static readonly string[] Labels = { "主按键", "次按键", "滚轮按下", "侧键 1", "侧键 2", "底部按键" };
        private static readonly string[] Defaults = { "左键", "右键", "中键", "后退", "前进", "DPI循环" };
        private readonly TextBlock _caption;
        private readonly TextBlock _action;
        private readonly Polyline _leader;
        private readonly Grid _marker;
        private readonly Ellipse _ring;
        private readonly ScaleTransform _scale = new ScaleTransform();
        private readonly int _slot;
        private int _selected = -1;

        internal MouseCallout(Canvas stage, int slot, Action toggle)
        {
            _slot = slot;
            bool left = slot == 0 || slot == 3 || slot == 4;
            Width = 162;
            Height = 66;
            Padding = new Thickness(16, 8, 16, 8);
            BorderThickness = new Thickness(1);
            HorizontalContentAlignment = HorizontalAlignment.Stretch;
            VerticalContentAlignment = VerticalAlignment.Center;
            Cursor = Cursors.Hand;
            Effect = new DropShadowEffect { BlurRadius = 14, ShadowDepth = 3, Opacity = .09 };
            Template = LabelTemplate();
            AutomationProperties.SetAutomationId(this, "AtkButtonHotspot" + slot);
            StackPanel content = new StackPanel();
            _caption = new TextBlock {
                Text = "0" + (slot + 1) + "   " + Labels[slot], FontSize = 13, Height = 20,
                TextAlignment = left ? TextAlignment.Right : TextAlignment.Left
            };
            _action = new TextBlock {
                FontSize = 17, FontWeight = FontWeights.SemiBold, Height = 26,
                TextAlignment = _caption.TextAlignment, TextTrimming = TextTrimming.CharacterEllipsis
            };
            content.Children.Add(_caption);
            content.Children.Add(_action);
            Content = content;
            SetAction(null);

            double x = left ? 20 : 800 - Width - 20;
            double y = 60 + 158 * Rows[slot];
            Canvas.SetLeft(this, x);
            Canvas.SetTop(this, y);
            Point anchor = Anchors[slot];
            double endX = left ? x + Width : x;
            double endY = y + Height / 2;
            double bend = Math.Min(Math.Abs(endY - anchor.Y), Math.Abs(endX - anchor.X) - 24);
            _leader = new Polyline {
                IsHitTestVisible = false, StrokeLineJoin = PenLineJoin.Round,
                Points = new PointCollection {
                    new Point(endX, endY), new Point(endX + (left ? 24 : -24), endY),
                    new Point(endX + (left ? 24 + bend : -24 - bend), anchor.Y), anchor
                }
            };
            stage.Children.Add(_leader);
            _marker = new Grid {
                Width = 32, Height = 32,
                RenderTransform = _scale, RenderTransformOrigin = new Point(.5, .5)
            };
            _ring = new Ellipse { Width = 16, Height = 16, StrokeThickness = 2, Fill = Brushes.White };
            _marker.Children.Add(_ring);
            _marker.Children.Add(new Ellipse { Width = 6, Height = 6, Fill = DriverTheme.Orange });
            Button point = new Button {
                Focusable = false, IsTabStop = false, Cursor = Cursors.Hand, MinHeight = 0,
                Background = Brushes.Transparent, BorderThickness = new Thickness(0),
                Padding = new Thickness(0), Template = LabelTemplate()
            };
            AutomationProperties.SetAutomationId(point, "AtkButtonPoint" + slot);
            AutomationProperties.SetName(point, "选择" + Labels[slot]);
            _marker.Children.Add(point);
            Canvas.SetLeft(_marker, anchor.X - 16);
            Canvas.SetTop(_marker, anchor.Y - 16);
            stage.Children.Add(_marker);
            stage.Children.Add(this);
            DriverTheme.OwnMotionTarget(this, _scale);
            foreach (Button target in new Button[] { this, point })
            {
                target.Click += delegate { toggle(); };
                target.MouseRightButtonUp += delegate(object sender, MouseButtonEventArgs e) { toggle(); e.Handled = true; };
                target.MouseEnter += delegate { Refresh(_selected, Visibility == Visibility.Visible); };
                target.MouseLeave += delegate { Refresh(_selected, Visibility == Visibility.Visible); };
            }
            IsKeyboardFocusWithinChanged += delegate { Refresh(_selected, Visibility == Visibility.Visible); };
            Refresh(-1);
        }

        internal void SetAction(string action)
        {
            _action.Text = String.IsNullOrWhiteSpace(action) ? Defaults[_slot] : action;
            ToolTip = Labels[_slot] + " · " + _action.Text;
            AutomationProperties.SetName(this, "选择" + ToolTip);
        }

        internal void Refresh(int selected, bool show = true, bool animate = true)
        {
            _selected = selected;
            Visibility = _marker.Visibility = _leader.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
            bool active = selected == _slot;
            bool hover = IsMouseOver || _marker.IsMouseOver || IsKeyboardFocusWithin;
            bool highlight = active || hover;
            Background = active ? DriverTheme.Accent : DriverTheme.OpaqueSurface;
            BorderBrush = hover ? DriverTheme.Orange : active ? DriverTheme.Accent : DriverTheme.Line;
            _caption.Foreground = active ? DriverTheme.SelectedMuted : DriverTheme.Secondary;
            _action.Foreground = active ? DriverTheme.OnAccent : DriverTheme.Text;
            _leader.Stroke = highlight ? DriverTheme.Orange : Brushes.Gray;
            _leader.StrokeThickness = highlight ? 2 : 1.35;
            _ring.Stroke = highlight ? DriverTheme.Orange : Brushes.Gray;
            _ring.Width = _ring.Height = active ? 18 : 16;
            _ring.StrokeThickness = active ? 3 : 1.5;
            AutomationProperties.SetItemStatus(this, active ? "selected" : "normal");
            bool motion = animate && IsLoaded && IsVisible;
            double zoom = hover ? 1.18 : 1;
            DriverTheme.TransitionDouble(_scale, ScaleTransform.ScaleXProperty, zoom, 140, motion, false);
            DriverTheme.TransitionDouble(_scale, ScaleTransform.ScaleYProperty, zoom, 140, motion, false);
            DriverTheme.TransitionDouble(_leader, OpacityProperty,
                highlight ? 1 : selected < 0 ? .78 : .52, 150, motion, false);
        }

        private static ControlTemplate LabelTemplate()
        {
            FrameworkElementFactory chrome = new FrameworkElementFactory(typeof(Border));
            chrome.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(BackgroundProperty));
            chrome.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(BorderBrushProperty));
            chrome.SetValue(Border.BorderThicknessProperty, new TemplateBindingExtension(BorderThicknessProperty));
            chrome.SetValue(Border.CornerRadiusProperty, new CornerRadius(8));
            chrome.SetValue(Border.PaddingProperty, new TemplateBindingExtension(PaddingProperty));
            FrameworkElementFactory presenter = new FrameworkElementFactory(typeof(ContentPresenter));
            presenter.SetValue(VerticalAlignmentProperty, VerticalAlignment.Center);
            chrome.AppendChild(presenter);
            return new ControlTemplate(typeof(Button)) { VisualTree = chrome };
        }
    }
}
