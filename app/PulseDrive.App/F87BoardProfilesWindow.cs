using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using Microsoft.Win32;
using PulseDrive.Core.Devices.Aula;
using PulseDrive.Core.Transport;

using MessageBox = PulseDrive.App.DriverDialog;

namespace PulseDrive.App
{
    internal sealed class F87BoardProfilesWindow : Window
    {
        private readonly F87BoardService _service;
        private readonly HidEndpoint _endpoint;
        private readonly F87BoardLibrary _library;
        private readonly ListBox _profiles = new ListBox { MinHeight = 180 };
        private readonly Border _profilesEmptyState;
        private readonly Border _profileListSurface;
        private readonly Border _profileActionsSurface;
        private readonly TextBox _name = new TextBox { Padding = new Thickness(6), Margin = new Thickness(0, 10, 0, 10) };
        private readonly WrapPanel _commands = new WrapPanel();
        private readonly TextBlock _status = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 14, 0, 0) };
        private readonly Button _cancel = new Button { Content = "取消操作", Visibility = Visibility.Collapsed };
        private CancellationTokenSource _operation;
        private const string Filter = "F87 完整配置 (*.pdf87raw)|*.pdf87raw";

        public F87BoardProfilesWindow(F87BoardService service, HidEndpoint endpoint, F87BoardLibrary library)
        {
            _service = service;
            _endpoint = endpoint;
            _library = library;
            Title = "F87 Pro · 完整配置档";
            AulaF87Theme.Apply(this);
            Width = 880;
            Height = Math.Min(620, SystemParameters.WorkArea.Height - 36);
            MinWidth = 650;
            MinHeight = Math.Min(460, Height);
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            Grid root = new Grid { Margin = new Thickness(18) };
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            Content = root;
            Border heading = new Border
            {
                Background = Brushes.Transparent,
                BorderBrush = AulaF87Theme.Line,
                BorderThickness = new Thickness(0, 0, 0, 1),
                Padding = new Thickness(0, 0, 0, 12),
                Margin = new Thickness(0, 0, 0, 12)
            };
            StackPanel headingContent = new StackPanel();
            headingContent.Children.Add(new TextBlock
            {
                Text = "板载配置档",
                FontSize = 16,
                FontWeight = FontWeights.SemiBold
            });
            headingContent.Children.Add(new TextBlock
            {
                Text = "完整配置备份 · 本机配置库",
                FontSize = 11,
                Foreground = AulaF87Theme.Muted,
                Margin = new Thickness(0, 3, 0, 0)
            });
            heading.Child = headingContent;
            root.Children.Add(heading);

            Grid workspace = new Grid { Margin = new Thickness(0, 0, 0, 12) };
            workspace.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            workspace.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(2) });
            workspace.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            AutomationProperties.SetAutomationId(workspace, "F87BoardProfilesWorkspace");
            Grid.SetRow(workspace, 1);
            root.Children.Add(workspace);

            Grid listPanel = new Grid { Margin = new Thickness(24, 20, 24, 20) };
            listPanel.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            listPanel.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            listPanel.Children.Add(new TextBlock
            {
                Text = "本机配置档",
                FontWeight = FontWeights.SemiBold,
                FontSize = 18,
                LineHeight = 28,
                Margin = new Thickness(0, 0, 0, 16)
            });
            _profiles.MinHeight = 180;
            _profiles.Background = AulaF87Theme.Fill;
            _profiles.BorderBrush = AulaF87Theme.Line;
            _profiles.BorderThickness = new Thickness(1);
            FrameworkElementFactory profileName = new FrameworkElementFactory(typeof(TextBlock));
            profileName.SetBinding(TextBlock.TextProperty, new Binding());
            profileName.SetValue(TextBlock.TextWrappingProperty, TextWrapping.Wrap);
            _profiles.ItemTemplate = new DataTemplate { VisualTree = profileName };
            AutomationProperties.SetName(_profiles, "本机配置档");
            AutomationProperties.SetAutomationId(_profiles, "F87BoardProfileList");
            ScrollViewer.SetHorizontalScrollBarVisibility(_profiles, ScrollBarVisibility.Disabled);
            ScrollViewer.SetVerticalScrollBarVisibility(_profiles, ScrollBarVisibility.Auto);
            Grid profileList = new Grid();
            profileList.Children.Add(_profiles);
            StackPanel emptyContent = new StackPanel
            {
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(20)
            };
            TextBlock emptyIcon = (TextBlock)DriverTheme.Icon("\uE838", 26);
            emptyIcon.Foreground = AulaF87Theme.Muted;
            emptyIcon.HorizontalAlignment = HorizontalAlignment.Center;
            emptyIcon.Margin = new Thickness(0, 0, 0, 8);
            emptyContent.Children.Add(emptyIcon);
            emptyContent.Children.Add(new TextBlock
            {
                Text = "暂无本机配置档",
                Foreground = AulaF87Theme.Text,
                FontSize = 14,
                FontWeight = FontWeights.SemiBold,
                HorizontalAlignment = HorizontalAlignment.Center,
                TextWrapping = TextWrapping.Wrap
            });
            _profilesEmptyState = new Border
            {
                Background = AulaF87Theme.Fill,
                BorderBrush = AulaF87Theme.Line,
                BorderThickness = new Thickness(1),
                Visibility = Visibility.Collapsed,
                IsHitTestVisible = false,
                Child = emptyContent
            };
            AutomationProperties.SetAutomationId(_profilesEmptyState, "F87BoardProfilesEmptyState");
            profileList.Children.Add(_profilesEmptyState);
            Grid.SetRow(profileList, 1);
            listPanel.Children.Add(profileList);
            _profileListSurface = new Border
            {
                Background = DriverTheme.Surface,
                CornerRadius = new CornerRadius(8),
                Child = listPanel
            };
            AutomationProperties.SetAutomationId(_profileListSurface, "F87BoardProfileListSurface");
            workspace.Children.Add(_profileListSurface);

            _profileActionsSurface = new Border
            {
                Background = DriverTheme.Surface,
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(24, 20, 24, 20)
            };
            AutomationProperties.SetAutomationId(_profileActionsSurface, "F87BoardProfileActionsSurface");
            StackPanel editContent = new StackPanel();
            editContent.Children.Add(new TextBlock
            {
                Text = "档案操作",
                FontWeight = FontWeights.SemiBold,
                FontSize = 18,
                LineHeight = 28
            });
            editContent.Children.Add(new TextBlock
            {
                Text = "选择一项配置，或为当前设备快照命名。",
                Foreground = AulaF87Theme.Muted,
                FontSize = 12,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 4, 0, 16)
            });
            _profiles.SelectionChanged += delegate
            {
                F87BoardProfileEntry entry = _profiles.SelectedItem as F87BoardProfileEntry;
                if (entry != null) { _name.Text = entry.Name; _status.Text = entry.Error ?? "完整板载配置"; }
            };
            editContent.Children.Add(new TextBlock
            {
                Text = "配置档名称",
                Foreground = AulaF87Theme.Secondary,
                FontSize = 11
            });
            _name.Height = 32;
            _name.Margin = new Thickness(0, 5, 0, 12);
            AutomationProperties.SetName(_name, "配置档名称");
            editContent.Children.Add(_name);
            _commands.Margin = new Thickness(0, 0, 0, 8);
            editContent.Children.Add(_commands);
            Add("保存当前设备", SaveDevice);
            Add("切换到所选配置", Apply);
            Add("导入", () => Local(delegate
            {
                OpenFileDialog file = new OpenFileDialog { Filter = Filter };
                if (file.ShowDialog(this) == true)
                {
                    string name = String.IsNullOrWhiteSpace(_name.Text) ? Path.GetFileNameWithoutExtension(file.FileName) : _name.Text;
                    _library.Add(name, F87Board.Load(file.FileName));
                    Refresh(name);
                }
            }));
            Add("导出", () => Local(delegate
            {
                F87BoardProfileEntry entry = Selected();
                SaveFileDialog file = new SaveFileDialog { Filter = Filter, FileName = entry.Name + ".pdf87raw" };
                if (file.ShowDialog(this) == true) _library.Load(entry.Name).Save(file.FileName);
            }));
            Add("复制", () => Local(delegate
            {
                _library.Add(_name.Text, _library.Load(Selected().Name));
                Refresh(_name.Text);
            }));
            Add("重命名", () => Local(delegate
            {
                _library.Rename(Selected().Name, _name.Text);
                Refresh(_name.Text);
            }));
            Add("删除", () => Local(delegate
            {
                string name = Selected().Name;
                if (MessageBox.Show(this, "删除本机配置档“" + name + "”？", Title, MessageBoxButton.YesNo,
                    MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes)
                {
                    _library.Delete(name);
                    Refresh(null);
                }
            }));
            _cancel.Click += delegate { if (_operation != null) _operation.Cancel(); };
            _cancel.Margin = new Thickness(0, 2, 0, 0);
            editContent.Children.Add(_cancel);
            _profileActionsSurface.Child = new ScrollViewer
            {
                Content = editContent,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Padding = new Thickness(0, 0, 6, 0)
            };
            Grid.SetColumn(_profileActionsSurface, 2);
            workspace.Children.Add(_profileActionsSurface);

            Border statusSurface = new Border
            {
                Background = Brushes.Transparent,
                BorderBrush = AulaF87Theme.Line,
                BorderThickness = new Thickness(0, 1, 0, 0),
                Padding = new Thickness(0, 10, 0, 0)
            };
            _status.Margin = new Thickness(0);
            statusSurface.Child = _status;
            Grid.SetRow(statusSurface, 2);
            root.Children.Add(statusSurface);
            Closing += delegate(object sender, System.ComponentModel.CancelEventArgs e)
            {
                if (_operation != null) { e.Cancel = true; _operation.Cancel(); }
            };
            Local(() => Refresh(null));
        }
        private void Add(string title, Func<Task> action)
        {
            string glyph = title == "保存当前设备" ? "\uE74E" :
                title == "切换到所选配置" ? "\uE8AB" :
                title == "导入" ? "\uE8B5" :
                title == "导出" ? "\uE8B7" :
                title == "复制" ? "\uE8C8" :
                title == "重命名" ? "\uE8AC" : "\uE74D";
            StackPanel content = new StackPanel { Orientation = Orientation.Horizontal };
            content.Children.Add(DriverTheme.Icon(glyph, 13));
            content.Children.Add(new TextBlock
            {
                Text = title,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(6, 0, 0, 0)
            });
            Button button = new Button
            {
                Content = content,
                Margin = new Thickness(0, 3, 6, 3),
                Padding = new Thickness(10, 3, 10, 3),
                MinHeight = 26,
                FontSize = 12
            };
            AutomationProperties.SetName(button, title);
            button.ToolTip = title;
            button.Click += async delegate { await action(); };
            _commands.Children.Add(button);
        }
        private Task Local(Action action)
        {
            try { action(); }
            catch (Exception error) { _status.Text = error.Message; }
            return Task.FromResult(0);
        }
        private F87BoardProfileEntry Selected()
        {
            F87BoardProfileEntry entry = _profiles.SelectedItem as F87BoardProfileEntry;
            if (entry == null) throw new InvalidOperationException("请选择配置档。");
            return entry;
        }
        private void Refresh(string selected)
        {
            _profiles.Items.Clear();
            foreach (F87BoardProfileEntry entry in _library.List())
            {
                _profiles.Items.Add(entry);
                if (entry.Name == selected) _profiles.SelectedItem = entry;
            }
            bool hasProfiles = _profiles.Items.Count > 0;
            _profiles.Visibility = hasProfiles ? Visibility.Visible : Visibility.Collapsed;
            _profilesEmptyState.Visibility = hasProfiles ? Visibility.Collapsed : Visibility.Visible;
            _status.Text = "本机配置档：" + _profiles.Items.Count;
        }
        private Task SaveDevice() { return Device(false); }
        private Task Apply() { return Device(true); }
        private async Task Device(bool apply)
        {
            if (_operation != null) return;
            try
            {
                if (_endpoint == null) throw new InvalidOperationException("请通过 USB 连接唯一的 F87 Pro 并刷新。");
                F87Board target = apply ? _library.Load(Selected().Name) : null;
                _operation = new CancellationTokenSource();
                _commands.IsEnabled = _profiles.IsEnabled = _name.IsEnabled = false;
                _cancel.Visibility = Visibility.Visible;
                _status.Text = "正在核对身份并读取完整配置";
                TimeSpan limit = TimeSpan.FromMinutes(1);
                F87Board current = await _service.ReadAsync(_endpoint, limit, _operation.Token);
                if (!apply)
                {
                    _library.Add(_name.Text, current);
                    Refresh(_name.Text);
                    _status.Text = "已保存 KEY、FN1、设备宏、逐键颜色、调色板和设置";
                    return;
                }
                string[] changes = current.Changes(target);
                if (changes.Length == 0) { _status.Text = "配置与当前设备一致"; return; }
                if (MessageBox.Show(this, "备份当前配置，然后切换以下内容？\n" + String.Join("、", changes), Title,
                    MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
                string backup = await _service.ApplyAsync(_endpoint, current, target, limit, _operation.Token);
                _status.Text = "切换完成，完整回读一致。原配置备份：" + backup;
            }
            catch (OperationCanceledException) { _status.Text = "操作已取消"; }
            catch (Exception error) { _status.Text = error.Message; }
            finally
            {
                if (_operation != null) _operation.Dispose();
                _operation = null;
                _commands.IsEnabled = _profiles.IsEnabled = _name.IsEnabled = true;
                _cancel.Visibility = Visibility.Collapsed;
            }
        }
    }
}
