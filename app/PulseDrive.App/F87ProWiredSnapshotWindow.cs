using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using PulseDrive.Core.Devices.Aula;

namespace PulseDrive.App
{
    internal sealed class F87ProWiredSnapshotWindow : Window
    {
        private static readonly Brush TextBrush = Brush("#1E2924");
        private static readonly Brush MutedBrush = Brush("#66736C");
        private static readonly Brush BorderColorBrush = Brush("#DCE4DF");
        private static readonly Brush SurfaceBrush = Brush("#FFFFFF");
        private static readonly Brush WindowBrush = Brush("#F3F6F4");

        public F87ProWiredSnapshotWindow(F87ProWiredReadSnapshot snapshot)
        {
            if (snapshot == null)
            {
                throw new ArgumentNullException("snapshot");
            }

            Title = "AULA F87 Pro · 有线配置快照";
            Width = 1040;
            Height = 760;
            MinWidth = 820;
            MinHeight = 560;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            Background = WindowBrush;
            Foreground = TextBrush;
            FontFamily = new FontFamily("Segoe UI");

            Grid root = new Grid { Margin = new Thickness(22) };
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            Content = root;

            StackPanel heading = new StackPanel { Margin = new Thickness(0, 0, 0, 12) };
            heading.Children.Add(new TextBlock
            {
                Text = "有线设备当前配置",
                FontSize = 20,
                FontWeight = FontWeights.SemiBold,
                Foreground = TextBrush
            });
            heading.Children.Add(new TextBlock
            {
                Text = "型号指纹 " + ToHex(snapshot.Fingerprint) +
                    "  ·  读取时间 " + snapshot.ObservedAtUtc.ToLocalTime().ToString(
                        "yyyy-MM-dd HH:mm:ss",
                        CultureInfo.InvariantCulture),
                FontSize = 12,
                Foreground = MutedBrush,
                Margin = new Thickness(0, 4, 0, 0)
            });
            Grid.SetRow(heading, 0);
            root.Children.Add(heading);

            TabControl tabs = new TabControl
            {
                Background = SurfaceBrush,
                BorderBrush = BorderColorBrush
            };
            if (snapshot.Led != null)
            {
                tabs.Items.Add(CreateLightingTab(snapshot.Led));
                tabs.Items.Add(CreateRawBlockTab("灯效原始字节", snapshot.Led));
            }
            if (snapshot.Rgb != null)
            {
                tabs.Items.Add(CreateRgbTab(snapshot.Rgb));
                tabs.Items.Add(CreateRawBlockTab("RGB 原始字节", snapshot.Rgb));
            }
            string[] layerNames = { "默认层", "FN1", "FN2", "Tap" };
            IList<IList<F87ProWiredMatrixSlot>> layers =
                snapshot.DecodedMatrixLayers;
            for (byte layer = 0; layer < layers.Count; layer++)
            {
                tabs.Items.Add(CreateMatrixTab(
                    layerNames[layer],
                    layers[layer]));
            }
            Grid.SetRow(tabs, 1);
            root.Children.Add(tabs);

            TextBlock footer = new TextBlock
            {
                Text = "本次设备回读 · " + snapshot.MatrixLayers.Count + " 个按键层 · " +
                    snapshot.ObservedAtUtc.ToLocalTime().ToString("HH:mm:ss", CultureInfo.InvariantCulture),
                FontSize = 11,
                Foreground = MutedBrush,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 10, 0, 0)
            };
            Grid.SetRow(footer, 2);
            root.Children.Add(footer);
        }

        private static TabItem CreateLightingTab(byte[] data)
        {
            StackPanel content = new StackPanel { Margin = new Thickness(16) };
            content.Children.Add(new TextBlock
            {
                Text = "候选回复含 128 字节灯效 / 全局配置块。这里只展示社区资料中的候选偏移，其他字节不推断含义；完整字节可在“灯效原始字节”页检查。",
                TextWrapping = TextWrapping.Wrap,
                Foreground = MutedBrush,
                Margin = new Thickness(0, 0, 0, 14)
            });
            content.Children.Add(CreateRawValue("防抖候选字段 · 0x03", data[0x03]));
            content.Children.Add(CreateRawValue("当前灯效候选字段 · 0x0A", data[0x0A]));
            content.Children.Add(CreateRawValue("休眠候选字段 · 0x18", data[0x18]));
            content.Children.Add(CreateRawValue(
                "候选块签名 · 0x7E",
                data[0x7E],
                data[0x7F]));
            content.Children.Add(new TextBlock
            {
                Text = "以下字段含义尚未核实；此处的字段名称只表示社区逆向候选解释。",
                Foreground = MutedBrush,
                FontSize = 12,
                Margin = new Thickness(0, 12, 0, 0)
            });
            return new TabItem
            {
                Header = "灯效配置",
                Content = new ScrollViewer
                {
                    Content = content,
                    VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                    HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
                }
            };
        }

        private static TabItem CreateRgbTab(byte[] data)
        {
            StackPanel content = new StackPanel { Margin = new Thickness(16) };
            content.Children.Add(new TextBlock
            {
                Text = "候选回复的签名检查通过。暂按社区资料把部分数据解释为 13 段颜色，每段 7 个 RGB 槽；其余字节见“RGB 原始字节”页。",
                TextWrapping = TextWrapping.Wrap,
                Foreground = MutedBrush,
                Margin = new Thickness(0, 0, 0, 10)
            });

            for (int segment = 1; segment <= 13; segment++)
            {
                StackPanel row = new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Margin = new Thickness(0, 3, 0, 3)
                };
                row.Children.Add(new TextBlock
                {
                    Text = "段 " + segment.ToString(CultureInfo.InvariantCulture),
                    Width = 62,
                    VerticalAlignment = VerticalAlignment.Center,
                    Foreground = MutedBrush,
                    FontSize = 11
                });

                int baseOffset = segment * 21;
                for (int colorIndex = 0; colorIndex < 7; colorIndex++)
                {
                    int offset = baseOffset + colorIndex * 3;
                    byte red = data[offset];
                    byte green = data[offset + 1];
                    byte blue = data[offset + 2];
                    string value = String.Format(
                        CultureInfo.InvariantCulture,
                        "#{0:X2}{1:X2}{2:X2}",
                        red,
                        green,
                        blue);
                    Border swatch = new Border
                    {
                        Width = 74,
                        Height = 28,
                        Margin = new Thickness(0, 0, 6, 0),
                        Background = new SolidColorBrush(
                            Color.FromRgb(red, green, blue)),
                        BorderBrush = BorderColorBrush,
                        BorderThickness = new Thickness(1),
                        ToolTip = "色槽 " + (colorIndex + 1) + " · " + value,
                        Child = new TextBlock
                        {
                            Text = value,
                            FontSize = 10,
                            Foreground = GetContrastBrush(red, green, blue),
                            HorizontalAlignment = HorizontalAlignment.Center,
                            VerticalAlignment = VerticalAlignment.Center
                        }
                    };
                    row.Children.Add(swatch);
                }
                content.Children.Add(row);
            }

            content.Children.Add(new TextBlock
            {
                Text = "候选签名 · " + ToHex(data[0x1FA], data[0x1FB]),
                Foreground = MutedBrush,
                Margin = new Thickness(0, 12, 0, 0)
            });
            return new TabItem
            {
                Header = "RGB 调色板",
                Content = new ScrollViewer
                {
                    Content = content,
                    VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                    HorizontalScrollBarVisibility = ScrollBarVisibility.Auto
                }
            };
        }

        private static TabItem CreateRawBlockTab(string name, byte[] data)
        {
            StringBuilder dump = new StringBuilder();
            for (int offset = 0; offset < data.Length; offset += 16)
            {
                dump.Append(offset.ToString("X3", CultureInfo.InvariantCulture));
                dump.Append("  ");
                int end = Math.Min(offset + 16, data.Length);
                for (int index = offset; index < end; index++)
                {
                    if (index > offset)
                    {
                        dump.Append(' ');
                    }
                    dump.Append(data[index].ToString(
                        "X2",
                        CultureInfo.InvariantCulture));
                }
                if (end < data.Length)
                {
                    dump.AppendLine();
                }
            }

            TextBlock content = new TextBlock
            {
                Text = dump.ToString(),
                FontFamily = new FontFamily("Consolas"),
                FontSize = 12,
                Foreground = TextBrush,
                TextWrapping = TextWrapping.NoWrap,
                Margin = new Thickness(12)
            };
            return new TabItem
            {
                Header = name,
                Content = new ScrollViewer
                {
                    Content = content,
                    VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                    HorizontalScrollBarVisibility = ScrollBarVisibility.Auto
                }
            };
        }

        private static TabItem CreateMatrixTab(
            string name,
            IList<F87ProWiredMatrixSlot> slots)
        {
            ListView list = new ListView
            {
                Margin = new Thickness(10),
                ItemsSource = CreateRows(slots),
                BorderBrush = BorderColorBrush
            };
            ScrollViewer.SetHorizontalScrollBarVisibility(
                list,
                ScrollBarVisibility.Auto);

            GridView grid = new GridView();
            grid.Columns.Add(new GridViewColumn
            {
                Header = "槽位",
                Width = 52,
                DisplayMemberBinding = new System.Windows.Data.Binding("Slot")
            });
            grid.Columns.Add(new GridViewColumn
            {
                Header = "候选键位",
                Width = 96,
                DisplayMemberBinding = new System.Windows.Data.Binding("KeyLabel")
            });
            grid.Columns.Add(new GridViewColumn
            {
                Header = "类型",
                Width = 100,
                DisplayMemberBinding = new System.Windows.Data.Binding("Kind")
            });
            grid.Columns.Add(new GridViewColumn
            {
                Header = "解码",
                Width = 80,
                DisplayMemberBinding = new System.Windows.Data.Binding("DecodingState")
            });
            grid.Columns.Add(new GridViewColumn
            {
                Header = "读取到的映射",
                Width = 340,
                DisplayMemberBinding = new System.Windows.Data.Binding("Description")
            });
            grid.Columns.Add(new GridViewColumn
            {
                Header = "原始 4 字节",
                Width = 112,
                DisplayMemberBinding = new System.Windows.Data.Binding("RawHex")
            });
            grid.Columns.Add(new GridViewColumn
            {
                Header = "空值语义",
                Width = 144,
                DisplayMemberBinding = new System.Windows.Data.Binding("EmptyMeaning")
            });
            list.View = grid;

            Grid content = new Grid();
            content.RowDefinitions.Add(new RowDefinition
            {
                Height = GridLength.Auto
            });
            content.RowDefinitions.Add(new RowDefinition
            {
                Height = new GridLength(1, GridUnitType.Star)
            });
            TextBlock note = new TextBlock
            {
                Text = "键位名称按官方布局 LED 索引作候选对照，尚未证明它与矩阵槽号同序；槽号和原始 4 字节才是本次读取的原始位置。",
                TextWrapping = TextWrapping.Wrap,
                Foreground = MutedBrush,
                Margin = new Thickness(12, 10, 12, 0)
            };
            Grid.SetRow(note, 0);
            content.Children.Add(note);
            Grid.SetRow(list, 1);
            content.Children.Add(list);

            return new TabItem
            {
                Header = name,
                Content = content
            };
        }

        private static IList<MatrixRow> CreateRows(
            IList<F87ProWiredMatrixSlot> slots)
        {
            List<MatrixRow> rows = new List<MatrixRow>(slots.Count);
            foreach (F87ProWiredMatrixSlot slot in slots)
            {
                rows.Add(new MatrixRow
                {
                    Slot = slot.Slot,
                    KeyLabel = String.IsNullOrWhiteSpace(slot.KeyLabel)
                        ? "未对应布局键"
                        : "候选 · " + slot.KeyLabel,
                    Kind = FormatKind(slot.Kind),
                    DecodingState = slot.IsFullyDecoded
                        ? "已解释"
                        : "保留原值",
                    Description = slot.Description,
                    RawHex = slot.RawHex,
                    EmptyMeaning = FormatEmptyMeaning(slot.EmptyMeaning)
                });
            }
            return rows.AsReadOnly();
        }

        private static string FormatKind(F87ProWiredMatrixValueKind kind)
        {
            switch (kind)
            {
                case F87ProWiredMatrixValueKind.Empty:
                    return "空值";
                case F87ProWiredMatrixValueKind.Keyboard:
                    return "键盘";
                case F87ProWiredMatrixValueKind.Mouse:
                    return "鼠标";
                case F87ProWiredMatrixValueKind.Multimedia:
                    return "多媒体";
                case F87ProWiredMatrixValueKind.Macro:
                    return "宏引用";
                case F87ProWiredMatrixValueKind.BuiltIn:
                    return "内置功能";
                case F87ProWiredMatrixValueKind.Lighting:
                    return "灯光控制";
                case F87ProWiredMatrixValueKind.Fn:
                    return "Fn";
                default:
                    return "未知原始值";
            }
        }

        private static string FormatEmptyMeaning(
            F87ProWiredMatrixEmptyMeaning meaning)
        {
            switch (meaning)
            {
                case F87ProWiredMatrixEmptyMeaning.InheritDefault:
                    return "继承默认层（候选）";
                case F87ProWiredMatrixEmptyMeaning.NoFunction:
                    return "无功能";
                case F87ProWiredMatrixEmptyMeaning.Unverified:
                    return "语义未核实";
                default:
                    return "非空";
            }
        }

        private static TextBlock CreateRawValue(string label, byte value)
        {
            return CreateRawValue(label, value, null);
        }

        private static TextBlock CreateRawValue(
            string label,
            byte value,
            byte? second)
        {
            string text = label + "  ·  " +
                (second.HasValue
                    ? ToHex(value, second.Value)
                    : "0x" + value.ToString("X2", CultureInfo.InvariantCulture));
            return new TextBlock
            {
                Text = text,
                FontSize = 14,
                Foreground = TextBrush,
                Margin = new Thickness(0, 0, 0, 8)
            };
        }

        private static string ToHex(byte[] data)
        {
            if (data == null)
            {
                return String.Empty;
            }

            string[] values = new string[data.Length];
            for (int index = 0; index < data.Length; index++)
            {
                values[index] = data[index].ToString(
                    "X2",
                    CultureInfo.InvariantCulture);
            }
            return String.Join(" ", values);
        }

        private static string ToHex(byte first, byte second)
        {
            return String.Format(
                CultureInfo.InvariantCulture,
                "{0:X2} {1:X2}",
                first,
                second);
        }

        private static Brush GetContrastBrush(byte red, byte green, byte blue)
        {
            double luminance =
                (0.299 * red) + (0.587 * green) + (0.114 * blue);
            return luminance > 150 ? Brushes.Black : Brushes.White;
        }

        private static SolidColorBrush Brush(string color)
        {
            return new SolidColorBrush(
                (Color)ColorConverter.ConvertFromString(color));
        }

        private sealed class MatrixRow
        {
            public int Slot { get; set; }
            public string KeyLabel { get; set; }
            public string Kind { get; set; }
            public string DecodingState { get; set; }
            public string Description { get; set; }
            public string RawHex { get; set; }
            public string EmptyMeaning { get; set; }
        }
    }
}
