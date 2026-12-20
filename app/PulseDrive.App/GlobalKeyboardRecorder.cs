using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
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
        private readonly Action<int> _onWheel;
        private readonly HookProcedure _hookProcedure;
        private readonly HookProcedure _mouseProcedure;
        private readonly int _currentProcessId;
        private readonly F87MacroRecordingKeyState _keyState =
            new F87MacroRecordingKeyState();
        private IntPtr _hook;
        private IntPtr _mouseHook;
        private int _wheelRemainder;
        private bool _captureEnabled;
        private bool _disposed;

        public GlobalKeyboardRecorder(
            Action<F87MacroAction, string> onKeyEvent,
            Action<Exception> onError)
            : this(onKeyEvent, onError, null) { }

        public GlobalKeyboardRecorder(
            Action<F87MacroAction, string> onKeyEvent,
            Action<Exception> onError,
            Action<int> onWheel)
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
            _onWheel = onWheel;
            _hookProcedure = HookCallback;
            _mouseProcedure = MouseCallback;
            _currentProcessId = Process.GetCurrentProcess().Id;
        }

        public void Start()
        {
            if (_disposed)
            {
                throw new ObjectDisposedException("GlobalKeyboardRecorder");
            }
            if (_captureEnabled) return;
            if (_hook != IntPtr.Zero || _mouseHook != IntPtr.Zero)
                throw new InvalidOperationException("上次输入录制尚未完整停止，请先停止录制。");

            IntPtr module = GetModuleHandle(null);
            try
            {
                _hook = SetWindowsHookEx(LowLevelKeyboardHook, _hookProcedure, module, 0);
                if (_hook == IntPtr.Zero)
                    throw new Win32Exception(Marshal.GetLastWin32Error(), "无法启动本机键盘录制。");
                _mouseHook = SetWindowsHookEx(14, _mouseProcedure, module, 0);
                if (_mouseHook == IntPtr.Zero)
                    throw new Win32Exception(Marshal.GetLastWin32Error(), "无法启动本机鼠标录制。");
                _captureEnabled = true;
            }
            catch (Exception startError)
            {
                try { Dispose(); }
                catch (Exception stopError) { throw new AggregateException(startError, stopError); }
                throw;
            }
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }
            _captureEnabled = false;
            List<Exception> errors = new List<Exception>();
            try { StopHook(ref _mouseHook); } catch (Exception error) { errors.Add(error); }
            try { StopHook(ref _hook); } catch (Exception error) { errors.Add(error); }
            GC.KeepAlive(_hookProcedure);
            GC.KeepAlive(_mouseProcedure);
            if (errors.Count > 0)
                throw new AggregateException("无法完整停止本机输入录制，请重试停止。", errors);
            _disposed = true;
        }

        private static void StopHook(ref IntPtr hook)
        {
            if (hook == IntPtr.Zero) return;
            if (!UnhookWindowsHookEx(hook))
                throw new Win32Exception(Marshal.GetLastWin32Error(), "无法停止本机输入录制。");
            hook = IntPtr.Zero;
        }

        private IntPtr HookCallback(int code, IntPtr message, IntPtr data)
        {
            if (_captureEnabled && code >= 0 && data != IntPtr.Zero)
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
                            string key = GetMacroKey((int)keyboardEvent.VirtualKey, keyboardEvent.ScanCode, keyboardEvent.Flags);
                            IList<F87MacroKeyTransition> transitions = _keyState.Process(
                                !IsPulseDriveForeground(),
                                GetPhysicalKey(keyboardEvent.VirtualKey, keyboardEvent.ScanCode, keyboardEvent.Flags),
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

        private IntPtr MouseCallback(int code, IntPtr message, IntPtr data)
        {
            if (_captureEnabled && code >= 0 && data != IntPtr.Zero)
            {
                try
                {
                    MouseEvent input = (MouseEvent)Marshal.PtrToStructure(data, typeof(MouseEvent));
                    if ((input.Flags & 3) == 0)
                    {
                        bool capture = !IsPulseDriveForeground();
                        uint messageId = unchecked((uint)message.ToInt64());
                        if (messageId == 0x20A)
                        {
                            if (capture && _onWheel != null)
                            {
                                _wheelRemainder += unchecked((short)(input.Data >> 16));
                                int steps = _wheelRemainder / 120;
                                _wheelRemainder %= 120;
                                while (steps != 0)
                                {
                                    int part = Math.Max(-127, Math.Min(127, steps));
                                    _onWheel(part);
                                    steps -= part;
                                }
                            }
                            else
                            {
                                _wheelRemainder = 0;
                                ReleaseIfNotCapturing(capture);
                            }
                            return CallNextHookEx(_mouseHook, code, message, data);
                        }

                        F87MacroAction action;
                        int button;
                        if (TryGetMouseAction(messageId, input.Data, out action, out button))
                        {
                            foreach (F87MacroKeyTransition item in _keyState.Process(capture,
                                (uint)(0x20000 + button), action, F87MacroEvent.MouseButtons[button]))
                                _onKeyEvent(item.Action, item.Key);
                        }
                        else ReleaseIfNotCapturing(capture);
                    }
                }
                catch (Exception error)
                {
                    try { _onError(error); } catch { }
                }
            }
            return CallNextHookEx(_mouseHook, code, message, data);
        }

        private void ReleaseIfNotCapturing(bool capture)
        {
            if (capture) return;
            foreach (F87MacroKeyTransition item in _keyState.Process(false, UInt32.MaxValue,
                F87MacroAction.KeyUp, null))
                _onKeyEvent(item.Action, item.Key);
        }

        private static bool TryGetMouseAction(uint message, uint data, out F87MacroAction action, out int button)
        {
            action = F87MacroAction.KeyUp;
            button = 0;
            switch (message)
            {
                case 0x201: action = F87MacroAction.KeyDown; return true;
                case 0x202: return true;
                case 0x204: button = 1; action = F87MacroAction.KeyDown; return true;
                case 0x205: button = 1; return true;
                case 0x207: button = 2; action = F87MacroAction.KeyDown; return true;
                case 0x208: button = 2; return true;
                case 0x20B:
                case 0x20C:
                    uint side = data >> 16;
                    if (side != 1 && side != 2) return false;
                    button = (int)side + 2;
                    action = message == 0x20B ? F87MacroAction.KeyDown : F87MacroAction.KeyUp;
                    return true;
                default: return false;
            }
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

        private static uint GetPhysicalKey(uint virtualKey, uint scanCode, uint flags)
        {
            return virtualKey | ((scanCode & 0xFF) << 8) | ((flags & 1) << 16);
        }

        private static string GetMacroKey(int virtualKey, uint scanCode, uint flags)
        {
            if (virtualKey >= 0x41 && virtualKey <= 0x5A) return ((char)virtualKey).ToString();
            if (virtualKey >= 0x30 && virtualKey <= 0x39) return (virtualKey - 0x30).ToString();
            if (virtualKey >= 0x70 && virtualKey <= 0x87) return "F" + (virtualKey - 0x6F);
            if (virtualKey >= 0x60 && virtualKey <= 0x69) return "Num" + (virtualKey - 0x60);
            switch (virtualKey)
            {
                case 8: return "Backspace";
                case 9: return "Tab";
                case 13: return (flags & 1) != 0 ? "NumEnter" : "Enter";
                case 16: return scanCode == 0x36 ? "RShift" : "LShift";
                case 17: return (flags & 1) != 0 ? "RCtrl" : "LCtrl";
                case 18: return (flags & 1) != 0 ? "RAlt" : "LAlt";
                case 19: return "Pause";
                case 20: return "CapsLock";
                case 27: return "Escape";
                case 32: return "Space";
                case 33: return "PageUp";
                case 34: return "PageDown";
                case 35: return "End";
                case 36: return "Home";
                case 37: return "Left";
                case 38: return "Up";
                case 39: return "Right";
                case 40: return "Down";
                case 44: return "PrintScreen";
                case 45: return "Insert";
                case 46: return "Delete";
                case 91: return "LWin";
                case 92: return "RWin";
                case 93: return "Application";
                case 106: return "NumMultiply";
                case 107: return "NumPlus";
                case 108: return "NumComma";
                case 109: return "NumMinus";
                case 110: return "NumDecimal";
                case 111: return "NumDivide";
                case 144: return "NumLock";
                case 145: return "ScrollLock";
                case 160: return "LShift";
                case 161: return "RShift";
                case 162: return "LCtrl";
                case 163: return "RCtrl";
                case 164: return "LAlt";
                case 165: return "RAlt";
                case 186: return "Semicolon";
                case 187: return "Equal";
                case 188: return "Comma";
                case 189: return "Minus";
                case 190: return "Period";
                case 191: return "Slash";
                case 192: return "Grave";
                case 219: return "LeftBracket";
                case 220: return "Backslash";
                case 221: return "RightBracket";
                case 222: return "Quote";
                case 223: return "Hash";
                case 226: return "BackslashIso";
                default: return null;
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

        [StructLayout(LayoutKind.Sequential)]
        private struct MouseEvent
        {
            public int X, Y;
            public uint Data, Flags, Time;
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
