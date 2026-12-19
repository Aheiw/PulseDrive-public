using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using PulseDrive.Core.Devices.Atk;
using PulseDrive.Core.Protocols.Atk;
using PulseDrive.Core.Transport;

namespace PulseDrive.Core.Tests
{
    internal static class AtkMousePerformanceSettingsServiceTests
    {
        internal static void Run(Action<bool, string> assert)
        {
            if (assert == null)
            {
                throw new ArgumentNullException("assert");
            }

            ReadsOnlyEvidencedBlocksAndPreservesUnknownBytes(assert);
            ReadsCapturedWirelessSettingsSample(assert);
            PublicWritesAreBlockedBeforeHid(assert);
            PreservesRawPerformanceFieldsAndStatus(assert);
            ExtendedReadRetainsTargetFields(assert);
            ExtendedReadStopsAtTransactionBoundaries(assert);
            DebounceEditsUseOfficialValues(assert);
        }

        private static void DebounceEditsUseOfficialValues(Action<bool, string> assert)
        {
            FakeTransport transport = new FakeTransport(
                new byte[] { 1, 84, 3, 82, 0, 85 },
                new byte[] { 0xFE, 0x57, 1, 84, 6, 79, 0, 85, 0, 85 });
            DragonflyR1SeMouseSettings settings = new DragonflyR1SeMouseSettingsService(
                transport, Path.GetTempPath()).ReadAsync(
                    CreateEndpoint(), TimeSpan.FromSeconds(3), CancellationToken.None).GetAwaiter().GetResult();
            assert(settings.DebounceMilliseconds == 254 &&
                BytesEqual(DragonflyR1SeMouseSettingsCodec.CreateDesiredPerformanceBlock(settings, 254),
                    transport.PerformanceBlock),
                "Checksum-valid unknown debounce codes remain readable and can be left unchanged.");
            foreach (int value in new[] { 0, 1, 2, 4, 8, 15, 20 })
            {
                byte[] changed = DragonflyR1SeMouseSettingsCodec.CreateDesiredPerformanceBlock(settings, value);
                assert(changed[0] == value && changed[1] == unchecked((byte)(85 - value)) &&
                    changed[2] == 1 && changed[9] == 85,
                    "Offline debounce changes touch only the official value/checksum pair.");
            }
            Throws<ArgumentOutOfRangeException>(delegate
            {
                DragonflyR1SeMouseSettingsCodec.CreateDesiredPerformanceBlock(settings, 7);
            }, assert, "An arbitrary value inside the former 0..30 range is not an official debounce choice.");
        }

        private static void ExtendedReadStopsAtTransactionBoundaries(Action<bool, string> assert)
        {
            FakeTransport transport = new FakeTransport();
            Throws<InvalidOperationException>(delegate
            {
                new DragonflyR1SeMouseSettingsService(transport, Path.GetTempPath())
                    .ReadExtendedPerformanceAsync(
                        new HidEndpoint("atk-receiver-performance", 0x3554, 0xF58E, 0xFF02, 2, 17, 17, 0),
                        TimeSpan.FromSeconds(3), CancellationToken.None).GetAwaiter().GetResult();
            }, assert, "Extended performance rejects the unconfirmed receiver before HID.");
            assert(transport.IdentityReads == 0 && transport.ReadAddresses.Count == 0,
                "Receiver performance rejection performs no preflight or configuration query.");

            transport = new FakeTransport { UnknownIdentity = true };
            AssertExtendedFailure<InvalidDataException>(transport, 0, assert,
                "An unknown identity prevents all extended EEPROM reads.");
            transport = new FakeTransport { CorruptAddress = 0xA9 };
            AssertExtendedFailure<InvalidDataException>(transport, 1, assert,
                "A corrupt before-performance frame stops before B3 without retrying.");
            transport = new FakeTransport { CorruptAddress = 0xB3 };
            AssertExtendedFailure<InvalidDataException>(transport, 2, assert,
                "A corrupt after-performance frame is rejected without retrying.");

            foreach (int stopAfter in new[] { -1, 0xA9, 0xB3 })
            {
                using (CancellationTokenSource cancellation = new CancellationTokenSource())
                {
                    transport = new FakeTransport();
                    transport.AfterResponse = delegate(int address)
                    {
                        if (address == stopAfter) cancellation.Cancel();
                    };
                    FakeTransport current = transport;
                    Throws<OperationCanceledException>(delegate
                    {
                        new DragonflyR1SeMouseSettingsService(current, Path.GetTempPath())
                            .ReadExtendedPerformanceAsync(
                                CreateEndpoint(), TimeSpan.FromSeconds(3), cancellation.Token).GetAwaiter().GetResult();
                    }, assert, "Cancellation after any response prevents a successful extended snapshot.");
                    assert(transport.ReadAddresses.Count == (stopAfter == -1 ? 0 : stopAfter == 0xA9 ? 1 : 2),
                        "Canceled extended reads issue no later block or hidden write.");
                }
            }
            transport = new FakeTransport();
            transport.AfterResponse = delegate(int address) { if (address == 0xB3) Thread.Sleep(150); };
            FakeTransport late = transport;
            Throws<TimeoutException>(delegate
            {
                new DragonflyR1SeMouseSettingsService(late, Path.GetTempPath()).ReadExtendedPerformanceAsync(
                    CreateEndpoint(), TimeSpan.FromMilliseconds(100), CancellationToken.None).GetAwaiter().GetResult();
            }, assert, "A final response returned after the total deadline cannot become a successful snapshot.");
            assert(transport.WriteCount == 0 && transport.ReadAddresses.Count == 2,
                "Deadline expiry performs no retries, rollback, or write.");
        }

        private static void AssertExtendedFailure<T>(
            FakeTransport transport, int expectedReads, Action<bool, string> assert, string message) where T : Exception
        {
            Throws<T>(delegate
            {
                new DragonflyR1SeMouseSettingsService(transport, Path.GetTempPath()).ReadExtendedPerformanceAsync(
                    CreateEndpoint(), TimeSpan.FromSeconds(3), CancellationToken.None).GetAwaiter().GetResult();
            }, assert, message);
            assert(transport.IdentityReads == 1 && transport.ReadAddresses.Count == expectedReads &&
                transport.WriteCount == 0, "Extended read failures stop at the failing boundary.");
        }

        private static void Throws<T>(Action action, Action<bool, string> assert, string message) where T : Exception
        {
            bool rejected = false;
            try { action(); }
            catch (T) { rejected = true; }
            assert(rejected, message);
        }

        private static void ExtendedReadRetainsTargetFields(Action<bool, string> assert)
        {
            FakeTransport transport = new FakeTransport(
                new byte[] { 1, 84, 3, 82, 0, 85 },
                new byte[] { 8, 77, 1, 84, 90, 251, 0, 85, 2, 83 });
            transport.RawStatus = 0x7F;
            DragonflyR1SePerformanceObservation result =
                new DragonflyR1SeMouseSettingsService(transport, Path.GetTempPath())
                    .ReadExtendedPerformanceAsync(
                        new HidEndpoint("atk-extended-performance", 0x3554, 0xF58F, 0xFF02, 2, 17, 17, 0),
                        TimeSpan.FromSeconds(3), CancellationToken.None).GetAwaiter().GetResult();
            assert(transport.IdentityReads == 1 && transport.ReadAddresses.Count == 2 &&
                transport.ReadAddresses[0] == 0xA9 && transport.ReadAddresses[1] == 0xB3 &&
                transport.WriteCount == 0, "Extended performance reads identity and exactly two official blocks.");
            assert(result.MotionSync == true && result.LinearCorrection == false && result.RippleControl == null &&
                result.SleepSeconds == 900 && result.DebounceRawCode == 8,
                "Official UI values decode only recognized booleans and sleep codes.");
            assert(result.BeforeRawStatusCode == 0x7F && result.AfterRawStatusCode == 0x7F &&
                result.SensorSleepEnabledRawCode == 1 && result.SensorSleepTimeRawCode == 90 &&
                result.SensorModeRawCode == 0 && result.RfTxTimeRawCode == 0xEE,
                "After-performance fields and unknown RF values remain exact raw observations.");
            byte[] raw = result.CopyAfterBlock();
            raw[8] = 0;
            assert(result.RfTxTimeRawCode == 0xEE, "Extended raw performance baselines are immutable.");
            assert(BytesEqual(DragonflyR1SeMouseSettingsCodec.CreateAfterPerformanceReadRequest(),
                new byte[] { 8, 8, 0, 0, 0xB3, 10, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0x88 }),
                "After-performance getter matches the fixed official B3 read envelope.");
            byte[] invalid = CreateResponse(0xB3, new byte[] { 0, 85, 1, 84, 6, 79, 0, 85, 0, 84 });
            byte[] ignored;
            byte status;
            assert(!DragonflyR1SeMouseSettingsCodec.TryParseAfterPerformanceReadResponse(
                invalid, out ignored, out status), "A valid frame checksum cannot hide a corrupt performance pair.");
            Throws<ArgumentException>(delegate
            {
                DragonflyR1SeMouseSettingsCodec.CreateWriteRequest(0xB3, result.CopyAfterBlock());
            }, assert, "Adding the B3 getter does not expand the generic EEPROM write whitelist.");
        }

        private static void PreservesRawPerformanceFieldsAndStatus(Action<bool, string> assert)
        {
            FakeTransport transport = new FakeTransport { RawStatus = 0x7F };
            DragonflyR1SeMouseSettings settings =
                new DragonflyR1SeMouseSettingsService(transport, Path.GetTempPath())
                    .ReadAsync(CreateEndpoint(), TimeSpan.FromSeconds(3), CancellationToken.None)
                    .GetAwaiter().GetResult();
            assert(settings.MotionSyncRawCode == 10 && settings.CloseLedTimeRawCode == 11 &&
                settings.LinearCorrectionRawCode == 12 && settings.RippleControlRawCode == 13,
                "Official performance offsets remain raw codes without assumed units or boolean values.");
            assert(settings.MainRawStatusCode == 0x7F && settings.PerformanceRawStatusCode == 0x7F,
                "Settings observations preserve unknown commandStatus without calling it success.");
            assert(transport.WriteCount == 0, "Raw performance observations send no write.");
            byte[] invalidLength =
            {
                8, 8, 0, 0, 0, 11, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 58
            };
            byte[] ignored;
            assert(!DragonflyR1SeMouseSettingsCodec.TryParseReadResponse(invalidLength, 0, 11, out ignored),
                "Invalid EEPROM lengths reject before copying response data.");
        }

        private static void PublicWritesAreBlockedBeforeHid(Action<bool, string> assert)
        {
            FakeTransport transport = new FakeTransport();
            DragonflyR1SeMouseSettings baseline;
            DragonflyR1SeMouseSettingsCodec.TryCreateSettings(
                transport.MainBlock, transport.PerformanceBlock, out baseline);
            bool rejected = false;
            try
            {
                new DragonflyR1SeMouseSettingsService(transport, Path.GetTempPath())
                    .ApplyAsync(CreateEndpoint(), baseline, 500, 1, 8,
                        TimeSpan.FromSeconds(3), CancellationToken.None).GetAwaiter().GetResult();
            }
            catch (InvalidOperationException)
            {
                rejected = true;
            }
            assert(rejected && transport.ReadAddresses.Count == 0 && transport.WriteCount == 0,
                "Public ATK settings writes reject unverified paths before any HID call.");
        }

        private static void ReadsOnlyEvidencedBlocksAndPreservesUnknownBytes(
            Action<bool, string> assert)
        {
            string backupDirectory = Path.Combine(
                Path.GetTempPath(),
                "PulseDrive-AtkPerformance-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(backupDirectory);
            try
            {
                FakeTransport transport = new FakeTransport();
                DragonflyR1SeMouseSettings settings =
                    new DragonflyR1SeMouseSettingsService(
                        transport,
                        backupDirectory)
                        .ReadAsync(
                            CreateEndpoint(),
                            TimeSpan.FromSeconds(3),
                            CancellationToken.None)
                        .GetAwaiter()
                        .GetResult();

                assert(transport.ReadAddresses.Count == 2 &&
                       transport.ReadAddresses[0] == DragonflyR1SeMouseSettingsCodec.MainAddress &&
                       transport.ReadAddresses[1] == DragonflyR1SeMouseSettingsCodec.PerformanceAddress,
                    "ATK settings reads only the evidenced main and performance blocks.");
                assert(BytesEqual(
                        transport.PerformanceBlock,
                        settings.CopyPerformanceBlock()),
                    "Unmapped ATK performance bytes remain available without interpretation.");
                assert(transport.WriteCount == 0,
                    "Reading unmapped performance settings sends no EEPROM write.");
                assert(Directory.GetFiles(backupDirectory).Length == 0,
                    "A read-only settings query creates no write backup.");
            }
            finally
            {
                Directory.Delete(backupDirectory, true);
            }
        }

        private static void ReadsCapturedWirelessSettingsSample(
            Action<bool, string> assert)
        {
            byte[] mainBlock = { 1, 84, 4, 81, 3, 82 };
            byte[] performanceBlock = { 8, 77, 1, 84, 6, 79, 0, 85, 0, 85 };
            FakeTransport transport = new FakeTransport(mainBlock, performanceBlock);
            DragonflyR1SeMouseSettings settings =
                new DragonflyR1SeMouseSettingsService(
                    transport,
                    Path.GetTempPath())
                    .ReadAsync(
                        CreateEndpoint(),
                        TimeSpan.FromSeconds(3),
                        CancellationToken.None)
                    .GetAwaiter()
                    .GetResult();

            assert(settings.ReportRateHertz == 1000,
                "Captured ATK wireless settings decode to 1000 Hz.");
            assert(settings.DpiStageCount == 4 && settings.CurrentDpiStage == 4,
                "Captured ATK wireless settings decode four stages and current stage four.");
            assert(settings.DebounceMilliseconds == 8,
                "Captured ATK wireless settings decode 8 ms debounce.");
            assert(transport.WriteCount == 0,
                "Reading the captured ATK wireless settings sample performs no write.");
        }

        private static HidEndpoint CreateEndpoint()
        {
            return new HidEndpoint(
                @"\\?\hid#atk-mouse-performance-tests",
                0x3554,
                0xF58F,
                0xFF02,
                0x0002,
                17,
                17,
                0);
        }

        private static byte[] CreateResponse(int address, byte[] payload)
        {
            byte[] report = new byte[17];
            report[0] = 0x08;
            report[1] = 0x08;
            report[3] = (byte)(address >> 8);
            report[4] = (byte)address;
            report[5] = (byte)payload.Length;
            Buffer.BlockCopy(payload, 0, report, 6, payload.Length);
            int sum = 0;
            for (int index = 0; index < report.Length - 1; index++)
            {
                sum += report[index];
            }
            report[report.Length - 1] = unchecked((byte)(0x55 - sum));
            return report;
        }

        private static bool BytesEqual(byte[] left, byte[] right)
        {
            if (left == null || right == null || left.Length != right.Length)
            {
                return false;
            }
            for (int index = 0; index < left.Length; index++)
            {
                if (left[index] != right[index])
                {
                    return false;
                }
            }
            return true;
        }

        private sealed class FakeTransport : IHidTransport
        {
            public readonly byte[] MainBlock;
            public readonly byte[] PerformanceBlock;
            public readonly List<int> ReadAddresses = new List<int>();
            public int WriteCount;
            public byte RawStatus;
            public int IdentityReads;
            public bool UnknownIdentity;
            public int CorruptAddress = -1;
            public Action<int> AfterResponse;

            public FakeTransport()
                : this(
                    new byte[] { 1, 84, 3, 82, 0, 85 },
                    new byte[] { 5, 80, 10, 75, 11, 74, 12, 73, 13, 72 })
            {
            }

            public FakeTransport(byte[] mainBlock, byte[] performanceBlock)
            {
                MainBlock = (byte[])mainBlock.Clone();
                PerformanceBlock = (byte[])performanceBlock.Clone();
            }

            public Task<IList<HidEndpoint>> EnumerateAsync(
                CancellationToken cancellationToken)
            {
                throw new NotSupportedException();
            }

            public Task<byte[]> ExchangeAsync(
                HidEndpoint endpoint,
                byte[] request,
                TimeSpan timeout,
                CancellationToken cancellationToken)
            {
                if (cancellationToken.IsCancellationRequested)
                {
                    return Task.FromCanceled<byte[]>(cancellationToken);
                }
                if (request != null && request.Length == 17 && request[1] == 0x10)
                {
                    IdentityReads++;
                    byte[] identity = { 8, 0x10, 0, 0, 0, 0, 2, 0x1F, 0, 0, 0, 0, 0, 0, 0, 0, 0x1C };
                    if (UnknownIdentity) { identity[6] = 3; identity[16]--; }
                    if (AfterResponse != null) AfterResponse(-1);
                    return Task.FromResult(identity);
                }
                if (request == null ||
                    request.Length != 17 ||
                    request[1] != 0x08)
                {
                    if (request != null && request.Length == 17 && request[1] == 0x07)
                    {
                        WriteCount++;
                    }
                    throw new InvalidDataException("Unexpected ATK test request.");
                }

                int address = (request[3] << 8) | request[4];
                ReadAddresses.Add(address);
                if (address == DragonflyR1SeMouseSettingsCodec.MainAddress)
                {
                    return Task.FromResult(Response(address, MainBlock));
                }
                if (address == DragonflyR1SeMouseSettingsCodec.PerformanceAddress)
                {
                    return Task.FromResult(Response(address, PerformanceBlock));
                }
                if (address == 0xB3)
                    return Task.FromResult(Response(address, new byte[] { 0, 85, 1, 84, 90, 251, 0, 85, 0xEE, 0x67 }));
                throw new InvalidDataException("Unexpected ATK test EEPROM address.");
            }

            private byte[] Response(int address, byte[] block)
            {
                byte[] response = CreateResponse(address, block);
                response[2] = RawStatus;
                response[16] = unchecked((byte)(response[16] - RawStatus));
                if (address == CorruptAddress) response[16] ^= 1;
                if (AfterResponse != null) AfterResponse(address);
                return response;
            }

            public Task SendAsync(
                HidEndpoint endpoint,
                byte[] request,
                TimeSpan timeout,
                CancellationToken cancellationToken)
            {
                throw new NotSupportedException();
            }

            public Task<IList<byte[]>> ExchangeManyAsync(
                HidEndpoint endpoint,
                byte[] request,
                int responseCount,
                TimeSpan timeout,
                CancellationToken cancellationToken)
            {
                throw new NotSupportedException();
            }
        }
    }
}
