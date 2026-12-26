using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using Microsoft.Win32;
using PulseDrive.Core.Devices.Aula;
using PulseDrive.Core.Profiles;
using PulseDrive.Core.Protocols.Aula;

using MessageBox = PulseDrive.App.DriverDialog;

namespace PulseDrive.App
{
    internal sealed class F87ProPerKeyLightingWindow : Window
    {
        private const int LedCount = 126;
        private const double BoardWidth = 618;
        private const double BoardHeight = 237;

        private static readonly Brush TextBrush = AulaF87Theme.Text;
        private static readonly Brush MutedBrush = AulaF87Theme.Muted;
        private static readonly Brush KeylineBrush = AulaF87Theme.InputBorder;
        private static readonly Brush AccentBrush = AulaF87Theme.Accent;
        private static readonly Brush SelectionBrush = DriverTheme.AccentSoft;
        private static readonly Brush WhiteBrush = AulaF87Theme.Surface;

        private readonly F87ProKeyboardLayout _layout;
        private readonly Dictionary<int, F87RgbColor> _colors =
            new Dictionary<int, F87RgbColor>();
        private readonly Dictionary<int, Button> _keyButtons =
            new Dictionary<int, Button>();
        private readonly HashSet<int> _mappedLedIndices = new HashSet<int>();
        private readonly HashSet<int> _selectedKeyNumbers = new HashSet<int>();
        private readonly TextBox _colorText;
        private readonly Border _colorSwatch;
        private readonly TextBlock _selectionStatus;
        private readonly TextBlock _status;
        private readonly Canvas _board;
        private Rectangle _selectionRectangle;
        private Point _dragStart;
        private bool _isDragging;
        private bool _dragExceededClickThreshold;
        private bool _addSelectionAtDrag;
        private bool _draftEdited;
        private IDictionary<int, F87RgbColor> _resultColors;

        internal F87ProPerKeyLightingWindow(F87RgbColor initialColor)
        {
            if (initialColor == null)
            {
                throw new ArgumentNullException("initialColor");
            }

            _layout = F87ProKeyboardLayout.Official;
            IDictionary<int, F87RgbColor> initialColors =
                F87ProPerKeyColorMap.Create(initialColor);
            foreach (KeyValuePair<int, F87RgbColor> item in initialColors)
            {
                _colors.Add(item.Key, item.Value);
            }
            foreach (F87ProKeyboardLayoutKey key in _layout.Keys)
            {
                _mappedLedIndices.Add(key.LedIndex);
            }

            Title = "F87 Pro 逐键灯光";
            Width = 980;
            Height = 620;
            MinWidth = 820;
            MinHeight = 540;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            AulaF87Theme.Apply(this);

            Grid root = new Grid { Margin = new Thickness(22) };
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            Content = root;

            StackPanel heading = new StackPanel { Margin = new Thickness(0, 0, 0, 12) };
            heading.Children.Add(new TextBlock
            {
                Text = "F87 Pro 逐键灯光",
                FontSize = 16,
                FontWeight = FontWeights.SemiBold,
                Foreground = TextBrush
            });
            heading.Children.Add(new TextBlock
            {
                Text = "当前编辑稿 · 126 个 LED 索引",
                FontSize = 12,
                Foreground = MutedBrush,
                Margin = new Thickness(0, 3, 0, 0)
            });
            heading.Children.Add(new TextBlock
            {
                Text = "按住左键移动鼠标可框选多个按键",
                FontSize = 11,
                Foreground = MutedBrush,
                Margin = new Thickness(0, 3, 0, 0)
            });
            Grid.SetRow(heading, 0);
            root.Children.Add(heading);

            _board = new Canvas
            {
                Width = BoardWidth,
                Height = BoardHeight,
                Background = Brushes.Transparent,
                ClipToBounds = true
            };
            foreach (F87ProKeyboardLayoutKey key in _layout.Keys)
            {
                Button button = CreateKeyButton(key);
                Canvas.SetLeft(button, key.Left);
                Canvas.SetTop(button, key.Top);
                _board.Children.Add(button);
                _keyButtons.Add(key.KeyNumber, button);
            }
            _board.PreviewMouseLeftButtonDown += delegate(object sender, MouseButtonEventArgs e)
            {
                BeginSelectionDrag(e);
            };
            _board.PreviewMouseMove += delegate(object sender, MouseEventArgs e)
            {
                UpdateSelectionDrag(e);
            };
            _board.PreviewMouseLeftButtonUp += delegate(object sender, MouseButtonEventArgs e)
            {
                EndSelectionDrag(e);
            };
            _board.LostMouseCapture += delegate
            {
                if (_isDragging)
                {
                    CancelActiveDrag();
                }
            };
            Grid boardHost = new Grid
            {
                Background = Brushes.Transparent
            };
            boardHost.Children.Add(new Viewbox
            {
                Stretch = Stretch.Uniform,
                StretchDirection = StretchDirection.DownOnly,
                Margin = new Thickness(12),
                Child = F87ProKeyboardLayoutWindow.CreateAtkKeyboardFrame(_board)
            });
            Border boardFrame = new Border
            {
                Background = Brushes.Transparent,
                BorderBrush = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Margin = new Thickness(0, 0, 0, 12),
                Child = boardHost
            };
            Grid.SetRow(boardFrame, 1);
            root.Children.Add(boardFrame);

            Grid editor = new Grid
            {
                Margin = new Thickness(0, 0, 0, 8)
            };

            Border editorSurface = new Border
            {
                Background = DriverTheme.Surface,
                BorderBrush = DriverTheme.Line,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(8)
            };

            Grid editorColumns = new Grid();
            AutomationProperties.SetAutomationId(editorColumns, "F87PerKeyEditorColumns");
            editorColumns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.12, GridUnitType.Star) });
            editorColumns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            editorColumns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            StackPanel selectionColumn = new StackPanel
            {
                Margin = new Thickness(8, 4, 14, 4)
            };
            selectionColumn.Children.Add(CreateSectionHeading("选择与色稿"));
            WrapPanel selectionActions = new WrapPanel
            {
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 2, 0, 4)
            };
            Button selectAll = CreateWrappedButton("全选键位", 108);
            selectAll.Margin = new Thickness(0, 0, 8, 8);
            selectAll.Click += delegate
            {
                SetSelection(_layout.Keys);
            };
            selectionActions.Children.Add(selectAll);

            Button clearSelection = CreateWrappedButton("清除选择", 108);
            clearSelection.Margin = new Thickness(0, 0, 8, 8);
            clearSelection.Click += delegate { SetSelection(new List<F87ProKeyboardLayoutKey>()); };
            selectionActions.Children.Add(clearSelection);

            Button openDraft = CreateWrappedButton("打开色稿", 108);
            openDraft.Margin = new Thickness(0, 0, 8, 8);
            openDraft.ToolTip = "载入本机 PulseDrive .pdrgb 颜色稿，仅替换当前编辑内容";
            openDraft.Click += delegate { OpenColorDraft(); };
            selectionActions.Children.Add(openDraft);

            Button saveDraft = CreateWrappedButton("保存色稿", 108);
            saveDraft.Margin = new Thickness(0, 0, 8, 8);
            saveDraft.ToolTip = "保存当前 126 色编辑内容到本机 PulseDrive .pdrgb 文件";
            saveDraft.Click += delegate { SaveColorDraft(); };
            selectionActions.Children.Add(saveDraft);

            selectionColumn.Children.Add(selectionActions);
            _selectionStatus = new TextBlock
            {
                Foreground = TextBrush,
                FontSize = 12,
                Margin = new Thickness(0, 1, 0, 0),
                TextWrapping = TextWrapping.Wrap
            };
            selectionColumn.Children.Add(_selectionStatus);
            Border selectionPanel = new Border
            {
                BorderBrush = DriverTheme.Line,
                BorderThickness = new Thickness(0, 0, 1, 0),
                Child = selectionColumn
            };
            AutomationProperties.SetAutomationId(selectionPanel, "F87PerKeySelectionPanel");
            editorColumns.Children.Add(selectionPanel);

            StackPanel colorColumn = new StackPanel
            {
                Margin = new Thickness(14, 4, 14, 4)
            };
            colorColumn.Children.Add(CreateSectionHeading("编辑颜色"));
            TextBlock colorLabel = new TextBlock
            {
                Text = "RGB 十六进制",
                Foreground = MutedBrush,
                FontSize = 11,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 0, 5)
            };
            colorColumn.Children.Add(colorLabel);

            _colorText = new TextBox
            {
                Text = FormatColor(initialColor),
                Width = 88,
                Height = 26,
                MaxLength = 7,
                Padding = new Thickness(7, 0, 7, 0),
                VerticalContentAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 0, 6),
                ToolTip = "RGB 十六进制颜色，例如 #32A8D6"
            };
            AutomationProperties.SetName(_colorText, "RGB 十六进制颜色");
            _colorText.TextChanged += delegate { UpdateColorSwatch(); };

            _colorSwatch = new Border
            {
                Width = 26,
                Height = 26,
                Margin = new Thickness(8, 0, 0, 6),
                BorderBrush = KeylineBrush,
                BorderThickness = new Thickness(1),
                Background = ColorBrush(initialColor)
            };
            StackPanel colorEntry = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center
            };
            colorEntry.Children.Add(_colorText);
            colorEntry.Children.Add(_colorSwatch);
            colorColumn.Children.Add(colorEntry);

            Button setSelectedColor = CreateWrappedButton("设为选中键");
            setSelectedColor.HorizontalAlignment = HorizontalAlignment.Stretch;
            setSelectedColor.Margin = new Thickness(0, 2, 0, 0);
            setSelectedColor.Click += delegate { ApplyColorToSelectedKeys(); };
            colorColumn.Children.Add(setSelectedColor);
            Border colorPanel = new Border
            {
                BorderBrush = DriverTheme.Line,
                BorderThickness = new Thickness(0, 0, 1, 0),
                Child = colorColumn
            };
            AutomationProperties.SetAutomationId(colorPanel, "F87PerKeyColorPanel");
            Grid.SetColumn(colorPanel, 1);
            editorColumns.Children.Add(colorPanel);

            StackPanel bulkColumn = new StackPanel
            {
                Margin = new Thickness(14, 4, 8, 4)
            };
            bulkColumn.Children.Add(CreateSectionHeading("批量颜色"));
            Button setUnmappedColor = CreateWrappedButton("设为未映射索引底色");
            setUnmappedColor.HorizontalAlignment = HorizontalAlignment.Stretch;
            setUnmappedColor.Margin = new Thickness(0, 2, 0, 6);
            setUnmappedColor.ToolTip = "将当前颜色应用到所有未对应实体键的 LED 索引";
            setUnmappedColor.Click += delegate { ApplyColorToUnmappedIndices(); };
            bulkColumn.Children.Add(setUnmappedColor);

            Button setAllColor = CreateWrappedButton("设为全部 126 索引");
            setAllColor.HorizontalAlignment = HorizontalAlignment.Stretch;
            setAllColor.Margin = new Thickness(0, 0, 0, 0);
            setAllColor.Click += delegate { ApplyColorToAllIndices(); };
            bulkColumn.Children.Add(setAllColor);
            AutomationProperties.SetAutomationId(bulkColumn, "F87PerKeyBulkPanel");
            Grid.SetColumn(bulkColumn, 2);
            editorColumns.Children.Add(bulkColumn);

            editorSurface.Child = editorColumns;
            editor.Children.Add(editorSurface);
            Grid.SetRow(editor, 2);
            root.Children.Add(editor);

            TextBlock warning = new TextBlock
            {
                Text = "设备当前颜色不可读取；LED 映射和无线写入候选均未在目标键盘真机验证。",
                Foreground = DriverTheme.Warning,
                FontSize = 11,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 10)
            };
            Grid.SetRow(warning, 3);
            root.Children.Add(warning);

            Grid footer = new Grid();
            footer.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            footer.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            _status = new TextBlock
            {
                Text = "编辑稿尚未应用到设备；点击“应用颜色”只返回颜色表。",
                Foreground = MutedBrush,
                FontSize = 11,
                VerticalAlignment = VerticalAlignment.Center,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 16, 0)
            };
            footer.Children.Add(_status);
            StackPanel footerActions = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right
            };
            Button cancel = CreateButton("取消");
            cancel.IsCancel = true;
            footerActions.Children.Add(cancel);
            Button accept = CreateButton("应用颜色");
            accept.Margin = new Thickness(8, 0, 0, 0);
            accept.IsDefault = true;
            accept.Click += delegate { AcceptColors(); };
            footerActions.Children.Add(accept);
            Grid.SetColumn(footerActions, 1);
            footer.Children.Add(footerActions);
            Grid.SetRow(footer, 4);
            root.Children.Add(footer);

            Closed += delegate { CancelActiveDrag(); };
            UpdateSelection();
        }

        internal IDictionary<int, F87RgbColor> Colors
        {
            get
            {
                if (_resultColors == null)
                {
                    return null;
                }
                return new Dictionary<int, F87RgbColor>(_resultColors);
            }
        }

        internal void LoadDeviceColors(byte[] data)
        {
            if (data == null || data.Length != F87ProOfficialPerKeyColorCodec.PayloadLength)
                throw new ArgumentException("A complete device color block is required.", "data");
            for (int index = 0; index < LedCount; index++)
                _colors[index] = new F87RgbColor(data[index], data[126 + index], data[252 + index]);
            _draftEdited = false;
            UpdateKeyColors();
        }

        private Button CreateKeyButton(F87ProKeyboardLayoutKey key)
        {
            Button button = new Button
            {
                Width = key.Width,
                Height = key.Height,
                MinHeight = 0,
                Padding = new Thickness(2),
                BorderThickness = new Thickness(0.5),
                BorderBrush = KeylineBrush,
                Background = KeyColorBrush(_colors[key.LedIndex]),
                Foreground = ContrastBrush(_colors[key.LedIndex]),
                ToolTip = String.Format(
                    CultureInfo.CurrentCulture,
                    "K{0} · {1} · LED {2}",
                    key.KeyNumber,
                    key.Label,
                    key.LedIndex),
                Tag = key.KeyNumber,
                Focusable = true,
                HorizontalContentAlignment = HorizontalAlignment.Center,
                VerticalContentAlignment = VerticalAlignment.Center,
                Template = F87ProKeyboardLayoutWindow.CreateAtkKeyTemplate()
            };
            AutomationProperties.SetName(
                button,
                String.Format(
                    CultureInfo.CurrentCulture,
                    "K{0} {1}, LED {2}",
                    key.KeyNumber,
                    key.Label,
                    key.LedIndex));
            button.Content = new Viewbox
            {
                Width = key.Width - 5,
                Height = key.Height - 5,
                Stretch = Stretch.Uniform,
                StretchDirection = StretchDirection.DownOnly,
                IsHitTestVisible = false,
                Child = new TextBlock
                {
                    Text = F87ProKeyboardLayoutWindow.KeyboardKeyCaption(key.Label),
                    FontSize = 9,
                    TextAlignment = TextAlignment.Center,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                    IsHitTestVisible = false
                }
            };
            return button;
        }

        private static Button CreateButton(string text)
        {
            Button button = new Button
            {
                Content = text,
                Padding = new Thickness(12, 3, 12, 3),
                MinHeight = 26,
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                Cursor = Cursors.Hand
            };
            AutomationProperties.SetName(button, text);
            return button;
        }

        private static Button CreateWrappedButton(string text)
        {
            return CreateWrappedButton(text, Double.NaN);
        }

        private static Button CreateWrappedButton(string text, double width)
        {
            Button button = CreateButton(text);
            button.Content = new TextBlock
            {
                Text = text,
                TextAlignment = TextAlignment.Center,
                TextWrapping = TextWrapping.Wrap,
                VerticalAlignment = VerticalAlignment.Center
            };
            button.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            button.Padding = new Thickness(8, 5, 8, 5);
            button.MinHeight = 32;
            if (!Double.IsNaN(width))
            {
                button.Width = width;
            }
            return button;
        }

        private static TextBlock CreateSectionHeading(string text)
        {
            return new TextBlock
            {
                Text = text,
                Foreground = TextBrush,
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 4)
            };
        }

        private void BeginSelectionDrag(MouseButtonEventArgs e)
        {
            if (_isDragging)
            {
                CancelActiveDrag();
            }

            _dragStart = e.GetPosition(_board);
            _dragExceededClickThreshold = false;
            _addSelectionAtDrag = (Keyboard.Modifiers & ModifierKeys.Control) != 0;
            _isDragging = true;
            _selectionRectangle = new Rectangle
            {
                Fill = SelectionBrush,
                Stroke = AccentBrush,
                StrokeThickness = 1.25,
                IsHitTestVisible = false,
                Visibility = Visibility.Collapsed
            };
            _board.Children.Add(_selectionRectangle);
            if (!_board.CaptureMouse())
            {
                CancelActiveDrag();
                return;
            }

            e.Handled = true;
        }

        private void UpdateSelectionDrag(MouseEventArgs e)
        {
            if (!_isDragging || e.LeftButton != MouseButtonState.Pressed)
            {
                return;
            }

            Point current = e.GetPosition(_board);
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

        private void EndSelectionDrag(MouseButtonEventArgs e)
        {
            if (!_isDragging)
            {
                return;
            }

            Point end = e.GetPosition(_board);
            bool isBoxSelection = _dragExceededClickThreshold;
            bool addSelection = _addSelectionAtDrag;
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
                if (addSelection)
                {
                    foreach (F87ProKeyboardLayoutKey key in selected)
                    {
                        _selectedKeyNumbers.Add(key.KeyNumber);
                    }
                    UpdateSelection();
                }
                else
                {
                    SetSelection(selected);
                }
            }
            else
            {
                F87ProKeyboardLayoutKey clicked = FindKeyAt(end);
                if (clicked == null)
                {
                    if (!addSelection)
                    {
                        SetSelection(new List<F87ProKeyboardLayoutKey>());
                    }
                }
                else if (addSelection)
                {
                    if (!_selectedKeyNumbers.Add(clicked.KeyNumber))
                    {
                        _selectedKeyNumbers.Remove(clicked.KeyNumber);
                    }
                    UpdateSelection();
                }
                else
                {
                    SetSingleSelection(clicked.KeyNumber);
                    Button button;
                    if (_keyButtons.TryGetValue(clicked.KeyNumber, out button))
                    {
                        button.Focus();
                    }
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
            bool hadCapture = _board.IsMouseCaptured;
            _isDragging = false;
            if (_selectionRectangle != null)
            {
                _board.Children.Remove(_selectionRectangle);
            }
            _selectionRectangle = null;
            if (hadCapture)
            {
                _board.ReleaseMouseCapture();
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

        private void SetSelection(IEnumerable<F87ProKeyboardLayoutKey> keys)
        {
            _selectedKeyNumbers.Clear();
            foreach (F87ProKeyboardLayoutKey key in keys)
            {
                _selectedKeyNumbers.Add(key.KeyNumber);
            }
            UpdateSelection();
        }

        private void ApplyColorToSelectedKeys()
        {
            F87RgbColor color;
            if (!TryReadColor(out color))
            {
                SetStatus("颜色格式无效，请使用 #RRGGBB。", true);
                return;
            }
            if (_selectedKeyNumbers.Count == 0)
            {
                SetStatus("请先选择一个或多个按键。", true);
                return;
            }

            F87ProPerKeyColorMap.AssignKeys(
                _colors,
                _layout,
                _selectedKeyNumbers,
                color);
            _draftEdited = true;
            UpdateKeyColors();
            SetStatus("已更新所选实体键对应的候选 LED 索引。", false);
        }

        private void ApplyColorToUnmappedIndices()
        {
            F87RgbColor color;
            if (!TryReadColor(out color))
            {
                SetStatus("颜色格式无效，请使用 #RRGGBB。", true);
                return;
            }

            for (int index = 0; index < LedCount; index++)
            {
                if (!_mappedLedIndices.Contains(index))
                {
                    _colors[index] = color;
                }
            }
            _draftEdited = true;
            SetStatus("已更新全部未映射实体键的 LED 索引底色。", false);
        }

        private void ApplyColorToAllIndices()
        {
            F87RgbColor color;
            if (!TryReadColor(out color))
            {
                SetStatus("颜色格式无效，请使用 #RRGGBB。", true);
                return;
            }

            for (int index = 0; index < LedCount; index++)
            {
                _colors[index] = color;
            }
            _draftEdited = true;
            UpdateKeyColors();
            SetStatus("已将完整 126 个 LED 索引设为同一颜色。", false);
        }

        private void OpenColorDraft()
        {
            OpenFileDialog dialog = new OpenFileDialog
            {
                Title = "打开 PulseDrive 本机逐键颜色稿",
                Filter = "PulseDrive 逐键颜色稿 (*.pdrgb)|*.pdrgb",
                CheckFileExists = true,
                Multiselect = false
            };
            if (dialog.ShowDialog(this) != true)
            {
                return;
            }

            if (_draftEdited &&
                MessageBox.Show(
                    this,
                    "加载颜色稿会替换当前尚未保存的内存编辑内容；不会操作设备。继续？",
                    "替换当前颜色稿",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Warning) != MessageBoxResult.Yes)
            {
                return;
            }

            try
            {
                IDictionary<int, F87RgbColor> loaded =
                    F87PerKeyColorDraftCodec.ReadFile(dialog.FileName).CopyColors();
                _colors.Clear();
                foreach (KeyValuePair<int, F87RgbColor> item in loaded)
                {
                    _colors.Add(item.Key, item.Value);
                }
                _draftEdited = false;
                UpdateKeyColors();
                SetStatus(
                    "本机颜色稿已载入当前编辑器；尚未应用到设备。",
                    false);
            }
            catch (Exception error)
            {
                SetStatus("颜色稿载入失败 · " + error.Message, true);
            }
        }

        private void SaveColorDraft()
        {
            SaveFileDialog dialog = new SaveFileDialog
            {
                Title = "保存 PulseDrive 本机逐键颜色稿",
                Filter = "PulseDrive 逐键颜色稿 (*.pdrgb)|*.pdrgb",
                DefaultExt = F87PerKeyColorDraftCodec.FileExtension,
                AddExtension = true,
                FileName = "F87 Pro 逐键颜色.pdrgb",
                OverwritePrompt = true
            };
            if (dialog.ShowDialog(this) != true)
            {
                return;
            }

            try
            {
                F87PerKeyColorDraftCodec.WriteFile(
                    dialog.FileName,
                    new F87PerKeyColorDraft(_colors));
                _draftEdited = false;
                SetStatus(
                    "颜色稿已保存到本机；没有写入设备。",
                    false);
            }
            catch (Exception error)
            {
                SetStatus("颜色稿保存失败 · " + error.Message, true);
            }
        }

        private void UpdateKeyColors()
        {
            foreach (F87ProKeyboardLayoutKey key in _layout.Keys)
            {
                Button button = _keyButtons[key.KeyNumber];
                F87RgbColor color = _colors[key.LedIndex];
                button.Background = KeyColorBrush(color);
                button.Foreground = ContrastBrush(color);
                button.ToolTip = String.Format(
                    CultureInfo.CurrentCulture,
                    "K{0} · {1} · LED {2} · {3}",
                    key.KeyNumber,
                    key.Label,
                    key.LedIndex,
                    FormatColor(color));
            }
            UpdateSelection();
        }

        private void UpdateSelection()
        {
            foreach (F87ProKeyboardLayoutKey key in _layout.Keys)
            {
                Button button = _keyButtons[key.KeyNumber];
                bool selected = _selectedKeyNumbers.Contains(key.KeyNumber);
                button.BorderBrush = selected ? AccentBrush : KeylineBrush;
                button.BorderThickness = selected
                    ? new Thickness(1)
                    : new Thickness(0.5);
            }

            List<F87ProKeyboardLayoutKey> selectedKeys = _layout.Keys
                .Where(key => _selectedKeyNumbers.Contains(key.KeyNumber))
                .ToList();
            if (selectedKeys.Count == 0)
            {
                _selectionStatus.Text = "未选择按键";
                AutomationProperties.SetName(_selectionStatus, "未选择按键");
                return;
            }

            string ledIndices = String.Join(
                ", ",
                selectedKeys.Select(key => key.LedIndex.ToString(CultureInfo.InvariantCulture)).ToArray());
            _selectionStatus.Text = String.Format(
                CultureInfo.CurrentCulture,
                "已选 {0} 键 · LED 索引 {1}",
                selectedKeys.Count,
                ledIndices.Length <= 88 ? ledIndices : ledIndices.Substring(0, 85) + "...");
            AutomationProperties.SetName(
                _selectionStatus,
                String.Format(
                    CultureInfo.CurrentCulture,
                    "已选择 {0} 个按键；LED 索引 {1}",
                    selectedKeys.Count,
                    ledIndices));
        }

        private void UpdateColorSwatch()
        {
            F87RgbColor color;
            _colorSwatch.Background = TryReadColor(out color)
                ? ColorBrush(color)
                : WhiteBrush;
        }

        private bool TryReadColor(out F87RgbColor color)
        {
            color = null;
            string value = _colorText.Text;
            if (value == null || value.Length != 7 || value[0] != '#')
            {
                return false;
            }

            byte red;
            byte green;
            byte blue;
            if (!Byte.TryParse(value.Substring(1, 2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out red) ||
                !Byte.TryParse(value.Substring(3, 2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out green) ||
                !Byte.TryParse(value.Substring(5, 2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out blue))
            {
                return false;
            }

            color = new F87RgbColor(red, green, blue);
            return true;
        }

        private void AcceptColors()
        {
            if (_colors.Count != LedCount)
            {
                SetStatus("颜色矩阵不完整，无法返回。", true);
                return;
            }

            for (int index = 0; index < LedCount; index++)
            {
                if (!_colors.ContainsKey(index))
                {
                    SetStatus("颜色矩阵不完整，无法返回。", true);
                    return;
                }
            }

            _resultColors = new Dictionary<int, F87RgbColor>(_colors);
            DialogResult = true;
        }

        private void SetStatus(string message, bool isError)
        {
            _status.Text = message;
            _status.Foreground = isError ? DriverTheme.Danger : MutedBrush;
        }

        private static string FormatColor(F87RgbColor color)
        {
            return String.Format(
                CultureInfo.InvariantCulture,
                "#{0:X2}{1:X2}{2:X2}",
                color.Red,
                color.Green,
                color.Blue);
        }

        private static Brush ColorBrush(F87RgbColor color)
        {
            return new SolidColorBrush(Color.FromRgb(color.Red, color.Green, color.Blue));
        }

        private static Brush KeyColorBrush(F87RgbColor color)
        {
            return ColorBrush(color);
        }

        private static Brush ContrastBrush(F87RgbColor color)
        {
            int luminance = 299 * color.Red + 587 * color.Green + 114 * color.Blue;
            return luminance >= 128000 ? Brushes.Black : Brushes.White;
        }

        private static Brush Brush(string value)
        {
            return new SolidColorBrush((Color)ColorConverter.ConvertFromString(value));
        }
    }
}
