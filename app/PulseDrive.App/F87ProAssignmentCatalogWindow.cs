using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using PulseDrive.Core.Devices.Aula;

namespace PulseDrive.App
{
    internal sealed class F87ProAssignmentCatalogWindow : Window
    {
        private static readonly Brush TextBrush = AulaF87Theme.Text;
        private static readonly Brush MutedBrush = AulaF87Theme.Muted;
        private static readonly Brush CatalogBorderBrush = AulaF87Theme.Line;
        private static readonly Brush WarningBrush = DriverTheme.Warning;

        private readonly IList<F87ProOfficialAssignment> _entries;
        private readonly ListView _list;
        private readonly TextBox _search;
        private readonly ComboBox _groupFilter;
        private readonly TextBlock _resultCount;

        internal F87ProAssignmentCatalogWindow()
        {
            _entries = F87ProOfficialAssignmentCatalog.All;
            Title = "F87 Pro 官方键位指派目录";
            Width = 1120;
            Height = 650;
            MinWidth = 900;
            MinHeight = 460;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            AulaF87Theme.Apply(this);

            Grid root = new Grid { Margin = new Thickness(16) };
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            Content = root;

            StackPanel heading = new StackPanel();
            heading.Children.Add(new TextBlock
            {
                Text = "F87 Pro 官方键位指派目录",
                FontSize = 16,
                FontWeight = FontWeights.SemiBold,
                Foreground = TextBrush
            });
            heading.Children.Add(new TextBlock
            {
                Text = "官方键位指派分类与 skins 素材文件名的只读对照",
                FontSize = 11,
                Foreground = MutedBrush,
                Margin = new Thickness(0, 3, 0, 0)
            });
            Border headingBand = new Border
            {
                BorderBrush = CatalogBorderBrush,
                BorderThickness = new Thickness(0, 0, 0, 1),
                Padding = new Thickness(0, 0, 0, 10),
                Margin = new Thickness(0, 0, 0, 12),
                Child = heading
            };
            Grid.SetRow(headingBand, 0);
            root.Children.Add(headingBand);

            Grid filters = new Grid
            {
                Margin = new Thickness(0, 0, 0, 10)
            };
            filters.ColumnDefinitions.Add(
                new ColumnDefinition { Width = new GridLength(280) });
            filters.ColumnDefinitions.Add(
                new ColumnDefinition { Width = new GridLength(150) });
            filters.ColumnDefinitions.Add(
                new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            filters.ColumnDefinitions.Add(
                new ColumnDefinition { Width = GridLength.Auto });

            _search = new TextBox
            {
                Height = 32,
                MinHeight = 0,
                Padding = new Thickness(8, 0, 8, 0),
                VerticalContentAlignment = VerticalAlignment.Center,
                ToolTip = "按官方名称、分组、素材路径或证据关键词筛选"
            };
            AutomationProperties.SetName(_search, "搜索官方键位指派");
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

            _groupFilter = new ComboBox
            {
                Margin = new Thickness(8, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
                ToolTip = "按官方指派类别或素材分组筛选"
            };
            AutomationProperties.SetName(_groupFilter, "按分组筛选");
            _groupFilter.Items.Add("全部");
            IList<string> groups = GetGroups();
            for (int index = 0; index < groups.Count; index++)
            {
                _groupFilter.Items.Add(groups[index]);
            }
            _groupFilter.SelectedIndex = 0;
            _groupFilter.SelectionChanged += delegate { RefreshList(); };
            Grid.SetColumn(_groupFilter, 1);
            filters.Children.Add(_groupFilter);

            _resultCount = new TextBlock
            {
                VerticalAlignment = VerticalAlignment.Center,
                Foreground = MutedBrush,
                FontSize = 12,
                Margin = new Thickness(12, 0, 0, 0)
            };
            AutomationProperties.SetName(_resultCount, "官方键位指派筛选结果");
            Grid.SetColumn(_resultCount, 2);
            filters.Children.Add(_resultCount);

            Button clearFilters = new Button
            {
                Content = "清除筛选",
                Height = 26,
                MinHeight = 0,
                Padding = new Thickness(12, 0, 12, 0),
                FontSize = 12,
                VerticalAlignment = VerticalAlignment.Center,
                ToolTip = "清空关键词并恢复显示全部官方指派"
            };
            AutomationProperties.SetName(clearFilters, "清除筛选");
            clearFilters.Click += delegate
            {
                _search.Clear();
                _groupFilter.SelectedIndex = 0;
            };
            Grid.SetColumn(clearFilters, 3);
            filters.Children.Add(clearFilters);
            Grid.SetRow(filters, 1);
            root.Children.Add(filters);

            TextBlock warning = new TextBlock
            {
                Text = "这里只展示官方文案和素材证据，不执行键位映射、不采集输入、不发送 HID。素材文件名不能单独证明设备命令、按键值或系统动作语义。",
                FontSize = 12,
                Foreground = WarningBrush,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 12)
            };
            Grid.SetRow(warning, 2);
            root.Children.Add(warning);

            _list = new ListView
            {
                Background = AulaF87Theme.Fill,
                BorderBrush = CatalogBorderBrush,
                BorderThickness = new Thickness(1),
                HorizontalContentAlignment = HorizontalAlignment.Stretch
            };
            AutomationProperties.SetName(_list, "F87 Pro 官方键位指派目录");
            ScrollViewer.SetHorizontalScrollBarVisibility(_list, ScrollBarVisibility.Auto);
            GridView view = new GridView();
            view.Columns.Add(Column("序号", "Index", 52));
            view.Columns.Add(Column("分组", "Group", 100));
            view.Columns.Add(Column("官方名称 / 素材名", "Name", 190));
            view.Columns.Add(Column("素材路径", "AssetPath", 330));
            view.Columns.Add(Column("证据边界", "Evidence", 430));
            _list.View = view;
            Grid.SetRow(_list, 3);
            root.Children.Add(_list);

            TextBlock footer = new TextBlock
            {
                Text = "分类来自官方 Text\\sc\\text.xml；素材路径来自官方 skins\\fun55x55 清单。当前设备键位映射、宏绑定和高级动作协议仍待目标连接模式证据。",
                FontSize = 11,
                Foreground = MutedBrush,
                TextWrapping = TextWrapping.Wrap
            };
            Border footerBand = new Border
            {
                BorderBrush = CatalogBorderBrush,
                BorderThickness = new Thickness(0, 1, 0, 0),
                Padding = new Thickness(0, 10, 0, 0),
                Margin = new Thickness(0, 10, 0, 0),
                Child = footer
            };
            Grid.SetRow(footerBand, 4);
            root.Children.Add(footerBand);

            RefreshList();
        }

        private IList<string> GetGroups()
        {
            List<string> groups = new List<string>();
            for (int index = 0; index < _entries.Count; index++)
            {
                string group = _entries[index].Group;
                if (!groups.Contains(group))
                {
                    groups.Add(group);
                }
            }
            return groups;
        }

        private void RefreshList()
        {
            if (_list == null || _search == null || _groupFilter == null)
            {
                return;
            }

            string query = _search.Text == null
                ? String.Empty
                : _search.Text.Trim();
            string group = _groupFilter.SelectedIndex <= 0
                ? String.Empty
                : _groupFilter.SelectedItem as string;
            int visible = 0;
            _list.Items.Clear();
            for (int index = 0; index < _entries.Count; index++)
            {
                F87ProOfficialAssignment entry = _entries[index];
                if (!String.IsNullOrEmpty(group) &&
                    !String.Equals(entry.Group, group, StringComparison.Ordinal))
                {
                    continue;
                }
                if (!Matches(entry, query))
                {
                    continue;
                }

                _list.Items.Add(new AssignmentRow(entry));
                visible++;
            }

            _resultCount.Text = String.Format(
                "显示 {0} / {1} 项",
                visible,
                _entries.Count);
        }

        private static bool Matches(
            F87ProOfficialAssignment entry,
            string query)
        {
            if (String.IsNullOrEmpty(query))
            {
                return true;
            }

            return Contains(entry.Index.ToString(), query) ||
                Contains(entry.Group, query) ||
                Contains(entry.Name, query) ||
                Contains(entry.AssetPath, query) ||
                Contains(entry.Evidence, query);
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
