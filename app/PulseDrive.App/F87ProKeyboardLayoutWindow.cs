using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using PulseDrive.Core.Devices.Aula;
using PulseDrive.Core.Profiles;

namespace PulseDrive.App
{
    internal sealed class F87ProKeyboardLayoutWindow : Window
    {
        private static readonly Brush TextBrush = AulaF87Theme.Text;
        private static readonly Brush MutedBrush = AulaF87Theme.Muted;
        private static readonly Brush KeySelectedBrush = AulaF87Theme.AccentSoft;
        private static readonly Brush KeyBorderBrush = AulaF87Theme.InputBorder;
        private static readonly Brush SelectedBorderBrush = AulaF87Theme.Accent;
        private static readonly Brush SelectionOverlayBrush = DriverTheme.AccentSoft;
        private static readonly SolidColorBrush AtkKeyboardKeyBrush = new SolidColorBrush();
        private static readonly DependencyProperty AtkKeyMotionStateProperty = DependencyProperty.RegisterAttached(
            "AtkKeyMotionState", typeof(int), typeof(F87ProKeyboardLayoutWindow),
            new PropertyMetadata(0, OnAtkKeyMotionStateChanged));
        private static BitmapImage _keyboardArtwork;

        static F87ProKeyboardLayoutWindow()
        {
            RefreshKeyboardAppearance();
            DriverTheme.AppearanceChanged += RefreshKeyboardAppearance;
        }

        internal static Brush KeyboardKeyBrush { get { return AtkKeyboardKeyBrush; } }

        private readonly F87ProKeyboardLayout _layout;
        private readonly F87KeyAssignmentDraft _draft;
        private readonly F87KeyAssignmentDraft _baseline = F87KeyAssignmentDraft.CreateOfficialBaseline();
        internal F87KeyAssignmentLayer SelectedLayer { get; private set; }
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
            IEnumerable<int> initialSelection,
            F87KeyAssignmentDraft draft = null,
            F87KeyAssignmentLayer initialLayer = F87KeyAssignmentLayer.Key,
            bool importPreview = false)
        {
            _draft = draft;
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

            Title = importPreview ? "导入官方键位" : selectionOnly ? "选择 F87 Pro 实体键" : "F87 Pro 键位布局";
            Width = 980;
            Height = Math.Min(660, SystemParameters.WorkArea.Height);
            MinWidth = 820;
            MinHeight = 440;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            AulaF87Theme.Apply(this);

            Grid root = new KeyboardStage { Margin = new Thickness(24), Background = DriverTheme.Window };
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
                Text = importPreview ? "官方本机配置 · 键位预览" : selectionOnly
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
                Text = draft == null ? "AULA KB.ini · Fw 24 · 离线只读" : DescribeChanges(),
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
                Background = Brushes.Transparent,
                BorderBrush = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Padding = new Thickness(0),
                Margin = new Thickness(0, 0, 0, 12),
                TabStripPlacement = Dock.Right,
                Template = CreateLayerTabsTemplate(),
                ItemContainerStyle = CreateLayerTabItemStyle()
            };
            AutomationProperties.SetAutomationId(layers, "F87KeyboardLayers");
            layers.Items.Add(CreateLayerTab("默认按键层", false));
            layers.Items.Add(CreateLayerTab("FN1层", true));
            if (draft == null)
            {
                layers.Items.Add(CreateUnavailableLayerTab(
                "FN2层",
                "官方简体界面包含 FN2 入口，但 F87PRO 的官方 KB.ini 没有 FN2 映射数据。当前只展示证据边界，不猜测按键含义，也不向设备写入。"));
                layers.Items.Add(CreateUnavailableLayerTab(
                "Tap",
                "官方简体界面包含 Tap 入口，但 F87PRO 的官方 KB.ini 没有 Tap 映射数据。当前只展示证据边界，不猜测按键含义，也不向设备写入。"));
            }
            SelectedLayer = initialLayer;
            layers.SelectedIndex = initialLayer == F87KeyAssignmentLayer.Fn1 ? 1 : 0;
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
                Text = importPreview
                    ? "与出厂表不同的键位已标色。仅导入 KEY 和 FN1 到本机草稿，未知项保留原始值。"
                    : selectionOnly
                    ? "按住左键移动鼠标可框选多个按键。多选只决定本机草稿编辑范围；不代表设备当前配置，也不会写入键盘。"
                    : "静态默认布局，不代表设备当前设置；FN1 未列出项的行为未确认。",
                FontSize = 11,
                Foreground = MutedBrush,
                TextWrapping = TextWrapping.Wrap
            };
            footer.Children.Add(footerText);
            Button confirm = selectionOnly || importPreview
                ? new Button
                {
                    Content = importPreview ? "导入到草稿" : "使用所选按键",
                    IsDefault = !importPreview,
                    MinWidth = 130,
                    MinHeight = 26,
                    Margin = new Thickness(12, 0, 0, 0),
                    Padding = new Thickness(10, 0, 10, 0)
                }
                : null;
            _confirmSelectionButton = selectionOnly ? confirm : null;
            if (confirm != null)
            {
                confirm.Click += delegate
                {
                    if (importPreview || _selectedKeyNumbers.Count > 0)
                    {
                        DialogResult = true;
                    }
                };
                Grid.SetColumn(confirm, 1);
                footer.Children.Add(confirm);
                if (importPreview)
                {
                    footer.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                    Button cancel = new Button { Content = "取消", IsCancel = true, MinWidth = 72,
                        Margin = new Thickness(8, 0, 0, 0) };
                    Grid.SetColumn(cancel, 2);
                    footer.Children.Add(cancel);
                }
            }
            Grid.SetRow(footer, 3);
            root.Children.Add(footer);

            layers.SelectionChanged += delegate
            {
                CancelActiveDrag();
                SelectedLayer = layers.SelectedIndex == 1 ? F87KeyAssignmentLayer.Fn1 : F87KeyAssignmentLayer.Key;
                UpdateLayerColors(layers);
            };
            UpdateLayerColors(layers);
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
                Width = 618,
                Height = 237,
                Background = Brushes.Transparent,
                ClipToBounds = true
            };
            Grid boardHost = new Grid { Margin = new Thickness(12) };
            boardHost.Children.Add(new Viewbox
            {
                Stretch = Stretch.Uniform,
                StretchDirection = StretchDirection.DownOnly,
                Child = CreateAtkKeyboardFrame(board)
            });

            foreach (F87ProKeyboardLayoutKey key in _layout.Keys)
            {
                Button button = CreateKeyButton(key, fn1);
                HubReveal.Mark(button, -1);
                Canvas.SetLeft(button, key.Left);
                Canvas.SetTop(button, key.Top);
                board.Children.Add(button);
                (fn1 ? _fn1Buttons : _keyButtons).Add(key.KeyNumber, button);
            }
            HubReveal.AttachKeyboardBox(board);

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
                Header = CreateLayerHeader(header),
                Content = boardHost
            };
        }

        private static void UpdateLayerColors(TabControl layers)
        {
            // Template setters clone mutable brushes; keep the live palette on the tab.
            foreach (TabItem tab in layers.Items)
            {
                tab.Background = tab.IsSelected ? DriverTheme.Headline : DriverTheme.Fill;
                tab.Foreground = tab.IsSelected ? DriverTheme.OnAccent : DriverTheme.Text;
            }
        }

        private static ControlTemplate CreateLayerTabsTemplate()
        {
            ControlTemplate template = new ControlTemplate(typeof(TabControl));
            FrameworkElementFactory grid = new FrameworkElementFactory(typeof(Grid));

            FrameworkElementFactory contentColumn =
                new FrameworkElementFactory(typeof(ColumnDefinition));
            contentColumn.SetValue(
                ColumnDefinition.WidthProperty,
                new GridLength(1, GridUnitType.Star));
            grid.AppendChild(contentColumn);

            FrameworkElementFactory selectorColumn =
                new FrameworkElementFactory(typeof(ColumnDefinition));
            selectorColumn.SetValue(
                ColumnDefinition.WidthProperty,
                new GridLength(136));
            grid.AppendChild(selectorColumn);

            FrameworkElementFactory selectedContent =
                new FrameworkElementFactory(typeof(ContentPresenter));
            selectedContent.Name = "PART_SelectedContentHost";
            selectedContent.SetValue(
                ContentPresenter.ContentSourceProperty,
                "SelectedContent");
            selectedContent.SetValue(
                FrameworkElement.VerticalAlignmentProperty,
                VerticalAlignment.Stretch);
            grid.AppendChild(selectedContent);

            FrameworkElementFactory selector =
                new FrameworkElementFactory(typeof(StackPanel));
            selector.Name = "LayerSelector";
            selector.SetValue(Panel.IsItemsHostProperty, true);
            selector.SetValue(StackPanel.OrientationProperty, Orientation.Vertical);
            selector.SetValue(FrameworkElement.WidthProperty, 136.0);
            selector.SetValue(
                FrameworkElement.VerticalAlignmentProperty,
                VerticalAlignment.Center);
            selector.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Stretch);
            selector.SetValue(Grid.ColumnProperty, 1);
            grid.AppendChild(selector);

            template.VisualTree = grid;
            return template;
        }

        private static Style CreateLayerTabItemStyle()
        {
            Style style = new Style(typeof(TabItem));
            style.Setters.Add(new Setter(Control.WidthProperty, 120.0));
            style.Setters.Add(new Setter(Control.HeightProperty, 36.0));
            style.Setters.Add(new Setter(Control.MinHeightProperty, 36.0));
            style.Setters.Add(new Setter(Control.MarginProperty, new Thickness(8, 4, 8, 4)));
            style.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(8, 0, 8, 0)));
            style.Setters.Add(new Setter(Control.BorderBrushProperty, Brushes.Transparent));
            style.Setters.Add(new Setter(Control.BorderThicknessProperty, new Thickness(1)));
            style.Setters.Add(new Setter(Control.FontSizeProperty, 12.0));
            style.Setters.Add(new Setter(Control.HorizontalContentAlignmentProperty, HorizontalAlignment.Center));
            style.Setters.Add(new Setter(Control.VerticalContentAlignmentProperty, VerticalAlignment.Center));
            style.Setters.Add(new Setter(Control.FocusVisualStyleProperty, null));

            ControlTemplate itemTemplate = new ControlTemplate(typeof(TabItem));
            FrameworkElementFactory chrome = new FrameworkElementFactory(typeof(KeyboardGlass));
            chrome.Name = "LayerSelectorChrome";
            DriverTheme.BindButtonColors(chrome);
            chrome.SetValue(
                Border.BorderThicknessProperty,
                new TemplateBindingExtension(Control.BorderThicknessProperty));
            chrome.SetValue(Border.CornerRadiusProperty, new CornerRadius(6));
            chrome.SetValue(
                Border.PaddingProperty,
                new TemplateBindingExtension(Control.PaddingProperty));

            FrameworkElementFactory label = new FrameworkElementFactory(typeof(ContentPresenter));
            label.SetValue(ContentPresenter.ContentSourceProperty, "Header");
            label.SetValue(
                ContentPresenter.HorizontalAlignmentProperty,
                HorizontalAlignment.Center);
            label.SetValue(
                ContentPresenter.VerticalAlignmentProperty,
                VerticalAlignment.Center);
            chrome.AppendChild(label);
            itemTemplate.VisualTree = chrome;

            Trigger hover = new Trigger
            {
                Property = UIElement.IsMouseOverProperty,
                Value = true
            };
            hover.Setters.Add(new Setter(
                DriverTheme.ButtonBorderBrushProperty,
                DriverTheme.FocusBorder,
                "LayerSelectorChrome"));
            itemTemplate.Triggers.Add(hover);

            Trigger selected = new Trigger
            {
                Property = TabItem.IsSelectedProperty,
                Value = true
            };
            selected.Setters.Add(new Setter(
                Control.FontWeightProperty,
                FontWeights.SemiBold));
            itemTemplate.Triggers.Add(selected);

            style.Setters.Add(new Setter(Control.TemplateProperty, itemTemplate));
            return style;
        }

        private static TextBlock CreateLayerHeader(string text)
        {
            return new TextBlock
            {
                Text = text,
                Width = 70,
                FontSize = 12,
                TextAlignment = TextAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
        }

        private TabItem CreateUnavailableLayerTab(string header, string explanation)
        {
            Border panel = new Border
            {
                Background = AulaF87Theme.Surface,
                BorderBrush = KeyBorderBrush,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(0),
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
                Header = CreateLayerHeader(header),
                Content = panel
            };
        }

        private Button CreateKeyButton(F87ProKeyboardLayoutKey key, bool fn1)
        {
            F87KeyAssignmentLayer layer = fn1 ? F87KeyAssignmentLayer.Fn1 : F87KeyAssignmentLayer.Key;
            F87KeyAssignment mapping = (_draft ?? _baseline).Get(layer, key.KeyNumber);
            bool changed = !mapping.Equals(_baseline.Get(layer, key.KeyNumber));
            Button button = new Button
            {
                Width = key.Width,
                Height = key.Height,
                MinHeight = 0,
                Padding = new Thickness(2),
                BorderThickness = new Thickness(0.5),
                BorderBrush = KeyBorderBrush,
                Background = KeyboardKeyBrush,
                Foreground = TextBrush,
                ToolTip = CreateKeyDetails(key),
                Tag = key.KeyNumber,
                Focusable = true,
                HorizontalContentAlignment = HorizontalAlignment.Center,
                VerticalContentAlignment = VerticalAlignment.Center,
                Template = CreateAtkKeyTemplate()
            };
            AutomationProperties.SetName(button, CreateKeyDetails(key));

            StackPanel contents = new StackPanel
            {
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                IsHitTestVisible = false
            };
            contents.Children.Add(new TextBlock
            {
                Text = KeyboardKeyCaption(key.Label),
                FontSize = 9,
                TextAlignment = TextAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            });
            if (fn1 || changed)
            {
                contents.Children.Add(new TextBlock
                {
                    Text = KeyCaption(key, mapping, fn1),
                    FontSize = 6,
                    Foreground = mapping.IsUnassigned ? MutedBrush : SelectedBorderBrush,
                    TextAlignment = TextAlignment.Center,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                });
            }

            button.Content = new Viewbox
            {
                Width = key.Width - 5,
                Height = key.Height - 5,
                Stretch = Stretch.Uniform,
                StretchDirection = StretchDirection.DownOnly,
                IsHitTestVisible = false,
                Child = contents
            };
            button.Click += delegate
            {
                SetSingleSelection(key.KeyNumber);
            };
            return button;
        }

        private string CreateKeyDetails(F87ProKeyboardLayoutKey key)
        {
            string fnDescription = F87ProWiredMatrixDecoder.DescribeDefaultFn(key);
            if (_draft != null)
            {
                F87KeyAssignment primary = _draft.Get(F87KeyAssignmentLayer.Key, key.KeyNumber);
                F87KeyAssignment fn = _draft.Get(F87KeyAssignmentLayer.Fn1, key.KeyNumber);
                return String.Format("K{0} · {1}\nKEY  {2}\nFN1  {3}", key.KeyNumber, key.Label,
                    DescribeMapping(primary), fnDescription != null && fn.Value == key.Fn1RawValue
                        ? fnDescription + "  ·  " + fn.Value : DescribeMapping(fn));
            }
            return String.Format(
                "K{0} · {1}\nKEY 原始码: {2}\nFN1 原始值: {3}\nLED index: {4}",
                key.KeyNumber,
                key.Label,
                key.OfficialCode,
                key.HasFn1Mapping ? fnDescription + "  ·  " + key.Fn1RawValue : "未列出，行为未确认",
                key.LedIndex);
        }

        private static string KeyCaption(F87ProKeyboardLayoutKey key, F87KeyAssignment mapping, bool fn)
        {
            if (mapping.IsUnassigned) return "—";
            if (IsUnknown(mapping)) return "?";
            if (mapping.Kind != F87KeyAssignmentKind.OfficialRaw) return mapping.Value;
            if (!fn || mapping.Value != key.Fn1RawValue) return "RAW";
            switch (key.KeyNumber)
            {
                case 1: return "复位";
                case 2: return "屏暗";
                case 3: return "屏亮";
                case 4: return "切换";
                case 5: return "AltEsc";
                case 6: case 86: return "灯暗";
                case 7: case 76: return "灯亮";
                case 8: return "上首";
                case 9: return "播放";
                case 10: return "下首";
                case 11: return "静音";
                case 12: return "音量-";
                case 13: return "音量+";
                case 14: return "2.4G";
                case 15: case 16: case 17: return "BT" + (key.KeyNumber - 14);
                case 32: return "安卓";
                case 33: return "Win";
                case 34: return "Mac";
                case 35: return "iOS";
                case 45: case 65: case 74: return "颜色";
                case 46: case 64: case 75: return "灯效";
                case 54: return "?";
                case 69: return "电量";
                case 77: case 78: return "速度";
                case 79: return "锁Win";
                case 82: return "亮度";
                case 85: return "减速";
                case 87: return "加速";
                default: return "FN1";
            }
        }

        private static bool IsUnknown(F87KeyAssignment mapping)
        {
            return mapping.Kind == F87KeyAssignmentKind.OfficialRaw &&
                mapping.Value.StartsWith("DCT:", StringComparison.Ordinal);
        }

        private static string DescribeMapping(F87KeyAssignment mapping)
        {
            if (mapping.IsUnassigned) return "未指派";
            return IsUnknown(mapping) ? "未知记录 " + mapping.Value : mapping.Value;
        }

        private string DescribeChanges()
        {
            int changed = 0, unknown = 0, fnCount = 0;
            foreach (F87ProKeyboardLayoutKey key in _layout.Keys)
            {
                foreach (F87KeyAssignmentLayer layer in new[] { F87KeyAssignmentLayer.Key, F87KeyAssignmentLayer.Fn1 })
                {
                    F87KeyAssignment mapping = _draft.Get(layer, key.KeyNumber);
                    if (!mapping.Equals(_baseline.Get(layer, key.KeyNumber))) changed++;
                    if (IsUnknown(mapping)) unknown++;
                    if (layer == F87KeyAssignmentLayer.Fn1 && !mapping.IsUnassigned) fnCount++;
                }
            }
            return String.Format("FN1 已指派 {0} · 与默认表不同 {1} · 未知 {2}", fnCount, changed, unknown);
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
                F87KeyAssignmentLayer layer = buttons == _fn1Buttons ? F87KeyAssignmentLayer.Fn1 : F87KeyAssignmentLayer.Key;
                F87KeyAssignment mapping = (_draft ?? _baseline).Get(layer, entry.Key);
                bool changed = !mapping.Equals(_baseline.Get(layer, entry.Key));
                entry.Value.Background = selected ? KeySelectedBrush :
                    IsUnknown(mapping) || changed ? AulaF87Theme.AccentSoft : KeyboardKeyBrush;
                entry.Value.BorderBrush = selected ? SelectedBorderBrush :
                    IsUnknown(mapping) ? DriverTheme.Warning : KeyBorderBrush;
                entry.Value.BorderThickness = selected
                    ? new Thickness(1)
                    : new Thickness(0.5);
            }
        }

        private static void RefreshKeyboardAppearance()
        {
            AtkKeyboardKeyBrush.Color = (Color)ColorConverter.ConvertFromString(
                DriverTheme.IsDarkAppearance ? "#121317" : "#F4F4F6");
        }

        internal static Border CreateAtkKeyboardFrame(UIElement board)
        {
            if (board == null) throw new ArgumentNullException("board");
            Border innerFrame = new KeyboardGlass
            {
                Background = DriverTheme.Fill,
                BorderBrush = DriverTheme.Line,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(10),
                SnapsToDevicePixels = true,
                Effect = new DropShadowEffect
                {
                    Color = Colors.Black,
                    BlurRadius = 8,
                    ShadowDepth = 2,
                    Opacity = 0.06
                },
                Child = board
            };
            Border frame = new Border
            {
                Background = Brushes.Transparent,
                CornerRadius = new CornerRadius(8),
                SnapsToDevicePixels = true,
                Effect = new DropShadowEffect
                {
                    Color = Colors.Black,
                    BlurRadius = 20,
                    ShadowDepth = 4,
                    Opacity = 0.10
                },
                Child = innerFrame
            };
            AutomationProperties.SetAutomationId(innerFrame, "AtkKeyboardFrame");
            return frame;
        }

        internal static string KeyboardKeyCaption(string label)
        {
            switch (label)
            {
                case "Escape": return "Esc";
                case "Backspace": return "Bksp";
                case "CapsLock": return "Caps";
                case "PrtSc": case "PrintScreen": return "Prt";
                case "SrcLock": case "ScrollLock": return "Scr";
                case "Pause": return "Pau";
                case "Insert": return "Ins";
                case "Delete": return "Del";
                case "Home": return "Hm";
                case "PgUp": case "PageUp": return "PgU";
                case "PgDn": case "PageDown": return "PgD";
                case "LShift": case "RShift": return "Shift";
                case "LCtrl": case "RCtrl": return "Ctrl";
                case "LAlt": case "RAlt": return "Alt";
                case "LWin": case "RWin": return "Win";
                case "Up": return "\u2191";
                case "Down": return "\u2193";
                case "Left": return "\u2190";
                case "Right": return "\u2192";
                default: return label;
            }
        }

        internal static ControlTemplate CreateAtkKeyTemplate()
        {
            ControlTemplate template = new ControlTemplate(typeof(Button));
            FrameworkElementFactory chrome = new FrameworkElementFactory(typeof(Border));
            chrome.Name = "AtkKeyChrome";
            chrome.SetValue(Border.BackgroundProperty,
                new TemplateBindingExtension(Control.BackgroundProperty));
            chrome.SetValue(Border.BorderBrushProperty,
                new TemplateBindingExtension(Control.BorderBrushProperty));
            chrome.SetValue(Border.BorderThicknessProperty,
                new TemplateBindingExtension(Control.BorderThicknessProperty));
            chrome.SetValue(Border.CornerRadiusProperty, new CornerRadius(3));
            chrome.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Control.PaddingProperty));
            chrome.SetValue(UIElement.RenderTransformOriginProperty, new Point(0.5, 0.5));
            chrome.SetValue(UIElement.SnapsToDevicePixelsProperty, true);
            FrameworkElementFactory content = new FrameworkElementFactory(typeof(ContentPresenter));
            content.SetValue(ContentPresenter.HorizontalAlignmentProperty,
                new TemplateBindingExtension(Control.HorizontalContentAlignmentProperty));
            content.SetValue(ContentPresenter.VerticalAlignmentProperty,
                new TemplateBindingExtension(Control.VerticalContentAlignmentProperty));
            chrome.AppendChild(content);
            template.VisualTree = chrome;

            Trigger hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            hover.Setters.Add(new Setter(Border.BorderBrushProperty, DriverTheme.FocusBorder, "AtkKeyChrome"));
            hover.Setters.Add(new Setter(AtkKeyMotionStateProperty, 1, "AtkKeyChrome"));
            hover.Setters.Add(new Setter(Control.FontWeightProperty, FontWeights.Bold));
            template.Triggers.Add(hover);

            Trigger pressed = new Trigger { Property = ButtonBase.IsPressedProperty, Value = true };
            pressed.Setters.Add(new Setter(AtkKeyMotionStateProperty, 2, "AtkKeyChrome"));
            template.Triggers.Add(pressed);

            Trigger focus = new Trigger { Property = UIElement.IsKeyboardFocusedProperty, Value = true };
            focus.Setters.Add(new Setter(Border.BorderBrushProperty, DriverTheme.Accent, "AtkKeyChrome"));
            focus.Setters.Add(new Setter(Border.BorderThicknessProperty, new Thickness(1), "AtkKeyChrome"));
            template.Triggers.Add(focus);
            Trigger disabled = new Trigger { Property = UIElement.IsEnabledProperty, Value = false };
            disabled.Setters.Add(new Setter(UIElement.OpacityProperty, 0.45, "AtkKeyChrome"));
            disabled.Setters.Add(new Setter(AtkKeyMotionStateProperty, 0, "AtkKeyChrome"));
            template.Triggers.Add(disabled);
            return template;
        }

        private static void OnAtkKeyMotionStateChanged(
            DependencyObject target, DependencyPropertyChangedEventArgs e)
        {
            UpdateAtkKeyMotion((FrameworkElement)target, (int)e.NewValue, true);
        }

        private static void UpdateAtkKeyMotion(FrameworkElement chrome, int state, bool animate)
        {
            TransformGroup transform = chrome.RenderTransform as TransformGroup;
            if (transform == null || transform.IsFrozen || transform.Children.Count != 2 ||
                !(transform.Children[0] is ScaleTransform) ||
                !(transform.Children[1] is TranslateTransform))
            {
                transform = new TransformGroup();
                transform.Children.Add(new ScaleTransform(1, 1));
                transform.Children.Add(new TranslateTransform());
                chrome.RenderTransform = transform;
                chrome.Unloaded -= OnAtkKeyMotionUnloaded;
                chrome.Unloaded += OnAtkKeyMotionUnloaded;
            }

            ScaleTransform scale = (ScaleTransform)transform.Children[0];
            TranslateTransform translation = (TranslateTransform)transform.Children[1];
            bool transition = animate && chrome.IsLoaded && chrome.IsVisible && !DriverTheme.IsAula(chrome);
            double size = state == 2 ? 0.98 : 1;
            DriverTheme.TransitionDouble(
                scale, ScaleTransform.ScaleXProperty, size, 100, transition, false);
            DriverTheme.TransitionDouble(
                scale, ScaleTransform.ScaleYProperty, size, 100, transition, false);
            DriverTheme.TransitionDouble(
                translation, TranslateTransform.YProperty, state == 1 ? -1 : 0, 100, transition, false);
        }

        private static void OnAtkKeyMotionUnloaded(object sender, RoutedEventArgs e)
        {
            FrameworkElement chrome = (FrameworkElement)sender;
            UpdateAtkKeyMotion(chrome, (int)chrome.GetValue(AtkKeyMotionStateProperty), false);
        }

        internal static Brush CreateOfficialKeyboardBrush()
        {
            BitmapImage image = LoadOfficialKeyboardArtwork();
            return image == null ? null : new ImageBrush(image) { Stretch = Stretch.Fill };
        }

        internal static BitmapImage LoadOfficialKeyboardArtwork()
        {
            if (_keyboardArtwork != null) return _keyboardArtwork;
            using (Stream stream = typeof(F87ProKeyboardLayoutWindow).Assembly.GetManifestResourceStream(
                "PulseDrive.App.Assets.OfficialAula.keyimg-wired.png") ??
                typeof(F87ProKeyboardLayoutWindow).Assembly.GetManifestResourceStream(
                "PulseDrive.App.Assets.OfficialAula.keyimg.png"))
            {
                if (stream == null) return null;
                BitmapImage image = new BitmapImage();
                image.BeginInit();
                image.CacheOption = BitmapCacheOption.OnLoad;
                image.StreamSource = stream;
                image.EndInit();
                image.Freeze();
                _keyboardArtwork = image;
                return image;
            }
        }

        internal static ControlTemplate CreateKeyboardHotspotTemplate()
        {
            ControlTemplate template = new ControlTemplate(typeof(Button));
            FrameworkElementFactory chrome = new FrameworkElementFactory(typeof(Border));
            chrome.Name = "KeyHotspot";
            chrome.SetValue(Border.BackgroundProperty,
                new TemplateBindingExtension(Control.BackgroundProperty));
            chrome.SetValue(Border.BorderBrushProperty,
                new TemplateBindingExtension(Control.BorderBrushProperty));
            chrome.SetValue(Border.BorderThicknessProperty,
                new TemplateBindingExtension(Control.BorderThicknessProperty));
            chrome.SetValue(Border.CornerRadiusProperty, new CornerRadius(2));
            chrome.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Control.PaddingProperty));
            FrameworkElementFactory content = new FrameworkElementFactory(typeof(ContentPresenter));
            content.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            content.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            chrome.AppendChild(content);
            template.VisualTree = chrome;
            Trigger hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            hover.Setters.Add(new Setter(Border.BackgroundProperty, AulaF87Theme.KeyHover, "KeyHotspot"));
            template.Triggers.Add(hover);
            Trigger pressed = new Trigger { Property = ButtonBase.IsPressedProperty, Value = true };
            pressed.Setters.Add(new Setter(Border.BackgroundProperty, DriverTheme.InputBorder, "KeyHotspot"));
            template.Triggers.Add(pressed);
            Trigger focus = new Trigger { Property = UIElement.IsKeyboardFocusedProperty, Value = true };
            focus.Setters.Add(new Setter(Border.BorderBrushProperty, AulaF87Theme.Accent, "KeyHotspot"));
            template.Triggers.Add(focus);
            Trigger disabled = new Trigger { Property = UIElement.IsEnabledProperty, Value = false };
            disabled.Setters.Add(new Setter(UIElement.OpacityProperty, 0.45, "KeyHotspot"));
            template.Triggers.Add(disabled);
            return template;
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
