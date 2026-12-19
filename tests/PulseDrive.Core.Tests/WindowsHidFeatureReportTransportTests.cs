using System;
using System.ComponentModel;
using System.Threading;
using System.Threading.Tasks;
using PulseDrive.Core.Transport;
using PulseDrive.Windows;

namespace PulseDrive.Core.Tests
{
    internal static class WindowsHidFeatureReportTransportTests
    {
        private static int _assertions;

        public static int Run()
        {
            _assertions = 0;
            GetUsesFeatureLengthAndReportId();
            SetCopiesAFullFeatureReport();
            InvalidFeatureRequestsAreRejectedBeforeNativeCalls();
            PreCanceledFeatureRequestsDoNotReachNativeCode();
            ExchangeTimeoutReportsStageAndWriteCompletion();
            FilteredInputIsBoundedAndDoesNotExposeTheReadBuffer();
            InvalidFilteredExchangesStopBeforeOpeningHandles();
            NativeFeatureFailuresArePropagated();
            TimedOutFeatureCallsKeepTheEndpointGateUntilNativeCompletion();
            CanceledFeatureCallsKeepTheEndpointGateUntilNativeCompletion();
            return _assertions;
        }

        private static void FilteredInputIsBoundedAndDoesNotExposeTheReadBuffer()
        {
            WindowsHidTransport.InputReportSelection selection =
                new WindowsHidTransport.InputReportSelection(delegate(byte[] report)
                {
                    bool accepted = report[0] == 0x13;
                    report[0] = 0;
                    return accepted;
                });
            byte[] original = { 0x13, 0x0A };
            True(selection.Accept(original), "filtered input accepts the protocol-selected report");
            Equal((byte)0x13, original[0], "filter callback cannot mutate the returned input report");
            selection = new WindowsHidTransport.InputReportSelection(delegate { return false; });
            for (int index = 0; index < 31; index++)
                True(!selection.Accept(original), "unrelated input can be discarded without new output");
            Throws<System.IO.InvalidDataException>(delegate { selection.Accept(original); },
                "continuous unrelated input cannot exceed the report limit");
            selection = new WindowsHidTransport.InputReportSelection(
                delegate { throw new OperationCanceledException(); });
            Throws<OperationCanceledException>(delegate { selection.Accept(original); },
                "filter cancellation propagates to the existing I/O cleanup path");
        }

        private static void InvalidFilteredExchangesStopBeforeOpeningHandles()
        {
            WindowsHidTransport transport = new WindowsHidTransport(new FakeFeatureNative());
            HidEndpoint endpoint = CreateEndpoint(20, 20, 0);
            Func<byte[], bool> accept = delegate { return true; };
            Throws<ArgumentNullException>(delegate
            {
                transport.ExchangeUntilAsync(endpoint, new byte[20], null,
                    TimeSpan.FromSeconds(1), CancellationToken.None).GetAwaiter().GetResult();
            }, "null response filter is rejected before native input");
            Throws<ArgumentException>(delegate
            {
                transport.ExchangeUntilAsync(endpoint, new byte[19], accept,
                    TimeSpan.FromSeconds(1), CancellationToken.None).GetAwaiter().GetResult();
            }, "filtered exchange requires the descriptor output length");
            Throws<ArgumentOutOfRangeException>(delegate
            {
                transport.ExchangeUntilAsync(endpoint, new byte[20], accept,
                    TimeSpan.Zero, CancellationToken.None).GetAwaiter().GetResult();
            }, "filtered exchange requires a positive deadline");
            using (CancellationTokenSource source = new CancellationTokenSource())
            {
                source.Cancel();
                Throws<OperationCanceledException>(delegate
                {
                    transport.ExchangeUntilAsync(endpoint, new byte[20], accept,
                        TimeSpan.FromSeconds(1), source.Token).GetAwaiter().GetResult();
                }, "pre-canceled filtered exchange opens no handles");
            }
        }

        private static void ExchangeTimeoutReportsStageAndWriteCompletion()
        {
            HidEndpoint endpoint = CreateEndpoint(17, 17, 0);
            WindowsHidTransport.ExchangeProgress progress =
                new WindowsHidTransport.ExchangeProgress();

            TimeoutException beforeWrite = progress.CreateTimeout(endpoint, 17);
            True(beforeWrite.Message.Contains("output write not started"),
                "exchange timeout says when output has not started");

            progress.SetPhase("waiting for input response 1");
            progress.MarkOutputWriteStarted();
            TimeoutException pendingWrite = progress.CreateTimeout(endpoint, 17);
            True(pendingWrite.Message.Contains("output write completion unknown"),
                "exchange timeout does not infer a pending output write completed");

            progress.MarkOutputWriteCompleted(17);
            TimeoutException waitingForReply = progress.CreateTimeout(endpoint, 17);
            True(waitingForReply.Message.Contains("waiting for input response 1"),
                "exchange timeout reports the active input phase");
            True(waitingForReply.Message.Contains("output reported 17/17 bytes"),
                "exchange timeout reports confirmed output byte count");
        }

        private static void GetUsesFeatureLengthAndReportId()
        {
            FakeFeatureNative native = new FakeFeatureNative
            {
                Response = new byte[] { 0x06, 0xA1, 0xB2, 0xC3 }
            };
            WindowsHidTransport transport = new WindowsHidTransport(native);
            HidEndpoint endpoint = CreateEndpoint(20, 19, 4);

            byte[] report = transport.GetFeatureReportAsync(
                    endpoint,
                    0x06,
                    TimeSpan.FromSeconds(1),
                    CancellationToken.None)
                .GetAwaiter()
                .GetResult();

            Equal(1, native.GetCount, "feature read invokes one native get");
            Equal(4, native.LastGetBuffer.Length, "feature read uses feature report length");
            Equal((byte)0x06, native.LastGetBuffer[0], "feature read puts report ID in byte zero");
            Equal(4, report.Length, "feature read returns the full feature report");
            Equal((byte)0xC3, report[3], "feature read preserves returned bytes");
        }

        private static void SetCopiesAFullFeatureReport()
        {
            FakeFeatureNative native = new FakeFeatureNative();
            WindowsHidTransport transport = new WindowsHidTransport(native);
            HidEndpoint endpoint = CreateEndpoint(20, 20, 4);
            byte[] request = new byte[] { 0x06, 0x10, 0x20, 0x30 };

            Task write = transport.SetFeatureReportAsync(
                endpoint,
                request,
                TimeSpan.FromSeconds(1),
                CancellationToken.None);
            request[1] = 0xFF;
            write.GetAwaiter().GetResult();

            Equal(1, native.SetCount, "feature write invokes one native set");
            Equal(4, native.LastSetBuffer.Length, "feature write uses feature report length");
            Equal((byte)0x06, native.LastSetBuffer[0], "feature write preserves report ID");
            Equal((byte)0x10, native.LastSetBuffer[1], "feature write clones caller data");
        }

        private static void InvalidFeatureRequestsAreRejectedBeforeNativeCalls()
        {
            FakeFeatureNative native = new FakeFeatureNative();
            WindowsHidTransport transport = new WindowsHidTransport(native);
            HidEndpoint endpoint = CreateEndpoint(20, 20, 4);
            HidEndpoint noFeatureReport = CreateEndpoint(20, 20, 0);

            Throws<ArgumentException>(
                delegate
                {
                    transport.GetFeatureReportAsync(
                        noFeatureReport,
                        0x06,
                        TimeSpan.FromSeconds(1),
                        CancellationToken.None);
                },
                "feature reads reject endpoints without a feature report");
            Throws<ArgumentException>(
                delegate
                {
                    transport.SetFeatureReportAsync(
                        noFeatureReport,
                        new byte[4],
                        TimeSpan.FromSeconds(1),
                        CancellationToken.None);
                },
                "feature writes reject endpoints without a feature report");
            Throws<ArgumentException>(
                delegate
                {
                    transport.SetFeatureReportAsync(
                        endpoint,
                        new byte[3],
                        TimeSpan.FromSeconds(1),
                        CancellationToken.None);
                },
                "feature writes reject a length different from the endpoint feature length");
            Throws<ArgumentNullException>(
                delegate
                {
                    transport.SetFeatureReportAsync(
                        endpoint,
                        null,
                        TimeSpan.FromSeconds(1),
                        CancellationToken.None);
                },
                "feature writes reject a null report");
            Throws<ArgumentOutOfRangeException>(
                delegate
                {
                    transport.GetFeatureReportAsync(
                        endpoint,
                        0x06,
                        TimeSpan.Zero,
                        CancellationToken.None);
                },
                "feature operations reject a non-positive timeout");

            Equal(0, native.GetCount, "invalid feature reads do not call native code");
            Equal(0, native.SetCount, "invalid feature writes do not call native code");
        }

        private static void PreCanceledFeatureRequestsDoNotReachNativeCode()
        {
            FakeFeatureNative native = new FakeFeatureNative();
            WindowsHidTransport transport = new WindowsHidTransport(native);
            CancellationTokenSource source = new CancellationTokenSource();
            source.Cancel();

            Throws<OperationCanceledException>(
                delegate
                {
                    transport.GetFeatureReportAsync(
                            CreateEndpoint(20, 20, 4),
                            0x06,
                            TimeSpan.FromSeconds(1),
                            source.Token)
                        .GetAwaiter()
                        .GetResult();
                },
                "pre-canceled feature read does not start");
            source.Dispose();

            Equal(0, native.GetCount, "pre-canceled feature read does not invoke native code");
        }

        private static void NativeFeatureFailuresArePropagated()
        {
            FakeFeatureNative native = new FakeFeatureNative
            {
                GetError = new Win32Exception(5)
            };
            WindowsHidTransport transport = new WindowsHidTransport(native);

            Throws<Win32Exception>(
                delegate
                {
                    transport.GetFeatureReportAsync(
                            CreateEndpoint(20, 20, 4),
                            0x06,
                            TimeSpan.FromSeconds(1),
                            CancellationToken.None)
                        .GetAwaiter()
                        .GetResult();
                },
                "native feature read errors reach the caller");
        }

        private static void TimedOutFeatureCallsKeepTheEndpointGateUntilNativeCompletion()
        {
            FakeFeatureNative native = new FakeFeatureNative { BlockFirstGet = true };
            WindowsHidTransport transport = new WindowsHidTransport(native);
            HidEndpoint endpoint = CreateEndpoint(20, 20, 4);
            try
            {
                Task<byte[]> first = transport.GetFeatureReportAsync(
                    endpoint,
                    0x06,
                    TimeSpan.FromMilliseconds(200),
                    CancellationToken.None);
                True(native.FirstGetEntered.Wait(TimeSpan.FromSeconds(2)),
                    "first native feature call starts");
                Throws<TimeoutException>(
                    delegate { first.GetAwaiter().GetResult(); },
                    "feature read timeout returns to its caller");

                Task<byte[]> second = transport.GetFeatureReportAsync(
                    endpoint,
                    0x07,
                    TimeSpan.FromSeconds(3),
                    CancellationToken.None);
                Thread.Sleep(100);
                Equal(1, native.GetCount,
                    "timed-out native feature call retains the endpoint gate");

                native.ReleaseFirstGet.Set();
                second.GetAwaiter().GetResult();
                Equal(2, native.GetCount,
                    "queued feature call starts after native cleanup completes");
            }
            finally
            {
                native.ReleaseFirstGet.Set();
                native.FirstGetFinished.Wait(TimeSpan.FromSeconds(2));
                native.FirstGetEntered.Dispose();
                native.ReleaseFirstGet.Dispose();
                native.FirstGetFinished.Dispose();
            }
        }

        private static void CanceledFeatureCallsKeepTheEndpointGateUntilNativeCompletion()
        {
            FakeFeatureNative native = new FakeFeatureNative { BlockFirstGet = true };
            WindowsHidTransport transport = new WindowsHidTransport(native);
            HidEndpoint endpoint = CreateEndpoint(20, 20, 4);
            CancellationTokenSource source = new CancellationTokenSource();
            try
            {
                Task<byte[]> first = transport.GetFeatureReportAsync(
                    endpoint,
                    0x06,
                    TimeSpan.FromSeconds(3),
                    source.Token);
                True(native.FirstGetEntered.Wait(TimeSpan.FromSeconds(2)),
                    "native feature call starts before cancellation");
                source.Cancel();
                Throws<OperationCanceledException>(
                    delegate { first.GetAwaiter().GetResult(); },
                    "feature cancellation returns to its caller");

                Task<byte[]> second = transport.GetFeatureReportAsync(
                    endpoint,
                    0x07,
                    TimeSpan.FromSeconds(3),
                    CancellationToken.None);
                Thread.Sleep(100);
                Equal(1, native.GetCount,
                    "canceled native feature call retains the endpoint gate");

                native.ReleaseFirstGet.Set();
                second.GetAwaiter().GetResult();
                Equal(2, native.GetCount,
                    "queued feature call starts after canceled native call completes");
            }
            finally
            {
                source.Cancel();
                native.ReleaseFirstGet.Set();
                native.FirstGetFinished.Wait(TimeSpan.FromSeconds(2));
                source.Dispose();
                native.FirstGetEntered.Dispose();
                native.ReleaseFirstGet.Dispose();
                native.FirstGetFinished.Dispose();
            }
        }

        private static HidEndpoint CreateEndpoint(int inputLength, int outputLength, int featureLength)
        {
            return new HidEndpoint(
                @"\\?\hid#feature-test-" + Guid.NewGuid().ToString("N"),
                0x258A,
                0x010C,
                0x0001,
                0x0006,
                inputLength,
                outputLength,
                featureLength);
        }

        private static void True(bool condition, string message)
        {
            _assertions++;
            if (!condition)
            {
                throw new InvalidOperationException(message);
            }
        }

        private static void Equal<T>(T expected, T actual, string message)
        {
            _assertions++;
            if (!Object.Equals(expected, actual))
            {
                throw new InvalidOperationException(
                    message + " Expected: " + expected + "; actual: " + actual + ".");
            }
        }

        private static void Throws<TException>(Action action, string message)
            where TException : Exception
        {
            _assertions++;
            try
            {
                action();
            }
            catch (TException)
            {
                return;
            }

            throw new InvalidOperationException(message + " Expected " + typeof(TException).Name + ".");
        }

        private sealed class FakeFeatureNative : IWindowsHidFeatureReportNative
        {
            private int _firstGetBlocked;

            public byte[] Response = new byte[] { 0x06, 1, 2, 3 };
            public Exception GetError;
            public bool BlockFirstGet;
            public readonly ManualResetEventSlim FirstGetEntered = new ManualResetEventSlim(false);
            public readonly ManualResetEventSlim ReleaseFirstGet = new ManualResetEventSlim(false);
            public readonly ManualResetEventSlim FirstGetFinished = new ManualResetEventSlim(false);
            public int GetCount;
            public int SetCount;
            public byte[] LastGetBuffer;
            public byte[] LastSetBuffer;

            public void GetFeatureReport(HidEndpoint endpoint, byte[] report)
            {
                Interlocked.Increment(ref GetCount);
                LastGetBuffer = (byte[])report.Clone();
                bool isBlockedCall = BlockFirstGet && Interlocked.Exchange(ref _firstGetBlocked, 1) == 0;
                try
                {
                    if (isBlockedCall)
                    {
                        FirstGetEntered.Set();
                        ReleaseFirstGet.Wait();
                    }
                    if (GetError != null)
                    {
                        throw GetError;
                    }
                    Array.Copy(Response, report, report.Length);
                }
                finally
                {
                    if (isBlockedCall)
                    {
                        FirstGetFinished.Set();
                    }
                }
            }

            public void SetFeatureReport(HidEndpoint endpoint, byte[] report)
            {
                Interlocked.Increment(ref SetCount);
                LastSetBuffer = (byte[])report.Clone();
            }
        }
    }
}
