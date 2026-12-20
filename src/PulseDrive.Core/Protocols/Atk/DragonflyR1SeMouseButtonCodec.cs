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

    /// <summary>Official Compx records and UI slot names; this codec never sends HID.</summary>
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

        public static DragonflyR1SeMouseButtonRecord CreateHorizontalWheel(bool right)
        {
            return CreateRecord(3, (byte)(right ? 2 : 1), 0);
        }

        public static DragonflyR1SeMouseButtonRecord CreateFirepower(byte interval, byte times)
        {
            if (interval < 3 || times > 3) throw new ArgumentOutOfRangeException("interval");
            return CreateRecord(4, interval, times);
        }

        public static DragonflyR1SeMouseButtonRecord CreateProfileKey(int index)
        {
            if (index < 0 || index > 3) throw new ArgumentOutOfRangeException("index");
            return CreateRecord(9, (byte)(index == 3 ? 255 : 161 + index), 0);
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

        public static int GetRecordAddress(int slot)
        {
            if (slot < 0 || slot >= 6) throw new ArgumentOutOfRangeException("slot");
            return 0x60 + slot * 4;
        }

        public static string GetOfficialPosition(int slot)
        {
            GetRecordAddress(slot);
            return new[] { "left", "right", "center", "side1", "side2", "bottom" }[slot];
        }

        public static DragonflyR1SeMouseButtonRecord CreateShortcutReference()
        {
            return CreateRecord(5, 0, 0);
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

    public sealed class DragonflyR1SeMouseShortcutAction
    {
        private readonly byte[] _raw;

        internal DragonflyR1SeMouseShortcutAction(byte[] raw, int offset)
        {
            _raw = new byte[3];
            Buffer.BlockCopy(raw, offset, _raw, 0, 3);
        }

        public byte KeyTypeCode { get { return (byte)(_raw[0] & 7); } }
        public byte StateFlags { get { return (byte)(_raw[0] & 0xC0); } }
        public bool IsDown { get { return (_raw[0] & 0x80) != 0; } }
        public byte Value1 { get { return _raw[1]; } }
        public byte Value2 { get { return _raw[2]; } }
        public byte[] CopyRawBytes() { return (byte[])_raw.Clone(); }
    }

    public sealed class DragonflyR1SeMouseShortcutData
    {
        private readonly byte[] _raw;

        internal DragonflyR1SeMouseShortcutData(byte[] raw, IList<DragonflyR1SeMouseShortcutAction> actions)
        {
            _raw = (byte[])raw.Clone();
            Actions = new ReadOnlyCollection<DragonflyR1SeMouseShortcutAction>(
                new List<DragonflyR1SeMouseShortcutAction>(actions));
        }

        public IList<DragonflyR1SeMouseShortcutAction> Actions { get; private set; }
        public byte[] CopyRawBytes() { return (byte[])_raw.Clone(); }
    }

    /// <summary>Two getter blocks for a physical slot's shortcut; no HID or device writes.</summary>
    public static class DragonflyR1SeMouseShortcutCodec
    {
        public const int MaximumActionCount = 6;

        public static int GetReadAddress(int slot, int block)
        {
            DragonflyR1SeMouseButtonCodec.GetRecordAddress(slot);
            if (block < 0 || block > 1) throw new ArgumentOutOfRangeException("block");
            return 0x100 + slot * 0x20 + block * 10;
        }

        public static byte[] CreateReadRequest(int slot, int block)
        {
            int address = GetReadAddress(slot, block);
            byte[] frame = new byte[17];
            frame[0] = 8;
            frame[1] = 8;
            frame[3] = (byte)(address >> 8);
            frame[4] = (byte)address;
            frame[5] = 10;
            frame[16] = unchecked((byte)(0x55 - 8 - 8 - frame[3] - frame[4] - 10));
            return frame;
        }

        public static bool TryParseReadResponse(byte[] frame, int slot, int block, out byte[] data, out byte status)
        {
            data = null;
            status = 0;
            if (slot < 0 || slot >= 6 || block < 0 || block > 1) return false;
            int address = GetReadAddress(slot, block);
            if (frame == null || frame.Length != 17 || frame[0] != 8 || frame[1] != 8 ||
                frame[3] != address >> 8 || frame[4] != (byte)address || frame[5] != 10)
                return false;
            int sum = 0;
            foreach (byte value in frame) sum += value;
            if ((sum & 0xFF) != 0x55) return false;
            data = new byte[10];
            Buffer.BlockCopy(frame, 6, data, 0, 10);
            status = frame[2];
            return true;
        }

        public static bool TryParseData(byte[] raw, out DragonflyR1SeMouseShortcutData shortcut)
        {
            shortcut = null;
            if (raw == null || raw.Length != 20 || raw[0] > MaximumActionCount) return false;
            int end = 1 + raw[0] * 3;
            int sum = 0;
            for (int index = 0; index <= end; index++) sum += raw[index];
            if ((sum & 0xFF) != 0x55) return false;
            List<DragonflyR1SeMouseShortcutAction> actions = new List<DragonflyR1SeMouseShortcutAction>();
            for (int index = 0; index < raw[0]; index++)
                actions.Add(new DragonflyR1SeMouseShortcutAction(raw, 1 + index * 3));
            shortcut = new DragonflyR1SeMouseShortcutData(raw, actions);
            return true;
        }

        public static DragonflyR1SeMouseShortcutAction CreateAction(
            byte keyTypeCode, bool isDown, byte value1, byte value2)
        {
            if (keyTypeCode > 4) throw new ArgumentOutOfRangeException("keyTypeCode");
            return new DragonflyR1SeMouseShortcutAction(
                new[] { (byte)(keyTypeCode | (isDown ? 0x80 : 0x40)), value1, value2 }, 0);
        }

        public static byte[] MergeActions(byte[] baseline, IList<DragonflyR1SeMouseShortcutAction> actions)
        {
            DragonflyR1SeMouseShortcutData ignored;
            if (!TryParseData(baseline, out ignored)) throw new ArgumentException("Invalid shortcut baseline.", "baseline");
            if (actions == null) throw new ArgumentNullException("actions");
            if (actions.Count > MaximumActionCount) throw new ArgumentOutOfRangeException("actions");
            byte[] result = (byte[])baseline.Clone();
            result[0] = (byte)actions.Count;
            int sum = result[0];
            for (int index = 0; index < actions.Count; index++)
            {
                if (actions[index] == null) throw new ArgumentException("Null shortcut action.", "actions");
                byte[] raw = actions[index].CopyRawBytes();
                Buffer.BlockCopy(raw, 0, result, 1 + index * 3, raw.Length);
                foreach (byte value in raw) sum += value;
            }
            result[1 + actions.Count * 3] = unchecked((byte)(0x55 - sum));
            return result;
        }
    }
}
