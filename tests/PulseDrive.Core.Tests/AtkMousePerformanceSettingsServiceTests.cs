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
                throw new InvalidDataException("Unexpected ATK test EEPROM address.");
            }

            private byte[] Response(int address, byte[] block)
            {
                byte[] response = CreateResponse(address, block);
                response[2] = RawStatus;
                response[16] = unchecked((byte)(response[16] - RawStatus));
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
