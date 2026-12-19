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
    internal static class AtkDeviceInfoTests
    {
        internal static void Run(Action<bool, string> assert)
        {
            if (assert == null)
            {
                throw new ArgumentNullException("assert");
            }

            FirmwareRequestMatchesOfficialReadCommand(assert);
            ConfigRequestMatchesOfficialReadCommand(assert);
            CurrentConfigSwitchCandidateMatchesWebHub(assert);
            FirmwareParserRejectsWrongFrames(assert);
            ConfigParserPreservesRawIndex(assert);
            ReaderUsesOnlyObservedInputOutputEndpoint(assert);
            ReaderStopsAfterFirstResponseCancellation(assert);
            ConnectionPreflightIsReadOnlyAndBounded(assert);
        }

        private static void ConnectionPreflightIsReadOnlyAndBounded(Action<bool, string> assert)
        {
            byte[] expected = { 8, 3, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0x4A };
            assert(BitConverter.ToString(DragonflyR1SeIdentityCodec.CreateOnlineReadRequest()) ==
                BitConverter.ToString(expected), "Online preflight matches the fixed official 03 frame.");
            foreach (byte status in new byte[] { 0, 1, 0x7F })
            {
                FakeHidTransport transport = new FakeHidTransport();
                byte[] response = CreateResponse(3, status, 0x12, 0x34, 0x56);
                response[2] = 0x6A;
                SetChecksum(response);
                transport.EnqueueResponse(response);
                transport.EnqueueResponse(CreateResponse(0x10, 2, 0x1F));
                DragonflyR1SeConnectionObservation result =
                    new DragonflyR1SeMouseSettingsService(transport, Path.GetTempPath())
                        .ReadConnectionAsync(CreateEndpoint(), TimeSpan.FromSeconds(3), CancellationToken.None)
                        .GetAwaiter().GetResult();
                assert(result.Online.MouseStatus == status && result.Online.RawStatusCode == 0x6A &&
                    result.Online.CopyRawReport()[9] == 0x56,
                    "Online observations preserve status and the complete RF payload.");
                assert(transport.Requests.Count == (status == 1 ? 2 : 1) &&
                    (status == 1 ? result.Identity.Mid == 0x1F : result.Identity == null),
                    "Only online byte 1 permits identity; offline and unknown codes stop.");
                byte[] copy = result.Online.CopyRawReport();
                copy[6] = 0xFF;
                assert(result.Online.MouseStatus == status, "Connection observations retain immutable raw frames.");
            }
            FakeHidTransport malformed = new FakeHidTransport();
            malformed.EnqueueResponse(CreateResponse(4, 1));
            bool rejected = false;
            try
            {
                new DragonflyR1SeMouseSettingsService(malformed, Path.GetTempPath())
                    .ReadConnectionAsync(CreateEndpoint(), TimeSpan.FromSeconds(3), CancellationToken.None)
                    .GetAwaiter().GetResult();
            }
            catch (InvalidDataException) { rejected = true; }
            assert(rejected && malformed.Requests.Count == 1,
                "Malformed preflight stops without initialization, identity, or EEPROM operations.");
            using (CancellationTokenSource cancellation = new CancellationTokenSource())
            {
                FakeHidTransport transport = new FakeHidTransport { CancelAfterFirstExchange = cancellation };
                transport.EnqueueResponse(CreateResponse(3, 1));
                bool cancelled = false;
                try
                {
                    new DragonflyR1SeMouseSettingsService(transport, Path.GetTempPath())
                        .ReadConnectionAsync(CreateEndpoint(), TimeSpan.FromSeconds(3), cancellation.Token)
                        .GetAwaiter().GetResult();
                }
                catch (OperationCanceledException) { cancelled = true; }
                assert(cancelled && transport.Requests.Count == 1,
                    "Canceling after online status sends no identity or hidden setup command.");
            }
            foreach (bool cancel in new[] { false, true })
            {
                using (CancellationTokenSource cancellation = new CancellationTokenSource())
                {
                    FakeHidTransport transport = new FakeHidTransport();
                    transport.EnqueueResponse(CreateResponse(3, 1));
                    transport.EnqueueResponse(CreateResponse(0x10, 2, 0x1F));
                    transport.AfterResponse = delegate
                    {
                        if (transport.Requests.Count != 2) return;
                        if (cancel) cancellation.Cancel();
                        else Thread.Sleep(150);
                    };
                    bool stopped = false;
                    try
                    {
                        new DragonflyR1SeMouseSettingsService(transport, Path.GetTempPath()).ReadConnectionAsync(
                            CreateEndpoint(), cancel ? TimeSpan.FromSeconds(3) : TimeSpan.FromMilliseconds(100),
                            cancellation.Token).GetAwaiter().GetResult();
                    }
                    catch (OperationCanceledException) { stopped = cancel; }
                    catch (TimeoutException) { stopped = !cancel; }
                    assert(stopped && transport.Requests.Count == 2,
                        "Connection preflight rejects a final identity response after cancellation or deadline.");
                }
            }
        }

        private static void FirmwareRequestMatchesOfficialReadCommand(Action<bool, string> assert)
        {
            byte[] request = DragonflyR1SeDeviceInfoCodec.CreateFirmwareVersionRequest();
            assert(request.Length == 17, "ATK firmware request has the observed report length");
            assert(request[0] == 0x08 && request[1] == 0x12, "ATK firmware request uses report ID 08 and command 12");
            assert(request[2] == 0 && request[3] == 0 && request[4] == 0 && request[5] == 0,
                "ATK firmware request keeps unused fields zero");
            assert(HasChecksum(request), "ATK firmware request uses the official 55 checksum");
        }

        private static void ConfigRequestMatchesOfficialReadCommand(Action<bool, string> assert)
        {
            byte[] request = DragonflyR1SeDeviceInfoCodec.CreateCurrentConfigIndexRequest();
            assert(request.Length == 17, "ATK current-config request has the observed report length");
            assert(request[0] == 0x08 && request[1] == 0x0E,
                "ATK current-config request uses report ID 08 and command 0E");
            assert(HasChecksum(request), "ATK current-config request uses the official 55 checksum");
        }

        private static void CurrentConfigSwitchCandidateMatchesWebHub(Action<bool, string> assert)
        {
            byte[] request =
                DragonflyR1SeDeviceInfoCodec.CreateCurrentConfigSwitchCandidateRequest(0x03);
            assert(request.Length == 17, "ATK profile-switch candidate has the observed report length");
            assert(request[0] == 0x08 && request[1] == 0x0F,
                "ATK Web HUB profile-switch candidate uses report ID 08 and command 0F");
            assert(request[2] == 0x00 && request[5] == 0x01 && request[6] == 0x03,
                "ATK Web HUB candidate keeps zero status and sets data length and index fields");
            assert(request[3] == 0 && request[4] == 0 &&
                   request[7] == 0 && request[15] == 0,
                "ATK Web HUB candidate leaves unused fields zero");
            assert(HasChecksum(request),
                "ATK Web HUB profile-switch candidate uses the 55 checksum");

            byte[] rawIndex =
                DragonflyR1SeDeviceInfoCodec.CreateCurrentConfigSwitchCandidateRequest(0xFF);
            assert(rawIndex[6] == 0xFF && HasChecksum(rawIndex),
                "ATK Web HUB candidate codec preserves an unvalidated raw index");

            DragonflyR1SeConfigSwitchPlan plan =
                DragonflyR1SeDeviceInfoCodec.CreateCurrentConfigSwitchPlan(0x01, 0x03);
            assert(plan.RequiresSwitch &&
                   plan.CurrentIndex == 0x01 &&
                   plan.TargetIndex == 0x03,
                "ATK offline config plan records the original and target raw indices");
            assert(plan.CreateSwitchCandidateRequest()[1] == 0x0F &&
                   plan.CreateSwitchCandidateRequest()[6] == 0x03 &&
                   plan.CreateReadbackRequest()[1] == 0x0E &&
                   plan.CreateRollbackCandidateRequest()[1] == 0x0F &&
                   plan.CreateRollbackCandidateRequest()[6] == 0x01,
                "ATK offline config plan provides switch, readback, and rollback candidate frames");

            byte[] matchingReadback = CreateResponse(
                DragonflyR1SeDeviceInfoCodec.GetCurrentConfigCommand,
                0x03);
            matchingReadback[2] = 0x7F;
            SetChecksum(matchingReadback);
            byte rawStatusCode;
            assert(plan.TryMatchTargetReadback(matchingReadback, out rawStatusCode) &&
                   rawStatusCode == 0x7F,
                "ATK offline plan matches the target index while preserving unknown readback status");

            byte[] mismatchedReadback = CreateResponse(
                DragonflyR1SeDeviceInfoCodec.GetCurrentConfigCommand,
                0x02);
            assert(!plan.TryMatchTargetReadback(mismatchedReadback, out rawStatusCode),
                "ATK offline plan rejects a readback with a different current index");
            byte[] originalReadback = CreateResponse(
                DragonflyR1SeDeviceInfoCodec.GetCurrentConfigCommand,
                0x01);
            assert(plan.TryMatchOriginalReadback(originalReadback, out rawStatusCode),
                "ATK offline plan can recognize the original index for recovery review");

            DragonflyR1SeConfigSwitchPlan noOpPlan =
                DragonflyR1SeDeviceInfoCodec.CreateCurrentConfigSwitchPlan(0x03, 0x03);
            assert(!noOpPlan.RequiresSwitch &&
                   noOpPlan.CreateSwitchCandidateRequest() == null &&
                   noOpPlan.CreateRollbackCandidateRequest() == null &&
                   noOpPlan.CreateReadbackRequest()[1] == 0x0E,
                "ATK offline config plan avoids redundant switch and rollback candidates");
        }

        private static void FirmwareParserRejectsWrongFrames(Action<bool, string> assert)
        {
            byte[] response = CreateResponse(DragonflyR1SeDeviceInfoCodec.GetMouseVersionCommand);
            response[6] = 0xA3;
            response[7] = 0x0C;
            SetChecksum(response);

            byte major;
            byte minor;
            byte rawStatus;
            assert(
                DragonflyR1SeDeviceInfoCodec.TryParseFirmwareVersionResponse(
                    response,
                    out major,
                    out minor,
                    out rawStatus) &&
                major == 0xA3 && minor == 0x0C,
                "ATK firmware parser preserves both raw version bytes");
            assert(rawStatus == 0x00,
                "ATK firmware parser preserves the uninterpreted status byte");

            assert(!DragonflyR1SeDeviceInfoCodec.TryParseFirmwareVersionResponse(null, out major, out minor),
                "ATK firmware parser rejects null");
            assert(!DragonflyR1SeDeviceInfoCodec.TryParseFirmwareVersionResponse(
                new byte[16],
                out major,
                out minor),
                "ATK firmware parser rejects wrong report length");

            byte[] wrongId = (byte[])response.Clone();
            wrongId[0] = 0x07;
            SetChecksum(wrongId);
            assert(!DragonflyR1SeDeviceInfoCodec.TryParseFirmwareVersionResponse(wrongId, out major, out minor),
                "ATK firmware parser rejects wrong report ID");

            byte[] wrongCommand = (byte[])response.Clone();
            wrongCommand[1] = DragonflyR1SeDeviceInfoCodec.GetCurrentConfigCommand;
            SetChecksum(wrongCommand);
            assert(!DragonflyR1SeDeviceInfoCodec.TryParseFirmwareVersionResponse(
                wrongCommand,
                out major,
                out minor),
                "ATK firmware parser rejects wrong command");

            byte[] unknownStatus = (byte[])response.Clone();
            unknownStatus[2] = 0x7F;
            SetChecksum(unknownStatus);
            assert(DragonflyR1SeDeviceInfoCodec.TryParseFirmwareVersionResponse(
                unknownStatus,
                out major,
                out minor),
                "ATK firmware parser does not invent command-status semantics");
            assert(DragonflyR1SeDeviceInfoCodec.TryParseFirmwareVersionResponse(
                unknownStatus,
                out major,
                out minor,
                out rawStatus) &&
                rawStatus == 0x7F,
                "ATK firmware parser retains an unknown status value");

            byte[] badChecksum = (byte[])response.Clone();
            badChecksum[16] ^= 0x01;
            assert(!DragonflyR1SeDeviceInfoCodec.TryParseFirmwareVersionResponse(
                badChecksum,
                out major,
                out minor),
                "ATK firmware parser rejects checksum mismatch");
        }

        private static void ConfigParserPreservesRawIndex(Action<bool, string> assert)
        {
            byte[] response = CreateResponse(DragonflyR1SeDeviceInfoCodec.GetCurrentConfigCommand);
            response[6] = 0xFF;
            SetChecksum(response);

            byte index;
            byte rawStatus;
            assert(
                DragonflyR1SeDeviceInfoCodec.TryParseCurrentConfigIndexResponse(
                    response,
                    out index,
                    out rawStatus) &&
                index == 0xFF,
                "ATK config parser preserves the raw index without inventing a range");
            assert(rawStatus == 0x00,
                "ATK config parser preserves the uninterpreted status byte");
            assert(!DragonflyR1SeDeviceInfoCodec.TryParseCurrentConfigIndexResponse(null, out index),
                "ATK config parser rejects null");
            assert(!DragonflyR1SeDeviceInfoCodec.TryParseCurrentConfigIndexResponse(
                new byte[16],
                out index),
                "ATK config parser rejects wrong report length");

            byte[] wrongId = (byte[])response.Clone();
            wrongId[0] = 0x07;
            SetChecksum(wrongId);
            assert(!DragonflyR1SeDeviceInfoCodec.TryParseCurrentConfigIndexResponse(wrongId, out index),
                "ATK config parser rejects wrong report ID");

            byte[] wrongCommand = (byte[])response.Clone();
            wrongCommand[1] = DragonflyR1SeDeviceInfoCodec.GetMouseVersionCommand;
            SetChecksum(wrongCommand);
            assert(!DragonflyR1SeDeviceInfoCodec.TryParseCurrentConfigIndexResponse(wrongCommand, out index),
                "ATK config parser rejects wrong command");

            byte[] unknownStatus = (byte[])response.Clone();
            unknownStatus[2] = 0x7F;
            SetChecksum(unknownStatus);
            assert(DragonflyR1SeDeviceInfoCodec.TryParseCurrentConfigIndexResponse(unknownStatus, out index),
                "ATK config parser does not invent command-status semantics");
            assert(DragonflyR1SeDeviceInfoCodec.TryParseCurrentConfigIndexResponse(
                unknownStatus,
                out index,
                out rawStatus) &&
                rawStatus == 0x7F,
                "ATK config parser retains an unknown status value");

            byte[] badChecksum = (byte[])response.Clone();
            badChecksum[16] ^= 0x01;
            assert(!DragonflyR1SeDeviceInfoCodec.TryParseCurrentConfigIndexResponse(badChecksum, out index),
                "ATK config parser rejects checksum mismatch");
        }

        private static void ReaderUsesOnlyObservedInputOutputEndpoint(Action<bool, string> assert)
        {
            FakeHidTransport transport = new FakeHidTransport();
            byte[] firmwareResponse = CreateResponse(
                DragonflyR1SeDeviceInfoCodec.GetMouseVersionCommand,
                0x02,
                0x04);
            firmwareResponse[2] = 0x6A;
            SetChecksum(firmwareResponse);
            transport.EnqueueResponse(firmwareResponse);
            byte[] configResponse = CreateResponse(
                DragonflyR1SeDeviceInfoCodec.GetCurrentConfigCommand,
                0x00);
            configResponse[2] = 0x6B;
            SetChecksum(configResponse);
            transport.EnqueueResponse(configResponse);
            DragonflyR1SeDeviceInfo info = new DragonflyR1SeDeviceInfoReader(transport)
                .ReadAsync(CreateEndpoint(), TimeSpan.FromSeconds(2), CancellationToken.None)
                .GetAwaiter()
                .GetResult();

            assert(info.FirmwareMajor == 0x02 && info.FirmwareMinor == 0x04,
                "ATK info reader returns original firmware bytes");
            assert(info.FirmwareRawStatusCode == 0x6A,
                "ATK info reader returns the raw firmware status byte");
            assert(info.FirmwareVersion == "2.04",
                "ATK info reader formats firmware using the official hexadecimal convention");
            assert(info.CurrentConfigIndex == 0,
                "ATK info reader preserves the raw current-config index");
            assert(info.CurrentConfigRawStatusCode == 0x6B,
                "ATK info reader returns the raw config status byte");
            assert(transport.Requests.Count == 2 &&
                   transport.Requests[0][1] == DragonflyR1SeDeviceInfoCodec.GetMouseVersionCommand &&
                   transport.Requests[1][1] == DragonflyR1SeDeviceInfoCodec.GetCurrentConfigCommand,
                "ATK info reader issues only the two read commands");

            FakeHidTransport featureOnly = new FakeHidTransport();
            bool rejected = false;
            try
            {
                new DragonflyR1SeDeviceInfoReader(featureOnly)
                    .ReadAsync(
                        new HidEndpoint(@"\\?\hid#atk-feature-only-test", 0x3554, 0xF58E, 0xFF04, 0x0002, 0, 0, 8),
                        TimeSpan.FromSeconds(2),
                        CancellationToken.None)
                    .GetAwaiter()
                    .GetResult();
            }
            catch (InvalidOperationException)
            {
                rejected = true;
            }
            assert(rejected && featureOnly.Requests.Count == 0,
                "ATK info reader rejects FF04 feature-only endpoints without I/O");

            FakeHidTransport mixed = new FakeHidTransport();
            bool mixedRejected = false;
            try
            {
                new DragonflyR1SeDeviceInfoReader(mixed)
                    .ReadAsync(
                        new HidEndpoint(
                            @"\\?\hid#atk-mixed-feature-test",
                            0x3554,
                            0xF58E,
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
            assert(mixedRejected && mixed.Requests.Count == 0,
                "ATK info reader rejects an FF02 endpoint with an unobserved feature report");
        }

        private static void ReaderStopsAfterFirstResponseCancellation(Action<bool, string> assert)
        {
            CancellationTokenSource cancellation = new CancellationTokenSource();
            FakeHidTransport transport = new FakeHidTransport
            {
                CancelAfterFirstExchange = cancellation
            };
            transport.EnqueueResponse(
                CreateResponse(
                    DragonflyR1SeDeviceInfoCodec.GetMouseVersionCommand,
                    0x02,
                    0x04));
            transport.EnqueueResponse(
                CreateResponse(
                    DragonflyR1SeDeviceInfoCodec.GetCurrentConfigCommand,
                    0x00));

            bool cancelled = false;
            try
            {
                new DragonflyR1SeDeviceInfoReader(transport)
                    .ReadAsync(
                        CreateEndpoint(),
                        TimeSpan.FromSeconds(2),
                        cancellation.Token)
                    .GetAwaiter()
                    .GetResult();
            }
            catch (OperationCanceledException)
            {
                cancelled = true;
            }

            assert(cancelled,
                "ATK device-info reads propagate cancellation between read commands");
            assert(transport.Requests.Count == 1,
                "ATK device-info cancellation does not issue the second command");
        }

        private static HidEndpoint CreateEndpoint()
        {
            return new HidEndpoint(
                @"\\?\hid#atk-device-info-test",
                0x3554,
                0xF58E,
                0xFF02,
                0x0002,
                17,
                17,
                0);
        }

        private static byte[] CreateResponse(byte command, params byte[] fields)
        {
            byte[] report = new byte[17];
            report[0] = DragonflyR1SeDeviceInfoCodec.ReportId;
            report[1] = command;
            if (fields != null)
            {
                Buffer.BlockCopy(fields, 0, report, 6, Math.Min(fields.Length, 10));
            }
            SetChecksum(report);
            return report;
        }

        private static bool HasChecksum(byte[] report)
        {
            int sum = 0;
            for (int index = 0; index < report.Length; index++)
            {
                sum += report[index];
            }
            return (sum & 0xFF) == 0x55;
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

        private sealed class FakeHidTransport : IHidTransport
        {
            internal Action AfterResponse;
            private readonly Queue<byte[]> _responses = new Queue<byte[]>();

            public readonly List<byte[]> Requests = new List<byte[]>();
            public CancellationTokenSource CancelAfterFirstExchange;

            public void EnqueueResponse(byte[] response)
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
                if (cancellationToken.IsCancellationRequested)
                {
                    return Task.FromCanceled<byte[]>(cancellationToken);
                }
                Requests.Add((byte[])request.Clone());
                if (_responses.Count == 0)
                {
                    throw new InvalidOperationException("The test transport has no queued response.");
                }
                byte[] response = (byte[])_responses.Dequeue().Clone();
                if (CancelAfterFirstExchange != null &&
                    Requests.Count == 1)
                {
                    CancelAfterFirstExchange.Cancel();
                }
                if (AfterResponse != null) AfterResponse();
                return Task.FromResult(response);
            }

            public Task SendAsync(
                HidEndpoint endpoint,
                byte[] request,
                TimeSpan timeout,
                CancellationToken cancellationToken)
            {
                throw new InvalidOperationException("The device-info reader must not send one-way commands.");
            }

            public Task<IList<byte[]>> ExchangeManyAsync(
                HidEndpoint endpoint,
                byte[] request,
                int responseCount,
                TimeSpan timeout,
                CancellationToken cancellationToken)
            {
                throw new InvalidOperationException("The device-info reader must not issue multi-report commands.");
            }
        }
    }
}
