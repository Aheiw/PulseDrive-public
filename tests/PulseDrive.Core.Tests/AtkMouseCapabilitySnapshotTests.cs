using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using PulseDrive.Core.Devices;
using PulseDrive.Core.Devices.Atk;
using PulseDrive.Core.Protocols.Atk;
using PulseDrive.Core.Transport;

namespace PulseDrive.Core.Tests
{
    internal static class AtkMouseCapabilitySnapshotTests
    {
        public static void Run(Action<bool, string> assert)
        {
            HidEndpoint endpoint = new HidEndpoint(
                @"\\?\hid#atk-capability-snapshot-test",
                0x3554,
                0xF58F,
                0xFF02,
                0x0002,
                17,
                17,
                0);
            DragonflyR1SeDeviceIdentity identity;
            True(
                DragonflyR1SeIdentityCodec.TryParseReadResponse(
                    CreateIdentityResponse(0x02, 0x1D),
                    out identity),
                assert,
                "capability snapshot identity fixture is valid");

            DragonflyR1SeDeviceInfo info = new DragonflyR1SeDeviceInfoReader(
                new InfoTransport()).ReadAsync(
                    endpoint,
                    TimeSpan.FromSeconds(2),
                    CancellationToken.None).GetAwaiter().GetResult();
            BatteryObservation battery = BatteryObservation.Fresh(
                DeviceFamily.DragonflyR1Se,
                82,
                true,
                new DateTimeOffset(2026, 12, 18, 3, 0, 0, TimeSpan.Zero),
                "synthetic validated battery fixture");
            DragonflyR1SeMouseSettings settings = CreateSettings();
            DateTimeOffset observedAt = new DateTimeOffset(
                2026,
                12,
                18,
                3,
                1,
                2,
                TimeSpan.Zero);

            DragonflyR1SeMouseCapabilitySnapshot snapshot =
                DragonflyR1SeMouseCapabilitySnapshotCodec.Create(
                    endpoint,
                    observedAt,
                    identity,
                    info,
                    battery,
                    settings);
            assert(snapshot.Format == "PulseDrive.AtkCapabilitySnapshot",
                "capability snapshot format is explicitly namespaced");
            assert(snapshot.SchemaVersion == 1 &&
                   snapshot.ObservedAtUtc == observedAt.ToString("O"),
                "capability snapshot keeps schema and observation time");
            assert(snapshot.Endpoint == endpoint.DescriptorIdentity &&
                   snapshot.Cid == 0x02 &&
                   snapshot.Mid == 0x1D &&
                   snapshot.IdentityRawStatusCode == 0x7F &&
                   snapshot.Model == "R1Se",
                "capability snapshot keeps endpoint and validated identity");
            assert(snapshot.FirmwareVersion == "2.04" &&
                   snapshot.FirmwareMajor == 0x02 &&
                   snapshot.FirmwareMinor == 0x04 &&
                   snapshot.FirmwareRawStatusCode == 0x6A &&
                   snapshot.CurrentConfigIndex == 0xFF,
                "capability snapshot keeps raw firmware and profile values");
            assert(snapshot.CurrentConfigRawStatusCode == 0x6B,
                "capability snapshot keeps the raw config status value");
            assert(snapshot.BatteryFreshness == "Fresh" &&
                   snapshot.BatteryPercent == 82 &&
                   snapshot.BatteryIsCharging == true &&
                   snapshot.BatteryDetail.IndexOf("synthetic", StringComparison.Ordinal) >= 0,
                "capability snapshot keeps battery observation details");
            assert(snapshot.ReportRateHertz == 1000 &&
                   snapshot.DpiStageCount == 3 &&
                   snapshot.CurrentDpiStage == 2 &&
                   snapshot.DebounceMilliseconds == 8 &&
                   snapshot.MainSettingsBlock == "015403520154" &&
                   snapshot.PerformanceSettingsBlock == "084D0154025303520451",
                "capability snapshot keeps decoded and raw settings values");
            assert(snapshot.MotionSyncRawCode == 1 && snapshot.CloseLedTimeRawCode == 2 &&
                snapshot.LinearCorrectionRawCode == 3 && snapshot.RippleControlRawCode == 4 &&
                snapshot.MainSettingsRawStatusCode == null,
                "Snapshot exposes official raw performance fields without inventing a response status.");

            string json = DragonflyR1SeMouseCapabilitySnapshotCodec.Serialize(
                endpoint,
                observedAt,
                identity,
                info,
                battery,
                settings);
            assert(json.IndexOf("PulseDrive.AtkCapabilitySnapshot",
                StringComparison.Ordinal) >= 0 &&
                   json.IndexOf("015403520154",
                       StringComparison.Ordinal) >= 0 &&
                   json.IndexOf("IdentityRawStatusCode",
                       StringComparison.Ordinal) >= 0 &&
                   json.IndexOf("FirmwareRawStatusCode",
                       StringComparison.Ordinal) >= 0 &&
                   json.IndexOf("CurrentConfigRawStatusCode",
                       StringComparison.Ordinal) >= 0 &&
                   json.IndexOf("CurrentConfigIndex",
                       StringComparison.Ordinal) >= 0,
                "capability snapshot serialization emits evidence fields");

            bool rejected = false;
            try
            {
                DragonflyR1SeMouseCapabilitySnapshotCodec.Create(
                    endpoint,
                    observedAt,
                    null,
                    null,
                    null,
                    null);
            }
            catch (ArgumentException)
            {
                rejected = true;
            }
            assert(rejected,
                "capability snapshot rejects an empty observation");

            rejected = false;
            try
            {
                DragonflyR1SeMouseCapabilitySnapshotCodec.Create(
                    endpoint,
                    observedAt,
                    identity,
                    null,
                    BatteryObservation.Fresh(
                        DeviceFamily.AulaF87Pro,
                        50,
                        false,
                        observedAt),
                    null);
            }
            catch (ArgumentException)
            {
                rejected = true;
            }
            assert(rejected,
                "capability snapshot rejects a battery observation for another device");
        }

        private static DragonflyR1SeMouseSettings CreateSettings()
        {
            byte[] main = { 0x01, 0x54, 0x03, 0x52, 0x01, 0x54 };
            byte[] performance =
            {
                0x08, 0x4D,
                0x01, 0x54,
                0x02, 0x53,
                0x03, 0x52,
                0x04, 0x51
            };
            DragonflyR1SeMouseSettings settings;
            if (!DragonflyR1SeMouseSettingsCodec.TryCreateSettings(
                main,
                performance,
                out settings))
            {
                throw new InvalidOperationException(
                    "Could not create settings fixture.");
            }
            return settings;
        }

        private static byte[] CreateIdentityResponse(byte cid, byte mid)
        {
            byte[] response = new byte[DragonflyR1SeIdentityCodec.ReportLength];
            response[0] = 0x08;
            response[1] = 0x10;
            response[2] = 0x7F;
            response[6] = cid;
            response[7] = mid;
            SetChecksum(response);
            return response;
        }

        private static byte[] CreateInfoResponse(
            byte command,
            params byte[] fields)
        {
            byte[] response = new byte[DragonflyR1SeDeviceInfoCodec.ReportLength];
            response[0] = DragonflyR1SeDeviceInfoCodec.ReportId;
            response[1] = command;
            response[2] = command ==
                DragonflyR1SeDeviceInfoCodec.GetMouseVersionCommand
                ? (byte)0x6A
                : (byte)0x6B;
            if (fields != null)
            {
                Buffer.BlockCopy(fields, 0, response, 6, Math.Min(fields.Length, 10));
            }
            SetChecksum(response);
            return response;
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

        private static void True(
            bool condition,
            Action<bool, string> assert,
            string message)
        {
            assert(condition, message);
        }

        private sealed class InfoTransport : IHidTransport
        {
            private readonly Queue<byte[]> _responses = new Queue<byte[]>(
                new byte[][]
                {
                    CreateInfoResponse(
                        DragonflyR1SeDeviceInfoCodec.GetMouseVersionCommand,
                        0x02,
                        0x04),
                    CreateInfoResponse(
                        DragonflyR1SeDeviceInfoCodec.GetCurrentConfigCommand,
                        0xFF)
                });

            public Task<IList<HidEndpoint>> EnumerateAsync(
                CancellationToken cancellationToken)
            {
                return Task.FromResult<IList<HidEndpoint>>(
                    new List<HidEndpoint>());
            }

            public Task<byte[]> ExchangeAsync(
                HidEndpoint endpoint,
                byte[] request,
                TimeSpan timeout,
                CancellationToken cancellationToken)
            {
                return Task.FromResult((byte[])_responses.Dequeue().Clone());
            }

            public Task SendAsync(
                HidEndpoint endpoint,
                byte[] request,
                TimeSpan timeout,
                CancellationToken cancellationToken)
            {
                throw new InvalidOperationException(
                    "The info reader must not send one-way commands.");
            }

            public Task<IList<byte[]>> ExchangeManyAsync(
                HidEndpoint endpoint,
                byte[] request,
                int responseCount,
                TimeSpan timeout,
                CancellationToken cancellationToken)
            {
                throw new InvalidOperationException(
                    "The info reader must not issue multi-report commands.");
            }
        }
    }
}
