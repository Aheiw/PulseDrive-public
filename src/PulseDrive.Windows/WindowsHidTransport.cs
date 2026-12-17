using System;
using System.Collections.Concurrent;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32.SafeHandles;
using PulseDrive.Core.Transport;

namespace PulseDrive.Windows
{
    public sealed class WindowsHidTransport : IHidTransport
    {
        private const uint GenericRead = 0x80000000;
        private const uint GenericWrite = 0x40000000;
        private const uint ShareRead = 0x00000001;
        private const uint ShareWrite = 0x00000002;
        private const uint OpenExisting = 3;
        private const uint FileFlagOverlapped = 0x40000000;
        private const int ErrorIoPending = 997;
        private const int ErrorNotFound = 1168;
        private const uint WaitObject0 = 0;
        private const uint WaitTimeout = 258;
        private const int MaxTimeoutMilliseconds = Int32.MaxValue;

        private readonly WindowsHidEnumerator _enumerator = new WindowsHidEnumerator();
        private static readonly ConcurrentDictionary<string, SemaphoreSlim> EndpointGates =
            new ConcurrentDictionary<string, SemaphoreSlim>(StringComparer.OrdinalIgnoreCase);

        public Task<System.Collections.Generic.IList<HidEndpoint>> EnumerateAsync(
            CancellationToken cancellationToken)
        {
            return _enumerator.EnumerateAsync(cancellationToken);
        }

        public Task<byte[]> ExchangeAsync(
            HidEndpoint endpoint,
            byte[] request,
            TimeSpan timeout,
            CancellationToken cancellationToken)
        {
            if (endpoint == null)
            {
                throw new ArgumentNullException("endpoint");
            }
            if (request == null)
            {
                throw new ArgumentNullException("request");
            }
            if (endpoint.OutputReportLength <= 0 ||
                request.Length != endpoint.OutputReportLength)
            {
                throw new ArgumentException(
                    "The request length must match the endpoint output report length.",
                    "request");
            }
            if (endpoint.InputReportLength <= 0)
            {
                throw new ArgumentException(
                    "The endpoint must expose an input report.",
                    "endpoint");
            }
            if (timeout <= TimeSpan.Zero ||
                timeout.TotalMilliseconds > MaxTimeoutMilliseconds)
            {
                throw new ArgumentOutOfRangeException("timeout");
            }

            Stopwatch elapsed = Stopwatch.StartNew();
            return ExchangeCoreAsync(
                endpoint,
                (byte[])request.Clone(),
                timeout,
                elapsed,
                cancellationToken);
        }

        private async Task<byte[]> ExchangeCoreAsync(
            HidEndpoint endpoint,
            byte[] request,
            TimeSpan timeout,
            Stopwatch elapsed,
            CancellationToken cancellationToken)
        {
            SemaphoreSlim gate = EndpointGates.GetOrAdd(
                endpoint.DevicePath,
                delegate { return new SemaphoreSlim(1, 1); });
            TimeSpan remaining = Remaining(timeout, elapsed);
            if (remaining <= TimeSpan.Zero)
            {
                throw CreateTimeout(endpoint, "exchange queue");
            }

            bool acquired = await gate.WaitAsync(remaining, cancellationToken).ConfigureAwait(false);
            if (!acquired)
            {
                throw CreateTimeout(endpoint, "exchange queue");
            }

            CancellationTokenSource operationCancellation =
                CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            bool gateTransferred = false;
            try
            {
                remaining = Remaining(timeout, elapsed);
                if (remaining <= TimeSpan.Zero)
                {
                    throw CreateTimeout(endpoint, "exchange setup");
                }

                Task<byte[]> nativeTask = Task.Factory.StartNew(
                    delegate
                    {
                        return ExchangeNative(
                            endpoint,
                            request,
                            timeout,
                            elapsed,
                            operationCancellation.Token);
                    },
                    CancellationToken.None,
                    TaskCreationOptions.LongRunning,
                    TaskScheduler.Default);
                Task timeoutTask = Task.Delay(remaining);
                Task cancellationTask = cancellationToken.CanBeCanceled
                    ? Task.Delay(Timeout.Infinite, cancellationToken)
                    : Task.Delay(Timeout.Infinite);

                await Task.WhenAny(nativeTask, timeoutTask, cancellationTask).ConfigureAwait(false);
                if (nativeTask.IsCompleted)
                {
                    return await nativeTask.ConfigureAwait(false);
                }

                operationCancellation.Cancel();
                gateTransferred = true;
                Task releaseTask = nativeTask.ContinueWith(
                    delegate(Task<byte[]> completed)
                    {
                        try
                        {
                            if (completed.IsFaulted)
                            {
                                GC.KeepAlive(completed.Exception);
                            }
                        }
                        finally
                        {
                            operationCancellation.Dispose();
                            gate.Release();
                        }
                    },
                    CancellationToken.None,
                    TaskContinuationOptions.None,
                    TaskScheduler.Default);
                GC.KeepAlive(releaseTask);

                if (cancellationToken.IsCancellationRequested)
                {
                    throw new OperationCanceledException(cancellationToken);
                }

                throw CreateTimeout(endpoint, "exchange");
            }
            finally
            {
                if (!gateTransferred)
                {
                    operationCancellation.Dispose();
                    gate.Release();
                }
            }
        }

        private static byte[] ExchangeNative(
            HidEndpoint endpoint,
            byte[] request,
            TimeSpan timeout,
            Stopwatch elapsed,
            CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            using (SafeFileHandle readHandle = OpenHandle(endpoint, GenericRead, "input"))
            using (SafeFileHandle writeHandle = OpenHandle(endpoint, GenericWrite, "output"))
            {
                if (Remaining(timeout, elapsed) <= TimeSpan.Zero)
                {
                    throw CreateTimeout(endpoint, "exchange setup");
                }

                using (IoOperation read = new IoOperation(
                    readHandle,
                    new byte[endpoint.InputReportLength],
                    endpoint.DescriptorIdentity))
                using (IoOperation write = new IoOperation(
                    writeHandle,
                    request,
                    endpoint.DescriptorIdentity))
                {
                    // Arm input before output so a fast receiver response cannot be missed.
                    read.Start(false);
                    write.Start(true);
                    write.Wait(
                        elapsed,
                        timeout,
                        cancellationToken,
                        endpoint.DescriptorIdentity,
                        "output write");
                    read.Wait(
                        elapsed,
                        timeout,
                        cancellationToken,
                        endpoint.DescriptorIdentity,
                        "input response");

                    if (write.BytesTransferred != request.Length)
                    {
                        throw new System.IO.IOException(String.Format(
                            "HID interface {0} accepted {1} of {2} output bytes.",
                            endpoint.DescriptorIdentity,
                            write.BytesTransferred,
                            request.Length));
                    }
                    if (read.BytesTransferred != read.Buffer.Length)
                    {
                        throw new System.IO.InvalidDataException(String.Format(
                            "HID interface {0} returned {1} bytes; expected {2}.",
                            endpoint.DescriptorIdentity,
                            read.BytesTransferred,
                            read.Buffer.Length));
                    }

                    return read.Buffer;
                }
            }
        }

        private static TimeSpan Remaining(TimeSpan timeout, Stopwatch elapsed)
        {
            return timeout - elapsed.Elapsed;
        }

        private static TimeoutException CreateTimeout(HidEndpoint endpoint, string operation)
        {
            return new TimeoutException(String.Format(
                "HID {0} with interface {1} timed out.",
                operation,
                endpoint.DescriptorIdentity));
        }

        private static SafeFileHandle OpenHandle(
            HidEndpoint endpoint,
            uint desiredAccess,
            string direction)
        {
            SafeFileHandle handle = Native.CreateFile(
                endpoint.DevicePath,
                desiredAccess,
                ShareRead | ShareWrite,
                IntPtr.Zero,
                OpenExisting,
                FileFlagOverlapped,
                IntPtr.Zero);

            if (handle.IsInvalid)
            {
                int error = Marshal.GetLastWin32Error();
                handle.Dispose();
                throw new Win32Exception(
                    error,
                    String.Format(
                        "Opening HID {0} interface {1} failed.",
                        direction,
                        endpoint.DescriptorIdentity));
            }

            return handle;
        }

        private sealed class IoOperation : IDisposable
        {
            private readonly SafeFileHandle _device;
            private readonly EventWaitHandle _completedEvent;
            private readonly string _descriptorIdentity;
            private GCHandle _pinnedBuffer;
            private IntPtr _overlapped;
            private bool _pending;

            public IoOperation(
                SafeFileHandle device,
                byte[] buffer,
                string descriptorIdentity)
            {
                _device = device;
                Buffer = buffer;
                _descriptorIdentity = descriptorIdentity;
                _completedEvent = new EventWaitHandle(false, EventResetMode.ManualReset);
                _pinnedBuffer = GCHandle.Alloc(buffer, GCHandleType.Pinned);
                try
                {
                    _overlapped = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(Native.Overlapped)));
                    Native.Overlapped overlapped = new Native.Overlapped();
                    overlapped.EventHandle = _completedEvent.SafeWaitHandle.DangerousGetHandle();
                    Marshal.StructureToPtr(overlapped, _overlapped, false);
                }
                catch
                {
                    if (_pinnedBuffer.IsAllocated)
                    {
                        _pinnedBuffer.Free();
                    }
                    _completedEvent.Dispose();
                    throw;
                }
            }

            public byte[] Buffer { get; private set; }
            public uint BytesTransferred { get; private set; }

            public void Start(bool isWrite)
            {
                bool completed = isWrite
                    ? Native.WriteFile(
                        _device,
                        _pinnedBuffer.AddrOfPinnedObject(),
                        (uint)Buffer.Length,
                        IntPtr.Zero,
                        _overlapped)
                    : Native.ReadFile(
                        _device,
                        _pinnedBuffer.AddrOfPinnedObject(),
                        (uint)Buffer.Length,
                        IntPtr.Zero,
                        _overlapped);

                if (completed)
                {
                    Complete();
                    return;
                }

                int error = Marshal.GetLastWin32Error();
                if (error != ErrorIoPending)
                {
                    throw new Win32Exception(error, "Starting an overlapped HID operation failed.");
                }

                _pending = true;
            }

            public void Wait(
                Stopwatch elapsed,
                TimeSpan timeout,
                CancellationToken cancellationToken,
                string descriptorIdentity,
                string operation)
            {
                while (_pending)
                {
                    cancellationToken.ThrowIfCancellationRequested();

                    double remaining = timeout.TotalMilliseconds - elapsed.Elapsed.TotalMilliseconds;
                    if (remaining <= 0)
                    {
                        throw new TimeoutException(
                            String.Format(
                                "HID {0} with interface {1} timed out.",
                                operation,
                                descriptorIdentity));
                    }

                    uint interval = (uint)Math.Max(1, Math.Min(50, Math.Ceiling(remaining)));
                    uint result = Native.WaitForSingleObject(
                        _completedEvent.SafeWaitHandle.DangerousGetHandle(),
                        interval);
                    if (result == WaitTimeout)
                    {
                        continue;
                    }
                    if (result != WaitObject0)
                    {
                        throw new Win32Exception(
                            Marshal.GetLastWin32Error(),
                            "Waiting for an overlapped HID operation failed.");
                    }

                    Complete();
                }
            }

            public void Dispose()
            {
                if (_pending)
                {
                    CancelAndDrain();
                }

                if (_overlapped != IntPtr.Zero)
                {
                    Marshal.FreeHGlobal(_overlapped);
                    _overlapped = IntPtr.Zero;
                }
                if (_pinnedBuffer.IsAllocated)
                {
                    _pinnedBuffer.Free();
                }
                _completedEvent.Dispose();
            }

            private void CancelAndDrain()
            {
                if (!Native.CancelIoEx(_device, _overlapped))
                {
                    int error = Marshal.GetLastWin32Error();
                    if (error != ErrorNotFound)
                    {
                        Trace.TraceWarning(
                            "Canceling HID I/O for interface {0} failed (win32={1}); waiting for completion.",
                            _descriptorIdentity,
                            error);
                    }
                }

                uint transferred;
                // A failed result here is still terminal (for example, canceled or disconnected).
                Native.GetOverlappedResult(_device, _overlapped, out transferred, true);
                _pending = false;
            }

            private void Complete()
            {
                uint transferred;
                bool completed = Native.GetOverlappedResult(
                    _device,
                    _overlapped,
                    out transferred,
                    false);
                _pending = false;
                if (!completed)
                {
                    throw new Win32Exception(
                        Marshal.GetLastWin32Error(),
                        "Completing an overlapped HID operation failed.");
                }

                BytesTransferred = transferred;
            }
        }

        private static class Native
        {
            [StructLayout(LayoutKind.Sequential)]
            internal struct Overlapped
            {
                public IntPtr Internal;
                public IntPtr InternalHigh;
                public uint Offset;
                public uint OffsetHigh;
                public IntPtr EventHandle;
            }

            [DllImport(
                "kernel32.dll",
                CharSet = CharSet.Unicode,
                SetLastError = true)]
            internal static extern SafeFileHandle CreateFile(
                string fileName,
                uint desiredAccess,
                uint shareMode,
                IntPtr securityAttributes,
                uint creationDisposition,
                uint flagsAndAttributes,
                IntPtr templateFile);

            [DllImport("kernel32.dll", SetLastError = true)]
            [return: MarshalAs(UnmanagedType.Bool)]
            internal static extern bool ReadFile(
                SafeFileHandle file,
                IntPtr buffer,
                uint bytesToRead,
                IntPtr bytesRead,
                IntPtr overlapped);

            [DllImport("kernel32.dll", SetLastError = true)]
            [return: MarshalAs(UnmanagedType.Bool)]
            internal static extern bool WriteFile(
                SafeFileHandle file,
                IntPtr buffer,
                uint bytesToWrite,
                IntPtr bytesWritten,
                IntPtr overlapped);

            [DllImport("kernel32.dll", SetLastError = true)]
            [return: MarshalAs(UnmanagedType.Bool)]
            internal static extern bool GetOverlappedResult(
                SafeFileHandle file,
                IntPtr overlapped,
                out uint bytesTransferred,
                [MarshalAs(UnmanagedType.Bool)] bool wait);

            [DllImport("kernel32.dll", SetLastError = true)]
            [return: MarshalAs(UnmanagedType.Bool)]
            internal static extern bool CancelIoEx(
                SafeFileHandle file,
                IntPtr overlapped);

            [DllImport("kernel32.dll", SetLastError = true)]
            internal static extern uint WaitForSingleObject(IntPtr handle, uint milliseconds);
        }
    }
}
