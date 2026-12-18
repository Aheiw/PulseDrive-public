using System;
using System.Collections.Generic;

namespace PulseDrive.Core.Protocols.Aula
{
    public sealed class BatteryReply
    {
        internal BatteryReply(
            int percent,
            byte rawStatusCode,
            bool responseFlag,
            bool? isCharging)
        {
            Percent = percent;
            RawStatusCode = rawStatusCode;
            ResponseFlag = responseFlag;
            IsCharging = isCharging;
        }

        public int Percent { get; private set; }
        public byte RawStatusCode { get; private set; }
        public bool ResponseFlag { get; private set; }
        public bool? IsCharging { get; private set; }
    }

    public static class F87ProWirelessCodec
    {
        private const int ReportLength = 20;
        private const int SnapshotFrameCount = 10;
        private const int SnapshotPayloadLength = 15;

        public static byte[] CreateBatteryQuery()
        {
            byte[] report = new byte[ReportLength];
            report[0] = 0x13;
            report[1] = 0x4A;
            report[19] = 0x5D;
            return report;
        }

        public static bool TryParseBatteryReply(byte[] report, out BatteryReply reply)
        {
            reply = null;
            if (report == null ||
                report.Length != ReportLength ||
                report[0] != 0x13 ||
                (report[1] & 0x7F) != 0x4A ||
                report[2] != 0x01 ||
                report[5] > 100 ||
                !HasValidChecksum(report))
            {
                return false;
            }

            reply = new BatteryReply(
                report[5],
                report[6],
                (report[1] & 0x80) != 0,
                report[6] == 0x10 ? (bool?)true : null);
            return true;
        }

        public static byte[] CreateSettingsSnapshotQuery()
        {
            byte[] report = new byte[ReportLength];
            report[0] = 0x13;
            report[1] = 0x44;
            report[2] = 0x01;
            report[19] = 0x58;
            return report;
        }

        public static bool TryAssembleSettingsSnapshot(
            IEnumerable<byte[]> reports,
            out byte[] snapshot)
        {
            snapshot = null;
            if (reports == null)
            {
                return false;
            }

            byte[][] frames = new byte[SnapshotFrameCount][];
            foreach (byte[] report in reports)
            {
                int index;
                if (!TryGetSettingsFrameIndex(report, out index))
                {
                    return false;
                }

                if (frames[index] == null)
                {
                    frames[index] = (byte[])report.Clone();
                }
                else if (!ReportsEqual(frames[index], report))
                {
                    return false;
                }
            }

            for (int index = 0; index < frames.Length; index++)
            {
                if (frames[index] == null)
                {
                    return false;
                }
            }

            byte[] assembled = new byte[SnapshotFrameCount * SnapshotPayloadLength];
            for (int index = 0; index < frames.Length; index++)
            {
                Buffer.BlockCopy(
                    frames[index],
                    4,
                    assembled,
                    index * SnapshotPayloadLength,
                    SnapshotPayloadLength);
            }

            snapshot = assembled;
            return true;
        }

        private static bool TryGetSettingsFrameIndex(byte[] report, out int index)
        {
            index = -1;
            if (report == null ||
                report.Length != ReportLength ||
                report[0] != 0x13 ||
                report[1] != 0x44 ||
                report[2] != SnapshotFrameCount ||
                report[3] >= SnapshotFrameCount ||
                !HasValidChecksum(report))
            {
                return false;
            }

            index = report[3];
            return true;
        }

        private static bool HasValidChecksum(byte[] report)
        {
            int sum = 0;
            for (int index = 0; index < ReportLength - 1; index++)
            {
                sum += report[index];
            }

            return (byte)sum == report[ReportLength - 1];
        }

        private static bool ReportsEqual(byte[] left, byte[] right)
        {
            for (int index = 0; index < left.Length; index++)
            {
                if (left[index] != right[index])
                {
                    return false;
                }
            }

            return true;
        }
    }
}
