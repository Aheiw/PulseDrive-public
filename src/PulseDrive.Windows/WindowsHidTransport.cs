using System;
using System.Collections.Concurrent;
using System.ComponentModel;
using System.Diagnostics;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32.SafeHandles;
using PulseDrive.Core.Transport;

namespace PulseDrive.Windows
{
    public sealed class WindowsHidTransport : IHidTransport, IHidFeatureReportTransport,
        IFilteredHidTransport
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
        private const int MaxResponseCount = 64;
        private const uint BoundedCleanupWaitMilliseconds = 250;

        private readonly WindowsHidEnumerator _enumerator = new WindowsHidEnumerator();
        private readonly IWindowsHidFeatureReportNative _featureReportNative;
        private static readonly ConcurrentDictionary<string, SemaphoreSlim> EndpointGates =
            new ConcurrentDictionary<string, SemaphoreSlim>(StringComparer.OrdinalIgnoreCase);

        public WindowsHidTransport()
            : this(new WindowsHidFeatureReportNative())
        {
        }

        internal WindowsHidTransport(IWindowsHidFeatureReportNative featureReportNative)
        {
            if (featureReportNative == null)
            {
                throw new ArgumentNullException("featureReportNative");
            }

            _featureReportNative = featureReportNative;
        }

        public Task<System.Collections.Generic.IList<HidEndpoint>> EnumerateAsync(
            CancellationToken cancellationToken)
        {
            return _enumerator.EnumerateAsync(cancellationToken);
        }

        public Task<byte[]> GetFeatureReportAsync(
            HidEndpoint endpoint,
            byte reportId,
            TimeSpan timeout,
            CancellationToken cancellationToken)
        {
            ValidateFeatureReport(endpoint, timeout);

            byte[] report = new byte[endpoint.FeatureReportLength];
            report[0] = reportId;
            return ExecuteFeatureReportAsync(endpoint, report, true, timeout, cancellationToken);
        }

        public Task SetFeatureReportAsync(
            HidEndpoint endpoint,
            byte[] report,
            TimeSpan timeout,
            CancellationToken cancellationToken)
        {
            ValidateFeatureReport(endpoint, timeout);
            if (report == null)
            {
                throw new ArgumentNullException("report");
            }
            if (report.Length != endpoint.FeatureReportLength)
            {
                throw new ArgumentException(
                    "The request length must match the endpoint feature report length.",
                    "report");
            }

            return ExecuteFeatureReportAsync(
                endpoint,
                (byte[])report.Clone(),
                false,
                timeout,
                cancellationToken);
        }

        public Task<byte[]> ExchangeAsync(
            HidEndpoint endpoint,
            byte[] request,
            TimeSpan timeout,
            CancellationToken cancellationToken)
        {
            ValidateExchange(endpoint, request, 1, timeout, false);

            Stopwatch elapsed = Stopwatch.StartNew();
            return ExchangeSingleAsync(
                endpoint,
                (byte[])request.Clone(),
                timeout,
                elapsed,
                cancellationToken);
        }

        public Task SendAsync(
            HidEndpoint endpoint,
            byte[] request,
            TimeSpan timeout,
            CancellationToken cancellationToken)
        {
            ValidateExchange(endpoint, request, 0, timeout, true);

            Stopwatch elapsed = Stopwatch.StartNew();
            return SendCoreAsync(
                endpoint,
                (byte[])request.Clone(),
                timeout,
                elapsed,
                cancellationToken);
        }

        public async Task<byte[]> ExchangeUntilAsync(
            HidEndpoint endpoint,
            byte[] request,
            Func<byte[], bool> acceptReport,
            TimeSpan timeout,
            CancellationToken cancellationToken)
        {
            ValidateExchange(endpoint, request, 1, timeout, false);
            if (acceptReport == null) throw new ArgumentNullException("acceptReport");
            cancellationToken.ThrowIfCancellationRequested();
            Stopwatch elapsed = Stopwatch.StartNew();
            IList<byte[]> responses = await ExchangeCoreAsync(
                endpoint, (byte[])request.Clone(), 1, timeout, elapsed,
                cancellationToken, new InputReportSelection(acceptReport)).ConfigureAwait(false);
            return responses[0];
        }

        public Task<System.Collections.Generic.IList<byte[]>> ExchangeManyAsync(
            HidEndpoint endpoint,
            byte[] request,
            int responseCount,
            TimeSpan timeout,
            CancellationToken cancellationToken)
        {
            ValidateExchange(endpoint, request, responseCount, timeout, false);

            Stopwatch elapsed = Stopwatch.StartNew();
            return ExchangeCoreAsync(
                endpoint,
                (byte[])request.Clone(),
                responseCount,
                timeout,
                elapsed,
                cancellationToken);
        }

        private async Task<byte[]> ExecuteFeatureReportAsync(
            HidEndpoint endpoint,
            byte[] report,
            bool isGet,
            TimeSpan timeout,
            CancellationToken cancellationToken)
        {
            SemaphoreSlim gate = GetEndpointGate(endpoint.DevicePath);
            Stopwatch elapsed = Stopwatch.StartNew();
            TimeSpan remaining = Remaining(timeout, elapsed);
            if (remaining <= TimeSpan.Zero)
            {
                throw CreateTimeout(endpoint, isGet ? "feature read queue" : "feature write queue");
            }

            bool acquired = await gate.WaitAsync(remaining, cancellationToken).ConfigureAwait(false);
            if (!acquired)
            {
                throw CreateTimeout(endpoint, isGet ? "feature read queue" : "feature write queue");
            }

            bool gateTransferred = false;
            try
            {
                cancellationToken.ThrowIfCancellationRequested();
                remaining = Remaining(timeout, elapsed);
                if (remaining <= TimeSpan.Zero)
                {
                    throw CreateTimeout(endpoint, isGet ? "feature read setup" : "feature write setup");
                }

                Task<byte[]> nativeTask = Task.Factory.StartNew(
                    delegate
                    {
                        if (isGet)
                        {
                            _featureReportNative.GetFeatureReport(endpoint, report);
                            return (byte[])report.Clone();
                        }

                        _featureReportNative.SetFeatureReport(endpoint, report);
                        return null;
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

                gateTransferred = true;
                ReleaseGateAfterFeatureTask(nativeTask, gate);
                if (cancellationToken.IsCancellationRequested)
                {
                    throw new OperationCanceledException(cancellationToken);
                }

                throw CreateTimeout(endpoint, isGet ? "feature read" : "feature write");
            }
            finally
            {
                if (!gateTransferred)
                {
                    gate.Release();
                }
            }
        }

        private static void ReleaseGateAfterFeatureTask(Task<byte[]> nativeTask, SemaphoreSlim gate)
        {
            Task released = nativeTask.ContinueWith(
                delegate(Task<byte[]> completed)
                {
                    if (completed.IsFaulted)
                    {
                        GC.KeepAlive(completed.Exception);
                    }
                    gate.Release();
                },
                CancellationToken.None,
                TaskContinuationOptions.ExecuteSynchronously,
                TaskScheduler.Default);
            GC.KeepAlive(released);
        }

        private static void ValidateFeatureReport(HidEndpoint endpoint, TimeSpan timeout)
        {
            if (endpoint == null)
            {
                throw new ArgumentNullException("endpoint");
            }
            if (endpoint.FeatureReportLength <= 0)
            {
                throw new ArgumentException(
                    "The endpoint must expose a feature report.",
                    "endpoint");
            }
            if (timeout <= TimeSpan.Zero ||
                timeout.TotalMilliseconds > MaxTimeoutMilliseconds)
            {
                throw new ArgumentOutOfRangeException("timeout");
            }
        }

        internal static SemaphoreSlim GetEndpointGate(string devicePath)
        {
            return EndpointGates.GetOrAdd(
                devicePath,
                delegate { return new SemaphoreSlim(1, 1); });
        }

        private static void ValidateExchange(
            HidEndpoint endpoint,
            byte[] request,
            int responseCount,
            TimeSpan timeout,
            bool sendOnly)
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
            if (!sendOnly && endpoint.InputReportLength <= 0)
            {
                throw new ArgumentException(
                    "The endpoint must expose an input report.",
                    "endpoint");
            }
            if ((!sendOnly && responseCount <= 0) ||
                (sendOnly && responseCount != 0) ||
                responseCount > MaxResponseCount)
            {
                throw new ArgumentOutOfRangeException(
                    "responseCount",
                    sendOnly
                        ? "A send-only operation must request zero responses."
                        : "The response count must be between 1 and 64.");
            }
            if (timeout <= TimeSpan.Zero ||
                timeout.TotalMilliseconds > MaxTimeoutMilliseconds)
            {
                throw new ArgumentOutOfRangeException("timeout");
            }
        }

        private async Task SendCoreAsync(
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
                throw CreateTimeout(endpoint, "send queue");
            }

            bool acquired = await gate.WaitAsync(remaining, cancellationToken).ConfigureAwait(false);
            if (!acquired)
            {
                throw CreateTimeout(endpoint, "send queue");
            }

            CancellationTokenSource operationCancellation =
                CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            bool gateTransferred = false;
            ExchangeProgress progress = new ExchangeProgress();
            try
            {
                Task<System.Collections.Generic.IList<byte[]>> nativeTask = Task.Factory.StartNew(
                    delegate
                    {
                        return ExchangeNative(
                            endpoint,
                            request,
                            0,
                            timeout,
                            elapsed,
                            operationCancellation.Token,
                            progress);
                    },
                    CancellationToken.None,
                    TaskCreationOptions.LongRunning,
                    TaskScheduler.Default);
                remaining = Remaining(timeout, elapsed);
                if (remaining <= TimeSpan.Zero)
                {
                    operationCancellation.Cancel();
                    gateTransferred = true;
                    ReleaseGateAfterNativeTask(nativeTask, operationCancellation, gate);
                    throw CreateTimeout(endpoint, "send setup");
                }

                Task timeoutTask = Task.Delay(remaining);
                Task cancellationTask = cancellationToken.CanBeCanceled
                    ? Task.Delay(Timeout.Infinite, cancellationToken)
                    : Task.Delay(Timeout.Infinite);

                await Task.WhenAny(nativeTask, timeoutTask, cancellationTask).ConfigureAwait(false);
                if (nativeTask.IsCompleted)
                {
                    try
                    {
                        await nativeTask.ConfigureAwait(false);
                        return;
                    }
                    catch (ExchangeCleanupPendingException error)
                    {
                        gateTransferred = true;
                        ReleaseGateAfterNativeCleanup(
                            error.CleanupTask,
                            operationCancellation,
                            gate);
                        ExceptionDispatchInfo.Capture(error.OriginalException).Throw();
                        throw;
                    }
                }

                operationCancellation.Cancel();
                gateTransferred = true;
                ReleaseGateAfterNativeTask(nativeTask, operationCancellation, gate);
                if (cancellationToken.IsCancellationRequested)
                {
                    throw new OperationCanceledException(cancellationToken);
                }
                throw progress.CreateTimeout(endpoint, request.Length);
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

        private async Task<byte[]> ExchangeSingleAsync(
            HidEndpoint endpoint,
            byte[] request,
            TimeSpan timeout,
            Stopwatch elapsed,
            CancellationToken cancellationToken)
        {
            System.Collections.Generic.IList<byte[]> responses = await ExchangeCoreAsync(
                endpoint,
                request,
                1,
                timeout,
                elapsed,
                cancellationToken).ConfigureAwait(false);
            return responses[0];
        }

        private async Task<System.Collections.Generic.IList<byte[]>> ExchangeCoreAsync(
            HidEndpoint endpoint,
            byte[] request,
            int responseCount,
            TimeSpan timeout,
            Stopwatch elapsed,
            CancellationToken cancellationToken,
            InputReportSelection selection = null)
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
            ExchangeProgress progress = new ExchangeProgress();
            try
            {
                remaining = Remaining(timeout, elapsed);
                if (remaining <= TimeSpan.Zero)
                {
                    throw CreateTimeout(endpoint, "exchange setup");
                }

                Task<System.Collections.Generic.IList<byte[]>> nativeTask = Task.Factory.StartNew(
                    delegate
                    {
                        return ExchangeNative(
                            endpoint,
                            request,
                            responseCount,
                            timeout,
                            elapsed,
                            operationCancellation.Token,
                            progress,
                            selection);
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
                    try
                    {
                        return await nativeTask.ConfigureAwait(false);
                    }
                    catch (ExchangeCleanupPendingException error)
                    {
                        gateTransferred = true;
                        ReleaseGateAfterNativeCleanup(
                            error.CleanupTask,
                            operationCancellation,
                            gate);
                        ExceptionDispatchInfo.Capture(error.OriginalException).Throw();
                        throw;
                    }
                }

                operationCancellation.Cancel();
                gateTransferred = true;
                ReleaseGateAfterNativeTask(nativeTask, operationCancellation, gate);

                if (cancellationToken.IsCancellationRequested)
                {
                    throw new OperationCanceledException(cancellationToken);
                }

                throw progress.CreateTimeout(endpoint, request.Length);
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

        private static void ReleaseGateAfterNativeTask(
            Task<System.Collections.Generic.IList<byte[]>> nativeTask,
            CancellationTokenSource operationCancellation,
            SemaphoreSlim gate)
        {
            Task<Task> cleanupBarrier = nativeTask.ContinueWith(
                delegate(Task<System.Collections.Generic.IList<byte[]>> completed)
                {
                    ExchangeCleanupPendingException cleanupError =
                        FindCleanupPendingException(completed);
                    return cleanupError == null ? Task.FromResult(0) : cleanupError.CleanupTask;
                },
                CancellationToken.None,
                TaskContinuationOptions.ExecuteSynchronously,
                TaskScheduler.Default);

            Task released = cleanupBarrier.Unwrap().ContinueWith(
                delegate
                {
                    try
                    {
                        operationCancellation.Dispose();
                    }
                    finally
                    {
                        gate.Release();
                    }
                },
                CancellationToken.None,
                TaskContinuationOptions.ExecuteSynchronously,
                TaskScheduler.Default);
            GC.KeepAlive(released);
        }

        private static void ReleaseGateAfterNativeCleanup(
            Task cleanupTask,
            CancellationTokenSource operationCancellation,
            SemaphoreSlim gate)
        {
            Task released = cleanupTask.ContinueWith(
                delegate
                {
                    try
                    {
                        operationCancellation.Dispose();
                    }
                    finally
                    {
                        gate.Release();
                    }
                },
                CancellationToken.None,
                TaskContinuationOptions.ExecuteSynchronously,
                TaskScheduler.Default);
            GC.KeepAlive(released);
        }

        private static ExchangeCleanupPendingException FindCleanupPendingException(
            Task<System.Collections.Generic.IList<byte[]>> nativeTask)
        {
            if (!nativeTask.IsFaulted)
            {
                return null;
            }

            foreach (Exception error in nativeTask.Exception.Flatten().InnerExceptions)
            {
                ExchangeCleanupPendingException cleanupError =
                    error as ExchangeCleanupPendingException;
                if (cleanupError != null)
                {
                    return cleanupError;
                }
            }
            return null;
        }

        private static IList<byte[]> ExchangeNative(
            HidEndpoint endpoint,
            byte[] request,
            int responseCount,
            TimeSpan timeout,
            Stopwatch elapsed,
            CancellationToken cancellationToken,
            ExchangeProgress progress,
            InputReportSelection selection = null)
        {
            cancellationToken.ThrowIfCancellationRequested();
            progress.SetPhase("opening HID handles");
            using (SafeFileHandle readHandle = responseCount > 0
                ? OpenHandle(endpoint, GenericRead, "input")
                : null)
            using (SafeFileHandle writeHandle = OpenHandle(endpoint, GenericWrite, "output"))
            {
                if (Remaining(timeout, elapsed) <= TimeSpan.Zero)
                {
                    throw CreateTimeout(endpoint, "exchange setup");
                }

                IoOperation read = null;
                IoOperation write = null;
                Exception operationError = null;
                IList<byte[]> responses = null;
                List<byte[]> responseList = new List<byte[]>(responseCount);
                try
                {
                    if (responseCount > 0)
                    {
                        read = new IoOperation(
                            readHandle,
                            new byte[endpoint.InputReportLength],
                            endpoint.DescriptorIdentity);
                    }
                    write = new IoOperation(
                        writeHandle,
                        request,
                        endpoint.DescriptorIdentity);

                    // Arm input before output so a fast receiver response cannot be missed.
                    if (read != null)
                    {
                        progress.SetPhase("arming input report");
                        read.Start(false);
                    }
                    progress.SetPhase("writing output report");
                    progress.MarkOutputWriteStarted();
                    write.Start(true);
                    write.Wait(
                        elapsed,
                        timeout,
                        cancellationToken,
                        endpoint.DescriptorIdentity,
                        "output write");

                    progress.MarkOutputWriteCompleted(write.BytesTransferred);
                    if (write.BytesTransferred != request.Length)
                    {
                        throw new System.IO.IOException(String.Format(
                            "HID interface {0} accepted {1} of {2} output bytes.",
                            endpoint.DescriptorIdentity,
                            write.BytesTransferred,
                            request.Length));
                    }

                    for (int index = 0; index < responseCount; index++)
                    {
                        progress.SetPhase(String.Format(
                            "waiting for input response {0}",
                            index + 1));
                        read.Wait(
                            elapsed,
                            timeout,
                            cancellationToken,
                            endpoint.DescriptorIdentity,
                            "input response");
                        if (read.BytesTransferred != read.Buffer.Length)
                        {
                            throw new System.IO.InvalidDataException(String.Format(
                                "HID interface {0} returned {1} bytes; expected {2}.",
                                endpoint.DescriptorIdentity,
                                read.BytesTransferred,
                                read.Buffer.Length));
                        }

                        byte[] response = (byte[])read.Buffer.Clone();
                        if (selection != null && !selection.Accept(response))
                        {
                            read.RestartRead();
                            index--;
                            continue;
                        }
                        responseList.Add(response);
                        if (index + 1 < responseCount)
                        {
                            read.RestartRead();
                        }
                    }

                    responses = responseList.AsReadOnly();
                }
                catch (Exception error)
                {
                    operationError = error;
                }

                DisposeOperation(write, ref operationError);
                DisposeOperation(read, ref operationError);

                List<Task> cleanupTasks = new List<Task>(2);
                if (write != null && write.CleanupTask != null)
                {
                    cleanupTasks.Add(write.CleanupTask);
                }
                if (read != null && read.CleanupTask != null)
                {
                    cleanupTasks.Add(read.CleanupTask);
                }

                if (cleanupTasks.Count > 0)
                {
                    if (operationError == null)
                    {
                        operationError = new System.IO.IOException(
                            "HID I/O cleanup continued in the background.");
                    }

                    throw new ExchangeCleanupPendingException(
                        operationError,
                        Task.WhenAll(cleanupTasks));
                }

                if (operationError != null)
                {
                    ExceptionDispatchInfo.Capture(operationError).Throw();
                }

                return responses;
            }
        }

        private static void DisposeOperation(IoOperation operation, ref Exception operationError)
        {
            if (operation == null)
            {
                return;
            }

            try
            {
                operation.Dispose();
            }
            catch (Exception error)
            {
                if (operationError == null)
                {
                    operationError = error;
                }
                else
                {
                    Trace.TraceError(
                        "Disposing HID I/O for interface {0} failed: {1}",
                        operation.DescriptorIdentity,
                        error);
                }
            }
        }

        private static TimeSpan Remaining(TimeSpan timeout, Stopwatch elapsed)
        {
            return timeout - elapsed.Elapsed;
        }

        internal sealed class InputReportSelection
        {
            private const int MaximumIgnoredReports = 32;
            private readonly Func<byte[], bool> _acceptReport;
            private int _ignoredReports;

            internal InputReportSelection(Func<byte[], bool> acceptReport)
            {
                if (acceptReport == null) throw new ArgumentNullException("acceptReport");
                _acceptReport = acceptReport;
            }

            internal bool Accept(byte[] report)
            {
                if (_acceptReport((byte[])report.Clone())) return true;
                if (++_ignoredReports >= MaximumIgnoredReports)
                    throw new System.IO.InvalidDataException(
                        "HID input did not reach the expected state within 32 reports.");
                return false;
            }
        }

        private static TimeoutException CreateTimeout(HidEndpoint endpoint, string operation)
        {
            return new TimeoutException(String.Format(
                "HID {0} with interface {1} timed out.",
                operation,
                endpoint.DescriptorIdentity));
        }

        internal sealed class ExchangeProgress
        {
            private string _phase = "starting";
            private int _outputWriteState;
            private int _outputBytesTransferred = -1;

            public void SetPhase(string phase)
            {
                Interlocked.Exchange(ref _phase, phase);
            }

            public void MarkOutputWriteStarted()
            {
                Interlocked.Exchange(ref _outputWriteState, 1);
            }

            public void MarkOutputWriteCompleted(uint bytesTransferred)
            {
                Interlocked.Exchange(ref _outputBytesTransferred, unchecked((int)bytesTransferred));
                Interlocked.Exchange(ref _outputWriteState, 2);
            }

            public TimeoutException CreateTimeout(HidEndpoint endpoint, int expectedOutputBytes)
            {
                string phase = Interlocked.CompareExchange(ref _phase, null, null);
                int outputWriteState = Interlocked.CompareExchange(ref _outputWriteState, 0, 0);
                int outputBytesTransferred =
                    Interlocked.CompareExchange(ref _outputBytesTransferred, -1, -1);
                string outputStatus;

                if (outputWriteState == 0)
                {
                    outputStatus = "output write not started";
                }
                else if (outputWriteState == 1)
                {
                    outputStatus = "output write completion unknown";
                }
                else
                {
                    outputStatus = String.Format(
                        "output reported {0}/{1} bytes",
                        outputBytesTransferred,
                        expectedOutputBytes);
                }

                return new TimeoutException(String.Format(
                    "HID exchange with interface {0} timed out during {1}; {2}.",
                    endpoint.DescriptorIdentity,
                    phase,
                    outputStatus));
            }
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

        internal static SafeFileHandle OpenFeatureHandle(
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
                0,
                IntPtr.Zero);

            if (handle.IsInvalid)
            {
                int error = Marshal.GetLastWin32Error();
                handle.Dispose();
                throw new Win32Exception(
                    error,
                    String.Format(
                        "Opening HID {0} feature interface {1} failed.",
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
            private bool _deviceReferenceHeld;
            private bool _pending;
            private bool _disposed;
            private Task _cleanupTask;

            public IoOperation(
                SafeFileHandle device,
                byte[] buffer,
                string descriptorIdentity)
            {
                _device = device;
                Buffer = buffer;
                _descriptorIdentity = descriptorIdentity;
                bool deviceReferenceAdded = false;
                try
                {
                    _device.DangerousAddRef(ref deviceReferenceAdded);
                    _deviceReferenceHeld = deviceReferenceAdded;
                    _completedEvent = new EventWaitHandle(false, EventResetMode.ManualReset);
                    _pinnedBuffer = GCHandle.Alloc(buffer, GCHandleType.Pinned);
                    _overlapped = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(Native.Overlapped)));
                    Native.Overlapped overlapped = new Native.Overlapped();
                    overlapped.EventHandle = _completedEvent.SafeWaitHandle.DangerousGetHandle();
                    Marshal.StructureToPtr(overlapped, _overlapped, false);
                }
                catch
                {
                    if (_overlapped != IntPtr.Zero)
                    {
                        Marshal.FreeHGlobal(_overlapped);
                        _overlapped = IntPtr.Zero;
                    }
                    if (_pinnedBuffer.IsAllocated)
                    {
                        _pinnedBuffer.Free();
                    }
                    if (_completedEvent != null)
                    {
                        _completedEvent.Dispose();
                    }
                    if (_deviceReferenceHeld)
                    {
                        _device.DangerousRelease();
                        _deviceReferenceHeld = false;
                    }
                    throw;
                }
            }

            public byte[] Buffer { get; private set; }
            public uint BytesTransferred { get; private set; }
            public string DescriptorIdentity { get { return _descriptorIdentity; } }
            public Task CleanupTask { get { return _cleanupTask; } }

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

            public void RestartRead()
            {
                _completedEvent.Reset();
                _pending = false;
                Start(false);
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
                if (_disposed)
                {
                    return;
                }
                _disposed = true;

                if (_pending)
                {
                    RequestCancellation();
                    uint result = Native.WaitForSingleObject(
                        _completedEvent.SafeWaitHandle.DangerousGetHandle(),
                        BoundedCleanupWaitMilliseconds);
                    if (result == WaitObject0)
                    {
                        DrainCompletedOperation();
                    }
                    else
                    {
                        StartBackgroundCleanup();
                    }
                }

                if (!_pending)
                {
                    ReleaseResources();
                }
            }

            private void RequestCancellation()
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
            }

            private void StartBackgroundCleanup()
            {
                try
                {
                    _cleanupTask = Task.Factory.StartNew(
                        CleanupAfterPendingIo,
                        CancellationToken.None,
                        TaskCreationOptions.LongRunning,
                        TaskScheduler.Default);
                }
                catch (Exception error)
                {
                    Trace.TraceError(
                        "Scheduling HID I/O cleanup for interface {0} failed: {1}",
                        _descriptorIdentity,
                        error);
                    CleanupAfterPendingIo();
                }
            }

            private void CleanupAfterPendingIo()
            {
                uint transferred;
                // The background worker may wait indefinitely, but the exchange caller never does.
                Native.GetOverlappedResult(_device, _overlapped, out transferred, true);
                _pending = false;
                ReleaseResources();
            }

            private void DrainCompletedOperation()
            {
                uint transferred;
                // A failed result is terminal too (for example, canceled or disconnected).
                Native.GetOverlappedResult(_device, _overlapped, out transferred, false);
                _pending = false;
            }

            private void ReleaseResources()
            {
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
                if (_deviceReferenceHeld)
                {
                    _device.DangerousRelease();
                    _deviceReferenceHeld = false;
                }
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

        private sealed class ExchangeCleanupPendingException : Exception
        {
            public ExchangeCleanupPendingException(Exception originalException, Task cleanupTask)
                : base("The HID exchange ended before native I/O cleanup completed.", originalException)
            {
                OriginalException = originalException;
                CleanupTask = cleanupTask;
            }

            public Exception OriginalException { get; private set; }
            public Task CleanupTask { get; private set; }
        }

        internal static class Native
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

            [DllImport("hid.dll", SetLastError = true)]
            [return: MarshalAs(UnmanagedType.U1)]
            internal static extern bool HidD_GetFeature(
                SafeFileHandle hidDeviceObject,
                [In, Out] byte[] reportBuffer,
                uint reportBufferLength);

            [DllImport("hid.dll", SetLastError = true)]
            [return: MarshalAs(UnmanagedType.U1)]
            internal static extern bool HidD_SetFeature(
                SafeFileHandle hidDeviceObject,
                [In] byte[] reportBuffer,
                uint reportBufferLength);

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
