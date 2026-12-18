using System;
using System.Globalization;

namespace PulseDrive.Core.Protocols.Atk
{
    public sealed class DragonflyR1SeDeviceInfo
    {
        internal DragonflyR1SeDeviceInfo(
            byte firmwareMajor,
            byte firmwareMinor,
            byte firmwareRawStatusCode,
            byte currentConfigIndex,
            byte currentConfigRawStatusCode)
        {
            FirmwareMajor = firmwareMajor;
            FirmwareMinor = firmwareMinor;
            FirmwareRawStatusCode = firmwareRawStatusCode;
            CurrentConfigIndex = currentConfigIndex;
            CurrentConfigRawStatusCode = currentConfigRawStatusCode;
            FirmwareVersion = firmwareMajor.ToString("x", CultureInfo.InvariantCulture) + "." +
                              firmwareMinor.ToString("x2", CultureInfo.InvariantCulture);
        }

        public byte FirmwareMajor { get; private set; }
        public byte FirmwareMinor { get; private set; }
        public byte FirmwareRawStatusCode { get; private set; }
        public string FirmwareVersion { get; private set; }
        public byte CurrentConfigIndex { get; private set; }
        public byte CurrentConfigRawStatusCode { get; private set; }
    }

    // Offline frame planning only; this type does not send writes or interpret ACK status.
    public sealed class DragonflyR1SeConfigSwitchPlan
    {
        internal DragonflyR1SeConfigSwitchPlan(byte currentIndex, byte targetIndex)
        {
            CurrentIndex = currentIndex;
            TargetIndex = targetIndex;
            RequiresSwitch = currentIndex != targetIndex;
        }

        public byte CurrentIndex { get; private set; }
        public byte TargetIndex { get; private set; }
        public bool RequiresSwitch { get; private set; }

        public byte[] CreateSwitchCandidateRequest()
        {
            return RequiresSwitch
                ? DragonflyR1SeDeviceInfoCodec.CreateCurrentConfigSwitchCandidateRequest(TargetIndex)
                : null;
        }

        public byte[] CreateReadbackRequest()
        {
            return DragonflyR1SeDeviceInfoCodec.CreateCurrentConfigIndexRequest();
        }

        public byte[] CreateRollbackCandidateRequest()
        {
            return RequiresSwitch
                ? DragonflyR1SeDeviceInfoCodec.CreateCurrentConfigSwitchCandidateRequest(CurrentIndex)
                : null;
        }

        public bool TryMatchTargetReadback(byte[] report, out byte rawStatusCode)
        {
            byte index;
            if (!DragonflyR1SeDeviceInfoCodec.TryParseCurrentConfigIndexResponse(
                report,
                out index,
                out rawStatusCode))
            {
                return false;
            }

            return index == TargetIndex;
        }

        public bool TryMatchOriginalReadback(byte[] report, out byte rawStatusCode)
        {
            byte index;
            if (!DragonflyR1SeDeviceInfoCodec.TryParseCurrentConfigIndexResponse(
                report,
                out index,
                out rawStatusCode))
            {
                return false;
            }

            return index == CurrentIndex;
        }
    }

    public static class DragonflyR1SeDeviceInfoCodec
    {
        public const int ReportLength = 17;
        public const byte ReportId = 0x08;
        public const byte GetCurrentConfigCommand = 0x0E;
        public const byte SetCurrentConfigCommand = 0x0F;
        public const byte GetMouseVersionCommand = 0x12;

        private const int ChecksumTarget = 0x55;

        public static byte[] CreateFirmwareVersionRequest()
        {
            return CreateReadRequest(GetMouseVersionCommand);
        }

        public static byte[] CreateCurrentConfigIndexRequest()
        {
            return CreateReadRequest(GetCurrentConfigCommand);
        }

        public static DragonflyR1SeConfigSwitchPlan CreateCurrentConfigSwitchPlan(
            byte currentIndex,
            byte targetIndex)
        {
            return new DragonflyR1SeConfigSwitchPlan(currentIndex, targetIndex);
        }

        public static byte[] CreateCurrentConfigSwitchCandidateRequest(byte configIndex)
        {
            byte[] report = new byte[ReportLength];
            report[0] = ReportId;
            report[1] = SetCurrentConfigCommand;
            report[5] = 1;
            report[6] = configIndex;
            SetChecksum(report);
            return report;
        }

        public static bool TryParseFirmwareVersionResponse(
            byte[] report,
            out byte firmwareMajor,
            out byte firmwareMinor)
        {
            byte ignoredStatusCode;
            return TryParseFirmwareVersionResponse(
                report,
                out firmwareMajor,
                out firmwareMinor,
                out ignoredStatusCode);
        }

        public static bool TryParseFirmwareVersionResponse(
            byte[] report,
            out byte firmwareMajor,
            out byte firmwareMinor,
            out byte rawStatusCode)
        {
            firmwareMajor = 0;
            firmwareMinor = 0;
            rawStatusCode = 0;
            if (!IsValidResponse(report, GetMouseVersionCommand))
            {
                return false;
            }

            rawStatusCode = report[2];
            firmwareMajor = report[6];
            firmwareMinor = report[7];
            return true;
        }

        public static bool TryParseCurrentConfigIndexResponse(
            byte[] report,
            out byte configIndex)
        {
            byte ignoredStatusCode;
            return TryParseCurrentConfigIndexResponse(
                report,
                out configIndex,
                out ignoredStatusCode);
        }

        public static bool TryParseCurrentConfigIndexResponse(
            byte[] report,
            out byte configIndex,
            out byte rawStatusCode)
        {
            configIndex = 0;
            rawStatusCode = 0;
            if (!IsValidResponse(report, GetCurrentConfigCommand))
            {
                return false;
            }

            rawStatusCode = report[2];
            configIndex = report[6];
            return true;
        }

        private static byte[] CreateReadRequest(byte command)
        {
            byte[] report = new byte[ReportLength];
            report[0] = ReportId;
            report[1] = command;
            SetChecksum(report);
            return report;
        }

        private static bool IsValidResponse(byte[] report, byte command)
        {
            return report != null &&
                   report.Length == ReportLength &&
                   report[0] == ReportId &&
                   report[1] == command &&
                   HasValidChecksum(report);
        }

        private static bool HasValidChecksum(byte[] report)
        {
            int sum = 0;
            for (int index = 0; index < report.Length; index++)
            {
                sum += report[index];
            }
            return (sum & 0xFF) == ChecksumTarget;
        }

        private static void SetChecksum(byte[] report)
        {
            int sum = 0;
            for (int index = 0; index < report.Length - 1; index++)
            {
                sum += report[index];
            }
            report[report.Length - 1] = unchecked((byte)(ChecksumTarget - sum));
        }
    }
}
