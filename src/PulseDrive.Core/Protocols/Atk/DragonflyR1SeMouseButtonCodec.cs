using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace PulseDrive.Core.Protocols.Atk
{
    public sealed class DragonflyR1SeMouseButtonRecord
    {
        private readonly byte[] _raw;

        internal DragonflyR1SeMouseButtonRecord(byte[] data, int offset)
        {
            _raw = new byte[4];
            Buffer.BlockCopy(data, offset, _raw, 0, _raw.Length);
        }

        public byte KeyClass { get { return _raw[0]; } }
        public byte Value1 { get { return _raw[1]; } }
        public byte Value2 { get { return _raw[2]; } }
        public bool HasKnownClass { get { return KeyClass <= 0x0B; } }
        public byte[] CopyRawBytes() { return (byte[])_raw.Clone(); }
    }

    /// <summary>Official Compx record layout; this codec never sends HID or assigns physical labels.</summary>
    public static class DragonflyR1SeMouseButtonCodec
    {
        private static readonly IList<int> Addresses =
            new ReadOnlyCollection<int>(new[] { 0x60, 0x68, 0x70 });

        public static IList<int> ReadAddresses { get { return Addresses; } }

        public static byte[] CreateReadRequest(int address)
        {
            ValidateAddress(address);
            byte[] frame = new byte[17];
            frame[0] = 0x08;
            frame[1] = 0x08;
            frame[4] = (byte)address;
            frame[5] = 8;
            frame[16] = unchecked((byte)(0x55 - 0x08 - 0x08 - address - 8));
            return frame;
        }

        public static bool TryParseReadResponse(
            byte[] frame, int address,
            out IList<DragonflyR1SeMouseButtonRecord> records, out byte rawStatus)
        {
            records = null;
            rawStatus = 0;
            if (!Addresses.Contains(address) || frame == null || frame.Length != 17 ||
                frame[0] != 0x08 || frame[1] != 0x08 || frame[3] != 0 ||
                frame[4] != address || frame[5] != 8)
            {
                return false;
            }
            int sum = 0;
            foreach (byte value in frame) sum += value;
            if ((sum & 0xFF) != 0x55) return false;
            byte[] block = new byte[8];
            Buffer.BlockCopy(frame, 6, block, 0, block.Length);
            if (!TryParseBlock(block, out records)) return false;
            rawStatus = frame[2];
            return true;
        }

        public static bool TryParseBlock(byte[] block, out IList<DragonflyR1SeMouseButtonRecord> records)
        {
            records = null;
            if (block == null || block.Length != 8) return false;
            List<DragonflyR1SeMouseButtonRecord> parsed = new List<DragonflyR1SeMouseButtonRecord>(2);
            for (int offset = 0; offset < block.Length; offset += 4)
            {
                int sum = block[offset] + block[offset + 1] + block[offset + 2] + block[offset + 3];
                if ((sum & 0xFF) != 0x55) return false;
                parsed.Add(new DragonflyR1SeMouseButtonRecord(block, offset));
            }
            records = new ReadOnlyCollection<DragonflyR1SeMouseButtonRecord>(parsed);
            return true;
        }

        public static DragonflyR1SeMouseButtonRecord CreateDisabled()
        {
            return CreateRecord(0, 0, 0);
        }

        public static DragonflyR1SeMouseButtonRecord CreateMouseButton(byte value)
        {
            if (value != 0 && value != 1 && value != 2 && value != 4 && value != 8 && value != 0x10)
                throw new ArgumentOutOfRangeException("value");
            return CreateRecord(1, value, 0);
        }

        public static DragonflyR1SeMouseButtonRecord CreateDpiAction(byte value)
        {
            if (value < 1 || value > 3) throw new ArgumentOutOfRangeException("value");
            return CreateRecord(2, value, 0);
        }

        public static DragonflyR1SeMouseButtonRecord CreateWheelAction(byte value)
        {
            if (value < 1 || value > 2) throw new ArgumentOutOfRangeException("value");
            return CreateRecord(0x0B, value, 0);
        }

        public static DragonflyR1SeMouseButtonRecord CreateReportRateCycle()
        {
            return CreateRecord(7, 0, 0);
        }

        public static DragonflyR1SeMouseButtonRecord CreateMacroReference(byte slot, byte repeatCode)
        {
            if (slot >= DragonflyR1SeMouseMacroCodec.ReadableSlotCount)
                throw new ArgumentOutOfRangeException("slot");
            return CreateRecord(6, slot, repeatCode);
        }

        public static byte[] MergeRecord(byte[] baseline, int indexInBlock, DragonflyR1SeMouseButtonRecord record)
        {
            IList<DragonflyR1SeMouseButtonRecord> ignored;
            if (!TryParseBlock(baseline, out ignored)) throw new ArgumentException("Invalid button block.", "baseline");
            if (indexInBlock < 0 || indexInBlock > 1) throw new ArgumentOutOfRangeException("indexInBlock");
            if (record == null) throw new ArgumentNullException("record");
            byte[] result = (byte[])baseline.Clone();
            Buffer.BlockCopy(record.CopyRawBytes(), 0, result, indexInBlock * 4, 4);
            return result;
        }

        private static DragonflyR1SeMouseButtonRecord CreateRecord(byte keyClass, byte value1, byte value2)
        {
            return new DragonflyR1SeMouseButtonRecord(new[]
            {
                keyClass, value1, value2, unchecked((byte)(0x55 - keyClass - value1 - value2))
            }, 0);
        }

        private static void ValidateAddress(int address)
        {
            if (!Addresses.Contains(address)) throw new ArgumentOutOfRangeException("address");
        }
    }
}
