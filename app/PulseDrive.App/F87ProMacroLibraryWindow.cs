using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using PulseDrive.Core.Profiles;

using MessageBox = PulseDrive.App.DriverDialog;

namespace PulseDrive.App
{
    internal sealed class F87ProMacroLibraryWindow : Window
    {
        private static readonly Brush TextBrush = AulaF87Theme.Text;
        private static readonly Brush MutedBrush = AulaF87Theme.Muted;
        private static readonly Brush MacroBorderBrush = AulaF87Theme.Line;
        private static readonly Brush WhiteBrush = AulaF87Theme.Fill;

        private readonly F87MacroLibrary _library;
        private readonly ListView _entriesView;
        private readonly TextBlock _status;
        private readonly Button _edit;
        private readonly Button _export;
        private readonly Button _copy;
        private readonly Button _rename;
        private readonly Button _delete;
        private readonly Grid _contentGrid;
        private readonly Border _detailPane;
        private readonly TextBlock _detailName;
        private readonly TextBlock _detailMeta;
        private readonly Border _detailArtworkFrame;
        private readonly Image _detailArtwork;
        private readonly Border _emptyState;
        private readonly Grid _pageContentRoot;
        private readonly Grid _editorOverlay;
        private readonly Border _editorSurface;
        private Window _interactionOwner;
        private F87ProMacroWindow _embeddedEditor;
        private string _editingPath;
        private readonly List<F87MacroLibraryEntry> _entries =
            new List<F87MacroLibraryEntry>();

        public F87ProMacroLibraryWindow()
            : this(Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "PulseDrive",
                "macros"))
        {
        }

        internal F87ProMacroLibraryWindow(string directory)
        {
            if (String.IsNullOrWhiteSpace(directory))
            {
                throw new ArgumentException("宏目录不能为空。", "directory");
            }
            Title = "F87 Pro 本地宏库";
            Width = 980;
            Height = 620;
            MinWidth = 620;
            MinHeight = 420;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            AulaF87Theme.Apply(this);

            _library = new F87MacroLibrary(directory);
            _interactionOwner = this;

            Grid root = new Grid
            {
                Margin = new Thickness(16),
                MinHeight = 420
            };
            AutomationProperties.SetName(root, "F87 Pro 宏设置");
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            DockPanel heading = new DockPanel { LastChildFill = true };
            Button create = CreateButton("新建");
            create.MinWidth = 76;
            create.Click += delegate { CreateMacro(); };
            DockPanel.SetDock(create, Dock.Right);
            heading.Children.Add(create);
            StackPanel headingText = new StackPanel
            {
                VerticalAlignment = VerticalAlignment.Center
            };
            headingText.Children.Add(new TextBlock
            {
                Text = "宏列表",
                FontSize = 18,
                FontWeight = FontWeights.ExtraBold,
                Foreground = TextBrush
            });
            headingText.Children.Add(new TextBlock
            {
                Text = "PulseDrive 私有 .pdm 文件 · 不写入键盘",
                FontSize = 11,
                Foreground = MutedBrush,
                Margin = new Thickness(0, 3, 0, 0)
            });
            heading.Children.Add(headingText);
            Border headingBand = new Border
            {
                BorderBrush = MacroBorderBrush,
                BorderThickness = new Thickness(0, 0, 0, 1),
                Padding = new Thickness(0, 0, 0, 12),
                Margin = new Thickness(0, 0, 0, 12),
                Child = heading
            };
            Grid.SetRow(headingBand, 0);
            root.Children.Add(headingBand);

            WrapPanel actions = new WrapPanel { Margin = new Thickness(0, 0, 0, 10) };
            Button import = CreateButton("导入");
            import.Click += delegate { ImportMacro(); };
            actions.Children.Add(import);
            _edit = CreateButton("编辑");
            _edit.Margin = new Thickness(6, 0, 0, 0);
            _edit.Click += delegate { EditSelected(); };
            actions.Children.Add(_edit);
            _export = CreateButton("导出");
            _export.Margin = new Thickness(6, 0, 0, 0);
            _export.Click += delegate { ExportSelected(); };
            actions.Children.Add(_export);
            _copy = CreateButton("复制");
            _copy.Margin = new Thickness(6, 0, 0, 0);
            _copy.Click += delegate { CopySelected(); };
            actions.Children.Add(_copy);
            _rename = CreateButton("改名");
            _rename.Margin = new Thickness(6, 0, 0, 0);
            _rename.Click += delegate { RenameSelected(); };
            actions.Children.Add(_rename);
            _delete = CreateButton("删除");
            _delete.Margin = new Thickness(6, 0, 0, 0);
            _delete.Click += delegate { DeleteSelected(); };
            actions.Children.Add(_delete);
            Grid.SetRow(actions, 1);
            root.Children.Add(actions);

            _contentGrid = new Grid();
            _contentGrid.ColumnDefinitions.Add(new ColumnDefinition
            {
                Width = new GridLength(1, GridUnitType.Star)
            });
            _contentGrid.ColumnDefinitions.Add(new ColumnDefinition
            {
                Width = new GridLength(0)
            });
            _entriesView = new ListView
            {
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                HorizontalContentAlignment = HorizontalAlignment.Stretch
            };
            AutomationProperties.SetName(_entriesView, "本地宏列表");
            _entriesView.ItemContainerStyle = CreateEntryContainerStyle();
            _entriesView.SelectionChanged += delegate
            {
                UpdateCommands();
                UpdateSelectedDetails();
            };
            _entriesView.AddHandler(
                Mouse.MouseUpEvent,
                new MouseButtonEventHandler(OnEntryMouseLeftButtonUp),
                true);
            Grid listSurface = new Grid();
            listSurface.Children.Add(_entriesView);
            _emptyState = new Border
            {
                Background = Brushes.Transparent,
                Visibility = Visibility.Collapsed,
                Child = CreateEmptyState()
            };
            listSurface.Children.Add(_emptyState);
            _contentGrid.Children.Add(listSurface);

            _detailName = new TextBlock
            {
                Text = "尚未选择宏",
                FontSize = 16,
                FontWeight = FontWeights.SemiBold,
                Foreground = TextBrush,
                TextWrapping = TextWrapping.Wrap
            };
            _detailMeta = new TextBlock
            {
                Foreground = MutedBrush,
                FontSize = 12,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 8, 0, 0)
            };
            StackPanel detailContent = new StackPanel
            {
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center,
                MaxWidth = 320
            };
            detailContent.Children.Add(_detailName);
            detailContent.Children.Add(_detailMeta);
            _detailArtworkFrame = new Border
            {
                Width = 220,
                Height = 220,
                CornerRadius = new CornerRadius(6),
                Margin = new Thickness(0, 18, 0, 0),
                ClipToBounds = true
            };
            StackPanel artworkContent = new StackPanel
            {
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            _detailArtwork = new Image
            {
                Width = 80,
                Height = 87,
                Stretch = Stretch.Uniform,
                HorizontalAlignment = HorizontalAlignment.Center
            };
            artworkContent.Children.Add(_detailArtwork);
            artworkContent.Children.Add(new TextBlock
            {
                Text = "编辑",
                FontSize = 14,
                Foreground = TextBrush,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 12, 0, 0)
            });
            _detailArtworkFrame.Child = artworkContent;
            detailContent.Children.Add(_detailArtworkFrame);
            _detailPane = new Border
            {
                Background = DriverTheme.Surface,
                BorderBrush = MacroBorderBrush,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(24),
                Margin = new Thickness(12, 0, 0, 0),
                Visibility = Visibility.Collapsed,
                Child = detailContent
            };
            RefreshDetailArtwork();
            Grid.SetColumn(_detailPane, 1);
            _contentGrid.Children.Add(_detailPane);
            Grid.SetRow(_contentGrid, 2);
            root.Children.Add(_contentGrid);

            _status = new TextBlock
            {
                Text = "宏保存在本机 · 不会写入键盘",
                Foreground = MutedBrush,
                FontSize = 11,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            Border statusBand = new Border
            {
                BorderBrush = MacroBorderBrush,
                BorderThickness = new Thickness(0, 1, 0, 0),
                Padding = new Thickness(0, 10, 0, 0),
                Margin = new Thickness(0, 10, 0, 0),
                Child = _status
            };
            Grid.SetRow(statusBand, 3);
            root.Children.Add(statusBand);

            _pageContentRoot = root;
            DriverTheme.AppearanceChanged += RefreshDetailArtwork;
            Closed += OnClosed;
            Grid host = new Grid();
            host.Children.Add(root);
            _editorSurface = new Border
            {
                Background = DriverTheme.ModalSurface,
                BorderBrush = MacroBorderBrush,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Margin = new Thickness(32, 24, 32, 24),
                HorizontalAlignment = HorizontalAlignment.Stretch,
                VerticalAlignment = VerticalAlignment.Stretch,
                MaxWidth = 1100,
                MaxHeight = 720
            };
            _editorOverlay = new Grid
            {
                Background = DriverTheme.OverlaySurface,
                Visibility = Visibility.Collapsed,
                Focusable = true
            };
            AutomationProperties.SetName(_editorOverlay, "宏编辑遮罩");
            AutomationProperties.SetAutomationId(_editorOverlay, "F87MacroEditorOverlay");
            KeyboardNavigation.SetTabNavigation(
                _editorOverlay,
                KeyboardNavigationMode.Cycle);
            _editorOverlay.Children.Add(_editorSurface);
            host.Children.Add(_editorOverlay);
            Content = host;

            RefreshEntries(null);
        }

        internal FrameworkElement DetachContentForEmbedding(Window interactionOwner)
        {
            if (interactionOwner == null)
            {
                throw new ArgumentNullException("interactionOwner");
            }
            FrameworkElement content = Content as FrameworkElement;
            if (content == null)
            {
                throw new InvalidOperationException("宏列表内容已经被移除。");
            }
            Content = null;
            DriverTheme.ApplyScope(content, false);
            _interactionOwner = interactionOwner;
            interactionOwner.Closed += OnInteractionOwnerClosed;
            return content;
        }

        private void RefreshDetailArtwork()
        {
            bool dark = DriverTheme.IsDarkAppearance;
            _detailArtworkFrame.Background = new ImageBrush(LoadOfficialImage(
                dark
                    ? "PulseDrive.App.Assets.OfficialAtk.macro-grid-dark.png"
                    : "PulseDrive.App.Assets.OfficialAtk.macro-grid-light.png"))
            {
                Stretch = Stretch.UniformToFill,
                AlignmentX = AlignmentX.Center,
                AlignmentY = AlignmentY.Center
            };
            _detailArtwork.Source = LoadOfficialImage(
                dark
                    ? "PulseDrive.App.Assets.OfficialAtk.macro-hints.macro-edit-dark.png"
                    : "PulseDrive.App.Assets.OfficialAtk.macro-hints.macro-edit-light.png");
        }

        private static BitmapImage LoadOfficialImage(string resourceName)
        {
            using (Stream stream = typeof(F87ProMacroLibraryWindow).Assembly
                .GetManifestResourceStream(resourceName))
            {
                if (stream == null)
                {
                    throw new InvalidOperationException(
                        "Missing official ATK macro artwork: " + resourceName);
                }
                BitmapImage image = new BitmapImage();
                image.BeginInit();
                image.CacheOption = BitmapCacheOption.OnLoad;
                image.StreamSource = stream;
                image.EndInit();
                image.Freeze();
                return image;
            }
        }

        private void OnClosed(object sender, EventArgs eventArgs)
        {
            DriverTheme.AppearanceChanged -= RefreshDetailArtwork;
            if (_interactionOwner != null &&
                !Object.ReferenceEquals(_interactionOwner, this))
            {
                _interactionOwner.Closed -= OnInteractionOwnerClosed;
            }
        }

        private void OnInteractionOwnerClosed(object sender, EventArgs eventArgs)
        {
            DriverTheme.AppearanceChanged -= RefreshDetailArtwork;
            if (_interactionOwner != null)
            {
                _interactionOwner.Closed -= OnInteractionOwnerClosed;
            }
        }

        private static Style CreateEntryContainerStyle()
        {
            Style style = new Style(typeof(ListViewItem));
            style.Setters.Add(new Setter(Control.BackgroundProperty, Brushes.Transparent));
            style.Setters.Add(new Setter(Control.BorderBrushProperty, MacroBorderBrush));
            style.Setters.Add(new Setter(Control.BorderThicknessProperty, new Thickness(1)));
            style.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(12, 10, 12, 10)));
            style.Setters.Add(new Setter(Control.MarginProperty, new Thickness(0, 0, 0, 8)));
            style.Setters.Add(new Setter(Control.HorizontalContentAlignmentProperty, HorizontalAlignment.Stretch));
            ControlTemplate template = new ControlTemplate(typeof(ListViewItem));
            FrameworkElementFactory chrome = new FrameworkElementFactory(typeof(Border));
            chrome.Name = "MacroEntryChrome";
            chrome.SetValue(Border.BackgroundProperty,
                new TemplateBindingExtension(Control.BackgroundProperty));
            chrome.SetValue(Border.BorderBrushProperty,
                new TemplateBindingExtension(Control.BorderBrushProperty));
            chrome.SetValue(Border.BorderThicknessProperty,
                new TemplateBindingExtension(Control.BorderThicknessProperty));
            chrome.SetValue(Border.CornerRadiusProperty, new CornerRadius(6));
            chrome.SetValue(Border.PaddingProperty,
                new TemplateBindingExtension(Control.PaddingProperty));
            FrameworkElementFactory content = new FrameworkElementFactory(typeof(ContentPresenter));
            content.SetValue(ContentPresenter.HorizontalAlignmentProperty,
                new TemplateBindingExtension(Control.HorizontalContentAlignmentProperty));
            content.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            chrome.AppendChild(content);
            template.VisualTree = chrome;
            style.Setters.Add(new Setter(Control.TemplateProperty, template));
            Trigger selected = new Trigger
            {
                Property = ListViewItem.IsSelectedProperty,
                Value = true
            };
            selected.Setters.Add(new Setter(Control.BackgroundProperty, AulaF87Theme.AccentSoft));
            selected.Setters.Add(new Setter(Control.BorderBrushProperty, AulaF87Theme.Accent));
            style.Triggers.Add(selected);
            Trigger hovered = new Trigger
            {
                Property = UIElement.IsMouseOverProperty,
                Value = true
            };
            hovered.Setters.Add(new Setter(Control.BorderBrushProperty, AulaF87Theme.Accent));
            style.Triggers.Add(hovered);
            return style;
        }

        private FrameworkElement CreateEmptyState()
        {
            StackPanel empty = new StackPanel
            {
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(20)
            };
            TextBlock icon = (TextBlock)DriverTheme.Icon("\uE7B8", 26);
            icon.Foreground = MutedBrush;
            icon.HorizontalAlignment = HorizontalAlignment.Center;
            icon.Margin = new Thickness(0, 0, 0, 8);
            empty.Children.Add(icon);
            empty.Children.Add(new TextBlock
            {
                Text = "暂无宏",
                Foreground = TextBrush,
                FontSize = 14,
                FontWeight = FontWeights.SemiBold,
                HorizontalAlignment = HorizontalAlignment.Center
            });
            Button create = CreateButton("新建宏");
            create.Margin = new Thickness(0, 12, 0, 0);
            create.Click += delegate { CreateMacro(); };
            empty.Children.Add(create);
            return empty;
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
            if (_embeddedEditor != null)
            {
                return;
            }

            F87ProMacroWindow window = new F87ProMacroWindow(
                entry.Macro,
                entry.Path,
                _library);
            FrameworkElement editorContent =
                window.DetachContentForEmbedding(_interactionOwner, CloseEmbeddedEditor);
            _embeddedEditor = window;
            _editingPath = entry.Path;
            _editorSurface.Child = editorContent;
            _pageContentRoot.IsEnabled = false;
            _editorOverlay.Visibility = Visibility.Visible;
            AttachEditorInputGuards();
            DriverTheme.EnterEditor(_editorSurface);
            window.FocusEditor();
        }

        private void CloseEmbeddedEditor()
        {
            if (_embeddedEditor == null)
            {
                return;
            }

            string selectedPath = _editingPath;
            DetachEditorInputGuards();
            _editorSurface.Child = null;
            _embeddedEditor = null;
            _editingPath = null;
            _editorOverlay.Visibility = Visibility.Collapsed;
            _pageContentRoot.IsEnabled = true;
            RefreshEntries(selectedPath);
            _entriesView.Focus();
        }

        private void AttachEditorInputGuards()
        {
            if (_interactionOwner == null || Object.ReferenceEquals(_interactionOwner, this))
            {
                return;
            }
            _interactionOwner.PreviewMouseDown += OnInteractionOwnerPreviewMouseDown;
            _interactionOwner.PreviewKeyDown += OnInteractionOwnerPreviewKeyDown;
        }

        private void DetachEditorInputGuards()
        {
            if (_interactionOwner == null || Object.ReferenceEquals(_interactionOwner, this))
            {
                return;
            }
            _interactionOwner.PreviewMouseDown -= OnInteractionOwnerPreviewMouseDown;
            _interactionOwner.PreviewKeyDown -= OnInteractionOwnerPreviewKeyDown;
        }

        private void OnInteractionOwnerPreviewMouseDown(
            object sender,
            MouseButtonEventArgs eventArgs)
        {
            if (_editorOverlay.Visibility == Visibility.Visible &&
                !IsInsideEditorOverlay(eventArgs.OriginalSource as DependencyObject))
            {
                eventArgs.Handled = true;
            }
        }

        private void OnInteractionOwnerPreviewKeyDown(
            object sender,
            KeyEventArgs eventArgs)
        {
            if (_editorOverlay.Visibility != Visibility.Visible)
            {
                return;
            }
            if (eventArgs.Key == Key.Escape)
            {
                if (_embeddedEditor != null &&
                    !_embeddedEditor.TryHandleEscapeForEmbedding())
                {
                    return;
                }
                eventArgs.Handled = true;
                return;
            }
            if (!IsInsideEditorOverlay(eventArgs.OriginalSource as DependencyObject))
            {
                eventArgs.Handled = true;
            }
        }

        private bool IsInsideEditorOverlay(DependencyObject element)
        {
            DependencyObject current = element;
            while (current != null)
            {
                if (Object.ReferenceEquals(current, _editorOverlay))
                {
                    return true;
                }
                current = current is Visual
                    ? VisualTreeHelper.GetParent(current)
                    : LogicalTreeHelper.GetParent(current);
            }
            return false;
        }

        private void ImportMacro()
        {
            OpenFileDialog dialog = new OpenFileDialog
            {
                Title = "导入 PulseDrive 本机宏",
                Filter = "PulseDrive 宏 (*.pdm)|*.pdm|所有文件 (*.*)|*.*",
                CheckFileExists = true
            };
            if (dialog.ShowDialog(_interactionOwner) != true)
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
            if (dialog.ShowDialog(_interactionOwner) != true)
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
                    _interactionOwner,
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
                !F87MacroReferenceSafety.CanModify(_interactionOwner, entry.Macro.Name, "删除"))
            {
                return;
            }
            if (MessageBox.Show(
                _interactionOwner,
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
                StackPanel row = new StackPanel();
                if (entry.IsValid)
                {
                    row.Children.Add(new TextBlock
                    {
                        Text = entry.Macro.Name,
                        Foreground = TextBrush,
                        FontWeight = FontWeights.SemiBold,
                        FontSize = 13,
                        TextTrimming = TextTrimming.CharacterEllipsis
                    });
                    string metadata = String.Format(
                        CultureInfo.CurrentCulture,
                        "{0} ms    {1} 个事件",
                        entry.Macro.DurationMilliseconds,
                        entry.Macro.Events.Count);
                    string references =
                        F87MacroReferenceSafety.DescribeReferences(
                            entry.Macro.Name);
                    if (references != null)
                    {
                        metadata += "    被指派: " + references;
                    }
                    row.Children.Add(new TextBlock
                    {
                        Text = metadata,
                        Foreground = MutedBrush,
                        FontSize = 11,
                        Margin = new Thickness(0, 3, 0, 0),
                        TextTrimming = TextTrimming.CharacterEllipsis
                    });
                }
                else
                {
                    row.Children.Add(new TextBlock
                    {
                        Text = "无法读取 · " + Path.GetFileName(entry.Path),
                        Foreground = DriverTheme.Danger,
                        FontWeight = FontWeights.SemiBold,
                        FontSize = 13,
                        TextTrimming = TextTrimming.CharacterEllipsis
                    });
                    row.Children.Add(new TextBlock
                    {
                        Text = entry.LoadError,
                        Foreground = MutedBrush,
                        FontSize = 11,
                        Margin = new Thickness(0, 3, 0, 0),
                        TextTrimming = TextTrimming.CharacterEllipsis
                    });
                }
                ListViewItem item = new ListViewItem
                {
                    Content = row,
                    ToolTip = entry.IsValid
                        ? entry.Macro.Name
                        : Path.GetFileName(entry.Path)
                };
                AutomationProperties.SetName(item, entry.IsValid
                    ? entry.Macro.Name
                    : "无法读取 " + Path.GetFileName(entry.Path));
                _entriesView.Items.Add(item);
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
            UpdateSelectedDetails();
        }

        private F87MacroLibraryEntry SelectedEntry()
        {
            int index = _entriesView.SelectedIndex;
            return index >= 0 && index < _entries.Count ? _entries[index] : null;
        }

        private void OnEntryMouseLeftButtonUp(object sender, MouseButtonEventArgs eventArgs)
        {
            if (eventArgs.ChangedButton != MouseButton.Left)
            {
                return;
            }

            DependencyObject source = eventArgs.OriginalSource as DependencyObject;
            ListViewItem item = source as ListViewItem;
            if (item == null && source != null)
            {
                item = ItemsControl.ContainerFromElement(_entriesView, source) as ListViewItem;
            }
            if (item != null && item.IsSelected)
            {
                EditSelected();
            }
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
            if (_entries.Count == 0)
            {
                _contentGrid.ColumnDefinitions[0].Width =
                    new GridLength(1, GridUnitType.Star);
                _contentGrid.ColumnDefinitions[1].Width = new GridLength(0);
                _entriesView.Visibility = Visibility.Collapsed;
                _emptyState.Visibility = Visibility.Visible;
                _detailPane.Visibility = Visibility.Collapsed;
            }
            else
            {
                _contentGrid.ColumnDefinitions[0].Width =
                    new GridLength(2, GridUnitType.Star);
                _contentGrid.ColumnDefinitions[1].Width =
                    new GridLength(3, GridUnitType.Star);
                _entriesView.Visibility = Visibility.Visible;
                _emptyState.Visibility = Visibility.Collapsed;
                _detailPane.Visibility = Visibility.Visible;
            }
        }

        private void UpdateSelectedDetails()
        {
            F87MacroLibraryEntry entry = SelectedEntry();
            if (entry == null)
            {
                _detailName.Text = "选择宏";
                _detailMeta.Text = String.Empty;
                _detailArtworkFrame.Visibility = Visibility.Visible;
                return;
            }
            if (!entry.IsValid)
            {
                _detailName.Text = "无法读取此宏";
                _detailMeta.Text = Path.GetFileName(entry.Path) + Environment.NewLine +
                    entry.LoadError;
                _detailArtworkFrame.Visibility = Visibility.Collapsed;
                return;
            }
            _detailName.Text = entry.Macro.Name;
            _detailMeta.Text = String.Format(
                CultureInfo.CurrentCulture,
                "{0} 毫秒    {1} 个事件",
                entry.Macro.DurationMilliseconds,
                entry.Macro.Events.Count);
            _detailArtworkFrame.Visibility = Visibility.Visible;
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
                Owner = _interactionOwner
            };
            AulaF87Theme.Apply(dialog);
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
                Height = 21,
                MinHeight = 0,
                Padding = new Thickness(6, 0, 6, 0),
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
            Button cancel = CreateButton("取消");
            cancel.IsCancel = true;
            buttons.Children.Add(cancel);
            Button accept = CreateButton("确定");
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
            _status.Foreground = isError ? DriverTheme.Danger : MutedBrush;
        }

        private static Button CreateButton(string text)
        {
            Button button = new Button
            {
                Content = text,
                Padding = new Thickness(12, 0, 12, 0),
                Height = 26,
                MinHeight = 0,
                FontSize = 12,
                VerticalAlignment = VerticalAlignment.Center,
                Cursor = Cursors.Hand
            };
            AutomationProperties.SetName(button, text);
            return button;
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
