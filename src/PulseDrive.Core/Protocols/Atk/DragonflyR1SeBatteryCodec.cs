using System;

namespace PulseDrive.Core.Protocols.Atk
{
    public sealed class DragonflyR1SeBatteryReply
    {
        internal DragonflyR1SeBatteryReply(int percent, bool isCharging)
        {
            Percent = percent;
            IsCharging = isCharging;
        }

        public int Percent { get; private set; }
        public bool IsCharging { get; private set; }
    }

    public static class DragonflyR1SeBatteryCodec
    {
        private const int ReportLength = 17;
        private const int ChecksumTarget = 0x55;

        public static byte[] CreateQuery()
        {
            byte[] report = new byte[ReportLength];
            report[0] = 0x08;
            report[1] = 0x04;
            SetChecksum(report);
            return report;
        }

        public static bool TryParseReply(byte[] report, out DragonflyR1SeBatteryReply reply)
        {
            reply = null;
            if (report == null ||
                report.Length != ReportLength ||
                report[0] != 0x08 ||
                report[1] != 0x04 ||
                report[2] != 0 ||
                report[6] > 100 ||
                report[7] > 1 ||
                !HasValidChecksum(report))
            {
                return false;
            }

            reply = new DragonflyR1SeBatteryReply(report[6], report[7] == 1);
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
