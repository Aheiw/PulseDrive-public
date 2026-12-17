using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using PulseDrive.Core.Devices.Aula;

namespace PulseDrive.App
{
    internal sealed class F87ProAssignmentCatalogWindow : Window
    {
        private static readonly Brush TextBrush = Brush("#1E2924");
        private static readonly Brush MutedBrush = Brush("#66736C");
        private static readonly Brush CatalogBorderBrush = Brush("#DCE4DF");
        private static readonly Brush WarningBrush = Brush("#9A5C13");

        internal F87ProAssignmentCatalogWindow()
        {
            Title = "F87 Pro 官方键位指派目录";
            Width = 1120;
            Height = 650;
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

            StackPanel heading = new StackPanel
            {
                Margin = new Thickness(0, 0, 0, 10)
            };
            heading.Children.Add(new TextBlock
            {
                Text = "F87 Pro 官方键位指派目录",
                FontSize = 20,
                FontWeight = FontWeights.SemiBold,
                Foreground = TextBrush
            });
            heading.Children.Add(new TextBlock
            {
                Text = "官方键位指派分类与 skins 素材文件名的只读对照",
                FontSize = 12,
                Foreground = MutedBrush,
                Margin = new Thickness(0, 3, 0, 0)
            });
            Grid.SetRow(heading, 0);
            root.Children.Add(heading);

            TextBlock warning = new TextBlock
            {
                Text = "这里只展示官方文案和素材证据，不执行键位映射、不采集输入、不发送 HID。素材文件名不能单独证明设备命令、按键值或系统动作语义。",
                FontSize = 12,
                Foreground = WarningBrush,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 12)
            };
            Grid.SetRow(warning, 1);
            root.Children.Add(warning);

            ListView list = new ListView
            {
                Background = Brushes.White,
                BorderBrush = CatalogBorderBrush,
                BorderThickness = new Thickness(1),
                HorizontalContentAlignment = HorizontalAlignment.Stretch
            };
            AutomationProperties.SetName(list, "F87 Pro 官方键位指派目录");
            ScrollViewer.SetHorizontalScrollBarVisibility(list, ScrollBarVisibility.Auto);
            GridView view = new GridView();
            view.Columns.Add(Column("序号", "Index", 52));
            view.Columns.Add(Column("分组", "Group", 100));
            view.Columns.Add(Column("官方名称 / 素材名", "Name", 190));
            view.Columns.Add(Column("素材路径", "AssetPath", 330));
            view.Columns.Add(Column("证据边界", "Evidence", 430));
            list.View = view;
            foreach (F87ProOfficialAssignment entry in
                F87ProOfficialAssignmentCatalog.All)
            {
                list.Items.Add(new AssignmentRow(entry));
            }
            Grid.SetRow(list, 2);
            root.Children.Add(list);

            TextBlock footer = new TextBlock
            {
                Text = "分类来自官方 Text\\sc\\text.xml；素材路径来自官方 skins\\fun55x55 清单。当前设备键位映射、宏绑定和高级动作协议仍待目标连接模式证据。",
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

        private sealed class AssignmentRow
        {
            internal AssignmentRow(F87ProOfficialAssignment entry)
            {
                Index = entry.Index.ToString();
                Group = entry.Group;
                Name = entry.Name;
                AssetPath = entry.IsCategory ? "—" : entry.AssetPath;
                Evidence = entry.Evidence;
            }

            public string Index { get; private set; }
            public string Group { get; private set; }
            public string Name { get; private set; }
            public string AssetPath { get; private set; }
            public string Evidence { get; private set; }
        }

        private static Brush Brush(string value)
        {
            return new SolidColorBrush(
                (Color)ColorConverter.ConvertFromString(value));
        }
    }
}
