using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Ellipse = System.Windows.Shapes.Ellipse;
using Line = System.Windows.Shapes.Line;
using Microsoft.Win32;
using PulseDrive.Core.Devices.Atk;
using PulseDrive.Core.Profiles;
using PulseDrive.Core.Protocols.Atk;
using PulseDrive.Core.Transport;
using MessageBox = PulseDrive.App.DriverDialog;

namespace PulseDrive.App
{
    internal sealed class AtkProfileWindow : Window
    {
        private readonly DragonflyR1SeConfigurationService _service;
        private HidEndpoint _endpoint;
        private Window _dialogOwner;
        private readonly TabControl _tabs = new TabControl();
        private readonly TextBlock _status = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 7, 0, 7), FontSize = 11 };
        private readonly WrapPanel _commands = new WrapPanel();
        private readonly ProgressBar _busyIndicator = new ProgressBar
        {
            Height = 3,
            IsIndeterminate = true,
            Visibility = Visibility.Collapsed,
            Margin = new Thickness(0, 0, 0, 8)
        };
        private readonly Button _cancel;
        private readonly Grid _contentHost = new Grid();
        private readonly HubReveal _reveal;
        private readonly Grid _operationOverlay = new Grid { Visibility = Visibility.Collapsed };
        private readonly ProgressBar _overlayProgress = new ProgressBar
        {
            Height = 4, IsIndeterminate = true, Visibility = Visibility.Collapsed
        };
        private readonly TextBlock _overlayTitle = new TextBlock
        {
            FontSize = 16, FontWeight = FontWeights.SemiBold, Foreground = TextBrush,
            TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center
        };
        private readonly TextBlock _overlayMessage = new TextBlock
        {
            FontSize = 12, Foreground = MutedBrush, TextWrapping = TextWrapping.Wrap,
            TextAlignment = TextAlignment.Center, Margin = new Thickness(0, 10, 0, 12)
        };
        private readonly Button _retryRead;
        private readonly Button _returnToDraft;
        private readonly Button _retryMacroRead;
        private readonly Button _returnToMacroPage;
        private bool _macroReadFailed;
        private readonly List<Action> _update = new List<Action>();
        private readonly List<Action> _themeRefresh = new List<Action>();
        private AtkMouseProfile _profile;
        private DragonflyR1SeRawBackup _loaded;
        private string _loadedEndpointPath;
        private CancellationTokenSource _operation;
        private int _initialTabIndex;
        private bool _embedded;
        private bool _embeddedInitialLoadStarted;
        private int _selectedButtonSlot = -1;
        private readonly List<Button> _buttonSelectors = new List<Button>();
        private readonly List<MouseCallout> _buttonHotspots = new List<MouseCallout>();
        private FrameworkElement _buttonSelectorHost;
        private readonly List<FrameworkElement> _buttonEditors = new List<FrameworkElement>();
        private readonly List<ComboBox> _buttonActions = new List<ComboBox>();
        private Grid _buttonWorkspace;
        private ColumnDefinition _buttonPreviewColumn;
        private ColumnDefinition _buttonEditorColumn;
        private ScrollViewer _buttonEditorScroll;
        private Viewbox _buttonPreviewHost;
        private Image _buttonPreviewImage;
        private readonly List<Slider> _dpiSliders = new List<Slider>();
        private readonly List<CheckBox> _dpiPreserveOriginals = new List<CheckBox>();
        private readonly List<Border> _dpiCards = new List<Border>();
        private Button _dpiAddButton;
        private readonly List<TextBlock> _macroEmptyStates = new List<TextBlock>();
        private readonly List<Border>[] _stageSwatches = Enumerable.Range(0, 8)
            .Select(i => new List<Border>()).ToArray();
        private int?[] _previewColors = new int?[8];
        private TextBlock _boardProfileState;
        private Action<int> _selectBoardProfile;
        private string _localProfilePath;
        private string _backupProfilePath;
        private TextBlock _localProfileName;
        private TextBlock _localProfileDetail;
        private TextBlock _otherConnection;
        private TextBlock _otherBattery;
        private TextBlock _otherCharge;
        private StackPanel _otherPower;
        private TextBlock _otherFirmware;
        private TextBlock _otherIdentity;
        private Image _performanceMouse;
        private Image _otherMouse;
        private readonly List<Button> _appearanceButtons = new List<Button>();
        private string _mouseAppearance = "white";
        private bool _readFailed;
        private string _connectionStatus;
        private string _batteryStatus;
        private string _chargeStatus;
        private static readonly Dictionary<int, string> KeysByCode = BuildKeys();
        private static readonly string[] ButtonNames = { "左键", "右键", "中键", "侧键 1", "侧键 2", "底键" };
        private const string Filter = "ATK 鼠标配置 (*.pdatk)|*.pdatk";
        private static readonly Brush WindowBrush = DriverTheme.Window;
        private static readonly Brush SurfaceBrush = DriverTheme.Surface;
        private static readonly Brush SoftSurfaceBrush = DriverTheme.Fill;
        private static readonly Brush TextBrush = DriverTheme.Text;
        private static readonly Brush MutedBrush = DriverTheme.Muted;
        private static readonly Brush BorderColor = DriverTheme.Line;
        private static readonly Brush InputBorderBrush = DriverTheme.InputBorder;
        private static readonly Brush AccentBrush = DriverTheme.Accent;
        private static readonly Brush AccentSoftBrush = DriverTheme.AccentSoft;

        private sealed class DpiAxisControl
        {
            internal FrameworkElement Root;
            internal TextBlock Label;
            internal TextBox Field;
            internal Func<int?> Read;
            internal Action<int?> SetValue;
        }

        private sealed class DpiColorControl
        {
            internal Button Button;
            internal Func<int?> Read;
            internal Action<int?> SetValue;
        }

        public AtkProfileWindow(DragonflyR1SeConfigurationService service, HidEndpoint endpoint)
        {
            _service = service;
            _endpoint = endpoint;
            Title = "ATK / VXE R1 SE+  ·  配置编辑器";
            Width = 900;
            Height = Math.Min(740, SystemParameters.WorkArea.Height - 24);
            MinWidth = 640;
            MinHeight = 400;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            DriverTheme.Apply(this);
            InstallLocalStyles();
            DockPanel body = new DockPanel { Margin = new Thickness(0), LastChildFill = true };
            Content = body;
            Border commandBar = new Border
            {
                Background = WindowBrush,
                BorderBrush = BorderColor,
                BorderThickness = new Thickness(0, 0, 0, 1),
                Padding = new Thickness(16, 10, 16, 10),
                Margin = new Thickness(0),
                Child = _commands
            };
            DockPanel.SetDock(commandBar, Dock.Top);
            body.Children.Add(commandBar);
            _commands.Children.Add(CommandMenu("本地配置",
                MenuAction("新建", NewLocalProfile),
                MenuAction("打开配置", OpenLocalProfile),
                MenuAction("保存配置", SaveLocalProfile)));
            _commands.Children.Add(CommandMenu("备份",
                MenuAction("对照原始备份", delegate
                {
                    Capture();
                    OpenFileDialog dialog = new OpenFileDialog { Filter = "ATK 原始备份 (*.pdr1raw)|*.pdr1raw" };
                    if (dialog.ShowDialog(DialogOwner) != true) return;
                    DragonflyR1SeRawBackup backup = DragonflyR1SeRawBackupFile.Load(dialog.FileName);
                    _status.Text = "档案 " + backup.ProfileIndex + "  ·  " + _profile.CreateDraft(backup).ChangedBlockCount +
                        " 个数据块将发生变化";
                }),
                MenuAction("从备份编辑", delegate
                {
                    OpenFileDialog file = new OpenFileDialog { Filter = "鼠标备份 (*.pdr1raw)|*.pdr1raw" };
                    if (file.ShowDialog(DialogOwner) != true) return;
                    Reset(AtkMouseProfile.FromBackup(DragonflyR1SeRawBackupFile.Load(file.FileName)));
                    _backupProfilePath = file.FileName;
                    RefreshLocalProfileRow();
                })));
            _commands.Children.Add(Command("载入设备", async delegate { await ReviewAsync(true); }));
            _commands.Children.Add(Command("核对并应用", async delegate { await ReviewAsync(false); }));
            _commands.SizeChanged += delegate { LayoutCommandBar(); };
            LayoutCommandBar();
            _cancel = Command("取消操作", delegate { if (_operation != null) _operation.Cancel(); });
            _cancel.Visibility = Visibility.Collapsed;
            DockPanel.SetDock(_cancel, Dock.Bottom);
            body.Children.Add(_cancel);
            _retryRead = Command("重新读取", async delegate { await ReviewAsync(true); });
            _retryMacroRead = Command("重新读取宏快照", async delegate { await ReadMacroSnapshotAsync(); });
            _returnToDraft = Command("返回本地草稿", delegate
            {
                _readFailed = false;
                _operationOverlay.Visibility = Visibility.Collapsed;
                _commands.IsEnabled = _tabs.IsEnabled = true;
                _status.Text = "本地草稿可继续编辑；设备读取未完成";
            });
            _returnToMacroPage = Command("返回宏页面", delegate
            {
                _macroReadFailed = false;
                _operationOverlay.Visibility = Visibility.Collapsed;
                _commands.IsEnabled = _tabs.IsEnabled = true;
                _status.Text = "宏快照读取未完成；本地草稿未修改";
            });
            _retryMacroRead.Visibility = Visibility.Collapsed;
            _returnToMacroPage.Visibility = Visibility.Collapsed;
            Grid overlayContent = new Grid();
            overlayContent.HorizontalAlignment = HorizontalAlignment.Center;
            overlayContent.VerticalAlignment = VerticalAlignment.Center;
            overlayContent.MaxWidth = 460;
            StackPanel overlayPanel = new StackPanel { Margin = new Thickness(28), HorizontalAlignment = HorizontalAlignment.Stretch };
            overlayPanel.Children.Add(_overlayProgress);
            overlayPanel.Children.Add(_overlayTitle);
            overlayPanel.Children.Add(_overlayMessage);
            WrapPanel overlayActions = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Center };
            overlayActions.Children.Add(_retryRead);
            overlayActions.Children.Add(_retryMacroRead);
            overlayActions.Children.Add(_returnToDraft);
            overlayActions.Children.Add(_returnToMacroPage);
            overlayPanel.Children.Add(overlayActions);
            Border overlaySurface = new Border
            {
                Background = SurfaceBrush, BorderBrush = InputBorderBrush, BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8), Child = overlayPanel,
                Effect = new System.Windows.Media.Effects.DropShadowEffect
                {
                    BlurRadius = 16, ShadowDepth = 3, Opacity = 0.14, Color = Colors.Black
                }
            };
            overlayContent.Children.Add(overlaySurface);
            Border overlayShade = new Border { Background = DriverTheme.OverlaySurface };
            _operationOverlay.Children.Add(overlayShade);
            _operationOverlay.Children.Add(overlayContent);
            Panel.SetZIndex(_operationOverlay, 1);
            _contentHost.Children.Add(_tabs);
            _contentHost.Children.Add(_operationOverlay);
            _reveal = new HubReveal(_tabs);
            _tabs.Loaded += delegate { if (_tabs.IsVisible) RevealTab(); };
            _tabs.IsVisibleChanged += delegate { if (_tabs.IsLoaded && _tabs.IsVisible) RevealTab(); };
            _operationOverlay.IsVisibleChanged += delegate
            {
                if (_operationOverlay.IsVisible) _reveal.Stop();
                else if (_tabs.IsVisible) RevealTab();
            };
            StackPanel statusContent = new StackPanel();
            statusContent.Children.Add(_busyIndicator);
            statusContent.Children.Add(_status);
            Border statusBar = new Border
            {
                Background = WindowBrush,
                BorderBrush = BorderColor,
                BorderThickness = new Thickness(0, 1, 0, 0),
                Padding = new Thickness(18, 4, 18, 4),
                Margin = new Thickness(0),
                Child = statusContent
            };
            DockPanel.SetDock(statusBar, Dock.Bottom);
            body.Children.Add(statusBar);
            body.Children.Add(_contentHost);
            Closing += delegate(object sender, System.ComponentModel.CancelEventArgs e)
            {
                if (_operation != null) { e.Cancel = true; _operation.Cancel(); }
            };
            Reset(new AtkMouseProfile());
            Loaded += async delegate
            {
                if (LoadOnOpen) await ReviewAsync(true);
                else SelectInitialTab();
            };
            int previousPage = _tabs.SelectedIndex;
            _tabs.SelectionChanged += delegate(object sender, SelectionChangedEventArgs e)
            {
                if (e.OriginalSource != _tabs) return;
                int selected = _tabs.SelectedIndex;
                if (selected < 0) { previousPage = -1; _reveal.Stop(); return; }
                if (selected == previousPage) return;
                if (!_embedded && _tabs.IsLoaded && previousPage >= 0)
                {
                    FrameworkElement content = _tabs.Template.FindName("PART_SelectedContentHost", _tabs) as FrameworkElement;
                    if (content != null) DriverTheme.EnterPage(content, selected < previousPage);
                }
                previousPage = selected;
                RevealTab();
            };
        }

        private void RevealTab()
        {
            if (!_operationOverlay.IsVisible && _tabs.SelectedIndex != 1) _reveal.Request(false);
            else _reveal.Stop();
        }

        private void LayoutCommandBar()
        {
            bool narrow = _commands.ActualWidth > 0 && _commands.ActualWidth < 420;
            for (int i = 0; i < _commands.Children.Count; i++)
            {
                Button button = (Button)_commands.Children[i];
                StackPanel row = (StackPanel)button.Content;
                button.Margin = new Thickness(0, 0, i == 3 ? 0 : 6, 0);
                button.Padding = new Thickness(narrow ? 6 : 10, 5, narrow ? 6 : 10, 5);
                button.FontSize = narrow ? 11 : 12;
                bool iconOnly = narrow && i < 3;
                row.Children[1].Visibility = iconOnly ? Visibility.Collapsed : Visibility.Visible;
                ((TextBlock)row.Children[0]).Margin = new Thickness(0, 0, iconOnly ? 0 : 6, 0);
                AutomationProperties.SetName(button, (string)button.ToolTip);
            }
        }

        private Window DialogOwner { get { return _dialogOwner ?? Owner ?? this; } }

        internal void SetDialogOwner(Window owner)
        {
            _dialogOwner = owner;
        }

        internal event Action<bool> OperationStateChanged;

        internal event Action<int> ButtonSelectionChanged;

        internal event Action<int, string> ButtonActionDisplayChanged;

        internal event Action<string> MouseAppearanceChanged;

        internal event Func<CancellationToken, System.Threading.Tasks.Task> ReadMacroSnapshotRequested;

        internal bool IsOperating { get { return _operation != null; } }

        internal void SetDeviceStatus(string connection, string battery, string charge)
        {
            _connectionStatus = connection;
            _batteryStatus = battery;
            _chargeStatus = charge;
            RefreshOtherPage();
        }

        internal void SetMouseAppearance(string appearance)
        {
            if (!String.Equals(appearance, "white", StringComparison.OrdinalIgnoreCase) &&
                !String.Equals(appearance, "black", StringComparison.OrdinalIgnoreCase))
                throw new ArgumentOutOfRangeException("appearance", "Mouse appearance must be white or black.");
            _mouseAppearance = appearance.ToLowerInvariant();
            ImageSource source = LoadMouseImage(_mouseAppearance);
            if (_performanceMouse != null) _performanceMouse.Source = source;
            if (_otherMouse != null) _otherMouse.Source = source;
            if (_buttonPreviewImage != null) _buttonPreviewImage.Source = source;
            RefreshAppearanceButtons();
        }

        internal void RefreshAppearance()
        {
            DriverTheme.RefreshScopeAppearance(this);
            Background = WindowBrush;
            for (int index = 0; index < _themeRefresh.Count; index++)
                _themeRefresh[index]();
        }

        private void ShowReadFailure(string message)
        {
            _readFailed = true;
            _operationOverlay.Visibility = Visibility.Visible;
            _overlayProgress.Visibility = Visibility.Collapsed;
            _overlayTitle.Text = "读取设备失败";
            _overlayMessage.Text = (String.IsNullOrWhiteSpace(message) ? "无法读取鼠标的完整配置。" : message) +
                "\n\n本地草稿仍保留。重新读取不会写入设备。";
            _retryRead.Visibility = Visibility.Visible;
            _retryMacroRead.Visibility = Visibility.Collapsed;
            _returnToDraft.Visibility = Visibility.Visible;
            _returnToMacroPage.Visibility = Visibility.Collapsed;
        }

        private void ShowReadProgress(string title, string message)
        {
            _operationOverlay.Visibility = Visibility.Visible;
            _overlayProgress.Visibility = Visibility.Visible;
            _overlayTitle.Text = title;
            _overlayMessage.Text = message;
            _retryRead.Visibility = Visibility.Collapsed;
            _retryMacroRead.Visibility = Visibility.Collapsed;
            _returnToDraft.Visibility = Visibility.Collapsed;
            _returnToMacroPage.Visibility = Visibility.Collapsed;
        }

        private void ShowMacroReadFailure(string message)
        {
            _macroReadFailed = true;
            _operationOverlay.Visibility = Visibility.Visible;
            _overlayProgress.Visibility = Visibility.Collapsed;
            _overlayTitle.Text = "宏快照读取失败";
            _overlayMessage.Text = (String.IsNullOrWhiteSpace(message) ? "无法读取鼠标宏槽。" : message) +
                "\n\n本地草稿未修改。重新读取只读取宏快照，不会写入设备。";
            _retryRead.Visibility = Visibility.Collapsed;
            _retryMacroRead.Visibility = Visibility.Visible;
            _returnToDraft.Visibility = Visibility.Collapsed;
            _returnToMacroPage.Visibility = Visibility.Visible;
        }

        internal bool HasSupportedLoadedDeviceState
        {
            get
            {
                return _loaded != null &&
                    _endpoint != null &&
                    String.Equals(
                        _loadedEndpointPath,
                        _endpoint.DevicePath,
                        StringComparison.OrdinalIgnoreCase) &&
                    DragonflyR1SeIdentityCodec.IsSupportedSettingsIdentity(_loaded.Identity);
            }
        }

        internal int? LoadedBoardProfileIndex
        {
            get { return HasSupportedLoadedDeviceState ? (int?)_loaded.ProfileIndex : null; }
        }

        internal void SelectBoardProfile(int index)
        {
            if (index < 0 || index > 3) throw new ArgumentOutOfRangeException("index");
            SelectPage(5);
            if (_selectBoardProfile != null) _selectBoardProfile(index);
        }

        internal int SelectedButtonSlot { get { return _selectedButtonSlot; } }

        internal string GetButtonActionDisplayLabel(int slot)
        {
            if (slot < 0 || slot >= _buttonActions.Count) throw new ArgumentOutOfRangeException("slot");
            ComboBox action = _buttonActions[slot];
            return action.SelectedIndex <= 0 ? null : action.SelectedItem as string;
        }

        internal void SelectButton(int slot)
        {
            if (slot < -1 || slot >= ButtonNames.Length) throw new ArgumentOutOfRangeException("slot");
            bool changed = _selectedButtonSlot != slot;
            _selectedButtonSlot = slot;
            SelectPage(1);
            RefreshButtonSelection();
            if (slot >= 0 && slot < _buttonActions.Count)
                _buttonActions[slot].Dispatcher.BeginInvoke(new Action(delegate { _buttonActions[slot].Focus(); }));
            if (changed && ButtonSelectionChanged != null) ButtonSelectionChanged(slot);
        }

        internal UIElement DetachEditorContent()
        {
            UIElement content = Content as UIElement;
            FrameworkElement element = content as FrameworkElement;
            if (element != null) element.Resources = Resources;
            Content = null;
            return content;
        }

        internal void SelectPage(int index)
        {
            _initialTabIndex = Math.Max(0, index);
            SelectInitialTab();
        }

        internal void SetEmbeddedMode(bool embedded)
        {
            _embedded = embedded;
            RefreshButtonSelection();
            ApplyTabsTemplate();
        }

        internal void CancelOperation()
        {
            if (_operation != null) _operation.Cancel();
        }

        internal System.Threading.Tasks.Task LoadEndpointAsync()
        {
            if (!_embedded || _endpoint == null || _embeddedInitialLoadStarted)
                return System.Threading.Tasks.Task.FromResult(0);
            _embeddedInitialLoadStarted = true;
            return ReviewAsync(true);
        }

        internal void SetEndpoint(HidEndpoint endpoint)
        {
            if (IsOperating) throw new InvalidOperationException("设备操作进行中，暂时无法切换接口。");
            string previous = _endpoint == null ? null : _endpoint.DevicePath;
            string next = endpoint == null ? null : endpoint.DevicePath;
            _endpoint = endpoint;
            if (String.Equals(previous, next, StringComparison.OrdinalIgnoreCase)) return;
            _embeddedInitialLoadStarted = false;
            _readFailed = false;
            _operationOverlay.Visibility = Visibility.Collapsed;
            _commands.IsEnabled = _tabs.IsEnabled = true;
            _loaded = null;
            _loadedEndpointPath = null;
            _connectionStatus = endpoint == null ? "未连接" : "已连接";
            _batteryStatus = null;
            _chargeStatus = null;
            if (_selectBoardProfile != null) _selectBoardProfile(0);
            if (_boardProfileState != null) _boardProfileState.Text = "当前板载档案  ·  未载入";
            _status.Text = endpoint == null
                ? "未连接  ·  本地草稿可编辑"
                : "设备已连接  ·  请载入设备配置";
            RefreshOtherPage();
        }

        internal int InitialTabIndex
        {
            get { return _initialTabIndex; }
            set { _initialTabIndex = Math.Max(0, value); }
        }

        private void InstallLocalStyles()
        {
            // Bind shared brushes so a sealed local style cannot keep a copy of the old palette.
            Style button = new Style(typeof(Button));
            button.Setters.Add(new Setter(Control.BackgroundProperty, new Binding { Source = SurfaceBrush }));
            button.Setters.Add(new Setter(Control.ForegroundProperty, new Binding { Source = TextBrush }));
            button.Setters.Add(new Setter(Control.BorderBrushProperty, new Binding { Source = BorderColor }));
            button.Setters.Add(new Setter(Control.BorderThicknessProperty, new Thickness(1)));
            button.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(11, 6, 11, 6)));
            button.Setters.Add(new Setter(FrameworkElement.MinHeightProperty, 34.0));
            button.Setters.Add(new Setter(Control.FontSizeProperty, 12.0));
            button.Setters.Add(new Setter(Control.CursorProperty, Cursors.Hand));
            button.Setters.Add(new Setter(Control.HorizontalContentAlignmentProperty, HorizontalAlignment.Center));
            button.Setters.Add(new Setter(Control.VerticalContentAlignmentProperty, VerticalAlignment.Center));
            ControlTemplate buttonTemplate = new ControlTemplate(typeof(Button));
            FrameworkElementFactory buttonBorder = new FrameworkElementFactory(typeof(Border));
            buttonBorder.Name = "ButtonBorder";
            DriverTheme.BindButtonColors(buttonBorder);
            buttonBorder.SetValue(Border.BorderThicknessProperty, new TemplateBindingExtension(Control.BorderThicknessProperty));
            buttonBorder.SetValue(Border.CornerRadiusProperty, new CornerRadius(6));
            buttonBorder.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Control.PaddingProperty));
            FrameworkElementFactory buttonContent = new FrameworkElementFactory(typeof(ContentPresenter));
            buttonContent.SetValue(ContentPresenter.HorizontalAlignmentProperty,
                new TemplateBindingExtension(Control.HorizontalContentAlignmentProperty));
            buttonContent.SetValue(ContentPresenter.VerticalAlignmentProperty,
                new TemplateBindingExtension(Control.VerticalContentAlignmentProperty));
            buttonContent.SetBinding(TextElement.ForegroundProperty, new Binding("Foreground")
            {
                RelativeSource = new RelativeSource(RelativeSourceMode.TemplatedParent)
            });
            buttonBorder.AppendChild(buttonContent);
            buttonTemplate.VisualTree = buttonBorder;
            DriverTheme.AddButtonStateTriggers(buttonTemplate, "ButtonBorder");
            button.Setters.Add(new Setter(Control.TemplateProperty, buttonTemplate));
            Resources[typeof(Button)] = button;

            Style tabs = new Style(typeof(TabControl));
            tabs.Setters.Add(new Setter(Control.BackgroundProperty, Brushes.Transparent));
            tabs.Setters.Add(new Setter(Control.BorderThicknessProperty, new Thickness(0)));
            tabs.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(0)));
            Resources[typeof(TabControl)] = tabs;

            Style tabItem = new Style(typeof(TabItem));
            tabItem.Setters.Add(new Setter(Control.ForegroundProperty, new Binding { Source = DriverTheme.Secondary }));
            tabItem.Setters.Add(new Setter(Control.FontSizeProperty, 13.0));
            tabItem.Setters.Add(new Setter(Control.FontWeightProperty, FontWeights.Medium));
            tabItem.Setters.Add(new Setter(Control.BackgroundProperty, Brushes.Transparent));
            tabItem.Setters.Add(new Setter(Control.BorderBrushProperty, Brushes.Transparent));
            tabItem.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(13, 11, 13, 10)));
            ControlTemplate tabTemplate = new ControlTemplate(typeof(TabItem));
            FrameworkElementFactory tabBorder = new FrameworkElementFactory(typeof(Border));
            tabBorder.Name = "TabBorder";
            tabBorder.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
            tabBorder.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(Control.BorderBrushProperty));
            tabBorder.SetValue(Border.BorderThicknessProperty, new TemplateBindingExtension(Control.BorderThicknessProperty));
            tabBorder.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Control.PaddingProperty));
            FrameworkElementFactory tabContent = new FrameworkElementFactory(typeof(ContentPresenter));
            tabContent.SetValue(ContentPresenter.ContentSourceProperty, "Header");
            tabContent.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            tabContent.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            tabContent.SetBinding(TextElement.ForegroundProperty, new Binding("Foreground")
            {
                RelativeSource = new RelativeSource(RelativeSourceMode.TemplatedParent)
            });
            tabBorder.AppendChild(tabContent);
            tabTemplate.VisualTree = tabBorder;
            Trigger tabHover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            tabHover.Setters.Add(new Setter(Control.ForegroundProperty, new Binding { Source = AccentBrush }));
            tabTemplate.Triggers.Add(tabHover);
            Trigger selected = new Trigger { Property = TabItem.IsSelectedProperty, Value = true };
            selected.Setters.Add(new Setter(Control.ForegroundProperty, new Binding { Source = AccentBrush }));
            selected.Setters.Add(new Setter(Control.BorderBrushProperty, new Binding { Source = AccentBrush }));
            selected.Setters.Add(new Setter(Control.BorderThicknessProperty, new Thickness(0, 0, 0, 2)));
            tabTemplate.Triggers.Add(selected);
            tabItem.Setters.Add(new Setter(Control.TemplateProperty, tabTemplate));
            Resources[typeof(TabItem)] = tabItem;

            Style comboBox = new Style(typeof(ComboBox));
            comboBox.Setters.Add(new Setter(Control.BackgroundProperty, new Binding { Source = SurfaceBrush }));
            comboBox.Setters.Add(new Setter(Control.ForegroundProperty, new Binding { Source = TextBrush }));
            comboBox.Setters.Add(new Setter(Control.BorderBrushProperty, new Binding { Source = InputBorderBrush }));
            comboBox.Setters.Add(new Setter(Control.BorderThicknessProperty, new Thickness(1)));
            comboBox.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(7, 4, 7, 4)));
            comboBox.Setters.Add(new Setter(FrameworkElement.MinHeightProperty, 32.0));
            comboBox.Setters.Add(new Setter(Control.FontSizeProperty, 12.0));
            comboBox.Setters.Add(new Setter(Control.TemplateProperty, CreateComboBoxTemplate()));
            Resources[typeof(ComboBox)] = comboBox;

            Style comboBoxItem = new Style(typeof(ComboBoxItem));
            comboBoxItem.Setters.Add(new Setter(Control.ForegroundProperty, TextBrush));
            comboBoxItem.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(10, 7, 10, 7)));
            comboBoxItem.Setters.Add(new Setter(Control.HorizontalContentAlignmentProperty, HorizontalAlignment.Stretch));
            comboBoxItem.Setters.Add(new Setter(Control.TemplateProperty, CreateComboBoxItemTemplate()));
            Resources[typeof(ComboBoxItem)] = comboBoxItem;

            Style textBox = new Style(typeof(TextBox));
            textBox.Setters.Add(new Setter(Control.BackgroundProperty, SurfaceBrush));
            textBox.Setters.Add(new Setter(Control.ForegroundProperty, TextBrush));
            textBox.Setters.Add(new Setter(Control.BorderBrushProperty, InputBorderBrush));
            textBox.Setters.Add(new Setter(Control.BorderThicknessProperty, new Thickness(1)));
            textBox.Setters.Add(new Setter(Control.FontSizeProperty, 12.0));
            textBox.Setters.Add(new Setter(Control.TemplateProperty, CreateTextBoxTemplate()));
            Resources[typeof(TextBox)] = textBox;

            Style listBox = new Style(typeof(ListBox));
            listBox.Setters.Add(new Setter(Control.BackgroundProperty, SurfaceBrush));
            listBox.Setters.Add(new Setter(Control.ForegroundProperty, TextBrush));
            listBox.Setters.Add(new Setter(Control.BorderBrushProperty, BorderColor));
            listBox.Setters.Add(new Setter(Control.BorderThicknessProperty, new Thickness(1)));
            Resources[typeof(ListBox)] = listBox;
            Resources[typeof(ListBoxItem)] = CreateListBoxItemStyle();

            Style expander = new Style(typeof(Expander));
            expander.Setters.Add(new Setter(Control.ForegroundProperty, TextBrush));
            expander.Setters.Add(new Setter(Control.BorderBrushProperty, BorderColor));
            Resources[typeof(Expander)] = expander;

            Style progressBar = new Style(typeof(ProgressBar));
            progressBar.Setters.Add(new Setter(Control.ForegroundProperty, AccentBrush));
            progressBar.Setters.Add(new Setter(Control.BackgroundProperty, SoftSurfaceBrush));
            Resources[typeof(ProgressBar)] = progressBar;
            ApplyTabsTemplate();
        }

        private void ApplyTabsTemplate()
        {
            ControlTemplate template = new ControlTemplate(typeof(TabControl));
            FrameworkElementFactory dock = new FrameworkElementFactory(typeof(DockPanel));
            dock.SetValue(Panel.BackgroundProperty, Brushes.Transparent);
            FrameworkElementFactory header = new FrameworkElementFactory(typeof(Border));
            header.SetValue(DockPanel.DockProperty, Dock.Top);
            header.SetValue(Border.BorderBrushProperty, BorderColor);
            header.SetValue(Border.BorderThicknessProperty, new Thickness(0, 0, 0, 1));
            header.SetValue(Border.PaddingProperty, new Thickness(12, 0, 12, 0));
            header.SetValue(UIElement.VisibilityProperty, _embedded ? Visibility.Collapsed : Visibility.Visible);
            FrameworkElementFactory tabPanel = new FrameworkElementFactory(typeof(TabPanel));
            tabPanel.SetValue(Panel.IsItemsHostProperty, true);
            header.AppendChild(tabPanel);
            dock.AppendChild(header);
            FrameworkElementFactory content = new FrameworkElementFactory(typeof(ContentPresenter));
            content.Name = "PART_SelectedContentHost";
            content.SetValue(ContentPresenter.ContentSourceProperty, "SelectedContent");
            dock.AppendChild(content);
            template.VisualTree = dock;
            _tabs.Template = template;
        }

        private static ControlTemplate CreateComboBoxTemplate()
        {
            ControlTemplate template = new ControlTemplate(typeof(ComboBox));
            FrameworkElementFactory grid = new FrameworkElementFactory(typeof(Grid));
            FrameworkElementFactory border = new FrameworkElementFactory(typeof(Border));
            border.Name = "FieldBorder";
            border.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
            border.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(Control.BorderBrushProperty));
            border.SetValue(Border.BorderThicknessProperty, new Thickness(1));
            border.SetValue(Border.CornerRadiusProperty, new CornerRadius(4));
            grid.AppendChild(border);
            FrameworkElementFactory toggle = new FrameworkElementFactory(typeof(ToggleButton));
            toggle.SetValue(UIElement.FocusableProperty, false);
            toggle.SetBinding(ToggleButton.IsCheckedProperty, new Binding("IsDropDownOpen")
            {
                RelativeSource = new RelativeSource(RelativeSourceMode.TemplatedParent),
                Mode = BindingMode.TwoWay
            });
            ControlTemplate toggleTemplate = new ControlTemplate(typeof(ToggleButton));
            FrameworkElementFactory hitArea = new FrameworkElementFactory(typeof(Border));
            hitArea.SetValue(Border.BackgroundProperty, Brushes.Transparent);
            toggleTemplate.VisualTree = hitArea;
            toggle.SetValue(Control.TemplateProperty, toggleTemplate);
            grid.AppendChild(toggle);
            FrameworkElementFactory selected = new FrameworkElementFactory(typeof(ContentPresenter));
            selected.SetValue(ContentPresenter.ContentProperty, new TemplateBindingExtension(ComboBox.SelectionBoxItemProperty));
            selected.SetValue(ContentPresenter.ContentTemplateProperty,
                new TemplateBindingExtension(ComboBox.SelectionBoxItemTemplateProperty));
            selected.SetValue(FrameworkElement.MarginProperty, new Thickness(10, 4, 27, 4));
            selected.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            selected.SetValue(UIElement.IsHitTestVisibleProperty, false);
            grid.AppendChild(selected);
            FrameworkElementFactory chevron = new FrameworkElementFactory(typeof(TextBlock));
            chevron.SetValue(TextBlock.TextProperty, "\uE70D");
            chevron.SetValue(TextBlock.FontFamilyProperty, new FontFamily("Segoe MDL2 Assets"));
            chevron.SetValue(TextBlock.FontSizeProperty, 9.0);
            chevron.SetBinding(TextBlock.ForegroundProperty, new Binding { Source = DriverTheme.Secondary });
            chevron.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Right);
            chevron.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            chevron.SetValue(FrameworkElement.MarginProperty, new Thickness(0, 0, 10, 0));
            chevron.SetValue(UIElement.IsHitTestVisibleProperty, false);
            DriverTheme.AddDropDownChevron(chevron, template, "DropDownArrow");
            grid.AppendChild(chevron);
            FrameworkElementFactory popup = new FrameworkElementFactory(typeof(Popup));
            popup.Name = "PART_Popup";
            popup.SetValue(Popup.PlacementProperty, PlacementMode.Bottom);
            popup.SetValue(Popup.AllowsTransparencyProperty, true);
            popup.SetBinding(Popup.IsOpenProperty, new Binding("IsDropDownOpen")
            {
                RelativeSource = new RelativeSource(RelativeSourceMode.TemplatedParent)
            });
            popup.SetBinding(Popup.PlacementTargetProperty, new Binding
            {
                RelativeSource = new RelativeSource(RelativeSourceMode.TemplatedParent)
            });
            FrameworkElementFactory popupBorder = new FrameworkElementFactory(typeof(Border));
            popupBorder.SetBinding(Border.BackgroundProperty, new Binding { Source = DriverTheme.ModalSurface });
            popupBorder.SetValue(Border.BorderBrushProperty, InputBorderBrush);
            popupBorder.SetValue(Border.BorderThicknessProperty, new Thickness(1));
            popupBorder.SetValue(Border.CornerRadiusProperty, new CornerRadius(4));
            popupBorder.SetValue(FrameworkElement.MarginProperty, new Thickness(0, 3, 0, 3));
            popupBorder.SetBinding(FrameworkElement.MinWidthProperty, new Binding("ActualWidth")
            {
                RelativeSource = new RelativeSource(RelativeSourceMode.TemplatedParent)
            });
            FrameworkElementFactory scroll = new FrameworkElementFactory(typeof(ScrollViewer));
            scroll.SetValue(FrameworkElement.MaxHeightProperty, 280.0);
            scroll.SetValue(ScrollViewer.VerticalScrollBarVisibilityProperty, ScrollBarVisibility.Auto);
            scroll.SetValue(ScrollViewer.HorizontalScrollBarVisibilityProperty, ScrollBarVisibility.Disabled);
            scroll.AppendChild(new FrameworkElementFactory(typeof(ItemsPresenter)));
            popupBorder.AppendChild(scroll);
            popup.AppendChild(popupBorder);
            grid.AppendChild(popup);
            template.VisualTree = grid;
            Trigger hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            hover.Setters.Add(new Setter(Border.BorderBrushProperty, AccentBrush, "FieldBorder"));
            template.Triggers.Add(hover);
            Trigger disabled = new Trigger { Property = UIElement.IsEnabledProperty, Value = false };
            disabled.Setters.Add(new Setter(UIElement.OpacityProperty, 0.45));
            template.Triggers.Add(disabled);
            return template;
        }

        private static ControlTemplate CreateComboBoxItemTemplate()
        {
            ControlTemplate template = new ControlTemplate(typeof(ComboBoxItem));
            FrameworkElementFactory border = new FrameworkElementFactory(typeof(Border));
            border.Name = "ItemBorder";
            border.SetValue(Border.BackgroundProperty, Brushes.Transparent);
            border.SetValue(Border.CornerRadiusProperty, new CornerRadius(3));
            border.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Control.PaddingProperty));
            FrameworkElementFactory content = new FrameworkElementFactory(typeof(ContentPresenter));
            content.SetValue(ContentPresenter.ContentSourceProperty, "Content");
            content.SetValue(ContentPresenter.HorizontalAlignmentProperty,
                new TemplateBindingExtension(Control.HorizontalContentAlignmentProperty));
            content.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            border.AppendChild(content);
            template.VisualTree = border;
            Trigger hover = new Trigger { Property = ComboBoxItem.IsHighlightedProperty, Value = true };
            hover.Setters.Add(new Setter(Border.BackgroundProperty, SoftSurfaceBrush, "ItemBorder"));
            hover.Setters.Add(new Setter(Control.ForegroundProperty, AccentBrush));
            template.Triggers.Add(hover);
            Trigger selected = new Trigger { Property = ComboBoxItem.IsSelectedProperty, Value = true };
            selected.Setters.Add(new Setter(Border.BackgroundProperty, AccentSoftBrush, "ItemBorder"));
            selected.Setters.Add(new Setter(Control.ForegroundProperty, AccentBrush));
            template.Triggers.Add(selected);
            Trigger disabled = new Trigger { Property = UIElement.IsEnabledProperty, Value = false };
            disabled.Setters.Add(new Setter(UIElement.OpacityProperty, 0.5));
            template.Triggers.Add(disabled);
            return template;
        }

        private static ControlTemplate CreateTextBoxTemplate()
        {
            ControlTemplate template = new ControlTemplate(typeof(TextBox));
            FrameworkElementFactory border = new FrameworkElementFactory(typeof(Border));
            border.Name = "FieldBorder";
            border.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
            border.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(Control.BorderBrushProperty));
            border.SetValue(Border.BorderThicknessProperty, new TemplateBindingExtension(Control.BorderThicknessProperty));
            border.SetValue(Border.CornerRadiusProperty, new CornerRadius(4));
            FrameworkElementFactory content = new FrameworkElementFactory(typeof(ScrollViewer));
            content.Name = "PART_ContentHost";
            content.SetValue(FrameworkElement.MarginProperty, new TemplateBindingExtension(Control.PaddingProperty));
            border.AppendChild(content);
            template.VisualTree = border;
            Trigger focus = new Trigger { Property = UIElement.IsKeyboardFocusWithinProperty, Value = true };
            focus.Setters.Add(new Setter(Border.BorderBrushProperty, AccentBrush, "FieldBorder"));
            template.Triggers.Add(focus);
            Trigger disabled = new Trigger { Property = UIElement.IsEnabledProperty, Value = false };
            disabled.Setters.Add(new Setter(UIElement.OpacityProperty, 0.5, "FieldBorder"));
            template.Triggers.Add(disabled);
            return template;
        }

        private static Style CreateListBoxItemStyle()
        {
            Style style = new Style(typeof(ListBoxItem));
            style.Setters.Add(new Setter(Control.ForegroundProperty, TextBrush));
            style.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(16, 8, 16, 8)));
            style.Setters.Add(new Setter(Control.HorizontalContentAlignmentProperty, HorizontalAlignment.Stretch));
            style.Setters.Add(new Setter(FrameworkElement.MarginProperty, new Thickness(0, 20, 0, 0)));
            ControlTemplate template = new ControlTemplate(typeof(ListBoxItem));
            FrameworkElementFactory border = new FrameworkElementFactory(typeof(Border));
            border.Name = "ItemBorder";
            border.SetValue(Border.BackgroundProperty, Brushes.Transparent);
            border.SetValue(Border.BorderBrushProperty, Brushes.Transparent);
            border.SetValue(Border.BorderThicknessProperty, new Thickness(1));
            border.SetValue(Border.CornerRadiusProperty, new CornerRadius(6));
            border.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Control.PaddingProperty));
            FrameworkElementFactory content = new FrameworkElementFactory(typeof(ContentPresenter));
            content.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Stretch);
            border.AppendChild(content);
            template.VisualTree = border;
            Trigger hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            hover.Setters.Add(new Setter(Border.BackgroundProperty, SoftSurfaceBrush, "ItemBorder"));
            template.Triggers.Add(hover);
            Trigger selected = new Trigger { Property = ListBoxItem.IsSelectedProperty, Value = true };
            selected.Setters.Add(new Setter(Border.BackgroundProperty, AccentSoftBrush, "ItemBorder"));
            selected.Setters.Add(new Setter(Control.ForegroundProperty, AccentBrush));
            template.Triggers.Add(selected);
            style.Setters.Add(new Setter(Control.TemplateProperty, template));
            return style;
        }

        private void SelectInitialTab()
        {
            if (_tabs.Items.Count == 0) return;
            _tabs.SelectedIndex = Math.Min(_initialTabIndex, _tabs.Items.Count - 1);
        }

        private void Capture()
        {
            foreach (Action read in _update) read();
            _profile.Validate();
        }

        internal bool LoadOnOpen { get; set; }

        private async System.Threading.Tasks.Task ReviewAsync(bool load, int switchTo = -1)
        {
            if (_operation != null) return;
            try
            {
                if (!load) Capture();
                if (_endpoint == null) throw new InvalidOperationException("请连接唯一的鼠标控制接口并刷新设备。");
                _readFailed = false;
                _operation = new CancellationTokenSource();
                if (OperationStateChanged != null) OperationStateChanged(true);
                _commands.IsEnabled = _tabs.IsEnabled = false;
                _cancel.Visibility = Visibility.Visible;
                _busyIndicator.Visibility = Visibility.Visible;
                if (load)
                    ShowReadProgress("正在读取鼠标配置", "正在确认设备身份、读取完整配置并复核一致性。");
                else
                    _operationOverlay.Visibility = Visibility.Collapsed;
                _status.Text = load ? "正在读取并核对设备身份、当前配置与七个宏槽" : "正在核对设备基线与本地更改";
                TimeSpan timeout = TimeSpan.FromMinutes(2);
                DragonflyR1SeRawBackup raw = await _service.ReadCompleteAsync(_endpoint, timeout, _operation.Token);
                if (switchTo >= 0 && switchTo != raw.ProfileIndex)
                {
                    if (MessageBox.Show(DialogOwner, "备份当前板载档案后切换并重新载入？未保存的本地编辑将丢失。", Title,
                        MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
                    ShowReadProgress("正在切换板载档案", "确认后先备份当前档案，再读取新档案。");
                    await _service.SwitchProfileAsync(_endpoint, raw, (byte)switchTo, timeout, _operation.Token);
                    _status.Text = "已切换，正在载入新档案";
                    ShowReadProgress("正在读取新档案", "正在核对切换后的完整配置。");
                    raw = await _service.ReadCompleteAsync(_endpoint, timeout, _operation.Token);
                }
                if (load)
                {
                    Reset(AtkMouseProfile.FromBackup(raw));
                    _loaded = raw;
                    _loadedEndpointPath = _endpoint.DevicePath;
                    if (_selectBoardProfile != null) _selectBoardProfile(raw.ProfileIndex);
                    SelectInitialTab();
                    RefreshLocalProfileRow();
                    RefreshOtherPage();
                    if (_boardProfileState != null)
                        _boardProfileState.Text = "当前板载档案  ·  档案 " + (raw.ProfileIndex + 1);
                    _status.Text = "已载入板载档案 " + (raw.ProfileIndex + 1) + "，无法识别的字段保留原值";
                    _readFailed = false;
                    return;
                }
                if (_loaded != null && !_loaded.SameDeviceState(raw))
                    throw new InvalidOperationException("载入后鼠标配置已改变，请先保存草稿并重新载入。");
                DragonflyR1SeConfigurationDraft draft = _profile.CreateDraft(raw);
                int count = draft.ChangedBlockCount;
                _status.Text = "档案 " + raw.ProfileIndex + "  ·  " + count + " 个数据块有变化";
                if (count == 0) return;
                if (!DragonflyR1SeConfigurationService.CanUseWiredTransaction(_endpoint))
                {
                    _status.Text += "  ·  此连接仅支持读取，应用需要已确认 Report 08 的有线接口";
                    return;
                }
                if (MessageBox.Show(DialogOwner, _status.Text + "\n有线写入的实际效果尚待验收。备份后应用并逐块回读？",
                    Title, MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
                _status.Text = "正在备份、应用并核对完整档案";
                DragonflyR1SeConfigurationResult result = await _service.ApplyAsync(_endpoint, draft, timeout, _operation.Token);
                Reset(AtkMouseProfile.FromBackup(result.Configuration));
                _loaded = result.Configuration;
                _loadedEndpointPath = _endpoint.DevicePath;
                if (_selectBoardProfile != null) _selectBoardProfile(result.Configuration.ProfileIndex);
                RefreshLocalProfileRow();
                RefreshOtherPage();
                if (_boardProfileState != null)
                    _boardProfileState.Text = "当前板载档案  ·  档案 " + (result.Configuration.ProfileIndex + 1);
                _status.Text = "回读一致  ·  备份  " + result.BackupPath;
            }
            catch (OperationCanceledException)
            {
                _status.Text = "操作已取消；未自动重试";
                if (load) _operationOverlay.Visibility = Visibility.Collapsed;
            }
            catch (Exception error)
            {
                _status.Text = error.Message;
                if (load) ShowReadFailure(error.Message);
            }
            finally
            {
                bool operated = _operation != null;
                if (_operation != null) _operation.Dispose();
                _operation = null;
                _busyIndicator.Visibility = Visibility.Collapsed;
                _commands.IsEnabled = _tabs.IsEnabled = !_readFailed;
                _cancel.Visibility = Visibility.Collapsed;
                if (_readFailed)
                {
                    _overlayProgress.Visibility = Visibility.Collapsed;
                    _retryRead.Visibility = Visibility.Visible;
                    _returnToDraft.Visibility = Visibility.Visible;
                }
                else
                {
                    _overlayProgress.Visibility = Visibility.Collapsed;
                    _operationOverlay.Visibility = Visibility.Collapsed;
                }
                if (operated && OperationStateChanged != null) OperationStateChanged(false);
            }
        }

        private void Reset(AtkMouseProfile profile)
        {
            _reveal.Stop();
            _themeRefresh.Clear();
            _update.Clear();
            _loaded = null;
            _loadedEndpointPath = null;
            _localProfilePath = null;
            _backupProfilePath = null;
            _tabs.Items.Clear();
            _buttonSelectors.Clear();
            _buttonHotspots.Clear();
            _buttonEditors.Clear();
            _buttonActions.Clear();
            _buttonWorkspace = null;
            _buttonPreviewColumn = null;
            _buttonEditorColumn = null;
            _buttonEditorScroll = null;
            _buttonPreviewHost = null;
            _buttonPreviewImage = null;
            _dpiSliders.Clear();
            _dpiPreserveOriginals.Clear();
            _dpiCards.Clear();
            _macroEmptyStates.Clear();
            _appearanceButtons.Clear();
            _performanceMouse = null;
            _otherMouse = null;
            foreach (List<Border> swatches in _stageSwatches) swatches.Clear();
            _previewColors = (int?[])profile.Colors.Clone();
            _profile = profile;
            _status.Text = "本地草稿  ·  未更改项目保持原值";
            BuildDpiPage(profile);
            BuildButtonPage();
            if (ButtonActionDisplayChanged != null)
                for (int slot = 0; slot < _buttonActions.Count; slot++)
                    ButtonActionDisplayChanged(slot, GetButtonActionDisplayLabel(slot));
            BuildMacroPage();
            BuildPerformancePage(profile);
            BuildParametersPage(profile);
            BuildBoardProfilesPage();
            BuildOtherPage();
            SelectInitialTab();
        }

        private void BuildDpiPage(AtkMouseProfile profile)
        {
            StackPanel dpi = Page("DPI 设置");
            dpi.Margin = new Thickness(24);
            ScrollViewer viewport = (ScrollViewer)((TabItem)_tabs.Items[_tabs.Items.Count - 1]).Content;
            viewport.Background = SurfaceBrush;
            RectangleGeometry viewportClip = new RectangleGeometry { RadiusX = 6, RadiusY = 6 };
            viewport.Clip = viewportClip;
            viewport.SizeChanged += delegate { viewportClip.Rect = new Rect(viewport.RenderSize); };
            AutomationProperties.SetAutomationId(viewport, "AtkDpiViewport");
            AutomationProperties.SetAutomationId(dpi, "AtkDpiContent");
            DockPanel pageHeading = new DockPanel { Margin = new Thickness(0, 0, 0, 24) };
            _dpiAddButton = DriverTheme.IconButton("\uE710", "添加 DPI");
            StackPanel addDpiContent = new StackPanel { Orientation = Orientation.Horizontal };
            addDpiContent.Children.Add(new TextBlock
            {
                Text = "\uE710", FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 14,
                VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0)
            });
            addDpiContent.Children.Add(new TextBlock
            {
                Text = "添加 DPI", FontSize = 12, VerticalAlignment = VerticalAlignment.Center
            });
            _dpiAddButton.Content = addDpiContent;
            _dpiAddButton.Width = Double.NaN;
            _dpiAddButton.MinWidth = 100;
            _dpiAddButton.Padding = new Thickness(12, 0, 12, 0);
            _dpiAddButton.Height = _dpiAddButton.MinHeight = 32;
            DockPanel.SetDock(_dpiAddButton, Dock.Right);
            pageHeading.Children.Add(_dpiAddButton);
            pageHeading.Children.Add(new TextBlock
            {
                Text = "DPI 设置", FontSize = 16, FontWeight = FontWeights.Bold,
                Foreground = TextBrush, VerticalAlignment = VerticalAlignment.Center
            });
            dpi.Children.Add(pageHeading);
            HubReveal.Mark(pageHeading);
            TextBlock unloaded = new TextBlock
            {
                Text = "未载入 DPI 档位", Foreground = MutedBrush, FontSize = 12,
                HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 64, 0, 64)
            };
            dpi.Children.Add(unloaded);
            HubReveal.Mark(unloaded);
            Grid stagesContainer = new Grid { MaxWidth = 1920 };
            WrapPanel stagesPanel = new WrapPanel { Margin = new Thickness(0, 0, -8, -8) };
            stagesContainer.Children.Add(stagesPanel);
            AutomationProperties.SetAutomationId(stagesContainer, "AtkDpiStagesContainer");
            AutomationProperties.SetAutomationId(stagesPanel, "AtkDpiStages");
            Border[] cards = new Border[8];
            SolidColorBrush[] cardFills = new SolidColorBrush[8];
            SolidColorBrush[] cardBorders = new SolidColorBrush[8];
            SolidColorBrush[] tracks = new SolidColorBrush[8];
            TextBlock[] currentMarks = new TextBlock[8];
            FrameworkElement[] cardActions = new FrameworkElement[8];
            DpiAxisControl[] xAxes = new DpiAxisControl[8], yAxes = new DpiAxisControl[8];
            DpiColorControl[] colors = new DpiColorControl[8];
            ToggleButton[] xySwitches = new ToggleButton[8];
            Grid[] axisLayouts = new Grid[8];
            int visibleCount = profile.Count.GetValueOrDefault();
            int? currentStage = profile.Current;
            Action refresh = null;
            Action<int> refreshAxes = delegate(int index)
            {
                bool separate = xySwitches[index].IsChecked == true;
                xAxes[index].Label.Text = separate ? "X" : "X/Y";
                yAxes[index].Root.Visibility = separate ? Visibility.Visible : Visibility.Collapsed;
                axisLayouts[index].ColumnDefinitions[1].Width = new GridLength(separate ? 24 : 0);
                axisLayouts[index].ColumnDefinitions[2].Width = new GridLength(separate ? 1 : 0, GridUnitType.Star);
            };
            refresh = delegate
            {
                unloaded.Visibility = visibleCount == 0 ? Visibility.Visible : Visibility.Collapsed;
                _dpiAddButton.IsEnabled = visibleCount < 8;
                double availableWidth = stagesContainer.ActualWidth;
                for (int i = 0; i < cards.Length; i++)
                {
                    bool isCurrent = currentStage == i + 1;
                    currentMarks[i].Visibility = isCurrent ? Visibility.Visible : Visibility.Collapsed;
                    AutomationProperties.SetItemStatus(cards[i], isCurrent ? "selected" : "normal");
                    Color trackColor = DpiTrackColor(_previewColors[i]);
                    DriverTheme.TransitionColor(tracks[i], trackColor, 160, cards[i].IsLoaded && cards[i].IsVisible);
                    cards[i].Visibility = i < visibleCount ? Visibility.Visible : Visibility.Collapsed;
                    if (availableWidth > 0)
                        cards[i].Width = visibleCount == 1 ? availableWidth : availableWidth * 0.495;
                    bool showActions = isCurrent || cards[i].IsMouseOver || cards[i].IsKeyboardFocusWithin;
                    cardActions[i].IsHitTestVisible = showActions;
                    Color fill = ((SolidColorBrush)DriverTheme.ModalSurface).Color;
                    if (isCurrent || showActions)
                    {
                        double tint = isCurrent ? .10 : .045;
                        fill = Color.FromRgb((byte)(fill.R + (trackColor.R - fill.R) * tint),
                            (byte)(fill.G + (trackColor.G - fill.G) * tint),
                            (byte)(fill.B + (trackColor.B - fill.B) * tint));
                    }
                    DriverTheme.TransitionDpiCard(cards[i],
                        ((SolidColorBrush)(isCurrent ? DriverTheme.Primary85 : DriverTheme.Line)).Color, fill,
                        cardActions[i], showActions);
                }
            };
            int[] choices = DragonflyR1SeMouseDpiCodec.SupportedDpiValues().ToArray();
            for (int i = 0; i < 8; i++)
            {
                int stage = i;
                StackPanel editor = new StackPanel();
                cardFills[stage] = new SolidColorBrush();
                cardBorders[stage] = new SolidColorBrush();
                tracks[stage] = new SolidColorBrush();
                Border card = new Border
                {
                    Child = editor, BorderThickness = new Thickness(2), CornerRadius = new CornerRadius(8),
                    Padding = new Thickness(24, 16, 24, 16), Margin = new Thickness(0, 0, 8, 8),
                    Background = cardFills[stage], BorderBrush = cardBorders[stage], Cursor = Cursors.Hand
                };
                AutomationProperties.SetAutomationId(card, "AtkDpiCard" + (stage + 1));
                card.MouseLeftButtonDown += delegate { currentStage = stage + 1; refresh(); };
                card.MouseEnter += delegate { refresh(); };
                card.MouseLeave += delegate { refresh(); };
                card.IsKeyboardFocusWithinChanged += delegate { refresh(); };
                DriverTheme.OwnMotionTarget(card, cardFills[stage]);
                DriverTheme.OwnMotionTarget(card, cardBorders[stage]);
                DriverTheme.OwnMotionTarget(card, tracks[stage]);
                cards[stage] = card;
                _dpiCards.Add(card);
                stagesPanel.Children.Add(card);
                DockPanel heading = new DockPanel { Margin = new Thickness(0, 0, 0, 12) };
                StackPanel actions = new StackPanel
                {
                    Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center
                };
                actions.Children.Add(new TextBlock
                {
                    Text = "XY", FontSize = 12, Foreground = DriverTheme.Secondary, VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(0, 0, 6, 0)
                });
                xySwitches[stage] = BinarySwitch(profile.X[stage] != profile.Y[stage], "独立设置 X / Y DPI");
                xySwitches[stage].Margin = new Thickness(0, 0, 8, 0);
                actions.Children.Add(xySwitches[stage]);
                Button remove = DriverTheme.IconButton("\uE74D", "删除 DPI " + (stage + 1));
                remove.Width = remove.MinWidth = 28;
                remove.Height = remove.MinHeight = 28;
                remove.Click += delegate
                {
                    if (visibleCount <= 1 || currentStage == stage + 1)
                    {
                        _status.Text = visibleCount <= 1 ? "至少保留一个 DPI 档位" : "当前 DPI 档位不能删除";
                        return;
                    }
                    for (int move = stage; move < visibleCount - 1; move++)
                    {
                        xAxes[move].SetValue(xAxes[move + 1].Read());
                        yAxes[move].SetValue(yAxes[move + 1].Read());
                        colors[move].SetValue(colors[move + 1].Read());
                        xySwitches[move].IsChecked = xAxes[move].Read() != yAxes[move].Read();
                        refreshAxes(move);
                    }
                    xAxes[visibleCount - 1].SetValue(null);
                    yAxes[visibleCount - 1].SetValue(null);
                    colors[visibleCount - 1].SetValue(null);
                    visibleCount--;
                    if (currentStage > stage + 1) currentStage--;
                    refresh();
                };
                actions.Children.Add(remove);
                AutomationProperties.SetAutomationId(actions, "AtkDpiCardActions" + (stage + 1));
                cardActions[stage] = actions;
                DockPanel.SetDock(actions, Dock.Right);
                heading.Children.Add(actions);
                StackPanel title = new StackPanel { Orientation = Orientation.Horizontal };
                colors[stage] = CreateDpiColorControl(stage, value => profile.Colors[stage] = value, refresh);
                title.Children.Add(colors[stage].Button);
                Button activate = new Button
                {
                    Content = "DPI " + (stage + 1), FontSize = 14, FontWeight = FontWeights.SemiBold,
                    Background = Brushes.Transparent, BorderThickness = new Thickness(0),
                    MinHeight = 28, Padding = new Thickness(4, 0, 4, 0),
                    ToolTip = "将 DPI " + (stage + 1) + " 设为当前档位"
                };
                activate.Click += delegate { currentStage = stage + 1; refresh(); };
                title.Children.Add(activate);
                currentMarks[stage] = new TextBlock
                {
                    Text = "\uE73E", FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 14,
                    Foreground = DriverTheme.Headline, VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(4, 0, 0, 0), ToolTip = "当前档位"
                };
                title.Children.Add(currentMarks[stage]);
                Border titleCapsule = new Border
                {
                    Padding = new Thickness(0, 4, 0, 4), HorizontalAlignment = HorizontalAlignment.Left,
                    Child = title
                };
                AutomationProperties.SetAutomationId(titleCapsule, "AtkDpiCardHeading" + (stage + 1));
                heading.Children.Add(titleCapsule);
                HubReveal.Mark(heading);
                editor.Children.Add(heading);
                Grid axes = new Grid();
                axes.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                axes.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(24) });
                axes.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                xAxes[stage] = DpiAxisEditor("X", choices, profile.X[stage], tracks[stage], value => profile.X[stage] = value,
                    delegate(int? value)
                    {
                        if (xySwitches[stage].IsChecked != true && yAxes[stage] != null)
                            yAxes[stage].SetValue(value);
                    });
                yAxes[stage] = DpiAxisEditor("Y", choices, profile.Y[stage], tracks[stage], value => profile.Y[stage] = value,
                    delegate { });
                Grid.SetColumn(yAxes[stage].Root, 2);
                axes.Children.Add(xAxes[stage].Root);
                axes.Children.Add(yAxes[stage].Root);
                axisLayouts[stage] = axes;
                HubReveal.Mark(axes);
                editor.Children.Add(axes);
                xySwitches[stage].Checked += delegate { refreshAxes(stage); };
                xySwitches[stage].Unchecked += delegate
                {
                    yAxes[stage].SetValue(xAxes[stage].Read());
                    refreshAxes(stage);
                };
                refreshAxes(stage);
            }
            _dpiAddButton.Click += delegate
            {
                if (visibleCount >= 8) return;
                visibleCount++;
                if (!currentStage.HasValue) currentStage = 1;
                refresh();
            };
            stagesContainer.SizeChanged += delegate { refresh(); };
            dpi.Children.Add(stagesContainer);
            _update.Add(delegate
            {
                profile.Count = visibleCount == 0 ? (int?)null : visibleCount;
                profile.Current = currentStage;
            });
            _themeRefresh.Add(delegate
            {
                foreach (ToggleButton toggle in xySwitches) DriverTheme.RefreshScopeAppearance(toggle);
                refresh();
            });
            refresh();
        }

        private static Color DpiTrackColor(int? rgb)
        {
            if (!rgb.HasValue) return ((SolidColorBrush)DriverTheme.Secondary).Color;
            Color color = Color.FromRgb((byte)(rgb.Value >> 16), (byte)(rgb.Value >> 8), (byte)rgb.Value);
            // Keep the swatch exact; only lift dark tracks or shade pale ones for contrast.
            double luma = .2126 * color.R + .7152 * color.G + .0722 * color.B;
            if (DriverTheme.IsDarkAppearance ? luma >= 105 : luma <= 181) return color;
            double scale = DriverTheme.IsDarkAppearance ? 150 / (255 - luma) : 181 / luma;
            double baseValue = DriverTheme.IsDarkAppearance ? 255 : 0;
            return Color.FromRgb((byte)(baseValue + (color.R - baseValue) * scale),
                (byte)(baseValue + (color.G - baseValue) * scale), (byte)(baseValue + (color.B - baseValue) * scale));
        }

        private DpiAxisControl DpiAxisEditor(string title, int[] choices, int? value, Brush track, Action<int?> save, Action<int?> changed)
        {
            StackPanel section = new StackPanel();
            DockPanel heading = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
            TextBox field = new TextBox
            {
                Text = value.HasValue ? value.Value.ToString() : "", Width = 82, Height = 32,
                Background = DriverTheme.Fill, Foreground = DriverTheme.Headline,
                Padding = new Thickness(6, 3, 6, 3), FontSize = 15, FontWeight = FontWeights.SemiBold,
                VerticalContentAlignment = VerticalAlignment.Center, ToolTip = "精确 DPI 数值，留空保持原值",
                HorizontalContentAlignment = HorizontalAlignment.Center
            };
            DockPanel.SetDock(field, Dock.Right);
            heading.Children.Add(field);
            TextBlock axisLabel = new TextBlock
            {
                Text = title, FontSize = 13, FontWeight = FontWeights.SemiBold,
                Foreground = DriverTheme.Secondary, VerticalAlignment = VerticalAlignment.Center
            };
            heading.Children.Add(axisLabel);
            section.Children.Add(heading);
            CheckBox preserve = new CheckBox
            {
                Content = "保持原值",
                IsChecked = !value.HasValue,
                FontSize = 11,
                ToolTip = "保留设备中的原始值，不向该轴写入新 DPI",
                Margin = new Thickness(0, 6, 0, 0), MinHeight = 22
            };
            Slider slider = new Slider
            {
                Minimum = 0, Maximum = choices.Length - 1, TickFrequency = 1, IsSnapToTickEnabled = true,
                Value = value.HasValue ? Array.IndexOf(choices, value.Value) : 0,
                Visibility = Visibility.Visible,
                IsEnabled = value.HasValue,
                VerticalAlignment = VerticalAlignment.Center,
                Foreground = track, Background = BorderColor, BorderBrush = DriverTheme.ModalSurface,
                Template = DriverTheme.LevelSliderTemplate,
                SmallChange = 1, LargeChange = 1, IsMoveToPointEnabled = true
            };
            _dpiSliders.Add(slider);
            _dpiPreserveOriginals.Add(preserve);
            section.Children.Add(slider);
            Grid ends = new Grid { Margin = new Thickness(0, 2, 0, 0) };
            ends.Children.Add(new TextBlock { Text = choices[0].ToString(), FontSize = 11, Foreground = DriverTheme.Secondary });
            ends.Children.Add(new TextBlock
            {
                Text = choices[choices.Length - 1].ToString(), FontSize = 11, Foreground = DriverTheme.Secondary,
                HorizontalAlignment = HorizontalAlignment.Right
            });
            section.Children.Add(ends);
            section.Children.Add(preserve);
            Func<int?> parse = delegate
            {
                int dpi;
                return Int32.TryParse(field.Text, out dpi) && Array.IndexOf(choices, dpi) >= 0 ? (int?)dpi : null;
            };
            bool updating = false;
            Action feedback = delegate
            {
                bool highlight = slider.IsEnabled && (slider.IsKeyboardFocusWithin || slider.IsMouseOver || slider.IsMouseCaptureWithin);
                field.BorderBrush = field.Text.Length > 0 && !parse().HasValue ? DriverTheme.Danger :
                    highlight ? track : InputBorderBrush;
                slider.Opacity = slider.IsEnabled ? 1 : .4;
                slider.ToolTip = slider.IsEnabled ? field.Text + " DPI" : null;
                AutomationProperties.SetName(slider, axisLabel.Text + " DPI " + field.Text);
            };
            slider.IsKeyboardFocusWithinChanged += delegate { feedback(); };
            slider.IsMouseCaptureWithinChanged += delegate { feedback(); };
            slider.MouseEnter += delegate { feedback(); };
            slider.MouseLeave += delegate { feedback(); };
            feedback();
            field.TextChanged += delegate
            {
                if (updating) return;
                int? dpi = parse();
                updating = true;
                preserve.IsChecked = field.Text.Length == 0;
                if (dpi.HasValue) slider.Value = Array.IndexOf(choices, dpi.Value);
                slider.IsEnabled = dpi.HasValue;
                feedback();
                updating = false;
                changed(dpi);
            };
            preserve.Checked += delegate
            {
                if (!updating) field.Text = "";
            };
            preserve.Unchecked += delegate
            {
                if (!updating && field.Text.Length == 0)
                    field.Text = choices[(int)slider.Value].ToString();
            };
            slider.ValueChanged += delegate
            {
                if (updating) return;
                field.Text = choices[(int)slider.Value].ToString();
            };
            _update.Add(delegate
            {
                int? dpi = parse();
                if (field.Text.Length > 0 && !dpi.HasValue)
                    throw new InvalidDataException(title + " 必须是本型号支持的精确值；可拖动滑块选择。");
                save(dpi);
            });
            return new DpiAxisControl
            {
                Root = section, Label = axisLabel, Field = field, Read = parse,
                SetValue = delegate(int? dpi) { field.Text = dpi.HasValue ? dpi.Value.ToString() : ""; }
            };
        }

        private DpiColorControl CreateDpiColorControl(int stage, Action<int?> save, Action refresh)
        {
            Button swatchButton = DriverTheme.IconButton("", "选择 DPI " + (stage + 1) + " 指示颜色");
            swatchButton.Width = swatchButton.MinWidth = 28;
            swatchButton.Height = swatchButton.MinHeight = 28;
            Border swatch = StageSwatch(stage, 20, 20);
            swatch.CornerRadius = new CornerRadius(10);
            swatch.BorderBrush = DriverTheme.StrongLine;
            swatchButton.Content = swatch;
            AutomationProperties.SetAutomationId(swatchButton, "AtkDpiColor" + (stage + 1));
            AutomationProperties.SetAutomationId(swatch, "AtkDpiColorSwatch" + (stage + 1));
            Popup popup = new Popup
            {
                PlacementTarget = swatchButton, Placement = PlacementMode.Bottom,
                StaysOpen = false, AllowsTransparency = true, VerticalOffset = 4
            };
            Func<int?> read = delegate { return _previewColors[stage]; };
            Action<int?> set = delegate(int? selected)
            {
                _previewColors[stage] = selected;
                PaintStageSwatches(stage);
                swatchButton.ToolTip = swatch.ToolTip;
            };
            swatchButton.ToolTip = swatch.ToolTip;
            Action close = delegate
            {
                popup.IsOpen = false;
                if (swatchButton.IsVisible) swatchButton.Focus();
            };
            popup.Opened += delegate
            {
                DpiColorPicker picker = (DpiColorPicker)popup.Child;
                DriverTheme.EnterMenu(picker);
                picker.FocusPlane();
            };
            popup.Closed += delegate { popup.Child = null; };
            swatchButton.Unloaded += delegate { popup.IsOpen = false; };
            swatchButton.IsVisibleChanged += delegate { if (!swatchButton.IsVisible) popup.IsOpen = false; };
            swatchButton.Click += delegate
            {
                if (popup.IsOpen) { close(); return; }
                popup.Child = new DpiColorPicker(read(), selected => { set(selected); refresh(); close(); }, close);
                popup.IsOpen = true;
            };
            _update.Add(delegate { save(read()); });
            return new DpiColorControl { Button = swatchButton, Read = read, SetValue = set };
        }

        private static ToggleButton BinarySwitch(bool value, string tooltip)
        {
            return DriverTheme.BinarySwitch(value, tooltip);
        }

        private void BuildButtonPage()
        {
            StackPanel page = Page("按键设置");
            Section(page, "按键分配");
            ScrollViewer viewport = (ScrollViewer)((TabItem)_tabs.Items[_tabs.Items.Count - 1]).Content;
            viewport.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            viewport.HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
            _buttonWorkspace = new Grid
            {
                ClipToBounds = true,
                Margin = new Thickness(0, 0, 0, 12)
            };
            AutomationProperties.SetAutomationId(_buttonWorkspace, "AtkButtonWorkspace");
            _buttonPreviewColumn = new ColumnDefinition
            {
                Width = new GridLength(100, GridUnitType.Star)
            };
            ColumnDefinition separator = new ColumnDefinition { Width = new GridLength(0) };
            _buttonEditorColumn = new ColumnDefinition
            {
                Width = new GridLength(0, GridUnitType.Star)
            };
            _buttonWorkspace.ColumnDefinitions.Add(_buttonPreviewColumn);
            _buttonWorkspace.ColumnDefinitions.Add(separator);
            _buttonWorkspace.ColumnDefinitions.Add(_buttonEditorColumn);

            _buttonPreviewHost = new Viewbox
            {
                Stretch = Stretch.Uniform,
                StretchDirection = StretchDirection.DownOnly,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                MaxWidth = 800,
                MaxHeight = 600
            };
            AutomationProperties.SetAutomationId(_buttonPreviewHost, "AtkButtonPreview");
            Canvas stage = new Canvas
            {
                Width = 800,
                Height = 600,
                ClipToBounds = false
            };
            _buttonPreviewImage = new Image
            {
                Width = 390,
                Height = 600,
                Stretch = Stretch.Fill,
                Source = LoadMouseImage(_mouseAppearance),
                SnapsToDevicePixels = true,
                Effect = new System.Windows.Media.Effects.DropShadowEffect
                {
                    BlurRadius = 16,
                    ShadowDepth = 5,
                    Opacity = 0.10,
                    Color = Colors.Black
                }
            };
            Canvas.SetLeft(_buttonPreviewImage, 205);
            Canvas.SetTop(_buttonPreviewImage, 0);
            stage.Children.Add(_buttonPreviewImage);
            for (int i = 0; i < ButtonNames.Length; i++)
            {
                int slot = i;
                _buttonHotspots.Add(new MouseCallout(stage, slot,
                    delegate { SelectButton(_selectedButtonSlot == slot ? -1 : slot); }));
            }
            _buttonPreviewHost.Child = stage;
            Grid.SetColumn(_buttonPreviewHost, 0);
            _buttonWorkspace.Children.Add(_buttonPreviewHost);

            Grid editors = new Grid();
            _buttonEditorScroll = new ScrollViewer
            {
                Content = editors,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Visibility = Visibility.Collapsed
            };
            AutomationProperties.SetAutomationId(_buttonEditorScroll, "AtkButtonEditor");
            Grid.SetColumn(_buttonEditorScroll, 2);
            _buttonWorkspace.Children.Add(_buttonEditorScroll);

            WrapPanel slots = new WrapPanel { Margin = new Thickness(0, 0, 0, 12) };
            _buttonSelectorHost = slots;
            slots.Visibility = Visibility.Collapsed;
            for (int i = 0; i < ButtonNames.Length; i++)
            {
                int slot = i;
                Button select = new Button
                {
                    Content = ButtonNames[slot], MinWidth = 82, Height = 38, FontSize = 12,
                    Margin = new Thickness(0, 0, 6, 0), Padding = new Thickness(8, 4, 8, 4),
                    ToolTip = ButtonNames[slot]
                };
                select.Click += delegate { SelectButton(_selectedButtonSlot == slot ? -1 : slot); };
                _buttonSelectors.Add(select);
                slots.Children.Add(select);
                FrameworkElement editor = (FrameworkElement)ButtonEditor(slot);
                _buttonEditors.Add(editor);
                editors.Children.Add(editor);
            }
            page.Children.Add(slots);
            page.Children.Add(_buttonWorkspace);
            RefreshButtonSelection();
            _themeRefresh.Add(RefreshButtonHotspots);
        }

        private void RefreshButtonSelection()
        {
            bool hasSelection = _selectedButtonSlot >= 0 &&
                _selectedButtonSlot < _buttonEditors.Count;
            if (_buttonSelectorHost != null)
                _buttonSelectorHost.Visibility = Visibility.Collapsed;
            if (_buttonPreviewHost != null)
                _buttonPreviewHost.Visibility = _embedded ? Visibility.Collapsed : Visibility.Visible;
            if (_buttonPreviewColumn != null)
            {
                DriverTheme.TransitionGridLength(_buttonPreviewColumn, ColumnDefinition.WidthProperty,
                    new GridLength(_embedded ? 0 : hasSelection ? 65 : 100, GridUnitType.Star),
                    150, !_embedded && _buttonWorkspace.IsLoaded);
            }
            if (_buttonEditorColumn != null)
            {
                DriverTheme.TransitionGridLength(_buttonEditorColumn, ColumnDefinition.WidthProperty,
                    new GridLength(_embedded ? 100 : hasSelection ? 35 : 0, GridUnitType.Star),
                    150, !_embedded && _buttonWorkspace.IsLoaded);
            }
            if (_buttonEditorScroll != null)
            {
                _buttonEditorScroll.Visibility = hasSelection ? Visibility.Visible : Visibility.Collapsed;
                _buttonEditorScroll.Padding = new Thickness(_embedded ? 0 : 16, 0, 0, 0);
            }
            for (int i = 0; i < _buttonSelectors.Count; i++)
            {
                bool isSelected = i == _selectedButtonSlot;
                _buttonSelectors[i].Background = isSelected ? AccentSoftBrush : SurfaceBrush;
                _buttonSelectors[i].BorderBrush = isSelected ? AccentBrush : InputBorderBrush;
                _buttonSelectors[i].Foreground = isSelected ? AccentBrush : TextBrush;
                _buttonEditors[i].Visibility = isSelected ? Visibility.Visible : Visibility.Collapsed;
            }
            RefreshButtonHotspots();
        }

        private void RefreshButtonHotspots()
        {
            for (int i = 0; i < _buttonHotspots.Count; i++)
            {
                if (i < _buttonActions.Count)
                    _buttonHotspots[i].SetAction(GetButtonActionDisplayLabel(i) ?? "保持原值");
                _buttonHotspots[i].Refresh(_selectedButtonSlot);
            }
        }

        private void BuildPerformancePage(AtkMouseProfile profile)
        {
            StackPanel settings = Page("性能设置");
            settings.Margin = new Thickness(32);
            ScrollViewer viewport = (ScrollViewer)((TabItem)_tabs.Items[_tabs.Items.Count - 1]).Content;
            Grid layout = new Grid();
            layout.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(100, GridUnitType.Star) });
            layout.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(24) });
            layout.ColumnDefinitions.Add(new ColumnDefinition
            {
                Width = new GridLength(40, GridUnitType.Star), MaxWidth = 380
            });
            Grid left = new Grid();
            left.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            left.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            layout.Children.Add(left);
            Image preview = new Image
            {
                MaxWidth = 390, Height = 240,
                Stretch = Stretch.Uniform, HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Source = LoadMouseImage(_mouseAppearance),
                Effect = new System.Windows.Media.Effects.DropShadowEffect
                {
                    BlurRadius = 18, ShadowDepth = 6, Opacity = 0.12, Color = Colors.Black
                }
            };
            _performanceMouse = preview;
            left.Children.Add(preview);
            StackPanel rate = new StackPanel();
            int[] rates = { 125, 250, 500, 1000 };
            LinearGradientBrush blueRate = new LinearGradientBrush(
                Color.FromRgb(0x91, 0xD3, 0xF9), Color.FromRgb(0x00, 0x90, 0xEE), 0);
            LinearGradientBrush orangeRate = new LinearGradientBrush(
                Color.FromArgb(0xCC, 0x2A, 0x7D, 0xD4), Color.FromArgb(0xCC, 0xFF, 0x84, 0x20), 0);
            StackPanel rateControl = (StackPanel)NumberSegments(rates,
                profile.Rate, value => profile.Rate = value,
                new[] { "125", "250", "500", "1K" }, null,
                index => index == 3 ? orangeRate : blueRate);
            CheckBox preserve = (CheckBox)rateControl.Children[0];
            rateControl.Children.Remove(preserve);
            preserve.Margin = new Thickness(12, 0, 0, 0);
            preserve.VerticalAlignment = VerticalAlignment.Center;
            DockPanel header = new DockPanel { Margin = new Thickness(0, 0, 0, 16) };
            DockPanel.SetDock(preserve, Dock.Right);
            header.Children.Add(preserve);
            header.Children.Add(new TextBlock
            {
                Text = "回报率", Foreground = TextBrush, FontSize = 16,
                FontWeight = FontWeights.Bold, VerticalAlignment = VerticalAlignment.Center
            });
            rate.Children.Add(header);
            rate.Children.Add(rateControl);
            HubReveal.Mark(header);
            HubReveal.Mark(rateControl);
            DockPanel range = new DockPanel { Margin = new Thickness(0, 12, 0, 0) };
            TextBlock game = new TextBlock
            {
                Text = "游戏竞技", Foreground = MutedBrush, FontSize = 12,
                HorizontalAlignment = HorizontalAlignment.Right
            };
            DockPanel.SetDock(game, Dock.Right);
            range.Children.Add(game);
            range.Children.Add(new TextBlock { Text = "日常办公", Foreground = MutedBrush, FontSize = 12 });
            rate.Children.Add(range);
            Border ratePanel = new Border
            {
                Child = rate, Background = SurfaceBrush, CornerRadius = new CornerRadius(8),
                Padding = new Thickness(24),
                HorizontalAlignment = HorizontalAlignment.Stretch
            };
            Grid.SetRow(ratePanel, 1);
            left.Children.Add(ratePanel);
            settings.Children.Add(layout);
            Action arrange = delegate
            {
                if (viewport.ActualWidth <= 0 || viewport.ActualHeight <= 0) return;
                bool shortViewport = viewport.ActualHeight < 400;
                bool compact = viewport.ActualWidth < 820;
                double inset = shortViewport ? 16 : 32;
                double gap = shortViewport ? 16 : 24;
                settings.Margin = new Thickness(inset);
                layout.ColumnDefinitions[1].Width = new GridLength(compact ? 0 : 24);
                layout.ColumnDefinitions[2].Width = new GridLength(compact ? 0 : 40, GridUnitType.Star);
                ratePanel.Padding = new Thickness(shortViewport ? 16 : 24);
                preview.Margin = new Thickness(0, 0, 0, gap);
                Window host = Window.GetWindow(viewport);
                double hostHeight = host != null && host.ActualHeight > 0
                    ? host.ActualHeight : viewport.ActualHeight;
                double preferredHeight = hostHeight * 0.5;
                double minimumHeight = shortViewport ? 100 : 160;
                double rateHeight = ratePanel.ActualHeight > 0 ? ratePanel.ActualHeight : 156;
                layout.Height = Math.Max(minimumHeight + gap + rateHeight,
                    viewport.ActualHeight - inset * 2);
                preview.Height = Math.Max(minimumHeight, Math.Min(preferredHeight,
                    layout.Height - gap - rateHeight));
            };
            ratePanel.SizeChanged += delegate { arrange(); };
            viewport.SizeChanged += delegate { arrange(); };
            viewport.Loaded += delegate { arrange(); };
        }

        private void BuildParametersPage(AtkMouseProfile profile)
        {
            StackPanel settings = Page("参数设置");
            Grid columns = new Grid();
            columns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            columns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            StackPanel left = new StackPanel { Margin = new Thickness(0, 0, 8, 0) };
            StackPanel right = new StackPanel { Margin = new Thickness(8, 0, 0, 0) };
            Grid.SetColumn(right, 1);
            columns.Children.Add(left);
            columns.Children.Add(right);
            StackPanel general = new StackPanel();
            Section(general, "常规设置");
            SwitchParameter(general, "Motion Sync", Toggle(profile.MotionSync, value => profile.MotionSync = value));
            SwitchParameter(general, "直线修正", Toggle(profile.Linear, value => profile.Linear = value));
            SwitchParameter(general, "波纹修正", Toggle(profile.Ripple, value => profile.Ripple = value));
            SwitchParameter(general, "超远距离模式", Toggle(profile.FarDistance, value => profile.FarDistance = value));
            left.Children.Add(PanelSurface(general));
            StackPanel debounce = new StackPanel();
            Parameter(debounce, "按键防抖时间  ·  ms",
                NumberSegments(new[] { 0, 1, 2, 4, 8, 15, 20 }, profile.Debounce, value => profile.Debounce = value));
            left.Children.Add(PanelSurface(debounce));
            StackPanel sleep = new StackPanel();
            Parameter(sleep, "休眠时间",
                NumberSegments(new[] { 10, 30, 50, 60, 120, 900, 1800 }, profile.Sleep, value => profile.Sleep = value,
                    new[] { "10 秒", "30 秒", "50 秒", "1 分钟", "2 分钟", "15 分钟", "30 分钟" }));
            right.Children.Add(PanelSurface(sleep));
            StackPanel lod = new StackPanel();
            Parameter(lod, "抬起高度", BuildLiftOffControl(profile));
            right.Children.Add(PanelSurface(lod));
            BuildIndicatorSection(right, profile);
            settings.Children.Add(columns);
            Action arrange = delegate
            {
                bool wide = settings.ActualWidth >= 760;
                columns.ColumnDefinitions[1].Width = new GridLength(wide ? 1 : 0, GridUnitType.Star);
                if (wide)
                {
                    Grid.SetColumn(right, 1);
                    Grid.SetRow(right, 0);
                    columns.RowDefinitions.Clear();
                    left.Margin = new Thickness(0, 0, 8, 0);
                    right.Margin = new Thickness(8, 0, 0, 0);
                }
                else
                {
                    if (columns.RowDefinitions.Count == 0)
                    {
                        columns.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                        columns.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                    }
                    Grid.SetColumn(right, 0);
                    Grid.SetRow(right, 1);
                    left.Margin = right.Margin = new Thickness(0);
                }
            };
            settings.SizeChanged += delegate { arrange(); };
            arrange();
        }

        private UIElement BuildLiftOffControl(AtkMouseProfile profile)
        {
            Grid layout = new Grid { MinHeight = 130 };
            layout.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            layout.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(180) });
            Action<int?> updateDiagram = delegate { };
            StackPanel options = new StackPanel { Margin = new Thickness(0, 0, 12, 0) };
            UIElement choices = NumberSegments(new[] { 1, 2 }, profile.LiftOff,
                value => profile.LiftOff = value, new[] { "1 mm", "2 mm" }, value => updateDiagram(value));
            ((FrameworkElement)choices).Margin = new Thickness(0, 10, 0, 0);
            options.Children.Add(choices);
            layout.Children.Add(options);

            Border diagram = new Border
            {
                Height = 130, Width = 180,
                Background = SoftSurfaceBrush, ClipToBounds = true,
                HorizontalAlignment = HorizontalAlignment.Right
            };
            Grid illustration = new Grid();
            Canvas ruler = new Canvas { IsHitTestVisible = false };
            Brush diagramForeground = DriverTheme.Primary85;
            Line baseline = new Line
            {
                X1 = 0, X2 = 180, Y1 = 108.5, Y2 = 108.5,
                Stroke = DriverTheme.Hint40, StrokeThickness = 3,
                StrokeDashArray = new DoubleCollection { 0, 2 },
                StrokeDashCap = PenLineCap.Round
            };
            ruler.Children.Add(baseline);
            Line heightLine = new Line
            {
                X1 = 90, X2 = 90, Y1 = 91, Y2 = 107,
                Stroke = diagramForeground, StrokeThickness = 2
            };
            ruler.Children.Add(heightLine);
            Line capTop = new Line { X1 = 84, X2 = 96, Y1 = 91, Y2 = 91, Stroke = diagramForeground, StrokeThickness = 2 };
            Line capBottom = new Line { X1 = 84, X2 = 96, Y1 = 107, Y2 = 107, Stroke = diagramForeground, StrokeThickness = 2 };
            ruler.Children.Add(capTop);
            ruler.Children.Add(capBottom);
            System.Windows.Shapes.Path mouse = new System.Windows.Shapes.Path
            {
                Width = 72, Height = 26, Stretch = Stretch.Fill,
                Fill = diagramForeground,
                Data = Geometry.Parse("M40.02 .051c10.57-.49 22.318 2 29.422 10.403 3.715 3.932 3.183 9.605-.968 13.41-2.183 1.587-4.318 1.938-7.344 1.938a6501 6501 0 0 1-51.501 0c-4.089-.599-8.313-3.273-9.535-7.393q-.464-2.38 1.377-3.926a90 90 0 0 1 7.852-5.457q.625-2.586 2.856-4.028c2.054-1.45 4.921-2.122 7.292-1.07C25.882 1.184 33.131 .516 40.02 .05m4.487 10.046a72.2 72.2 0 0 0-19.989 2.14A708 708 0 0 0 1.674 18.46c1.466 3.047 3.984 4.927 7.14 5.66 9.176-.034 39.397-.09 52.49-.1 2.257-.002 4.676-.106 6.352-1.619 1.786-1.61 2.795-4.06 2.857-6.541-8.952 0-17.077-5.106-26.006-5.762M25.54 3.519q-1.468 .406-2.958 .866a77.8 77.8 0 0 0-19.479 10.81 6.8 6.8 0 0 0-1.53 1.582l .102 .101a574 574 0 0 1 23.457-6.424q .56-3.45 .816-6.935zm32.023 .56a46.8 46.8 0 0 0-18.97-2.345q-5.55 .366-11.015 1.376-.397 3.47-.816 6.935c10.084-1.778 18.34-2.728 28.351 .56q4.017 1.357 8.057 2.653c2.251 .582 4.201 1.127 6.773 1.127C67.37 9.243 63.026 6.121 57.562 4.08m-40.488 .766q-3.417 .408-5.712 3.008a232 232 0 0 1 5.814-2.856q .185-.169-.102-.152")
            };
            Canvas.SetLeft(mouse, 54);
            Canvas.SetTop(mouse, 51);
            ruler.Children.Add(mouse);
            updateDiagram = delegate(int? value)
            {
                if (!value.HasValue)
                {
                    heightLine.Visibility = capTop.Visibility = capBottom.Visibility = Visibility.Collapsed;
                    return;
                }
                double height = value.Value * 15 - 2;
                double top = 108 - height;
                heightLine.Y1 = capTop.Y1 = capTop.Y2 = top;
                heightLine.Y2 = capBottom.Y1 = capBottom.Y2 = 108;
                Canvas.SetTop(mouse, top - mouse.Height);
                heightLine.Visibility = capTop.Visibility = capBottom.Visibility = Visibility.Visible;
            };
            updateDiagram(profile.LiftOff);
            illustration.Children.Add(ruler);
            diagram.Child = illustration;
            Grid.SetColumn(diagram, 1);
            layout.Children.Add(diagram);
            return layout;
        }

        private void BuildIndicatorSection(Panel parent, AtkMouseProfile profile)
        {
            StackPanel basic = new StackPanel();
            Section(basic, "DPI 指示灯");
            int mode = profile.Indicator == false ? 1 :
                profile.Indicator == true && profile.IndicatorEffect.HasValue ? profile.IndicatorEffect.Value + 1 : 0;
            bool changed = false;
            UIElement brightness = NumberSegments(new[] { 16, 128, 255 }, profile.Brightness,
                value => profile.Brightness = value, new[] { "低", "中", "高" });
            UIElement speed = NumberSegments(new[] { 1, 3, 5 }, profile.Speed,
                value => profile.Speed = value, new[] { "慢", "中", "快" });
            Action refresh = delegate
            {
                int effective = mode == 0
                    ? profile.Indicator == false ? 1 : profile.IndicatorEffect.GetValueOrDefault() + 1
                    : mode;
                brightness.IsEnabled = effective != 1 && effective != 3;
                speed.IsEnabled = effective != 1 && effective != 2;
            };
            UIElement modes = IndicatorModeBar(mode, delegate(int selected)
            {
                mode = selected;
                changed = true;
                refresh();
            });
            _update.Add(delegate
            {
                if (changed && mode != 0)
                {
                    profile.Indicator = mode != 1;
                    if (mode > 1) profile.IndicatorEffect = mode - 1;
                }
            });
            Parameter(basic, "灯光模式", modes);
            Parameter(basic, "亮度", brightness);
            Parameter(basic, "速度", speed);
            refresh();
            parent.Children.Add(PanelSurface(basic));
        }

        private UIElement IndicatorModeBar(int selected, Action<int> selectionChanged)
        {
            string[] labels = { "关闭", "常亮", "呼吸" };
            StackPanel host = new StackPanel();
            CheckBox preserve = new CheckBox
            {
                Content = "保持原值", IsChecked = selected == 0, FontSize = 11,
                HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(0, 0, 0, 8), MinHeight = 20
            };
            host.Children.Add(preserve);
            Grid panel = new Grid { Background = SoftSurfaceBrush, MinHeight = 34 };
            for (int i = 0; i < labels.Length; i++)
                panel.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            Button[] buttons = new Button[labels.Length];
            SolidColorBrush[] fills = new SolidColorBrush[labels.Length];
            SolidColorBrush[] texts = new SolidColorBrush[labels.Length];
            int current = Math.Max(0, Math.Min(selected - 1, labels.Length - 1));
            Action refresh = delegate
            {
                bool keep = preserve.IsChecked == true;
                panel.IsEnabled = !keep;
                panel.Opacity = keep ? 0.48 : 1;
                for (int i = 0; i < buttons.Length; i++)
                {
                    bool active = i == current;
                    DriverTheme.TransitionColor(fills[i],
                        active ? ((SolidColorBrush)AccentBrush).Color : Colors.Transparent, 300, panel.IsLoaded);
                    DriverTheme.TransitionColor(texts[i],
                        ((SolidColorBrush)(active ? DriverTheme.OnAccent : TextBrush)).Color,
                        300, panel.IsLoaded);
                }
            };
            for (int i = 0; i < labels.Length; i++)
            {
                int index = i;
                fills[i] = new SolidColorBrush(Colors.Transparent);
                texts[i] = new SolidColorBrush(((SolidColorBrush)TextBrush).Color);
                StackPanel content = new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                };
                content.Children.Add(IndicatorModeIcon(index + 1, texts[i]));
                content.Children.Add(new TextBlock
                {
                    Text = labels[i], FontSize = 14, VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(8, 0, 0, 0)
                });
                Button button = new Button
                {
                    Content = content, Background = fills[i], Foreground = texts[i],
                    BorderBrush = Brushes.Transparent, BorderThickness = new Thickness(0),
                    MinHeight = 36, Margin = new Thickness(1), Padding = new Thickness(8, 4, 8, 4),
                    ToolTip = labels[i], HorizontalContentAlignment = HorizontalAlignment.Center
                };
                ControlTemplate template = new ControlTemplate(typeof(Button));
                FrameworkElementFactory chrome = new FrameworkElementFactory(typeof(Border));
                chrome.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
                chrome.SetValue(Border.CornerRadiusProperty, new CornerRadius(6));
                chrome.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Control.PaddingProperty));
                FrameworkElementFactory presenter = new FrameworkElementFactory(typeof(ContentPresenter));
                presenter.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
                presenter.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
                chrome.AppendChild(presenter);
                template.VisualTree = chrome;
                button.Template = template;
                button.Click += delegate
                {
                    current = index;
                    preserve.IsChecked = false;
                    refresh();
                    selectionChanged(index + 1);
                };
                buttons[i] = button;
                Grid.SetColumn(button, i);
                panel.Children.Add(button);
            }
            panel.Unloaded += delegate
            {
                foreach (SolidColorBrush fill in fills) fill.BeginAnimation(SolidColorBrush.ColorProperty, null);
                foreach (SolidColorBrush text in texts) text.BeginAnimation(SolidColorBrush.ColorProperty, null);
            };
            _themeRefresh.Add(refresh);
            preserve.Checked += delegate
            {
                refresh();
                selectionChanged(0);
            };
            preserve.Unchecked += delegate
            {
                refresh();
                selectionChanged(current + 1);
            };
            host.Children.Add(panel);
            refresh();
            return host;
        }

        private static FrameworkElement IndicatorModeIcon(int mode, Brush foreground)
        {
            Canvas icon = new Canvas { Width = 12, Height = 12, IsHitTestVisible = false };
            if (mode == 1)
            {
                Ellipse circle = new Ellipse
                {
                    Width = 10, Height = 10, Stroke = foreground, StrokeThickness = 1
                };
                Canvas.SetLeft(circle, 1);
                Canvas.SetTop(circle, 1);
                icon.Children.Add(circle);
                icon.Children.Add(new Line
                {
                    X1 = 4, Y1 = 4, X2 = 8, Y2 = 8, Stroke = foreground, StrokeThickness = 1.2
                });
                icon.Children.Add(new Line
                {
                    X1 = 8, Y1 = 4, X2 = 4, Y2 = 8, Stroke = foreground, StrokeThickness = 1.2
                });
                return icon;
            }
            if (mode == 0)
            {
                Ellipse circle = new Ellipse
                {
                    Width = 8, Height = 8, Stroke = foreground, StrokeThickness = 1
                };
                Canvas.SetLeft(circle, 2);
                Canvas.SetTop(circle, 2);
                icon.Children.Add(circle);
                icon.Children.Add(new Line
                {
                    X1 = 4, Y1 = 6, X2 = 8, Y2 = 6, Stroke = foreground, StrokeThickness = 1.2
                });
                return icon;
            }
            Canvas pattern = new Canvas { Width = 40, Height = 40, ClipToBounds = true };
            if (mode == 2)
            {
                for (int row = 0; row < 5; row++)
                    for (int column = 0; column < 5; column++)
                    {
                        Ellipse dot = new Ellipse
                        {
                            Width = 4.062, Height = 4.062, Fill = foreground
                        };
                        Canvas.SetLeft(dot, 1.097 + column * 8.4375);
                        Canvas.SetTop(dot, 1.091 + row * 8.4375);
                        pattern.Children.Add(dot);
                    }
            }
            else
            {
                double[,] squares =
                {
                    { 15, 15, 10, 1 },
                    { 7.5, 26.25, 6.25, 1 }, { 7.5, 7.5, 6.25, 1 },
                    { 26.25, 26.25, 6.25, 1 }, { 26.25, 7.5, 6.25, 1 },
                    { 17.5, 35, 5, 0.5 }, { 0, 17.188, 5, 0.5 },
                    { 0.625, 0.625, 5, 0.5 }, { 34.375, 34.375, 5, 0.5 },
                    { 35, 17.188, 5, 0.5 }, { 17.5, 0, 5, 0.5 },
                    { 0.625, 34.375, 5, 0.5 }, { 34.375, 0.625, 5, 0.5 }
                };
                for (int i = 0; i < squares.GetLength(0); i++)
                {
                    Border square = new Border
                    {
                        Width = squares[i, 2], Height = squares[i, 2],
                        CornerRadius = new CornerRadius(0.5),
                        Background = foreground, Opacity = squares[i, 3]
                    };
                    Canvas.SetLeft(square, squares[i, 0]);
                    Canvas.SetTop(square, squares[i, 1]);
                    pattern.Children.Add(square);
                }
            }
            return new Viewbox { Width = 12, Height = 12, Stretch = Stretch.Uniform, Child = pattern };
        }

        private void BuildBoardProfilesPage()
        {
            StackPanel page = Page("配置管理");
            page.Margin = new Thickness(0);
            ScrollViewer viewport = (ScrollViewer)((TabItem)_tabs.Items[_tabs.Items.Count - 1]).Content;
            Grid columns = new Grid();
            columns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            columns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            StackPanel local = new StackPanel { Margin = new Thickness(24, 20, 24, 20) };
            StackPanel board = new StackPanel { Margin = new Thickness(24, 20, 24, 20) };
            ScrollViewer localScroll = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Content = local
            };
            ScrollViewer boardScroll = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Content = board
            };
            Border localSurface = new Border
            {
                Background = SurfaceBrush, CornerRadius = new CornerRadius(8),
                Margin = new Thickness(0, 0, 1, 0), Child = localScroll
            };
            Border boardSurface = new Border
            {
                Background = SurfaceBrush, CornerRadius = new CornerRadius(8),
                Margin = new Thickness(1, 0, 0, 0), Child = boardScroll
            };
            columns.Children.Add(localSurface);
            Grid.SetColumn(boardSurface, 1);
            columns.Children.Add(boardSurface);
            TextBlock localTitle = new TextBlock
            {
                Text = "本地配置", FontSize = 18, FontWeight = FontWeights.Medium,
                Foreground = TextBrush, VerticalAlignment = VerticalAlignment.Center
            };
            Grid localHeader = new Grid { Margin = new Thickness(0, 0, 0, 16) };
            localHeader.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            localHeader.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            localHeader.Children.Add(localTitle);
            WrapPanel localActions = new WrapPanel
            {
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(12, 0, 0, 0)
            };
            localActions.Children.Add(Command("新建", NewLocalProfile));
            localActions.Children.Add(IconCommand("导入配置", OpenLocalProfile));
            localActions.Children.Add(IconCommand("保存配置", SaveLocalProfile));
            Grid.SetColumn(localActions, 1);
            localHeader.Children.Add(localActions);
            local.Children.Add(localHeader);
            HubReveal.Mark(localHeader);
            local.Children.Add(new TextBlock
            {
                Text = "本地配置文件", FontSize = 14, FontWeight = FontWeights.SemiBold,
                Foreground = TextBrush, Margin = new Thickness(0, 8, 0, 12)
            });
            Grid fileRow = new Grid { MinHeight = 72 };
            fileRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(64) });
            fileRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            fileRow.Children.Add(new Border
            {
                Width = 48, Height = 48, CornerRadius = new CornerRadius(8),
                Background = SoftSurfaceBrush, HorizontalAlignment = HorizontalAlignment.Left,
                Child = new OfficialVectorIcon("config")
                {
                    Width = 20, Height = 20, Foreground = TextBrush,
                    HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
                }
            });
            StackPanel fileLabels = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            _localProfileName = new TextBlock
            {
                FontSize = 14, Foreground = TextBrush, TextTrimming = TextTrimming.CharacterEllipsis
            };
            _localProfileDetail = new TextBlock
            {
                FontSize = 12, Foreground = MutedBrush, Margin = new Thickness(0, 6, 0, 0),
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            fileLabels.Children.Add(_localProfileName);
            fileLabels.Children.Add(_localProfileDetail);
            Grid.SetColumn(fileLabels, 1);
            fileRow.Children.Add(fileLabels);
            local.Children.Add(fileRow);
            HubReveal.Mark(fileRow);
            RefreshLocalProfileRow();

            Button[] targets = new Button[4];
            int target = 0;
            _selectBoardProfile = delegate(int index)
            {
                target = index;
                for (int j = 0; j < targets.Length; j++)
                {
                    targets[j].BorderBrush = j == target ? AccentBrush : InputBorderBrush;
                    targets[j].Background = j == target ? AccentSoftBrush : SurfaceBrush;
                    targets[j].Foreground = j == target ? AccentBrush : TextBrush;
                    TextBlock state = targets[j].Tag as TextBlock;
                    if (state != null)
                        state.Text = LoadedBoardProfileIndex == j ? "当前已载入" :
                            LoadedBoardProfileIndex.HasValue ? "切换至此档" : "尚未载入";
                }
            };
            for (int i = 0; i < targets.Length; i++)
            {
                int index = i;
                StackPanel cardContent = new StackPanel { Orientation = Orientation.Horizontal };
                Border profileIcon = new Border
                {
                    Width = 48, Height = 48, CornerRadius = new CornerRadius(8),
                    Background = SoftSurfaceBrush, Margin = new Thickness(0, 0, 16, 0),
                    Child = new OfficialVectorIcon("config-selector")
                    {
                        Width = 20, Height = 20, Foreground = TextBrush,
                        HorizontalAlignment = HorizontalAlignment.Center,
                        VerticalAlignment = VerticalAlignment.Center
                    }
                };
                StackPanel labels = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                labels.Children.Add(new TextBlock
                {
                    Text = "板载档案 " + (index + 1), FontSize = 15,
                    FontWeight = FontWeights.Medium, Foreground = TextBrush
                });
                TextBlock state = new TextBlock
                {
                    Text = "尚未载入", FontSize = 12, Foreground = MutedBrush,
                    Margin = new Thickness(0, 5, 0, 0)
                };
                labels.Children.Add(state);
                cardContent.Children.Add(profileIcon);
                cardContent.Children.Add(labels);
                targets[i] = new Button
                {
                    Content = cardContent, Tag = state,
                    MinHeight = 80, Margin = new Thickness(0, 0, 8, 8), FontSize = 14,
                    HorizontalContentAlignment = HorizontalAlignment.Left, Padding = new Thickness(12, 10, 12, 10),
                    BorderThickness = new Thickness(1), BorderBrush = InputBorderBrush, Background = SurfaceBrush,
                    ToolTip = "选择板载档案 " + (index + 1)
                };
                targets[i].Click += delegate { _selectBoardProfile(index); };
            }
            _selectBoardProfile(0);
            board.Children.Add(new TextBlock
            {
                Text = "板载配置", FontSize = 18, FontWeight = FontWeights.Medium,
                Foreground = TextBrush, Margin = new Thickness(0, 0, 0, 16)
            });
            UniformGrid choices = new UniformGrid { Columns = 2, Margin = new Thickness(0, 0, -8, 8) };
            foreach (Button button in targets) choices.Children.Add(button);
            board.Children.Add(choices);
            DockPanel boardActions = new DockPanel { Margin = new Thickness(0, 8, 0, 0) };
            Button change = Command("切换并载入", async delegate { await ReviewAsync(true, target); });
            change.Margin = new Thickness(12, 0, 0, 0);
            DockPanel.SetDock(change, Dock.Right);
            boardActions.Children.Add(change);
            _boardProfileState = new TextBlock
            {
                Text = "当前板载档案  ·  未载入", Foreground = MutedBrush, FontSize = 12,
                VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap
            };
            boardActions.Children.Add(_boardProfileState);
            board.Children.Add(boardActions);
            foreach (FrameworkElement section in board.Children) HubReveal.Mark(section);
            page.Children.Add(columns);
            Action arrange = delegate
            {
                bool compact = page.ActualWidth < 760;
                columns.Height = !compact && viewport.ActualHeight > 0
                    ? viewport.ActualHeight : Double.NaN;
                localSurface.MinHeight = boardSurface.MinHeight =
                    !compact && viewport.ActualHeight > 0 ? viewport.ActualHeight : 0;
                localScroll.VerticalScrollBarVisibility = boardScroll.VerticalScrollBarVisibility =
                    compact ? ScrollBarVisibility.Disabled : ScrollBarVisibility.Auto;
                columns.ColumnDefinitions[1].Width = new GridLength(compact ? 0 : 1, GridUnitType.Star);
                choices.Columns = page.ActualWidth < 560 ? 1 : 2;
                if (compact)
                {
                    if (columns.RowDefinitions.Count == 0)
                    {
                        columns.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                        columns.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                    }
                    Grid.SetColumn(boardSurface, 0);
                    Grid.SetRow(boardSurface, 1);
                    localSurface.Margin = new Thickness(0, 0, 0, 2);
                    boardSurface.Margin = new Thickness(0, 1, 0, 0);
                }
                else
                {
                    columns.RowDefinitions.Clear();
                    Grid.SetColumn(boardSurface, 1);
                    Grid.SetRow(boardSurface, 0);
                    localSurface.Margin = new Thickness(0, 0, 1, 0);
                    boardSurface.Margin = new Thickness(1, 0, 0, 0);
                }
            };
            page.SizeChanged += delegate { arrange(); };
            localHeader.SizeChanged += delegate
            {
                bool wrapHeader = localHeader.ActualWidth < 290;
                if (wrapHeader)
                {
                    if (localHeader.RowDefinitions.Count == 0)
                    {
                        localHeader.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                        localHeader.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                    }
                    Grid.SetRow(localActions, 1);
                    Grid.SetColumn(localActions, 0);
                    Grid.SetColumnSpan(localActions, 2);
                    localActions.HorizontalAlignment = HorizontalAlignment.Left;
                    localActions.Margin = new Thickness(0, 10, 0, 0);
                }
                else
                {
                    localHeader.RowDefinitions.Clear();
                    Grid.SetRow(localActions, 0);
                    Grid.SetColumn(localActions, 1);
                    Grid.SetColumnSpan(localActions, 1);
                    localActions.HorizontalAlignment = HorizontalAlignment.Right;
                    localActions.Margin = new Thickness(12, 0, 0, 0);
                }
            };
            viewport.SizeChanged += delegate { arrange(); };
            viewport.Loaded += delegate { arrange(); };
        }

        private void RefreshLocalProfileRow()
        {
            if (_localProfileName == null) return;
            bool hasFile = !String.IsNullOrEmpty(_localProfilePath);
            if (hasFile)
            {
                _localProfileName.Text = Path.GetFileNameWithoutExtension(_localProfilePath);
                _localProfileDetail.Text = "本地文件  ·  " + _localProfilePath;
                _localProfileName.ToolTip = _localProfilePath;
                _localProfileDetail.ToolTip = _localProfilePath;
                return;
            }
            if (_loaded != null)
            {
                _localProfileName.Text = "板载档案 " + (_loaded.ProfileIndex + 1);
                _localProfileDetail.Text = "设备读取  ·  当前板载配置";
                _localProfileName.ToolTip = _localProfileDetail.ToolTip = _loadedEndpointPath;
                return;
            }
            if (!String.IsNullOrEmpty(_backupProfilePath))
            {
                _localProfileName.Text = Path.GetFileNameWithoutExtension(_backupProfilePath);
                _localProfileDetail.Text = "原始备份  ·  " + _backupProfilePath;
                _localProfileName.ToolTip = _localProfileDetail.ToolTip = _backupProfilePath;
                return;
            }
            _localProfileName.Text = "当前草稿";
            _localProfileDetail.Text = "尚未保存到文件";
            _localProfileName.ToolTip = _localProfileDetail.ToolTip = null;
        }

        private void NewLocalProfile()
        {
            Reset(new AtkMouseProfile());
        }

        private void OpenLocalProfile()
        {
            OpenFileDialog dialog = new OpenFileDialog { Filter = Filter };
            if (dialog.ShowDialog(DialogOwner) != true) return;
            Reset(AtkMouseProfile.Load(dialog.FileName));
            _localProfilePath = dialog.FileName;
            RefreshLocalProfileRow();
        }

        private void SaveLocalProfile()
        {
            Capture();
            SaveFileDialog dialog = new SaveFileDialog
            {
                Filter = Filter, FileName = "R1-SE.pdatk", DefaultExt = ".pdatk"
            };
            if (dialog.ShowDialog(DialogOwner) != true) return;
            _profile.Save(dialog.FileName);
            _localProfilePath = dialog.FileName;
            RefreshLocalProfileRow();
            _status.Text = "已保存  " + dialog.FileName;
        }

        private void BuildOtherPage()
        {
            StackPanel page = Page("其他设置");
            page.Margin = new Thickness(0);
            Grid columns = new Grid();
            columns.Margin = new Thickness(106, 36, 104, 0);
            columns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(24, GridUnitType.Star) });
            columns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(120) });
            columns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(64, GridUnitType.Star) });
            StackPanel preview = new StackPanel
            {
                HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, 24, 0, 24)
            };
            _otherMouse = new Image
            {
                MaxWidth = 240, Stretch = Stretch.Uniform,
                HorizontalAlignment = HorizontalAlignment.Center, Source = LoadMouseImage(_mouseAppearance)
            };
            _otherConnection = new TextBlock
            {
                FontSize = 12, Foreground = MutedBrush, TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 8)
            };
            _otherPower = new StackPanel
            {
                Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Left,
                Margin = new Thickness(0, 0, 0, 12)
            };
            _otherBattery = new TextBlock { FontSize = 12, Foreground = MutedBrush };
            _otherCharge = new TextBlock { FontSize = 12, Foreground = MutedBrush, Margin = new Thickness(12, 0, 0, 0) };
            _otherPower.Children.Add(_otherBattery);
            _otherPower.Children.Add(_otherCharge);
            preview.Children.Add(_otherPower);
            preview.Children.Add(_otherConnection);
            preview.Children.Add(_otherMouse);
            columns.Children.Add(preview);
            StackPanel details = new StackPanel { Margin = new Thickness(0, 0, 0, 0) };
            details.Children.Add(new TextBlock
            {
                Text = "其他设置", FontSize = 18, FontWeight = FontWeights.Medium,
                Foreground = TextBrush, Margin = new Thickness(0, 0, 0, 16)
            });
            _otherFirmware = new TextBlock { FontSize = 12, Foreground = TextBrush, Margin = new Thickness(4, 8, 4, 8) };
            _otherIdentity = new TextBlock
            {
                FontSize = 12, Foreground = MutedBrush, TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(4, 0, 4, 16)
            };
            details.Children.Add(_otherFirmware);
            details.Children.Add(_otherIdentity);
            StackPanel appearance = new StackPanel { Margin = new Thickness(4, 0, 4, 18) };
            appearance.Children.Add(new TextBlock
            {
                Text = "外观", FontSize = 12, Foreground = TextBrush,
                Margin = new Thickness(0, 0, 0, 8)
            });
            WrapPanel appearanceChoices = new WrapPanel();
            foreach (string choice in new[] { "white", "black" })
            {
                string selectedAppearance = choice;
                string display = choice == "white" ? "白色" : "黑色";
                StackPanel card = new StackPanel
                {
                    Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center
                };
                card.Children.Add(new Image
                {
                    Source = LoadMouseImage(choice), Width = 24, Height = 34,
                    Stretch = Stretch.Uniform, Margin = new Thickness(0, 0, 8, 0)
                });
                card.Children.Add(new TextBlock
                {
                    Text = display, FontSize = 12, VerticalAlignment = VerticalAlignment.Center
                });
                Button option = new Button
                {
                    Content = card, Tag = choice, MinWidth = 88, MinHeight = 44,
                    Padding = new Thickness(10, 5, 10, 5), Margin = new Thickness(0, 0, 8, 0),
                    BorderThickness = new Thickness(1), ToolTip = display + "外观"
                };
                option.Click += delegate
                {
                    SetMouseAppearance(selectedAppearance);
                    if (MouseAppearanceChanged != null) MouseAppearanceChanged(selectedAppearance);
                };
                _appearanceButtons.Add(option);
                appearanceChoices.Children.Add(option);
            }
            appearance.Children.Add(appearanceChoices);
            details.Children.Add(appearance);
            HubReveal.Mark(preview);
            foreach (FrameworkElement info in details.Children) HubReveal.Mark(info);
            RefreshAppearanceButtons();
            Grid.SetColumn(details, 2);
            columns.Children.Add(details);
            page.Children.Add(columns);
            bool? compactLayout = null;
            Action arrange = delegate
            {
                if (page.ActualWidth <= 0) return;
                bool compact = page.ActualWidth < 900;
                if (compactLayout == compact) return;
                compactLayout = compact;
                columns.Margin = compact ? new Thickness(24, 24, 24, 0) : new Thickness(106, 36, 104, 0);
                columns.ColumnDefinitions[1].Width = new GridLength(compact ? 0 : 120);
                if (compact)
                {
                    columns.RowDefinitions.Clear();
                    columns.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                    columns.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                    Grid.SetColumn(preview, 0);
                    Grid.SetRow(preview, 0);
                    Grid.SetColumn(details, 0);
                    Grid.SetRow(details, 1);
                    columns.ColumnDefinitions[0].Width = new GridLength(1, GridUnitType.Star);
                    columns.ColumnDefinitions[2].Width = new GridLength(0);
                }
                else
                {
                    columns.RowDefinitions.Clear();
                    columns.ColumnDefinitions[0].Width = new GridLength(24, GridUnitType.Star);
                    columns.ColumnDefinitions[2].Width = new GridLength(64, GridUnitType.Star);
                    Grid.SetColumn(preview, 0);
                    Grid.SetRow(preview, 0);
                    Grid.SetColumn(details, 2);
                    Grid.SetRow(details, 0);
                }
            };
            page.SizeChanged += delegate { arrange(); };
            page.Loaded += delegate { arrange(); };
            RefreshOtherPage();
        }

        private static ImageSource LoadMouseImage()
        {
            return LoadMouseImage("white");
        }

        private static ImageSource LoadMouseImage(string appearance)
        {
            string resource = String.Equals(appearance, "black", StringComparison.OrdinalIgnoreCase)
                ? "PulseDrive.App.Assets.OfficialAtk.r1-black.png"
                : "PulseDrive.App.Assets.OfficialAtk.r1-white.png";
            return LoadOfficialImage(resource);
        }

        private static ImageSource LoadOfficialImage(string resource)
        {
            using (Stream stream = typeof(AtkProfileWindow).Assembly.GetManifestResourceStream(
                resource))
            {
                if (stream == null) return null;
                BitmapFrame image = BitmapFrame.Create(stream, BitmapCreateOptions.PreservePixelFormat,
                    BitmapCacheOption.OnLoad);
                image.Freeze();
                return image;
            }
        }

        private void RefreshAppearanceButtons()
        {
            foreach (Button button in _appearanceButtons)
            {
                bool selected = String.Equals(button.Tag as string, _mouseAppearance, StringComparison.OrdinalIgnoreCase);
                button.Background = selected ? AccentSoftBrush : SurfaceBrush;
                button.BorderBrush = selected ? AccentBrush : InputBorderBrush;
                button.Foreground = selected ? AccentBrush : TextBrush;
            }
        }

        private void RefreshOtherPage()
        {
            if (_otherConnection == null) return;
            _otherConnection.Text = !String.IsNullOrEmpty(_connectionStatus)
                ? _connectionStatus : _endpoint == null ? "未连接" : "已连接";
            _otherBattery.Text = _batteryStatus ?? "";
            _otherBattery.Visibility = String.IsNullOrEmpty(_batteryStatus) ? Visibility.Collapsed : Visibility.Visible;
            _otherCharge.Text = _chargeStatus ?? "";
            _otherCharge.Visibility = String.IsNullOrEmpty(_chargeStatus) ? Visibility.Collapsed : Visibility.Visible;
            if (_otherPower != null)
                _otherPower.Visibility = String.IsNullOrEmpty(_batteryStatus) && String.IsNullOrEmpty(_chargeStatus)
                    ? Visibility.Collapsed : Visibility.Visible;
            _otherFirmware.Text = _loaded == null ? "固件版本  ·  未载入" :
                String.Format("固件版本  ·  {0:X2}.{1:X2}", _loaded.FirmwareMajor, _loaded.FirmwareMinor);
            _otherIdentity.Text = _endpoint == null ? "" :
                String.Format("USB  {0:X4}:{1:X4}", _endpoint.VendorId, _endpoint.ProductId);
        }

        private static Border PanelSurface(FrameworkElement child)
        {
            HubReveal.Mark(child);
            return new Border
            {
                Child = child, Background = SurfaceBrush, CornerRadius = new CornerRadius(6),
                Padding = new Thickness(16), Margin = new Thickness(0, 0, 0, 12)
            };
        }

        private static Grid EditorSplit(double navigationWidth)
        {
            Grid grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(29, GridUnitType.Star), MinWidth = 150 });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(71, GridUnitType.Star), MinWidth = 320 });
            return grid;
        }

        private static StackPanel Parameter(Panel parent, string title, UIElement control)
        {
            StackPanel group = new StackPanel { Margin = new Thickness(0, 0, 0, 20) };
            group.Children.Add(new TextBlock
            {
                Text = title, FontSize = 12, Foreground = TextBrush, FontWeight = FontWeights.Medium,
                Margin = new Thickness(0, 0, 0, 10)
            });
            group.Children.Add(control);
            parent.Children.Add(group);
            return group;
        }

        private static void SwitchParameter(Panel parent, string title, UIElement control)
        {
            DockPanel row = new DockPanel { Margin = new Thickness(0, 4, 0, 8) };
            DockPanel.SetDock(control, Dock.Right);
            row.Children.Add(control);
            row.Children.Add(new TextBlock
            {
                Text = title, FontSize = 12, Foreground = TextBrush,
                VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0)
            });
            parent.Children.Add(row);
        }
        private static void Section(Panel parent, string title)
        {
            parent.Children.Add(new TextBlock
            {
                Text = title,
                FontSize = 14,
                FontWeight = FontWeights.SemiBold,
                Foreground = TextBrush,
                Margin = new Thickness(4, parent.Children.Count == 0 ? 2 : 20, 4, 12)
            });
        }

        private Border StageSwatch(int stage, double width, double height)
        {
            Border swatch = new Border
            {
                Width = width, Height = height, BorderThickness = new Thickness(1),
                BorderBrush = InputBorderBrush, CornerRadius = new CornerRadius(3),
                VerticalAlignment = VerticalAlignment.Center, ToolTip = "DPI " + (stage + 1) + " 指示颜色"
            };
            _stageSwatches[stage].Add(swatch);
            PaintStageSwatches(stage);
            return swatch;
        }

        private void PaintStageSwatches(int stage)
        {
            int? value = _previewColors[stage];
            Brush fill = ColorBrush(value);
            for (int i = 0; i < _stageSwatches[stage].Count; i++)
            {
                _stageSwatches[stage][i].Background = fill;
                _stageSwatches[stage][i].ToolTip = value.HasValue
                    ? "DPI " + (stage + 1) + "  ·  #" + value.Value.ToString("X6")
                    : "DPI " + (stage + 1) + "  ·  保持原值";
            }
        }

        private static Brush ColorBrush(int? rgb)
        {
            if (rgb.HasValue)
                return new SolidColorBrush(Color.FromRgb((byte)(rgb.Value >> 16), (byte)(rgb.Value >> 8), (byte)rgb.Value));
            // Unspecified must stay distinguishable from a draft explicitly set to black.
            LinearGradientBrush empty = new LinearGradientBrush { EndPoint = new Point(1, 1) };
            empty.GradientStops.Add(new GradientStop(Colors.LightGray, .44));
            empty.GradientStops.Add(new GradientStop(Colors.DimGray, .46));
            empty.GradientStops.Add(new GradientStop(Colors.DimGray, .54));
            empty.GradientStops.Add(new GradientStop(Colors.LightGray, .56));
            empty.Freeze();
            return empty;
        }

        private UIElement ColorField(int stage, int? rgb, Action<int?> save)
        {
            TextBox field = new TextBox { Text = rgb.HasValue ? rgb.Value.ToString("X6") : "",
                MaxLength = 6, Width = 96, Height = 36, Padding = new Thickness(8, 5, 8, 5),
                Margin = new Thickness(10, 0, 0, 0), ToolTip = "RGB 十六进制，留空保持原值" };
            Border swatch = StageSwatch(stage, 28, 28);
            Func<int?> parse = delegate
            {
                int color;
                return field.Text.Length == 6 && Int32.TryParse(field.Text, System.Globalization.NumberStyles.AllowHexSpecifier,
                    System.Globalization.CultureInfo.InvariantCulture, out color) ? (int?)color : null;
            };
            field.TextChanged += delegate
            {
                int? value = parse();
                _previewColors[stage] = value;
                PaintStageSwatches(stage);
                field.BorderBrush = field.Text.Length == 0 || value.HasValue ? InputBorderBrush : DriverTheme.Danger;
            };
            _update.Add(delegate
            {
                if (field.Text.Length > 0 && !parse().HasValue) throw new InvalidDataException("颜色应为六位十六进制 RGB。");
                save(parse());
            });
            StackPanel panel = new StackPanel { Orientation = Orientation.Horizontal };
            panel.Children.Add(swatch);
            panel.Children.Add(field);
            return panel;
        }

        private UIElement ButtonEditor(int slot)
        {
            StackPanel editor = new StackPanel();
            editor.Children.Add(new TextBlock
            {
                Text = ButtonNames[slot], FontSize = 18, FontWeight = FontWeights.SemiBold,
                Foreground = TextBrush, Margin = new Thickness(0, 0, 0, 20)
            });
            ComboBox action = Choice(new[] { "保持原值", "左键", "右键", "中键", "侧键 1", "侧键 2", "DPI 循环",
                "DPI 增加", "DPI 减少", "向上滚动", "向下滚动", "回报率循环", "禁用", "快捷键",
                "宏 1", "宏 2", "宏 3", "宏 4", "宏 5", "宏 6", "宏 7", "向左滚动", "向右滚动",
                "连发", "切至档案 1", "切至档案 2", "切至档案 3", "循环档案", "禁用鼠标键" }, _profile.Buttons[slot]);
            action.Width = Double.NaN;
            action.MaxWidth = 230;
            action.HorizontalAlignment = HorizontalAlignment.Stretch;
            ComboBox interval = Choice(Enumerable.Range(3, 253).Select(n => n + " ms").ToArray(),
                Math.Max(0, _profile.FireInterval[slot] - 3));
            ComboBox fire = Choice(new[] { "次数 0", "1 次", "2 次", "3 次" }, _profile.FireTimes[slot]);
            WrapPanel chord = new WrapPanel();
            int[] keys = _profile.Shortcuts[slot] ?? new int[0];
            for (int j = 0; j < 3; j++) chord.Children.Add(KeyPicker(j < keys.Length ? keys[j] : 0));
            int repeat = _profile.Repeats[slot];
            ComboBox times = Choice(new[] { "松开停止", "再按停止", "任意键停止" }
                .Concat(Enumerable.Range(1, 252).Select(n => n + " 次")).ToArray(),
                repeat == 253 ? 1 : repeat == 255 ? 2 : repeat > 0 && repeat < 253 ? repeat + 2 : 0);
            StackPanel chordGroup = null, timesGroup = null, intervalGroup = null, fireGroup = null;
            Action refresh = delegate
            {
                chordGroup.Visibility = action.SelectedIndex == 13 ? Visibility.Visible : Visibility.Collapsed;
                timesGroup.Visibility = action.SelectedIndex >= 14 && action.SelectedIndex <= 20 ? Visibility.Visible : Visibility.Collapsed;
                fireGroup.Visibility = intervalGroup.Visibility = action.SelectedIndex == 23 ? Visibility.Visible : Visibility.Collapsed;
            };
            action.SelectionChanged += delegate
            {
                refresh();
                RefreshButtonHotspots();
                if (ButtonActionDisplayChanged != null)
                {
                    ButtonActionDisplayChanged(slot, GetButtonActionDisplayLabel(slot));
                }
            };
            Parameter(editor, "操作", action);
            chordGroup = Parameter(editor, "快捷键", chord);
            timesGroup = Parameter(editor, "宏重复", times);
            intervalGroup = Parameter(editor, "连发间隔", interval);
            fireGroup = Parameter(editor, "连发次数", fire);
            refresh();
            _buttonActions.Add(action);
            _update.Add(delegate
            {
                _profile.Buttons[slot] = action.SelectedIndex;
                _profile.FireInterval[slot] = interval.SelectedIndex + 3;
                _profile.FireTimes[slot] = fire.SelectedIndex;
                _profile.Shortcuts[slot] = chord.Children.Cast<ComboBox>().Select(box => (int)box.SelectedValue)
                    .Where(key => key != 0).ToArray();
                _profile.Repeats[slot] = times.SelectedIndex < 3 ? new[] { 254, 253, 255 }[times.SelectedIndex] : times.SelectedIndex - 2;
            });
            return editor;
        }

        private void BuildMacroPage()
        {
            StackPanel page = Page("宏设置");
            page.Margin = new Thickness(0);
            ScrollViewer pageScroller = (ScrollViewer)((TabItem)_tabs.Items[_tabs.Items.Count - 1]).Content;
            pageScroller.VerticalScrollBarVisibility = ScrollBarVisibility.Disabled;
            Grid workspace = new Grid { Height = 520, ClipToBounds = true };
            Grid split = new Grid();
            split.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(40, GridUnitType.Star) });
            split.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(60, GridUnitType.Star) });
            ListBox slots = new ListBox
            {
                BorderThickness = new Thickness(0), Background = Brushes.Transparent,
                Margin = new Thickness(8, 0, 8, 0)
            };
            AutomationProperties.SetAutomationId(slots, "AtkMacroLibrary");
            Grid library = new Grid();
            library.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            library.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            library.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            int[] counts = _profile.Macros.Select(macro => macro == null ? 0 : macro.Count).ToArray();
            bool[] defined = _profile.Macros.Select(macro => macro != null).ToArray();
            Action[] beginEditing = new Action[_profile.Macros.Length];
            Action<List<AtkMouseStep>>[] setDraft = new Action<List<AtkMouseStep>>[_profile.Macros.Length];
            Action<int> showSlot = null;
            Action createMacro = delegate
            {
                int available = Array.FindIndex(defined, value => !value);
                if (available < 0) return;
                beginEditing[available]();
                slots.SelectedIndex = available;
                showSlot(available);
            };
            Button create = Command("新建", createMacro);
            create.Background = AccentBrush;
            create.Foreground = DriverTheme.OnAccent;
            create.BorderBrush = AccentBrush;
            DriverTheme.MarkPrimary(create);
            DockPanel libraryHeader = new DockPanel { Margin = new Thickness(24, 20, 24, 20) };
            AutomationProperties.SetAutomationId(libraryHeader, "AtkMacroLibraryHeader");
            DockPanel.SetDock(create, Dock.Right);
            libraryHeader.Children.Add(create);
            libraryHeader.Children.Add(new TextBlock
            {
                Text = "宏设置", FontSize = 18, FontWeight = FontWeights.ExtraBold,
                Foreground = TextBrush, VerticalAlignment = VerticalAlignment.Center
            });
            library.Children.Add(libraryHeader);
            HubReveal.Mark(libraryHeader);
            Grid slotContent = new Grid();
            Grid.SetRow(slotContent, 1);
            Border emptyMacros = new Border
            {
                Margin = new Thickness(24),
                Visibility = Visibility.Collapsed
            };
            StackPanel emptyContent = new StackPanel
            {
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            TextBlock emptyTitle = new TextBlock
            {
                Text = "暂无宏",
                FontSize = 16,
                FontWeight = FontWeights.Medium,
                Foreground = TextBrush,
                HorizontalAlignment = HorizontalAlignment.Center
            };
            emptyContent.Children.Add(emptyTitle);
            Button createEmpty = Command("新建宏", createMacro);
            createEmpty.HorizontalAlignment = HorizontalAlignment.Center;
            createEmpty.Margin = new Thickness(0, 8, 0, 0);
            createEmpty.Background = AccentBrush;
            createEmpty.Foreground = DriverTheme.OnAccent;
            createEmpty.BorderBrush = AccentBrush;
            DriverTheme.MarkPrimary(createEmpty);
            emptyContent.Children.Add(createEmpty);
            emptyMacros.Child = emptyContent;
            slotContent.Children.Add(slots);
            slotContent.Children.Add(emptyMacros);
            HubReveal.Mark(slotContent);
            library.Children.Add(slotContent);
            WrapPanel snapshotActions = new WrapPanel { Margin = new Thickness(24, 16, 24, 20) };
            snapshotActions.Children.Add(Command("读取设备宏快照", async delegate { await ReadMacroSnapshotAsync(); }));
            Grid.SetRow(snapshotActions, 2);
            library.Children.Add(snapshotActions);
            Border librarySurface = new Border
            {
                Background = SurfaceBrush, CornerRadius = new CornerRadius(6),
                Margin = new Thickness(0, 0, 2, 0), Child = library
            };
            Grid promptBackground = new Grid
            {
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            AutomationProperties.SetAutomationId(promptBackground, "AtkMacroPromptBackground");
            StackPanel promptContent = new StackPanel
            {
                VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center
            };
            Image promptHint = new Image
            {
                Width = 48, Height = 52, Stretch = Stretch.Uniform, Margin = new Thickness(0, 0, 0, 16)
            };
            promptContent.Children.Add(promptHint);
            promptContent.Children.Add(new TextBlock
            {
                Text = "编辑", FontSize = 14, Foreground = TextBrush,
                HorizontalAlignment = HorizontalAlignment.Center
            });
            promptBackground.Children.Add(promptContent);
            Action refreshPromptArtwork = delegate
            {
                bool dark = DriverTheme.IsDarkAppearance;
                promptBackground.Background = new ImageBrush(LoadOfficialImage(
                    dark
                        ? "PulseDrive.App.Assets.OfficialAtk.macro-grid-dark.png"
                        : "PulseDrive.App.Assets.OfficialAtk.macro-grid-light.png"))
                {
                    Stretch = Stretch.UniformToFill,
                    AlignmentX = AlignmentX.Center,
                    AlignmentY = AlignmentY.Center
                };
                promptHint.Source = LoadOfficialImage(
                    dark
                        ? "PulseDrive.App.Assets.OfficialAtk.macro-hints.macro-edit-dark.png"
                        : "PulseDrive.App.Assets.OfficialAtk.macro-hints.macro-edit-light.png");
            };
            _themeRefresh.Add(refreshPromptArtwork);
            refreshPromptArtwork();
            Border selectHint = new Border
            {
                Background = SurfaceBrush, CornerRadius = new CornerRadius(6), Child = promptBackground
            };
            AutomationProperties.SetAutomationId(selectHint, "AtkMacroSelectPrompt");
            Action sizePrompt = delegate
            {
                Window host = Window.GetWindow(workspace);
                double hostHeight = host != null && host.ActualHeight > 0
                    ? host.ActualHeight : workspace.ActualHeight;
                promptBackground.Width = selectHint.ActualWidth * 0.5;
                promptBackground.Height = hostHeight * 0.6;
            };
            selectHint.SizeChanged += delegate { sizePrompt(); };
            selectHint.Loaded += delegate { sizePrompt(); };
            Grid.SetColumn(selectHint, 1);
            split.Children.Add(librarySurface);
            split.Children.Add(selectHint);
            workspace.Children.Add(split);
            Grid overlay = new Grid { Visibility = Visibility.Collapsed };
            overlay.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(29, GridUnitType.Star) });
            overlay.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(71, GridUnitType.Star) });
            Border shade = new Border { Background = Brushes.Transparent };
            Grid.SetColumnSpan(shade, 2);
            overlay.Children.Add(shade);
            KeyboardNavigation.SetTabNavigation(overlay, KeyboardNavigationMode.Cycle);
            KeyboardNavigation.SetControlTabNavigation(overlay, KeyboardNavigationMode.Cycle);
            Grid editors = new Grid { ClipToBounds = true };
            Border editorSurface = new Border
            {
                Background = SurfaceBrush,
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(24, 20, 24, 20),
                Child = editors,
                Focusable = true
            };
            Grid.SetColumn(editorSurface, 1);
            overlay.Children.Add(editorSurface);
            Panel.SetZIndex(overlay, 1);
            workspace.Children.Add(overlay);
            bool refreshingSlots = false;
            IInputElement focusBeforeEditor = null;
            Action refreshSlots = delegate
            {
                refreshingSlots = true;
                int selected = slots.SelectedIndex;
                slots.Items.Clear();
                for (int i = 0; i < _profile.Macros.Length; i++)
                {
                    DockPanel row = new DockPanel();
                    TextBlock count = new TextBlock
                    {
                        Text = defined[i] ? counts[i] + " 个事件" : "未定义",
                        FontSize = 12, Foreground = MutedBrush, VerticalAlignment = VerticalAlignment.Center,
                        Margin = new Thickness(12, 0, 0, 0)
                    };
                    DockPanel.SetDock(count, Dock.Right);
                    row.Children.Add(count);
                    row.Children.Add(new TextBlock
                    {
                        Text = "宏 " + (i + 1).ToString("00"), FontSize = 14,
                        Foreground = TextBrush, VerticalAlignment = VerticalAlignment.Center
                    });
                    slots.Items.Add(new ListBoxItem
                    {
                        Content = row, Visibility = defined[i] ? Visibility.Visible : Visibility.Collapsed
                    });
                }
                slots.SelectedIndex = selected;
                bool hasMacros = Array.Exists(defined, value => value);
                libraryHeader.Visibility = hasMacros ? Visibility.Visible : Visibility.Collapsed;
                slots.Visibility = hasMacros ? Visibility.Visible : Visibility.Collapsed;
                emptyMacros.Visibility = hasMacros ? Visibility.Collapsed : Visibility.Visible;
                create.Visibility = hasMacros ? Visibility.Visible : Visibility.Collapsed;
                Grid.SetColumnSpan(librarySurface, hasMacros ? 1 : 2);
                selectHint.Visibility = hasMacros && overlay.Visibility != Visibility.Visible
                    ? Visibility.Visible : Visibility.Collapsed;
                bool hasAvailableSlot = Array.Exists(defined, value => !value);
                create.IsEnabled = hasAvailableSlot;
                createEmpty.IsEnabled = hasAvailableSlot;
                refreshingSlots = false;
            };
            Action<int, int, bool> updateSlot = delegate(int index, int count, bool isDefined)
            {
                counts[index] = count;
                defined[index] = isDefined;
                refreshSlots();
            };
            Action<int, List<AtkMouseStep>> copyToEmptySlot = delegate(int source, List<AtkMouseStep> sourceSteps)
            {
                int target = -1;
                for (int i = 0; i < defined.Length; i++)
                    if (i != source && !defined[i]) { target = i; break; }
                if (target < 0)
                    throw new InvalidDataException("没有可用的空宏槽。");
                setDraft[target](sourceSteps);
                slots.SelectedIndex = target;
                showSlot(target);
                _status.Text = "已复制宏 " + (source + 1).ToString("00") + " 至空槽 " +
                    (target + 1).ToString("00") + "；尚未写入设备。";
            };
            Action closeEditor = delegate
            {
                overlay.Visibility = Visibility.Collapsed;
                split.IsEnabled = true;
                split.IsHitTestVisible = true;
                split.Effect = null;
                selectHint.Visibility = Array.Exists(defined, value => value)
                    ? Visibility.Visible : Visibility.Collapsed;
                foreach (FrameworkElement editor in editors.Children) editor.Visibility = Visibility.Collapsed;
                refreshingSlots = true;
                slots.SelectedIndex = -1;
                refreshingSlots = false;
                UIElement previous = focusBeforeEditor as UIElement;
                if (previous == null || !previous.IsVisible || !previous.IsEnabled || !previous.Focus())
                    slots.Focus();
                focusBeforeEditor = null;
            };
            showSlot = delegate(int selected)
            {
                if (selected < 0 || selected >= editors.Children.Count) return;
                bool opening = overlay.Visibility != Visibility.Visible;
                if (opening) focusBeforeEditor = Keyboard.FocusedElement;
                for (int i = 0; i < editors.Children.Count; i++)
                {
                    FrameworkElement editor = (FrameworkElement)editors.Children[i];
                    editor.Visibility = i == selected ? Visibility.Visible : Visibility.Collapsed;
                }
                overlay.Visibility = Visibility.Visible;
                // The overlay owns input while the editor is open. Keep the
                // library enabled so WPF does not replace its themed surface
                // with the system disabled ListBox chrome.
                split.IsEnabled = true;
                split.IsHitTestVisible = false;
                split.Effect = new System.Windows.Media.Effects.BlurEffect { Radius = 4 };
                selectHint.Visibility = Visibility.Collapsed;
                if (opening)
                    editorSurface.Dispatcher.BeginInvoke(new Action(delegate
                    {
                        if (overlay.Visibility == Visibility.Visible) DriverTheme.EnterEditor(editorSurface);
                    }), System.Windows.Threading.DispatcherPriority.Loaded);
                editorSurface.Focus();
            };
            for (int i = 0; i < _profile.Macros.Length; i++)
            {
                int slot = i;
                Action begin;
                Action<List<AtkMouseStep>> set;
                FrameworkElement editor = (FrameworkElement)MacroEditor(
                    slot, updateSlot, closeEditor,
                    delegate(List<AtkMouseStep> sourceSteps) { copyToEmptySlot(slot, sourceSteps); },
                    out begin, out set);
                beginEditing[slot] = begin;
                setDraft[slot] = set;
                editor.Visibility = Visibility.Collapsed;
                editors.Children.Add(editor);
            }
            slots.SelectionChanged += delegate
            {
                if (!refreshingSlots && slots.SelectedIndex >= 0) showSlot(slots.SelectedIndex);
            };
            shade.MouseLeftButtonDown += delegate { closeEditor(); };
            overlay.PreviewKeyDown += delegate(object sender, KeyEventArgs args)
            {
                if (args.Key != Key.Escape) return;
                closeEditor();
                args.Handled = true;
            };
            workspace.SizeChanged += delegate
            {
                sizePrompt();
                overlay.ColumnDefinitions[0].Width = new GridLength(
                    workspace.ActualWidth < 820 ? 0 : 29, GridUnitType.Star);
                overlay.ColumnDefinitions[1].Width = new GridLength(
                    workspace.ActualWidth < 820 ? 100 : 71, GridUnitType.Star);
                editorSurface.Padding = workspace.ActualHeight < 360
                    ? new Thickness(16, 12, 16, 12) : new Thickness(24, 20, 24, 20);
            };
            Action sizeWorkspace = delegate
            {
                if (pageScroller.ActualHeight > 0) workspace.Height = pageScroller.ActualHeight;
            };
            pageScroller.SizeChanged += delegate { sizeWorkspace(); };
            pageScroller.Loaded += delegate { sizeWorkspace(); };
            page.Children.Add(workspace);
            refreshSlots();
        }

        private async System.Threading.Tasks.Task ReadMacroSnapshotAsync()
        {
            if (_operation != null) return;
            if (ReadMacroSnapshotRequested == null)
            {
                _status.Text = "只读宏快照入口尚未连接到设备读取器";
                return;
            }

            _operation = new CancellationTokenSource();
            _macroReadFailed = false;
            _commands.IsEnabled = _tabs.IsEnabled = false;
            _cancel.Visibility = Visibility.Visible;
            _busyIndicator.Visibility = Visibility.Visible;
            ShowReadProgress("正在读取宏快照", "正在仅读取鼠标七个宏槽；不会修改设备或本地宏草稿。");
            _status.Text = "正在读取七个宏槽；仅显示内存中的只读结果";
            try
            {
                await ReadMacroSnapshotRequested(_operation.Token);
                _status.Text = "宏快照读取完成 · 原始数据未保存";
            }
            catch (OperationCanceledException)
            {
                _status.Text = "宏快照读取已取消；未自动重试";
            }
            catch (Exception error)
            {
                _status.Text = "宏快照读取失败：" + error.Message;
                ShowMacroReadFailure(error.Message);
            }
            finally
            {
                if (_operation != null) _operation.Dispose();
                _operation = null;
                _busyIndicator.Visibility = Visibility.Collapsed;
                _cancel.Visibility = Visibility.Collapsed;
                if (!_macroReadFailed)
                {
                    _operationOverlay.Visibility = Visibility.Collapsed;
                    _commands.IsEnabled = _tabs.IsEnabled = true;
                }
            }
        }

        private UIElement MacroEditor(
            int slot, Action<int, int, bool> updateSlot, Action close, Action<List<AtkMouseStep>> copy,
            out Action beginEditing, out Action<List<AtkMouseStep>> setDraft)
        {
            Grid section = new Grid();
            AutomationProperties.SetAutomationId(section, "AtkMacroEditor" + (slot + 1));
            section.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            section.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            section.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            section.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            List<AtkMouseStep> steps = _profile.Macros[slot] == null
                ? new List<AtkMouseStep>() : _profile.Macros[slot].Select(CloneStep).ToList();
            CheckBox edit = new CheckBox
            {
                Content = "替换该槽", IsChecked = _profile.Macros[slot] != null,
                VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0)
            };
            AutomationProperties.SetAutomationId(edit, "AtkMacroReplace" + (slot + 1));
            List<AtkMouseStep> savedSteps = steps.Select(CloneStep).ToList();
            bool savedDefined = edit.IsChecked == true;
            beginEditing = delegate { edit.IsChecked = true; };
            Grid macroHeader = new Grid { Margin = new Thickness(0, 0, 0, 16) };
            macroHeader.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            macroHeader.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MinWidth = 48 });
            macroHeader.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            Button closeButton = DriverTheme.IconButton("\uE711", "关闭宏编辑；保留本地草稿");
            closeButton.Margin = new Thickness(0, 0, 8, 0);
            AutomationProperties.SetName(closeButton, "关闭宏编辑");
            AutomationProperties.SetAutomationId(closeButton, "AtkMacroClose" + (slot + 1));
            closeButton.Click += delegate { close(); };
            Grid.SetColumn(closeButton, 0);
            macroHeader.Children.Add(closeButton);
            TextBlock macroTitle = new TextBlock
            {
                Text = "宏 " + (slot + 1).ToString("00"), FontSize = 14, FontWeight = FontWeights.ExtraBold,
                Foreground = TextBrush, VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            Grid.SetColumn(macroTitle, 1);
            macroHeader.Children.Add(macroTitle);
            section.Children.Add(macroHeader);
            DockPanel options = new DockPanel();
            TextBlock eventCount = new TextBlock
            {
                FontSize = 12, Foreground = MutedBrush,
                VerticalAlignment = VerticalAlignment.Center
            };
            DockPanel.SetDock(eventCount, Dock.Right);
            options.Children.Add(eventCount);
            options.Children.Add(edit);
            Grid.SetRow(options, 1);
            section.Children.Add(options);
            Grid editorContent = new Grid();
            Grid.SetRow(editorContent, 3);
            section.Children.Add(editorContent);
            Grid listHost = new Grid();
            listHost.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            ListBox list = new ListBox
            {
                BorderThickness = new Thickness(0), Background = Brushes.Transparent,
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
                ItemContainerStyle = CreateMacroEventItemStyle()
            };
            AutomationProperties.SetAutomationId(list, "AtkMacroEvents" + (slot + 1));
            ScrollViewer.SetHorizontalScrollBarVisibility(list, ScrollBarVisibility.Disabled);
            ScrollViewer.SetVerticalScrollBarVisibility(list, ScrollBarVisibility.Auto);
            Grid.SetRow(list, 0);
            listHost.Children.Add(list);
            TextBlock emptyState = new TextBlock
            {
                Text = "暂无事件",
                FontSize = 12,
                Foreground = MutedBrush,
                TextAlignment = TextAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center,
                IsHitTestVisible = false
            };
            _macroEmptyStates.Add(emptyState);
            Grid.SetRow(emptyState, 0);
            listHost.Children.Add(emptyState);
            editorContent.Children.Add(listHost);
            ComboBox key = KeyPicker(4);
            AutomationProperties.SetAutomationId(key, "AtkMacroKey" + (slot + 1));
            key.Width = 132;
            key.Margin = new Thickness(0, 2, 8, 2);
            ComboBox state = Choice(new[] { "按下", "释放" }, 0);
            AutomationProperties.SetAutomationId(state, "AtkMacroState" + (slot + 1));
            state.Width = 80;
            state.Margin = new Thickness(0, 2, 8, 2);
            TextBox delay = new TextBox { Text = "50", Width = 80, Height = 34, Margin = new Thickness(0, 2, 4, 2),
                Padding = new Thickness(8, 5, 8, 5) };
            AutomationProperties.SetAutomationId(delay, "AtkMacroDelay" + (slot + 1));
            // Keep invalid inline text visible, but reject it before capturing or saving the draft.
            Dictionary<AtkMouseStep, string> delayDrafts = new Dictionary<AtkMouseStep, string>();
            Action captureEventValues = delegate
            {
                foreach (AtkMouseStep item in steps)
                {
                    string text;
                    int milliseconds;
                    if (!delayDrafts.TryGetValue(item, out text)) continue;
                    if (!Int32.TryParse(text, out milliseconds) || milliseconds < 1 || milliseconds > 65535)
                        throw new InvalidDataException("宏事件延迟范围为 1 至 65535 毫秒。");
                    item.Delay = milliseconds;
                }
            };
            Action<int> showStep = delegate(int index)
            {
                if (index < 0 || index >= steps.Count) return;
                AtkMouseStep item = steps[index];
                string text;
                list.SelectedIndex = index;
                key.SelectedValue = item.Key;
                state.SelectedIndex = item.Down ? 0 : 1;
                delay.Text = delayDrafts.TryGetValue(item, out text) ? text : item.Delay.ToString();
            };
            Action refresh = null;
            Action refreshToolbar = delegate { };
            Action<int> removeStep = delegate(int index)
            {
                if (index < 0 || index >= steps.Count) return;
                delayDrafts.Remove(steps[index]);
                steps.RemoveAt(index);
                edit.IsChecked = true;
                refresh();
            };
            Action<int, int> moveStep = delegate(int source, int target)
            {
                if (!MoveMacroStep(steps, source, target)) return;
                edit.IsChecked = true;
                refresh();
                showStep(target);
                list.ScrollIntoView(list.SelectedItem);
                Grid targetRow = list.Items[target] as Grid;
                if (targetRow != null && targetRow.Children.Count > 0) targetRow.Children[0].Focus();
            };
            List<Action> eventThemes = new List<Action>();
            _themeRefresh.Add(delegate { foreach (Action update in eventThemes) update(); });
            refresh = delegate
            {
                eventThemes.Clear();
                list.Items.Clear();
                foreach (AtkMouseStep step in steps)
                {
                    AtkMouseStep item = step;
                    int index = list.Items.Count;
                    Grid row = new Grid();
                    AutomationProperties.SetAutomationId(row, "AtkMacroEventRow" + (slot + 1) + "_" + (index + 1));
                    row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(18) });
                    row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(16) });
                    row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(80) });
                    row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(16) });
                    row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MinWidth = 128 });
                    row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(16) });
                    row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(112) });
                    row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(16) });
                    row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(32) });
                    Border grip = new Border
                    {
                        Child = CreateMacroDragGrip(), Cursor = Cursors.SizeAll,
                        Background = Brushes.Transparent, Width = 18, Height = 32,
                        Focusable = true, BorderBrush = Brushes.Transparent,
                        BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(4),
                        VerticalAlignment = VerticalAlignment.Center, ToolTip = "移动事件"
                    };
                    AutomationProperties.SetName(grip, "移动第 " + (index + 1) + " 条事件");
                    AutomationProperties.SetAutomationId(grip, "AtkMacroEventMove" + (slot + 1) + "_" + (index + 1));
                    Point dragOrigin = new Point();
                    grip.MouseLeftButtonDown += delegate(object sender, MouseButtonEventArgs args)
                    {
                        dragOrigin = args.GetPosition(grip);
                        showStep(steps.IndexOf(item));
                        grip.Focus();
                        grip.CaptureMouse();
                        args.Handled = true;
                    };
                    grip.MouseLeftButtonUp += delegate
                    {
                        if (grip.IsMouseCaptured) grip.ReleaseMouseCapture();
                    };
                    grip.MouseMove += delegate(object sender, MouseEventArgs args)
                    {
                        if (!grip.IsMouseCaptured || args.LeftButton != MouseButtonState.Pressed) return;
                        Point position = args.GetPosition(grip);
                        if (Math.Abs(position.X - dragOrigin.X) < SystemParameters.MinimumHorizontalDragDistance &&
                            Math.Abs(position.Y - dragOrigin.Y) < SystemParameters.MinimumVerticalDragDistance) return;
                        grip.ReleaseMouseCapture();
                        try
                        {
                            DragDrop.DoDragDrop(grip, new DataObject("PulseDrive.AtkMouseStep", item), DragDropEffects.Move);
                        }
                        catch (Exception error) { _status.Text = error.Message; }
                        args.Handled = true;
                    };
                    grip.GotKeyboardFocus += delegate { grip.BorderBrush = InputBorderBrush; };
                    grip.LostKeyboardFocus += delegate { grip.BorderBrush = Brushes.Transparent; };
                    grip.PreviewKeyDown += delegate(object sender, KeyEventArgs args)
                    {
                        if (args.Key != Key.Up && args.Key != Key.Down) return;
                        int source = steps.IndexOf(item);
                        int target = source + (args.Key == Key.Up ? -1 : 1);
                        moveStep(source, target);
                        args.Handled = true;
                    };
                    row.AllowDrop = true;
                    row.DragOver += delegate(object sender, DragEventArgs args)
                    {
                        AtkMouseStep dragged = args.Data.GetDataPresent("PulseDrive.AtkMouseStep")
                            ? args.Data.GetData("PulseDrive.AtkMouseStep") as AtkMouseStep : null;
                        args.Effects = dragged != null && steps.Contains(dragged)
                            ? DragDropEffects.Move : DragDropEffects.None;
                        args.Handled = true;
                    };
                    row.Drop += delegate(object sender, DragEventArgs args)
                    {
                        AtkMouseStep dragged = args.Data.GetDataPresent("PulseDrive.AtkMouseStep")
                            ? args.Data.GetData("PulseDrive.AtkMouseStep") as AtkMouseStep : null;
                        if (dragged == null) return;
                        moveStep(steps.IndexOf(dragged), steps.IndexOf(item));
                        args.Handled = true;
                    };
                    row.Children.Add(grip);
                    ComboBox eventKey = KeyPicker(item.Key);
                    eventKey.Width = 80;
                    eventKey.Height = eventKey.MinHeight = 28;
                    eventKey.FontSize = 12;
                    eventKey.Margin = new Thickness(0);
                    eventKey.Background = AccentSoftBrush;
                    eventKey.ToolTip = "修改事件按键";
                    AutomationProperties.SetAutomationId(eventKey, "AtkMacroEventKey" + (slot + 1) + "_" + (index + 1));
                    eventKey.SelectionChanged += delegate
                    {
                        if (!(eventKey.SelectedValue is int)) return;
                        item.Key = (int)eventKey.SelectedValue;
                        edit.IsChecked = true;
                        showStep(steps.IndexOf(item));
                    };
                    Grid.SetColumn(eventKey, 2);
                    row.Children.Add(eventKey);
                    Grid eventState = (Grid)SegmentBar(new[] { "按下", "抬起" }, item.Down ? 0 : 1, delegate(int selected)
                    {
                        item.Down = selected == 0;
                        edit.IsChecked = true;
                        showStep(steps.IndexOf(item));
                    }, themeRefresh: eventThemes);
                    eventState.Margin = new Thickness(0);
                    AutomationProperties.SetAutomationId(eventState, "AtkMacroEventState" + (slot + 1) + "_" + (index + 1));
                    foreach (Button stateButton in eventState.Children.OfType<Button>())
                    {
                        stateButton.MinHeight = 28;
                        stateButton.FontSize = 12;
                        stateButton.Padding = new Thickness(4, 2, 4, 2);
                    }
                    Grid.SetColumn(eventState, 4);
                    row.Children.Add(eventState);
                    string delayText;
                    if (!delayDrafts.TryGetValue(item, out delayText)) delayText = item.Delay.ToString();
                    TextBox eventDelay = new TextBox
                    {
                        Text = delayText, Width = 80, Height = 28, MinHeight = 28, FontSize = 12,
                        Padding = new Thickness(4, 3, 4, 3), Background = SoftSurfaceBrush,
                        HorizontalContentAlignment = HorizontalAlignment.Center,
                        VerticalContentAlignment = VerticalAlignment.Center,
                        ToolTip = index == steps.Count - 1 ? "最后事件延迟" : "事件延迟"
                    };
                    AutomationProperties.SetAutomationId(eventDelay, "AtkMacroEventDelay" + (slot + 1) + "_" + (index + 1));
                    Action updateDelay = delegate
                    {
                        int milliseconds;
                        bool valid = Int32.TryParse(eventDelay.Text, out milliseconds) && milliseconds >= 1 && milliseconds <= 65535;
                        eventDelay.BorderBrush = valid ? InputBorderBrush : DriverTheme.Danger;
                        delayDrafts[item] = eventDelay.Text;
                        if (valid) item.Delay = milliseconds;
                    };
                    eventDelay.TextChanged += delegate
                    {
                        updateDelay();
                        edit.IsChecked = true;
                        showStep(steps.IndexOf(item));
                    };
                    eventDelay.PreviewKeyDown += delegate(object sender, KeyEventArgs args)
                    {
                        if (args.Key != Key.Up && args.Key != Key.Down) return;
                        int milliseconds;
                        if (!Int32.TryParse(eventDelay.Text, out milliseconds)) return;
                        eventDelay.Text = Math.Max(1, Math.Min(65535, milliseconds + (args.Key == Key.Up ? 1 : -1))).ToString();
                        args.Handled = true;
                    };
                    updateDelay();
                    StackPanel delayCell = new StackPanel
                    {
                        Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center
                    };
                    delayCell.Children.Add(eventDelay);
                    delayCell.Children.Add(new TextBlock
                    {
                        Text = "ms", FontSize = 12, Foreground = MutedBrush,
                        VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0)
                    });
                    Grid.SetColumn(delayCell, 6);
                    row.Children.Add(delayCell);
                    Button remove = MacroDeleteCommand(delegate { removeStep(steps.IndexOf(item)); });
                    AutomationProperties.SetAutomationId(remove, "AtkMacroEventRemove" + (slot + 1) + "_" + (index + 1));
                    Grid.SetColumn(remove, 8);
                    row.Children.Add(remove);
                    row.SizeChanged += delegate
                    {
                        bool compact = row.ActualWidth < 560;
                        row.ColumnDefinitions[6].Width = new GridLength(compact ? 0 : 112);
                        row.ColumnDefinitions[7].Width = new GridLength(compact ? 0 : 16);
                        if (compact)
                        {
                            if (row.RowDefinitions.Count == 0)
                            {
                                row.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                                row.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                            }
                            Grid.SetRow(delayCell, 1);
                            Grid.SetColumn(delayCell, 2);
                            Grid.SetColumnSpan(delayCell, 5);
                            delayCell.Margin = new Thickness(0, 8, 0, 0);
                        }
                        else
                        {
                            row.RowDefinitions.Clear();
                            Grid.SetRow(delayCell, 0);
                            Grid.SetColumn(delayCell, 6);
                            Grid.SetColumnSpan(delayCell, 1);
                            delayCell.Margin = new Thickness(0);
                        }
                    };
                    list.Items.Add(row);
                }
                eventCount.Text = steps.Count + " / 69";
                emptyState.Visibility = steps.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
                refreshToolbar();
                updateSlot(slot, steps.Count, edit.IsChecked == true);
            };
            setDraft = delegate(List<AtkMouseStep> sourceSteps)
            {
                ValidateMacroSteps(sourceSteps);
                steps = sourceSteps.Select(CloneStep).ToList();
                delayDrafts.Clear();
                edit.IsChecked = true;
                refresh();
                list.SelectedIndex = -1;
            };
            refresh();
            list.SelectionChanged += delegate
            {
                showStep(list.SelectedIndex);
            };
            Action<bool> change = delegate(bool add)
            {
                int ms;
                if ((int)key.SelectedValue == 0 || !Int32.TryParse(delay.Text, out ms) || ms < 1 || ms > 65535)
                    throw new InvalidDataException("请选择按键，延迟范围为 1 至 65535 毫秒。");
                if (add && steps.Count >= 69) throw new InvalidDataException("宏槽已满。");
                int index = add ? steps.Count : list.SelectedIndex;
                if (index < 0) return;
                AtkMouseStep item = new AtkMouseStep { Key = (int)key.SelectedValue, Down = state.SelectedIndex == 0, Delay = ms };
                if (add) steps.Add(item); else steps[index] = item;
                edit.IsChecked = true;
                refresh();
                list.SelectedIndex = index;
                list.ScrollIntoView(list.SelectedItem);
                if (add) state.SelectedIndex = 1 - state.SelectedIndex;
            };
            WrapPanel eventEditor = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
            eventEditor.Children.Add(key);
            eventEditor.Children.Add(state);
            eventEditor.Children.Add(delay);
            eventEditor.Children.Add(Label("ms"));
            WrapPanel commands = new WrapPanel { Margin = new Thickness(8, 2, 0, 2) };
            WrapPanel toolbar = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
            AutomationProperties.SetAutomationId(toolbar, "AtkMacroToolbar" + (slot + 1));
            Button record = IconCommand("开始录制", delegate
                {
                    List<AtkMouseStep> recording = Record();
                    if (recording == null) return;
                    steps = recording;
                    delayDrafts.Clear();
                    edit.IsChecked = true;
                    refresh();
                });
            AutomationProperties.SetName(record, "开始录制");
            AutomationProperties.SetAutomationId(record, "AtkMacroRecord" + (slot + 1));
            toolbar.Children.Add(record);
            Button copyButton = IconCommand("复制到空槽", delegate
            {
                if (edit.IsChecked != true)
                    throw new InvalidDataException("请先启用“替换该槽”，再复制宏草稿。");
                captureEventValues();
                ValidateMacroSteps(steps);
                copy(steps.Select(CloneStep).ToList());
            });
            AutomationProperties.SetAutomationId(copyButton, "AtkMacroCopy" + (slot + 1));
            toolbar.Children.Add(copyButton);
            Button clear = IconCommand("清空事件", delegate
            {
                steps.Clear();
                delayDrafts.Clear();
                edit.IsChecked = true;
                refresh();
                _status.Text = "宏 " + (slot + 1).ToString("00") + " 已清空为本地草稿；尚未写入设备。";
            });
            AutomationProperties.SetAutomationId(clear, "AtkMacroClear" + (slot + 1));
            toolbar.Children.Add(clear);
            Button reset = IconCommand("重置宏草稿", delegate
            {
                steps = savedSteps.Select(CloneStep).ToList();
                delayDrafts.Clear();
                edit.IsChecked = savedDefined;
                refresh();
                _status.Text = "宏 " + (slot + 1).ToString("00") + " 已还原至最近保存的本地草稿。";
            });
            reset.ToolTip = "还原至最近保存的本地草稿";
            AutomationProperties.SetAutomationId(reset, "AtkMacroReset" + (slot + 1));
            toolbar.Children.Add(reset);
            Button save = IconCommand("保存宏草稿", delegate
            {
                bool replace = edit.IsChecked == true;
                if (replace)
                {
                    captureEventValues();
                    ValidateMacroSteps(steps);
                }
                _profile.Macros[slot] = replace ? steps.Select(CloneStep).ToList() : null;
                savedSteps = steps.Select(CloneStep).ToList();
                savedDefined = replace;
                refresh();
                _status.Text = "宏 " + (slot + 1).ToString("00") +
                    " 已保存到本次本地配置草稿；尚未保存到文件或写入设备。";
            });
            save.ToolTip = "保存当前槽到本次本地配置草稿";
            save.Background = DriverTheme.PrimaryButtonSurface;
            save.Foreground = DriverTheme.OnAccent;
            save.BorderBrush = DriverTheme.PrimaryButtonSurface;
            DriverTheme.MarkPrimary(save);
            AutomationProperties.SetAutomationId(save, "AtkMacroSave" + (slot + 1));
            toolbar.Children.Add(save);
            refreshToolbar = delegate
            {
                Visibility hasEvents = steps.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
                copyButton.Visibility = clear.Visibility = hasEvents;
            };
            refreshToolbar();
            Grid.SetColumn(toolbar, 2);
            macroHeader.Children.Add(toolbar);
            Button addEvent = IconCommand("追加事件", delegate { change(true); });
            AutomationProperties.SetAutomationId(addEvent, "AtkMacroAddEvent" + (slot + 1));
            commands.Children.Add(addEvent);
            Button editEvent = IconCommand("编辑事件", delegate { change(false); });
            AutomationProperties.SetAutomationId(editEvent, "AtkMacroEditEvent" + (slot + 1));
            commands.Children.Add(editEvent);
            Button removeEvent = IconCommand("删除事件", delegate { removeStep(list.SelectedIndex); });
            AutomationProperties.SetAutomationId(removeEvent, "AtkMacroRemoveEvent" + (slot + 1));
            commands.Children.Add(removeEvent);
            eventEditor.Children.Add(commands);
            edit.Checked += delegate { updateSlot(slot, steps.Count, true); };
            edit.Unchecked += delegate { updateSlot(slot, steps.Count, false); };
            Border editTools = new Border
            {
                BorderBrush = InputBorderBrush, BorderThickness = new Thickness(0, 1, 0, 0),
                Padding = new Thickness(0, 12, 0, 0), Margin = new Thickness(0, 12, 0, 0),
                Child = eventEditor
            };
            Grid.SetRow(editTools, 2);
            section.Children.Add(editTools);
            Border empty = new Border
            {
                Background = Brushes.Transparent,
                Visibility = edit.IsChecked == true ? Visibility.Collapsed : Visibility.Visible,
                Child = new TextBlock
                {
                    Text = "此槽尚未定义宏",
                    FontSize = 12, Foreground = MutedBrush, TextAlignment = TextAlignment.Center,
                    HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
                }
            };
            editorContent.Children.Add(empty);
            Action refreshEditorState = delegate
            {
                bool editing = edit.IsChecked == true;
                empty.Visibility = editing ? Visibility.Collapsed : Visibility.Visible;
                listHost.Visibility = editing ? Visibility.Visible : Visibility.Collapsed;
                editTools.Visibility = editing ? Visibility.Visible : Visibility.Collapsed;
            };
            edit.Checked += delegate { refreshEditorState(); };
            edit.Unchecked += delegate { refreshEditorState(); };
            refreshEditorState();
            _update.Add(delegate
            {
                if (edit.IsChecked == true) captureEventValues();
                _profile.Macros[slot] = edit.IsChecked == true ? steps.Select(CloneStep).ToList() : null;
            });
            return section;
        }

        private static UIElement CreateMacroDragGrip()
        {
            Grid dots = new Grid { Width = 9, Height = 15 };
            for (int i = 0; i < 3; i++)
                dots.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(3) });
            for (int i = 0; i < 5; i++)
                dots.RowDefinitions.Add(new RowDefinition { Height = new GridLength(3) });
            for (int row = 0; row < 3; row++)
                for (int column = 0; column < 2; column++)
                {
                    Ellipse dot = new Ellipse { Width = 3, Height = 3, Fill = MutedBrush };
                    Grid.SetColumn(dot, column * 2);
                    Grid.SetRow(dot, row * 2);
                    dots.Children.Add(dot);
                }
            return new Border
            {
                Child = dots, Padding = new Thickness(3), CornerRadius = new CornerRadius(4),
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
            };
        }

        private Button MacroDeleteCommand(Action handler)
        {
            SolidColorBrush fill = new SolidColorBrush(Colors.Transparent);
            SolidColorBrush foreground = new SolidColorBrush(((SolidColorBrush)DriverTheme.Text).Color);
            Button button = new Button
            {
                Content = DriverTheme.Icon("\uE74D", 16), Background = fill, Foreground = foreground,
                Width = 32, Height = 32, MinWidth = 32, MinHeight = 32,
                Padding = new Thickness(0), BorderBrush = Brushes.Transparent,
                BorderThickness = new Thickness(1), ToolTip = "删除事件", Margin = new Thickness(0)
            };
            AutomationProperties.SetName(button, "删除事件");
            ControlTemplate template = new ControlTemplate(typeof(Button));
            FrameworkElementFactory chrome = new FrameworkElementFactory(typeof(Border));
            chrome.Name = "MacroDeleteChrome";
            chrome.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
            chrome.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(Control.BorderBrushProperty));
            chrome.SetValue(Border.BorderThicknessProperty, new TemplateBindingExtension(Control.BorderThicknessProperty));
            chrome.SetValue(Border.CornerRadiusProperty, new CornerRadius(8));
            FrameworkElementFactory content = new FrameworkElementFactory(typeof(ContentPresenter));
            content.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            content.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            chrome.AppendChild(content);
            template.VisualTree = chrome;
            Trigger focus = new Trigger { Property = UIElement.IsKeyboardFocusedProperty, Value = true };
            focus.Setters.Add(new Setter(Border.BorderBrushProperty, InputBorderBrush, "MacroDeleteChrome"));
            template.Triggers.Add(focus);
            Trigger disabled = new Trigger { Property = UIElement.IsEnabledProperty, Value = false };
            disabled.Setters.Add(new Setter(UIElement.OpacityProperty, 0.45));
            template.Triggers.Add(disabled);
            button.Template = template;
            Action refresh = delegate
            {
                DriverTheme.TransitionColor(fill, button.IsMouseOver ? ((SolidColorBrush)DriverTheme.Fill).Color : Colors.Transparent,
                    200, button.IsLoaded);
                DriverTheme.TransitionColor(foreground,
                    ((SolidColorBrush)(button.IsMouseOver ? DriverTheme.Accent : DriverTheme.Text)).Color,
                    200, button.IsLoaded);
            };
            _themeRefresh.Add(refresh);
            refresh();
            button.MouseEnter += delegate { refresh(); };
            button.MouseLeave += delegate { refresh(); };
            button.Unloaded += delegate
            {
                fill.BeginAnimation(SolidColorBrush.ColorProperty, null);
                foreground.BeginAnimation(SolidColorBrush.ColorProperty, null);
            };
            button.Click += delegate
            {
                try { handler(); }
                catch (Exception error) { _status.Text = error.Message; }
            };
            return button;
        }

        private static bool MoveMacroStep(List<AtkMouseStep> steps, int source, int target)
        {
            if (steps == null || source < 0 || source >= steps.Count || target < 0 || target >= steps.Count || source == target)
                return false;
            AtkMouseStep item = steps[source];
            steps.RemoveAt(source);
            steps.Insert(target, item);
            return true;
        }

        private static Style CreateMacroEventItemStyle()
        {
            Style style = new Style(typeof(ListBoxItem));
            style.Setters.Add(new Setter(Control.HorizontalContentAlignmentProperty, HorizontalAlignment.Stretch));
            style.Setters.Add(new Setter(FrameworkElement.MarginProperty, new Thickness(0, 16, 0, 0)));
            ControlTemplate template = new ControlTemplate(typeof(ListBoxItem));
            FrameworkElementFactory border = new FrameworkElementFactory(typeof(Border));
            border.Name = "EventRow";
            border.SetValue(Border.BackgroundProperty, SoftSurfaceBrush);
            border.SetValue(Border.BorderBrushProperty, Brushes.Transparent);
            border.SetValue(Border.BorderThicknessProperty, new Thickness(0));
            border.SetValue(Border.CornerRadiusProperty, new CornerRadius(8));
            border.SetValue(Border.PaddingProperty, new Thickness(16, 8, 16, 8));
            FrameworkElementFactory content = new FrameworkElementFactory(typeof(ContentPresenter));
            content.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Stretch);
            border.AppendChild(content);
            template.VisualTree = border;
            style.Setters.Add(new Setter(Control.TemplateProperty, template));
            return style;
        }

        private static AtkMouseStep CloneStep(AtkMouseStep step)
        {
            return new AtkMouseStep { Key = step.Key, Down = step.Down, Delay = step.Delay };
        }

        private static void ValidateMacroSteps(List<AtkMouseStep> steps)
        {
            if (steps == null) throw new ArgumentNullException("steps");
            AtkMouseProfile draft = new AtkMouseProfile();
            draft.Macros[0] = steps;
            draft.Validate();
        }

        private List<AtkMouseStep> Record()
        {
            if (MessageBox.Show(DialogOwner, "录制会捕获其他应用中的标准键盘和五个鼠标按键事件，并保留左右修饰键。" +
                "请勿在密码框或敏感内容中录制。停止后替换当前宏槽的本机草稿，最多 69 条事件、10 分钟。",
                "本机宏录制", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No)
                != MessageBoxResult.Yes) return null;
            Window dialog = new Window { Owner = DialogOwner, Title = "鼠标宏录制", Width = 460, Height = 260,
                Background = SurfaceBrush, Foreground = TextBrush, Resources = Resources,
                ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false,
                WindowStartupLocation = WindowStartupLocation.CenterOwner };
            Grid body = new Grid { Margin = new Thickness(24) };
            body.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            body.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            body.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            body.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            dialog.Content = body;
            body.Children.Add(new TextBlock
            {
                Text = "宏录制", FontSize = 16, FontWeight = FontWeights.SemiBold, Foreground = TextBrush
            });
            TextBlock hint = new TextBlock
            {
                Text = "录制中  0 / 69", FontSize = 12, Foreground = MutedBrush,
                TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 12, 0, 12)
            };
            Grid.SetRow(hint, 1);
            body.Children.Add(hint);
            ProgressBar recordingProgress = new ProgressBar
            {
                Maximum = 69, Height = 4, Background = SoftSurfaceBrush, Foreground = AccentBrush,
                Margin = new Thickness(0, 0, 0, 20)
            };
            AutomationProperties.SetName(recordingProgress, "已录制事件");
            Grid.SetRow(recordingProgress, 2);
            body.Children.Add(recordingProgress);
            WrapPanel recordingActions = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right };
            Grid.SetRow(recordingActions, 3);
            body.Children.Add(recordingActions);
            List<AtkMouseStep> result = new List<AtkMouseStep>();
            HashSet<int> held = new HashSet<int>();
            System.Diagnostics.Stopwatch timer = System.Diagnostics.Stopwatch.StartNew();
            System.Diagnostics.Stopwatch duration = System.Diagnostics.Stopwatch.StartNew();
            System.Windows.Threading.DispatcherTimer deadline = new System.Windows.Threading.DispatcherTimer
                { Interval = TimeSpan.FromSeconds(1) };
            Button finish = Command("结束并替换", delegate
            {
                if (result.Count == 0) { hint.Text = "尚未录到输入事件"; return; }
                foreach (int key in held.OrderBy(k => k))
                    result.Add(new AtkMouseStep { Key = key, Down = false, Delay = 1 });
                held.Clear();
                dialog.DialogResult = true;
            });
            Button cancel = Command("取消", delegate { dialog.DialogResult = false; });
            cancel.Padding = finish.Padding = new Thickness(12, 6, 12, 6);
            cancel.FontSize = finish.FontSize = 12;
            finish.Margin = new Thickness(8, 0, 0, 0);
            recordingActions.Children.Add(cancel);
            recordingActions.Children.Add(finish);
            Action<F87MacroAction, string> capture = delegate(F87MacroAction action, string key)
            {
                bool down = action == F87MacroAction.KeyDown;
                int usage;
                try
                {
                    int mouse = F87MacroEvent.MouseButtons.IndexOf(key);
                    usage = mouse >= 0 ? 8192 + (1 << mouse) : F87ProWiredKeyAssignmentCodec.MacroUsage(key);
                    if (!AtkMouseProfile.SupportedKey(usage)) throw new NotSupportedException();
                }
                catch (Exception) { hint.Text = "此输入不在型号支持的宏事件范围内"; return; }
                if (down && (duration.ElapsedMilliseconds >= 600000 || result.Count + held.Count + 2 > 69))
                    { hint.Text = "已达到录制上限，请结束录制"; return; }
                if (!(down ? held.Add(usage) : held.Remove(usage))) return;
                if (result.Count > 0) result.Last().Delay = (int)Math.Max(1, Math.Min(65535, timer.ElapsedMilliseconds));
                timer.Restart();
                result.Add(new AtkMouseStep { Key = usage, Down = down, Delay = 50 });
                recordingProgress.Value = result.Count;
                string label;
                hint.Text = "录制中  " + result.Count + " / 69    " +
                    (KeysByCode.TryGetValue(usage, out label) ? label : key) + (down ? " 按下" : " 释放");
            };
            GlobalKeyboardRecorder recorder = new GlobalKeyboardRecorder(capture, delegate(Exception error)
                { hint.Text = "录制错误：" + error.Message; });
            dialog.Loaded += delegate
            {
                DriverTheme.EnterDialog(body);
                try { recorder.Start(); deadline.Start(); }
                catch (Exception error) { hint.Text = error.Message; }
            };
            deadline.Tick += delegate
            {
                if (duration.ElapsedMilliseconds >= 600000)
                {
                    deadline.Stop();
                    try { recorder.Dispose(); }
                    catch (Exception error) { hint.Text = error.Message; return; }
                    hint.Text = "已达到 10 分钟上限，录制已停止";
                }
            };
            dialog.Closing += delegate(object sender, System.ComponentModel.CancelEventArgs e)
            {
                try { recorder.Dispose(); deadline.Stop(); }
                catch (Exception error) { e.Cancel = true; hint.Text = error.Message; }
            };
            try { return dialog.ShowDialog() == true ? result : null; }
            finally { deadline.Stop(); recorder.Dispose(); }
        }

        private StackPanel Page(string name)
        {
            StackPanel content = new StackPanel { Margin = new Thickness(16) };
            _tabs.Items.Add(new TabItem { Header = name, Padding = new Thickness(12, 8, 12, 8),
                Content = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = content } });
            return content;
        }

        private static TextBlock Label(string text)
        {
            return new TextBlock
            {
                Text = text,
                Foreground = TextBrush,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(5, 4, 5, 4),
                FontSize = 12
            };
        }

        private Button Command(string text, Action handler)
        {
            StackPanel content = new StackPanel { Orientation = Orientation.Horizontal };
            TextBlock icon = new TextBlock
            {
                Text = CommandGlyph(text),
                FontFamily = new FontFamily("Segoe MDL2 Assets"),
                FontSize = 14,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 7, 0)
            };
            content.Children.Add(icon);
            content.Children.Add(new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center });
            Button button = new Button
            {
                Content = content,
                Padding = new Thickness(3, 5, 3, 5),
                Margin = new Thickness(0),
                ToolTip = text,
                MinHeight = 30,
                FontSize = 10.5,
                FontWeight = FontWeights.Medium
            };
            if (text == "核对并应用")
            {
                button.Background = AccentBrush;
                button.Foreground = DriverTheme.OnAccent;
                button.BorderBrush = AccentBrush;
                DriverTheme.MarkPrimary(button);
            }
            button.Click += delegate
            {
                try { handler(); }
                catch (Exception error) { _status.Text = error.Message; }
            };
            return button;
        }

        private Button IconCommand(string text, Action handler)
        {
            Button button = DriverTheme.IconButton(CommandGlyph(text), text);
            button.Margin = new Thickness(2);
            button.Click += delegate
            {
                try { handler(); }
                catch (Exception error) { _status.Text = error.Message; }
            };
            return button;
        }

        private Button CommandMenu(string text, params MenuItem[] items)
        {
            StackPanel content = new StackPanel { Orientation = Orientation.Horizontal };
            content.Children.Add(new TextBlock
            {
                Text = text == "备份" ? "\uE8F1" : "\uE8E5",
                FontFamily = new FontFamily("Segoe MDL2 Assets"),
                FontSize = 14,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 4, 0)
            });
            content.Children.Add(new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center });
            content.Children.Add(new TextBlock
            {
                Text = "\uE70D",
                FontFamily = new FontFamily("Segoe MDL2 Assets"),
                FontSize = 9,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(4, 0, 0, 0)
            });
            ContextMenu menu = new ContextMenu
            {
                Placement = PlacementMode.Bottom,
                Background = SurfaceBrush,
                BorderBrush = InputBorderBrush,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(4)
            };
            Style sharedMenuStyle = Resources[typeof(ContextMenu)] as Style;
            Style sharedItemStyle = Resources[typeof(MenuItem)] as Style;
            if (sharedMenuStyle != null) menu.Style = sharedMenuStyle;
            if (sharedItemStyle != null) menu.Resources[typeof(MenuItem)] = sharedItemStyle;
            foreach (MenuItem item in items) menu.Items.Add(item);
            Button button = new Button
            {
                Content = content,
                Padding = new Thickness(3, 5, 3, 5),
                Margin = new Thickness(0),
                MinHeight = 30,
                FontSize = 10.5,
                FontWeight = FontWeights.Medium,
                ToolTip = text,
                ContextMenu = menu
            };
            button.Click += delegate
            {
                menu.PlacementTarget = button;
                menu.IsOpen = true;
            };
            return button;
        }

        private MenuItem MenuAction(string text, Action handler)
        {
            MenuItem item = new MenuItem { Header = text };
            item.Click += delegate
            {
                try { handler(); }
                catch (Exception error) { _status.Text = error.Message; }
            };
            return item;
        }

        private static string CommandGlyph(string text)
        {
            switch (text)
            {
                case "新建":
                case "新建宏":
                case "添加 DPI": return "\uE710";
                case "打开配置": return "\uE8E5";
                case "导入配置": return "\uE8E5";
                case "保存配置": return "\uE74E";
                case "对照原始备份": return "\uE8F1";
                case "从备份编辑": return "\uE8A5";
                case "载入设备": return "\uE72C";
                case "核对并应用": return "\uE73E";
                case "取消":
                case "取消操作": return "\uE711";
                case "读取设备宏快照": return "\uE72C";
                case "录制": return "\uE7C8";
                case "开始录制": return "\uE7C8";
                case "复制到空槽": return "\uE8C8";
                case "清空事件": return "\uE894";
                case "重置宏草稿": return "\uE777";
                case "保存宏草稿": return "\uE74E";
                case "追加事件": return "\uE710";
                case "编辑事件": return "\uE70F";
                case "删除事件": return "\uE74D";
                case "结束并替换": return "\uE73E";
                case "切换并载入": return "\uE8AB";
                default: return "\uE8D4";
            }
        }

        private static Brush Brush(string value)
        {
            SolidColorBrush brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(value));
            brush.Freeze();
            return brush;
        }

        private ComboBox Number(int[] values, int? selected, Action<int?> set)
        {
            ComboBox box = Choice(new[] { "保持原值" }.Concat(values.Select(n => n.ToString())).ToArray(),
                selected.HasValue ? Array.IndexOf(values, selected.Value) + 1 : 0);
            _update.Add(delegate { set(box.SelectedIndex == 0 ? (int?)null : values[box.SelectedIndex - 1]); });
            return box;
        }

        private UIElement NumberSegments(
            int[] values, int? selected, Action<int?> set, string[] display = null,
            Action<int?> selectionChanged = null, Func<int, Brush> selectedFill = null)
        {
            int current = selected.HasValue ? Math.Max(0, Array.IndexOf(values, selected.Value)) : 0;
            StackPanel group = new StackPanel();
            CheckBox preserve = new CheckBox
            {
                Content = "保持原值", IsChecked = !selected.HasValue,
                FontSize = 11, HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(0, 0, 0, 6), MinHeight = 20
            };
            UIElement segments = SegmentBar(display ?? values.Select(value => value.ToString()).ToArray(),
                current, delegate(int index)
                {
                    current = index;
                    if (selectionChanged != null && preserve.IsChecked != true)
                        selectionChanged(values[current]);
                }, null, selectedFill);
            Action refresh = delegate { segments.IsEnabled = preserve.IsChecked != true; };
            preserve.Checked += delegate
            {
                refresh();
                if (selectionChanged != null) selectionChanged(null);
            };
            preserve.Unchecked += delegate
            {
                refresh();
                if (selectionChanged != null) selectionChanged(values[current]);
            };
            group.Children.Add(preserve);
            group.Children.Add(segments);
            refresh();
            _update.Add(delegate { set(preserve.IsChecked == true ? (int?)null : values[current]); });
            return group;
        }

        private UIElement Toggle(bool? value, Action<bool?> set)
        {
            StackPanel row = new StackPanel { Orientation = Orientation.Horizontal };
            CheckBox preserve = new CheckBox
            {
                Content = "保持原值", IsChecked = !value.HasValue, FontSize = 11,
                Margin = new Thickness(0, 0, 12, 0), MinHeight = 20,
                VerticalAlignment = VerticalAlignment.Center
            };
            ToggleButton toggle = BinarySwitch(value.GetValueOrDefault(), "关闭 / 开启");
            Action refresh = delegate { toggle.IsEnabled = preserve.IsChecked != true; };
            preserve.Checked += delegate { refresh(); };
            preserve.Unchecked += delegate { refresh(); };
            row.Children.Add(preserve);
            row.Children.Add(toggle);
            refresh();
            _update.Add(delegate { set(preserve.IsChecked == true ? (bool?)null : toggle.IsChecked == true); });
            return row;
        }

        private UIElement OptionSegments(string[] labels, int selected, Action<int> set)
        {
            int current = selected;
            return SegmentBar(labels, selected, delegate(int index) { current = index; },
                delegate { set(current); });
        }

        private sealed class SegmentGrid : Grid
        {
            internal Action Arranged;

            protected override Size ArrangeOverride(Size size)
            {
                Size arranged = base.ArrangeOverride(size);
                // Reflow can move a button without changing its size.
                if (Arranged != null) Arranged();
                return arranged;
            }
        }

        private UIElement SegmentBar(string[] labels, int selected, Action<int> selectionChanged,
            Action capture = null, Func<int, Brush> selectedFill = null, List<Action> themeRefresh = null)
        {
            SegmentGrid panel = new SegmentGrid
            {
                Background = SoftSurfaceBrush,
                Margin = new Thickness(0, 0, 0, 2)
            };
            for (int i = 0; i < labels.Length; i++)
                panel.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            Button[] buttons = new Button[labels.Length];
            SolidColorBrush[] texts = new SolidColorBrush[labels.Length];
            int current = Math.Max(0, Math.Min(selected, labels.Length - 1));
            TranslateTransform position = new TranslateTransform();
            Border thumb = new Border
            {
                Width = 0, Height = 0, CornerRadius = new CornerRadius(4),
                RenderTransform = position, IsHitTestVisible = false
            };
            AutomationProperties.SetAutomationId(thumb, "AtkSegmentIndicator");
            DriverTheme.OwnMotionTarget(thumb, position);
            Canvas track = new Canvas { IsHitTestVisible = false, ClipToBounds = true };
            track.Children.Add(thumb);
            Panel.SetZIndex(track, -1);
            Grid.SetColumnSpan(track, labels.Length);
            Grid.SetRowSpan(track, labels.Length);
            Action<bool> move = delegate(bool animate)
            {
                Button target = buttons[current];
                if (target.ActualWidth <= 0 || target.ActualHeight <= 0) return;
                Point origin = target.TranslatePoint(new Point(), panel);
                if (thumb.Width == target.ActualWidth && thumb.Height == target.ActualHeight &&
                    (double)position.GetAnimationBaseValue(TranslateTransform.XProperty) == origin.X &&
                    (double)position.GetAnimationBaseValue(TranslateTransform.YProperty) == origin.Y) return;
                bool run = animate && thumb.IsVisible && thumb.Width > 0;
                thumb.Width = target.ActualWidth;
                thumb.Height = target.ActualHeight;
                DriverTheme.TransitionDouble(position, TranslateTransform.XProperty, origin.X, 300, run, false);
                DriverTheme.TransitionDouble(position, TranslateTransform.YProperty, origin.Y, 300, run, false);
            };
            Action refresh = delegate
            {
                thumb.Background = selectedFill == null ? AccentBrush : selectedFill(current);
                move(true);
                for (int i = 0; i < buttons.Length; i++)
                {
                    bool active = i == current;
                    AutomationProperties.SetItemStatus(buttons[i], active ? "selected" : "normal");
                    DriverTheme.TransitionColor(texts[i],
                        ((SolidColorBrush)(selectedFill != null ? TextBrush :
                            active ? DriverTheme.OnAccent : DriverTheme.HoverText)).Color, 300, panel.IsVisible);
                }
            };
            for (int i = 0; i < labels.Length; i++)
            {
                int index = i;
                texts[i] = new SolidColorBrush(((SolidColorBrush)TextBrush).Color);
                buttons[i] = new Button
                {
                    Content = new TextBlock
                    {
                        Text = labels[i], TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center,
                        VerticalAlignment = VerticalAlignment.Center
                    },
                    Background = Brushes.Transparent, Foreground = texts[i], BorderBrush = Brushes.Transparent,
                    MinHeight = 34, Margin = new Thickness(1), Padding = new Thickness(4, 5, 4, 5),
                    FontSize = 11, ToolTip = labels[i], BorderThickness = new Thickness(0),
                    HorizontalContentAlignment = HorizontalAlignment.Center,
                    VerticalContentAlignment = VerticalAlignment.Center, FocusVisualStyle = null
                };
                AutomationProperties.SetName(buttons[i], labels[i]);
                DriverTheme.OwnMotionTarget(buttons[i], texts[i]);
                ControlTemplate segmentTemplate = new ControlTemplate(typeof(Button));
                FrameworkElementFactory frame = new FrameworkElementFactory(typeof(Border));
                frame.Name = "SegmentFocus";
                frame.SetValue(Border.BorderBrushProperty, Brushes.Transparent);
                frame.SetValue(Border.BorderThicknessProperty, new Thickness(1));
                frame.SetValue(Border.CornerRadiusProperty, new CornerRadius(6));
                frame.SetValue(FrameworkElement.MarginProperty, new Thickness(-2));
                FrameworkElementFactory chrome = new FrameworkElementFactory(typeof(Border));
                chrome.Name = "SegmentChrome";
                chrome.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
                chrome.SetValue(Border.BorderBrushProperty, Brushes.Transparent);
                chrome.SetValue(Border.BorderThicknessProperty, new Thickness(1));
                chrome.SetValue(Border.CornerRadiusProperty, new CornerRadius(4));
                chrome.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Control.PaddingProperty));
                FrameworkElementFactory content = new FrameworkElementFactory(typeof(ContentPresenter));
                content.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
                content.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
                chrome.AppendChild(content);
                frame.AppendChild(chrome);
                segmentTemplate.VisualTree = frame;
                Trigger hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
                hover.Setters.Add(new Setter(Border.BorderBrushProperty, InputBorderBrush, "SegmentChrome"));
                segmentTemplate.Triggers.Add(hover);
                Trigger pressed = new Trigger { Property = ButtonBase.IsPressedProperty, Value = true };
                pressed.Setters.Add(new Setter(UIElement.OpacityProperty, 0.8, "SegmentChrome"));
                segmentTemplate.Triggers.Add(pressed);
                Trigger focus = new Trigger { Property = UIElement.IsKeyboardFocusedProperty, Value = true };
                focus.Setters.Add(new Setter(Border.BorderBrushProperty, AccentBrush, "SegmentFocus"));
                segmentTemplate.Triggers.Add(focus);
                Trigger disabled = new Trigger { Property = UIElement.IsEnabledProperty, Value = false };
                disabled.Setters.Add(new Setter(UIElement.OpacityProperty, 0.48));
                disabled.Setters.Add(new Setter(Border.BorderBrushProperty, Brushes.Transparent, "SegmentChrome"));
                disabled.Setters.Add(new Setter(Border.BorderBrushProperty, Brushes.Transparent, "SegmentFocus"));
                disabled.Setters.Add(new Setter(FrameworkElement.CursorProperty, Cursors.Arrow));
                segmentTemplate.Triggers.Add(disabled);
                buttons[i].Template = segmentTemplate;
                buttons[i].Click += delegate
                {
                    current = index;
                    refresh();
                    if (selectionChanged != null) selectionChanged(index);
                };
                Grid.SetColumn(buttons[i], i);
                panel.Children.Add(buttons[i]);
            }
            panel.Children.Add(track);
            panel.Arranged = delegate { move(false); };
            panel.IsEnabledChanged += delegate { thumb.Opacity = panel.IsEnabled ? 1 : .2; };
            panel.SizeChanged += delegate
            {
                int columns = Math.Min(labels.Length, Math.Max(1, (int)(panel.ActualWidth / 64)));
                if (panel.ColumnDefinitions.Count == columns) return;
                panel.ColumnDefinitions.Clear();
                panel.RowDefinitions.Clear();
                for (int i = 0; i < columns; i++)
                    panel.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                for (int i = 0; i < (labels.Length + columns - 1) / columns; i++)
                    panel.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                for (int i = 0; i < buttons.Length; i++)
                {
                    Grid.SetRow(buttons[i], i / columns);
                    Grid.SetColumn(buttons[i], i % columns);
                }
            };
            (themeRefresh ?? _themeRefresh).Add(refresh);
            refresh();
            if (capture != null) _update.Add(delegate { capture(); });
            return panel;
        }

        private static ComboBox Choice(string[] items, int selected)
        {
            return new ComboBox { Width = 144, Height = 32, Margin = new Thickness(4, 2, 8, 2), Padding = new Thickness(6),
                ItemsSource = items, SelectedIndex = selected };
        }

        private static ComboBox KeyPicker(int selected)
        {
            DataTemplate label = new DataTemplate();
            FrameworkElementFactory text = new FrameworkElementFactory(typeof(TextBlock));
            text.SetBinding(TextBlock.TextProperty, new Binding("Value"));
            text.SetValue(TextBlock.TextTrimmingProperty, TextTrimming.CharacterEllipsis);
            label.VisualTree = text;
            return new ComboBox { Width = 118, Height = 32, Padding = new Thickness(6), Margin = new Thickness(4, 2, 8, 2),
                ItemTemplate = label, SelectedValuePath = "Key", ItemsSource = KeysByCode, SelectedValue = selected };
        }

        private static Dictionary<int, string> BuildKeys()
        {
            Dictionary<int, string> keys = new Dictionary<int, string> { { 0, "未选择" } };
            string[] modifiers = { "左 Ctrl", "左 Shift", "左 Alt", "左 Win", "右 Ctrl", "右 Shift", "右 Alt", "右 Win" };
            for (int i = 0; i < 8; i++) keys.Add(0xE0 + i, modifiers[i]);
            for (int i = 0; i < 26; i++) keys.Add(4 + i, ((char)('A' + i)).ToString());
            for (int i = 0; i < 10; i++) keys.Add(30 + i, ((i + 1) % 10).ToString());
            string[] labels = { "Enter", "Esc", "退格", "Tab", "空格", "-", "=", "[", "]", "\\", "#", ";", "'", "`",
                ",", ".", "/", "大写锁定", "F1", "F2", "F3", "F4", "F5", "F6", "F7", "F8", "F9", "F10", "F11", "F12",
                "屏幕截图", "滚动锁定", "暂停", "Insert", "Home", "Page Up", "Delete", "End", "Page Down", "右", "左", "下", "上" };
            for (int i = 0; i < labels.Length; i++) keys.Add(40 + i, labels[i]);
            int[] media = { 0x6F, 0x70, 0x183, 0xB7, 0xCD, 0xB6, 0xB5, 0xE2, 0xE9, 0xEA,
                0x18A, 0x223, 0x221, 0x227, 0x22A, 0x226, 0x225, 0x224, 0x192, 0x194 };
            string[] names = { "亮度提高", "亮度降低", "媒体播放器", "停止", "播放暂停", "上一首", "下一首", "静音",
                "音量提高", "音量降低", "邮件", "主页", "搜索", "刷新", "收藏", "停止加载", "网页前进", "网页后退", "计算器", "此电脑" };
            for (int i = 0; i < media.Length; i++) keys.Add(4096 + media[i], names[i]);
            string[] mouse = { "鼠标左键", "鼠标右键", "鼠标中键", "鼠标侧键 1", "鼠标侧键 2" };
            for (int i = 0; i < mouse.Length; i++) keys.Add(8192 + (1 << i), mouse[i]);
            return keys;
        }
    }
}
