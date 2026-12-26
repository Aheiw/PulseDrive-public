using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;
using PulseDrive.Core.Profiles;

using MessageBox = PulseDrive.App.DriverDialog;

namespace PulseDrive.App
{
    internal sealed class F87ProMacroWindow : Window
    {
        private const int MaximumPreviewRows = 500;

        private static readonly Brush TextBrush = AulaF87Theme.Text;
        private static readonly Brush MutedBrush = AulaF87Theme.Muted;
        private static readonly Brush MacroBorderBrush = AulaF87Theme.Line;

        private readonly TextBox _name;
        private readonly TextBox _duration;
        private readonly TextBox _executionCount;
        private readonly TextBox _eventTime;
        private readonly ComboBox _loopMode;
        private readonly ComboBox _triggerKey;
        private readonly ComboBox _action;
        private readonly ComboBox _key;
        private readonly TextBox _eventValue;
        private readonly ListView _eventsView;
        private readonly TextBlock _eventsEmptyState;
        private readonly ListView _previewView;
        private readonly TextBlock _status;
        private readonly Button _recordButton;
        private readonly TextBlock _recordIcon;
        private readonly TextBlock _recordLabel;
        private readonly Button _eventButton;
        private readonly Button _openButton;
        private readonly DispatcherTimer _recordingTimer;
        private readonly List<F87MacroEvent> _events = new List<F87MacroEvent>();
        private F87MacroRecordingBuffer _recordingBuffer;
        private GlobalKeyboardRecorder _keyboardRecorder;
        private Stopwatch _recordingWatch;
        private F87MacroLibrary _library;
        private Window _interactionOwner;
        private Action _embeddedCloseRequested;
        private string _currentPath;
        private string _savedName;
        private int _selectedEventIndex = -1;
        private bool _dirty;
        private bool _loadingMacro;
        private bool _loadingEvent;

        public F87ProMacroWindow()
        {
            _interactionOwner = this;
            Title = "F87 Pro 宏编辑";
            Width = 980;
            Height = Math.Min(720, SystemParameters.WorkArea.Height - 36);
            MinWidth = 760;
            MinHeight = 540;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            AulaF87Theme.Apply(this);

            Grid root = new Grid { Margin = new Thickness(16) };
            AutomationProperties.SetAutomationId(root, "F87MacroEditor");
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            Content = root;

            Border headingSurface = new Border
            {
                Background = Brushes.Transparent,
                BorderBrush = MacroBorderBrush,
                BorderThickness = new Thickness(0, 0, 0, 1),
                CornerRadius = new CornerRadius(0),
                Padding = new Thickness(0, 0, 0, 10),
                Margin = new Thickness(0, 0, 0, 12)
            };
            Grid headingBar = new Grid();
            AutomationProperties.SetAutomationId(headingBar, "F87MacroHeader");
            headingBar.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            headingBar.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            headingBar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            headingBar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            Grid headingIdentity = new Grid();
            headingIdentity.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            headingIdentity.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            Button closeEditor = DriverTheme.IconButton("\uE8BB", "关闭宏编辑");
            closeEditor.Margin = new Thickness(0, 0, 8, 0);
            AutomationProperties.SetAutomationId(closeEditor, "F87MacroCloseEditor");
            closeEditor.Click += delegate { RequestClose(); };
            headingIdentity.Children.Add(closeEditor);
            _name = new TextBox
            {
                Text = "新建宏",
                Height = 34,
                MinHeight = 0,
                Width = 240,
                MaxWidth = 240,
                FontSize = 14,
                FontWeight = FontWeights.SemiBold,
                Padding = new Thickness(8, 0, 8, 0),
                VerticalContentAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Left,
                MaxLength = F87Macro.MaximumNameLength,
                ToolTip = "宏名称"
            };
            AutomationProperties.SetName(_name, "宏名称");
            AutomationProperties.SetAutomationId(_name, "F87MacroName");
            Grid.SetColumn(_name, 1);
            headingIdentity.Children.Add(_name);
            headingBar.Children.Add(headingIdentity);
            StackPanel headerCommands = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(16, 0, 0, 0)
            };
            AutomationProperties.SetAutomationId(headerCommands, "F87MacroHeaderCommands");
            _openButton = DriverTheme.IconButton("\uE8E5", "打开本机宏");
            _openButton.Margin = new Thickness(0, 0, 8, 0);
            AutomationProperties.SetAutomationId(_openButton, "F87MacroOpen");
            _openButton.Click += delegate { OpenMacro(); };
            headerCommands.Children.Add(_openButton);
            Grid.SetColumn(headerCommands, 1);
            headingBar.Children.Add(headerCommands);
            root.SizeChanged += delegate
            {
                bool compact = root.ActualWidth < 590;
                Grid.SetColumnSpan(headingIdentity, compact ? 2 : 1);
                Grid.SetRow(headerCommands, compact ? 1 : 0);
                Grid.SetColumn(headerCommands, compact ? 0 : 1);
                Grid.SetColumnSpan(headerCommands, compact ? 2 : 1);
                headerCommands.HorizontalAlignment = compact
                    ? HorizontalAlignment.Left
                    : HorizontalAlignment.Right;
                headerCommands.Margin = compact
                    ? new Thickness(44, 8, 0, 0)
                    : new Thickness(16, 0, 0, 0);
            };
            headingSurface.Child = headingBar;
            root.Children.Add(headingSurface);

            WrapPanel definition = new WrapPanel
            {
                Background = Brushes.Transparent,
                VerticalAlignment = VerticalAlignment.Center
            };
            AutomationProperties.SetAutomationId(definition, "F87MacroDefinition");
            StackPanel durationGroup = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 2, 16, 2)
            };
            durationGroup.Children.Add(new TextBlock
            {
                Text = "总时长",
                Foreground = MutedBrush,
                FontSize = 12,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 8, 0)
            });
            _duration = CreateTextBox("1000");
            _duration.Width = 84;
            _duration.Margin = new Thickness(0, 0, 6, 0);
            _duration.ToolTip = "一轮宏的总时长，单位毫秒";
            AutomationProperties.SetName(_duration, "一轮宏的总时长，毫秒");
            AutomationProperties.SetAutomationId(_duration, "F87MacroDuration");
            durationGroup.Children.Add(_duration);
            durationGroup.Children.Add(new TextBlock
            {
                Text = "ms",
                Foreground = MutedBrush,
                FontSize = 12,
                VerticalAlignment = VerticalAlignment.Center
            });
            definition.Children.Add(durationGroup);

            Grid loopSettings = new Grid
            {
                Width = 278,
                Margin = new Thickness(0, 2, 16, 2)
            };
            loopSettings.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            loopSettings.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(64) });
            _loopMode = new ComboBox { VerticalContentAlignment = VerticalAlignment.Center };
            AddLoopOption("单次", F87MacroLoopMode.Once);
            AddLoopOption("固定轮数", F87MacroLoopMode.FixedCount);
            AddLoopOption("循环直到按键松开", F87MacroLoopMode.UntilTriggerKeyReleased);
            AddLoopOption("循环直到任意按键按下", F87MacroLoopMode.UntilAnyKeyPressed);
            _loopMode.SelectedIndex = 0;
            _loopMode.SelectionChanged += delegate { UpdateLoopControls(); };
            AutomationProperties.SetName(_loopMode, "宏循环模式");
            AutomationProperties.SetAutomationId(_loopMode, "F87MacroLoopMode");
            loopSettings.Children.Add(_loopMode);
            _executionCount = CreateTextBox("1");
            _executionCount.Width = 56;
            _executionCount.Margin = new Thickness(8, 0, 0, 0);
            _executionCount.ToolTip = "固定循环轮数";
            AutomationProperties.SetName(_executionCount, "固定循环轮数");
            AutomationProperties.SetAutomationId(_executionCount, "F87MacroExecutionCount");
            Grid.SetColumn(_executionCount, 1);
            loopSettings.Children.Add(_executionCount);
            definition.Children.Add(loopSettings);

            StackPanel triggerRow = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Margin = new Thickness(0, 2, 0, 2),
                VerticalAlignment = VerticalAlignment.Center
            };
            triggerRow.Children.Add(new TextBlock
            {
                Text = "本地触发键",
                Foreground = MutedBrush,
                FontSize = 12,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 10, 0)
            });
            _triggerKey = new ComboBox
            {
                Width = 160,
                ToolTip = "仅用于本地循环预览，不代表键盘上的宏绑定"
            };
            foreach (string key in F87MacroKeyCatalog.All)
            {
                _triggerKey.Items.Add(key);
            }
            _triggerKey.SelectedItem = "Space";
            AutomationProperties.SetName(_triggerKey, "本地宏循环触发键");
            AutomationProperties.SetAutomationId(_triggerKey, "F87MacroTriggerKey");
            triggerRow.Children.Add(_triggerKey);
            definition.Children.Add(triggerRow);
            Border definitionSurface = new Border
            {
                Background = Brushes.Transparent,
                BorderBrush = MacroBorderBrush,
                BorderThickness = new Thickness(0, 0, 0, 1),
                CornerRadius = new CornerRadius(0),
                Padding = new Thickness(0, 0, 0, 12),
                Margin = new Thickness(0, 0, 0, 12),
                Child = definition
            };
            Grid.SetRow(definitionSurface, 1);
            root.Children.Add(definitionSurface);

            WrapPanel eventEditor = new WrapPanel
            {
                Margin = new Thickness(0),
                VerticalAlignment = VerticalAlignment.Center
            };
            AutomationProperties.SetAutomationId(eventEditor, "F87MacroEventTools");
            _eventTime = CreateTextBox("0");
            _eventTime.Width = 76;
            _eventTime.Margin = new Thickness(0, 2, 4, 2);
            AutomationProperties.SetName(_eventTime, "事件时间，毫秒");
            AutomationProperties.SetAutomationId(_eventTime, "F87MacroEventTime");
            eventEditor.Children.Add(_eventTime);
            eventEditor.Children.Add(new TextBlock
            {
                Text = "ms",
                Foreground = MutedBrush,
                FontSize = 12,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 12, 0)
            });
            _key = new ComboBox
            {
                Width = 112,
                Margin = new Thickness(0, 2, 6, 2)
            };
            foreach (string key in F87MacroKeyCatalog.All)
            {
                _key.Items.Add(key);
            }
            foreach (string key in F87MacroEvent.MouseButtons) _key.Items.Add(key);
            _key.SelectedItem = "A";
            AutomationProperties.SetName(_key, "事件按键");
            AutomationProperties.SetAutomationId(_key, "F87MacroEventKey");
            eventEditor.Children.Add(_key);
            _eventValue = CreateTextBox("10");
            _eventValue.Width = 84;
            _eventValue.Margin = new Thickness(0, 2, 6, 2);
            _eventValue.Visibility = Visibility.Collapsed;
            _eventValue.ToolTip =
                "本机私有草稿数值；移动单位未确认，不代表像素或设备计数。";
            AutomationProperties.SetName(_eventValue, "本机动作数值");
            AutomationProperties.SetAutomationId(_eventValue, "F87MacroEventValue");
            eventEditor.Children.Add(_eventValue);
            _action = new ComboBox
            {
                Width = 104,
                Margin = new Thickness(0, 2, 8, 2)
            };
            _action.Items.Add(new ComboBoxItem
            {
                Content = "按下",
                Tag = F87MacroAction.KeyDown
            });
            _action.Items.Add(new ComboBoxItem
            {
                Content = "松开",
                Tag = F87MacroAction.KeyUp
            });
            _action.Items.Add(new ComboBoxItem
            {
                Content = "水平移动",
                Tag = F87MacroAction.HorizontalMove
            });
            _action.Items.Add(new ComboBoxItem
            {
                Content = "垂直移动",
                Tag = F87MacroAction.VerticalMove
            });
            _action.Items.Add(new ComboBoxItem
            {
                Content = "然后等待",
                Tag = F87MacroAction.Wait
            });
            _action.Items.Add(new ComboBoxItem { Content = "滚轮", Tag = F87MacroAction.Wheel });
            _action.SelectedIndex = 0;
            _action.SelectionChanged += delegate
            {
                UpdateEventControls();
                MarkDirty();
            };
            AutomationProperties.SetName(_action, "本机草稿事件动作");
            AutomationProperties.SetAutomationId(_action, "F87MacroEventAction");
            eventEditor.Children.Add(_action);
            _eventTime.KeyDown += OnEventEditorKeyDown;
            _eventValue.KeyDown += OnEventEditorKeyDown;
            _action.KeyDown += OnEventEditorKeyDown;
            _key.KeyDown += OnEventEditorKeyDown;

            _eventButton = DriverTheme.IconButton("\uE710", "添加事件");
            _eventButton.Margin = new Thickness(0, 2, 4, 2);
            _eventButton.Click += delegate { SaveEvent(); };
            AutomationProperties.SetName(_eventButton, "添加或更新本机宏事件");
            AutomationProperties.SetAutomationId(_eventButton, "F87MacroSaveEvent");
            eventEditor.Children.Add(_eventButton);
            Button newEvent = DriverTheme.IconButton("\uE8A5", "新增事件");
            newEvent.Margin = new Thickness(0, 2, 4, 2);
            newEvent.ToolTip = "取消当前选择，开始编辑一条新事件";
            AutomationProperties.SetAutomationId(newEvent, "F87MacroNewEvent");
            newEvent.Click += delegate { ResetEventEditor(); };
            eventEditor.Children.Add(newEvent);
            Button removeEvent = DriverTheme.IconButton("\uE74D", "删除选中事件");
            removeEvent.Margin = new Thickness(0, 2, 4, 2);
            AutomationProperties.SetAutomationId(removeEvent, "F87MacroDeleteSelected");
            removeEvent.Click += delegate { RemoveSelectedEvent(); };
            eventEditor.Children.Add(removeEvent);
            Button preview = DriverTheme.IconButton("\uE8A7", "刷新宏预览");
            preview.Margin = new Thickness(0, 2, 0, 2);
            AutomationProperties.SetAutomationId(preview, "F87MacroPreview");
            preview.Click += delegate { RefreshPreview(); };
            eventEditor.Children.Add(preview);
            _recordButton = CreateButton("开始录制");
            _recordButton.Margin = new Thickness(0, 0, 8, 0);
            _recordButton.MinWidth = 108;
            _recordIcon = (TextBlock)DriverTheme.Icon("\uE7C8", 10);
            _recordIcon.Width = 10;
            _recordIcon.Height = 14;
            _recordIcon.Margin = new Thickness(0, 0, 6, 0);
            _recordIcon.IsHitTestVisible = false;
            _recordLabel = new TextBlock { VerticalAlignment = VerticalAlignment.Center };
            StackPanel recordContent = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            recordContent.Children.Add(_recordIcon);
            recordContent.Children.Add(_recordLabel);
            _recordButton.Content = recordContent;
            _recordButton.MouseEnter += delegate { UpdateRecordingButton(_recordingBuffer != null); };
            _recordButton.MouseLeave += delegate { UpdateRecordingButton(_recordingBuffer != null); };
            UpdateRecordingButton(false);
            _recordButton.Click += delegate
            {
                if (_recordingBuffer == null)
                {
                    StartRecording();
                }
                else
                {
                    StopRecording(null);
                }
            };
            AutomationProperties.SetName(_recordButton, "开始或停止本机宏录制");
            AutomationProperties.SetAutomationId(_recordButton, "F87MacroRecord");
            headerCommands.Children.Add(_recordButton);
            Button save = DriverTheme.IconButton("\uE74E", "保存到本机");
            save.Background = DriverTheme.PrimaryButtonSurface;
            save.Foreground = DriverTheme.OnAccent;
            save.BorderBrush = DriverTheme.PrimaryButtonSurface;
            DriverTheme.MarkPrimary(save);
            AutomationProperties.SetAutomationId(save, "F87MacroSave");
            save.Click += delegate { SaveMacro(); };
            headerCommands.Children.Add(save);
            Border eventSurface = new Border
            {
                Background = Brushes.Transparent,
                BorderBrush = MacroBorderBrush,
                BorderThickness = new Thickness(0, 0, 0, 1),
                CornerRadius = new CornerRadius(0),
                Padding = new Thickness(0, 0, 0, 12),
                Margin = new Thickness(0, 0, 0, 12),
                Child = eventEditor
            };
            Grid.SetRow(eventSurface, 2);
            root.Children.Add(eventSurface);

            TabControl tabs = new TabControl
            {
                Background = Brushes.Transparent,
                BorderBrush = MacroBorderBrush,
                BorderThickness = new Thickness(0),
                Margin = new Thickness(0)
            };
            _eventsView = CreateListView();
            AutomationProperties.SetAutomationId(_eventsView, "F87MacroEventList");
            _eventsView.ItemContainerStyle = CreateEventItemStyle();
            ScrollViewer.SetHorizontalScrollBarVisibility(_eventsView, ScrollBarVisibility.Disabled);
            Grid eventsSurface = new Grid();
            eventsSurface.Children.Add(_eventsView);
            _eventsEmptyState = new TextBlock
            {
                Text = "暂无事件",
                Foreground = MutedBrush,
                FontSize = 13,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                IsHitTestVisible = false
            };
            AutomationProperties.SetAutomationId(
                _eventsEmptyState,
                "F87MacroEmptyEvents");
            eventsSurface.Children.Add(_eventsEmptyState);
            _eventsView.SelectionChanged += delegate { LoadSelectedEvent(); };
            _eventsView.MouseDoubleClick += delegate
            {
                if (_eventsView.SelectedIndex >= 0)
                {
                    LoadSelectedEvent();
                    _eventTime.Focus();
                    _eventTime.SelectAll();
                }
            };
            _previewView = CreateListView();
            AutomationProperties.SetAutomationId(_previewView, "F87MacroPreviewList");
            tabs.Items.Add(new TabItem { Header = "事件", Content = eventsSurface });
            tabs.Items.Add(new TabItem { Header = "预览", Content = _previewView });
            Border tabSurface = new Border
            {
                Background = Brushes.Transparent,
                BorderBrush = MacroBorderBrush,
                BorderThickness = new Thickness(0),
                CornerRadius = new CornerRadius(0),
                Padding = new Thickness(0),
                Margin = new Thickness(0, 0, 0, 12),
                Child = tabs
            };
            Grid.SetRow(tabSurface, 3);
            root.Children.Add(tabSurface);

            Grid footer = new Grid();
            footer.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            _status = new TextBlock
            {
                Text = "尚未保存",
                Foreground = MutedBrush,
                FontSize = 12,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            AutomationProperties.SetAutomationId(_status, "F87MacroStatus");
            footer.Children.Add(_status);
            Grid.SetRow(footer, 4);
            Border footerSurface = new Border
            {
                Background = Brushes.Transparent,
                BorderBrush = AulaF87Theme.Line,
                BorderThickness = new Thickness(0, 1, 0, 0),
                CornerRadius = new CornerRadius(0),
                Padding = new Thickness(0, 10, 0, 0),
                Child = footer
            };
            Grid.SetRow(footerSurface, 4);
            root.Children.Add(footerSurface);

            _name.TextChanged += delegate { MarkDirty(); };
            _duration.TextChanged += delegate { MarkDirty(); };
            _executionCount.TextChanged += delegate { MarkDirty(); };
            _eventTime.TextChanged += delegate { MarkDirty(); };
            _eventValue.TextChanged += delegate { MarkDirty(); };
            _key.SelectionChanged += delegate { MarkDirty(); };
            _loopMode.SelectionChanged += delegate { MarkDirty(); };
            _triggerKey.SelectionChanged += delegate { MarkDirty(); };
            _recordingTimer = new DispatcherTimer
            {
                Interval = TimeSpan.FromMilliseconds(250)
            };
            _recordingTimer.Tick += OnRecordingTimerTick;
            Closing += OnClosing;
            UpdateLoopControls();
            UpdateEventControls();
            RefreshEvents();
        }

        internal FrameworkElement DetachContentForEmbedding(
            Window interactionOwner,
            Action closeRequested)
        {
            if (interactionOwner == null)
            {
                throw new ArgumentNullException("interactionOwner");
            }
            if (closeRequested == null)
            {
                throw new ArgumentNullException("closeRequested");
            }
            FrameworkElement content = Content as FrameworkElement;
            if (content == null)
            {
                throw new InvalidOperationException("宏编辑内容已经被移除。");
            }

            Content = null;
            DriverTheme.ApplyScope(content, false);
            _interactionOwner = interactionOwner;
            _embeddedCloseRequested = closeRequested;
            interactionOwner.Closing += OnInteractionOwnerClosing;
            return content;
        }

        internal void FocusEditor()
        {
            _name.Focus();
            _name.SelectAll();
        }

        private bool HasOpenDropDown
        {
            get
            {
                return _loopMode.IsDropDownOpen ||
                    _triggerKey.IsDropDownOpen ||
                    _action.IsDropDownOpen ||
                    _key.IsDropDownOpen;
            }
        }

        internal bool TryHandleEscapeForEmbedding()
        {
            if (HasOpenDropDown)
            {
                return false;
            }
            RequestClose();
            return true;
        }

        internal F87ProMacroWindow(
            F87Macro macro,
            string path,
            F87MacroLibrary library)
            : this()
        {
            if (macro == null)
            {
                throw new ArgumentNullException("macro");
            }
            if (String.IsNullOrWhiteSpace(path))
            {
                throw new ArgumentException("宏库文件路径不能为空。", "path");
            }
            if (library == null)
            {
                throw new ArgumentNullException("library");
            }

            _library = library;
            _currentPath = path;
            _openButton.IsEnabled = false;
            LoadMacro(macro);
            SetStatus("已打开本机宏 · 未写入设备。", false);
        }

        private static TextBox CreateTextBox(string value)
        {
            return new TextBox
            {
                Text = value,
                Height = 32,
                MinHeight = 0,
                VerticalContentAlignment = VerticalAlignment.Center,
                Padding = new Thickness(6, 0, 6, 0),
                ToolTip = "毫秒"
            };
        }

        private static ListView CreateListView()
        {
            ListView list = new ListView
            {
                BorderThickness = new Thickness(0),
                Background = Brushes.Transparent,
                HorizontalContentAlignment = HorizontalAlignment.Stretch
            };
            return list;
        }

        private static Style CreateEventItemStyle()
        {
            Style style = new Style(typeof(ListViewItem));
            style.Setters.Add(new Setter(Control.ForegroundProperty, TextBrush));
            style.Setters.Add(new Setter(Control.BackgroundProperty, DriverTheme.Fill));
            style.Setters.Add(new Setter(Control.BorderBrushProperty, Brushes.Transparent));
            style.Setters.Add(new Setter(Control.BorderThicknessProperty, new Thickness(1)));
            style.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(16, 8, 16, 8)));
            style.Setters.Add(new Setter(FrameworkElement.MarginProperty, new Thickness(0, 16, 0, 0)));
            style.Setters.Add(new Setter(Control.HorizontalContentAlignmentProperty, HorizontalAlignment.Stretch));
            ControlTemplate template = new ControlTemplate(typeof(ListViewItem));
            FrameworkElementFactory chrome = new FrameworkElementFactory(typeof(Border));
            chrome.Name = "F87MacroEventChrome";
            chrome.SetValue(Border.BackgroundProperty,
                new TemplateBindingExtension(Control.BackgroundProperty));
            chrome.SetValue(Border.BorderBrushProperty,
                new TemplateBindingExtension(Control.BorderBrushProperty));
            chrome.SetValue(Border.BorderThicknessProperty,
                new TemplateBindingExtension(Control.BorderThicknessProperty));
            chrome.SetValue(Border.PaddingProperty,
                new TemplateBindingExtension(Control.PaddingProperty));
            chrome.SetValue(Border.CornerRadiusProperty, new CornerRadius(8));
            FrameworkElementFactory content = new FrameworkElementFactory(typeof(ContentPresenter));
            content.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Stretch);
            content.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            chrome.AppendChild(content);
            template.VisualTree = chrome;
            style.Setters.Add(new Setter(Control.TemplateProperty, template));
            Trigger selected = new Trigger { Property = ListViewItem.IsSelectedProperty, Value = true };
            selected.Setters.Add(new Setter(Control.BorderBrushProperty, DriverTheme.Accent));
            style.Triggers.Add(selected);
            Trigger focused = new Trigger { Property = UIElement.IsKeyboardFocusWithinProperty, Value = true };
            focused.Setters.Add(new Setter(Control.BorderBrushProperty, DriverTheme.FocusBorder));
            style.Triggers.Add(focused);
            return style;
        }

        private static Button CreateButton(string text)
        {
            Button button = new Button
            {
                Content = text,
                Padding = new Thickness(12, 0, 12, 0),
                Height = 34,
                MinHeight = 0,
                FontSize = 12,
                VerticalAlignment = VerticalAlignment.Center,
                Cursor = System.Windows.Input.Cursors.Hand
            };
            AutomationProperties.SetName(button, text);
            return button;
        }

        private void UpdateEventButton(bool replacing)
        {
            _eventButton.Content = DriverTheme.Icon(replacing ? "\uE70F" : "\uE710", 15);
            _eventButton.ToolTip = replacing ? "更新事件" : "添加事件";
        }

        private void UpdateRecordingButton(bool recording)
        {
            _recordIcon.Text = recording ? "\uE71A" : "\uE7C8";
            _recordLabel.Text = recording ? "停止录制" : "开始录制";
            _recordButton.ToolTip = recording
                ? "停止录制并替换当前宏事件列表"
                : "录制键盘、鼠标按键和滚轮；停止后替换当前事件列表";
        }

        private void AddLoopOption(string label, F87MacroLoopMode mode)
        {
            _loopMode.Items.Add(new ComboBoxItem
            {
                Content = label,
                Tag = mode
            });
        }

        private void UpdateLoopControls()
        {
            F87MacroLoopMode mode;
            _executionCount.IsEnabled = TryGetLoopMode(out mode) &&
                mode == F87MacroLoopMode.FixedCount;
            _triggerKey.IsEnabled = mode == F87MacroLoopMode.UntilTriggerKeyReleased;
            if (mode == F87MacroLoopMode.Once)
            {
                _executionCount.Text = "1";
            }
            else if (mode == F87MacroLoopMode.UntilTriggerKeyReleased ||
                     mode == F87MacroLoopMode.UntilAnyKeyPressed)
            {
                _executionCount.Text = "0";
            }
            else if (_executionCount.Text == "0")
            {
                _executionCount.Text = "1";
            }
        }

        private void UpdateEventControls()
        {
            ComboBoxItem item = _action.SelectedItem as ComboBoxItem;
            F87MacroAction action = item != null && item.Tag is F87MacroAction
                ? (F87MacroAction)item.Tag
                : F87MacroAction.KeyDown;
            bool keyAction = IsKeyAction(action);
            _key.Visibility = keyAction ? Visibility.Visible : Visibility.Collapsed;
            _key.IsEnabled = keyAction;
            _eventValue.Visibility = keyAction ? Visibility.Collapsed : Visibility.Visible;
            _eventValue.IsEnabled = !keyAction;
            if (action == F87MacroAction.Wheel)
            {
                _eventValue.ToolTip = "正数向上，负数向下，最多 127 步";
                AutomationProperties.SetName(_eventValue, "滚轮步数");
            }
            else if (action == F87MacroAction.Wait)
            {
                _eventValue.ToolTip =
                    "本机草稿等待时长，按毫秒解释；不代表已验证的官方宏语义。";
                AutomationProperties.SetName(_eventValue, "本机等待时长，毫秒");
            }
            else
            {
                _eventValue.ToolTip =
                    "本机私有草稿数值；移动单位未确认，不代表像素或设备计数。";
                AutomationProperties.SetName(_eventValue, "本机动作数值，移动单位未确认");
            }
        }

        private bool TryGetLoopMode(out F87MacroLoopMode mode)
        {
            ComboBoxItem item = _loopMode.SelectedItem as ComboBoxItem;
            if (item != null && item.Tag is F87MacroLoopMode)
            {
                mode = (F87MacroLoopMode)item.Tag;
                return true;
            }
            mode = F87MacroLoopMode.Once;
            return false;
        }

        private void SaveEvent()
        {
            if (_recordingBuffer != null)
            {
                SetStatus("录制期间不能编辑宏事件。", true);
                return;
            }

            int time;
            if (!TryReadInteger(_eventTime.Text, out time) ||
                time < 0 ||
                time > F87MacroEvent.MaximumTimeMilliseconds)
            {
                SetStatus("事件时间须为 0 至 600000 毫秒。", true);
                return;
            }
            ComboBoxItem actionItem = _action.SelectedItem as ComboBoxItem;
            if (actionItem == null || !(actionItem.Tag is F87MacroAction))
            {
                SetStatus("请选择有效的事件动作。", true);
                return;
            }
            F87MacroAction action = (F87MacroAction)actionItem.Tag;

            int duration;
            if (!TryReadInteger(_duration.Text, out duration) ||
                duration < 1 ||
                duration > F87Macro.MaximumDurationMilliseconds ||
                time > duration)
            {
                SetStatus("宏时长须为 1 至 600000 毫秒，且不早于当前事件。", true);
                return;
            }

            F87MacroEvent macroEvent;
            int value = 0;
            try
            {
                if (IsKeyAction(action))
                {
                    string key = _key.SelectedItem as string;
                    if (key == null)
                    {
                        SetStatus("请选择按键。", true);
                        return;
                    }
                    macroEvent = new F87MacroEvent(time, action, key);
                }
                else
                {
                    if (!TryReadSignedInteger(_eventValue.Text, out value))
                    {
                        SetStatus("动作数值必须是有效整数。", true);
                        return;
                    }
                    macroEvent = new F87MacroEvent(time, action, value);
                }
            }
            catch (ArgumentException error)
            {
                SetStatus(error.Message, true);
                return;
            }

            if (action == F87MacroAction.Wait &&
                (long)time + value > duration)
            {
                SetStatus("等待结束时间不能超过宏总时长。", true);
                return;
            }

            bool replacing = _selectedEventIndex >= 0 &&
                _selectedEventIndex < _events.Count;
            int insertionIndex;
            try
            {
                insertionIndex = replacing
                    ? F87MacroEventEditing.ReplaceSorted(
                        _events,
                        _selectedEventIndex,
                        macroEvent)
                    : F87MacroEventEditing.InsertSorted(_events, macroEvent);
            }
            catch (ArgumentException error)
            {
                SetStatus(error.Message, true);
                return;
            }

            RefreshEvents();
            _eventsView.SelectedIndex = insertionIndex;
            MarkDirty();
            SetStatus(
                replacing ? "事件已更新本地草稿。" : "事件已加入本地草稿。",
                false);
        }

        private void OnEventEditorKeyDown(
            object sender,
            System.Windows.Input.KeyEventArgs eventArgs)
        {
            if (eventArgs.Key != System.Windows.Input.Key.Enter)
            {
                return;
            }

            SaveEvent();
            eventArgs.Handled = true;
        }

        private void RemoveSelectedEvent()
        {
            int selectedIndex = _eventsView.SelectedIndex;
            if (selectedIndex < 0 || selectedIndex >= _events.Count)
            {
                return;
            }
            _events.RemoveAt(selectedIndex);
            RefreshEvents();
            ResetEventEditor();
            MarkDirty();
            SetStatus("事件已删除。", false);
        }

        private void LoadSelectedEvent()
        {
            int selectedIndex = _eventsView.SelectedIndex;
            if (selectedIndex < 0 || selectedIndex >= _events.Count)
            {
                _selectedEventIndex = -1;
                UpdateEventButton(false);
                return;
            }

            _selectedEventIndex = selectedIndex;
            F87MacroEvent macroEvent = _events[selectedIndex];
            _loadingEvent = true;
            try
            {
                _eventTime.Text = macroEvent.TimeMilliseconds.ToString(
                    CultureInfo.InvariantCulture);
                foreach (ComboBoxItem item in _action.Items)
                {
                    if (item.Tag is F87MacroAction &&
                        (F87MacroAction)item.Tag == macroEvent.Action)
                    {
                        _action.SelectedItem = item;
                        break;
                    }
                }

                if (IsKeyAction(macroEvent.Action))
                {
                    _key.SelectedItem = macroEvent.Key;
                }
                else
                {
                    _eventValue.Text = macroEvent.Value.ToString(
                        CultureInfo.InvariantCulture);
                }
            }
            finally
            {
                _loadingEvent = false;
            }
            UpdateEventControls();
            UpdateEventButton(true);
        }

        private void ResetEventEditor()
        {
            _loadingEvent = true;
            try
            {
                _eventsView.SelectedIndex = -1;
                _selectedEventIndex = -1;
                _eventTime.Text = "0";
                _action.SelectedIndex = 0;
                _key.SelectedItem = "A";
                _eventValue.Text = "10";
            }
            finally
            {
                _loadingEvent = false;
            }
            UpdateEventControls();
            UpdateEventButton(false);
        }

        private void RefreshEvents()
        {
            _selectedEventIndex = -1;
            _eventsView.Items.Clear();
            _eventsEmptyState.Visibility = _events.Count == 0
                ? Visibility.Visible
                : Visibility.Collapsed;
            Dictionary<int, F87MacroKeyInterval> intervalsByEvent =
                new Dictionary<int, F87MacroKeyInterval>();
            foreach (F87MacroKeyInterval interval in
                F87MacroTimeline.GetKeyIntervals(_events))
            {
                if (interval.StartEventIndex.HasValue)
                {
                    intervalsByEvent[interval.StartEventIndex.Value] = interval;
                }
                if (interval.EndEventIndex.HasValue)
                {
                    intervalsByEvent[interval.EndEventIndex.Value] = interval;
                }
            }

            for (int index = 0; index < _events.Count; index++)
            {
                int eventIndex = index;
                F87MacroEvent macroEvent = _events[index];
                F87MacroKeyInterval interval;
                string description = DescribeAction(macroEvent);
                if (intervalsByEvent.TryGetValue(index, out interval))
                {
                    description += "    " + DescribeKeyInterval(interval);
                }
                Grid row = new Grid
                {
                    MinHeight = 34,
                    VerticalAlignment = VerticalAlignment.Center
                };
                row.ColumnDefinitions.Add(new ColumnDefinition
                {
                    Width = new GridLength(76)
                });
                row.ColumnDefinitions.Add(new ColumnDefinition
                {
                    Width = new GridLength(1, GridUnitType.Star)
                });
                row.ColumnDefinitions.Add(new ColumnDefinition
                {
                    Width = new GridLength(36)
                });
                TextBlock time = new TextBlock
                {
                    Text = macroEvent.TimeMilliseconds.ToString(
                        CultureInfo.InvariantCulture) + " ms",
                    Foreground = MutedBrush,
                    FontSize = 12,
                    VerticalAlignment = VerticalAlignment.Center
                };
                row.Children.Add(time);
                TextBlock action = new TextBlock
                {
                    Text = description,
                    Foreground = TextBrush,
                    FontSize = 13,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    ToolTip = description,
                    VerticalAlignment = VerticalAlignment.Center
                };
                Grid.SetColumn(action, 1);
                row.Children.Add(action);
                Button remove = DriverTheme.IconButton("\uE74D", "删除事件");
                AutomationProperties.SetAutomationId(
                    remove,
                    "F87MacroDeleteEvent" +
                        index.ToString(CultureInfo.InvariantCulture));
                remove.Click += delegate
                {
                    _eventsView.SelectedIndex = eventIndex;
                    RemoveSelectedEvent();
                };
                Grid.SetColumn(remove, 2);
                row.Children.Add(remove);
                ListViewItem item = new ListViewItem
                {
                    Content = row
                };
                AutomationProperties.SetAutomationId(
                    item,
                    "F87MacroEventRow" + index.ToString(CultureInfo.InvariantCulture));
                AutomationProperties.SetName(
                    item,
                    macroEvent.TimeMilliseconds.ToString(
                        CultureInfo.InvariantCulture) + " 毫秒 " + description);
                _eventsView.Items.Add(item);
            }
        }

        private static string DescribeKeyInterval(F87MacroKeyInterval interval)
        {
            string start = interval.StartTimeMilliseconds.HasValue
                ? String.Format(
                    CultureInfo.InvariantCulture,
                    "开始 {0} ms",
                    interval.StartTimeMilliseconds.Value)
                : "开始未配对";
            string duration;
            if (interval.DurationMilliseconds.HasValue)
            {
                duration = String.Format(
                    CultureInfo.InvariantCulture,
                    "持续 {0} ms",
                    interval.DurationMilliseconds.Value);
            }
            else
            {
                duration = interval.StartTimeMilliseconds.HasValue
                    ? "持续未完成"
                    : "持续未知";
            }
            string end = interval.EndTimeMilliseconds.HasValue
                ? String.Format(
                    CultureInfo.InvariantCulture,
                    "结束 {0} ms",
                    interval.EndTimeMilliseconds.Value)
                : "结束未配对";
            return "本机草稿：" + start + " · " + duration + " · " + end;
        }

        private void RefreshPreview()
        {
            F87Macro macro;
            if (!TryBuildMacro(out macro))
            {
                return;
            }

            F87MacroPreview preview = F87MacroTimeline.Expand(macro, MaximumPreviewRows);
            _previewView.Items.Clear();
            foreach (F87MacroPreviewRow row in preview.Rows)
            {
                _previewView.Items.Add(String.Format(
                    CultureInfo.InvariantCulture,
                    "第 {0} 轮     {1,8} ms     {2}",
                    row.Iteration,
                    row.AbsoluteTimeMilliseconds,
                    DescribeAction(row.Event)));
            }
            if (preview.IsPartial)
            {
                _status.Text = preview.Rows.Count >= MaximumPreviewRows
                    ? String.Format(
                        CultureInfo.InvariantCulture,
                        "预览内容已截断，最多显示 {0} 个事件。",
                        MaximumPreviewRows)
                    : "循环结束条件取决于实际按键；这里只展示前三轮。";
            }
            else
            {
                _status.Text = String.Format(
                    CultureInfo.InvariantCulture,
                    "预览 {0} 个事件。",
                    preview.Rows.Count);
            }
            _status.Foreground = MutedBrush;
        }

        private bool TryBuildMacro(out F87Macro macro)
        {
            macro = null;
            int duration;
            int count;
            F87MacroLoopMode loopMode;
            if (!TryGetLoopMode(out loopMode) ||
                !TryReadInteger(_duration.Text, out duration) ||
                !TryReadInteger(_executionCount.Text, out count))
            {
                SetStatus("请检查时长与执行轮数。", true);
                return false;
            }

            try
            {
                string triggerKey = loopMode == F87MacroLoopMode.UntilTriggerKeyReleased
                    ? _triggerKey.SelectedItem as string
                    : null;
                macro = new F87Macro(
                    _name.Text,
                    duration,
                    loopMode,
                    count,
                    triggerKey,
                    _events);
                return true;
            }
            catch (ArgumentException error)
            {
                SetStatus(error.Message, true);
                return false;
            }
        }

        private void OpenMacro()
        {
            if (_recordingBuffer != null)
            {
                SetStatus("请先停止录制，再打开其他宏。", true);
                return;
            }

            OpenFileDialog dialog = new OpenFileDialog
            {
                Title = "打开 PulseDrive 本机宏",
                Filter = "PulseDrive 宏 (*.pdm)|*.pdm|所有文件 (*.*)|*.*",
                CheckFileExists = true
            };
            if (dialog.ShowDialog(_interactionOwner) != true)
            {
                return;
            }
            if (_dirty && !ConfirmDiscardChanges())
            {
                return;
            }

            try
            {
                LoadMacro(F87MacroCodec.ReadFile(dialog.FileName));
                _currentPath = dialog.FileName;
                SetStatus("已打开本机宏 · 未写入设备。", false);
            }
            catch (Exception error)
            {
                SetStatus("打开失败 · " + error.Message, true);
            }
        }

        private void SaveMacro()
        {
            if (_recordingBuffer != null)
            {
                SetStatus("请先停止录制，再保存宏。", true);
                return;
            }

            F87Macro macro;
            if (!TryBuildMacro(out macro))
            {
                return;
            }

            string path = _currentPath;
            if (String.IsNullOrEmpty(path))
            {
                SaveFileDialog dialog = new SaveFileDialog
                {
                    Title = "保存 PulseDrive 本机宏",
                    Filter = "PulseDrive 宏 (*.pdm)|*.pdm",
                    DefaultExt = ".pdm",
                    AddExtension = true,
                    FileName = SafeFileName(macro.Name)
                };
                if (dialog.ShowDialog(_interactionOwner) != true)
                {
                    return;
                }
                path = dialog.FileName;
            }

            try
            {
                if (!String.IsNullOrEmpty(_savedName) &&
                    !String.Equals(
                        _savedName,
                        macro.Name,
                        StringComparison.OrdinalIgnoreCase) &&
                    !F87MacroReferenceSafety.CanModify(
                        _interactionOwner,
                        _savedName,
                        "重命名"))
                {
                    return;
                }

                if (_library != null)
                {
                    _library.Update(_currentPath, macro);
                    _savedName = macro.Name;
                    _dirty = false;
                    SetStatus("已保存到本机宏库 · 不代表键盘已应用。", false);
                    return;
                }

                F87MacroCodec.WriteFile(path, macro);
                _currentPath = path;
                _savedName = macro.Name;
                _dirty = false;
                SetStatus("已保存到本机 · 不代表键盘已应用。", false);
            }
            catch (Exception error)
            {
                SetStatus("保存失败 · " + error.Message, true);
            }
        }

        private void LoadMacro(F87Macro macro)
        {
            _loadingMacro = true;
            try
            {
                _name.Text = macro.Name;
                _savedName = macro.Name;
                _duration.Text = macro.DurationMilliseconds.ToString(CultureInfo.InvariantCulture);
                foreach (ComboBoxItem item in _loopMode.Items)
                {
                    if ((F87MacroLoopMode)item.Tag == macro.LoopMode)
                    {
                        _loopMode.SelectedItem = item;
                        break;
                    }
                }
                _executionCount.Text = macro.ExecutionCount.ToString(CultureInfo.InvariantCulture);
                _triggerKey.SelectedItem = macro.TriggerKey ?? "Space";
                _events.Clear();
                _events.AddRange(macro.Events);
                RefreshEvents();
                ResetEventEditor();
                _previewView.Items.Clear();
            }
            finally
            {
                _loadingMacro = false;
            }
            _dirty = false;
        }

        private bool ConfirmDiscardChanges()
        {
            return MessageBox.Show(
                _interactionOwner,
                "宏有未保存的修改。仍要丢弃并继续吗？",
                "未保存的宏",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning) == MessageBoxResult.Yes;
        }

        private void StartRecording()
        {
            MessageBoxResult result = MessageBox.Show(
                _interactionOwner,
                String.Format(
                    CultureInfo.CurrentCulture,
                    "录制期间会捕获其他应用中的标准键盘、五个鼠标按键和垂直滚轮事件，保留左右修饰键。PulseDrive 窗口中的输入会被忽略。请勿在密码框或敏感内容中录制。内容保存在本机草稿中。最长 10 分钟、最多 1024 个事件，停止时补齐已按下按键的释放。将替换当前的 {0} 个宏事件。继续开始？",
                    _events.Count),
                "本机宏录制",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning);
            if (result != MessageBoxResult.Yes)
            {
                return;
            }

            F87MacroRecordingBuffer buffer = new F87MacroRecordingBuffer();
            Stopwatch watch = Stopwatch.StartNew();
            GlobalKeyboardRecorder recorder = new GlobalKeyboardRecorder(
                delegate(F87MacroAction action, string key)
                {
                    RecordKey(buffer, watch, action, key);
                },
                delegate(Exception error)
                {
                    Dispatcher.BeginInvoke(new Action(delegate
                    {
                        if (Object.ReferenceEquals(_recordingBuffer, buffer))
                        {
                            if (StopRecording(null))
                            {
                                SetStatus("录制因系统错误停止 · " + error.Message, true);
                            }
                        }
                    }));
                },
                delegate(int steps) { RecordKey(buffer, watch, F87MacroAction.Wheel, null, steps); });

            try
            {
                _recordingBuffer = buffer;
                _recordingWatch = watch;
                _keyboardRecorder = recorder;
                UpdateRecordingButton(true);
                _recordingTimer.Start();
                SetStatus("录制中 · 用鼠标切回此窗口并点击停止。", true);
                recorder.Start();
            }
            catch (Exception error)
            {
                try
                {
                    recorder.Dispose();
                }
                catch (Exception disposeError)
                {
                    SetStatus("录制启动失败且键盘钩子仍在运行 · 请点击停止。 " +
                        disposeError.Message, true);
                    return;
                }
                _recordingBuffer = null;
                _recordingWatch = null;
                _keyboardRecorder = null;
                watch.Stop();
                _recordingTimer.Stop();
                UpdateRecordingButton(false);
                SetStatus("无法开始录制 · " + error.Message, true);
            }
        }

        private void RecordKey(
            F87MacroRecordingBuffer buffer,
            Stopwatch watch,
            F87MacroAction action,
            string key,
            int wheelSteps = 0)
        {
            if (!Object.ReferenceEquals(_recordingBuffer, buffer) || !buffer.IsRecording)
            {
                return;
            }

            long elapsedMilliseconds = watch.ElapsedMilliseconds;
            if (elapsedMilliseconds >= F87Macro.MaximumDurationMilliseconds)
            {
                buffer.Stop(F87Macro.MaximumDurationMilliseconds);
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    if (Object.ReferenceEquals(_recordingBuffer, buffer))
                    {
                        StopRecording("已达到 10 分钟录制上限。");
                    }
                }));
                return;
            }

            int elapsed = (int)elapsedMilliseconds;
            if (!(wheelSteps == 0 ? buffer.TryRecord(elapsed, action, key) : buffer.TryRecordWheel(elapsed, wheelSteps)))
            {
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    if (Object.ReferenceEquals(_recordingBuffer, buffer))
                    {
                        string reason = buffer.IsEventLimitReached
                            ? "已达到 1024 个事件上限。"
                            : "已达到 10 分钟录制上限。";
                        StopRecording(reason);
                    }
                }));
            }
        }

        private void OnRecordingTimerTick(object sender, EventArgs eventArgs)
        {
            if (_recordingBuffer == null || _recordingWatch == null)
            {
                _recordingTimer.Stop();
                return;
            }

            long elapsed = _recordingWatch.ElapsedMilliseconds;
            if (elapsed >= F87Macro.MaximumDurationMilliseconds)
            {
                StopRecording("已达到 10 分钟录制上限。");
                return;
            }

            SetStatus(
                String.Format(
                    CultureInfo.InvariantCulture,
                    "录制中 · {0}:{1:00} · 事件 {2}",
                    elapsed / 60000,
                    (elapsed / 1000) % 60,
                    _recordingBuffer.EventCount),
                true);
        }

        private bool StopRecording(string reason)
        {
            return StopRecording(reason, true);
        }

        private bool StopRecording(string reason, bool applyRecordedEvents)
        {
            F87MacroRecordingBuffer buffer = _recordingBuffer;
            Stopwatch watch = _recordingWatch;
            if (buffer == null || watch == null)
            {
                return true;
            }

            _recordingTimer.Stop();
            try
            {
                _keyboardRecorder.Dispose();
            }
            catch (Exception error)
            {
                _recordingTimer.Start();
                SetStatus("停止录制失败 · " + error.Message, true);
                return false;
            }

            _keyboardRecorder = null;
            _recordingBuffer = null;
            _recordingWatch = null;
            watch.Stop();

            int elapsed = (int)Math.Min(
                F87Macro.MaximumDurationMilliseconds,
                watch.ElapsedMilliseconds);
            IList<F87MacroEvent> recordedEvents = buffer.Stop(elapsed);
            UpdateRecordingButton(false);
            if (applyRecordedEvents)
            {
                _events.Clear();
                _events.AddRange(recordedEvents);
                _duration.Text = Math.Max(1, elapsed).ToString(CultureInfo.InvariantCulture);
                RefreshEvents();
                ResetEventEditor();
                _previewView.Items.Clear();
                _dirty = true;
            }
            if (String.IsNullOrEmpty(reason))
            {
                reason = String.Format(
                    CultureInfo.InvariantCulture,
                    "录制已停止 · {0} 个输入事件 · 仅在本机草稿中。",
                    _events.Count);
            }
            SetStatus(reason, buffer.IsEventLimitReached || buffer.IsDurationLimitReached);
            return true;
        }

        private void RequestClose()
        {
            if (_embeddedCloseRequested == null)
            {
                Close();
                return;
            }
            if (!CanCloseEditor())
            {
                return;
            }

            _interactionOwner.Closing -= OnInteractionOwnerClosing;
            Action closeRequested = _embeddedCloseRequested;
            _embeddedCloseRequested = null;
            closeRequested();
        }

        private void OnClosing(object sender, System.ComponentModel.CancelEventArgs eventArgs)
        {
            if (!CanCloseEditor())
            {
                eventArgs.Cancel = true;
            }
        }

        private void OnInteractionOwnerClosing(
            object sender,
            System.ComponentModel.CancelEventArgs eventArgs)
        {
            if (eventArgs.Cancel)
            {
                return;
            }
            if (_embeddedCloseRequested != null && !CanCloseEditor())
            {
                eventArgs.Cancel = true;
            }
        }

        private bool CanCloseEditor()
        {
            if (_recordingBuffer != null)
            {
                string changes = _dirty ? "本次录制和所有未保存修改" : "本次录制";
                MessageBoxResult result = MessageBox.Show(
                    _interactionOwner,
                    "宏仍在录制。关闭窗口会停止并丢弃" + changes + "，确定关闭吗？",
                    "正在录制",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Warning);
                if (result != MessageBoxResult.Yes)
                {
                    return false;
                }
                if (!StopRecording("录制已随窗口关闭而丢弃。", false))
                {
                    return false;
                }
                return true;
            }
            if (_dirty && !ConfirmDiscardChanges())
            {
                return false;
            }
            return true;
        }

        private void MarkDirty()
        {
            if (_loadingMacro || _loadingEvent || _dirty)
            {
                return;
            }
            _dirty = true;
            SetStatus("有未保存修改。", false);
        }

        private static string SafeFileName(string value)
        {
            char[] invalid = Path.GetInvalidFileNameChars();
            StringBuilder result = new StringBuilder(value.Length);
            foreach (char character in value)
            {
                bool replace = Char.IsControl(character);
                for (int index = 0; !replace && index < invalid.Length; index++)
                {
                    replace = character == invalid[index];
                }
                result.Append(replace ? '_' : character);
            }

            string name = result.ToString().Trim().TrimEnd('.');
            if (name.Length == 0)
            {
                return "macro";
            }
            string stem = Path.GetFileNameWithoutExtension(name);
            string[] reserved = new string[] {
                "CON", "PRN", "AUX", "NUL", "COM1", "COM2", "COM3", "COM4", "COM5",
                "COM6", "COM7", "COM8", "COM9", "LPT1", "LPT2", "LPT3", "LPT4",
                "LPT5", "LPT6", "LPT7", "LPT8", "LPT9"
            };
            foreach (string valueToAvoid in reserved)
            {
                if (String.Equals(stem, valueToAvoid, StringComparison.OrdinalIgnoreCase))
                {
                    return "_" + name;
                }
            }
            return name;
        }

        private static bool TryReadInteger(string value, out int result)
        {
            return Int32.TryParse(
                value,
                NumberStyles.None,
                CultureInfo.InvariantCulture,
                out result);
        }

        private static bool TryReadSignedInteger(string value, out int result)
        {
            return Int32.TryParse(
                value,
                NumberStyles.AllowLeadingSign,
                CultureInfo.InvariantCulture,
                out result);
        }

        private static bool IsKeyAction(F87MacroAction action)
        {
            return action == F87MacroAction.KeyDown || action == F87MacroAction.KeyUp;
        }

        private static string DescribeAction(F87MacroEvent macroEvent)
        {
            switch (macroEvent.Action)
            {
                case F87MacroAction.KeyDown:
                    return "按下     " + macroEvent.Key;
                case F87MacroAction.KeyUp:
                    return "松开     " + macroEvent.Key;
                case F87MacroAction.Wheel:
                    return (macroEvent.Value > 0 ? "滚轮向上     " : "滚轮向下     ") +
                        Math.Abs(macroEvent.Value).ToString(CultureInfo.InvariantCulture);
                case F87MacroAction.HorizontalMove:
                    return "水平移动     " +
                        macroEvent.Value.ToString(CultureInfo.InvariantCulture) +
                        "（本机数值，单位未确认）";
                case F87MacroAction.VerticalMove:
                    return "垂直移动     " +
                        macroEvent.Value.ToString(CultureInfo.InvariantCulture) +
                        "（本机数值，单位未确认）";
                case F87MacroAction.Wait:
                    return "然后等待     " +
                        macroEvent.Value.ToString(CultureInfo.InvariantCulture) +
                        " ms（本机草稿）";
                default:
                    throw new ArgumentOutOfRangeException("macroEvent");
            }
        }

        private void SetStatus(string value, bool isError)
        {
            string display = value;
            bool hasDuplicateStartTime = HasDuplicateKeyStartTimes();
            if (!isError && hasDuplicateStartTime)
            {
                display = "重复开始时间 · " + display;
            }
            _status.Text = display;
            _status.Foreground = isError ? DriverTheme.Danger : MutedBrush;
            _status.ToolTip = hasDuplicateStartTime
                ? "官方驱动文案提示按键开始时间应不同。本机草稿保留现有事件；规则与设备宏语义尚未验证。"
                : null;
        }

        private bool HasDuplicateKeyStartTimes()
        {
            HashSet<int> startTimes = new HashSet<int>();
            for (int index = 0; index < _events.Count; index++)
            {
                F87MacroEvent macroEvent = _events[index];
                if (macroEvent.Action == F87MacroAction.KeyDown &&
                    !startTimes.Add(macroEvent.TimeMilliseconds))
                {
                    return true;
                }
            }
            return false;
        }

        private static Brush Brush(string value)
        {
            return new SolidColorBrush((Color)ColorConverter.ConvertFromString(value));
        }
    }
}
