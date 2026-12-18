using System;
using System.Collections.Generic;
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
            private readonly Queue<byte[]> _responses = new Queue<byte[]>();

            public readonly List<byte[]> Requests = new List<byte[]>();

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
                Requests.Add((byte[])request.Clone());
                if (_responses.Count == 0)
                {
                    throw new InvalidOperationException("The test transport has no queued response.");
                }
                return Task.FromResult((byte[])_responses.Dequeue().Clone());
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
