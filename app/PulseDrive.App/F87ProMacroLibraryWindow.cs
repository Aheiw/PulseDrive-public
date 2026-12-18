using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Win32;
using PulseDrive.Core.Profiles;

namespace PulseDrive.App
{
    internal sealed class F87ProMacroLibraryWindow : Window
    {
        private static readonly Brush TextBrush = Brush("#1E2924");
        private static readonly Brush MutedBrush = Brush("#66736C");
        private static readonly Brush MacroBorderBrush = Brush("#DCE4DF");
        private static readonly Brush AccentBrush = Brush("#16845B");
        private static readonly Brush AccentSoftBrush = Brush("#E1F1E9");
        private static readonly Brush WhiteBrush = Brushes.White;

        private readonly F87MacroLibrary _library;
        private readonly ListView _entriesView;
        private readonly TextBlock _status;
        private readonly Button _edit;
        private readonly Button _export;
        private readonly Button _copy;
        private readonly Button _rename;
        private readonly Button _delete;
        private readonly List<F87MacroLibraryEntry> _entries =
            new List<F87MacroLibraryEntry>();

        public F87ProMacroLibraryWindow()
        {
            Title = "F87 Pro 本地宏库";
            Width = 820;
            Height = 560;
            MinWidth = 620;
            MinHeight = 420;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            Background = Brush("#F3F6F4");
            Foreground = TextBrush;
            FontFamily = new FontFamily("Segoe UI");

            string directory = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "PulseDrive",
                "macros");
            _library = new F87MacroLibrary(directory);

            Grid root = new Grid { Margin = new Thickness(20) };
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            Content = root;

            StackPanel heading = new StackPanel { Margin = new Thickness(0, 0, 0, 14) };
            heading.Children.Add(new TextBlock
            {
                Text = "本地宏库",
                FontSize = 20,
                FontWeight = FontWeights.SemiBold,
                Foreground = TextBrush
            });
            heading.Children.Add(new TextBlock
            {
                Text = "PulseDrive 私有 .pdm 文件 · 不写入键盘",
                FontSize = 12,
                Foreground = MutedBrush,
                Margin = new Thickness(0, 4, 0, 0)
            });
            Grid.SetRow(heading, 0);
            root.Children.Add(heading);

            WrapPanel actions = new WrapPanel { Margin = new Thickness(0, 0, 0, 10) };
            Button create = CreateButton("新建", AccentBrush, WhiteBrush);
            create.Click += delegate { CreateMacro(); };
            actions.Children.Add(create);
            _edit = CreateButton("编辑", AccentSoftBrush, AccentBrush);
            _edit.Margin = new Thickness(6, 0, 0, 0);
            _edit.Click += delegate { EditSelected(); };
            actions.Children.Add(_edit);
            Button import = CreateButton("导入", WhiteBrush, AccentBrush);
            import.BorderBrush = MacroBorderBrush;
            import.BorderThickness = new Thickness(1);
            import.Margin = new Thickness(6, 0, 0, 0);
            import.Click += delegate { ImportMacro(); };
            actions.Children.Add(import);
            _export = CreateButton("导出", WhiteBrush, AccentBrush);
            _export.BorderBrush = MacroBorderBrush;
            _export.BorderThickness = new Thickness(1);
            _export.Margin = new Thickness(6, 0, 0, 0);
            _export.Click += delegate { ExportSelected(); };
            actions.Children.Add(_export);
            _copy = CreateButton("复制", WhiteBrush, AccentBrush);
            _copy.BorderBrush = MacroBorderBrush;
            _copy.BorderThickness = new Thickness(1);
            _copy.Margin = new Thickness(6, 0, 0, 0);
            _copy.Click += delegate { CopySelected(); };
            actions.Children.Add(_copy);
            _rename = CreateButton("改名", WhiteBrush, AccentBrush);
            _rename.BorderBrush = MacroBorderBrush;
            _rename.BorderThickness = new Thickness(1);
            _rename.Margin = new Thickness(6, 0, 0, 0);
            _rename.Click += delegate { RenameSelected(); };
            actions.Children.Add(_rename);
            _delete = CreateButton("删除", WhiteBrush, Brush("#A13F35"));
            _delete.BorderBrush = MacroBorderBrush;
            _delete.BorderThickness = new Thickness(1);
            _delete.Margin = new Thickness(6, 0, 0, 0);
            _delete.Click += delegate { DeleteSelected(); };
            actions.Children.Add(_delete);
            Grid.SetRow(actions, 1);
            root.Children.Add(actions);

            _entriesView = new ListView
            {
                Background = WhiteBrush,
                BorderBrush = MacroBorderBrush,
                HorizontalContentAlignment = HorizontalAlignment.Stretch
            };
            AutomationProperties.SetName(_entriesView, "本地宏列表");
            _entriesView.SelectionChanged += delegate { UpdateCommands(); };
            _entriesView.MouseDoubleClick += delegate { EditSelected(); };
            Grid.SetRow(_entriesView, 2);
            root.Children.Add(_entriesView);

            _status = new TextBlock
            {
                Text = "宏保存在本机 PulseDrive\\macros 目录。",
                Foreground = MutedBrush,
                FontSize = 12,
                Margin = new Thickness(0, 10, 0, 0),
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            Grid.SetRow(_status, 3);
            root.Children.Add(_status);

            RefreshEntries(null);
        }

        private void CreateMacro()
        {
            string name = NextDefaultName();
            F87Macro macro = new F87Macro(
                name,
                1000,
                F87MacroLoopMode.Once,
                1,
                new List<F87MacroEvent>());
            try
            {
                F87MacroLibraryEntry entry = _library.Create(macro);
                RefreshEntries(entry.Path);
                OpenEditor(entry);
            }
            catch (Exception error)
            {
                SetStatus("新建失败 · " + error.Message, true);
            }
        }

        private void EditSelected()
        {
            F87MacroLibraryEntry entry = SelectedEntry();
            if (entry == null)
            {
                return;
            }
            if (!entry.IsValid)
            {
                SetStatus("该宏文件无法读取，只能删除或替换。", true);
                return;
            }
            OpenEditor(entry);
        }

        private void OpenEditor(F87MacroLibraryEntry entry)
        {
            F87ProMacroWindow window = new F87ProMacroWindow(
                entry.Macro,
                entry.Path,
                _library)
            {
                Owner = this
            };
            window.ShowDialog();
            RefreshEntries(entry.Path);
        }

        private void ImportMacro()
        {
            OpenFileDialog dialog = new OpenFileDialog
            {
                Title = "导入 PulseDrive 本机宏",
                Filter = "PulseDrive 宏 (*.pdm)|*.pdm|所有文件 (*.*)|*.*",
                CheckFileExists = true
            };
            if (dialog.ShowDialog(this) != true)
            {
                return;
            }

            try
            {
                F87MacroLibraryEntry entry = _library.Import(dialog.FileName);
                RefreshEntries(entry.Path);
                SetStatus("已导入本机宏 · 未写入键盘。", false);
            }
            catch (Exception error)
            {
                SetStatus("导入失败 · " + error.Message, true);
            }
        }

        private void ExportSelected()
        {
            F87MacroLibraryEntry entry = SelectedEntry();
            if (entry == null || !entry.IsValid)
            {
                return;
            }

            SaveFileDialog dialog = new SaveFileDialog
            {
                Title = "导出 PulseDrive 本机宏",
                Filter = "PulseDrive 宏 (*.pdm)|*.pdm",
                DefaultExt = ".pdm",
                AddExtension = true,
                FileName = SafeFileName(entry.Macro.Name)
            };
            if (dialog.ShowDialog(this) != true)
            {
                return;
            }

            try
            {
                _library.Export(entry.Path, dialog.FileName);
                SetStatus("宏已导出 · 私有 .pdm 格式。", false);
            }
            catch (Exception error)
            {
                SetStatus("导出失败 · " + error.Message, true);
            }
        }

        private void CopySelected()
        {
            F87MacroLibraryEntry entry = SelectedEntry();
            if (entry == null || !entry.IsValid)
            {
                return;
            }

            string name = PromptForName("复制宏", entry.Macro.Name + " 副本");
            if (name == null)
            {
                return;
            }
            try
            {
                F87MacroLibraryEntry copy = _library.Copy(entry.Path, name);
                RefreshEntries(copy.Path);
                SetStatus("宏已复制到本机库。", false);
            }
            catch (Exception error)
            {
                SetStatus("复制失败 · " + error.Message, true);
            }
        }

        private void RenameSelected()
        {
            F87MacroLibraryEntry entry = SelectedEntry();
            if (entry == null || !entry.IsValid)
            {
                return;
            }

            string name = PromptForName("重命名宏", entry.Macro.Name);
            if (name == null)
            {
                return;
            }
            if (!String.Equals(
                    entry.Macro.Name,
                    name,
                    StringComparison.OrdinalIgnoreCase) &&
                !F87MacroReferenceSafety.CanModify(
                    this,
                    entry.Macro.Name,
                    "重命名"))
            {
                return;
            }
            try
            {
                F87MacroLibraryEntry renamed = _library.Rename(entry.Path, name);
                RefreshEntries(renamed.Path);
                SetStatus("宏已重命名。", false);
            }
            catch (Exception error)
            {
                SetStatus("重命名失败 · " + error.Message, true);
            }
        }

        private void DeleteSelected()
        {
            F87MacroLibraryEntry entry = SelectedEntry();
            if (entry == null)
            {
                return;
            }

            string name = entry.IsValid ? entry.Macro.Name : Path.GetFileName(entry.Path);
            if (entry.IsValid &&
                !F87MacroReferenceSafety.CanModify(this, entry.Macro.Name, "删除"))
            {
                return;
            }
            if (MessageBox.Show(
                this,
                "删除本机宏“" + name + "”？此操作无法撤销。",
                "删除宏",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning) != MessageBoxResult.Yes)
            {
                return;
            }

            try
            {
                _library.Delete(entry.Path);
                RefreshEntries(null);
                SetStatus("宏已从本机库删除。", false);
            }
            catch (Exception error)
            {
                SetStatus("删除失败 · " + error.Message, true);
            }
        }

        private void RefreshEntries(string selectedPath)
        {
            _entries.Clear();
            _entries.AddRange(_library.List());
            _entriesView.Items.Clear();
            int selectedIndex = -1;
            for (int index = 0; index < _entries.Count; index++)
            {
                F87MacroLibraryEntry entry = _entries[index];
                string label;
                if (entry.IsValid)
                {
                    label = String.Format(
                        CultureInfo.CurrentCulture,
                        "{0}    {1} ms    {2} 个事件",
                        entry.Macro.Name,
                        entry.Macro.DurationMilliseconds,
                        entry.Macro.Events.Count);
                    string references =
                        F87MacroReferenceSafety.DescribeReferences(
                            entry.Macro.Name);
                    if (references != null)
                    {
                        label += "    被指派: " + references;
                    }
                }
                else
                {
                    label = "[损坏] " + Path.GetFileName(entry.Path) + "    " + entry.LoadError;
                }
                _entriesView.Items.Add(label);
                if (selectedPath != null &&
                    String.Equals(
                        entry.Path,
                        Path.GetFullPath(selectedPath),
                        StringComparison.OrdinalIgnoreCase))
                {
                    selectedIndex = index;
                }
            }
            if (selectedIndex >= 0)
            {
                _entriesView.SelectedIndex = selectedIndex;
            }
            UpdateCommands();
        }

        private F87MacroLibraryEntry SelectedEntry()
        {
            int index = _entriesView.SelectedIndex;
            return index >= 0 && index < _entries.Count ? _entries[index] : null;
        }

        private void UpdateCommands()
        {
            F87MacroLibraryEntry entry = SelectedEntry();
            bool selected = entry != null;
            bool valid = selected && entry.IsValid;
            _edit.IsEnabled = valid;
            _export.IsEnabled = valid;
            _copy.IsEnabled = valid;
            _rename.IsEnabled = valid;
            _delete.IsEnabled = selected;
        }

        private string NextDefaultName()
        {
            HashSet<string> names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (F87MacroLibraryEntry entry in _library.List())
            {
                if (entry.IsValid)
                {
                    names.Add(entry.Macro.Name);
                }
            }

            string name = "新建宏";
            int suffix = 2;
            while (names.Contains(name))
            {
                name = "新建宏 " + suffix.ToString(CultureInfo.InvariantCulture);
                suffix++;
            }
            return name;
        }

        private string PromptForName(string title, string initial)
        {
            Window dialog = new Window
            {
                Title = title,
                Width = 380,
                Height = 190,
                ResizeMode = ResizeMode.NoResize,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Owner = this,
                Background = WhiteBrush,
                FontFamily = new FontFamily("Segoe UI")
            };
            Grid grid = new Grid { Margin = new Thickness(18) };
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            dialog.Content = grid;
            grid.Children.Add(new TextBlock
            {
                Text = "宏名称",
                Foreground = TextBrush,
                Margin = new Thickness(0, 0, 0, 6)
            });
            TextBox name = new TextBox
            {
                Text = initial,
                Height = 34,
                MaxLength = F87Macro.MaximumNameLength,
                VerticalContentAlignment = VerticalAlignment.Center
            };
            AutomationProperties.SetName(name, "宏名称");
            Grid.SetRow(name, 1);
            grid.Children.Add(name);
            StackPanel buttons = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(0, 12, 0, 0)
            };
            Button cancel = CreateButton("取消", WhiteBrush, AccentBrush);
            cancel.BorderBrush = MacroBorderBrush;
            cancel.BorderThickness = new Thickness(1);
            cancel.IsCancel = true;
            buttons.Children.Add(cancel);
            Button accept = CreateButton("确定", AccentBrush, WhiteBrush);
            accept.Margin = new Thickness(8, 0, 0, 0);
            accept.IsDefault = true;
            accept.Click += delegate { dialog.DialogResult = true; };
            buttons.Children.Add(accept);
            Grid.SetRow(buttons, 2);
            grid.Children.Add(buttons);
            name.SelectAll();
            name.Focus();
            return dialog.ShowDialog() == true ? name.Text : null;
        }

        private static string SafeFileName(string value)
        {
            char[] invalid = Path.GetInvalidFileNameChars();
            char[] name = value.ToCharArray();
            for (int index = 0; index < name.Length; index++)
            {
                if (Array.IndexOf(invalid, name[index]) >= 0 || Char.IsControl(name[index]))
                {
                    name[index] = '_';
                }
            }
            string safe = new string(name).Trim().TrimEnd('.');
            if (safe.Length == 0)
            {
                return "macro";
            }

            string stem = Path.GetFileNameWithoutExtension(safe);
            string[] reserved = {
                "CON", "PRN", "AUX", "NUL", "COM1", "COM2", "COM3", "COM4", "COM5",
                "COM6", "COM7", "COM8", "COM9", "LPT1", "LPT2", "LPT3", "LPT4",
                "LPT5", "LPT6", "LPT7", "LPT8", "LPT9"
            };
            foreach (string reservedName in reserved)
            {
                if (String.Equals(stem, reservedName, StringComparison.OrdinalIgnoreCase))
                {
                    return "_" + safe;
                }
            }
            return safe;
        }

        private void SetStatus(string value, bool isError)
        {
            _status.Text = value;
            _status.Foreground = isError ? Brush("#A13F35") : MutedBrush;
        }

        private static Button CreateButton(string text, Brush background, Brush foreground)
        {
            return new Button
            {
                Content = text,
                Background = background,
                Foreground = foreground,
                BorderBrush = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Padding = new Thickness(13, 8, 13, 8),
                MinHeight = 34,
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                Cursor = Cursors.Hand
            };
        }

        private static Brush Brush(string value)
        {
            return new SolidColorBrush((Color)ColorConverter.ConvertFromString(value));
        }
    }

    internal static class F87MacroReferenceSafety
    {
        public static bool CanModify(
            Window owner,
            string macroName,
            string operation)
        {
            IList<F87MacroAssignmentReference> references;
            try
            {
                references = FindReferences(macroName);
            }
            catch (Exception error)
            {
                MessageBox.Show(
                    owner,
                    "无法读取本机键位草稿，已阻止" + operation + "以避免破坏未知宏引用。\n" +
                        error.Message,
                    operation + "宏",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
                return false;
            }

            if (references.Count == 0)
            {
                return true;
            }

            MessageBox.Show(
                owner,
                "宏“" + macroName + "”仍被本机键位草稿引用：" +
                    FormatReferences(references) +
                    "。\n请先在键位草稿中更换或清除这些引用；本机草稿不会同步到键盘。",
                operation + "宏",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
            return false;
        }

        public static string DescribeReferences(string macroName)
        {
            IList<F87MacroAssignmentReference> references;
            try
            {
                references = FindReferences(macroName);
            }
            catch (Exception)
            {
                return "引用状态未知";
            }

            return references.Count == 0
                ? null
                : FormatReferences(references);
        }

        private static IList<F87MacroAssignmentReference> FindReferences(
            string macroName)
        {
            string path = Path.Combine(
                Environment.GetFolderPath(
                    Environment.SpecialFolder.LocalApplicationData),
                "PulseDrive",
                "keyboard",
                "current.pdassign");
            F87KeyAssignmentDraftStore store =
                new F87KeyAssignmentDraftStore(path);
            return store.Exists
                ? store.Load().FindMacroReferences(macroName)
                : new List<F87MacroAssignmentReference>().AsReadOnly();
        }

        private static string FormatReferences(
            IList<F87MacroAssignmentReference> references)
        {
            List<string> locations = new List<string>(references.Count);
            foreach (F87MacroAssignmentReference reference in references)
            {
                string layer = reference.Layer == F87KeyAssignmentLayer.Key
                    ? "KEY"
                    : "FN1";
                locations.Add(
                    layer + " K" +
                    reference.KeyNumber.ToString(CultureInfo.InvariantCulture));
            }
            return String.Join("、", locations.ToArray());
        }
    }
}
