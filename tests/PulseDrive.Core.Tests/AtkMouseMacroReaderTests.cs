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
    internal static class AtkMouseMacroReaderTests
    {
        internal static void Run(Action<bool, string> assert)
        {
            if (assert == null)
            {
                throw new ArgumentNullException("assert");
            }

            ReaderReadsAllOfficialGetterSlotsOnce(assert);
            ReaderPreservesMacroActionsWithoutLoggingThem(assert);
            ReaderReadsMixedSlotLengthsWithoutCrossingBoundaries(assert);
            ReaderRejectsUnsupportedEndpointsWithoutIo(assert);
            ReaderRejectsDongleEndpointWithoutIo(assert);
            ReaderStopsAfterAnInvalidResponseWithoutRetry(assert);
            ReaderRejectsUnknownIdentity(assert);
            SnapshotRetainsExactlyObservedFrames(assert);
            ReaderHonorsFinalCancellationAndDeadline(assert);
        }

        private static void SnapshotRetainsExactlyObservedFrames(Action<bool, string> assert)
        {
            FakeTransport transport = new FakeTransport();
            byte[] header = CreateResponse(
                DragonflyR1SeMouseMacroCodec.CreateReadPlan(0, 0)[0], new byte[] { 1 });
            header[2] = 0x7F;
            header[7] = 0xAA;
            SetChecksum(header);
            transport.Enqueue(header);
            // Count 1 + event 81 06 00 01 02 + checksum CA = 55 mod 256.
            byte[] actions = { 0x81, 6, 0, 1, 2, 0xCA, 0xAA, 0xBB, 0xCC, 0xDD };
            transport.Enqueue(CreateResponse(DragonflyR1SeMouseMacroCodec.CreateReadPlan(0, 1)[1], actions));
            for (int slot = 1; slot < 7; slot++)
                transport.Enqueue(CreateResponse(
                    DragonflyR1SeMouseMacroCodec.CreateReadPlan(slot, 0)[0], new byte[] { 0 }));
            DragonflyR1SeMouseMacroObservation result = new DragonflyR1SeMouseMacroReader(transport)
                .ReadObservationAsync(CreateEndpoint(), TimeSpan.FromSeconds(3), CancellationToken.None)
                .GetAwaiter().GetResult();
            assert(result.Identity.Mid == 0x1D && result.Macros.Count == 7 && result.Blocks.Count == 8 &&
                transport.Requests.Count == 9, "Macro snapshots retain identity without expanding the official read plan.");
            assert(result.Blocks[0].RawStatusCode == 0x7F && result.Blocks[0].Address == 0x31F &&
                result.Blocks[0].Length == 1 && result.Blocks[0].CopyRawReport()[7] == 0xAA &&
                result.Blocks[1].CopyRawReport()[15] == 0xDD,
                "Raw statuses, unused report bytes, odd-count checksum and padding remain exact observations.");
            byte[] copy = result.Blocks[0].CopyRawReport();
            copy[7] = 0;
            assert(result.Blocks[0].CopyRawReport()[7] == 0xAA &&
                result.Macros[0].DataChecksumValid == true && result.Macros[1].DataChecksumValid == null,
                "Observed checksums distinguish verified data from unavailable bytes and keep immutable frames.");
            DragonflyR1SeMouseMacroSnapshot snapshot = DragonflyR1SeMouseMacroSnapshotCodec.Create(
                result, CreateEndpoint(), DateTimeOffset.UtcNow);
            assert(snapshot.Mid == result.Identity.Mid && snapshot.ObservedBlocks.Count == 8 &&
                snapshot.ObservedBlocks[0].RawReport == BitConverter.ToString(header).Replace("-", "") &&
                snapshot.ObservedBlocks[0].RawStatusCode == 0x7F &&
                snapshot.Slots[0].DataChecksumValid == true && snapshot.Slots[1].DataChecksumValid == null,
                "Evidence export takes identity, checksums and full frames from the same transaction.");
            string json = DragonflyR1SeMouseMacroSnapshotCodec.Serialize(result, CreateEndpoint(), DateTimeOffset.UtcNow);
            assert(json.Contains("\"ObservedBlocks\"") && json.Contains("\"RawStatusCode\":127") &&
                json.Contains("\"DataChecksumValid\":null"),
                "Serialized read evidence includes raw status and distinguishes missing data checksums.");
        }

        private static void ReaderHonorsFinalCancellationAndDeadline(Action<bool, string> assert)
        {
            foreach (bool cancel in new[] { false, true })
            {
                using (CancellationTokenSource cancellation = new CancellationTokenSource())
                {
                    FakeTransport transport = new FakeTransport();
                    for (int slot = 0; slot < 7; slot++)
                        transport.Enqueue(CreateResponse(
                            DragonflyR1SeMouseMacroCodec.CreateReadPlan(slot, 0)[0], new byte[] { 0 }));
                    transport.AfterResponse = delegate
                    {
                        if (transport.Requests.Count == 8)
                        {
                            if (cancel) cancellation.Cancel();
                            else Thread.Sleep(150);
                        }
                    };
                    bool stopped = false;
                    try
                    {
                        new DragonflyR1SeMouseMacroReader(transport).ReadObservationAsync(
                            CreateEndpoint(), cancel ? TimeSpan.FromSeconds(3) : TimeSpan.FromMilliseconds(100),
                            cancellation.Token).GetAwaiter().GetResult();
                    }
                    catch (OperationCanceledException) { stopped = cancel; }
                    catch (TimeoutException) { stopped = !cancel; }
                    assert(stopped && transport.Requests.Count == 8,
                        "A final canceled or expired macro response produces no successful snapshot or retry.");
                }
            }
        }

        private static void ReaderReadsAllOfficialGetterSlotsOnce(Action<bool, string> assert)
        {
            FakeTransport transport = new FakeTransport();
            for (int slot = 0; slot < DragonflyR1SeMouseMacroCodec.ReadableSlotCount; slot++)
            {
                DragonflyR1SeMouseMacroReadBlock header =
                    DragonflyR1SeMouseMacroCodec.CreateReadPlan(slot, 0)[0];
                transport.Enqueue(CreateResponse(header, new byte[] { 0 }));
            }

            IList<DragonflyR1SeMouseMacro> macros =
                new DragonflyR1SeMouseMacroReader(transport)
                    .ReadAsync(CreateEndpoint(), TimeSpan.FromSeconds(2), CancellationToken.None)
                    .GetAwaiter()
                    .GetResult();

            assert(macros.Count == 7,
                "ATK macro reader returns only the seven slots exposed by the official getter.");
            assert(transport.Requests.Count == 8,
                "ATK macro reader checks identity then reads empty slots once each.");
            assert(transport.Requests[0][1] == 0x10 &&
                   transport.Requests[1][1] == DragonflyR1SeMouseMacroCodec.GetEepromCommand &&
                   transport.Requests[7][1] == DragonflyR1SeMouseMacroCodec.GetEepromCommand,
                "ATK macro reader sends identity and EEPROM read commands.");
            for (int slot = 0; slot < macros.Count; slot++)
            {
                assert(macros[slot].SlotIndex == slot && macros[slot].ActionCount == 0,
                    "ATK macro reader preserves the slot index and empty action count.");
            }
        }

        private static void ReaderPreservesMacroActionsWithoutLoggingThem(Action<bool, string> assert)
        {
            FakeTransport transport = new FakeTransport();
            DragonflyR1SeMouseMacroReadBlock countHeader =
                DragonflyR1SeMouseMacroCodec.CreateReadPlan(0, 0)[0];
            transport.Enqueue(CreateResponse(countHeader, new byte[] { 1 }));

            DragonflyR1SeMouseMacroReadBlock actionBlock =
                DragonflyR1SeMouseMacroCodec.CreateReadPlan(0, 1)[1];
            transport.Enqueue(CreateResponse(
                actionBlock,
                new byte[] { 0x81, 0x12, 0x34, 0x00, 0x05, 0x00, 0xAA, 0xBB, 0xCC, 0xDD }));
            for (int slot = 1; slot < DragonflyR1SeMouseMacroCodec.ReadableSlotCount; slot++)
            {
                transport.Enqueue(CreateResponse(
                    DragonflyR1SeMouseMacroCodec.CreateReadPlan(slot, 0)[0],
                    new byte[] { 0 }));
            }

            IList<DragonflyR1SeMouseMacro> macros =
                new DragonflyR1SeMouseMacroReader(transport)
                    .ReadAsync(CreateEndpoint(), TimeSpan.FromSeconds(2), CancellationToken.None)
                    .GetAwaiter()
                    .GetResult();

            assert(macros[0].ActionCount == 1 && macros[0].Actions.Count == 1,
                "ATK macro reader returns the declared action count only.");
            assert(macros[0].Actions[0].IsDown &&
                   macros[0].Actions[0].Value1 == 0x12 &&
                   macros[0].Actions[0].Delay == 5,
                "ATK macro reader decodes one record and discards the padded second record.");
            assert(transport.Requests.Count == 9 &&
                   transport.Requests[2][3] == 0x03 &&
                   transport.Requests[2][4] == 0x20,
                "ATK macro reader fetches action data from slot offset 0x20.");
        }

        private static void ReaderReadsMixedSlotLengthsWithoutCrossingBoundaries(
            Action<bool, string> assert)
        {
            byte[] actionCounts = { 1, 0, 3, 2, 69, 70, 1 };
            FakeTransport transport = new FakeTransport();
            for (int slot = 0; slot < actionCounts.Length; slot++)
            {
                IList<DragonflyR1SeMouseMacroReadBlock> plan =
                    DragonflyR1SeMouseMacroCodec.CreateReadPlan(slot, actionCounts[slot]);
                transport.Enqueue(CreateResponse(plan[0], new byte[] { actionCounts[slot] }));
                for (int blockIndex = 1; blockIndex < plan.Count; blockIndex++)
                {
                    byte[] actionData = new byte[DragonflyR1SeMouseMacroCodec.ActionBlockLength];
                    for (int dataIndex = 0; dataIndex < actionData.Length; dataIndex++)
                    {
                        actionData[dataIndex] = (byte)(slot + blockIndex + dataIndex);
                    }
                    transport.Enqueue(CreateResponse(plan[blockIndex], actionData));
                }
            }

            IList<DragonflyR1SeMouseMacro> macros =
                new DragonflyR1SeMouseMacroReader(transport)
                    .ReadAsync(CreateEndpoint(), TimeSpan.FromSeconds(5), CancellationToken.None)
                    .GetAwaiter()
                    .GetResult();

            int requestIndex = 1;
            for (int slot = 0; slot < actionCounts.Length; slot++)
            {
                DragonflyR1SeMouseMacro macro = macros[slot];
                assert(
                    macro.SlotIndex == slot &&
                    macro.ActionCount == actionCounts[slot] &&
                    macro.Actions.Count == actionCounts[slot],
                    "ATK macro reader preserves each mixed slot's declared action count.");

                IList<DragonflyR1SeMouseMacroReadBlock> plan =
                    DragonflyR1SeMouseMacroCodec.CreateReadPlan(slot, actionCounts[slot]);
                int slotBase = DragonflyR1SeMouseMacroCodec.GetReadableSlotAddress(slot);
                for (int blockIndex = 0; blockIndex < plan.Count; blockIndex++)
                {
                    DragonflyR1SeMouseMacroReadBlock block = plan[blockIndex];
                    byte[] request = transport.Requests[requestIndex++];
                    int requestAddress = (request[3] << 8) | request[4];
                    assert(
                        request[0] == DragonflyR1SeMouseMacroCodec.ReportId &&
                        request[1] == DragonflyR1SeMouseMacroCodec.GetEepromCommand &&
                        requestAddress == block.Address &&
                        request[5] == block.Length,
                        "ATK macro reader issues the expected count/action block in slot order.");
                    assert(
                        block.Address >= slotBase &&
                        block.Address - slotBase + block.Length <= DragonflyR1SeMouseMacroCodec.SlotLength,
                        "ATK macro read block remains inside its official slot boundary.");
                }
            }

            assert(
                requestIndex == transport.Requests.Count,
                "ATK macro reader performs no extra reads after the seven slots.");
        }

        private static void ReaderRejectsUnsupportedEndpointsWithoutIo(Action<bool, string> assert)
        {
            FakeTransport transport = new FakeTransport();
            bool rejected = false;
            try
            {
                new DragonflyR1SeMouseMacroReader(transport)
                    .ReadAsync(
                        new HidEndpoint(
                            @"\\?\hid#atk-feature-only-test",
                            0x3554,
                            0xF58E,
                            0xFF04,
                            0x0002,
                            0,
                            0,
                            8),
                        TimeSpan.FromSeconds(2),
                        CancellationToken.None)
                    .GetAwaiter()
                    .GetResult();
            }
            catch (InvalidOperationException)
            {
                rejected = true;
            }

            assert(rejected && transport.Requests.Count == 0,
                "ATK macro reader rejects feature-only endpoints before sending a request.");

            FakeTransport mixedTransport = new FakeTransport();
            bool mixedRejected = false;
            try
            {
                new DragonflyR1SeMouseMacroReader(mixedTransport)
                    .ReadAsync(
                        new HidEndpoint(
                            @"\\?\hid#atk-mixed-feature-test",
                            0x3554,
                            0xF58F,
                            0xFF02,
                            0x0002,
                            17,
                            17,
                            8),
                        TimeSpan.FromSeconds(2),
                        CancellationToken.None)
                    .GetAwaiter()
                    .GetResult();
            }
            catch (InvalidOperationException)
            {
                mixedRejected = true;
            }

            assert(mixedRejected && mixedTransport.Requests.Count == 0,
                "ATK macro reader rejects an FF02 endpoint with an unobserved feature report.");
        }

        private static void ReaderRejectsDongleEndpointWithoutIo(Action<bool, string> assert)
        {
            FakeTransport transport = new FakeTransport();
            bool rejected = false;
            try
            {
                new DragonflyR1SeMouseMacroReader(transport)
                    .ReadAsync(
                        new HidEndpoint(
                            @"\\?\hid#atk-dongle-test",
                            0x3554,
                            0xF58E,
                            0xFF02,
                            0x0002,
                            17,
                            17,
                            0),
                        TimeSpan.FromSeconds(2),
                        CancellationToken.None)
                    .GetAwaiter()
                    .GetResult();
            }
            catch (InvalidOperationException)
            {
                rejected = true;
            }

            assert(rejected && transport.Requests.Count == 0,
                "ATK macro reader rejects the dongle product ID before sending a request.");
        }

        private static void ReaderStopsAfterAnInvalidResponseWithoutRetry(Action<bool, string> assert)
        {
            FakeTransport transport = new FakeTransport();
            DragonflyR1SeMouseMacroReadBlock header =
                DragonflyR1SeMouseMacroCodec.CreateReadPlan(0, 0)[0];
            byte[] invalid = CreateResponse(header, new byte[] { 0 });
            invalid[1] = 0x07;
            SetChecksum(invalid);
            transport.Enqueue(invalid);

            bool rejected = false;
            try
            {
                new DragonflyR1SeMouseMacroReader(transport)
                    .ReadAsync(CreateEndpoint(), TimeSpan.FromSeconds(2), CancellationToken.None)
                    .GetAwaiter()
                    .GetResult();
            }
            catch (InvalidDataException)
            {
                rejected = true;
            }

            assert(rejected && transport.Requests.Count == 2,
                "ATK macro reader stops at the first invalid response and does not retry.");
        }

        private static void ReaderRejectsUnknownIdentity(Action<bool, string> assert)
        {
            FakeTransport transport = new FakeTransport { UnknownIdentity = true };
            bool rejected = false;
            try
            {
                new DragonflyR1SeMouseMacroReader(transport).ReadAsync(
                    CreateEndpoint(), TimeSpan.FromSeconds(2), CancellationToken.None)
                    .GetAwaiter().GetResult();
            }
            catch (InvalidDataException)
            {
                rejected = true;
            }
            assert(rejected && transport.Requests.Count == 1,
                "An unknown ATK identity stops before any macro EEPROM read.");
        }

        private static HidEndpoint CreateEndpoint()
        {
            return new HidEndpoint(
                @"\\?\hid#atk-macro-reader-test",
                0x3554,
                0xF58F,
                0xFF02,
                0x0002,
                17,
                17,
                0);
        }

        private static byte[] CreateResponse(
            DragonflyR1SeMouseMacroReadBlock block,
            byte[] data)
        {
            byte[] report = new byte[DragonflyR1SeMouseMacroCodec.ReportLength];
            report[0] = DragonflyR1SeMouseMacroCodec.ReportId;
            report[1] = DragonflyR1SeMouseMacroCodec.GetEepromCommand;
            report[3] = (byte)(block.Address >> 8);
            report[4] = (byte)block.Address;
            report[5] = (byte)block.Length;
            Buffer.BlockCopy(data, 0, report, 6, data.Length);
            SetChecksum(report);
            return report;
        }

        private static void SetChecksum(byte[] report)
        {
            int sum = 0;
            for (int index = 0; index < report.Length - 1; index++)
            {
                sum += report[index];
            }

            report[report.Length - 1] = unchecked((byte)(0x55 - sum));
        }

        private sealed class FakeTransport : IHidTransport
        {
            private readonly Queue<byte[]> _responses = new Queue<byte[]>();
            public readonly List<byte[]> Requests = new List<byte[]>();
            internal bool UnknownIdentity;
            internal Action AfterResponse;

            public void Enqueue(byte[] response)
            {
                _responses.Enqueue(response);
            }

            public Task<IList<HidEndpoint>> EnumerateAsync(CancellationToken cancellationToken)
            {
                return Task.FromResult<IList<HidEndpoint>>(new List<HidEndpoint>());
            }

            public Task<byte[]> ExchangeAsync(
                HidEndpoint endpoint,
                byte[] request,
                TimeSpan timeout,
                CancellationToken cancellationToken)
            {
                cancellationToken.ThrowIfCancellationRequested();
                Requests.Add((byte[])request.Clone());
                if (request[1] == 0x10)
                {
                    byte[] identity = { 8, 0x10, 0, 0, 0, 0, 2, 0x1D, 0, 0, 0, 0, 0, 0, 0, 0, 0x1E };
                    if (UnknownIdentity)
                    {
                        identity[6] = 0xFF;
                        SetChecksum(identity);
                    }
                    return Task.FromResult(identity);
                }
                if (_responses.Count == 0)
                {
                    throw new InvalidOperationException("No macro response was queued.");
                }

                byte[] response = (byte[])_responses.Dequeue().Clone();
                if (AfterResponse != null) AfterResponse();
                return Task.FromResult(response);
            }

            public Task SendAsync(
                HidEndpoint endpoint,
                byte[] request,
                TimeSpan timeout,
                CancellationToken cancellationToken)
            {
                throw new InvalidOperationException("The macro reader cannot write to the device.");
            }

            public Task<IList<byte[]>> ExchangeManyAsync(
                HidEndpoint endpoint,
                byte[] request,
                int responseCount,
                TimeSpan timeout,
                CancellationToken cancellationToken)
            {
                throw new InvalidOperationException("The macro reader uses single read exchanges.");
            }
        }
    }
}
