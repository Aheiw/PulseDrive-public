using System;
using System.Collections.Generic;
using System.Text;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using PulseDrive.Core.Devices.Aula;

namespace PulseDrive.App
{
    internal sealed class F87ProKeyboardLayoutWindow : Window
    {
        private static readonly Brush TextBrush = Brush("#1E2924");
        private static readonly Brush MutedBrush = Brush("#66736C");
        private static readonly Brush KeyBrush = Brush("#FFFFFF");
        private static readonly Brush KeySelectedBrush = Brush("#E1F1E9");
        private static readonly Brush KeyBorderBrush = Brush("#CBD7D0");
        private static readonly Brush SelectedBorderBrush = Brush("#16845B");
        private static readonly Brush SelectionOverlayBrush = Brush("#3816845B");
        private static readonly Brush BoardBrush = Brush("#F3F6F4");

        private readonly F87ProKeyboardLayout _layout;
        private readonly Dictionary<int, Button> _keyButtons = new Dictionary<int, Button>();
        private readonly Dictionary<int, Button> _fn1Buttons = new Dictionary<int, Button>();
        private readonly HashSet<int> _selectedKeyNumbers =
            new HashSet<int>();
        private readonly TextBlock _selectionDetails;
        private readonly Button _confirmSelectionButton;
        private Canvas _dragBoard;
        private Rectangle _selectionRectangle;
        private Point _dragStart;
        private bool _isDragging;
        private bool _dragExceededClickThreshold;

        public F87ProKeyboardLayoutWindow()
            : this(false, null)
        {
        }

        internal F87ProKeyboardLayoutWindow(bool selectionOnly)
            : this(selectionOnly, null)
        {
        }

        internal F87ProKeyboardLayoutWindow(
            bool selectionOnly,
            IEnumerable<int> initialSelection)
        {
            _layout = F87ProKeyboardLayout.Official;
            if (initialSelection != null)
            {
                foreach (int keyNumber in initialSelection)
                {
                    if (keyNumber >= 1 &&
                        keyNumber <= F87ProKeyboardLayout.OfficialKeyCount)
                    {
                        _selectedKeyNumbers.Add(keyNumber);
                    }
                }
            }
            else if (!selectionOnly)
            {
                _selectedKeyNumbers.Add(1);
            }

            Title = selectionOnly ? "选择 F87 Pro 实体键" : "F87 Pro 键位布局";
            Width = 980;
            Height = 520;
            MinWidth = 820;
            MinHeight = 440;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            Background = Brush("#F3F6F4");
            Foreground = TextBrush;
            FontFamily = new FontFamily("Segoe UI");

            Grid root = new Grid { Margin = new Thickness(24) };
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            Content = root;

            Grid heading = new Grid { Margin = new Thickness(0, 0, 0, 14) };
            heading.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            heading.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            TextBlock title = new TextBlock
            {
                Text = selectionOnly
                    ? "选择要批量编辑的实体键"
                    : "F87 Pro 键位布局",
                FontSize = 20,
                FontWeight = FontWeights.SemiBold,
                Foreground = TextBrush,
                VerticalAlignment = VerticalAlignment.Center
            };
            heading.Children.Add(title);

            TextBlock provenance = new TextBlock
            {
                Text = "AULA KB.ini · Fw 24 · 离线只读",
                FontSize = 12,
                Foreground = MutedBrush,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(18, 0, 0, 0)
            };
            Grid.SetColumn(provenance, 1);
            heading.Children.Add(provenance);
            Grid.SetRow(heading, 0);
            root.Children.Add(heading);

            TabControl layers = new TabControl
            {
                Background = Brushes.White,
                BorderBrush = KeyBorderBrush,
                Margin = new Thickness(0, 0, 0, 12)
            };
            layers.Items.Add(CreateLayerTab("KEY 默认层", false));
            layers.Items.Add(CreateLayerTab("FN1 层", true));
            layers.Items.Add(CreateUnavailableLayerTab(
                "FN2 层",
                "官方简体界面包含 FN2 入口，但 F87PRO 的官方 KB.ini 没有 FN2 映射数据。当前只展示证据边界，不猜测按键含义，也不向设备写入。"));
            layers.Items.Add(CreateUnavailableLayerTab(
                "Tap 层",
                "官方简体界面包含 Tap 入口，但 F87PRO 的官方 KB.ini 没有 Tap 映射数据。当前只展示证据边界，不猜测按键含义，也不向设备写入。"));
            Grid.SetRow(layers, 1);
            root.Children.Add(layers);

            _selectionDetails = new TextBlock
            {
                FontSize = 12,
                Foreground = TextBrush,
                TextWrapping = TextWrapping.Wrap,
                MinHeight = 34,
                VerticalAlignment = VerticalAlignment.Center
            };
            ScrollViewer detailsViewport = new ScrollViewer
            {
                Content = _selectionDetails,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                MaxHeight = 96,
                Margin = new Thickness(0, 0, 0, 8)
            };
            Grid.SetRow(detailsViewport, 2);
            root.Children.Add(detailsViewport);

            Grid footer = new Grid();
            footer.ColumnDefinitions.Add(
                new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            footer.ColumnDefinitions.Add(
                new ColumnDefinition { Width = GridLength.Auto });
            TextBlock footerText = new TextBlock
            {
                Text = selectionOnly
                    ? "多选只决定本机草稿编辑范围；不代表设备当前配置，也不会写入键盘。"
                    : "静态默认布局，不代表设备当前设置；FN1 未列出项的行为未确认。",
                FontSize = 11,
                Foreground = MutedBrush,
                TextWrapping = TextWrapping.Wrap
            };
            footer.Children.Add(footerText);
            _confirmSelectionButton = selectionOnly
                ? new Button
                {
                    Content = "使用所选按键",
                    IsDefault = true,
                    MinWidth = 130,
                    MinHeight = 34,
                    Margin = new Thickness(12, 0, 0, 0),
                    Padding = new Thickness(10, 6, 10, 6),
                    Background = SelectedBorderBrush,
                    Foreground = Brushes.White
                }
                : null;
            if (_confirmSelectionButton != null)
            {
                _confirmSelectionButton.Click += delegate
                {
                    if (_selectedKeyNumbers.Count > 0)
                    {
                        DialogResult = true;
                    }
                };
                Grid.SetColumn(_confirmSelectionButton, 1);
                footer.Children.Add(_confirmSelectionButton);
            }
            Grid.SetRow(footer, 3);
            root.Children.Add(footer);

            layers.SelectionChanged += delegate { CancelActiveDrag(); };
            Closed += delegate { CancelActiveDrag(); };
            UpdateSelection();
        }

        internal IList<int> SelectedKeyNumbers
        {
            get
            {
                List<int> selected = new List<int>(_selectedKeyNumbers);
                selected.Sort();
                return selected.AsReadOnly();
            }
        }

        private TabItem CreateLayerTab(string header, bool fn1)
        {
            Canvas board = new Canvas
            {
                Width = 620,
                Height = 236,
                Background = BoardBrush,
                ClipToBounds = true
            };
            Grid boardHost = new Grid { Margin = new Thickness(12) };
            boardHost.Children.Add(new Viewbox
            {
                Stretch = Stretch.Uniform,
                StretchDirection = StretchDirection.Both,
                Child = board
            });

            foreach (F87ProKeyboardLayoutKey key in _layout.Keys)
            {
                Button button = CreateKeyButton(key, fn1);
                Canvas.SetLeft(button, key.Left);
                Canvas.SetTop(button, key.Top);
                board.Children.Add(button);
                (fn1 ? _fn1Buttons : _keyButtons).Add(key.KeyNumber, button);
            }

            board.PreviewMouseLeftButtonDown += delegate(object sender, MouseButtonEventArgs e)
            {
                BeginSelectionDrag(board, e);
            };
            board.PreviewMouseMove += delegate(object sender, MouseEventArgs e)
            {
                UpdateSelectionDrag(board, e);
            };
            board.PreviewMouseLeftButtonUp += delegate(object sender, MouseButtonEventArgs e)
            {
                EndSelectionDrag(board, e);
            };
            board.LostMouseCapture += delegate
            {
                if (_isDragging && _dragBoard == board)
                {
                    CancelActiveDrag();
                }
            };

            return new TabItem
            {
                Header = header,
                Content = boardHost,
                Background = Brushes.White,
                Padding = new Thickness(14, 7, 14, 7)
            };
        }

        private TabItem CreateUnavailableLayerTab(string header, string explanation)
        {
            Border panel = new Border
            {
                Background = Brushes.White,
                BorderBrush = KeyBorderBrush,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(4),
                Padding = new Thickness(24),
                Margin = new Thickness(12)
            };

            StackPanel content = new StackPanel
            {
                VerticalAlignment = VerticalAlignment.Center
            };
            content.Children.Add(new TextBlock
            {
                Text = header + " · 只读证据",
                FontSize = 16,
                FontWeight = FontWeights.SemiBold,
                Foreground = TextBrush,
                Margin = new Thickness(0, 0, 0, 10)
            });
            content.Children.Add(new TextBlock
            {
                Text = explanation,
                FontSize = 13,
                Foreground = TextBrush,
                TextWrapping = TextWrapping.Wrap,
                MaxWidth = 680
            });
            content.Children.Add(new TextBlock
            {
                Text = "证据来源：AULA 官方 Text\\sc\\text.xml 与 Dev\\kb\\F87PRO\\KB.ini；未发现可安全复刻的层数据。",
                FontSize = 11,
                Foreground = MutedBrush,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 14, 0, 0),
                MaxWidth = 680
            });
            panel.Child = content;

            return new TabItem
            {
                Header = header,
                Content = panel,
                Background = Brushes.White,
                Padding = new Thickness(14, 7, 14, 7)
            };
        }

        private Button CreateKeyButton(F87ProKeyboardLayoutKey key, bool fn1)
        {
            Button button = new Button
            {
                Width = key.Width,
                Height = key.Height,
                Padding = new Thickness(1),
                BorderThickness = new Thickness(1),
                BorderBrush = KeyBorderBrush,
                Background = KeyBrush,
                Foreground = TextBrush,
                ToolTip = CreateKeyDetails(key),
                Tag = key.KeyNumber,
                Focusable = true,
                HorizontalContentAlignment = HorizontalAlignment.Center,
                VerticalContentAlignment = VerticalAlignment.Center
            };
            AutomationProperties.SetName(
                button,
                String.Format(
                    "K{0} {1}; KEY {2}; FN1 {3}",
                    key.KeyNumber,
                    key.Label,
                    key.OfficialCode,
                    key.HasFn1Mapping ? key.Fn1RawValue : "未列出；行为未确认"));

            StackPanel contents = new StackPanel
            {
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                IsHitTestVisible = false
            };
            contents.Children.Add(new TextBlock
            {
                Text = key.Label,
                FontSize = key.Width < 34 ? 7 : 8,
                FontWeight = FontWeights.SemiBold,
                TextAlignment = TextAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            });
            if (fn1)
            {
                contents.Children.Add(new TextBlock
                {
                    Text = key.HasFn1Mapping ? "FN1" : "—",
                    FontSize = 6,
                    Foreground = key.HasFn1Mapping ? SelectedBorderBrush : MutedBrush,
                    TextAlignment = TextAlignment.Center,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                });
            }

            button.Content = contents;
            button.Click += delegate
            {
                SetSingleSelection(key.KeyNumber);
            };
            return button;
        }

        private string CreateKeyDetails(F87ProKeyboardLayoutKey key)
        {
            return String.Format(
                "K{0} · {1}\nKEY 原始码: {2}\nFN1 原始值: {3}\nLED index: {4}",
                key.KeyNumber,
                key.Label,
                key.OfficialCode,
                key.HasFn1Mapping ? key.Fn1RawValue : "未列出；行为未确认",
                key.LedIndex);
        }

        private void UpdateSelection()
        {
            List<F87ProKeyboardLayoutKey> selected =
                new List<F87ProKeyboardLayoutKey>();
            foreach (F87ProKeyboardLayoutKey key in _layout.Keys)
            {
                if (_selectedKeyNumbers.Contains(key.KeyNumber))
                {
                    selected.Add(key);
                }
            }

            if (selected.Count == 0)
            {
                _selectionDetails.Text = "未选择按键";
            }
            else if (selected.Count == 1)
            {
                _selectionDetails.Text = CreateKeyDetails(selected[0]);
            }
            else
            {
                StringBuilder details = new StringBuilder();
                details.AppendFormat("已选择 {0} 个按键（按 K 编号）", selected.Count);
                foreach (F87ProKeyboardLayoutKey key in selected)
                {
                    details.AppendLine();
                    details.Append(CreateKeyDetails(key).Replace("\n", " · "));
                }

                _selectionDetails.Text = details.ToString();
            }

            UpdateButtonSelection(_keyButtons);
            UpdateButtonSelection(_fn1Buttons);
            if (_confirmSelectionButton != null)
            {
                _confirmSelectionButton.Content = String.Format(
                    "使用所选按键 ({0})",
                    selected.Count);
                _confirmSelectionButton.IsEnabled = selected.Count > 0;
            }
        }

        private void UpdateButtonSelection(IDictionary<int, Button> buttons)
        {
            foreach (KeyValuePair<int, Button> entry in buttons)
            {
                bool selected = _selectedKeyNumbers.Contains(entry.Key);
                entry.Value.Background = selected ? KeySelectedBrush : KeyBrush;
                entry.Value.BorderBrush = selected ? SelectedBorderBrush : KeyBorderBrush;
                entry.Value.BorderThickness = selected
                    ? new Thickness(2)
                    : new Thickness(1);
            }
        }

        private void BeginSelectionDrag(Canvas board, MouseButtonEventArgs e)
        {
            if (_isDragging)
            {
                CancelActiveDrag();
            }

            _dragBoard = board;
            _dragStart = e.GetPosition(board);
            _dragExceededClickThreshold = false;
            _isDragging = true;
            _selectionRectangle = new Rectangle
            {
                Fill = SelectionOverlayBrush,
                Stroke = SelectedBorderBrush,
                StrokeThickness = 1.25,
                IsHitTestVisible = false,
                Visibility = Visibility.Collapsed
            };
            board.Children.Add(_selectionRectangle);

            if (!board.CaptureMouse())
            {
                CancelActiveDrag();
                return;
            }

            e.Handled = true;
        }

        private void UpdateSelectionDrag(Canvas board, MouseEventArgs e)
        {
            if (!_isDragging || _dragBoard != board || e.LeftButton != MouseButtonState.Pressed)
            {
                return;
            }

            Point current = e.GetPosition(board);
            double deltaX = current.X - _dragStart.X;
            double deltaY = current.Y - _dragStart.Y;
            if (!_dragExceededClickThreshold &&
                Math.Max(Math.Abs(deltaX), Math.Abs(deltaY)) > 4)
            {
                _dragExceededClickThreshold = true;
            }

            if (_dragExceededClickThreshold)
            {
                UpdateSelectionRectangle(current);
            }

            e.Handled = true;
        }

        private void EndSelectionDrag(Canvas board, MouseButtonEventArgs e)
        {
            if (!_isDragging || _dragBoard != board)
            {
                return;
            }

            Point end = e.GetPosition(board);
            bool isBoxSelection = _dragExceededClickThreshold;
            CancelActiveDrag();

            if (isBoxSelection)
            {
                IList<F87ProKeyboardLayoutKey> selected =
                    F87ProKeyboardLayoutSelection.SelectIntersecting(
                        _layout,
                        _dragStart.X,
                        _dragStart.Y,
                        end.X,
                        end.Y);
                SetSelection(selected);
            }
            else
            {
                F87ProKeyboardLayoutKey clicked = FindKeyAt(end);
                if (clicked == null)
                {
                    SetSelection(new List<F87ProKeyboardLayoutKey>());
                }
                else
                {
                    SetSingleSelection(clicked.KeyNumber);
                    FocusSelectedButton(clicked.KeyNumber);
                }
            }

            e.Handled = true;
        }

        private void UpdateSelectionRectangle(Point current)
        {
            _selectionRectangle.Visibility = Visibility.Visible;
            Canvas.SetLeft(_selectionRectangle, Math.Min(_dragStart.X, current.X));
            Canvas.SetTop(_selectionRectangle, Math.Min(_dragStart.Y, current.Y));
            _selectionRectangle.Width = Math.Abs(current.X - _dragStart.X);
            _selectionRectangle.Height = Math.Abs(current.Y - _dragStart.Y);
        }

        private void CancelActiveDrag()
        {
            Canvas board = _dragBoard;
            _isDragging = false;
            _dragBoard = null;

            if (board != null && _selectionRectangle != null)
            {
                board.Children.Remove(_selectionRectangle);
            }

            _selectionRectangle = null;
            if (board != null && board.IsMouseCaptured)
            {
                board.ReleaseMouseCapture();
            }
        }

        private F87ProKeyboardLayoutKey FindKeyAt(Point point)
        {
            foreach (F87ProKeyboardLayoutKey key in _layout.Keys)
            {
                if (point.X >= key.Left &&
                    point.X < key.Right &&
                    point.Y >= key.Top &&
                    point.Y < key.Bottom)
                {
                    return key;
                }
            }

            return null;
        }

        private void SetSingleSelection(int keyNumber)
        {
            _selectedKeyNumbers.Clear();
            _selectedKeyNumbers.Add(keyNumber);
            UpdateSelection();
        }

        private void FocusSelectedButton(int keyNumber)
        {
            Button button;
            if (_keyButtons.TryGetValue(keyNumber, out button) && button.IsVisible)
            {
                button.Focus();
                return;
            }

            if (_fn1Buttons.TryGetValue(keyNumber, out button) && button.IsVisible)
            {
                button.Focus();
            }
        }

        private void SetSelection(IEnumerable<F87ProKeyboardLayoutKey> keys)
        {
            _selectedKeyNumbers.Clear();
            foreach (F87ProKeyboardLayoutKey key in keys)
            {
                _selectedKeyNumbers.Add(key.KeyNumber);
            }

            UpdateSelection();
        }

        private static Brush Brush(string value)
        {
            return new SolidColorBrush((Color)ColorConverter.ConvertFromString(value));
        }
    }
}
