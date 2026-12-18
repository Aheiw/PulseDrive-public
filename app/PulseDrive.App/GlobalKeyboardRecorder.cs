using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Input;
using PulseDrive.Core.Profiles;

namespace PulseDrive.App
{
    internal sealed class GlobalKeyboardRecorder : IDisposable
    {
        private const int LowLevelKeyboardHook = 13;
        private const int KeyDownMessage = 0x0100;
        private const int KeyUpMessage = 0x0101;
        private const int SystemKeyDownMessage = 0x0104;
        private const int SystemKeyUpMessage = 0x0105;
        private const uint InjectedFlag = 0x10;
        private const uint LowerIntegrityInjectedFlag = 0x02;

        private readonly Action<F87MacroAction, string> _onKeyEvent;
        private readonly Action<Exception> _onError;
        private readonly HookProcedure _hookProcedure;
        private readonly int _currentProcessId;
        private readonly F87MacroRecordingKeyState _keyState =
            new F87MacroRecordingKeyState();
        private IntPtr _hook;
        private bool _disposed;

        public GlobalKeyboardRecorder(
            Action<F87MacroAction, string> onKeyEvent,
            Action<Exception> onError)
        {
            if (onKeyEvent == null)
            {
                throw new ArgumentNullException("onKeyEvent");
            }
            if (onError == null)
            {
                throw new ArgumentNullException("onError");
            }

            _onKeyEvent = onKeyEvent;
            _onError = onError;
            _hookProcedure = HookCallback;
            _currentProcessId = Process.GetCurrentProcess().Id;
        }

        public void Start()
        {
            if (_disposed)
            {
                throw new ObjectDisposedException("GlobalKeyboardRecorder");
            }
            if (_hook != IntPtr.Zero)
            {
                return;
            }

            IntPtr module = GetModuleHandle(null);
            _hook = SetWindowsHookEx(
                LowLevelKeyboardHook,
                _hookProcedure,
                module,
                0);
            if (_hook == IntPtr.Zero)
            {
                throw new Win32Exception(
                    Marshal.GetLastWin32Error(),
                    "无法启动本机键盘录制。");
            }
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }
            if (_hook == IntPtr.Zero)
            {
                _disposed = true;
                return;
            }

            IntPtr hook = _hook;
            if (!UnhookWindowsHookEx(hook))
            {
                throw new Win32Exception(
                    Marshal.GetLastWin32Error(),
                    "停止本机键盘录制时无法卸载键盘钩子。");
            }
            _hook = IntPtr.Zero;
            _disposed = true;
            GC.KeepAlive(_hookProcedure);
        }

        private IntPtr HookCallback(int code, IntPtr message, IntPtr data)
        {
            if (code >= 0 && data != IntPtr.Zero)
            {
                try
                {
                    uint messageId = unchecked((uint)message.ToInt64());
                    F87MacroAction action;
                    if (TryGetAction(messageId, out action))
                    {
                        KeyboardEvent keyboardEvent =
                            (KeyboardEvent)Marshal.PtrToStructure(
                                data,
                                typeof(KeyboardEvent));
                        if ((keyboardEvent.Flags &
                            (InjectedFlag | LowerIntegrityInjectedFlag)) == 0)
                        {
                            string key = GetMacroKey((int)keyboardEvent.VirtualKey);
                            IList<F87MacroKeyTransition> transitions = _keyState.Process(
                                !IsPulseDriveForeground(),
                                keyboardEvent.VirtualKey,
                                action,
                                key);
                            foreach (F87MacroKeyTransition transition in transitions)
                            {
                                _onKeyEvent(transition.Action, transition.Key);
                            }
                        }
                    }
                }
                catch (Exception error)
                {
                    try
                    {
                        _onError(error);
                    }
                    catch
                    {
                    }
                }
            }

            return CallNextHookEx(_hook, code, message, data);
        }

        private bool IsPulseDriveForeground()
        {
            IntPtr window = GetForegroundWindow();
            if (window == IntPtr.Zero)
            {
                return false;
            }

            uint processId;
            GetWindowThreadProcessId(window, out processId);
            return processId == (uint)_currentProcessId;
        }

        private static bool TryGetAction(uint message, out F87MacroAction action)
        {
            if (message == KeyDownMessage || message == SystemKeyDownMessage)
            {
                action = F87MacroAction.KeyDown;
                return true;
            }
            if (message == KeyUpMessage || message == SystemKeyUpMessage)
            {
                action = F87MacroAction.KeyUp;
                return true;
            }
            action = F87MacroAction.KeyDown;
            return false;
        }

        private static string GetMacroKey(int virtualKey)
        {
            Key key = KeyInterop.KeyFromVirtualKey(virtualKey);
            if (key >= Key.A && key <= Key.Z)
            {
                return key.ToString();
            }
            if (key >= Key.D0 && key <= Key.D9)
            {
                return ((int)key - (int)Key.D0).ToString();
            }
            if (key >= Key.F1 && key <= Key.F12)
            {
                return key.ToString();
            }

            switch (key)
            {
                case Key.LeftAlt:
                case Key.RightAlt:
                    return "Alt";
                case Key.LeftCtrl:
                case Key.RightCtrl:
                    return "Ctrl";
                case Key.LeftShift:
                case Key.RightShift:
                    return "Shift";
                case Key.Back:
                    return "Backspace";
                case Key.CapsLock:
                    return "CapsLock";
                case Key.Delete:
                    return "Delete";
                case Key.Down:
                    return "Down";
                case Key.End:
                    return "End";
                case Key.Enter:
                    return "Enter";
                case Key.Escape:
                    return "Escape";
                case Key.Home:
                    return "Home";
                case Key.Insert:
                    return "Insert";
                case Key.Left:
                    return "Left";
                case Key.PageDown:
                    return "PageDown";
                case Key.PageUp:
                    return "PageUp";
                case Key.Right:
                    return "Right";
                case Key.Space:
                    return "Space";
                case Key.Tab:
                    return "Tab";
                case Key.Up:
                    return "Up";
                default:
                    return null;
            }
        }

        private delegate IntPtr HookProcedure(int code, IntPtr message, IntPtr data);

        [StructLayout(LayoutKind.Sequential)]
        private struct KeyboardEvent
        {
            public uint VirtualKey;
            public uint ScanCode;
            public uint Flags;
            public uint Time;
            public UIntPtr ExtraInfo;
        }

        [DllImport("user32.dll", SetLastError = true)]
        private static extern IntPtr SetWindowsHookEx(
            int hookId,
            HookProcedure callback,
            IntPtr module,
            uint threadId);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool UnhookWindowsHookEx(IntPtr hook);

        [DllImport("user32.dll")]
        private static extern IntPtr CallNextHookEx(
            IntPtr hook,
            int code,
            IntPtr message,
            IntPtr data);

        [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        private static extern IntPtr GetModuleHandle(string moduleName);

        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(
            IntPtr window,
            out uint processId);
    }
}
