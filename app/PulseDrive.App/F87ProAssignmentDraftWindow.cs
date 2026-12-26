using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;
using PulseDrive.Core.Devices.Aula;
using PulseDrive.Core.Profiles;
using PulseDrive.Core.Transport;

using MessageBox = PulseDrive.App.DriverDialog;

namespace PulseDrive.App
{
    internal sealed class F87ProAssignmentDraftWindow : Window
    {
        private static readonly Brush TextBrush = DriverTheme.Text;
        private static readonly Brush MutedBrush = DriverTheme.Secondary;
        private static readonly Brush BorderColorBrush = DriverTheme.Line;
        private static readonly Brush AccentBrush = DriverTheme.Accent;
        private static readonly Brush WarningBrush = DriverTheme.Warning;

        private readonly ComboBox _layer;
        private readonly ComboBox _key;
        private readonly ComboBox _kind;
        private readonly ComboBox _value;
        private readonly ComboBox _macroValue;
        private readonly Grid _root;
        private readonly Border _headingBand;
        private readonly Grid _toolbar;
        private readonly ScrollViewer _editorScroll;
        private readonly WrapPanel _kindCategories;
        private readonly Grid _kindGroupBar;
        private readonly Border _kindGroupIndicator;
        private readonly TranslateTransform _kindGroupIndicatorTransform;
        private readonly Button _keyboardKindGroupButton;
        private readonly Button _extendedKindGroupButton;
        private readonly TextBlock _layerLabel;
        private readonly TextBlock _keyLabel;
        private readonly List<RadioButton> _kindButtons =
            new List<RadioButton>();
        private readonly TextBlock _macroReferenceStatus;
        private readonly TextBox _name;
        private readonly TextBlock _official;
        private readonly TextBlock _status;
        private readonly WrapPanel _assignmentActions;
        private readonly Button _writeDeviceButton;
        private readonly Button _readCurrentButton;
        private readonly Button _recoverButton;
        private readonly Button _closeButton;
        private readonly Button _resetDraftButton;
        private readonly Button _applyAssignmentButton;
        private readonly Button _restoreSelectionButton;
        private readonly Button _loadProfileButton;
        private readonly Button _copyProfileButton;
        private readonly Button _renameProfileButton;
        private readonly Button _deleteProfileButton;
        private readonly ComboBox _profileLibraryList;
        private readonly TextBox _profileName;
        private readonly F87MacroLibrary _macroLibrary;
        private IList<F87MacroLibraryEntry> _macroEntries =
            new List<F87MacroLibraryEntry>();
        private string _macroLibraryLoadError;
        private readonly F87KeyAssignmentDraftStore _draftStore;
        private readonly F87KeyAssignmentProfileLibrary _profileLibrary;
        private readonly F87ProWiredKeyAssignmentService _wiredAssignmentService;
        private HidEndpoint _wiredEndpoint;
        private readonly F87BoardService _board;
        private readonly HashSet<int> _selectedKeyNumbers =
            new HashSet<int> { 1 };
        private List<int> _loadedKeyNumbers = new List<int>();
        private F87KeyAssignmentDraft _draft;
        private F87KeyAssignmentLayer _loadedLayer;
        private int _loadedKeyNumber;
        private bool _hasPendingAssignmentEdits;
        private bool _hasPendingNameEdit;
        private bool _hasUnsavedDraftChanges;
        private bool _autosaveLoadFailed;
        private bool _restoredDraft;
        private string _autosaveLoadError;
        private bool _loading;
        private bool _updatingMacroValue;
        private bool _updatingProfileList;
        private bool _deviceWriteInProgress;
        private F87KeyAssignmentKind _lastExtendedKind =
            F87KeyAssignmentKind.Unassigned;
        private string _activeProfilePath;
        private string _pendingMacroReferenceName;
        private Window _dialogOwner;
        private bool _embedded;

        internal event Action<int, F87KeyAssignmentLayer> SelectionChanged;
        internal event Action<bool> OperationStateChanged;

        internal F87ProAssignmentDraftWindow(
            F87ProWiredKeyAssignmentService wiredAssignmentService,
            HidEndpoint wiredEndpoint, F87BoardService board)
            : this(wiredAssignmentService, wiredEndpoint, board, null)
        {
        }

        internal F87ProAssignmentDraftWindow(
            F87ProWiredKeyAssignmentService wiredAssignmentService,
            HidEndpoint wiredEndpoint, F87BoardService board,
            string localDataRoot)
        {
            if (localDataRoot != null &&
                String.IsNullOrWhiteSpace(localDataRoot))
            {
                throw new ArgumentException(
                    "本机键位数据目录不能为空。",
                    "localDataRoot");
            }
            _board = board;
            _wiredAssignmentService = wiredAssignmentService;
            _wiredEndpoint = wiredEndpoint;
            _draft = F87KeyAssignmentDraft.CreateOfficialBaseline();
            string localData = localDataRoot ?? Environment.GetFolderPath(
                Environment.SpecialFolder.LocalApplicationData);
            _draftStore = new F87KeyAssignmentDraftStore(Path.Combine(
                localData,
                "PulseDrive",
                "keyboard",
                "current.pdassign"));
            _profileLibrary = new F87KeyAssignmentProfileLibrary(Path.Combine(
                localData,
                "PulseDrive",
                "keyboard",
                "profiles"));
            _macroLibrary = new F87MacroLibrary(Path.Combine(
                localData,
                "PulseDrive",
                "macros"));
            try
            {
                if (_draftStore.Exists)
                {
                    _draft = _draftStore.Load();
                    _restoredDraft = true;
                }
            }
            catch (Exception error)
            {
                _autosaveLoadFailed = true;
                _autosaveLoadError = error.Message;
            }

            Title = "F87 Pro 键位指派草稿";
            Width = 930;
            Height = 680;
            MinWidth = 640;
            MinHeight = 460;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            DriverTheme.Apply(this);

            Grid root = _root = new Grid { Margin = new Thickness(16) };
            AutomationProperties.SetAutomationId(root, "F87AssignmentEditor");
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            Content = root;

            StackPanel heading = new StackPanel();
            heading.Children.Add(new TextBlock
            {
                Text = "F87 Pro 键位指派草稿",
                FontSize = 16,
                FontWeight = FontWeights.SemiBold,
                Foreground = TextBrush
            });
            heading.Children.Add(new TextBlock
            {
                Text = "KEY / FN1 草稿与有线设备映射",
                FontSize = 11,
                Foreground = MutedBrush,
                Margin = new Thickness(0, 3, 0, 0)
            });
            Border headingBand = _headingBand = new Border
            {
                BorderBrush = BorderColorBrush,
                BorderThickness = new Thickness(0, 0, 0, 1),
                Padding = new Thickness(0, 0, 0, 10),
                Margin = new Thickness(0, 0, 0, 12),
                Child = heading
            };
            Grid.SetRow(headingBand, 0);
            root.Children.Add(headingBand);

            Grid toolbar = _toolbar =
                new Grid { Margin = new Thickness(0, 0, 0, 12) };
            toolbar.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            toolbar.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            toolbar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(86) });
            toolbar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            toolbar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            toolbar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            toolbar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            TextBlock draftNameLabel = Label("草稿名称", 0);
            Grid.SetRow(draftNameLabel, 0);
            toolbar.Children.Add(draftNameLabel);
            _name = new TextBox
            {
                Height = 26,
                MinHeight = 0,
                Padding = new Thickness(7, 0, 7, 0),
                VerticalContentAlignment = VerticalAlignment.Center,
                Text = _draft.Name,
                Margin = new Thickness(8, 0, 8, 0)
            };
            AutomationProperties.SetName(_name, "键位草稿名称");
            _name.TextChanged += delegate { MarkDraftNamePending(); };
            Grid.SetColumn(_name, 1);
            Grid.SetRow(_name, 0);
            toolbar.Children.Add(_name);
            Button import = Button("导入", "从 .pdassign 文件读取离线草稿");
            import.Click += delegate { ImportDraft(); };
            Grid.SetColumn(import, 2);
            Grid.SetRow(import, 0);
            toolbar.Children.Add(import);
            Button export = Button("导出", "将当前离线草稿写入 .pdassign 文件");
            export.Margin = new Thickness(8, 0, 0, 0);
            export.Click += delegate { ExportDraft(); };
            Grid.SetColumn(export, 3);
            Grid.SetRow(export, 0);
            toolbar.Children.Add(export);
            Button official = Button("读取官方配置", "预览本机 AULA F87 PRO 的 profile.dct，不修改官方文件");
            official.Margin = new Thickness(8, 0, 0, 0);
            official.Click += delegate { ImportDraft(true); };
            Grid.SetColumn(official, 4);
            toolbar.Children.Add(official);

            WrapPanel profileBar = new WrapPanel
            {
                Orientation = Orientation.Horizontal,
                Margin = new Thickness(0, 8, 0, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            profileBar.Children.Add(new TextBlock
            {
                Text = "方案",
                FontSize = 12,
                Foreground = MutedBrush,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(8, 0, 8, 0)
            });
            _profileLibraryList = new ComboBox
            {
                Width = 196,
                Margin = new Thickness(0, 0, 0, 6),
                ToolTip = "PulseDrive 私有键位草稿库；不兼容声明、不切换板载档位"
            };
            AutomationProperties.SetName(_profileLibraryList, "本机键位方案");
            _profileLibraryList.SelectionChanged += delegate
            {
                OnProfileLibrarySelectionChanged();
                UpdateProfileLibraryButtons();
            };
            profileBar.Children.Add(_profileLibraryList);
            _profileName = new TextBox
            {
                Height = 21,
                MinHeight = 0,
                Width = 138,
                Margin = new Thickness(6, 0, 0, 6),
                Padding = new Thickness(7, 0, 7, 0),
                VerticalContentAlignment = VerticalAlignment.Center,
                Text = _draft.Name,
                ToolTip = "保存、复制或重命名时使用的本机方案名称"
            };
            AutomationProperties.SetName(_profileName, "本机键位方案名称");
            profileBar.Children.Add(_profileName);
            _loadProfileButton = Button(
                "载入",
                "将所选本机 .pdassign 方案载入当前草稿；不会写入键盘");
            _loadProfileButton.Margin = new Thickness(6, 0, 0, 6);
            _loadProfileButton.Click += delegate { LoadAssignmentProfile(); };
            profileBar.Children.Add(_loadProfileButton);
            Button saveProfile = Button(
                "保存方案",
                "按草稿名称创建或更新本机键位方案");
            saveProfile.Margin = new Thickness(6, 0, 0, 6);
            saveProfile.Click += delegate { SaveAssignmentProfile(); };
            profileBar.Children.Add(saveProfile);
            _copyProfileButton = Button(
                "复制",
                "复制所选本机键位方案，并使用草稿名称");
            _copyProfileButton.Margin = new Thickness(6, 0, 0, 6);
            _copyProfileButton.Click += delegate { CopyAssignmentProfile(); };
            profileBar.Children.Add(_copyProfileButton);
            _renameProfileButton = Button(
                "改名",
                "将所选本机键位方案改为当前草稿名称");
            _renameProfileButton.Margin = new Thickness(6, 0, 0, 6);
            _renameProfileButton.Click += delegate { RenameAssignmentProfile(); };
            profileBar.Children.Add(_renameProfileButton);
            _deleteProfileButton = Button(
                "删除",
                "仅删除所选本机方案文件，不影响键盘或当前草稿");
            _deleteProfileButton.Margin = new Thickness(6, 0, 0, 6);
            _deleteProfileButton.Click += delegate { DeleteAssignmentProfile(); };
            profileBar.Children.Add(_deleteProfileButton);
            Grid.SetRow(profileBar, 1);
            Grid.SetColumnSpan(profileBar, 5);
            toolbar.Children.Add(profileBar);
            Grid.SetRow(toolbar, 1);
            root.Children.Add(toolbar);

            Grid editor = new Grid
            {
                Background = Brushes.Transparent,
                Margin = new Thickness(0, 0, 0, 12)
            };
            editor.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(110) });
            editor.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            editor.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            editor.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            editor.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            editor.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            editor.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            editor.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            _layer = new ComboBox { Margin = new Thickness(8, 6, 8, 6) };
            _layer.Items.Add(new LayerOption("默认按键层", F87KeyAssignmentLayer.Key));
            _layer.Items.Add(new LayerOption("FN1层", F87KeyAssignmentLayer.Fn1));
            _layer.SelectedIndex = 0;
            _layer.SelectionChanged += OnTargetSelectionChanged;
            _layerLabel = AddEditorRow(editor, 0, "层", _layer);

            _key = new ComboBox { Margin = new Thickness(8, 6, 8, 6) };
            foreach (F87ProKeyboardLayoutKey key in F87ProKeyboardLayout.Official.Keys)
            {
                _key.Items.Add(new KeyOption(key));
            }
            _key.SelectedIndex = 0;
            _key.SelectionChanged += OnTargetSelectionChanged;
            AutomationProperties.SetName(_key, "物理键");
            _keyLabel = AddEditorRow(editor, 1, "物理键", _key);

            _kind = new ComboBox { Margin = new Thickness(8, 6, 8, 6) };
            _kind.Items.Add(new KindOption("未指派", F87KeyAssignmentKind.Unassigned));
            _kind.Items.Add(new KindOption("键盘键", F87KeyAssignmentKind.KeyboardKey));
            _kind.Items.Add(new KindOption("鼠标按键", F87KeyAssignmentKind.MouseButton));
            _kind.Items.Add(new KindOption("多媒体", F87KeyAssignmentKind.Media));
            _kind.Items.Add(new KindOption("内置功能", F87KeyAssignmentKind.Builtin));
            _kind.Items.Add(new KindOption("组合键", F87KeyAssignmentKind.Chord));
            _kind.Items.Add(new KindOption("设备宏", F87KeyAssignmentKind.Macro));
            _kind.Items.Add(new KindOption("官方原始值", F87KeyAssignmentKind.OfficialRaw));
            _kind.SelectionChanged += delegate
            {
                if (DriverTheme.IsRefreshingAppearanceStyles) return;
                UpdateKindCategories();
                KindOption selectedKind = _kind.SelectedItem as KindOption;
                if (selectedKind == null ||
                    selectedKind.Kind != F87KeyAssignmentKind.Macro)
                {
                    _pendingMacroReferenceName = null;
                }
                if (!_loading && _value != null) _value.Text = String.Empty;
                UpdateValueHint();
                MarkAssignmentPending();
            };
            AutomationProperties.SetName(_kind, "指派类别");
            _kind.Visibility = Visibility.Collapsed;
            _kindCategories = new WrapPanel
            {
                Orientation = Orientation.Horizontal,
                Margin = new Thickness(0, 8, 0, 0)
            };
            AutomationProperties.SetAutomationId(
                _kindCategories, "F87AssignmentExtendedCategories");
            string categoryGroup = "F87AssignmentKinds" +
                Guid.NewGuid().ToString("N");
            for (int index = 0; index < _kind.Items.Count; index++)
            {
                int categoryIndex = index;
                KindOption option = (KindOption)_kind.Items[index];
                if (option.Kind == F87KeyAssignmentKind.KeyboardKey)
                {
                    continue;
                }
                RadioButton category = new RadioButton
                {
                    Content = option.Name,
                    GroupName = categoryGroup,
                    Margin = new Thickness(0, 0, 8, 0),
                    ToolTip = option.Name
                };
                AutomationProperties.SetName(category, option.Name);
                AutomationProperties.SetAutomationId(
                    category, "F87AssignmentCategory_" + option.Kind);
                category.Tag = categoryIndex;
                category.Checked += delegate
                {
                    if (_kind.SelectedIndex != categoryIndex)
                    {
                        _kind.SelectedIndex = categoryIndex;
                    }
                };
                _kindButtons.Add(category);
                _kindCategories.Children.Add(category);
            }
            _kindCategories.Children.Add(_kind);

            _kindGroupBar = new Grid
            {
                Height = 36,
                ClipToBounds = false
            };
            AutomationProperties.SetAutomationId(
                _kindGroupBar, "F87AssignmentKindGroups");
            _kindGroupBar.ColumnDefinitions.Add(
                new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            _kindGroupBar.ColumnDefinitions.Add(
                new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            Border kindGroupTrack = new Border
            {
                Background = DriverTheme.Fill,
                BorderBrush = DriverTheme.Line,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(2)
            };
            Grid.SetColumnSpan(kindGroupTrack, 2);
            _kindGroupBar.Children.Add(kindGroupTrack);
            _kindGroupIndicatorTransform = new TranslateTransform();
            _kindGroupIndicator = new Border
            {
                Background = DriverTheme.Accent,
                CornerRadius = new CornerRadius(4),
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Stretch,
                Margin = new Thickness(1),
                RenderTransform = _kindGroupIndicatorTransform,
                IsHitTestVisible = false
            };
            Grid.SetColumnSpan(_kindGroupIndicator, 2);
            _kindGroupBar.Children.Add(_kindGroupIndicator);
            _keyboardKindGroupButton = CreateKindGroupButton(
                "键盘按键",
                "F87AssignmentKindGroupKeyboard",
                "键盘按键映射");
            _extendedKindGroupButton = CreateKindGroupButton(
                "扩展按键",
                "F87AssignmentKindGroupExtended",
                "未指派、鼠标、多媒体、内置功能、组合键、宏和官方原始值");
            Grid.SetColumn(_keyboardKindGroupButton, 0);
            Grid.SetColumn(_extendedKindGroupButton, 1);
            _kindGroupBar.Children.Add(_keyboardKindGroupButton);
            _kindGroupBar.Children.Add(_extendedKindGroupButton);
            HubReveal.Mark(_kindGroupBar, 1);
            _keyboardKindGroupButton.Click += delegate
            {
                SelectKind(F87KeyAssignmentKind.KeyboardKey);
            };
            _extendedKindGroupButton.Click += delegate
            {
                SelectKind(_lastExtendedKind);
            };
            _kindGroupBar.SizeChanged += delegate
            {
                UpdateKindGroupVisuals(false);
            };

            StackPanel categoryEditor = new StackPanel
            {
                Margin = new Thickness(8, 0, 8, 10)
            };
            categoryEditor.Children.Add(_kindGroupBar);
            categoryEditor.Children.Add(_kindCategories);
            Grid.SetRow(categoryEditor, 2);
            Grid.SetColumnSpan(categoryEditor, 2);
            editor.Children.Add(categoryEditor);

            _value = new ComboBox
            {
                IsEditable = true,
                IsTextSearchEnabled = false,
                MaxDropDownHeight = 250,
                Margin = new Thickness(8, 6, 8, 6)
            };
            AutomationProperties.SetName(_value, "指派值");
            AutomationProperties.SetAutomationId(
                _value, "F87AssignmentValue");
            _value.AddHandler(System.Windows.Controls.Primitives.TextBoxBase.TextChangedEvent,
                new TextChangedEventHandler(delegate { MarkAssignmentPending(); }), true);
            _value.SelectionChanged += delegate { MarkAssignmentPending(); };
            _macroValue = new ComboBox
            {
                Margin = new Thickness(8, 6, 8, 6),
                Visibility = Visibility.Collapsed,
                ToolTip = "只能选择本机宏库中有效且名称唯一的 .pdm 宏"
            };
            AutomationProperties.SetName(_macroValue, "本机宏");
            AutomationProperties.SetAutomationId(
                _macroValue, "F87AssignmentMacro");
            _macroValue.SelectionChanged += OnMacroSelectionChanged;
            _macroReferenceStatus = new TextBlock
            {
                FontSize = 11,
                Foreground = WarningBrush,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(8, 0, 8, 6),
                Visibility = Visibility.Collapsed
            };
            StackPanel assignmentValueEditor = new StackPanel();
            assignmentValueEditor.Children.Add(_value);
            assignmentValueEditor.Children.Add(_macroValue);
            assignmentValueEditor.Children.Add(_macroReferenceStatus);
            AddEditorRow(editor, 3, "指派值", assignmentValueEditor);

            StackPanel description = new StackPanel
            {
                Margin = new Thickness(16, 8, 16, 8)
            };
            _official = new TextBlock
            {
                FontSize = 12,
                Foreground = MutedBrush,
                TextWrapping = TextWrapping.Wrap
            };
            description.Children.Add(_official);
            TextBlock boundary = new TextBlock
            {
                Text = "仅用于本机草稿；设备写入仍需安全校验。",
                FontSize = 12,
                Foreground = WarningBrush,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 10, 0, 0)
            };
            boundary.ToolTip =
                "KEY / FN1 有线事务可备份、回读及恢复；宏和未知原始值不会发送。FN1 实际效果待验收。";
            description.Children.Add(boundary);
            ScrollViewer details = new ScrollViewer { Content = description, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            Grid.SetRow(details, 4);
            Grid.SetColumnSpan(details, 2);
            editor.Children.Add(details);

            WrapPanel assignmentActions = _assignmentActions = new WrapPanel
            {
                Orientation = Orientation.Horizontal,
                Margin = new Thickness(8, 6, 8, 8)
            };
            AutomationProperties.SetAutomationId(
                assignmentActions, "F87AssignmentEditorActions");
            _applyAssignmentButton = Button(
                "应用到草稿",
                "校验后仅更新当前本机 KEY / FN1 草稿");
            AutomationProperties.SetAutomationId(
                _applyAssignmentButton, "F87AssignmentApply");
            _applyAssignmentButton.Margin = new Thickness(0, 0, 8, 6);
            _applyAssignmentButton.Click += delegate { ApplyAssignment(); };
            assignmentActions.Children.Add(_applyAssignmentButton);
            Button selectFromLayout = Button(
                "键盘布局与多选",
                "从官方 F87 键盘布局中点击或框选多个实体键");
            selectFromLayout.Margin = new Thickness(0, 0, 8, 6);
            selectFromLayout.Click += delegate { SelectKeysFromLayout(); };
            assignmentActions.Children.Add(selectFromLayout);
            _restoreSelectionButton = Button(
                "还原所选键",
                "仅将当前层所选键恢复到官方原始值；其他键位保持不变，不写入键盘");
            AutomationProperties.SetAutomationId(
                _restoreSelectionButton, "F87AssignmentRestore");
            _restoreSelectionButton.Margin = new Thickness(0, 0, 8, 6);
            _restoreSelectionButton.Click += delegate
            {
                RestoreSelectedAssignments();
            };
            assignmentActions.Children.Add(_restoreSelectionButton);
            _writeDeviceButton = Button(
                "发送所选 KEY 键位",
                "只应用当前选择中已编辑且可编码的键位；其他草稿改动不会发送");
            AutomationProperties.SetAutomationId(
                _writeDeviceButton, "F87AssignmentWrite");
            _writeDeviceButton.Margin = new Thickness(0, 0, 8, 6);
            _writeDeviceButton.Click += async delegate
            {
                await ApplySelectedKeyToDeviceAsync();
            };
            assignmentActions.Children.Add(_writeDeviceButton);
            ScrollViewer editorScroll = _editorScroll = new ScrollViewer
            {
                Content = editor,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
            };
            Grid.SetRow(editorScroll, 2);
            root.Children.Add(editorScroll);

            Grid.SetRow(assignmentActions, 3);
            root.Children.Add(assignmentActions);

            _status = new TextBlock
            {
                FontSize = 12,
                Foreground = MutedBrush,
                TextWrapping = TextWrapping.Wrap,
                MinHeight = 34
            };
            Grid.SetRow(_status, 4);
            root.Children.Add(_status);

            WrapPanel footer = new WrapPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right
            };
            Button reset = _resetDraftButton =
                Button("恢复官方基线", "丢弃当前编辑并恢复官方 KEY/FN1 原始值");
            reset.Click += delegate { ResetDraft(); };
            footer.Children.Add(reset);
            Button readCurrent = _readCurrentButton =
                Button("读取当前 KEY/FN1", "读取当前设备矩阵");
            AutomationProperties.SetAutomationId(
                readCurrent, "F87AssignmentRead");
            readCurrent.Margin = new Thickness(8, 0, 0, 0);
            readCurrent.IsEnabled = _wiredEndpoint != null && _wiredAssignmentService != null;
            readCurrent.Click += async delegate
            {
                if (_deviceWriteInProgress ||
                    _wiredEndpoint == null ||
                    _wiredAssignmentService == null) return;
                SetOperationState(true);
                try
                {
                    F87ProWiredReadSnapshot current =
                        await _wiredAssignmentService.ReadCurrentKeyLayersAsync(
                            _wiredEndpoint, TimeSpan.FromSeconds(5), CancellationToken.None);
                    new F87ProWiredSnapshotWindow(current) { Owner = DialogOwner }.ShowDialog();
                }
                catch (Exception error)
                {
                    _status.Text = "当前设备矩阵读取失败：" + error.Message;
                    _status.Foreground = WarningBrush;
                }
                finally { SetOperationState(false); }
            };
            footer.Children.Add(readCurrent);
            Button recover = _recoverButton =
                Button("恢复中断前矩阵", "恢复最近中断事务的原矩阵");
            AutomationProperties.SetAutomationId(
                recover, "F87AssignmentRecover");
            recover.Margin = new Thickness(8, 0, 0, 0);
            recover.IsEnabled = _wiredEndpoint != null && _wiredAssignmentService != null;
            recover.Click += async delegate
            {
                if (_deviceWriteInProgress ||
                    _wiredEndpoint == null ||
                    _wiredAssignmentService == null) return;
                SetOperationState(true);
                try
                {
                    string path = await _wiredAssignmentService.RecoverInterruptedApplyAsync(
                        _wiredEndpoint, TimeSpan.FromSeconds(5), CancellationToken.None);
                    _status.Text = "原矩阵已恢复并逐字节核对：" + path;
                    _status.Foreground = AccentBrush;
                }
                catch (Exception error)
                {
                    _status.Text = "未完成恢复：" + error.Message;
                    _status.Foreground = WarningBrush;
                }
                finally { SetOperationState(false); }
            };
            footer.Children.Add(recover);
            Button close = _closeButton = Button("关闭", "关闭键位草稿窗口");
            close.Margin = new Thickness(8, 0, 0, 0);
            close.Click += delegate { Close(); };
            footer.Children.Add(close);
            Grid.SetRow(footer, 5);
            root.Children.Add(footer);

            Closing += OnClosing;
            Activated += delegate
            {
                KindOption kind = _kind.SelectedItem as KindOption;
                if (kind != null && kind.Kind == F87KeyAssignmentKind.Macro)
                {
                    RefreshMacroChoices(GetCurrentMacroReferenceName());
                }
            };
            LoadSelectedAssignment();
            RefreshAssignmentProfiles(null);
            UpdateProfileLibraryButtons();
            if (_autosaveLoadFailed)
            {
                _status.Text = "自动恢复失败，原文件已保留；" +
                    _autosaveLoadError +
                    "。请导入备份或恢复官方基线后再保存。";
                _status.Foreground = WarningBrush;
            }
            else if (_restoredDraft)
            {
                _status.Text = "已恢复本机键位草稿；未写入键盘。";
                _status.Foreground = AccentBrush;
            }
        }

        internal UIElement DetachEditorContent(Window dialogOwner)
        {
            if (_embedded)
            {
                return _root;
            }
            if (dialogOwner == null)
            {
                throw new ArgumentNullException("dialogOwner");
            }

            _embedded = true;
            _dialogOwner = dialogOwner;
            _root.Margin = new Thickness(0);
            _headingBand.Visibility = Visibility.Collapsed;
            _layer.Visibility = Visibility.Collapsed;
            _key.Visibility = Visibility.Collapsed;
            _layerLabel.Visibility = Visibility.Collapsed;
            _keyLabel.Visibility = Visibility.Collapsed;
            _closeButton.Visibility = Visibility.Collapsed;
            Content = null;
            _root.Children.Remove(_toolbar);
            _toolbar.Margin = new Thickness(0, 6, 0, 10);
            Expander profileExpander = new Expander
            {
                Header = "草稿与方案",
                IsExpanded = false,
                Content = _toolbar,
                Foreground = DriverTheme.Text,
                Background = Brushes.Transparent,
                BorderBrush = DriverTheme.Line,
                BorderThickness = new Thickness(0, 0, 0, 1),
                Padding = new Thickness(4, 3, 4, 6),
                Margin = new Thickness(0, 0, 0, 8)
            };
            AutomationProperties.SetAutomationId(
                profileExpander, "F87AssignmentDraftProfiles");
            Grid.SetRow(profileExpander, 1);
            _root.Children.Add(profileExpander);
            DriverTheme.ApplyScope(_root, false);
            RefreshEmbeddedThemeStyles();
            _root.IsVisibleChanged += OnEmbeddedEditorVisibilityChanged;
            _dialogOwner.Activated += OnEmbeddedOwnerActivated;
            return _root;
        }

        private void RefreshEmbeddedThemeStyles()
        {
            Stack<FrameworkElement> pending = new Stack<FrameworkElement>();
            pending.Push(_root);
            while (pending.Count > 0)
            {
                FrameworkElement element = pending.Pop();
                if (element.ReadLocalValue(FrameworkElement.StyleProperty) ==
                    DependencyProperty.UnsetValue)
                {
                    element.ClearValue(FrameworkElement.StyleProperty);
                }

                foreach (object child in LogicalTreeHelper.GetChildren(element))
                {
                    FrameworkElement childElement = child as FrameworkElement;
                    if (childElement != null)
                    {
                        pending.Push(childElement);
                    }
                }
            }
            DriverTheme.RefreshScopeAppearance(_root);
        }

        private void OnEmbeddedEditorVisibilityChanged(
            object sender,
            DependencyPropertyChangedEventArgs eventArgs)
        {
            RefreshVisibleMacroChoices();
        }

        private void OnEmbeddedOwnerActivated(object sender, EventArgs eventArgs)
        {
            RefreshVisibleMacroChoices();
        }

        private void RefreshVisibleMacroChoices()
        {
            if (!_embedded || !_root.IsVisible)
            {
                return;
            }
            KindOption kind = _kind.SelectedItem as KindOption;
            if (kind != null && kind.Kind == F87KeyAssignmentKind.Macro)
            {
                RefreshMacroChoices(GetCurrentMacroReferenceName());
            }
        }

        internal int SelectedKeyNumber
        {
            get { return _loadedKeyNumber; }
        }

        internal F87KeyAssignmentLayer SelectedLayer
        {
            get { return _loadedLayer; }
        }

        internal bool IsOperating
        {
            get { return _deviceWriteInProgress; }
        }

        internal bool SelectKey(int number, F87KeyAssignmentLayer layer)
        {
            if (_deviceWriteInProgress ||
                (layer != F87KeyAssignmentLayer.Key &&
                 layer != F87KeyAssignmentLayer.Fn1))
            {
                return false;
            }

            int keyIndex = -1;
            for (int index = 0; index < _key.Items.Count; index++)
            {
                KeyOption option = _key.Items[index] as KeyOption;
                if (option != null && option.Key.KeyNumber == number)
                {
                    keyIndex = index;
                    break;
                }
            }
            if (keyIndex < 0)
            {
                return false;
            }

            if (_loadedKeyNumber != 0 &&
                _loadedKeyNumber == number &&
                _loadedLayer == layer &&
                _selectedKeyNumbers.Count == 1)
            {
                return true;
            }
            if (!ResolvePendingEdits(false))
            {
                return false;
            }

            _selectedKeyNumbers.Clear();
            _selectedKeyNumbers.Add(number);
            _loading = true;
            try
            {
                _layer.SelectedIndex =
                    layer == F87KeyAssignmentLayer.Key ? 0 : 1;
                _key.SelectedIndex = keyIndex;
            }
            finally
            {
                _loading = false;
            }
            LoadSelectedAssignment();
            return _loadedKeyNumber == number && _loadedLayer == layer;
        }

        internal void SetEndpoint(HidEndpoint endpoint)
        {
            if (_deviceWriteInProgress)
            {
                return;
            }

            _wiredEndpoint = endpoint;
            UpdateDeviceOperationButtons();
            UpdateDeviceWriteButton();
        }

        internal bool CanLeaveEditor()
        {
            return !_deviceWriteInProgress && ResolvePendingEdits();
        }

        internal bool TryCloseEditor()
        {
            return !_deviceWriteInProgress && ResolveCloseRequests();
        }

        internal void RestoreSelectedKeys()
        {
            RestoreSelectedAssignments();
        }

        private Window DialogOwner
        {
            get { return _dialogOwner ?? this; }
        }

        private void SetOperationState(bool isOperating)
        {
            if (_deviceWriteInProgress == isOperating)
            {
                return;
            }
            _deviceWriteInProgress = isOperating;
            if (_toolbar != null)
            {
                _toolbar.IsEnabled = !isOperating;
            }
            if (_editorScroll != null)
            {
                _editorScroll.IsEnabled = !isOperating;
            }
            if (_assignmentActions != null)
            {
                _assignmentActions.IsEnabled = !isOperating;
            }
            if (_resetDraftButton != null)
            {
                _resetDraftButton.IsEnabled = !isOperating;
            }
            if (_closeButton != null)
            {
                _closeButton.IsEnabled = !isOperating;
            }
            UpdateDeviceOperationButtons();
            UpdateDeviceWriteButton();
            Action<bool> handler = OperationStateChanged;
            if (handler != null)
            {
                handler(isOperating);
            }
        }

        private void UpdateDeviceOperationButtons()
        {
            bool canOperate = !_deviceWriteInProgress &&
                _wiredEndpoint != null &&
                _wiredAssignmentService != null;
            if (_readCurrentButton != null)
            {
                _readCurrentButton.IsEnabled = canOperate;
            }
            if (_recoverButton != null)
            {
                _recoverButton.IsEnabled = canOperate;
            }
        }

        private void UpdateKindCategories()
        {
            if (_kind == null || _kindGroupBar == null ||
                _kindCategories == null)
            {
                return;
            }
            KindOption selectedKind = _kind.SelectedItem as KindOption;
            bool extended = selectedKind != null &&
                selectedKind.Kind != F87KeyAssignmentKind.KeyboardKey;
            if (extended)
            {
                _lastExtendedKind = selectedKind.Kind;
            }
            foreach (RadioButton category in _kindButtons)
            {
                int categoryIndex = (int)category.Tag;
                category.IsChecked = categoryIndex == _kind.SelectedIndex;
            }
            _kindCategories.Visibility = extended
                ? Visibility.Visible
                : Visibility.Collapsed;
            _keyboardKindGroupButton.Foreground = extended
                ? DriverTheme.Text
                : DriverTheme.OnAccent;
            _extendedKindGroupButton.Foreground = extended
                ? DriverTheme.OnAccent
                : DriverTheme.Text;
            UpdateKindGroupVisuals(true);
        }

        private void UpdateKindGroupVisuals(bool animate)
        {
            if (_kindGroupBar == null || _kind == null)
            {
                return;
            }
            KindOption selectedKind = _kind.SelectedItem as KindOption;
            bool extended = selectedKind != null &&
                selectedKind.Kind != F87KeyAssignmentKind.KeyboardKey;
            double width = Math.Max(0, (_kindGroupBar.ActualWidth - 4) / 2);
            if (width <= 0)
            {
                return;
            }
            _kindGroupIndicator.Width = width;
            _kindGroupIndicator.Visibility = selectedKind == null
                ? Visibility.Collapsed
                : Visibility.Visible;
            DriverTheme.TransitionDouble(
                _kindGroupIndicatorTransform,
                TranslateTransform.XProperty,
                extended ? width + 1 : 0,
                300,
                animate && _kindGroupBar.IsLoaded,
                false);
        }

        private static Button CreateKindGroupButton(
            string label,
            string automationId,
            string toolTip)
        {
            Button button = new Button
            {
                Content = label,
                Background = Brushes.Transparent,
                BorderBrush = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Padding = new Thickness(11, 2, 11, 2),
                MinHeight = 32,
                HorizontalContentAlignment = HorizontalAlignment.Center,
                VerticalContentAlignment = VerticalAlignment.Center,
                ToolTip = toolTip,
                FocusVisualStyle = null
            };
            AutomationProperties.SetName(button, label);
            AutomationProperties.SetAutomationId(button, automationId);
            return button;
        }

        private void NotifySelectionChanged()
        {
            Action<int, F87KeyAssignmentLayer> handler = SelectionChanged;
            if (handler != null && _loadedKeyNumber != 0)
            {
                handler(_loadedKeyNumber, _loadedLayer);
            }
        }

        private void LoadSelectedAssignment()
        {
            if (_loading || _layer == null || _key == null)
            {
                return;
            }

            KeyOption key = _key.SelectedItem as KeyOption;
            LayerOption layer = _layer.SelectedItem as LayerOption;
            if (key == null || layer == null)
            {
                return;
            }

            _loading = true;
            try
            {
                List<int> selectedKeyNumbers = GetSelectedKeyNumbers();
                if (selectedKeyNumbers.Count == 0)
                {
                    selectedKeyNumbers.Add(key.Key.KeyNumber);
                    _selectedKeyNumbers.Add(key.Key.KeyNumber);
                }
                _loadedKeyNumbers = selectedKeyNumbers;
                _name.Text = _draft.Name;
                F87KeyAssignment assignment = selectedKeyNumbers.Count > 1
                    ? _draft.GetCommonAssignment(layer.Layer, selectedKeyNumbers)
                    : _draft.Get(layer.Layer, key.Key.KeyNumber);
                bool mixedAssignment = assignment == null;
                if (mixedAssignment)
                {
                    _kind.SelectedIndex = -1;
                    _macroValue.SelectedIndex = -1;
                    _value.Text = String.Empty;
                }
                else
                {
                    _macroValue.SelectedIndex = -1;
                    _value.Text = assignment.Value ?? String.Empty;
                    SelectKind(assignment.Kind);
                }
                UpdateValueHint();
                _official.Text = String.Format(
                    CultureInfo.InvariantCulture,
                    "K{0} · {1} · LED {2}\n官方 KEY 原始值：{3}\n官方 FN1 原始值：{4}",
                    key.Key.KeyNumber,
                    key.Key.Label,
                    key.Key.LedIndex,
                    key.Key.OfficialCode,
                    key.Key.HasFn1Mapping ? F87ProWiredMatrixDecoder.DescribeDefaultFn(key.Key) +
                        "  ·  " + key.Key.Fn1RawValue : "未列出");
                if (selectedKeyNumbers.Count > 1)
                {
                    _official.Text += String.Format(
                        CultureInfo.InvariantCulture,
                        "\n本机草稿编辑范围（{0} 键）：{1}\n{2}",
                        selectedKeyNumbers.Count,
                        DescribeKeyNumbers(selectedKeyNumbers),
                        mixedAssignment
                            ? "所选键位当前指派不同。只改名称不会改动映射；选择新指派后再应用才会统一覆盖。"
                            : String.Format(
                                CultureInfo.InvariantCulture,
                                "当前指派值取自 K{0}；应用时会覆盖该范围内当前层的所有键。",
                                key.Key.KeyNumber));
                }
                _status.Text = String.Format(
                    CultureInfo.InvariantCulture,
                    "当前草稿：{0} · {1} · {2}{3}",
                    _draft.Name,
                    layer.Name,
                    DescribeSelectedKeyNumbers(selectedKeyNumbers),
                    mixedAssignment ? " · 混合指派" : String.Empty);
                _loadedLayer = layer.Layer;
                _loadedKeyNumber = key.Key.KeyNumber;
                _hasPendingAssignmentEdits = false;
                _pendingMacroReferenceName = null;
                _hasPendingNameEdit = false;
            }
            finally
            {
                _loading = false;
            }
            UpdateValueHint();
            UpdateApplyAssignmentButton();
            UpdateDeviceWriteButton();
            NotifySelectionChanged();
        }

        private void OnTargetSelectionChanged(
            object sender,
            SelectionChangedEventArgs eventArgs)
        {
            if (_loading || DriverTheme.IsRefreshingAppearanceStyles)
            {
                return;
            }

            LayerOption layer = _layer.SelectedItem as LayerOption;
            KeyOption key = _key.SelectedItem as KeyOption;
            if (layer == null || key == null)
            {
                return;
            }
            if (_loadedKeyNumber == 0)
            {
                LoadSelectedAssignment();
                return;
            }
            bool keyChanged = Object.ReferenceEquals(sender, _key);
            if (layer.Layer == _loadedLayer &&
                key.Key.KeyNumber == _loadedKeyNumber &&
                !keyChanged)
            {
                return;
            }

            if (!ResolvePendingEdits(false))
            {
                return;
            }

            if (keyChanged)
            {
                _selectedKeyNumbers.Clear();
                _selectedKeyNumbers.Add(key.Key.KeyNumber);
            }

            LoadSelectedAssignment();
        }

        private bool ResolvePendingEdits()
        {
            return ResolvePendingEdits(true);
        }

        private bool ResolvePendingEdits(bool reloadDiscarded)
        {
            if (!_hasPendingAssignmentEdits && !_hasPendingNameEdit)
            {
                return true;
            }

            MessageBoxResult choice = MessageBox.Show(
                DialogOwner,
                String.Format(
                    CultureInfo.InvariantCulture,
                    "{0}选择“是”先保存后切换，“否”丢弃编辑并切换，“取消”留在当前选择。",
                    _hasPendingAssignmentEdits
                        ? String.Format(
                            CultureInfo.InvariantCulture,
                            "键位指派会应用到 {0}。",
                            DescribeSelectedKeyNumbers(_loadedKeyNumbers))
                        : "只保存草稿名称，不会更改键位指派。"),
                "未应用的键位编辑",
                MessageBoxButton.YesNoCancel,
                MessageBoxImage.Warning);
            if (choice == MessageBoxResult.Cancel)
            {
                RestoreLoadedSelection();
                return false;
            }
            if (choice == MessageBoxResult.Yes)
            {
                if (!TryApplyPendingEdits(_loadedLayer, _loadedKeyNumbers))
                {
                    RestoreLoadedSelection();
                    return false;
                }
                return true;
            }

            _hasPendingAssignmentEdits = false;
            _pendingMacroReferenceName = null;
            _hasPendingNameEdit = false;
            if (reloadDiscarded)
            {
                LoadSelectedAssignment();
            }
            return true;
        }

        private void RestoreLoadedSelection()
        {
            _selectedKeyNumbers.Clear();
            foreach (int keyNumber in _loadedKeyNumbers)
            {
                _selectedKeyNumbers.Add(keyNumber);
            }

            _loading = true;
            try
            {
                _layer.SelectedIndex =
                    _loadedLayer == F87KeyAssignmentLayer.Key ? 0 : 1;
                for (int index = 0; index < _key.Items.Count; index++)
                {
                    KeyOption option = _key.Items[index] as KeyOption;
                    if (option != null &&
                        option.Key.KeyNumber == _loadedKeyNumber)
                    {
                        _key.SelectedIndex = index;
                        break;
                    }
                }
            }
            finally
            {
                _loading = false;
            }
            UpdateApplyAssignmentButton();
            UpdateDeviceWriteButton();
            NotifySelectionChanged();
        }

        private void MarkAssignmentPending()
        {
            if (_loading || DriverTheme.IsRefreshingAppearanceStyles)
            {
                return;
            }

            _hasPendingAssignmentEdits = HasAssignmentChanges();
            if (!_hasPendingAssignmentEdits)
            {
                _pendingMacroReferenceName = null;
            }
            if (_hasPendingAssignmentEdits)
            {
                _status.Text = String.Format(
                    CultureInfo.InvariantCulture,
                    "有未应用编辑；应用范围：{0}。切换时可选择应用、丢弃或取消。",
                    DescribeSelectedKeyNumbers(_loadedKeyNumbers));
                _status.Foreground = WarningBrush;
            }
            else if (_hasPendingNameEdit)
            {
                _status.Text = "草稿名称尚未保存；键位指派与当前草稿一致。";
                _status.Foreground = WarningBrush;
            }
            else
            {
                _status.Text = "键位指派与当前草稿一致。";
                _status.Foreground = MutedBrush;
            }
            UpdateMacroReferencePreview();
            UpdateApplyAssignmentButton();
            UpdateDeviceWriteButton();
        }

        private bool HasAssignmentChanges()
        {
            if (_loadedKeyNumbers == null || _loadedKeyNumbers.Count == 0 ||
                _value == null || _macroValue == null)
            {
                return false;
            }
            KindOption kind = _kind.SelectedItem as KindOption;
            if (kind == null)
            {
                return false;
            }

            F87KeyAssignment baseline = _draft.GetCommonAssignment(
                _loadedLayer,
                _loadedKeyNumbers);
            string value = null;
            if (kind.Kind != F87KeyAssignmentKind.Unassigned)
            {
                value = kind.Kind == F87KeyAssignmentKind.Macro
                    ? (_macroValue.SelectedItem as string ?? _value.Text)
                    : _value.Text;
                value = String.IsNullOrWhiteSpace(value)
                    ? null
                    : value.Trim();
            }

            F87KeyAssignment current;
            try
            {
                current = new F87KeyAssignment(kind.Kind, value);
            }
            catch (ArgumentException)
            {
                return true;
            }
            if (baseline == null)
            {
                return true;
            }
            if (current.Kind == F87KeyAssignmentKind.Macro &&
                baseline.Kind == F87KeyAssignmentKind.Macro)
            {
                return !String.Equals(
                    current.Value,
                    baseline.Value,
                    StringComparison.OrdinalIgnoreCase);
            }
            return !current.Equals(baseline);
        }

        private void MarkDraftNamePending()
        {
            if (_loading)
            {
                return;
            }

            _hasPendingNameEdit = !String.Equals(
                GetDraftName(),
                _draft.Name,
                StringComparison.Ordinal);
            if (_hasPendingAssignmentEdits)
            {
                _status.Text = String.Format(
                    CultureInfo.InvariantCulture,
                    "有未应用指派编辑；应用范围：{0}。切换时可选择应用、丢弃或取消。",
                    DescribeSelectedKeyNumbers(_loadedKeyNumbers));
                _status.Foreground = WarningBrush;
            }
            else if (_hasPendingNameEdit)
            {
                _status.Text = "草稿名称尚未保存；键位指派不会因此改变。";
                _status.Foreground = WarningBrush;
            }
            else
            {
                _status.Text = "草稿名称没有未保存修改。";
                _status.Foreground = MutedBrush;
            }
            UpdateApplyAssignmentButton();
        }

        private async System.Threading.Tasks.Task ApplySelectedKeyToDeviceAsync()
        {
            LayerOption layer = _layer.SelectedItem as LayerOption;
            List<int> selectedKeyNumbers = GetSelectedKeyNumbers();
            if (selectedKeyNumbers.Count == 0)
            {
                _status.Text = "请先选择要应用的键位；设备数据未更改。";
                _status.Foreground = WarningBrush;
                return;
            }
            if (_wiredEndpoint == null ||
                _wiredAssignmentService == null ||
                layer == null ||
                _deviceWriteInProgress)
            {
                return;
            }
            if ((_hasPendingAssignmentEdits || _hasPendingNameEdit) &&
                !TryApplyPendingEdits(layer.Layer, selectedKeyNumbers))
            {
                return;
            }
            if (!SaveAutosavedDraft())
            {
                _status.Text = "本机草稿未能保存，已取消设备写入。";
                _status.Foreground = WarningBrush;
                return;
            }

            try
            {
                CheckSelection(layer.Layer, selectedKeyNumbers);
            }
            catch (NotSupportedException error)
            {
                _status.Text = "所选键位没有可写改动或包含不能编码的项目，未发送：" +
                    error.Message;
                _status.Foreground = WarningBrush;
                return;
            }

            string layerName = layer.Layer == F87KeyAssignmentLayer.Key ? "KEY 默认层" : "FN1 功能层";
            MessageBoxResult confirmation = MessageBox.Show(
                DialogOwner,
                "将备份完整有线配置，应用 " + layerName + " 的 " +
                    DescribeKeyNumbers(selectedKeyNumbers) +
                    "。所选宏会一起上传。实际效果尚待验收，继续？",
                "确认发送有线 " + layerName + " 候选",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning, MessageBoxResult.No);
            if (confirmation != MessageBoxResult.Yes)
            {
                return;
            }

            SetOperationState(true);
            _status.Text = "正在读取 F87 指纹和 " + layerName +
                " 基线，准备候选事务……";
            _status.Foreground = MutedBrush;
            try
            {
                F87KeyAssignmentDraft frozen = _draft.Copy(_draft.Name);
                F87Macro[] library = _macroLibrary.List().Where(entry => entry.Macro != null)
                    .Select(entry => entry.Macro).ToArray();
                TimeSpan timeout = TimeSpan.FromSeconds(35);
                F87Board original = await _board.ReadAsync(_wiredEndpoint, timeout, CancellationToken.None);
                F87Board next = original.Assign(frozen, layer.Layer, selectedKeyNumbers, library);
                string path = await _board.ApplyAsync(_wiredEndpoint, original, next, timeout, CancellationToken.None);
                _status.Text = path == null ? "所选键位没有变化。" : "完整回读一致。备份 " + path;
                _status.Foreground = AccentBrush;
            }
            catch (F87ProWiredKeyAssignmentException error)
            {
                _status.Text = error.Message + " 候选报文：" +
                    error.CandidateReportPath + "；原矩阵：" + error.OriginalMatrixPath +
                    "；恢复状态：" + error.RecoveryRequiredPath;
                _status.Foreground = WarningBrush;
                MessageBox.Show(
                    DialogOwner,
                    error.Message + Environment.NewLine +
                        "原矩阵备份：" + error.OriginalMatrixPath + Environment.NewLine +
                        "候选报文：" + error.CandidateReportPath + Environment.NewLine +
                        "恢复状态：" + error.RecoveryRequiredPath,
                    "F87 Pro 有线键位写入",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
            }
            catch (Exception error)
            {
                _status.Text = "应用未完成。 " + error.Message;
                _status.Foreground = WarningBrush;
                MessageBox.Show(
                    DialogOwner,
                    _status.Text,
                    "F87 Pro 有线键位写入",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
            }
            finally
            {
                SetOperationState(false);
            }
        }

        private void CheckSelection(F87KeyAssignmentLayer layer, List<int> keys)
        {
            List<int> ordinary = new List<int>();
            foreach (int key in keys)
            {
                F87KeyAssignment assignment = _draft.Get(layer, key);
                if (F87Board.BoardMouseAction(assignment))
                {
                    F87ProWiredKeyAssignmentCodec.GetMatrixSlot(key);
                    continue;
                }
                if (assignment.Kind != F87KeyAssignmentKind.Macro) ordinary.Add(key);
                else if (!F87ProWiredKeyAssignmentCodec.IsWritableTargetKey(key))
                    throw new NotSupportedException("此物理按键受保护。");
            }
            if (ordinary.Count > 0) F87ProWiredKeyAssignmentService.ValidateSelectedDraft(_draft, layer, ordinary);
        }

        private void ApplyAssignment()
        {
            LayerOption layer = _layer.SelectedItem as LayerOption;
            KeyOption key = _key.SelectedItem as KeyOption;
            if (layer == null || key == null)
            {
                return;
            }

            if (_hasPendingAssignmentEdits)
            {
                TryApplyAssignment(layer.Layer, GetSelectedKeyNumbers());
            }
            else if (_hasPendingNameEdit)
            {
                TryApplyDraftName();
            }
            else
            {
                TryApplyAssignment(layer.Layer, GetSelectedKeyNumbers());
            }
        }

        private bool TryApplyPendingEdits(
            F87KeyAssignmentLayer layer,
            IEnumerable<int> keyNumbers)
        {
            return _hasPendingAssignmentEdits
                ? TryApplyAssignment(layer, keyNumbers)
                : TryApplyDraftName();
        }

        private bool TryApplyDraftName()
        {
            try
            {
                _draft = _draft.Rename(GetDraftName());
                _hasPendingNameEdit = false;
                _loading = true;
                try
                {
                    _name.Text = _draft.Name;
                }
                finally
                {
                    _loading = false;
                }
                bool saved = SaveAutosavedDraft();
                _status.Text = saved
                    ? "已更名并自动保存本机草稿；键位指派保持不变。"
                    : "草稿名称已更新，但自动保存失败；请先导出草稿再关闭。";
                _status.Foreground = saved ? AccentBrush : WarningBrush;
                UpdateMacroReferencePreview();
                UpdateApplyAssignmentButton();
                return true;
            }
            catch (ArgumentException error)
            {
                _status.Text = "未保存：" + error.Message;
                _status.Foreground = WarningBrush;
                return false;
            }
        }

        private bool TryApplyAssignment(
            F87KeyAssignmentLayer layer,
            IEnumerable<int> keyNumbers)
        {
            try
            {
                List<int> targets = new List<int>(keyNumbers);
                if (targets.Count == 0)
                {
                    _status.Text = "未选择键位，草稿未更改。";
                    _status.Foreground = WarningBrush;
                    return false;
                }

                KindOption kind = _kind.SelectedItem as KindOption;
                if (kind == null)
                {
                    return false;
                }
                string value = String.IsNullOrWhiteSpace(_value.Text)
                    ? null
                    : _value.Text.Trim();
                if (kind.Kind == F87KeyAssignmentKind.Macro)
                {
                    value = _macroValue.SelectedItem as string;
                    F87MacroLibraryEntry macro =
                        _macroLibrary.FindUniqueValidByName(value);
                    if (macro == null)
                    {
                        SetMacroReferenceStatus(
                            "请选择宏库中有效且名称唯一的宏。");
                        return false;
                    }
                    value = macro.Macro.Name;
                }
                F87KeyAssignment assignment = new F87KeyAssignment(
                    kind.Kind,
                    value);
                string name = String.IsNullOrWhiteSpace(_name.Text)
                    ? _draft.Name
                    : _name.Text.Trim();
                F87KeyAssignmentDraft updatedDraft = _draft.Rename(name);
                updatedDraft.SetMany(layer, targets, assignment);
                _draft = updatedDraft;
                _hasPendingAssignmentEdits = false;
                _pendingMacroReferenceName = null;
                _hasPendingNameEdit = false;
                _loading = true;
                try
                {
                    _name.Text = _draft.Name;
                }
                finally
                {
                    _loading = false;
                }
                bool saved = SaveAutosavedDraft();
                _status.Text = saved
                    ? String.Format(
                        CultureInfo.InvariantCulture,
                        "已更新并自动保存本机草稿：{0} · {1} · {2}",
                        _draft.Name,
                        layer == F87KeyAssignmentLayer.Key ? "KEY" : "FN1",
                        DescribeSelectedKeyNumbers(targets))
                    : "草稿已更新，但自动保存失败；请先导出草稿再关闭。";
                _status.Foreground = saved ? AccentBrush : WarningBrush;
                UpdateMacroReferencePreview();
                UpdateApplyAssignmentButton();
                return true;
            }
            catch (ArgumentException error)
            {
                _status.Text = "未保存：" + error.Message;
                _status.Foreground = WarningBrush;
                return false;
            }
            catch (IOException error)
            {
                _status.Text = "无法读取本机宏库：" + error.Message;
                _status.Foreground = WarningBrush;
                return false;
            }
            catch (UnauthorizedAccessException error)
            {
                _status.Text = "无法读取本机宏库：" + error.Message;
                _status.Foreground = WarningBrush;
                return false;
            }
        }

        private void SelectKeysFromLayout()
        {
            F87ProKeyboardLayoutWindow picker =
                new F87ProKeyboardLayoutWindow(
                    true,
                    GetSelectedKeyNumbers(),
                    _draft,
                    _loadedLayer)
                {
                    Owner = DialogOwner
                };
            if (picker.ShowDialog() != true)
            {
                return;
            }

            List<int> selectedKeyNumbers =
                new List<int>(picker.SelectedKeyNumbers);
            if (selectedKeyNumbers.Count == 0 ||
                !IsValidSelection(selectedKeyNumbers))
            {
                _status.Text = "布局选择无效；当前草稿和选择均未更改。";
                _status.Foreground = WarningBrush;
                return;
            }
            if (!ResolvePendingEdits())
            {
                return;
            }

            _selectedKeyNumbers.Clear();
            foreach (int keyNumber in selectedKeyNumbers)
            {
                _selectedKeyNumbers.Add(keyNumber);
            }
            selectedKeyNumbers.Sort();

            _loading = true;
            try
            {
                _layer.SelectedIndex = picker.SelectedLayer == F87KeyAssignmentLayer.Fn1 ? 1 : 0;
                for (int index = 0; index < _key.Items.Count; index++)
                {
                    KeyOption option = _key.Items[index] as KeyOption;
                    if (option != null &&
                        option.Key.KeyNumber == selectedKeyNumbers[0])
                    {
                        _key.SelectedIndex = index;
                        break;
                    }
                }
            }
            finally
            {
                _loading = false;
            }

            LoadSelectedAssignment();
            LayerOption layer = _layer.SelectedItem as LayerOption;
            bool mixedAssignment = layer != null &&
                _draft.GetCommonAssignment(
                    layer.Layer,
                    selectedKeyNumbers) == null;
            _status.Text = String.Format(
                CultureInfo.InvariantCulture,
                "已选择 {0} 个实体键用于本机草稿：{1}。{2}未写入键盘。",
                selectedKeyNumbers.Count,
                DescribeKeyNumbers(selectedKeyNumbers),
                mixedAssignment
                    ? "当前指派不同；仅改名称不会覆盖映射。"
                    : "当前指派一致。");
            _status.Foreground = AccentBrush;
        }

        private static bool IsValidSelection(IList<int> keyNumbers)
        {
            HashSet<int> unique = new HashSet<int>();
            foreach (int keyNumber in keyNumbers)
            {
                if (keyNumber < 1 ||
                    keyNumber > F87KeyAssignmentDraft.KeyCount ||
                    !unique.Add(keyNumber))
                {
                    return false;
                }
            }

            return keyNumbers.Count > 0;
        }

        private List<int> GetSelectedKeyNumbers()
        {
            List<int> keyNumbers = new List<int>(_selectedKeyNumbers);
            keyNumbers.Sort();
            return keyNumbers;
        }

        private static string DescribeSelectedKeyNumbers(
            IList<int> keyNumbers)
        {
            if (keyNumbers == null || keyNumbers.Count == 0)
            {
                return "无键位";
            }
            return keyNumbers.Count == 1
                ? "K" + keyNumbers[0].ToString(CultureInfo.InvariantCulture)
                : keyNumbers.Count.ToString(CultureInfo.InvariantCulture) + " 个键";
        }

        private static string DescribeKeyNumbers(IList<int> keyNumbers)
        {
            StringBuilder description = new StringBuilder();
            for (int index = 0; index < keyNumbers.Count; index++)
            {
                if (index > 0)
                {
                    description.Append("、");
                }
                description.Append("K");
                description.Append(keyNumbers[index].ToString(
                    CultureInfo.InvariantCulture));
            }

            return description.ToString();
        }

        private void UpdateApplyAssignmentButton()
        {
            if (_applyAssignmentButton == null)
            {
                return;
            }

            List<int> keyNumbers = GetSelectedKeyNumbers();
            _applyAssignmentButton.Content =
                _hasPendingNameEdit && !_hasPendingAssignmentEdits
                ? "保存草稿名称"
                : keyNumbers.Count > 1 && _hasPendingAssignmentEdits
                ? String.Format(
                    CultureInfo.InvariantCulture,
                    "应用到 {0} 键",
                    keyNumbers.Count)
                : keyNumbers.Count > 1
                    ? String.Format(
                        CultureInfo.InvariantCulture,
                        "批量应用到 {0} 键",
                        keyNumbers.Count)
                    : "应用到草稿";
            _applyAssignmentButton.ToolTip =
                _hasPendingNameEdit && !_hasPendingAssignmentEdits
                ? "仅保存草稿名称，不修改任何键位指派"
                : keyNumbers.Count > 1
                ? String.Format(
                    CultureInfo.InvariantCulture,
                    "仅将当前编辑值批量保存到本机 {0}；不会写入设备",
                    DescribeSelectedKeyNumbers(keyNumbers))
                : "校验后仅更新当前本机 KEY / FN1 草稿";
        }

        private void ResetDraft()
        {
            if ((_draftStore.Exists ||
                _hasPendingAssignmentEdits ||
                _hasPendingNameEdit ||
                _hasUnsavedDraftChanges ||
                _autosaveLoadFailed) &&
                MessageBox.Show(
                    DialogOwner,
                    _autosaveLoadFailed
                        ? "恢复官方基线会替换无法读取的本机自动保存文件。继续？"
                        : "恢复官方基线会替换当前草稿并丢弃未应用编辑。继续？",
                    "恢复官方基线",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Warning) != MessageBoxResult.Yes)
            {
                return;
            }

            _draft = F87KeyAssignmentDraft.CreateOfficialBaseline();
            _hasPendingAssignmentEdits = false;
            _hasPendingNameEdit = false;
            _autosaveLoadFailed = false;
            _status.Foreground = MutedBrush;
            LoadSelectedAssignment();
            if (SaveAutosavedDraft())
            {
                _status.Text = "已恢复并自动保存官方 KEY / FN1 基线；未写入键盘。";
                _status.Foreground = AccentBrush;
            }
            else
            {
                _status.Text = "已恢复官方基线，但自动保存失败；请先导出草稿再关闭。";
                _status.Foreground = WarningBrush;
            }
        }

        private void RestoreSelectedAssignments()
        {
            if (_deviceWriteInProgress)
            {
                return;
            }

            LayerOption layer = _layer.SelectedItem as LayerOption;
            List<int> keyNumbers = GetSelectedKeyNumbers();
            if (layer == null || keyNumbers.Count == 0)
            {
                _status.Text = "未选择层或键位；草稿未更改。";
                _status.Foreground = WarningBrush;
                return;
            }
            if ((_hasPendingAssignmentEdits || _hasPendingNameEdit) &&
                !ResolvePendingEdits())
            {
                return;
            }

            keyNumbers = GetSelectedKeyNumbers();
            int restoredCount = _draft.RestoreOfficialAssignments(
                layer.Layer,
                keyNumbers);
            if (restoredCount == 0)
            {
                _status.Text = String.Format(
                    CultureInfo.InvariantCulture,
                    "所选 {0} 个键已经是 {1} 官方原始值；草稿未变更。",
                    DescribeSelectedKeyNumbers(keyNumbers),
                    layer.Name);
                _status.Foreground = MutedBrush;
                return;
            }

            _hasPendingAssignmentEdits = false;
            _hasPendingNameEdit = false;
            bool saved = SaveAutosavedDraft();
            LoadSelectedAssignment();
            _status.Text = saved
                ? String.Format(
                    CultureInfo.InvariantCulture,
                    "已将当前 {0} 层的 {1} 个所选键恢复为官方原始值；其他键位保持不变，未写入键盘。",
                    layer.Name,
                    restoredCount)
                : String.Format(
                    CultureInfo.InvariantCulture,
                    "已恢复 {0} 个所选键，但自动保存失败；请先导出草稿再关闭。",
                    restoredCount);
            _status.Foreground = saved ? AccentBrush : WarningBrush;
        }

        private void LoadAssignmentProfile()
        {
            F87KeyAssignmentProfileEntry selected = GetSelectedProfile();
            if (selected == null || !selected.IsValid)
            {
                _status.Text = "请选择一个可读取的本机键位方案。";
                _status.Foreground = WarningBrush;
                return;
            }
            if (!ResolvePendingEdits() || !ConfirmReplaceUnsavedDraft())
            {
                return;
            }

            try
            {
                ApplyLoadedProfile(_profileLibrary.Load(selected.Path));
            }
            catch (Exception error)
            {
                _status.Text = "载入本机键位方案失败：" + error.Message;
                _status.Foreground = WarningBrush;
            }
        }

        private void SaveAssignmentProfile()
        {
            if (!ResolvePendingEdits())
            {
                return;
            }

            try
            {
                F87KeyAssignmentDraft profileDraft =
                    _draft.Rename(GetProfileLibraryName());
                F87KeyAssignmentProfileEntry existing =
                    FindProfileByName(profileDraft.Name);
                if (existing != null &&
                    !String.Equals(
                        existing.Path,
                        _activeProfilePath,
                        StringComparison.OrdinalIgnoreCase) &&
                    MessageBox.Show(
                        DialogOwner,
                        "同名本机方案已存在。替换该方案的键位内容？",
                        "覆盖键位方案",
                        MessageBoxButton.YesNo,
                        MessageBoxImage.Warning) != MessageBoxResult.Yes)
                {
                    return;
                }

                F87KeyAssignmentProfileEntry saved = existing == null
                    ? _profileLibrary.Create(profileDraft)
                    : _profileLibrary.Update(existing.Path, profileDraft);
                _activeProfilePath = saved.Path;
                RefreshAssignmentProfiles(saved.Path);
                bool autosaved = SaveAutosavedDraft();
                _status.Text = autosaved
                    ? "键位方案已保存到本机；不会写入键盘或切换板载档位。"
                    : "键位方案已保存，但当前草稿自动保存失败；方案库仍保留此版本。";
                _status.Foreground = autosaved ? AccentBrush : WarningBrush;
            }
            catch (Exception error)
            {
                _status.Text = "保存本机键位方案失败：" + error.Message;
                _status.Foreground = WarningBrush;
            }
        }

        private void CopyAssignmentProfile()
        {
            F87KeyAssignmentProfileEntry selected = GetSelectedProfile();
            if (selected == null || !selected.IsValid)
            {
                _status.Text = "请选择一个可复制的本机键位方案。";
                _status.Foreground = WarningBrush;
                return;
            }
            if (!ResolvePendingEdits() || !ConfirmReplaceUnsavedDraft())
            {
                return;
            }

            try
            {
                F87KeyAssignmentProfileEntry copied = _profileLibrary.Copy(
                    selected.Path,
                    GetProfileLibraryName());
                ApplyLoadedProfile(copied);
            }
            catch (Exception error)
            {
                _status.Text = "复制本机键位方案失败：" + error.Message;
                _status.Foreground = WarningBrush;
            }
        }

        private void RenameAssignmentProfile()
        {
            F87KeyAssignmentProfileEntry selected = GetSelectedProfile();
            if (selected == null || !selected.IsValid)
            {
                _status.Text = "请选择一个可重命名的本机键位方案。";
                _status.Foreground = WarningBrush;
                return;
            }

            bool isActive = String.Equals(
                selected.Path,
                _activeProfilePath,
                StringComparison.OrdinalIgnoreCase);
            if (isActive && !ResolvePendingEdits())
            {
                return;
            }

            try
            {
                string name = GetProfileLibraryName();
                F87KeyAssignmentProfileEntry renamed;
                if (isActive)
                {
                    F87KeyAssignmentDraft renamedDraft = _draft.Rename(name);
                    renamed = _profileLibrary.Update(
                        selected.Path,
                        renamedDraft);
                    _draft = renamedDraft;
                    _hasPendingAssignmentEdits = false;
                    _hasPendingNameEdit = false;
                    _loading = true;
                    try
                    {
                        _name.Text = _draft.Name;
                    }
                    finally
                    {
                        _loading = false;
                    }
                }
                else
                {
                    renamed = _profileLibrary.Rename(selected.Path, name);
                }

                RefreshAssignmentProfiles(renamed.Path);
                bool autosaved = !isActive || SaveAutosavedDraft();
                _status.Text = autosaved
                    ? "本机键位方案已重命名；未写入键盘。"
                    : "方案已重命名，但当前草稿自动保存失败。";
                _status.Foreground = autosaved ? AccentBrush : WarningBrush;
            }
            catch (Exception error)
            {
                _status.Text = "重命名本机键位方案失败：" + error.Message;
                _status.Foreground = WarningBrush;
            }
        }

        private void DeleteAssignmentProfile()
        {
            F87KeyAssignmentProfileEntry selected = GetSelectedProfile();
            if (selected == null)
            {
                _status.Text = "请选择要删除的本机键位方案。";
                _status.Foreground = WarningBrush;
                return;
            }
            if (MessageBox.Show(
                    DialogOwner,
                    "仅删除本机方案文件，不影响当前草稿或键盘。继续？",
                    "删除本机键位方案",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Warning) != MessageBoxResult.Yes)
            {
                return;
            }

            try
            {
                _profileLibrary.Delete(selected.Path);
                if (String.Equals(
                    selected.Path,
                    _activeProfilePath,
                    StringComparison.OrdinalIgnoreCase))
                {
                    _activeProfilePath = null;
                }
                RefreshAssignmentProfiles(null);
                _status.Text = "本机键位方案已删除；当前草稿与键盘未更改。";
                _status.Foreground = AccentBrush;
            }
            catch (Exception error)
            {
                _status.Text = "删除本机键位方案失败：" + error.Message;
                _status.Foreground = WarningBrush;
            }
        }

        private void ApplyLoadedProfile(F87KeyAssignmentProfileEntry profile)
        {
            _draft = profile.Draft;
            _activeProfilePath = profile.Path;
            _hasPendingAssignmentEdits = false;
            _hasPendingNameEdit = false;
            _hasUnsavedDraftChanges = false;
            _autosaveLoadFailed = false;
            _loading = true;
            try
            {
                _name.Text = _draft.Name;
                _profileName.Text = _draft.Name;
            }
            finally
            {
                _loading = false;
            }

            LoadSelectedAssignment();
            bool autosaved = SaveAutosavedDraft();
            RefreshAssignmentProfiles(profile.Path);
            UpdateProfileLibraryButtons();
            _status.Text = autosaved
                ? "已载入本机键位方案并更新当前草稿；未写入键盘。"
                : "已载入本机键位方案，但当前草稿自动保存失败；方案文件仍保留。";
            _status.Foreground = autosaved ? AccentBrush : WarningBrush;
        }

        private bool ConfirmReplaceUnsavedDraft()
        {
            if (!_hasUnsavedDraftChanges && !_autosaveLoadFailed)
            {
                return true;
            }

            return MessageBox.Show(
                DialogOwner,
                _autosaveLoadFailed
                    ? "自动保存草稿无法读取；载入会替换当前内存草稿，但原文件保留。继续？"
                    : "当前草稿自动保存失败；载入会替换未保存内容。继续？",
                "替换当前键位草稿",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning) == MessageBoxResult.Yes;
        }

        private void RefreshAssignmentProfiles(string selectedPath)
        {
            if (_profileLibraryList == null)
            {
                return;
            }

            if (selectedPath == null)
            {
                F87KeyAssignmentProfileEntry current = GetSelectedProfile();
                selectedPath = current == null ? null : current.Path;
            }

            _updatingProfileList = true;
            try
            {
                _profileLibraryList.Items.Clear();
                foreach (F87KeyAssignmentProfileEntry entry in
                    _profileLibrary.List())
                {
                    _profileLibraryList.Items.Add(entry);
                    if (selectedPath != null &&
                        String.Equals(
                            entry.Path,
                            selectedPath,
                            StringComparison.OrdinalIgnoreCase))
                    {
                        _profileLibraryList.SelectedItem = entry;
                    }
                }
            }
            finally
            {
                _updatingProfileList = false;
            }

            F87KeyAssignmentProfileEntry selected = GetSelectedProfile();
            if (selected != null && selected.IsValid)
            {
                _profileName.Text = selected.Name;
            }
            UpdateProfileLibraryButtons();
        }

        private void OnProfileLibrarySelectionChanged()
        {
            if (_updatingProfileList)
            {
                return;
            }

            F87KeyAssignmentProfileEntry selected = GetSelectedProfile();
            if (selected != null && selected.IsValid)
            {
                _profileName.Text = selected.Name;
            }
        }

        private void UpdateProfileLibraryButtons()
        {
            F87KeyAssignmentProfileEntry selected = GetSelectedProfile();
            bool hasSelection = selected != null;
            bool canUse = hasSelection && selected.IsValid;
            _loadProfileButton.IsEnabled = canUse;
            _copyProfileButton.IsEnabled = canUse;
            _renameProfileButton.IsEnabled = canUse;
            _deleteProfileButton.IsEnabled = hasSelection;
        }

        private F87KeyAssignmentProfileEntry GetSelectedProfile()
        {
            return _profileLibraryList == null
                ? null
                : _profileLibraryList.SelectedItem as
                    F87KeyAssignmentProfileEntry;
        }

        private F87KeyAssignmentProfileEntry FindProfileByName(string name)
        {
            F87KeyAssignmentProfileEntry match = null;
            foreach (F87KeyAssignmentProfileEntry entry in
                _profileLibrary.List())
            {
                if (!entry.IsValid ||
                    !String.Equals(
                        entry.Name,
                        name,
                        StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }
                if (match != null)
                {
                    throw new InvalidOperationException(
                        "键位方案存在重名文件；请先清理重复方案。");
                }
                match = entry;
            }
            return match;
        }

        private string GetProfileLibraryName()
        {
            if (String.IsNullOrWhiteSpace(_profileName.Text))
            {
                throw new ArgumentException("本机方案名称不能为空。");
            }
            return _profileName.Text.Trim();
        }

        private void ImportDraft(bool localProfile = false)
        {
            string path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "BYCOMBO4", "AULA F87 PRO", "profile.dct");
            if (!localProfile || !File.Exists(path))
            {
                OpenFileDialog dialog = new OpenFileDialog
                {
                    Title = "导入 F87 Pro 键位",
                    Filter = "PulseDrive 键位草稿 (*.pdassign)|*.pdassign|AULA 官方配置 (*.dct)|*.dct|JSON 文件 (*.json)|*.json",
                    FilterIndex = localProfile ? 2 : 1
                };
                if (dialog.ShowDialog(DialogOwner) != true) return;
                path = dialog.FileName;
            }

            bool official = String.Equals(Path.GetExtension(path), ".dct", StringComparison.OrdinalIgnoreCase);
            F87KeyAssignmentDraft incoming;
            F87KeyAssignmentLayer initialLayer = _loadedLayer;
            try
            {
                incoming = official ? F87OfficialProfileReader.ReadFile(path) : F87KeyAssignmentDraftCodec.ReadFile(path);
                if (official)
                {
                    F87ProKeyboardLayoutWindow preview = new F87ProKeyboardLayoutWindow(
                        false, null, incoming, F87KeyAssignmentLayer.Fn1, true)
                    { Owner = DialogOwner };
                    if (preview.ShowDialog() != true) return;
                    initialLayer = preview.SelectedLayer;
                }
            }
            catch (Exception error)
            {
                _status.Text = "导入失败：" + error.Message;
                _status.Foreground = WarningBrush;
                return;
            }

            if ((_draftStore.Exists ||
                _hasPendingAssignmentEdits ||
                _hasPendingNameEdit ||
                _hasUnsavedDraftChanges ||
                _autosaveLoadFailed) &&
                MessageBox.Show(
                    DialogOwner,
                    _autosaveLoadFailed
                        ? "导入会替换无法读取的本机自动保存文件。继续？"
                        : "导入会替换当前键位草稿。继续？",
                    "替换当前草稿",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Warning) != MessageBoxResult.Yes)
            {
                return;
            }

            try
            {
                _draft = incoming;
                _activeProfilePath = null;
                _profileLibraryList.SelectedIndex = -1;
                _profileName.Text = incoming.Name;
                _loading = true;
                try { _layer.SelectedIndex = initialLayer == F87KeyAssignmentLayer.Fn1 ? 1 : 0; }
                finally { _loading = false; }
                _hasPendingAssignmentEdits = false;
                _hasPendingNameEdit = false;
                _autosaveLoadFailed = false;
                LoadSelectedAssignment();
                if (SaveAutosavedDraft())
                {
                    _status.Text = "已导入并自动保存离线键位草稿；未写入设备。";
                    _status.Foreground = AccentBrush;
                }
                else
                {
                    _status.Text = "导入成功，但自动保存失败；请先导出草稿再关闭。";
                    _status.Foreground = WarningBrush;
                }
            }
            catch (Exception error)
            {
                _status.Text = "导入失败：" + error.Message;
                _status.Foreground = WarningBrush;
            }
        }

        private bool ExportDraft()
        {
            try
            {
                if (_hasPendingAssignmentEdits)
                {
                    _status.Text = "请先应用或丢弃当前键位编辑，再导出草稿。";
                    _status.Foreground = WarningBrush;
                    return false;
                }
                int unresolvedMacros =
                    _draft.CountUnresolvedMacroReferences(_macroLibrary.List());
                if (unresolvedMacros > 0)
                {
                    _status.Text = String.Format(
                        CultureInfo.InvariantCulture,
                        "导出已阻止：有 {0} 个宏引用不存在或名称不唯一；请逐个修复 KEY / FN1 指派。",
                        unresolvedMacros);
                    _status.Foreground = WarningBrush;
                    return false;
                }

                string name = String.IsNullOrWhiteSpace(_name.Text)
                    ? _draft.Name
                    : _name.Text.Trim();
                F87KeyAssignmentDraft exportDraft = _draft.Rename(name);
                SaveFileDialog dialog = new SaveFileDialog
                {
                    Title = "导出 F87 Pro 键位草稿",
                    Filter = "PulseDrive 键位草稿 (*.pdassign)|*.pdassign",
                    DefaultExt = ".pdassign",
                    AddExtension = true,
                    FileName = name + ".pdassign"
                };
                if (dialog.ShowDialog(DialogOwner) != true)
                {
                    return false;
                }
                if (_autosaveLoadFailed &&
                    MessageBox.Show(
                        DialogOwner,
                        "导出成功后会用当前草稿替换无法读取的本机自动保存文件。继续？",
                        "替换损坏的自动保存文件",
                        MessageBoxButton.YesNo,
                        MessageBoxImage.Warning) != MessageBoxResult.Yes)
                {
                    return false;
                }

                F87KeyAssignmentDraftCodec.WriteFile(
                    dialog.FileName,
                    exportDraft);
                _draft = exportDraft;
                _hasPendingAssignmentEdits = false;
                _hasPendingNameEdit = false;
                _autosaveLoadFailed = false;
                _loading = true;
                try
                {
                    _name.Text = _draft.Name;
                }
                finally
                {
                    _loading = false;
                }
                if (SaveAutosavedDraft())
                {
                    _status.Text = "已导出并自动保存离线键位草稿；不会写入设备。";
                    _status.Foreground = AccentBrush;
                }
                else
                {
                    _status.Text = "导出文件成功，但本机自动保存失败；关闭前请保留导出文件。";
                    _status.Foreground = WarningBrush;
                }
                return true;
            }
            catch (Exception error)
            {
                _status.Text = "导出失败：" + error.Message;
                _status.Foreground = WarningBrush;
                return false;
            }
        }

        private bool SaveAutosavedDraft()
        {
            if (_autosaveLoadFailed)
            {
                _hasUnsavedDraftChanges = true;
                UpdateMacroReferencePreview();
                return false;
            }

            bool saved;
            try
            {
                _draftStore.Save(_draft);
                _hasUnsavedDraftChanges = false;
                saved = true;
            }
            catch (Exception error)
            {
                _hasUnsavedDraftChanges = true;
                _autosaveLoadError = error.Message;
                saved = false;
            }

            UpdateMacroReferencePreview();
            return saved;
        }

        private void OnClosing(object sender, CancelEventArgs eventArgs)
        {
            if (_deviceWriteInProgress || !ResolveCloseRequests())
            {
                eventArgs.Cancel = true;
            }
        }

        private bool ResolveCloseRequests()
        {
            if (_hasPendingAssignmentEdits || _hasPendingNameEdit)
            {
                MessageBoxResult choice = MessageBox.Show(
                    DialogOwner,
                    String.Format(
                        CultureInfo.InvariantCulture,
                        "{0}选择“是”应用并自动保存，“否”丢弃本次编辑并关闭，“取消”返回。",
                        _hasPendingAssignmentEdits
                            ? String.Format(
                                CultureInfo.InvariantCulture,
                                "当前键位指派有未应用编辑，应用范围为 {0}。",
                                DescribeSelectedKeyNumbers(_loadedKeyNumbers))
                            : "草稿名称有未保存修改，不会改变任何键位指派。"),
                    "未应用的键位编辑",
                    MessageBoxButton.YesNoCancel,
                    MessageBoxImage.Warning);
                if (choice == MessageBoxResult.Cancel)
                {
                    return false;
                }
                if (choice == MessageBoxResult.Yes &&
                    !TryApplyPendingEdits(_loadedLayer, _loadedKeyNumbers))
                {
                    return false;
                }
                if (choice == MessageBoxResult.No)
                {
                    _hasPendingAssignmentEdits = false;
                    _pendingMacroReferenceName = null;
                    _hasPendingNameEdit = false;
                }
            }

            if (_hasUnsavedDraftChanges &&
                MessageBox.Show(
                    DialogOwner,
                    "本机自动保存未成功。选择“是”仍关闭并丢弃未保存内容，“否”返回窗口导出草稿。",
                    "未保存的键位草稿",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Warning) != MessageBoxResult.Yes)
            {
                return false;
            }
            return true;
        }

        private void SelectKind(F87KeyAssignmentKind kind)
        {
            for (int index = 0; index < _kind.Items.Count; index++)
            {
                KindOption option = _kind.Items[index] as KindOption;
                if (option != null && option.Kind == kind)
                {
                    _kind.SelectedIndex = index;
                    return;
                }
            }
        }

        private static IList<string> Choices(F87KeyAssignmentKind kind)
        {
            switch (kind)
            {
                case F87KeyAssignmentKind.KeyboardKey: return F87MacroKeyCatalog.All;
                case F87KeyAssignmentKind.Builtin: return F87BuiltinKeyCatalog.All.Where(s => s != "ResetKeyboard").ToArray();
                case F87KeyAssignmentKind.MouseButton:
                    return new[] { "Left", "Right", "Middle", "DoubleClick", "Back", "Forward", "WheelUp", "WheelDown" };
                case F87KeyAssignmentKind.Media:
                    return new[] { "PlayPause", "Mute", "Stop", "Previous", "Next", "VolumeUp", "VolumeDown",
                        "BrowserHome", "Calculator", "Mail", "MyComputer", "Favorites", "BrightnessUp",
                        "BrightnessDown", "Player", "Search", "BrowserBack", "BrowserForward", "BrowserStop", "BrowserRefresh" };
                case F87KeyAssignmentKind.Chord:
                    return new[] { "Ctrl+C", "Ctrl+V", "Ctrl+X", "Ctrl+Z", "Ctrl+S", "Ctrl+A",
                        "Ctrl+Shift+Escape", "Alt+Tab", "Alt+F4", "LWin+D", "LWin+Shift+S" };
                default: return null;
            }
        }

        private void UpdateValueHint()
        {
            if (_kind == null || _value == null)
            {
                return;
            }
            KindOption kind = _kind.SelectedItem as KindOption;
            if (kind == null)
            {
                _value.Visibility = Visibility.Visible;
                _value.IsEnabled = false;
                _value.ToolTip = "所选实体键的指派不同；选择新类别后可批量统一。";
                _macroValue.Visibility = Visibility.Collapsed;
                _macroReferenceStatus.Visibility = Visibility.Collapsed;
                UpdateDeviceWriteButton();
                return;
            }
            bool isMacro = kind.Kind == F87KeyAssignmentKind.Macro;
            if (!Object.Equals(_value.Tag, kind.Kind))
            {
                string text = _value.Text;
                _value.Tag = kind.Kind;
                _value.ItemsSource = Choices(kind.Kind);
                _value.Text = text;
            }
            _value.Visibility = isMacro ? Visibility.Collapsed : Visibility.Visible;
            _macroValue.Visibility = isMacro ? Visibility.Visible : Visibility.Collapsed;
            _macroReferenceStatus.Visibility =
                isMacro ? Visibility.Visible : Visibility.Collapsed;
            _value.IsEnabled = kind.Kind != F87KeyAssignmentKind.Unassigned;
            _value.ToolTip = kind.Kind == F87KeyAssignmentKind.KeyboardKey
                ? "使用本机键名，例如 Escape、A、F24、NumEqual、LCtrl、Copy"
                : kind.Kind == F87KeyAssignmentKind.MouseButton
                    ? "使用 Left、Right、Middle、Back、Forward、WheelUp 或 WheelDown"
                    : kind.Kind == F87KeyAssignmentKind.Media
                        ? "使用 PlayPause、Mute、Stop、Previous、Next、VolumeUp 等已观察名称"
                        : kind.Kind == F87KeyAssignmentKind.Builtin
                            ? "Disable：无功能；LockWin：锁 Win 键；Bluetooth1、Wireless24G、WindowsMode：连接及系统模式"
                        : kind.Kind == F87KeyAssignmentKind.Chord
                            ? "使用 + 连接本机键名，例如 Ctrl+Alt+Delete"
                            : "只保存为本机草稿文本，不推导设备报文";
            if (!_value.IsEnabled)
            {
                _value.Text = String.Empty;
            }
            if (isMacro)
            {
                string selectedMacroName = _loading
                    ? _value.Text
                    : _macroValue.SelectedItem as string;
                if (!_loading &&
                    String.IsNullOrWhiteSpace(selectedMacroName) &&
                    !_hasPendingAssignmentEdits)
                {
                    selectedMacroName = GetStoredMacroReferenceName();
                }
                RefreshMacroChoices(selectedMacroName);
            }
            UpdateDeviceWriteButton();
        }

        private void UpdateDeviceWriteButton()
        {
            if (_restoreSelectionButton != null)
            {
                _restoreSelectionButton.IsEnabled = !_deviceWriteInProgress;
            }
            if (_writeDeviceButton == null ||
                _layer == null ||
                _key == null ||
                _kind == null)
            {
                return;
            }

            LayerOption layer = _layer.SelectedItem as LayerOption;
            KindOption kind = _kind.SelectedItem as KindOption;
            List<int> selectedKeyNumbers = GetSelectedKeyNumbers();
            bool supported = false;
            if (layer != null &&
                selectedKeyNumbers.Count > 0 &&
                kind != null)
            {
                try
                {
                    F87KeyAssignment assignment = new F87KeyAssignment(
                        kind.Kind,
                        kind.Kind == F87KeyAssignmentKind.Unassigned
                            ? null
                            : _value.Text.Trim());
                    supported = true;
                    foreach (int keyNumber in selectedKeyNumbers)
                    {
                        if (!F87ProWiredKeyAssignmentCodec.CanWriteWithOfficialEvidence(
                            keyNumber,
                            assignment))
                        {
                            supported = false;
                            break;
                        }
                    }
                }
                catch (ArgumentException)
                {
                    supported = false;
                }
            }
            if (_draft != null &&
                layer != null &&
                selectedKeyNumbers.Count > 0)
            {
                try
                {
                    CheckSelection(layer.Layer, selectedKeyNumbers);
                    if (!_hasPendingAssignmentEdits)
                    {
                        supported = true;
                    }
                }
                catch (NotSupportedException)
                {
                }
            }

            if (_hasPendingAssignmentEdits && kind != null && kind.Kind == F87KeyAssignmentKind.Macro)
                supported = _macroValue.SelectedIndex >= 0 &&
                    selectedKeyNumbers.All(F87ProWiredKeyAssignmentCodec.IsWritableTargetKey);
            _writeDeviceButton.IsEnabled =
                _wiredEndpoint != null &&
                _wiredAssignmentService != null &&
                layer != null &&
                (layer.Layer == F87KeyAssignmentLayer.Key || layer.Layer == F87KeyAssignmentLayer.Fn1) &&
                selectedKeyNumbers.Count > 0 &&
                supported &&
                !_deviceWriteInProgress;
            _writeDeviceButton.ToolTip = selectedKeyNumbers.Count == 0
                ? "先选择一个或多个键；发送时只包含选择中已编辑的键位"
                : _wiredEndpoint == null
                ? "需要唯一的 258A:010C / FF00:0001 / 520 字节 Feature 接口"
                : supported
                    ? "只应用选择中的已编辑键位；备份当前层并逐字节回读；FN1 事务同时核对 KEY 不变，失败时恢复；实际效果待验收"
                    : "选择中含锁定键、无改动键或不支持的映射";
        }

        private void RefreshMacroChoices(string selectedName)
        {
            _updatingMacroValue = true;
            _macroValue.IsEnabled = false;
            try
            {
                _macroValue.Items.Clear();
                _macroEntries = _macroLibrary.List();
                _macroLibraryLoadError = null;
                HashSet<string> seen = new HashSet<string>(
                    StringComparer.OrdinalIgnoreCase);
                HashSet<string> duplicates = new HashSet<string>(
                    StringComparer.OrdinalIgnoreCase);
                List<string> names = new List<string>();
                foreach (F87MacroLibraryEntry entry in _macroEntries)
                {
                    if (!entry.IsValid)
                    {
                        continue;
                    }

                    if (!seen.Add(entry.Macro.Name))
                    {
                        duplicates.Add(entry.Macro.Name);
                    }
                    else
                    {
                        names.Add(entry.Macro.Name);
                    }
                }

                foreach (string name in names)
                {
                    if (!duplicates.Contains(name))
                    {
                        _macroValue.Items.Add(name);
                    }
                }

                _macroValue.SelectedItem = null;
                foreach (string name in _macroValue.Items)
                {
                    if (String.Equals(
                        name,
                        selectedName,
                        StringComparison.OrdinalIgnoreCase))
                    {
                        _macroValue.SelectedItem = name;
                        break;
                    }
                }
                _macroValue.IsEnabled = true;
            }
            catch (IOException error)
            {
                _macroEntries = null;
                _macroLibraryLoadError = error.Message;
                _macroValue.Items.Clear();
                _macroValue.SelectedIndex = -1;
            }
            catch (UnauthorizedAccessException error)
            {
                _macroEntries = null;
                _macroLibraryLoadError = error.Message;
                _macroValue.Items.Clear();
                _macroValue.SelectedIndex = -1;
            }
            finally
            {
                _updatingMacroValue = false;
            }
            UpdateMacroReferencePreview();
        }

        private void OnMacroSelectionChanged(
            object sender,
            SelectionChangedEventArgs eventArgs)
        {
            if (_loading || _updatingMacroValue)
            {
                return;
            }

            string name = _macroValue.SelectedItem as string;
            if (name == null)
            {
                return;
            }

            _value.Text = name;
            _pendingMacroReferenceName = name;
            MarkAssignmentPending();
        }

        private void UpdateMacroReferencePreview()
        {
            if (_macroReferenceStatus == null ||
                _kind == null ||
                _layer == null)
            {
                return;
            }

            KindOption kind = _kind.SelectedItem as KindOption;
            LayerOption layer = _layer.SelectedItem as LayerOption;
            if (kind == null ||
                kind.Kind != F87KeyAssignmentKind.Macro ||
                layer == null)
            {
                return;
            }

            List<int> keyNumbers = GetSelectedKeyNumbers();
            if (keyNumbers.Count == 0)
            {
                SetMacroReferenceStatus("先选择一个或多个键位。");
                return;
            }
            if (_macroLibraryLoadError != null)
            {
                SetMacroReferenceStatus(
                    "读取本机宏库失败：" + _macroLibraryLoadError);
                return;
            }

            string pendingMacroName = _hasPendingAssignmentEdits
                ? _pendingMacroReferenceName
                : null;
            F87MacroReferencePreview preview =
                F87MacroReferencePreview.Resolve(
                    _draft,
                    layer.Layer,
                    keyNumbers,
                    _macroEntries,
                    pendingMacroName);
            switch (preview.State)
            {
                case F87MacroReferencePreviewState.MixedSelection:
                    SetMacroReferenceStatus(String.Format(
                        CultureInfo.InvariantCulture,
                        "所选键位当前指派不同；选定宏并应用后会统一覆盖 {0} 个键。",
                        preview.SelectedKeyCount));
                    return;
                case F87MacroReferencePreviewState.NotMacro:
                    SetMacroReferenceStatus("当前所选键位不是宏指派；选择宏后可预览并应用到所选键。");
                    return;
                case F87MacroReferencePreviewState.NoReference:
                    SetMacroReferenceStatus("请选择宏库中的有效且名称唯一的宏。");
                    return;
                case F87MacroReferencePreviewState.LibraryUnavailable:
                    SetMacroReferenceStatus("本机宏库当前不可用，不能预览宏详情。");
                    return;
                case F87MacroReferencePreviewState.Missing:
                    SetMacroReferenceStatus(String.Format(
                        CultureInfo.InvariantCulture,
                        "宏引用“{0}”不存在或无效，不能应用/导出。{1}",
                        preview.MacroName,
                        preview.InvalidEntryCount == 0
                            ? String.Empty
                            : String.Format(
                                CultureInfo.InvariantCulture,
                                " 宏库另有 {0} 个损坏文件。",
                                preview.InvalidEntryCount)));
                    return;
                case F87MacroReferencePreviewState.Ambiguous:
                    SetMacroReferenceStatus(String.Format(
                        CultureInfo.InvariantCulture,
                        "宏引用“{0}”有 {1} 个同名项，无法确定。",
                        preview.MacroName,
                        preview.MatchCount));
                    return;
            }

            F87Macro macro = preview.Macro;
            SetMacroReferenceStatus(String.Format(
                CultureInfo.InvariantCulture,
                "{0}：{1} · 单轮 {2} ms · {3} · {4} 个事件 · 触发键：{5} · 不写入键盘。",
                preview.IsPending
                    ? "待应用到所选 " + preview.SelectedKeyCount.ToString(
                        CultureInfo.InvariantCulture) + " 键"
                    : _hasUnsavedDraftChanges
                        ? "未自动保存的本机草稿"
                        : "本机草稿",
                macro.Name,
                macro.DurationMilliseconds,
                DescribeMacroLoop(macro),
                macro.Events.Count,
                macro.TriggerKey ?? "无"));
        }

        private string GetCurrentMacroReferenceName()
        {
            if (_hasPendingAssignmentEdits &&
                !String.IsNullOrWhiteSpace(_pendingMacroReferenceName))
            {
                return _pendingMacroReferenceName;
            }

            string selectedName = _macroValue.SelectedItem as string;
            if (!String.IsNullOrWhiteSpace(selectedName))
            {
                return selectedName;
            }

            return GetStoredMacroReferenceName();
        }

        private string GetStoredMacroReferenceName()
        {
            LayerOption layer = _layer.SelectedItem as LayerOption;
            if (layer == null)
            {
                return null;
            }

            F87KeyAssignment assignment = _draft.GetCommonAssignment(
                layer.Layer,
                GetSelectedKeyNumbers());
            return assignment != null &&
                assignment.Kind == F87KeyAssignmentKind.Macro
                ? assignment.Value
                : null;
        }

        private static string DescribeMacroLoop(F87Macro macro)
        {
            switch (macro.LoopMode)
            {
                case F87MacroLoopMode.Once:
                    return "单次 · 1 轮";
                case F87MacroLoopMode.FixedCount:
                    return "固定循环 · " +
                        macro.ExecutionCount.ToString(
                            CultureInfo.InvariantCulture) + " 轮";
                case F87MacroLoopMode.UntilTriggerKeyReleased:
                    return "按住触发键循环";
                case F87MacroLoopMode.UntilAnyKeyPressed:
                    return "直到任意键按下";
                default:
                    return "循环设置未知";
            }
        }

        private void SetMacroReferenceStatus(string message)
        {
            _macroReferenceStatus.Text = message;
            _macroReferenceStatus.ToolTip = message;
        }

        private string GetDraftName()
        {
            return String.IsNullOrWhiteSpace(_name.Text)
                ? _draft.Name
                : _name.Text.Trim();
        }

        private static TextBlock AddEditorRow(
            Grid grid,
            int row,
            string label,
            UIElement control)
        {
            TextBlock caption = Label(label, 0);
            Grid.SetRow(caption, row);
            grid.Children.Add(caption);
            Grid.SetRow(control, row);
            Grid.SetColumn(control, 1);
            grid.Children.Add(control);
            return caption;
        }

        private static TextBlock Label(string text, int column)
        {
            TextBlock label = new TextBlock
            {
                Text = text,
                FontSize = 12,
                Foreground = MutedBrush,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(8, 0, 0, 0)
            };
            Grid.SetColumn(label, column);
            return label;
        }

        private static Button Button(string text, string tooltip)
        {
            Button button = new Button
            {
                Content = text,
                Height = 26,
                MinHeight = 0,
                Padding = new Thickness(12, 0, 12, 0),
                FontSize = 12,
                VerticalAlignment = VerticalAlignment.Center,
                ToolTip = tooltip
            };
            AutomationProperties.SetName(button, text);
            return button;
        }

        private static Brush Brush(string value)
        {
            return new SolidColorBrush(
                (Color)ColorConverter.ConvertFromString(value));
        }

        private sealed class LayerOption
        {
            internal LayerOption(string name, F87KeyAssignmentLayer layer)
            {
                Name = name;
                Layer = layer;
            }

            public string Name { get; private set; }
            public F87KeyAssignmentLayer Layer { get; private set; }
            public override string ToString() { return Name; }
        }

        private sealed class KindOption
        {
            internal KindOption(string name, F87KeyAssignmentKind kind)
            {
                Name = name;
                Kind = kind;
            }

            public string Name { get; private set; }
            public F87KeyAssignmentKind Kind { get; private set; }
            public override string ToString() { return Name; }
        }

        private sealed class KeyOption
        {
            internal KeyOption(F87ProKeyboardLayoutKey key)
            {
                Key = key;
            }

            public F87ProKeyboardLayoutKey Key { get; private set; }
            public override string ToString()
            {
                return String.Format(
                    CultureInfo.InvariantCulture,
                    "K{0} · {1}",
                    Key.KeyNumber,
                    Key.Label);
            }
        }
    }
}
