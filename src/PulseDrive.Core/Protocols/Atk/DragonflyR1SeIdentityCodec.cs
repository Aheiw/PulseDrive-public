using System;

namespace PulseDrive.Core.Protocols.Atk
{
    public enum DragonflyR1SeModel
    {
        Unknown,
        R1Se,
        R1SePlus
    }

    public sealed class DragonflyR1SeDeviceIdentity
    {
        internal DragonflyR1SeDeviceIdentity(
            byte cid,
            byte mid,
            byte rawStatusCode)
        {
            Cid = cid;
            Mid = mid;
            RawStatusCode = rawStatusCode;
            Model = MapModel(cid, mid);
        }

        public byte Cid { get; private set; }
        public byte Mid { get; private set; }
        public byte RawStatusCode { get; private set; }
        public DragonflyR1SeModel Model { get; private set; }

        private static DragonflyR1SeModel MapModel(byte cid, byte mid)
        {
            if (cid == 0x02 && (mid == 0x1D || mid == 0x1E))
            {
                return DragonflyR1SeModel.R1Se;
            }
            if (cid == 0x02 && (mid == 0x1F || mid == 0x20 || mid == 0x74))
            {
                return DragonflyR1SeModel.R1SePlus;
            }
            return DragonflyR1SeModel.Unknown;
        }
    }

    public static class DragonflyR1SeIdentityCodec
    {
        public const int ReportLength = 17;

        private const byte ReportId = 0x08;
        private const byte IdentityCommand = 0x10;
        private const int ChecksumTarget = 0x55;

        public static bool IsSupportedSettingsIdentity(
            DragonflyR1SeDeviceIdentity identity)
        {
            // MID 0x74 is retained as a community-only diagnostic mapping,
            // but is not authorized for settings writes until officially
            // confirmed for this device family.
            return identity != null &&
                   identity.Cid == 0x02 &&
                   (identity.Mid == 0x1D ||
                    identity.Mid == 0x1E ||
                    identity.Mid == 0x1F ||
                    identity.Mid == 0x20);
        }

        public static byte[] CreateReadRequest()
        {
            byte[] report = new byte[ReportLength];
            report[0] = ReportId;
            report[1] = IdentityCommand;
            SetChecksum(report);
            return report;
        }

        public static bool TryParseReadResponse(
            byte[] report,
            out DragonflyR1SeDeviceIdentity identity)
        {
            identity = null;
            if (report == null ||
                report.Length != ReportLength ||
                report[0] != ReportId ||
                report[1] != IdentityCommand ||
                !HasValidChecksum(report))
            {
                return false;
            }

            // CID and MID occupy the first two response-data bytes. The status byte
            // is intentionally retained as uninterpreted protocol metadata.
            identity = new DragonflyR1SeDeviceIdentity(
                report[6],
                report[7],
                report[2]);
            return true;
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
