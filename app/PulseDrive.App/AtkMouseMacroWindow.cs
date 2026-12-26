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

using MessageBox = PulseDrive.App.DriverDialog;

namespace PulseDrive.App
{
    internal sealed class AtkMouseMacroWindow : Window
    {
        private static readonly Brush TextBrush = DriverTheme.Text;
        private static readonly Brush MutedBrush = DriverTheme.Muted;
        private static readonly Brush PanelBorderBrush = DriverTheme.Line;
        private static readonly Brush WarningBrush = DriverTheme.Warning;
        private static readonly Brush WhiteBrush = DriverTheme.Surface;

        private readonly IList<DragonflyR1SeMouseMacro> _macros;
        private readonly HidEndpoint _endpoint;
        private readonly DragonflyR1SeMouseMacroObservation _observation;
        private readonly DateTimeOffset _observedAtUtc;
        private readonly ListView _slots;
        private readonly ListView _actions;
        private readonly TextBlock _selectionSummary;

        public AtkMouseMacroWindow(
            DragonflyR1SeMouseMacroObservation observation,
            HidEndpoint endpoint,
            DateTimeOffset observedAtUtc)
        {
            if (observation == null)
            {
                throw new ArgumentNullException("observation");
            }
            IList<DragonflyR1SeMouseMacro> macros = observation.Macros;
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
            _observation = observation;
            _observedAtUtc = observedAtUtc;
            Title = "ATK 宏槽只读候选";
            Width = 1040;
            Height = 560;
            MinWidth = 900;
            MinHeight = 420;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            DriverTheme.Apply(this);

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
                Background = DriverTheme.AccentSoft,
                Foreground = DriverTheme.Accent,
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
                Text = "7 个宏槽 · 延迟单位为毫秒。设备效果尚未验证；此读取结果不包含完整恢复基线。",
                FontSize = 12,
                Foreground = WarningBrush,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 12)
            };
            Grid.SetRow(evidence, 1);
            root.Children.Add(evidence);

            Grid content = new Grid();
            content.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(40, GridUnitType.Star) });
            content.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1) });
            content.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(60, GridUnitType.Star) });

            _slots = CreateListView("宏槽列表");
            AutomationProperties.SetAutomationId(_slots, "AtkSnapshotMacroSlots");
            _slots.ItemContainerStyle = CreateSlotItemStyle();
            _slots.SelectionChanged += delegate { ShowSelectedMacro(); };
            Grid.SetColumn(_slots, 0);
            content.Children.Add(_slots);

            Border divider = new Border
            {
                Width = 1,
                Background = PanelBorderBrush,
                Margin = new Thickness(10, 0, 10, 0)
            };
            Grid.SetColumn(divider, 1);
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
            AutomationProperties.SetAutomationId(_selectionSummary, "AtkSnapshotMacroSummary");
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
            AutomationProperties.SetAutomationId(_actions, "AtkSnapshotMacroActions");
            Grid.SetRow(_actions, 2);
            actionPanel.Children.Add(_actions);
            Grid.SetColumn(actionPanel, 2);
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
                    _observation,
                    _endpoint,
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

        private static Style CreateSlotItemStyle()
        {
            Style style = new Style(typeof(ListViewItem));
            style.Setters.Add(new Setter(Control.HorizontalContentAlignmentProperty, HorizontalAlignment.Stretch));
            style.Setters.Add(new Setter(Control.ForegroundProperty, TextBrush));
            style.Setters.Add(new Setter(Control.FocusVisualStyleProperty, null));
            style.Setters.Add(new Setter(FrameworkElement.MarginProperty, new Thickness(0, 0, 0, 8)));
            style.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(0)));
            ControlTemplate template = new ControlTemplate(typeof(ListViewItem));
            FrameworkElementFactory border = new FrameworkElementFactory(typeof(Border));
            border.Name = "SlotRow";
            border.SetValue(Border.BackgroundProperty, DriverTheme.Fill);
            border.SetValue(Border.BorderBrushProperty, Brushes.Transparent);
            border.SetValue(Border.BorderThicknessProperty, new Thickness(1));
            border.SetValue(Border.CornerRadiusProperty, new CornerRadius(8));
            border.SetValue(Border.PaddingProperty, new Thickness(16, 8, 16, 8));
            FrameworkElementFactory content = new FrameworkElementFactory(typeof(ContentPresenter));
            content.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Stretch);
            content.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            border.AppendChild(content);
            template.VisualTree = border;
            Trigger hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            hover.Setters.Add(new Setter(Border.BackgroundProperty, DriverTheme.AccentSoft, "SlotRow"));
            template.Triggers.Add(hover);
            Trigger selected = new Trigger { Property = ListViewItem.IsSelectedProperty, Value = true };
            selected.Setters.Add(new Setter(Border.BackgroundProperty, DriverTheme.AccentSoft, "SlotRow"));
            selected.Setters.Add(new Setter(Border.BorderBrushProperty, DriverTheme.Accent, "SlotRow"));
            template.Triggers.Add(selected);
            Trigger focus = new Trigger { Property = UIElement.IsKeyboardFocusWithinProperty, Value = true };
            focus.Setters.Add(new Setter(Border.BorderBrushProperty, DriverTheme.FocusBorder, "SlotRow"));
            template.Triggers.Add(focus);
            style.Setters.Add(new Setter(Control.TemplateProperty, template));
            return style;
        }

        private static ListView CreateActionListView()
        {
            ListView list = CreateListView("宏槽原始动作字段");
            list.ItemContainerStyle = CreateActionItemStyle();
            ScrollViewer.SetHorizontalScrollBarVisibility(list, ScrollBarVisibility.Auto);
            GridView columns = new GridView();
            columns.Columns.Add(CreateActionColumn("序号", "Sequence", 48));
            columns.Columns.Add(CreateActionColumn("类型码（低 3 位）", "TypeCode", 120));
            columns.Columns.Add(CreateActionColumn("状态位（未解释）", "StateFlags", 118));
            columns.Columns.Add(CreateActionColumn("bit7", "DownFlag", 52));
            columns.Columns.Add(CreateActionColumn("值 1（原始）", "Value1", 92));
            columns.Columns.Add(CreateActionColumn("值 2（原始）", "Value2", 92));
            columns.Columns.Add(CreateActionColumn("延迟（ms）", "Delay", 156));
            columns.Columns.Add(CreateActionColumn("原始 5 字节", "RawBytes", 172));
            list.View = columns;
            return list;
        }

        private static Style CreateActionItemStyle()
        {
            Style style = new Style(typeof(ListViewItem));
            style.Setters.Add(new Setter(Control.HorizontalContentAlignmentProperty, HorizontalAlignment.Stretch));
            style.Setters.Add(new Setter(Control.ForegroundProperty, TextBrush));
            style.Setters.Add(new Setter(Control.FocusVisualStyleProperty, null));
            style.Setters.Add(new Setter(FrameworkElement.MarginProperty, new Thickness(0, 0, 0, 8)));
            ControlTemplate template = new ControlTemplate(typeof(ListViewItem));
            FrameworkElementFactory border = new FrameworkElementFactory(typeof(Border));
            border.Name = "ActionRow";
            border.SetValue(Border.BackgroundProperty, DriverTheme.Fill);
            border.SetValue(Border.BorderBrushProperty, Brushes.Transparent);
            border.SetValue(Border.BorderThicknessProperty, new Thickness(1));
            border.SetValue(Border.CornerRadiusProperty, new CornerRadius(8));
            border.SetValue(Border.PaddingProperty, new Thickness(8, 8, 8, 8));
            FrameworkElementFactory content = new FrameworkElementFactory(typeof(GridViewRowPresenter));
            content.SetValue(GridViewRowPresenter.ContentProperty,
                new TemplateBindingExtension(ContentControl.ContentProperty));
            content.SetBinding(GridViewRowPresenter.ColumnsProperty, new Binding("View.Columns")
            {
                RelativeSource = new RelativeSource(RelativeSourceMode.FindAncestor, typeof(ListView), 1)
            });
            border.AppendChild(content);
            template.VisualTree = border;
            Trigger hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            hover.Setters.Add(new Setter(Border.BackgroundProperty, DriverTheme.AccentSoft, "ActionRow"));
            template.Triggers.Add(hover);
            Trigger selected = new Trigger { Property = ListViewItem.IsSelectedProperty, Value = true };
            selected.Setters.Add(new Setter(Border.BackgroundProperty, DriverTheme.AccentSoft, "ActionRow"));
            selected.Setters.Add(new Setter(Border.BorderBrushProperty, DriverTheme.Accent, "ActionRow"));
            template.Triggers.Add(selected);
            Trigger focus = new Trigger { Property = UIElement.IsKeyboardFocusWithinProperty, Value = true };
            focus.Setters.Add(new Setter(Border.BorderBrushProperty, DriverTheme.FocusBorder, "ActionRow"));
            template.Triggers.Add(focus);
            style.Setters.Add(new Setter(Control.TemplateProperty, template));
            return style;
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
            _selectionSummary.Text += macro.DataChecksumValid.HasValue
                ? macro.DataChecksumValid.Value ? " · 数据校验通过" : " · 数据校验不匹配"
                : " · 数据校验字节未读取";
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
