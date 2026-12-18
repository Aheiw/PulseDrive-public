using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using PulseDrive.Core.Devices.Atk;

namespace PulseDrive.App
{
    internal sealed class AtkCommandEvidenceCatalogWindow : Window
    {
        private static readonly Brush TextBrush = Brush("#1E2924");
        private static readonly Brush MutedBrush = Brush("#66736C");
        private static readonly Brush CatalogBorderBrush = Brush("#DCE4DF");
        private static readonly Brush WarningBrush = Brush("#9A5C13");
        private static readonly Brush WhiteBrush = Brushes.White;

        private readonly IList<DragonflyR1SeCommandEvidence> _commands;
        private readonly ListView _list;
        private readonly TextBox _search;
        private readonly ComboBox _directionFilter;
        private readonly ComboBox _statusFilter;
        private readonly TextBlock _resultCount;

        internal AtkCommandEvidenceCatalogWindow()
        {
            _commands = DragonflyR1SeCommandEvidenceCatalog.All;
            Title = "ATK R1 SE 命令证据目录";
            Width = 1240;
            Height = 680;
            MinWidth = 980;
            MinHeight = 480;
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

            StackPanel heading = new StackPanel
            {
                Margin = new Thickness(0, 0, 0, 10)
            };
            heading.Children.Add(new TextBlock
            {
                Text = "ATK R1 SE 命令证据目录",
                FontSize = 20,
                FontWeight = FontWeights.SemiBold,
                Foreground = TextBrush
            });
            heading.Children.Add(new TextBlock
            {
                Text = "官方静态命令、候选帧边界和当前安全闸门",
                FontSize = 12,
                Foreground = MutedBrush,
                Margin = new Thickness(0, 3, 0, 0)
            });
            Grid.SetRow(heading, 0);
            root.Children.Add(heading);

            Grid filters = new Grid
            {
                Margin = new Thickness(0, 0, 0, 10)
            };
            filters.ColumnDefinitions.Add(
                new ColumnDefinition { Width = new GridLength(270) });
            filters.ColumnDefinitions.Add(
                new ColumnDefinition { Width = new GridLength(120) });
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
                ToolTip = "按命令号、名称、来源、帧、状态或证据关键词筛选"
            };
            AutomationProperties.SetName(_search, "搜索 ATK 命令证据");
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

            _directionFilter = CreateFilter("按方向筛选", GetDirections());
            _directionFilter.SelectionChanged += delegate { RefreshList(); };
            Grid.SetColumn(_directionFilter, 1);
            filters.Children.Add(_directionFilter);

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
            AutomationProperties.SetName(_resultCount, "ATK 命令证据筛选结果");
            Grid.SetColumn(_resultCount, 3);
            filters.Children.Add(_resultCount);

            Button clearFilters = new Button
            {
                Content = "清除筛选",
                Height = 32,
                Padding = new Thickness(12, 4, 12, 4),
                Background = WhiteBrush,
                Foreground = Brush("#16845B"),
                BorderBrush = CatalogBorderBrush,
                BorderThickness = new Thickness(1),
                ToolTip = "清空关键词并恢复显示全部命令证据"
            };
            clearFilters.Click += delegate
            {
                _search.Clear();
                _directionFilter.SelectedIndex = 0;
                _statusFilter.SelectedIndex = 0;
            };
            Grid.SetColumn(clearFilters, 4);
            filters.Children.Add(clearFilters);
            Grid.SetRow(filters, 1);
            root.Children.Add(filters);

            TextBlock warning = new TextBlock
            {
                Text = "这里只展示证据元数据，不会发送命令。出现“官方静态”不等于目标 R1 SE 的接口映射、响应或写入恢复路径已经验证；写入项保持禁用。",
                FontSize = 12,
                Foreground = WarningBrush,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 12)
            };
            Grid.SetRow(warning, 2);
            root.Children.Add(warning);

            _list = new ListView
            {
                Background = WhiteBrush,
                BorderBrush = CatalogBorderBrush,
                BorderThickness = new Thickness(1),
                HorizontalContentAlignment = HorizontalAlignment.Stretch
            };
            AutomationProperties.SetName(_list, "ATK R1 SE 命令证据目录");
            ScrollViewer.SetHorizontalScrollBarVisibility(_list, ScrollBarVisibility.Auto);
            GridView view = new GridView();
            view.Columns.Add(Column("命令", "Command", 70));
            view.Columns.Add(Column("名称", "Name", 190));
            view.Columns.Add(Column("来源", "Source", 170));
            view.Columns.Add(Column("方向", "Direction", 58));
            view.Columns.Add(Column("候选帧", "Frame", 220));
            view.Columns.Add(Column("当前状态", "Status", 145));
            view.Columns.Add(Column("证据边界", "Evidence", 430));
            _list.View = view;
            Grid.SetRow(_list, 3);
            root.Children.Add(_list);

            TextBlock footer = new TextBlock
            {
                Text = "目录来源：ATK HUB 官方静态资源、旧版 Compx 候选和 PulseDrive 离线夹具；具体命令仍需目标设备回包和恢复验证。",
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

        private IList<string> GetDirections()
        {
            List<string> values = new List<string>();
            for (int index = 0; index < _commands.Count; index++)
            {
                string value = _commands[index].Direction;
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
            for (int index = 0; index < _commands.Count; index++)
            {
                string value = _commands[index].Status;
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
                _directionFilter == null || _statusFilter == null)
            {
                return;
            }

            string query = _search.Text == null
                ? String.Empty
                : _search.Text.Trim();
            string direction = _directionFilter.SelectedIndex <= 0
                ? String.Empty
                : _directionFilter.SelectedItem as string;
            string status = _statusFilter.SelectedIndex <= 0
                ? String.Empty
                : _statusFilter.SelectedItem as string;
            int visible = 0;
            _list.Items.Clear();
            for (int index = 0; index < _commands.Count; index++)
            {
                DragonflyR1SeCommandEvidence command = _commands[index];
                if (!String.IsNullOrEmpty(direction) &&
                    !String.Equals(command.Direction, direction, StringComparison.Ordinal))
                {
                    continue;
                }
                if (!String.IsNullOrEmpty(status) &&
                    !String.Equals(command.Status, status, StringComparison.Ordinal))
                {
                    continue;
                }
                if (!Matches(command, query))
                {
                    continue;
                }

                _list.Items.Add(new CommandRow(command));
                visible++;
            }
            _resultCount.Text = String.Format(
                CultureInfo.CurrentCulture,
                "显示 {0} / {1} 项",
                visible,
                _commands.Count);
        }

        private static bool Matches(
            DragonflyR1SeCommandEvidence command,
            string query)
        {
            if (String.IsNullOrEmpty(query))
            {
                return true;
            }

            return Contains(command.Command, query) ||
                Contains(command.Name, query) ||
                Contains(command.Source, query) ||
                Contains(command.Direction, query) ||
                Contains(command.Frame, query) ||
                Contains(command.Status, query) ||
                Contains(command.Evidence, query);
        }

        private static bool Contains(int value, string query)
        {
            return value.ToString("X2", CultureInfo.InvariantCulture)
                .IndexOf(query, StringComparison.CurrentCultureIgnoreCase) >= 0 ||
                value.ToString(CultureInfo.InvariantCulture)
                    .IndexOf(query, StringComparison.CurrentCultureIgnoreCase) >= 0;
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

        private sealed class CommandRow
        {
            internal CommandRow(DragonflyR1SeCommandEvidence command)
            {
                Command = "0x" + command.Command.ToString(
                    "X2",
                    CultureInfo.InvariantCulture);
                Name = command.Name;
                Source = command.Source;
                Direction = command.Direction;
                Frame = command.Frame;
                Status = command.Status;
                Evidence = command.Evidence;
            }

            public string Command { get; private set; }
            public string Name { get; private set; }
            public string Source { get; private set; }
            public string Direction { get; private set; }
            public string Frame { get; private set; }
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
