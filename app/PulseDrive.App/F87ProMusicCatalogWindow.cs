using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using PulseDrive.Core.Devices.Aula;

namespace PulseDrive.App
{
    internal sealed class F87ProMusicCatalogWindow : Window
    {
        private static readonly Brush TextBrush = Brush("#1E2924");
        private static readonly Brush MutedBrush = Brush("#66736C");
        private static readonly Brush CatalogBorderBrush = Brush("#CBD7D0");
        private static readonly Brush WhiteBrush = Brushes.White;

        private readonly IList<F87ProOfficialMusicMode> _modes;
        private readonly ListView _list;
        private readonly TextBox _search;
        private readonly TextBlock _resultCount;

        public F87ProMusicCatalogWindow()
        {
            _modes = F87ProOfficialMusicCatalog.All;
            Title = "F87 Pro 官方音乐灯效";
            Width = 720;
            Height = 560;
            MinWidth = 620;
            MinHeight = 440;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            Background = Brush("#F3F6F4");
            Foreground = TextBrush;
            FontFamily = new FontFamily("Segoe UI");

            Grid root = new Grid { Margin = new Thickness(24) };
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            Content = root;

            TextBlock title = new TextBlock
            {
                Text = "F87 Pro 官方音乐灯效",
                FontSize = 20,
                FontWeight = FontWeights.SemiBold,
                Foreground = TextBrush
            };
            Grid.SetRow(title, 0);
            root.Children.Add(title);

            TextBlock explanation = new TextBlock
            {
                Text = "目录来自官方 text.xml 的 tc_music 与 tc_music_mode 文案。这里仅核对模式名称和风格；当前不采集系统音频、不生成灯效帧，也不向键盘写入。",
                FontSize = 12,
                Foreground = MutedBrush,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 8, 0, 14)
            };
            Grid.SetRow(explanation, 1);
            root.Children.Add(explanation);

            Grid content = new Grid();
            content.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            content.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            content.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            Grid.SetRow(content, 2);
            root.Children.Add(content);

            Grid controls = new Grid
            {
                Margin = new Thickness(0, 0, 0, 10)
            };
            controls.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            controls.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(170) });
            controls.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(150) });
            controls.Children.Add(Label("官方控制项：音乐开关 · 单色/混色 · 增益系数 · 平滑"));
            Grid.SetColumn(controls.Children[0], 0);
            controls.Children.Add(Label("设备控制：待协议"));
            Grid.SetColumn(controls.Children[1], 1);
            controls.Children.Add(Label("音频采集：未启用"));
            Grid.SetColumn(controls.Children[2], 2);
            Grid.SetRow(controls, 0);
            content.Children.Add(controls);

            Grid filters = new Grid
            {
                Margin = new Thickness(0, 0, 0, 10)
            };
            filters.ColumnDefinitions.Add(
                new ColumnDefinition { Width = new GridLength(260) });
            filters.ColumnDefinitions.Add(
                new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            filters.ColumnDefinitions.Add(
                new ColumnDefinition { Width = GridLength.Auto });
            _search = new TextBox
            {
                Height = 32,
                Padding = new Thickness(8, 5, 8, 5),
                ToolTip = "按官方模式、风格或备注关键词筛选"
            };
            AutomationProperties.SetName(_search, "搜索官方音乐灯效");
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
            _resultCount = new TextBlock
            {
                VerticalAlignment = VerticalAlignment.Center,
                Foreground = MutedBrush,
                FontSize = 12,
                Margin = new Thickness(12, 0, 12, 0)
            };
            AutomationProperties.SetName(_resultCount, "官方音乐灯效筛选结果");
            Grid.SetColumn(_resultCount, 1);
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
                ToolTip = "清空关键词并恢复显示全部音乐灯效"
            };
            clearFilters.Click += delegate { _search.Clear(); };
            Grid.SetColumn(clearFilters, 2);
            filters.Children.Add(clearFilters);
            Grid.SetRow(filters, 1);
            content.Children.Add(filters);

            content.RowDefinitions[1].Height = GridLength.Auto;
            content.RowDefinitions[2].Height =
                new GridLength(1, GridUnitType.Star);

            _list = new ListView
            {
                Background = WhiteBrush,
                BorderBrush = CatalogBorderBrush,
                BorderThickness = new Thickness(1),
                HorizontalContentAlignment = HorizontalAlignment.Stretch
            };
            AutomationProperties.SetName(_list, "F87 Pro 官方音乐灯效目录");
            GridView view = new GridView();
            view.Columns.Add(Column("序号", "Index", 60));
            view.Columns.Add(Column("官方模式", "Name", 190));
            view.Columns.Add(Column("风格", "Style", 150));
            view.Columns.Add(Column("备注", "Note", 240));
            _list.View = view;
            Grid.SetRow(_list, 2);
            content.Children.Add(_list);

            TextBlock footer = new TextBlock
            {
                Text = "官方 UI 还提供“开启/关闭、单色/混色、增益系数和平滑”设置；这些字段的设备报文和音频算法尚未得到目标键盘的可复核证据。",
                FontSize = 11,
                Foreground = MutedBrush,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 10, 0, 0)
            };
            Grid.SetRow(footer, 3);
            content.Children.Add(footer);
            content.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            RefreshList();
        }

        private void RefreshList()
        {
            if (_list == null || _search == null)
            {
                return;
            }

            string query = _search.Text == null
                ? String.Empty
                : _search.Text.Trim();
            int visible = 0;
            _list.Items.Clear();
            for (int index = 0; index < _modes.Count; index++)
            {
                F87ProOfficialMusicMode mode = _modes[index];
                string note = mode.IsTest ? "官方测试入口" : "官方音乐模式";
                if (!Matches(mode, note, query))
                {
                    continue;
                }

                _list.Items.Add(new MusicRow
                {
                    Index = mode.Index,
                    Name = mode.Name,
                    Style = mode.Style,
                    Note = note
                });
                visible++;
            }

            _resultCount.Text = String.Format(
                "显示 {0} / {1} 项",
                visible,
                _modes.Count);
        }

        private static bool Matches(
            F87ProOfficialMusicMode mode,
            string note,
            string query)
        {
            if (String.IsNullOrEmpty(query))
            {
                return true;
            }

            return Contains(mode.Index.ToString(), query) ||
                Contains(mode.Name, query) ||
                Contains(mode.Style, query) ||
                Contains(note, query);
        }

        private static bool Contains(string value, string query)
        {
            return value != null &&
                value.IndexOf(query, StringComparison.CurrentCultureIgnoreCase) >= 0;
        }

        private static TextBlock Label(string text)
        {
            return new TextBlock
            {
                Text = text,
                FontSize = 11,
                Foreground = MutedBrush,
                TextWrapping = TextWrapping.Wrap,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 12, 0)
            };
        }

        private static GridViewColumn Column(
            string header,
            string binding,
            double width)
        {
            return new GridViewColumn
            {
                Header = header,
                Width = width,
                DisplayMemberBinding = new System.Windows.Data.Binding(binding)
            };
        }

        private static Brush Brush(string value)
        {
            return new SolidColorBrush((Color)ColorConverter.ConvertFromString(value));
        }

        private sealed class MusicRow
        {
            public int Index { get; set; }
            public string Name { get; set; }
            public string Style { get; set; }
            public string Note { get; set; }
        }
    }
}
