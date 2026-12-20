using System;
using System.ComponentModel;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using PulseDrive.Core.Devices.Atk;
using PulseDrive.Core.Transport;

namespace PulseDrive.App
{
    internal sealed class AtkMouseRecoveryWindow : Window
    {
        private readonly DragonflyR1SeConfigurationService _service;
        private readonly HidEndpoint _endpoint;
        private readonly TextBlock _status;
        private readonly TextBlock _journal;
        private readonly ListView _regions;
        private readonly Button _read;
        private readonly Button _validate;
        private readonly Button _recover;
        private readonly Button _restore;
        private readonly Button _cancel;
        private CancellationTokenSource _cancellation;

        internal AtkMouseRecoveryWindow(DragonflyR1SeConfigurationService service, HidEndpoint endpoint)
        {
            _service = service;
            _endpoint = endpoint;
            Title = "ATK 配置备份与恢复";
            Width = 670;
            Height = 620;
            MinWidth = 540;
            MinHeight = 420;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            Grid root = new Grid { Margin = new Thickness(20) };
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            Content = root;
            _journal = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 12) };
            root.Children.Add(_journal);
            WrapPanel actions = new WrapPanel { Margin = new Thickness(0, 0, 0, 12) };
            _read = Action("读取并保存备份", async delegate { await ReadBackupAsync(); });
            _validate = Action("校验备份文件", delegate { ValidateBackup(); });
            _recover = Action("恢复中断事务", async delegate { await RecoverAsync(); });
            _restore = Action("从文件恢复", async delegate { await RestoreAsync(); });
            _cancel = Action("取消操作", delegate { if (_cancellation != null) _cancellation.Cancel(); });
            actions.Children.Add(_read);
            actions.Children.Add(_validate);
            actions.Children.Add(_restore);
            actions.Children.Add(_recover);
            actions.Children.Add(_cancel);
            Grid.SetRow(actions, 1);
            root.Children.Add(actions);
            _regions = new ListView();
            GridView columns = new GridView();
            columns.Columns.Add(new GridViewColumn { Header = "区域", Width = 290, DisplayMemberBinding = new System.Windows.Data.Binding("Name") });
            columns.Columns.Add(new GridViewColumn { Header = "起始地址", Width = 110, DisplayMemberBinding = new System.Windows.Data.Binding("Address") });
            columns.Columns.Add(new GridViewColumn { Header = "字节数", Width = 90, DisplayMemberBinding = new System.Windows.Data.Binding("Length") });
            _regions.View = columns;
            Grid.SetRow(_regions, 2);
            root.Children.Add(_regions);
            _status = new TextBlock { Text = "尚未选择备份", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 12, 0, 0) };
            Grid.SetRow(_status, 3);
            root.Children.Add(_status);
            Closing += OnClosing;
            UpdateState();
        }

        private static Button Action(string text, RoutedEventHandler handler)
        {
            Button button = new Button { Content = text, Padding = new Thickness(12, 7, 12, 7), Margin = new Thickness(0, 0, 8, 6) };
            button.Click += handler;
            return button;
        }

        private void UpdateState()
        {
            DragonflyR1SeRecoveryStatus status = _service.GetRecoveryStatus();
            _journal.Text = status.IsWriteBlocked
                ? status.IsJournalValid ? "存在中断事务 · 已尝试 " + status.AttemptedWriteCount + " 个写入块" :
                    "中断记录校验失败 · 设备写入已阻止"
                : "没有待恢复的鼠标事务";
            bool busy = _cancellation != null;
            _read.IsEnabled = !busy && _endpoint != null;
            _validate.IsEnabled = !busy;
            _restore.IsEnabled = !busy && !status.IsWriteBlocked;
            _cancel.IsEnabled = busy;
            _recover.IsEnabled = !busy && _endpoint != null && status.IsWriteBlocked &&
                status.IsJournalValid && DragonflyR1SeConfigurationService.CanUseWiredTransaction(_endpoint);
            _recover.ToolTip = "恢复同一有线设备上尚未完成的事务";
        }

        private async System.Threading.Tasks.Task ReadBackupAsync()
        {
            SaveFileDialog dialog = new SaveFileDialog
            {
                Filter = "ATK 原始备份 (*.pdr1raw)|*.pdr1raw",
                FileName = "atk-r1se-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".pdr1raw",
                AddExtension = true,
                OverwritePrompt = true
            };
            if (dialog.ShowDialog(this) != true) return;
            // Existing evidence is never overwritten by the durable backup writer.
            if (File.Exists(dialog.FileName))
            {
                _status.Text = "目标文件已存在，请使用新的备份文件名";
                return;
            }
            _cancellation = new CancellationTokenSource();
            UpdateState();
            _status.Text = "正在读取配置与七个完整宏槽";
            try
            {
                DragonflyR1SeRawBackup backup = await _service.ReadCompleteAsync(
                    _endpoint, TimeSpan.FromMinutes(2), _cancellation.Token);
                _cancellation.Token.ThrowIfCancellationRequested();
                DragonflyR1SeRawBackupFile.Save(dialog.FileName, backup);
                ShowBackup(backup, dialog.FileName);
            }
            catch (OperationCanceledException) { _status.Text = "读取已取消"; }
            catch (Exception error) { _status.Text = "备份失败 · " + error.Message; }
            finally
            {
                _cancellation.Dispose();
                _cancellation = null;
                UpdateState();
            }
        }

        private async System.Threading.Tasks.Task RestoreAsync()
        {
            if (_endpoint == null || !DragonflyR1SeConfigurationService.CanUseWiredTransaction(_endpoint))
            {
                _status.Text = "请接回备份时使用的有线鼠标接口。";
                return;
            }
            OpenFileDialog dialog = new OpenFileDialog { Filter = "ATK 原始备份 (*.pdr1raw)|*.pdr1raw" };
            if (dialog.ShowDialog(this) != true) return;
            _cancellation = new CancellationTokenSource();
            UpdateState();
            try
            {
                DragonflyR1SeRawBackup saved = DragonflyR1SeRawBackupFile.Load(dialog.FileName);
                ShowBackup(saved, dialog.FileName);
                TimeSpan limit = TimeSpan.FromMinutes(2);
                _status.Text = "正在核对设备和原始档案";
                DragonflyR1SeRawBackup current = await _service.ReadCompleteAsync(_endpoint, limit, _cancellation.Token);
                DragonflyR1SeConfigurationDraft draft = DragonflyR1SeConfigurationDraft.Restore(current, saved);
                if (draft.ChangedBlockCount == 0) { _status.Text = "设备与备份一致"; return; }
                _status.Text = "档案 " + saved.ProfileIndex + "  ·  " + draft.ChangedBlockCount + " 处差异";
                if (MessageBox.Show(this, _status.Text + "\n自动备份现有配置后恢复所选文件？", Title,
                    MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
                DragonflyR1SeConfigurationResult result = await _service.ApplyAsync(_endpoint, draft, limit, _cancellation.Token);
                _status.Text = "已恢复并核对全部配置。恢复前备份 " + result.BackupPath;
            }
            catch (OperationCanceledException) { _status.Text = "已取消恢复"; }
            catch (Exception error) { _status.Text = "恢复失败 · " + error.Message; }
            finally { _cancellation.Dispose(); _cancellation = null; UpdateState(); }
        }

        private void ValidateBackup()
        {
            OpenFileDialog dialog = new OpenFileDialog { Filter = "ATK 原始备份 (*.pdr1raw)|*.pdr1raw", CheckFileExists = true };
            if (dialog.ShowDialog(this) != true) return;
            try { ShowBackup(DragonflyR1SeRawBackupFile.Load(dialog.FileName), dialog.FileName); }
            catch (Exception error) { _regions.Items.Clear(); _status.Text = "备份校验失败 · " + error.Message; }
        }

        private void ShowBackup(DragonflyR1SeRawBackup backup, string path)
        {
            _regions.Items.Clear();
            foreach (DragonflyR1SeRawRegion region in DragonflyR1SeRawLayout.ConfigurationRegions)
                _regions.Items.Add(new
                {
                    Name = region.Address >= 0x300 ? "完整宏槽 " + ((region.Address - 0x300) / 384 + 1) :
                        region.Address >= 0x100 ? "快捷键 " + ((region.Address - 0x100) / 32 + 1) : "原始配置",
                    Address = region.Address.ToString("X4"), Length = region.Length
                });
            _status.Text = String.Format("校验通过 · CID {0:X2} / MID {1:X2} · 固件 {2:X}.{3:X2} · 档案 {4}\n{5}",
                backup.Identity.Cid, backup.Identity.Mid, backup.FirmwareMajor, backup.FirmwareMinor, backup.ProfileIndex, path);
        }

        private async System.Threading.Tasks.Task RecoverAsync()
        {
            if (MessageBox.Show(this, "将核对设备、档案与已修改区域，并恢复原始配置。继续？",
                Title, MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
            _cancellation = new CancellationTokenSource();
            UpdateState();
            try
            {
                await _service.RecoverAsync(_endpoint, TimeSpan.FromMinutes(2), _cancellation.Token);
                _status.Text = "中断事务已恢复，完整原始配置回读一致";
            }
            catch (Exception error) { _status.Text = "恢复未完成 · " + error.Message; }
            finally { _cancellation.Dispose(); _cancellation = null; UpdateState(); }
        }

        private void OnClosing(object sender, CancelEventArgs e)
        {
            if (_cancellation != null) { _cancellation.Cancel(); e.Cancel = true; }
        }
    }
}
