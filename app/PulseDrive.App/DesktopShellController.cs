using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using PulseDrive.Core.Devices;

namespace PulseDrive.App
{
    internal sealed class DesktopShellController : IDisposable
    {
        private const int TrayCallbackMessage = 0x8000 + 0x41;
        private const int CommandShow = 1001;
        private const int CommandTopmost = 1002;
        private const int CommandExit = 1003;
        private const int CommandBatteryAutoRefresh = 1004;
        private static readonly int TaskbarCreatedMessage =
            RegisterWindowMessage("TaskbarCreated");
        private const uint NotifyAdd = 0x00000000;
        private const uint NotifyModify = 0x00000001;
        private const uint NotifyDelete = 0x00000002;
        private const uint NotifySetVersion = 0x00000004;
        private const uint NotifyMessage = 0x00000001;
        private const uint NotifyIcon = 0x00000002;
        private const uint NotifyTip = 0x00000004;
        private const uint MenuString = 0x00000000;
        private const uint MenuGray = 0x00000001;
        private const uint MenuSeparator = 0x00000800;
        private const uint MenuChecked = 0x00000008;
        private const uint TrackRightButton = 0x00000002;
        private const uint TrackReturnCommand = 0x00000100;
        private const uint MouseLeftButtonDoubleClick = 0x0203;
        private const uint MouseRightButtonUp = 0x0205;
        private const uint ContextMenuMessage = 0x007B;
        private const uint NotifyIconVersion = 0x00000000;

        private readonly Window _window;
        private HwndSource _source;
        private IntPtr _windowHandle;
        private bool _iconAdded;
        private bool _disposed;
        private bool _batteryAutoRefreshEnabled = true;
        private BatteryObservation _mouseObservation;
        private BatteryObservation _keyboardObservation;

        public DesktopShellController(Window window)
        {
            if (window == null)
            {
                throw new ArgumentNullException("window");
            }

            _window = window;
            _window.SourceInitialized += OnSourceInitialized;
            _window.Closed += OnWindowClosed;
        }

        public event Action<bool> TopmostChanged;
        public event Action<bool> BatteryAutoRefreshChanged;
        public event Action ExitRequested;

        public bool BatteryAutoRefreshEnabled
        {
            get { return _batteryAutoRefreshEnabled; }
        }

        public void SetBatteryAutoRefreshEnabled(bool enabled)
        {
            if (_batteryAutoRefreshEnabled == enabled)
            {
                return;
            }

            _batteryAutoRefreshEnabled = enabled;
            Action<bool> handler = BatteryAutoRefreshChanged;
            if (handler != null)
            {
                handler(_batteryAutoRefreshEnabled);
            }
        }

        public bool IsAvailable
        {
            get { return _iconAdded; }
        }

        public void UpdateBattery(
            BatteryObservation mouseObservation,
            BatteryObservation keyboardObservation)
        {
            _mouseObservation = mouseObservation;
            _keyboardObservation = keyboardObservation;
            UpdateTooltip();
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _window.SourceInitialized -= OnSourceInitialized;
            _window.Closed -= OnWindowClosed;
            if (_iconAdded)
            {
                NotifyIconData data = CreateNotifyIconData();
                Shell_NotifyIcon(NotifyDelete, ref data);
                _iconAdded = false;
            }
            if (_source != null)
            {
                _source.RemoveHook(WindowProcedure);
                _source = null;
            }
        }

        private void OnSourceInitialized(object sender, EventArgs eventArgs)
        {
            _windowHandle = new WindowInteropHelper(_window).Handle;
            if (_windowHandle == IntPtr.Zero)
            {
                return;
            }

            _source = HwndSource.FromHwnd(_windowHandle);
            if (_source == null)
            {
                return;
            }

            _source.AddHook(WindowProcedure);
            if (!AddIcon())
            {
                _source.RemoveHook(WindowProcedure);
                _source = null;
                return;
            }
        }

        private void OnWindowClosed(object sender, EventArgs eventArgs)
        {
            Dispose();
        }

        private IntPtr WindowProcedure(
            IntPtr windowHandle,
            int message,
            IntPtr wParam,
            IntPtr lParam,
            ref bool handled)
        {
            if (TaskbarCreatedMessage != 0 && message == TaskbarCreatedMessage)
            {
                _iconAdded = false;
                if (!AddIcon())
                {
                    _window.Dispatcher.BeginInvoke(
                        new Action(ShowWindow),
                        DispatcherPriority.Normal);
                }
                handled = true;
                return IntPtr.Zero;
            }

            if (message != TrayCallbackMessage)
            {
                return IntPtr.Zero;
            }

            uint notification = unchecked((uint)lParam.ToInt64());
            if (notification == MouseLeftButtonDoubleClick)
            {
                _window.Dispatcher.BeginInvoke(
                    new Action(ShowWindow),
                    DispatcherPriority.Normal);
                handled = true;
            }
            else if (notification == MouseRightButtonUp ||
                     notification == ContextMenuMessage)
            {
                ShowContextMenu();
                handled = true;
            }

            return IntPtr.Zero;
        }

        private bool AddIcon()
        {
            NotifyIconData data = CreateNotifyIconData();
            if (!Shell_NotifyIcon(NotifyAdd, ref data))
            {
                _iconAdded = false;
                return false;
            }

            _iconAdded = true;
            data = CreateNotifyIconData();
            data.Version = NotifyIconVersion;
            Shell_NotifyIcon(NotifySetVersion, ref data);
            UpdateTooltip();
            return true;
        }

        private void ShowContextMenu()
        {
            IntPtr menu = CreatePopupMenu();
            if (menu == IntPtr.Zero)
            {
                return;
            }

            try
            {
                AppendMenu(
                    menu,
                    MenuString | MenuGray,
                    UIntPtr.Zero,
                    "ATK / VXE R1 SE+： " + FormatMenuStatus(_mouseObservation));
                AppendMenu(
                    menu,
                    MenuString | MenuGray,
                    UIntPtr.Zero,
                    "狼蛛 AULA F87 Pro： " + FormatMenuStatus(_keyboardObservation));
                AppendMenu(menu, MenuSeparator, UIntPtr.Zero, null);
                AppendMenu(menu, MenuString, new UIntPtr(CommandShow), "显示 PulseDrive");
                AppendMenu(
                    menu,
                    MenuString | (_window.Topmost ? MenuChecked : 0),
                    new UIntPtr(CommandTopmost),
                    "置顶");
                AppendMenu(
                    menu,
                    MenuString | (_batteryAutoRefreshEnabled ? MenuChecked : 0),
                    new UIntPtr(CommandBatteryAutoRefresh),
                    "自动刷新电量（每 2 分钟）");
                AppendMenu(menu, MenuSeparator, UIntPtr.Zero, null);
                AppendMenu(menu, MenuString, new UIntPtr(CommandExit), "退出 PulseDrive");

                Point cursor;
                if (!GetCursorPos(out cursor))
                {
                    return;
                }

                SetForegroundWindow(_windowHandle);
                uint command = TrackPopupMenu(
                    menu,
                    TrackRightButton | TrackReturnCommand,
                    cursor.X,
                    cursor.Y,
                    0,
                    _windowHandle,
                    IntPtr.Zero);
                PostMessage(_windowHandle, 0, IntPtr.Zero, IntPtr.Zero);
                ExecuteCommand(command);
            }
            finally
            {
                DestroyMenu(menu);
            }
        }

        private void ExecuteCommand(uint command)
        {
            if (command == CommandShow)
            {
                _window.Dispatcher.BeginInvoke(
                    new Action(ShowWindow),
                    DispatcherPriority.Normal);
            }
            else if (command == CommandTopmost)
            {
                Action<bool> handler = TopmostChanged;
                if (handler != null)
                {
                    handler(!_window.Topmost);
                }
            }
            else if (command == CommandBatteryAutoRefresh)
            {
                SetBatteryAutoRefreshEnabled(!_batteryAutoRefreshEnabled);
            }
            else if (command == CommandExit)
            {
                Action handler = ExitRequested;
                if (handler != null)
                {
                    handler();
                }
            }
        }

        private void ShowWindow()
        {
            if (_window.WindowState == WindowState.Minimized)
            {
                _window.WindowState = WindowState.Normal;
            }
            _window.Show();
            _window.Activate();
        }

        private void UpdateTooltip()
        {
            if (!_iconAdded)
            {
                return;
            }

            NotifyIconData data = CreateNotifyIconData();
            data.Flags = NotifyTip;
            data.ToolTip = LimitToolTip(String.Format(
                "PulseDrive · 鼠标 {0} · 键盘 {1}",
                FormatCompact(_mouseObservation),
                FormatCompact(_keyboardObservation)));
            Shell_NotifyIcon(NotifyModify, ref data);
        }

        private static string FormatCompact(BatteryObservation observation)
        {
            if (observation == null || !observation.Percent.HasValue)
            {
                return "--";
            }

            string value = observation.Percent.Value + "%";
            if (observation.IsCharging == true)
            {
                value += "充电";
            }
            if (observation.Freshness == BatteryFreshness.Stale)
            {
                value += "旧";
            }
            return value;
        }

        private static string FormatMenuStatus(BatteryObservation observation)
        {
            if (observation == null || !observation.Percent.HasValue)
            {
                return "电量未知";
            }

            string value = observation.Percent.Value + "%";
            value += observation.Freshness == BatteryFreshness.Stale
                ? " · 上次读取"
                : " · 已更新";
            if (observation.IsCharging == true)
            {
                value += " · 充电中";
            }
            else if (observation.IsCharging == false)
            {
                value += " · 电池供电";
            }
            return value;
        }

        private static string LimitToolTip(string text)
        {
            return text.Length <= 127 ? text : text.Substring(0, 127);
        }

        private NotifyIconData CreateNotifyIconData()
        {
            return new NotifyIconData
            {
                Size = Marshal.SizeOf(typeof(NotifyIconData)),
                WindowHandle = _windowHandle,
                Id = 1,
                Flags = NotifyMessage | NotifyIcon | NotifyTip,
                CallbackMessage = TrayCallbackMessage,
                IconHandle = LoadIcon(IntPtr.Zero, new IntPtr(32512)),
                ToolTip = "PulseDrive · 电量未知",
                State = 0,
                StateMask = 0,
                Info = String.Empty,
                Version = 0,
                InfoTitle = String.Empty,
                InfoFlags = 0,
                ItemGuid = Guid.Empty,
                BalloonIcon = IntPtr.Zero
            };
        }

        private static void AppendMenu(
            IntPtr menu,
            uint flags,
            UIntPtr command,
            string text)
        {
            AppendMenuNative(menu, flags, command, text);
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct NotifyIconData
        {
            public int Size;
            public IntPtr WindowHandle;
            public uint Id;
            public uint Flags;
            public int CallbackMessage;
            public IntPtr IconHandle;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
            public string ToolTip;
            public uint State;
            public uint StateMask;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)]
            public string Info;
            public uint Version;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)]
            public string InfoTitle;
            public uint InfoFlags;
            public Guid ItemGuid;
            public IntPtr BalloonIcon;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct Point
        {
            public int X;
            public int Y;
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool Shell_NotifyIcon(uint message, ref NotifyIconData data);

        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern int RegisterWindowMessage(string message);

        [DllImport("user32.dll", EntryPoint = "LoadIconW", SetLastError = true)]
        private static extern IntPtr LoadIcon(IntPtr instance, IntPtr iconName);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetCursorPos(out Point point);

        [DllImport(
            "user32.dll",
            EntryPoint = "AppendMenuW",
            CharSet = CharSet.Unicode,
            SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool AppendMenuNative(
            IntPtr menu,
            uint flags,
            UIntPtr command,
            string text);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern IntPtr CreatePopupMenu();

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool DestroyMenu(IntPtr menu);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern uint TrackPopupMenu(
            IntPtr menu,
            uint flags,
            int x,
            int y,
            int reserved,
            IntPtr ownerWindow,
            IntPtr rectangle);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool SetForegroundWindow(IntPtr window);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool PostMessage(
            IntPtr window,
            uint message,
            IntPtr wParam,
            IntPtr lParam);
    }
}
