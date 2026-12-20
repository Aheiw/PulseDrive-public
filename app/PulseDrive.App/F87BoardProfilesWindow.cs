using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using PulseDrive.Core.Devices.Aula;
using PulseDrive.Core.Transport;

namespace PulseDrive.App
{
    internal sealed class F87BoardProfilesWindow : Window
    {
        private readonly F87BoardService _service;
        private readonly HidEndpoint _endpoint;
        private readonly F87BoardLibrary _library;
        private readonly ListBox _profiles = new ListBox { MinHeight = 180 };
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
            Width = 660;
            Height = Math.Min(490, SystemParameters.WorkArea.Height - 24);
            MinWidth = 440;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            StackPanel body = new StackPanel { Margin = new Thickness(20) };
            Content = new ScrollViewer { Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            body.Children.Add(_profiles);
            _profiles.SelectionChanged += delegate
            {
                F87BoardProfileEntry entry = _profiles.SelectedItem as F87BoardProfileEntry;
                if (entry != null) { _name.Text = entry.Name; _status.Text = entry.Error ?? "完整板载配置"; }
            };
            body.Children.Add(new TextBlock { Text = "配置档名称", Margin = new Thickness(0, 12, 0, 0) });
            body.Children.Add(_name);
            body.Children.Add(_commands);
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
            body.Children.Add(_cancel);
            body.Children.Add(_status);
            Closing += delegate(object sender, System.ComponentModel.CancelEventArgs e)
            {
                if (_operation != null) { e.Cancel = true; _operation.Cancel(); }
            };
            Local(() => Refresh(null));
        }
        private void Add(string title, Func<Task> action)
        {
            Button button = new Button { Content = title, Margin = new Thickness(0, 4, 8, 4), Padding = new Thickness(10, 6, 10, 6) };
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
