using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shell;
using System.Windows.Threading;

namespace PulseDrive.App
{
    internal static class DriverDialog
    {
        internal const double ModalDimFadeInMilliseconds = 220;
        internal const double ModalDimFadeOutMilliseconds = 160;

        private sealed class ModalDimAdorner : Adorner
        {
            private static readonly Brush DimBrush = new SolidColorBrush(Color.FromArgb(0x80, 0, 0, 0));

            internal ModalDimAdorner(UIElement adornedElement)
                : base(adornedElement)
            {
                Opacity = 0;
                IsHitTestVisible = false;
                IsEnabled = false;
            }

            protected override void OnRender(DrawingContext drawingContext)
            {
                drawingContext.DrawRectangle(
                    DimBrush,
                    null,
                    new Rect(new Point(0, 0), AdornedElement.RenderSize));
            }
        }

        private static readonly DependencyProperty ChromeInstalledProperty = DependencyProperty.RegisterAttached(
            "ChromeInstalled", typeof(bool), typeof(DriverDialog), new PropertyMetadata(false));
        private static readonly DependencyProperty ChromeDecoratedProperty = DependencyProperty.RegisterAttached(
            "ChromeDecorated", typeof(bool), typeof(DriverDialog), new PropertyMetadata(false));

        internal static void InstallWindowChrome(Window window)
        {
            if (window == null) throw new ArgumentNullException("window");
            if (window.WindowStyle == WindowStyle.None ||
                (bool)window.GetValue(ChromeInstalledProperty)) return;
            window.SetValue(ChromeInstalledProperty, true);
            window.WindowStyle = WindowStyle.None;
            window.SourceInitialized += delegate { DecorateWindow(window); };
            if (new WindowInteropHelper(window).Handle != IntPtr.Zero) DecorateWindow(window);
        }

        internal static void DecorateWindow(Window window)
        {
            if (window == null) throw new ArgumentNullException("window");
            if ((bool)window.GetValue(ChromeDecoratedProperty) ||
                window.WindowStyle == WindowStyle.None &&
                    !(bool)window.GetValue(ChromeInstalledProperty)) return;
            window.SetValue(ChromeInstalledProperty, true);
            window.WindowStyle = WindowStyle.None;
            bool aulaTheme = AulaF87Theme.IsApplied(window);
            WindowChrome.SetWindowChrome(window, new WindowChrome
            {
                CaptionHeight = 42,
                ResizeBorderThickness = window.ResizeMode == ResizeMode.NoResize ||
                    window.ResizeMode == ResizeMode.CanMinimize ? new Thickness(0) : new Thickness(6),
                CornerRadius = new CornerRadius(aulaTheme ? 0 : 8),
                GlassFrameThickness = new Thickness(0),
                UseAeroCaptionButtons = false
            });
            object content = window.Content;
            Grid frame = new Grid { ClipToBounds = true };
            frame.RowDefinitions.Add(new RowDefinition { Height = new GridLength(42) });
            frame.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            TextBlock title = new TextBlock
            {
                FontSize = 13,
                FontWeight = FontWeights.Medium,
                Foreground = aulaTheme ? AulaF87Theme.Text : DriverTheme.Text,
                TextTrimming = TextTrimming.CharacterEllipsis,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(18, 0, 44, 0)
            };
            title.SetBinding(TextBlock.TextProperty, new Binding("Title") { Source = window });
            Border caption = new Border
            {
                Background = aulaTheme ? AulaF87Theme.Window : DriverTheme.Window,
                Child = title
            };
            frame.Children.Add(caption);
            Button close = DriverTheme.IconButton("\uE8BB", "关闭");
            if (aulaTheme) close.Foreground = AulaF87Theme.Secondary;
            close.Width = 36;
            close.Height = 34;
            close.HorizontalAlignment = HorizontalAlignment.Right;
            close.VerticalAlignment = VerticalAlignment.Top;
            close.Margin = new Thickness(0, 4, 6, 0);
            close.Click += delegate { window.Close(); };
            WindowChrome.SetIsHitTestVisibleInChrome(close, true);
            frame.Children.Add(close);
            ContentPresenter presenter = new ContentPresenter
            {
                ContentTemplate = window.ContentTemplate,
                ContentTemplateSelector = window.ContentTemplateSelector,
                ContentStringFormat = window.ContentStringFormat
            };
            Grid.SetRow(presenter, 1);
            frame.Children.Add(presenter);
            Border root = new Border
            {
                Name = "DriverWindowFrame",
                Background = aulaTheme ? AulaF87Theme.Window : DriverTheme.Window,
                BorderBrush = aulaTheme ? AulaF87Theme.Line : DriverTheme.Line,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(aulaTheme ? 0 : 8),
                Child = frame
            };
            // Detach the old logical parent before placing the content inside its new frame.
            window.Content = null;
            presenter.Content = content;
            window.Content = root;
            window.SetValue(ChromeDecoratedProperty, true);
        }

        internal static MessageBoxResult Show(
            Window owner, string message, string caption,
            MessageBoxButton buttons = MessageBoxButton.OK,
            MessageBoxImage image = MessageBoxImage.None,
            MessageBoxResult defaultResult = MessageBoxResult.None)
        {
            DriverMessageWindow dialog = new DriverMessageWindow(
                message,
                caption,
                buttons,
                image,
                defaultResult,
                AulaF87Theme.IsApplied(owner));
            if (owner != null && owner.IsVisible) dialog.Owner = owner;
            dialog.ShowMessage();
            return dialog.Result;
        }

        internal static Adorner AttachModalDim(Window owner, out AdornerLayer layer)
        {
            layer = null;
            if (owner == null || !owner.IsVisible) return null;
            UIElement content = owner.Content as UIElement;
            if (content == null) return null;
            layer = AdornerLayer.GetAdornerLayer(content);
            if (layer == null) return null;
            ModalDimAdorner adorner = new ModalDimAdorner(content);
            layer.Add(adorner);
            return adorner;
        }

        internal static void FadeModalDim(Adorner adorner, bool entering)
        {
            if (adorner == null) return;
            // hub-dialog uses ease for overlay opacity; ease-in applies only to its closing scale.
            DriverTheme.TransitionDouble(
                adorner,
                UIElement.OpacityProperty,
                entering ? 1 : 0,
                entering ? ModalDimFadeInMilliseconds : ModalDimFadeOutMilliseconds,
                true,
                false);
        }

        internal static void RemoveModalDim(AdornerLayer layer, Adorner adorner)
        {
            if (layer != null && adorner != null) layer.Remove(adorner);
        }
    }

    internal sealed class DriverMessageWindow : Window
    {
        private static BitmapImage _aulaMessageSkin;
        private readonly Border _surface;
        private readonly List<Button> _buttons = new List<Button>();
        private readonly MessageBoxResult _dismissResult;
        private readonly bool _aulaTheme;
        private Adorner _modalDim;
        private bool _isModal;
        private bool _completing;
        private bool _allowClose;
        private bool _closed;

        internal MessageBoxResult Result { get; private set; }
        internal MessageBoxResult DefaultResult { get; private set; }
        internal MessageBoxResult DismissResult { get { return _dismissResult; } }

        internal DriverMessageWindow(
            string message, string caption, MessageBoxButton buttons,
            MessageBoxImage image, MessageBoxResult defaultResult)
            : this(message, caption, buttons, image, defaultResult, false)
        {
        }

        internal DriverMessageWindow(
            string message, string caption, MessageBoxButton buttons,
            MessageBoxImage image, MessageBoxResult defaultResult, bool aulaTheme)
        {
            Title = caption ?? String.Empty;
            _aulaTheme = aulaTheme;
            Width = Math.Min(aulaTheme ? 530 : 328, SystemParameters.WorkArea.Width - 32);
            MaxHeight = Math.Max(240, SystemParameters.WorkArea.Height - 48);
            SizeToContent = SizeToContent.Height;
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            UseLayoutRounding = true;
            DriverTheme.Apply(this);
            if (aulaTheme) AulaF87Theme.Apply(this);
            Background = Brushes.Transparent;

            MessageBoxResult[] choices = Choices(buttons);
            _dismissResult = buttons == MessageBoxButton.OK ? MessageBoxResult.OK :
                buttons == MessageBoxButton.YesNo ? MessageBoxResult.No : MessageBoxResult.Cancel;
            DefaultResult = Array.IndexOf(choices, defaultResult) >= 0
                ? defaultResult
                : _dismissResult;

            BitmapImage aulaMessageSkin = aulaTheme ? LoadAulaMessageSkin() : null;
            _surface = new Border
            {
                MinHeight = aulaTheme ? 200 : 0,
                Background = aulaMessageSkin != null ? Brushes.Transparent :
                    aulaTheme ? AulaF87Theme.Surface : DriverTheme.ModalSurface,
                BorderBrush = aulaTheme ? AulaF87Theme.Line : DriverTheme.Line,
                BorderThickness = new Thickness(aulaMessageSkin != null ? 0 : 1),
                CornerRadius = new CornerRadius(aulaTheme ? 0 : 12),
                Padding = aulaMessageSkin != null ? new Thickness(0) :
                    aulaTheme ? new Thickness(24, 20, 24, 20) : new Thickness(12),
                SnapsToDevicePixels = true
            };
            Content = _surface;
            Grid layout = new Grid();
            layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            layout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            _surface.Child = aulaMessageSkin != null ? CreateAulaMessageSurface(aulaMessageSkin, layout) : layout;

            Grid header = new Grid();
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            TextBlock title = new TextBlock
            {
                Text = Title,
                FontSize = 18,
                FontWeight = FontWeights.Medium,
                TextWrapping = TextWrapping.Wrap,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 12, 0)
            };
            header.Children.Add(title);
            Button close = DriverTheme.IconButton("\uE8BB", "关闭");
            if (aulaTheme) close.Foreground = AulaF87Theme.Secondary;
            close.Width = 28;
            close.Height = 28;
            close.MinWidth = 28;
            close.MinHeight = 28;
            close.Visibility = _dismissResult == MessageBoxResult.None
                ? Visibility.Collapsed : Visibility.Visible;
            close.Click += delegate { Complete(_dismissResult); };
            Grid.SetColumn(close, 1);
            header.Children.Add(close);
            layout.Children.Add(header);

            Grid body = new Grid
            {
                Margin = aulaTheme ? new Thickness(0, 18, 0, 24) : new Thickness(0, 12, 0, 12)
            };
            body.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            if (image != MessageBoxImage.None)
            {
                bool warning = image == MessageBoxImage.Warning;
                bool error = image == MessageBoxImage.Error;
                TextBlock symbol = (TextBlock)DriverTheme.Icon(
                    error ? "\uEA39" : warning ? "\uE7BA" : "\uE946", aulaTheme ? 20 : 24);
                symbol.Foreground = error
                    ? (aulaTheme ? AulaF87Theme.Accent : new SolidColorBrush(Color.FromRgb(217, 48, 54)))
                    : warning
                        ? (aulaTheme ? AulaF87Theme.Accent : DriverTheme.Orange)
                        : (aulaTheme ? AulaF87Theme.Secondary : DriverTheme.Secondary);
                symbol.VerticalAlignment = VerticalAlignment.Top;
                symbol.Margin = new Thickness(0, 1, 12, 0);
                body.Children.Add(symbol);
            }
            ScrollViewer messageScroll = new ScrollViewer
            {
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                MaxHeight = Math.Max(100, MaxHeight - 180),
                Content = new TextBlock
                {
                    Text = message ?? String.Empty,
                    TextWrapping = TextWrapping.Wrap,
                    FontSize = 14,
                    LineHeight = 22,
                    Foreground = aulaTheme ? AulaF87Theme.Secondary : DriverTheme.Secondary
                }
            };
            Grid.SetColumn(messageScroll, 1);
            body.Children.Add(messageScroll);
            Grid.SetRow(body, 1);
            layout.Children.Add(body);

            WrapPanel footer = new WrapPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right
            };
            foreach (MessageBoxResult choice in choices)
            {
                MessageBoxResult result = choice;
                bool primary = choice == MessageBoxResult.Yes || choice == MessageBoxResult.OK;
                Button button = new Button
                {
                    Content = choice == MessageBoxResult.Yes ? "是" : choice == MessageBoxResult.No ? "否" :
                        choice == MessageBoxResult.Cancel ? "取消" : "确定",
                    MinWidth = aulaTheme ? 120 : 72,
                    Height = aulaTheme ? 26 : 32,
                    Margin = new Thickness(aulaTheme ? 8 : footer.Children.Count == 0 ? 0 : 12, 0, 0, 0),
                    IsDefault = choice == DefaultResult
                };
                if (!aulaTheme)
                {
                    button.Background = primary ? DriverTheme.Accent : DriverTheme.Fill;
                    button.Foreground = primary ? DriverTheme.OnAccent : DriverTheme.Text;
                }
                AutomationProperties.SetName(button, (string)button.Content);
                if (primary && !aulaTheme) DriverTheme.MarkPrimary(button);
                button.Click += delegate { Complete(result); };
                _buttons.Add(button);
                footer.Children.Add(button);
            }
            Grid.SetRow(footer, 2);
            layout.Children.Add(footer);
            PreviewKeyDown += delegate(object sender, KeyEventArgs e)
            {
                if (e.Key != Key.Escape || _dismissResult == MessageBoxResult.None) return;
                e.Handled = true;
                Complete(_dismissResult);
            };
            Loaded += delegate
            {
                DriverDialog.FadeModalDim(_modalDim, true);
                DriverTheme.EnterDialog(_surface);
                foreach (Button button in _buttons)
                    if (button.IsDefault) button.Focus();
            };
            Closing += OnClosing;
            Closed += delegate { _closed = true; };
        }

        private static BitmapImage LoadAulaMessageSkin()
        {
            if (_aulaMessageSkin != null) return _aulaMessageSkin;
            using (Stream stream = typeof(DriverMessageWindow).Assembly.GetManifestResourceStream(
                "PulseDrive.App.Assets.OfficialAula.msg_nr.png"))
            {
                if (stream == null) return null;
                BitmapImage image = new BitmapImage();
                image.BeginInit();
                image.CacheOption = BitmapCacheOption.OnLoad;
                image.StreamSource = stream;
                image.EndInit();
                image.Freeze();
                _aulaMessageSkin = image;
                return image;
            }
        }

        private static Grid CreateAulaMessageSurface(BitmapSource skin, FrameworkElement content)
        {
            const int edge = 3;
            Grid frame = new Grid
            {
                Name = "AulaMessageSkin",
                ClipToBounds = true,
                SnapsToDevicePixels = true
            };
            for (int index = 0; index < 3; index++)
            {
                GridLength length = index == 1
                    ? new GridLength(1, GridUnitType.Star) : new GridLength(edge);
                frame.RowDefinitions.Add(new RowDefinition { Height = length });
                frame.ColumnDefinitions.Add(new ColumnDefinition { Width = length });
            }
            int[] left = { 0, edge, skin.PixelWidth - edge };
            int[] top = { 0, edge, skin.PixelHeight - edge };
            int[] widths = { edge, skin.PixelWidth - edge * 2, edge };
            int[] heights = { edge, skin.PixelHeight - edge * 2, edge };
            // Keep the source frame at three pixels while long messages expand its center.
            for (int row = 0; row < 3; row++)
            {
                for (int column = 0; column < 3; column++)
                {
                    CroppedBitmap source = new CroppedBitmap(skin,
                        new Int32Rect(left[column], top[row], widths[column], heights[row]));
                    source.Freeze();
                    Image image = new Image
                    {
                        Source = source,
                        Stretch = Stretch.Fill,
                        IsHitTestVisible = false
                    };
                    RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.NearestNeighbor);
                    Grid.SetRow(image, row);
                    Grid.SetColumn(image, column);
                    frame.Children.Add(image);
                }
            }
            content.Margin = new Thickness(24, 20, 24, 20);
            Grid.SetRowSpan(content, 3);
            Grid.SetColumnSpan(content, 3);
            frame.Children.Add(content);
            return frame;
        }

        internal void ShowMessage()
        {
            _isModal = true;
            Adorner dim = null;
            AdornerLayer dimLayer = null;
            try
            {
                if (!_aulaTheme)
                {
                    dim = DriverDialog.AttachModalDim(Owner, out dimLayer);
                    _modalDim = dim;
                }
                ShowDialog();
            }
            finally
            {
                DriverDialog.RemoveModalDim(dimLayer, dim);
                _modalDim = null;
                _isModal = false;
            }
        }

        private void Complete(MessageBoxResult result)
        {
            if (_completing || result == MessageBoxResult.None) return;
            _completing = true;
            Result = result;
            if (!IsVisible) return;
            _surface.IsEnabled = false;
            DriverDialog.FadeModalDim(_modalDim, false);
            DriverTheme.ExitDialog(_surface, delegate
            {
                Dispatcher.BeginInvoke(DispatcherPriority.Normal, new Action(delegate
                {
                    if (_closed) return;
                    _allowClose = true;
                    if (_isModal) DialogResult = true;
                    else Close();
                }));
            });
        }

        private void OnClosing(object sender, CancelEventArgs e)
        {
            if (_allowClose) return;
            if (!IsVisible)
            {
                Result = _dismissResult;
                return;
            }
            e.Cancel = true;
            Complete(_dismissResult);
        }

        private static MessageBoxResult[] Choices(MessageBoxButton buttons)
        {
            switch (buttons)
            {
                case MessageBoxButton.OK:
                    return new[] { MessageBoxResult.OK };
                case MessageBoxButton.OKCancel:
                    return new[] { MessageBoxResult.Cancel, MessageBoxResult.OK };
                case MessageBoxButton.YesNo:
                    return new[] { MessageBoxResult.No, MessageBoxResult.Yes };
                case MessageBoxButton.YesNoCancel:
                    return new[] { MessageBoxResult.Cancel, MessageBoxResult.No, MessageBoxResult.Yes };
                default:
                    throw new ArgumentOutOfRangeException("buttons");
            }
        }
    }
}
