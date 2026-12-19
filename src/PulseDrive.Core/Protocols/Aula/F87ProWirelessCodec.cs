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

        public static byte[] CreateIdentityQuery()
        {
            return CreateOfficialReadQuery(0x05);
        }

        public static byte[] CreateReceiverStatusQuery()
        {
            return CreateOfficialReadQuery(0x07);
        }

        private static byte[] CreateOfficialReadQuery(byte command)
        {
            byte[] report = new byte[ReportLength];
            report[0] = 0x13;
            report[1] = command;
            report[2] = 1;
            report[19] = (byte)(0x14 + command);
            return report;
        }

        public static bool TryParseIdentityReply(byte[] report, out byte[] fingerprint)
        {
            return TryParseOfficialReadReply(report, 0x05, 6, out fingerprint);
        }

        public static bool TryParseReceiverStatusReply(byte[] report, out byte status)
        {
            byte[] payload;
            status = 0;
            if (!TryParseOfficialReadReply(report, 0x07, 1, out payload)) return false;
            status = payload[0];
            return true;
        }

        public static bool TryParseConnectionNotification(byte[] report, out byte state)
        {
            state = 0;
            // OemDrv 40BD4D/40BD53 tests command 0A and byte6 == 1.
            // Its other notification fields are not interpreted here.
            if (report == null || report.Length != ReportLength ||
                report[0] != 0x13 || report[1] != 0x0A || !HasValidChecksum(report))
                return false;
            state = report[6];
            return true;
        }

        private static bool TryParseOfficialReadReply(
            byte[] report, byte command, int length, out byte[] payload)
        {
            payload = null;
            if (report == null || report.Length != ReportLength ||
                report[0] != 0x13 || report[1] != command ||
                (report[2] & 0x7F) != 1 || report[3] != 0 ||
                (report[4] & 0x0F) < length ||
                (report[4] & 0x0F) > 14 || !HasValidChecksum(report))
            {
                return false;
            }
            // OemDrv 487127..48715D copies min(declared length, requested
            // length, 14). Extra reply bytes are not part of the six-byte Psd.
            payload = new byte[length];
            Buffer.BlockCopy(report, 5, payload, 0, length);
            return true;
        }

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
