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

namespace PulseDrive.App
{
    internal sealed class F87ProMacroWindow : Window
    {
        private const int MaximumPreviewRows = 500;

        private static readonly Brush TextBrush = Brush("#1E2924");
        private static readonly Brush MutedBrush = Brush("#66736C");
        private static readonly Brush MacroBorderBrush = Brush("#DCE4DF");
        private static readonly Brush AccentBrush = Brush("#16845B");
        private static readonly Brush AccentSoftBrush = Brush("#E1F1E9");
        private static readonly Brush WhiteBrush = Brushes.White;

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
        private readonly ListView _previewView;
        private readonly TextBlock _status;
        private readonly Button _recordButton;
        private readonly Button _eventButton;
        private readonly Button _openButton;
        private readonly DispatcherTimer _recordingTimer;
        private readonly List<F87MacroEvent> _events = new List<F87MacroEvent>();
        private F87MacroRecordingBuffer _recordingBuffer;
        private GlobalKeyboardRecorder _keyboardRecorder;
        private Stopwatch _recordingWatch;
        private F87MacroLibrary _library;
        private string _currentPath;
        private string _savedName;
        private int _selectedEventIndex = -1;
        private bool _dirty;
        private bool _loadingMacro;
        private bool _loadingEvent;

        public F87ProMacroWindow()
        {
            Title = "F87 Pro 宏编辑";
            Width = 800;
            Height = 640;
            MinWidth = 700;
            MinHeight = 540;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            Background = Brush("#F3F6F4");
            Foreground = TextBrush;
            FontFamily = new FontFamily("Segoe UI");

            Grid root = new Grid { Margin = new Thickness(22) };
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            Content = root;

            StackPanel heading = new StackPanel { Margin = new Thickness(0, 0, 0, 14) };
            heading.Children.Add(new TextBlock
            {
                Text = "宏编辑",
                FontSize = 20,
                FontWeight = FontWeights.SemiBold,
                Foreground = TextBrush
            });
            heading.Children.Add(new TextBlock
            {
                Text = "本机编辑与录制 · 不写入键盘",
                FontSize = 12,
                Foreground = MutedBrush,
                Margin = new Thickness(0, 4, 0, 0)
            });
            Grid.SetRow(heading, 0);
            root.Children.Add(heading);

            Grid definition = new Grid { Margin = new Thickness(0, 0, 0, 10) };
            definition.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            definition.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            definition.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            definition.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(140) });
            definition.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(250) });
            _name = new TextBox
            {
                Text = "新建宏",
                Height = 34,
                VerticalContentAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 10, 0),
                MaxLength = F87Macro.MaximumNameLength,
                ToolTip = "宏名称"
            };
            AutomationProperties.SetName(_name, "宏名称");
            definition.Children.Add(_name);
            _duration = CreateTextBox("1000");
            _duration.ToolTip = "一轮宏的总时长，单位毫秒";
            AutomationProperties.SetName(_duration, "一轮宏的总时长，毫秒");
            Grid.SetColumn(_duration, 1);
            definition.Children.Add(_duration);

            Grid loopSettings = new Grid { Margin = new Thickness(10, 0, 0, 0) };
            loopSettings.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            loopSettings.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(74) });
            _loopMode = new ComboBox { Height = 34, VerticalContentAlignment = VerticalAlignment.Center };
            AddLoopOption("单次", F87MacroLoopMode.Once);
            AddLoopOption("固定轮数", F87MacroLoopMode.FixedCount);
            AddLoopOption("直到触发键松开", F87MacroLoopMode.UntilTriggerKeyReleased);
            AddLoopOption("直到任意键按下", F87MacroLoopMode.UntilAnyKeyPressed);
            _loopMode.SelectedIndex = 0;
            _loopMode.SelectionChanged += delegate { UpdateLoopControls(); };
            AutomationProperties.SetName(_loopMode, "宏循环模式");
            loopSettings.Children.Add(_loopMode);
            _executionCount = CreateTextBox("1");
            _executionCount.Width = 74;
            _executionCount.ToolTip = "固定循环轮数";
            AutomationProperties.SetName(_executionCount, "固定循环轮数");
            Grid.SetColumn(_executionCount, 1);
            loopSettings.Children.Add(_executionCount);
            Grid.SetColumn(loopSettings, 2);
            definition.Children.Add(loopSettings);

            StackPanel triggerRow = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Margin = new Thickness(0, 6, 0, 0),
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
                Height = 34,
                Width = 160,
                ToolTip = "仅用于本地循环预览，不代表键盘上的宏绑定"
            };
            foreach (string key in F87MacroKeyCatalog.All)
            {
                _triggerKey.Items.Add(key);
            }
            _triggerKey.SelectedItem = "Space";
            AutomationProperties.SetName(_triggerKey, "本地宏循环触发键");
            triggerRow.Children.Add(_triggerKey);
            Grid.SetRow(triggerRow, 1);
            definition.Children.Add(triggerRow);
            Grid.SetRow(definition, 1);
            root.Children.Add(definition);

            WrapPanel eventEditor = new WrapPanel
            {
                Margin = new Thickness(0, 0, 0, 10),
                VerticalAlignment = VerticalAlignment.Center
            };
            _eventTime = CreateTextBox("0");
            _eventTime.Width = 84;
            _eventTime.Margin = new Thickness(0, 0, 6, 0);
            AutomationProperties.SetName(_eventTime, "事件时间，毫秒");
            eventEditor.Children.Add(_eventTime);
            _key = new ComboBox
            {
                Height = 34,
                Width = 128,
                Margin = new Thickness(0, 0, 6, 0)
            };
            foreach (string key in F87MacroKeyCatalog.All)
            {
                _key.Items.Add(key);
            }
            foreach (string key in F87MacroEvent.MouseButtons) _key.Items.Add(key);
            _key.SelectedItem = "A";
            AutomationProperties.SetName(_key, "事件按键");
            eventEditor.Children.Add(_key);
            _eventValue = CreateTextBox("10");
            _eventValue.Width = 84;
            _eventValue.Margin = new Thickness(0, 0, 6, 0);
            _eventValue.Visibility = Visibility.Collapsed;
            _eventValue.ToolTip =
                "本机私有草稿数值；移动单位未确认，不代表像素或设备计数。";
            AutomationProperties.SetName(_eventValue, "本机动作数值");
            eventEditor.Children.Add(_eventValue);
            _action = new ComboBox
            {
                Height = 34,
                Width = 104,
                Margin = new Thickness(0, 0, 8, 0)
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
            eventEditor.Children.Add(_action);
            _eventTime.KeyDown += OnEventEditorKeyDown;
            _eventValue.KeyDown += OnEventEditorKeyDown;
            _action.KeyDown += OnEventEditorKeyDown;
            _key.KeyDown += OnEventEditorKeyDown;

            _eventButton = CreateButton("添加事件", AccentBrush, WhiteBrush);
            _eventButton.Click += delegate { SaveEvent(); };
            AutomationProperties.SetName(_eventButton, "添加或更新本机宏事件");
            eventEditor.Children.Add(_eventButton);
            Button newEvent = CreateButton("新增", WhiteBrush, AccentBrush);
            newEvent.Margin = new Thickness(6, 0, 0, 0);
            newEvent.BorderBrush = MacroBorderBrush;
            newEvent.BorderThickness = new Thickness(1);
            newEvent.ToolTip = "取消当前选择，开始编辑一条新事件";
            newEvent.Click += delegate { ResetEventEditor(); };
            eventEditor.Children.Add(newEvent);
            Button removeEvent = CreateButton("删除选中", WhiteBrush, AccentBrush);
            removeEvent.Margin = new Thickness(6, 0, 0, 0);
            removeEvent.BorderBrush = MacroBorderBrush;
            removeEvent.BorderThickness = new Thickness(1);
            removeEvent.Click += delegate { RemoveSelectedEvent(); };
            eventEditor.Children.Add(removeEvent);
            Button preview = CreateButton("预览", AccentSoftBrush, AccentBrush);
            preview.Margin = new Thickness(6, 0, 0, 0);
            preview.Click += delegate { RefreshPreview(); };
            eventEditor.Children.Add(preview);
            _recordButton = CreateButton("开始录制", AccentBrush, WhiteBrush);
            _recordButton.Margin = new Thickness(6, 0, 0, 0);
            _recordButton.ToolTip = "录制键盘、鼠标按键和滚轮；停止后替换当前事件列表";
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
            eventEditor.Children.Add(_recordButton);
            Grid.SetRow(eventEditor, 2);
            root.Children.Add(eventEditor);

            TabControl tabs = new TabControl
            {
                Background = WhiteBrush,
                BorderBrush = MacroBorderBrush,
                Margin = new Thickness(0, 0, 0, 12)
            };
            _eventsView = CreateListView();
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
            tabs.Items.Add(new TabItem { Header = "事件", Content = _eventsView });
            tabs.Items.Add(new TabItem { Header = "预览", Content = _previewView });
            Grid.SetRow(tabs, 3);
            root.Children.Add(tabs);

            Grid footer = new Grid();
            footer.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            footer.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            _status = new TextBlock
            {
                Text = "尚未保存",
                Foreground = MutedBrush,
                FontSize = 12,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            footer.Children.Add(_status);
            StackPanel fileActions = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right
            };
            _openButton = CreateButton("打开", WhiteBrush, AccentBrush);
            _openButton.BorderBrush = MacroBorderBrush;
            _openButton.BorderThickness = new Thickness(1);
            _openButton.Click += delegate { OpenMacro(); };
            fileActions.Children.Add(_openButton);
            Button save = CreateButton("保存", AccentBrush, WhiteBrush);
            save.Margin = new Thickness(8, 0, 0, 0);
            save.Click += delegate { SaveMacro(); };
            fileActions.Children.Add(save);
            Grid.SetColumn(fileActions, 1);
            footer.Children.Add(fileActions);
            Grid.SetRow(footer, 4);
            root.Children.Add(footer);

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
                Height = 34,
                VerticalContentAlignment = VerticalAlignment.Center,
                Padding = new Thickness(8, 0, 8, 0),
                ToolTip = "毫秒"
            };
        }

        private static ListView CreateListView()
        {
            ListView list = new ListView
            {
                BorderThickness = new Thickness(0),
                Background = WhiteBrush,
                HorizontalContentAlignment = HorizontalAlignment.Stretch
            };
            return list;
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
                Cursor = System.Windows.Input.Cursors.Hand
            };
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
                _eventButton.Content = "添加事件";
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
            _eventButton.Content = "更新事件";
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
            _eventButton.Content = "添加事件";
        }

        private void RefreshEvents()
        {
            _selectedEventIndex = -1;
            _eventsView.Items.Clear();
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
                F87MacroEvent macroEvent = _events[index];
                F87MacroKeyInterval interval;
                string description = DescribeAction(macroEvent);
                if (intervalsByEvent.TryGetValue(index, out interval))
                {
                    description += "    " + DescribeKeyInterval(interval);
                }
                _eventsView.Items.Add(String.Format(
                    CultureInfo.InvariantCulture,
                    "{0,4} ms     {1}",
                    macroEvent.TimeMilliseconds,
                    description));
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
            if (dialog.ShowDialog(this) != true)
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
                if (dialog.ShowDialog(this) != true)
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
                        this,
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
                this,
                "宏有未保存的修改。仍要丢弃并继续吗？",
                "未保存的宏",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning) == MessageBoxResult.Yes;
        }

        private void StartRecording()
        {
            MessageBoxResult result = MessageBox.Show(
                this,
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
                _recordButton.Content = "停止录制";
                _recordButton.Background = Brush("#B33F35");
                _recordButton.ToolTip = "停止录制并替换当前宏事件列表";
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
                _recordButton.Content = "开始录制";
                _recordButton.Background = AccentBrush;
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
            _recordButton.Content = "开始录制";
            _recordButton.Background = AccentBrush;
            _recordButton.ToolTip = "录制键盘、鼠标按键和滚轮；停止后替换当前事件列表";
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

        private void OnClosing(object sender, System.ComponentModel.CancelEventArgs eventArgs)
        {
            if (_recordingBuffer != null)
            {
                string changes = _dirty ? "本次录制和所有未保存修改" : "本次录制";
                MessageBoxResult result = MessageBox.Show(
                    this,
                    "宏仍在录制。关闭窗口会停止并丢弃" + changes + "，确定关闭吗？",
                    "正在录制",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Warning);
                if (result != MessageBoxResult.Yes)
                {
                    eventArgs.Cancel = true;
                    return;
                }
                if (!StopRecording("录制已随窗口关闭而丢弃。", false))
                {
                    eventArgs.Cancel = true;
                    return;
                }
                return;
            }
            if (_dirty && !ConfirmDiscardChanges())
            {
                eventArgs.Cancel = true;
            }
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
            _status.Foreground = isError ? Brush("#A13F35") : MutedBrush;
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
