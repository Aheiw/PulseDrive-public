using System;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using PulseDrive.Core.Devices.Aula;
using PulseDrive.Core.Transport;

namespace PulseDrive.App
{
    internal sealed class F87MusicWindow : Window
    {
        private readonly ComboBox _mode = new ComboBox { ItemsSource = new[]
            { "音频轻舞 - 轻柔", "光彩夺目 - 摇滚", "云起雪飞 - 常规", "光场变化 - 人声",
                "溪水潺潺 - 常规", "百花争艳 - 激情", "珠落玉盘 - 摇滚", "彩云逐月 - 激情",
                "高山流水 - 激情", "飘雨如丝 - 常规", "跑马测试" }, SelectedIndex = 0 };
        private readonly ComboBox _color = new ComboBox { ItemsSource = new[] { "混色", "红", "橙", "黄", "绿", "青", "蓝", "紫", "白" },
            SelectedIndex = 0 };
        private readonly Slider _gain = new Slider { Maximum = 8, Value = 2 };
        private readonly Slider _smooth = new Slider { Maximum = .98, Value = .45 };
        private readonly ProgressBar _level = new ProgressBar { Maximum = 1, Height = 8 };
        private readonly TextBlock _status = new TextBlock { TextWrapping = TextWrapping.Wrap };
        private readonly Button _button = new Button { Content = "开始律动", Padding = new Thickness(8) };
        private readonly StackPanel _controls = new StackPanel();
        private CancellationTokenSource _stop;
        private bool _closing;

        public F87MusicWindow(F87BoardService service, HidEndpoint endpoint)
        {
            Title = "F87 Pro  ·  音乐律动";
            Width = 420;
            Height = Math.Min(526, SystemParameters.WorkArea.Height - 24);
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            StackPanel panel = new StackPanel { Margin = new Thickness(22) };
            Content = new ScrollViewer { Content = panel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
            panel.Children.Add(_controls);
            Add("模式", _mode);
            Add("颜色", _color);
            Add("增益", _gain);
            Add("平滑", _smooth);
            panel.Children.Add(_level);
            _button.Margin = new Thickness(0, 18, 0, 12);
            panel.Children.Add(_button);
            panel.Children.Add(_status);
            _status.Text = "默认播放设备  ·  23 频段官方律动";
            _button.Click += async delegate
            {
                if (_stop != null) { _stop.Cancel(); return; }
                if (endpoint == null) { _status.Text = "请通过 USB 连接一台 F87 Pro 并刷新。"; return; }
                _stop = new CancellationTokenSource();
                _controls.IsEnabled = false;
                _button.Content = "停止律动";
                DispatcherTimer timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(30) };
                try
                {
                    int[] colors = { 0, 0xFF1818, 0xFF6600, 0xFFDD00, 0x00FF44, 0x11CCFF, 0x2255FF, 0xAA22FF, 0xFFFFFF };
                    F87Music music = new F87Music(_mode.SelectedIndex + 1,
                        _color.SelectedIndex == 0 ? (int?)null : colors[_color.SelectedIndex], _gain.Value, _smooth.Value);
                    int windowFrames = Math.Max(1, Math.Min(12, 1 + (int)Math.Round(_smooth.Value * 10)));
                    F87OfficialSpectrumProcessor processor = new F87OfficialSpectrumProcessor(_gain.Value, windowFrames);
                    using (OutputMeter meter = new OutputMeter())
                    using (LoopbackSpectrumReader loopback = LoopbackSpectrumReader.TryCreate(processor))
                    {
                        double peak = 0;
                        int[] bands = new int[F87OfficialSpectrumProcessor.OfficialBandsHz.Length];
                        string audioError = null;
                        timer.Tick += delegate
                        {
                            try
                            {
                                double currentPeak = meter.Read();
                                Volatile.Write(ref peak, currentPeak);
                                _level.Value = currentPeak;
                                if (loopback != null)
                                {
                                    int[] next = loopback.ReadBands();
                                    Volatile.Write(ref bands, next);
                                }
                            }
                            catch (COMException error)
                            {
                                timer.Stop();
                                audioError = error.Message;
                                _stop.Cancel();
                            }
                        };
                        timer.Start();
                        _status.Text = "备份并核对配置后开始播放";
                        if (loopback != null)
                            await service.PlayMusicAsync(endpoint, music, () => Volatile.Read(ref bands), _stop.Token);
                        else
                            await service.PlayMusicAsync(endpoint, music, () => Volatile.Read(ref peak), _stop.Token);
                        _status.Text = audioError == null ? "已停止，板载配置核对一致" :
                            "播放设备不可用，板载配置已核对：" + audioError;
                    }
                }
                catch (OperationCanceledException) { _status.Text = "已取消"; }
                catch (Exception ex) { _status.Text = ex.Message; }
                finally
                {
                    timer.Stop();
                    _stop.Dispose();
                    _stop = null;
                    _controls.IsEnabled = true;
                    _button.Content = "开始律动";
                    _level.Value = 0;
                    if (_closing) Close();
                }
            };
            Closing += delegate(object sender, System.ComponentModel.CancelEventArgs args)
            {
                if (_stop == null) return;
                args.Cancel = _closing = true;
                _stop.Cancel();
            };
        }

        private void Add(string title, Control control)
        {
            _controls.Children.Add(new TextBlock { Text = title });
            control.Margin = new Thickness(0, 6, 0, 16);
            control.Padding = new Thickness(6);
            _controls.Children.Add(control);
        }

        // Read only the default render endpoint's amplitude, never microphone or PCM data saved to disk.
        private sealed class OutputMeter : IDisposable
        {
            [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
            private class DeviceEnumerator { }
            [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
            internal interface IDevices
            {
                void EnumAudioEndpoints(int flow, int mask, out IntPtr collection);
                void GetDefaultAudioEndpoint(int flow, int role, out IDevice device);
            }
            [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
            internal interface IDevice
            {
                void Activate(ref Guid iid, int context, IntPtr parameters, [MarshalAs(UnmanagedType.IUnknown)] out object result);
                void OpenPropertyStore(int access, out IntPtr store);
                void GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
            }
            [ComImport, Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
            private interface IMeter { void GetPeakValue(out float peak); }
            private readonly IDevices _devices;
            private readonly Stopwatch _poll = Stopwatch.StartNew();
            private IMeter _meter;
            private string _id;
            public OutputMeter()
            {
                _devices = (IDevices)new DeviceEnumerator();
                try { Refresh(); }
                catch { Marshal.ReleaseComObject(_devices); throw; }
            }
            private void Refresh()
            {
                IDevice output = null;
                try
                {
                    _devices.GetDefaultAudioEndpoint(0, 1, out output);
                    string id;
                    output.GetId(out id);
                    _poll.Restart();
                    if (_meter != null && id == _id) return;
                    object instance;
                    Guid iid = typeof(IMeter).GUID;
                    output.Activate(ref iid, 23, IntPtr.Zero, out instance);
                    if (_meter != null) Marshal.ReleaseComObject(_meter);
                    _meter = (IMeter)instance;
                    _id = id;
                }
                finally
                {
                    if (output != null) Marshal.ReleaseComObject(output);
                }
            }
            public double Read()
            {
                if (_poll.ElapsedMilliseconds >= 1000) Refresh();
                float result;
                _meter.GetPeakValue(out result);
                return result;
            }
            public void Dispose()
            {
                if (_meter != null) { Marshal.ReleaseComObject(_meter); _meter = null; }
                Marshal.ReleaseComObject(_devices);
            }
        }

        private sealed class LoopbackSpectrumReader : IDisposable
        {
            [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
            private class DeviceEnumerator { }
            [ComImport, Guid("1CB9AD4C-DBFA-4C32-B178-C2F568A703B2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
            private interface IAudioClient
            {
                void Initialize(int shareMode, int streamFlags, long hnsBufferDuration, long hnsPeriodicity, IntPtr format, IntPtr audioSessionGuid);
                void GetBufferSize(out uint numBufferFrames);
                void GetStreamLatency(out long phnsLatency);
                void GetCurrentPadding(out uint numPaddingFrames);
                int IsFormatSupported(int shareMode, IntPtr format, out IntPtr closestMatch);
                void GetMixFormat(out IntPtr deviceFormat);
                void GetDevicePeriod(out long defaultDevicePeriod, out long minimumDevicePeriod);
                void Start();
                void Stop();
                void Reset();
                void SetEventHandle(IntPtr eventHandle);
                void GetService(ref Guid riid, [MarshalAs(UnmanagedType.IUnknown)] out object service);
            }
            [ComImport, Guid("C8ADBD64-E71E-48A0-A4DE-185C395CD317"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
            private interface IAudioCaptureClient
            {
                void GetBuffer(out IntPtr data, out uint numFramesToRead, out uint flags, out ulong devicePosition, out ulong qpcPosition);
                void ReleaseBuffer(uint numFramesRead);
                void GetNextPacketSize(out uint numFramesInNextPacket);
            }

            private readonly F87OfficialSpectrumProcessor _processor;
            private readonly IAudioClient _client;
            private readonly IAudioCaptureClient _capture;
            private readonly int _channels;
            private readonly int _sampleRate;
            private readonly int _bitsPerSample;
            private readonly float[] _scratch = new float[4096 * 2];
            private int[] _lastBands = new int[F87OfficialSpectrumProcessor.OfficialBandsHz.Length];

            private LoopbackSpectrumReader(
                F87OfficialSpectrumProcessor processor,
                IAudioClient client,
                IAudioCaptureClient capture,
                int channels,
                int sampleRate,
                int bitsPerSample)
            {
                _processor = processor;
                _client = client;
                _capture = capture;
                _channels = channels;
                _sampleRate = sampleRate;
                _bitsPerSample = bitsPerSample;
            }

            public static LoopbackSpectrumReader TryCreate(F87OfficialSpectrumProcessor processor)
            {
                OutputMeter.IDevices devices = null;
                OutputMeter.IDevice output = null;
                IntPtr formatPtr = IntPtr.Zero;
                try
                {
                    devices = (OutputMeter.IDevices)new DeviceEnumerator();
                    devices.GetDefaultAudioEndpoint(0, 1, out output);
                    object clientObj;
                    Guid clientIid = typeof(IAudioClient).GUID;
                    output.Activate(ref clientIid, 23, IntPtr.Zero, out clientObj);
                    IAudioClient client = (IAudioClient)clientObj;
                    client.GetMixFormat(out formatPtr);
                    int channels = Marshal.ReadInt16(formatPtr, 2);
                    int sampleRate = Marshal.ReadInt32(formatPtr, 4);
                    int bitsPerSample = Marshal.ReadInt16(formatPtr, 14);
                    const int AudclntStreamFlagsLoopback = 0x00020000;
                    client.Initialize(0, AudclntStreamFlagsLoopback, 10000000, 0, formatPtr, IntPtr.Zero);
                    object captureObj;
                    Guid captureIid = typeof(IAudioCaptureClient).GUID;
                    client.GetService(ref captureIid, out captureObj);
                    IAudioCaptureClient capture = (IAudioCaptureClient)captureObj;
                    client.Start();
                    return new LoopbackSpectrumReader(processor, client, capture, channels, sampleRate, bitsPerSample);
                }
                catch
                {
                    return null;
                }
                finally
                {
                    if (formatPtr != IntPtr.Zero) Marshal.FreeCoTaskMem(formatPtr);
                    if (output != null) Marshal.ReleaseComObject(output);
                    if (devices != null) Marshal.ReleaseComObject(devices);
                }
            }

            public int[] ReadBands()
            {
                int totalSamples = 0;
                uint nextPacket;
                _capture.GetNextPacketSize(out nextPacket);
                while (nextPacket > 0)
                {
                    IntPtr data;
                    uint frames;
                    uint flags;
                    ulong devPos;
                    ulong qpcPos;
                    _capture.GetBuffer(out data, out frames, out flags, out devPos, out qpcPos);
                    try
                    {
                        bool silent = (flags & 0x2) != 0;
                        int count = (int)frames * _channels;
                        if (!silent && _bitsPerSample == 32 && count > 0)
                        {
                            int copy = Math.Min(count, _scratch.Length);
                            Marshal.Copy(data, _scratch, 0, copy);
                            totalSamples = copy;
                        }
                    }
                    finally
                    {
                        _capture.ReleaseBuffer(frames);
                    }
                    _capture.GetNextPacketSize(out nextPacket);
                }
                if (totalSamples > 0)
                    _lastBands = _processor.ProcessPcmFloat(_scratch, totalSamples, _channels, _sampleRate);
                return _lastBands;
            }

            public void Dispose()
            {
                try { _client.Stop(); } catch { }
                if (_capture != null) Marshal.ReleaseComObject(_capture);
                if (_client != null) Marshal.ReleaseComObject(_client);
            }
        }
    }
}
