using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Media.Effects;

namespace PulseDrive.App
{
    // The stage is separate from the keyboard so the backdrop never samples its own keys.
    internal sealed class KeyboardStage : Grid { }

    internal sealed class KeyboardGlass : Border
    {
        private static readonly DependencyProperty StageBrushProperty = DependencyProperty.Register(
            "StageBrush", typeof(Brush), typeof(KeyboardGlass),
            new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender, OnStageChanged));
        private Rect _sample = Rect.Empty;

        public KeyboardGlass()
        {
            SetBinding(StageBrushProperty, new Binding("Background")
            {
                RelativeSource = new RelativeSource(RelativeSourceMode.FindAncestor, typeof(KeyboardStage), 1)
            });
        }

        private static void OnStageChanged(DependencyObject sender, DependencyPropertyChangedEventArgs e)
        {
            KeyboardGlass glass = (KeyboardGlass)sender;
            glass.LayoutUpdated -= glass.OnPositionChanged;
            if (e.NewValue is Brush && !(e.NewValue is SolidColorBrush))
                glass.LayoutUpdated += glass.OnPositionChanged;
        }

        private Rect StageBounds()
        {
            DependencyObject parent = VisualTreeHelper.GetParent(this);
            while (parent != null && !(parent is KeyboardStage)) parent = VisualTreeHelper.GetParent(parent);
            KeyboardStage stage = parent as KeyboardStage;
            if (stage == null || stage.RenderSize.IsEmpty) return Rect.Empty;
            GeneralTransform toLocal = TransformToAncestor(stage).Inverse;
            return toLocal == null ? Rect.Empty : toLocal.TransformBounds(new Rect(stage.RenderSize));
        }

        private void OnPositionChanged(object sender, EventArgs e)
        {
            if (IsVisible && StageBounds() != _sample) InvalidateVisual();
        }

        protected override void OnRender(DrawingContext context)
        {
            Brush background = (Brush)GetValue(StageBrushProperty);
            // A constant color is invariant under blur. Avoid a second translucent fill.
            if (background != null && !(background is SolidColorBrush))
            {
                _sample = StageBounds();
                if (!_sample.IsEmpty && _sample.Width > 0 && _sample.Height > 0)
                {
                    Rect bounds = new Rect(RenderSize);
                    Rect padded = bounds;
                    padded.Inflate(16, 16);
                    DrawingVisual layer = new DrawingVisual();
                    using (DrawingContext drawing = layer.RenderOpen())
                    {
                        drawing.PushClip(new RectangleGeometry(padded));
                        drawing.DrawRectangle(background, null, _sample);
                        drawing.Pop();
                    }
                    layer.Effect = new BlurEffect { Radius = 8, KernelType = KernelType.Gaussian };
                    VisualBrush blur = new VisualBrush(layer)
                    {
                        ViewboxUnits = BrushMappingMode.Absolute, Viewbox = bounds, Stretch = Stretch.Fill
                    };
                    context.DrawRoundedRectangle(blur, null, bounds, CornerRadius.TopLeft, CornerRadius.TopLeft);
                }
            }
            base.OnRender(context);
        }
    }
}
