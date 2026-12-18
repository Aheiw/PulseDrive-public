using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using PulseDrive.Core.Devices.Atk;

namespace PulseDrive.App
{
    internal sealed class AtkOfficialFeatureCatalogWindow : Window
    {
        private static readonly Brush TextBrush = Brush("#1E2924");
        private static readonly Brush MutedBrush = Brush("#66736C");
        private static readonly Brush CatalogBorderBrush = Brush("#DCE4DF");
        private static readonly Brush WarningBrush = Brush("#9A5C13");

        private readonly IList<DragonflyR1SeOfficialFeature> _features;
        private readonly ListView _list;
        private readonly TextBox _search;
        private readonly ComboBox _groupFilter;
        private readonly ComboBox _statusFilter;
        private readonly TextBlock _resultCount;
        private GridViewColumn _evidenceColumn;

        internal AtkOfficialFeatureCatalogWindow()
        {
            _features = DragonflyR1SeOfficialFeatureCatalog.All;
            Title = "ATK R1 SE 官方能力目录";
            Width = 1140;
            Height = 650;
            MinWidth = 920;
            MinHeight = 460;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            Background = Brush("#F3F6F4");
            Foreground = TextBrush;
            FontFamily = new FontFamily("Segoe UI");

            Grid root = new Grid { Margin = new Thickness(22) };
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            Content = root;

            Grid headingRow = new Grid
            {
                Margin = new Thickness(0, 0, 0, 10)
            };
            headingRow.ColumnDefinitions.Add(
                new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            headingRow.ColumnDefinitions.Add(
                new ColumnDefinition { Width = GridLength.Auto });
            StackPanel heading = new StackPanel();
            heading.Children.Add(new TextBlock
            {
                Text = "ATK R1 SE 官方能力目录",
                FontSize = 20,
                FontWeight = FontWeights.SemiBold,
                Foreground = TextBrush
            });
            heading.Children.Add(new TextBlock
            {
                Text = "官方 HUB 静态证据、当前主机实现与目标设备验证边界",
                FontSize = 12,
                Foreground = MutedBrush,
                Margin = new Thickness(0, 3, 0, 0)
            });
            Grid.SetColumn(heading, 0);
            headingRow.Children.Add(heading);

            Button commandEvidenceButton = new Button
            {
                Content = "命令证据目录",
                Height = 32,
                Padding = new Thickness(12, 4, 12, 4),
                Margin = new Thickness(12, 2, 0, 0),
                Background = Brushes.White,
                Foreground = Brush("#16845B"),
                BorderBrush = CatalogBorderBrush,
                BorderThickness = new Thickness(1),
                ToolTip = "查看官方命令和候选帧边界；只读，不发送 HID"
            };
            AutomationProperties.SetName(commandEvidenceButton, "打开 ATK 命令证据目录");
            commandEvidenceButton.Click += delegate
            {
                AtkCommandEvidenceCatalogWindow window =
                    new AtkCommandEvidenceCatalogWindow
                    {
                        Owner = this
                    };
                window.ShowDialog();
            };
            Grid.SetColumn(commandEvidenceButton, 1);
            headingRow.Children.Add(commandEvidenceButton);
            Grid.SetRow(headingRow, 0);
            root.Children.Add(headingRow);

            Grid filters = new Grid
            {
                Margin = new Thickness(0, 0, 0, 10)
            };
            filters.ColumnDefinitions.Add(
                new ColumnDefinition { Width = new GridLength(280) });
            filters.ColumnDefinitions.Add(
                new ColumnDefinition { Width = new GridLength(150) });
            filters.ColumnDefinitions.Add(
                new ColumnDefinition { Width = new GridLength(170) });
            filters.ColumnDefinitions.Add(
                new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            filters.ColumnDefinitions.Add(
                new ColumnDefinition { Width = GridLength.Auto });

            _search = new TextBox
            {
                Height = 32,
                Padding = new Thickness(8, 5, 8, 5),
                ToolTip = "按能力、分组、连接方式、状态或证据关键词筛选"
            };
            AutomationProperties.SetName(_search, "搜索 ATK 官方能力");
            _search.TextChanged += delegate { RefreshList(); };
            _search.PreviewKeyDown += delegate(object sender, KeyEventArgs args)
            {
                if (args.Key == Key.Escape && _search.Text.Length > 0)
                {
                    _search.Clear();
                    args.Handled = true;
                }
            };
            Grid.SetColumn(_search, 0);
            filters.Children.Add(_search);

            _groupFilter = CreateFilter("按分组筛选", GetGroups());
            _groupFilter.SelectionChanged += delegate { RefreshList(); };
            Grid.SetColumn(_groupFilter, 1);
            filters.Children.Add(_groupFilter);

            _statusFilter = CreateFilter("按状态筛选", GetStatuses());
            _statusFilter.SelectionChanged += delegate { RefreshList(); };
            Grid.SetColumn(_statusFilter, 2);
            filters.Children.Add(_statusFilter);

            _resultCount = new TextBlock
            {
                VerticalAlignment = VerticalAlignment.Center,
                Foreground = MutedBrush,
                FontSize = 12,
                Margin = new Thickness(12, 0, 0, 0)
            };
            AutomationProperties.SetName(_resultCount, "ATK 官方能力筛选结果");
            Grid.SetColumn(_resultCount, 3);
            filters.Children.Add(_resultCount);

            Button clearFilters = new Button
            {
                Content = "清除筛选",
                Height = 32,
                Padding = new Thickness(12, 4, 12, 4),
                Background = Brushes.White,
                Foreground = Brush("#16845B"),
                BorderBrush = CatalogBorderBrush,
                BorderThickness = new Thickness(1),
                ToolTip = "清空关键词并恢复显示全部 ATK 官方能力"
            };
            clearFilters.Click += delegate
            {
                _search.Clear();
                _groupFilter.SelectedIndex = 0;
                _statusFilter.SelectedIndex = 0;
            };
            Grid.SetColumn(clearFilters, 4);
            filters.Children.Add(clearFilters);
            Grid.SetRow(filters, 1);
            root.Children.Add(filters);

            TextBlock warning = new TextBlock
            {
                Text = "这是只读能力目录，不是设备当前状态。待协议、待真机和高风险项目不会因为出现在目录中而开放写入；FF04 WebHID 筛选也不等同于 Windows FF02 端点映射。",
                FontSize = 12,
                Foreground = WarningBrush,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 12)
            };
            Grid.SetRow(warning, 2);
            root.Children.Add(warning);

            _list = new ListView
            {
                Background = Brushes.White,
                BorderBrush = CatalogBorderBrush,
                BorderThickness = new Thickness(1),
                HorizontalContentAlignment = HorizontalAlignment.Stretch
            };
            AutomationProperties.SetName(_list, "ATK R1 SE 官方能力目录");
            ScrollViewer.SetHorizontalScrollBarVisibility(_list, ScrollBarVisibility.Auto);
            GridView view = new GridView();
            view.Columns.Add(Column("序号", "Index", 52));
            view.Columns.Add(Column("分组", "Group", 72));
            view.Columns.Add(Column("官方能力", "Name", 210));
            view.Columns.Add(Column("连接方式", "Connection", 128));
            view.Columns.Add(Column("当前状态", "Status", 132));
            _evidenceColumn = EvidenceColumn(520);
            view.Columns.Add(_evidenceColumn);
            _list.View = view;
            _list.SizeChanged += delegate { UpdateEvidenceColumnWidth(); };
            Loaded += delegate { UpdateEvidenceColumnWidth(); };
            Grid.SetRow(_list, 3);
            root.Children.Add(_list);

            TextBlock footer = new TextBlock
            {
                Text = "来源：ATK HUB 官方脚本静态证据（2026-12-18 核查）与 PulseDrive 离线验证。静态代码和合成帧测试不能替代目标鼠标真机回包。",
                FontSize = 11,
                Foreground = MutedBrush,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 10, 0, 0)
            };
            Grid.SetRow(footer, 4);
            root.Children.Add(footer);

            RefreshList();
        }

        private ComboBox CreateFilter(string toolTip, IList<string> values)
        {
            ComboBox filter = new ComboBox
            {
                Height = 32,
                Margin = new Thickness(8, 0, 0, 0),
                ToolTip = toolTip
            };
            AutomationProperties.SetName(filter, toolTip);
            filter.Items.Add("全部");
            for (int index = 0; index < values.Count; index++)
            {
                filter.Items.Add(values[index]);
            }
            filter.SelectedIndex = 0;
            return filter;
        }

        private IList<string> GetGroups()
        {
            List<string> values = new List<string>();
            for (int index = 0; index < _features.Count; index++)
            {
                string value = _features[index].Group;
                if (!values.Contains(value))
                {
                    values.Add(value);
                }
            }
            return values;
        }

        private IList<string> GetStatuses()
        {
            List<string> values = new List<string>();
            for (int index = 0; index < _features.Count; index++)
            {
                string value = _features[index].Status;
                if (!values.Contains(value))
                {
                    values.Add(value);
                }
            }
            return values;
        }

        private void RefreshList()
        {
            if (_list == null || _search == null ||
                _groupFilter == null || _statusFilter == null)
            {
                return;
            }

            string query = _search.Text == null
                ? String.Empty
                : _search.Text.Trim();
            string group = _groupFilter.SelectedIndex <= 0
                ? String.Empty
                : _groupFilter.SelectedItem as string;
            string status = _statusFilter.SelectedIndex <= 0
                ? String.Empty
                : _statusFilter.SelectedItem as string;
            int visible = 0;
            _list.Items.Clear();
            for (int index = 0; index < _features.Count; index++)
            {
                DragonflyR1SeOfficialFeature feature = _features[index];
                if (!String.IsNullOrEmpty(group) &&
                    !String.Equals(feature.Group, group, StringComparison.Ordinal))
                {
                    continue;
                }
                if (!String.IsNullOrEmpty(status) &&
                    !String.Equals(feature.Status, status, StringComparison.Ordinal))
                {
                    continue;
                }
                if (!Matches(feature, query))
                {
                    continue;
                }

                _list.Items.Add(new FeatureRow(feature));
                visible++;
            }
            _resultCount.Text = String.Format(
                "显示 {0} / {1} 项",
                visible,
                _features.Count);
        }

        private static bool Matches(
            DragonflyR1SeOfficialFeature feature,
            string query)
        {
            if (String.IsNullOrEmpty(query))
            {
                return true;
            }

            return Contains(feature.Index.ToString(), query) ||
                Contains(feature.Group, query) ||
                Contains(feature.Name, query) ||
                Contains(feature.Connection, query) ||
                Contains(feature.Status, query) ||
                Contains(feature.Evidence, query);
        }

        private static bool Contains(string value, string query)
        {
            return value != null &&
                value.IndexOf(query, StringComparison.CurrentCultureIgnoreCase) >= 0;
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

        private static GridViewColumn EvidenceColumn(double width)
        {
            FrameworkElementFactory text = new FrameworkElementFactory(typeof(TextBlock));
            text.SetBinding(TextBlock.TextProperty, new Binding("Evidence"));
            text.SetBinding(FrameworkElement.ToolTipProperty, new Binding("Evidence"));
            text.SetValue(TextBlock.TextWrappingProperty, TextWrapping.Wrap);
            text.SetValue(TextBlock.TextTrimmingProperty, TextTrimming.CharacterEllipsis);
            text.SetValue(FrameworkElement.MaxHeightProperty, 80.0);

            return new GridViewColumn
            {
                Header = "证据与边界",
                CellTemplate = new DataTemplate(typeof(FeatureRow))
                {
                    VisualTree = text
                },
                Width = width
            };
        }

        private void UpdateEvidenceColumnWidth()
        {
            if (_evidenceColumn == null || _list.ActualWidth <= 0)
            {
                return;
            }

            const double fixedColumnsWidth = 52 + 72 + 210 + 128 + 132;
            _evidenceColumn.Width = Math.Max(
                220,
                _list.ActualWidth - fixedColumnsWidth - 24);
        }

        private sealed class FeatureRow
        {
            internal FeatureRow(DragonflyR1SeOfficialFeature feature)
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
