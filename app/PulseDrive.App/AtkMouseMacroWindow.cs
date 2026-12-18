using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using Microsoft.Win32;
using PulseDrive.Core.Devices.Atk;
using PulseDrive.Core.Protocols.Atk;
using PulseDrive.Core.Transport;

namespace PulseDrive.App
{
    internal sealed class AtkMouseMacroWindow : Window
    {
        private static readonly Brush TextBrush = Brush("#1E2924");
        private static readonly Brush MutedBrush = Brush("#66736C");
        private static readonly Brush PanelBorderBrush = Brush("#DCE4DF");
        private static readonly Brush WarningBrush = Brush("#9A5C13");
        private static readonly Brush WhiteBrush = Brushes.White;

        private readonly IList<DragonflyR1SeMouseMacro> _macros;
        private readonly HidEndpoint _endpoint;
        private readonly DragonflyR1SeDeviceIdentity _identity;
        private readonly DateTimeOffset _observedAtUtc;
        private readonly ListView _slots;
        private readonly ListView _actions;
        private readonly TextBlock _selectionSummary;

        public AtkMouseMacroWindow(
            IList<DragonflyR1SeMouseMacro> macros,
            HidEndpoint endpoint,
            DragonflyR1SeDeviceIdentity identity,
            DateTimeOffset observedAtUtc)
        {
            if (macros == null)
            {
                throw new ArgumentNullException("macros");
            }
            if (macros.Count != DragonflyR1SeMouseMacroCodec.ReadableSlotCount)
            {
                throw new ArgumentException(
                    "The official getter exposes exactly seven readable macro slots.",
                    "macros");
            }
            if (endpoint == null)
            {
                throw new ArgumentNullException("endpoint");
            }
            if (observedAtUtc == default(DateTimeOffset))
            {
                throw new ArgumentException(
                    "A macro observation time is required.",
                    "observedAtUtc");
            }

            _macros = macros;
            _endpoint = endpoint;
            _identity = identity;
            _observedAtUtc = observedAtUtc;
            Title = "ATK 宏槽只读候选";
            Width = 1040;
            Height = 560;
            MinWidth = 900;
            MinHeight = 420;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            Background = Brush("#F3F6F4");
            Foreground = TextBrush;
            FontFamily = new FontFamily("Segoe UI");

            Grid root = new Grid { Margin = new Thickness(20) };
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
                Text = "宏槽",
                FontSize = 18,
                FontWeight = FontWeights.SemiBold,
                Foreground = TextBrush
            });
            heading.Children.Add(new TextBlock
            {
                Text = "默认只显示在此窗口；显式确认后可导出本机只读证据快照，不可导入或写回设备。",
                FontSize = 12,
                Foreground = MutedBrush,
                Margin = new Thickness(0, 3, 0, 0)
            });
            Grid.SetColumn(heading, 0);
            headingRow.Children.Add(heading);

            Button exportButton = new Button
            {
                Content = "导出只读快照",
                Padding = new Thickness(14, 7, 14, 7),
                Margin = new Thickness(12, 2, 0, 0),
                Background = Brush("#E1F1E9"),
                Foreground = Brush("#16845B"),
                BorderBrush = PanelBorderBrush,
                BorderThickness = new Thickness(1),
                ToolTip = "导出七个宏槽的原始只读证据；不支持导入或写回"
            };
            exportButton.Click += delegate { ExportSnapshot(); };
            Grid.SetColumn(exportButton, 1);
            headingRow.Children.Add(exportButton);
            Grid.SetRow(headingRow, 0);
            root.Children.Add(headingRow);

            TextBlock evidence = new TextBlock
            {
                Text = "官方静态代码对应 7 个可读槽；当前 FF02 端点映射与设备回包尚未真机验证。分字段仅为原始候选值，动作含义和延迟单位未知。",
                FontSize = 12,
                Foreground = WarningBrush,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 12)
            };
            Grid.SetRow(evidence, 1);
            root.Children.Add(evidence);

            Grid content = new Grid();
            content.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(190) });
            content.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            content.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1) });

            _slots = CreateListView("宏槽列表");
            _slots.SelectionChanged += delegate { ShowSelectedMacro(); };
            Grid.SetColumn(_slots, 0);
            content.Children.Add(_slots);

            Border divider = new Border
            {
                Width = 1,
                Background = PanelBorderBrush,
                Margin = new Thickness(10, 0, 10, 0)
            };
            Grid.SetColumn(divider, 2);
            content.Children.Add(divider);

            Grid actionPanel = new Grid();
            actionPanel.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            actionPanel.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            actionPanel.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            actionPanel.Margin = new Thickness(12, 0, 0, 0);
            _selectionSummary = new TextBlock
            {
                Text = "选择宏槽查看原始动作记录。",
                FontSize = 12,
                Foreground = MutedBrush,
                Margin = new Thickness(0, 0, 0, 8),
                TextWrapping = TextWrapping.Wrap
            };
            actionPanel.Children.Add(_selectionSummary);
            TextBlock actionHeader = new TextBlock
            {
                Text = "动作字段 · 原始值（不解释语义）",
                FontSize = 11,
                Foreground = MutedBrush,
                Margin = new Thickness(8, 0, 0, 6)
            };
            Grid.SetRow(actionHeader, 1);
            actionPanel.Children.Add(actionHeader);
            _actions = CreateActionListView();
            Grid.SetRow(_actions, 2);
            actionPanel.Children.Add(_actions);
            Grid.SetColumn(actionPanel, 1);
            content.Children.Add(actionPanel);

            Grid.SetRow(content, 2);
            root.Children.Add(content);

            TextBlock footer = new TextBlock
            {
                Text = "导出文件是 PulseDrive 证据格式，不是官方宏格式；关闭窗口后未导出的内容释放，不包含宏编辑、绑定或恢复操作。",
                FontSize = 11,
                Foreground = MutedBrush,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 10, 0, 0)
            };
            Grid.SetRow(footer, 3);
            root.Children.Add(footer);

            for (int index = 0; index < _macros.Count; index++)
            {
                DragonflyR1SeMouseMacro macro = _macros[index];
                _slots.Items.Add(String.Format(
                    CultureInfo.InvariantCulture,
                    "槽位 {0}     {1} 个动作",
                    macro.SlotIndex,
                    macro.ActionCount));
            }
            if (_slots.Items.Count > 0)
            {
                _slots.SelectedIndex = 0;
            }
        }

        private void ExportSnapshot()
        {
            MessageBoxResult confirmation = MessageBox.Show(
                this,
                "快照会保存当前七个宏槽的原始动作字节、端点描述、CID/MID 候选和读取时间，可能包含个人按键配置。文件仅用于本机审计，不是官方宏格式，不支持导入、执行或写回设备。继续导出？",
                "确认导出 ATK 只读快照",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning);
            if (confirmation != MessageBoxResult.Yes)
            {
                return;
            }

            SaveFileDialog dialog = new SaveFileDialog
            {
                Title = "导出 ATK 只读宏快照",
                Filter = "PulseDrive ATK 只读快照 (*.json)|*.json|所有文件 (*.*)|*.*",
                DefaultExt = ".json",
                AddExtension = true,
                FileName = "atk-macro-snapshot-" +
                    _observedAtUtc.ToLocalTime().ToString(
                        "yyyyMMdd-HHmmss",
                        CultureInfo.InvariantCulture) +
                    ".json"
            };
            if (dialog.ShowDialog(this) != true)
            {
                return;
            }

            try
            {
                string json = DragonflyR1SeMouseMacroSnapshotCodec.Serialize(
                    _macros,
                    _endpoint,
                    _identity,
                    _observedAtUtc);
                File.WriteAllText(
                    dialog.FileName,
                    json,
                    new UTF8Encoding(false));
                MessageBox.Show(
                    this,
                    "只读快照已导出：\n" + dialog.FileName +
                    "\n\n该文件不能导入、执行或写回设备。",
                    "导出完成",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
            }
            catch (Exception error)
            {
                MessageBox.Show(
                    this,
                    "快照导出失败：" + error.Message,
                    "导出失败",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
            }
        }

        private static ListView CreateListView(string name)
        {
            ListView list = new ListView
            {
                Background = WhiteBrush,
                BorderBrush = PanelBorderBrush,
                HorizontalContentAlignment = HorizontalAlignment.Stretch
            };
            AutomationProperties.SetName(list, name);
            return list;
        }

        private static ListView CreateActionListView()
        {
            ListView list = CreateListView("宏槽原始动作字段");
            ScrollViewer.SetHorizontalScrollBarVisibility(list, ScrollBarVisibility.Auto);
            GridView columns = new GridView();
            columns.Columns.Add(CreateActionColumn("序号", "Sequence", 48));
            columns.Columns.Add(CreateActionColumn("类型码（低 3 位）", "TypeCode", 120));
            columns.Columns.Add(CreateActionColumn("状态位（未解释）", "StateFlags", 118));
            columns.Columns.Add(CreateActionColumn("bit7", "DownFlag", 52));
            columns.Columns.Add(CreateActionColumn("值 1（原始）", "Value1", 92));
            columns.Columns.Add(CreateActionColumn("值 2（原始）", "Value2", 92));
            columns.Columns.Add(CreateActionColumn("延迟字段（单位未知）", "Delay", 156));
            columns.Columns.Add(CreateActionColumn("原始 5 字节", "RawBytes", 172));
            list.View = columns;
            return list;
        }

        private static GridViewColumn CreateActionColumn(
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

        private void ShowSelectedMacro()
        {
            int index = _slots.SelectedIndex;
            _actions.Items.Clear();
            if (index < 0 || index >= _macros.Count)
            {
                _selectionSummary.Text = "选择宏槽查看原始动作记录。";
                return;
            }

            DragonflyR1SeMouseMacro macro = _macros[index];
            _selectionSummary.Text = String.Format(
                CultureInfo.InvariantCulture,
                "槽位 {0} · {1} 个动作",
                macro.SlotIndex,
                macro.ActionCount);
            for (int actionIndex = 0; actionIndex < macro.Actions.Count; actionIndex++)
            {
                _actions.Items.Add(new MacroActionRow(
                    actionIndex + 1,
                    macro.Actions[actionIndex]));
            }
            if (macro.Actions.Count == 0)
            {
                _selectionSummary.Text += " · 此槽未报告动作";
            }
        }

        private sealed class MacroActionRow
        {
            public MacroActionRow(int sequence, DragonflyR1SeMouseMacroAction action)
            {
                Sequence = sequence;
                TypeCode = String.Format(
                    CultureInfo.InvariantCulture,
                    "0x{0:X2}",
                    action.KeyTypeCode);
                StateFlags = String.Format(
                    CultureInfo.InvariantCulture,
                    "0x{0:X2}",
                    action.StateFlags);
                DownFlag = action.IsDown ? "1" : "0";
                Value1 = String.Format(
                    CultureInfo.InvariantCulture,
                    "0x{0:X2} ({1})",
                    action.Value1,
                    action.Value1);
                Value2 = String.Format(
                    CultureInfo.InvariantCulture,
                    "0x{0:X2} ({1})",
                    action.Value2,
                    action.Value2);
                Delay = String.Format(
                    CultureInfo.InvariantCulture,
                    "0x{0:X4} ({1})",
                    action.Delay,
                    action.Delay);
                RawBytes = BitConverter.ToString(action.CopyRawBytes()).Replace("-", " ");
            }

            public int Sequence { get; private set; }
            public string TypeCode { get; private set; }
            public string StateFlags { get; private set; }
            public string DownFlag { get; private set; }
            public string Value1 { get; private set; }
            public string Value2 { get; private set; }
            public string Delay { get; private set; }
            public string RawBytes { get; private set; }
        }

        private static Brush Brush(string value)
        {
            return new SolidColorBrush((Color)ColorConverter.ConvertFromString(value));
        }
    }
}
