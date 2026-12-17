using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using PulseDrive.Core.Devices.Aula;

namespace PulseDrive.App
{
    internal sealed class F87ProOfficialFeatureCatalogWindow : Window
    {
        private static readonly Brush TextBrush = Brush("#1E2924");
        private static readonly Brush MutedBrush = Brush("#66736C");
        private static readonly Brush CatalogBorderBrush = Brush("#DCE4DF");
        private static readonly Brush WarningBrush = Brush("#9A5C13");

        internal F87ProOfficialFeatureCatalogWindow()
        {
            Title = "F87 Pro 官方能力目录";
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

            StackPanel heading = new StackPanel { Margin = new Thickness(0, 0, 0, 10) };
            heading.Children.Add(new TextBlock
            {
                Text = "F87 Pro 官方能力目录",
                FontSize = 20,
                FontWeight = FontWeights.SemiBold,
                Foreground = TextBrush
            });
            heading.Children.Add(new TextBlock
            {
                Text = "官方 Text.xml / KB.ini 已确认的范围与当前复刻边界",
                FontSize = 12,
                Foreground = MutedBrush,
                Margin = new Thickness(0, 3, 0, 0)
            });
            Grid.SetRow(heading, 0);
            root.Children.Add(heading);

            TextBlock warning = new TextBlock
            {
                Text = "这是只读能力目录，不是设备当前状态。只有明确标为主机功能的项目会在本机执行；待协议、高风险或待真机项目不会因为出现在目录中而开放写入。",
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
            AutomationProperties.SetName(list, "F87 Pro 官方能力目录");
            ScrollViewer.SetHorizontalScrollBarVisibility(list, ScrollBarVisibility.Auto);
            GridView view = new GridView();
            view.Columns.Add(Column("序号", "Index", 52));
            view.Columns.Add(Column("分组", "Group", 72));
            view.Columns.Add(Column("官方能力", "Name", 210));
            view.Columns.Add(Column("连接方式", "Connection", 112));
            view.Columns.Add(Column("当前状态", "Status", 130));
            view.Columns.Add(Column("证据与边界", "Evidence", 520));
            list.View = view;
            foreach (F87ProOfficialFeature feature in
                F87ProOfficialFeatureCatalog.All)
            {
                list.Items.Add(new FeatureRow(feature));
            }
            Grid.SetRow(list, 2);
            root.Children.Add(list);

            TextBlock footer = new TextBlock
            {
                Text = "来源：本机 AULA F87 PRO 官方 Text\\sc\\text.xml、Dev\\kb\\F87PRO\\KB.ini 与已记录的协议证据。静态 UI 资源不能单独证明设备报文兼容性。",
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

        private sealed class FeatureRow
        {
            internal FeatureRow(F87ProOfficialFeature feature)
            {
                Index = feature.Index.ToString();
                Group = feature.Group;
                Name = feature.Name;
                Connection = feature.Connection;
                Status = feature.Status;
                Evidence = feature.Evidence;
            }

            public string Index { get; private set; }
            public string Group { get; private set; }
            public string Name { get; private set; }
            public string Connection { get; private set; }
            public string Status { get; private set; }
            public string Evidence { get; private set; }
        }

        private static Brush Brush(string value)
        {
            return new SolidColorBrush(
                (Color)ColorConverter.ConvertFromString(value));
        }
    }
}
