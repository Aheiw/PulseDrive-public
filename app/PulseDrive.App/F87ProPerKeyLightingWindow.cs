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

namespace PulseDrive.App
{
    internal sealed class F87ProPerKeyLightingWindow : Window
    {
        private const int LedCount = 126;
        private const double BoardWidth = 620;
        private const double BoardHeight = 236;

        private static readonly Brush TextBrush = Brush("#1E2924");
        private static readonly Brush MutedBrush = Brush("#66736C");
        private static readonly Brush KeylineBrush = Brush("#CBD7D0");
        private static readonly Brush AccentBrush = Brush("#16845B");
        private static readonly Brush BoardBrush = Brush("#F3F6F4");
        private static readonly Brush SelectionBrush = Brush("#3816845B");
        private static readonly Brush WhiteBrush = Brushes.White;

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
            Background = Brush("#F3F6F4");
            Foreground = TextBrush;
            FontFamily = new FontFamily("Segoe UI");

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
                FontSize = 20,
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
            Grid.SetRow(heading, 0);
            root.Children.Add(heading);

            _board = new Canvas
            {
                Width = BoardWidth,
                Height = BoardHeight,
                Background = WhiteBrush,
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
                Background = WhiteBrush
            };
            boardHost.Children.Add(new Viewbox
            {
                Stretch = Stretch.Uniform,
                StretchDirection = StretchDirection.Both,
                Margin = new Thickness(12),
                Child = _board
            });
            Border boardFrame = new Border
            {
                Background = WhiteBrush,
                BorderBrush = KeylineBrush,
                BorderThickness = new Thickness(1),
                Margin = new Thickness(0, 0, 0, 12),
                Child = boardHost
            };
            Grid.SetRow(boardFrame, 1);
            root.Children.Add(boardFrame);

            StackPanel editor = new StackPanel
            {
                Margin = new Thickness(0, 0, 0, 8)
            };
            WrapPanel selectionActions = new WrapPanel
            {
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 0, 8)
            };
            Button selectAll = CreateButton("全选键位", WhiteBrush, AccentBrush);
            selectAll.BorderBrush = KeylineBrush;
            selectAll.BorderThickness = new Thickness(1);
            selectAll.Click += delegate
            {
                SetSelection(_layout.Keys);
            };
            selectionActions.Children.Add(selectAll);

            Button clearSelection = CreateButton("清除选择", WhiteBrush, AccentBrush);
            clearSelection.Margin = new Thickness(8, 0, 0, 0);
            clearSelection.BorderBrush = KeylineBrush;
            clearSelection.BorderThickness = new Thickness(1);
            clearSelection.Click += delegate { SetSelection(new List<F87ProKeyboardLayoutKey>()); };
            selectionActions.Children.Add(clearSelection);

            Button openDraft = CreateButton("打开色稿", WhiteBrush, AccentBrush);
            openDraft.Margin = new Thickness(8, 0, 0, 0);
            openDraft.BorderBrush = KeylineBrush;
            openDraft.BorderThickness = new Thickness(1);
            openDraft.ToolTip = "载入本机 PulseDrive .pdrgb 颜色稿，仅替换当前编辑内容";
            openDraft.Click += delegate { OpenColorDraft(); };
            selectionActions.Children.Add(openDraft);

            Button saveDraft = CreateButton("保存色稿", WhiteBrush, AccentBrush);
            saveDraft.Margin = new Thickness(8, 0, 0, 0);
            saveDraft.BorderBrush = KeylineBrush;
            saveDraft.BorderThickness = new Thickness(1);
            saveDraft.ToolTip = "保存当前 126 色编辑内容到本机 PulseDrive .pdrgb 文件";
            saveDraft.Click += delegate { SaveColorDraft(); };
            selectionActions.Children.Add(saveDraft);

            editor.Children.Add(selectionActions);

            WrapPanel colorActions = new WrapPanel
            {
                VerticalAlignment = VerticalAlignment.Center
            };
            TextBlock colorLabel = new TextBlock
            {
                Text = "编辑颜色",
                Foreground = MutedBrush,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 8, 0)
            };
            colorActions.Children.Add(colorLabel);

            _colorText = new TextBox
            {
                Text = FormatColor(initialColor),
                Width = 88,
                Height = 34,
                MaxLength = 7,
                Padding = new Thickness(7, 0, 7, 0),
                VerticalContentAlignment = VerticalAlignment.Center,
                ToolTip = "RGB 十六进制颜色，例如 #32A8D6"
            };
            AutomationProperties.SetName(_colorText, "RGB 十六进制颜色");
            _colorText.TextChanged += delegate { UpdateColorSwatch(); };
            colorActions.Children.Add(_colorText);

            _colorSwatch = new Border
            {
                Width = 32,
                Height = 32,
                Margin = new Thickness(6, 1, 10, 1),
                BorderBrush = KeylineBrush,
                BorderThickness = new Thickness(1),
                Background = ColorBrush(initialColor)
            };
            colorActions.Children.Add(_colorSwatch);

            Button setSelectedColor = CreateButton("设为选中键", AccentBrush, WhiteBrush);
            setSelectedColor.Click += delegate { ApplyColorToSelectedKeys(); };
            colorActions.Children.Add(setSelectedColor);

            Button setUnmappedColor = CreateButton("设为未映射索引底色", WhiteBrush, AccentBrush);
            setUnmappedColor.Margin = new Thickness(8, 0, 0, 0);
            setUnmappedColor.BorderBrush = KeylineBrush;
            setUnmappedColor.BorderThickness = new Thickness(1);
            setUnmappedColor.ToolTip = "将当前颜色应用到所有未对应实体键的 LED 索引";
            setUnmappedColor.Click += delegate { ApplyColorToUnmappedIndices(); };
            colorActions.Children.Add(setUnmappedColor);

            Button setAllColor = CreateButton("设为全部 126 索引", WhiteBrush, AccentBrush);
            setAllColor.Margin = new Thickness(8, 0, 0, 0);
            setAllColor.BorderBrush = KeylineBrush;
            setAllColor.BorderThickness = new Thickness(1);
            setAllColor.Click += delegate { ApplyColorToAllIndices(); };
            colorActions.Children.Add(setAllColor);
            editor.Children.Add(colorActions);

            _selectionStatus = new TextBlock
            {
                Foreground = TextBrush,
                FontSize = 12,
                Margin = new Thickness(0, 9, 0, 0),
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            editor.Children.Add(_selectionStatus);
            Grid.SetRow(editor, 2);
            root.Children.Add(editor);

            TextBlock warning = new TextBlock
            {
                Text = "设备当前颜色不可读取；LED 映射和无线写入候选均未在目标键盘真机验证。",
                Foreground = Brush("#8A4B12"),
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
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            footer.Children.Add(_status);
            StackPanel footerActions = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right
            };
            Button cancel = CreateButton("取消", WhiteBrush, AccentBrush);
            cancel.BorderBrush = KeylineBrush;
            cancel.BorderThickness = new Thickness(1);
            cancel.IsCancel = true;
            footerActions.Children.Add(cancel);
            Button accept = CreateButton("应用颜色", AccentBrush, WhiteBrush);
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
                Padding = new Thickness(1),
                BorderThickness = new Thickness(1),
                BorderBrush = KeylineBrush,
                Background = ColorBrush(_colors[key.LedIndex]),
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
                VerticalContentAlignment = VerticalAlignment.Center
            };
            AutomationProperties.SetName(
                button,
                String.Format(
                    CultureInfo.CurrentCulture,
                    "K{0} {1}, LED {2}",
                    key.KeyNumber,
                    key.Label,
                    key.LedIndex));
            button.Content = new TextBlock
            {
                Text = key.Label,
                FontSize = key.Width < 34 ? 7 : 8,
                FontWeight = FontWeights.SemiBold,
                TextAlignment = TextAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                IsHitTestVisible = false
            };
            return button;
        }

        private static Button CreateButton(string text, Brush background, Brush foreground)
        {
            Button button = new Button
            {
                Content = text,
                Background = background,
                Foreground = foreground,
                BorderBrush = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Padding = new Thickness(12, 7, 12, 7),
                MinHeight = 34,
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                Cursor = Cursors.Hand
            };
            AutomationProperties.SetName(button, text);
            return button;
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
                button.Background = ColorBrush(color);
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
                    ? new Thickness(2)
                    : new Thickness(1);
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
            _status.Foreground = isError ? Brush("#A13F35") : MutedBrush;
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

        private static Brush ContrastBrush(F87RgbColor color)
        {
            int luminance = 299 * color.Red + 587 * color.Green + 114 * color.Blue;
            return luminance >= 128000 ? TextBrush : WhiteBrush;
        }

        private static Brush Brush(string value)
        {
            return new SolidColorBrush((Color)ColorConverter.ConvertFromString(value));
        }
    }
}
