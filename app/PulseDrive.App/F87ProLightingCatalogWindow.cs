using System;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using PulseDrive.Core.Devices.Aula;

namespace PulseDrive.App
{
    internal sealed class F87ProLightingCatalogWindow : Window
    {
        private static readonly Brush TextBrush = Brush("#1E2924");
        private static readonly Brush MutedBrush = Brush("#66736C");
        private static readonly Brush CatalogBorderBrush = Brush("#DCE4DF");
        private static readonly Brush WarningBrush = Brush("#9A5C13");
        private static readonly Brush WhiteBrush = Brushes.White;

        internal F87ProLightingCatalogWindow()
        {
            Title = "F87 Pro 官方灯效目录";
            Width = 1040;
            Height = 610;
            MinWidth = 900;
            MinHeight = 460;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            Background = Brush("#F3F6F4");
            Foreground = TextBrush;
            FontFamily = new FontFamily("Segoe UI");

            Grid root = new Grid { Margin = new Thickness(22) };
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            Content = root;

            StackPanel heading = new StackPanel { Margin = new Thickness(0, 0, 0, 10) };
            heading.Children.Add(new TextBlock
            {
                Text = "F87 Pro 官方灯效目录",
                FontSize = 20,
                FontWeight = FontWeights.SemiBold,
                Foreground = TextBrush
            });
            heading.Children.Add(new TextBlock
            {
                Text = "官方 text.xml 与 KB.ini 的只读对照 · LedOpt1..20",
                FontSize = 12,
                Foreground = MutedBrush,
                Margin = new Thickness(0, 3, 0, 0)
            });
            Grid.SetRow(heading, 0);
            root.Children.Add(heading);

            TextBlock warning = new TextBlock
            {
                Text = "这是官方静态目录，不是设备当前状态。hw/effect 等列与当前无线帧字段的对应关系尚未证实；此窗口不会读取或写入键盘。",
                FontSize = 12,
                Foreground = WarningBrush,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 12)
            };
            Grid.SetRow(warning, 1);
            root.Children.Add(warning);

            ListView list = new ListView
            {
                Background = WhiteBrush,
                BorderBrush = CatalogBorderBrush,
                BorderThickness = new Thickness(1),
                HorizontalContentAlignment = HorizontalAlignment.Stretch
            };
            AutomationProperties.SetName(list, "F87 Pro 官方灯效目录");
            ScrollViewer.SetHorizontalScrollBarVisibility(list, ScrollBarVisibility.Auto);
            GridView view = new GridView();
            view.Columns.Add(Column("序号", "Index", 52));
            view.Columns.Add(Column("官方名称", "Name", 150));
            view.Columns.Add(Column("hw", "HardwareId", 56));
            view.Columns.Add(Column("effect", "EffectId", 64));
            view.Columns.Add(Column("speed", "Speed", 62));
            view.Columns.Add(Column("light", "Light", 62));
            view.Columns.Add(Column("direct", "Direct", 62));
            view.Columns.Add(Column("random", "Random", 62));
            view.Columns.Add(Column("color", "Color", 62));
            view.Columns.Add(Column("目录标记", "Kind", 130));
            list.View = view;
            foreach (F87ProOfficialLightingOption option in
                F87ProOfficialLightingCatalog.All)
            {
                list.Items.Add(new LightingRow(option));
            }
            Grid.SetRow(list, 2);
            root.Children.Add(list);

            TextBlock footer = new TextBlock
            {
                Text = "字段按官方 KB.ini 注释顺序 hw / effect / speed / light / direct / random / color 展示；数值不等于已验证的设备报文。",
                FontSize = 11,
                Foreground = MutedBrush,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 10, 0, 0)
            };
            Grid.SetRow(footer, 3);
            root.Children.Add(footer);
        }

        private static GridViewColumn Column(
            string header,
            string propertyName,
            double width)
        {
            return new GridViewColumn
            {
                Header = header,
                DisplayMemberBinding = new Binding(propertyName),
                Width = width
            };
        }

        private sealed class LightingRow
        {
            internal LightingRow(F87ProOfficialLightingOption option)
            {
                Index = option.Index.ToString(CultureInfo.InvariantCulture);
                Name = option.Name;
                HardwareId = option.HardwareId.ToString(CultureInfo.InvariantCulture);
                EffectId = option.EffectId.ToString(CultureInfo.InvariantCulture);
                Speed = option.Speed.ToString(CultureInfo.InvariantCulture);
                Light = option.Light.ToString(CultureInfo.InvariantCulture);
                Direct = option.Direct.ToString(CultureInfo.InvariantCulture);
                Random = option.Random.ToString(CultureInfo.InvariantCulture);
                Color = option.Color.ToString(CultureInfo.InvariantCulture);
                Kind = option.IsCustom
                    ? "自定义（目录）"
                    : option.IsDisabled ? "关闭（目录）" : "官方效果";
            }

            public string Index { get; private set; }
            public string Name { get; private set; }
            public string HardwareId { get; private set; }
            public string EffectId { get; private set; }
            public string Speed { get; private set; }
            public string Light { get; private set; }
            public string Direct { get; private set; }
            public string Random { get; private set; }
            public string Color { get; private set; }
            public string Kind { get; private set; }
        }

        private static Brush Brush(string value)
        {
            return new SolidColorBrush(
                (Color)ColorConverter.ConvertFromString(value));
        }
    }
}
