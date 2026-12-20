using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using PulseDrive.Core.Protocols.Atk;

namespace PulseDrive.Core.Devices.Atk
{
    internal sealed class DragonflyR1SeRawWrite
    {
        // Negative journal tags represent dedicated commands, never EEPROM addresses.
        internal const int Profile = -15;
        internal const int Distance = -22;
        internal DragonflyR1SeRawWrite(int address, byte[] original, byte[] desired)
        {
            Address = address;
            Original = (byte[])original.Clone();
            Desired = (byte[])desired.Clone();
        }
        internal readonly int Address;
        internal readonly byte[] Original;
        internal readonly byte[] Desired;
    }

    // Offline drafts expose no transport, unbounded address editor, or write-gate override.
    public sealed class DragonflyR1SeConfigurationDraft
    {
        private readonly Dictionary<int, byte[]> _regions = new Dictionary<int, byte[]>();
        private bool? _far;
        public DragonflyR1SeConfigurationDraft(DragonflyR1SeRawBackup baseline)
        {
            if (baseline == null) throw new ArgumentNullException("baseline");
            Baseline = baseline;
            foreach (DragonflyR1SeRawRegion region in DragonflyR1SeRawLayout.ConfigurationRegions)
                _regions.Add(region.Address, baseline.CopyRegion(region.Address));
        }

        public DragonflyR1SeRawBackup Baseline { get; private set; }

        public static DragonflyR1SeConfigurationDraft Restore(DragonflyR1SeRawBackup current, DragonflyR1SeRawBackup saved)
        {
            if (current == null || !current.SameDevice(saved) || !current.SameAuxiliary(saved, true))
                throw new InvalidDataException("备份的设备、接口、固件、档案或无线设置不一致。");
            DragonflyR1SeConfigurationDraft draft = new DragonflyR1SeConfigurationDraft(current);
            if (current.CopyFarDistanceReport()[6] != saved.CopyFarDistanceReport()[6])
            {
                if (!saved.FarDistance.HasValue) throw new InvalidDataException("备份中的超远距离模式未知。");
                draft.SetFarDistance(saved.FarDistance.Value);
            }
            foreach (DragonflyR1SeRawRegion region in DragonflyR1SeRawLayout.ConfigurationRegions)
            {
                int address = region.Address;
                byte[] original = current.CopyRegion(address), target = saved.CopyRegion(address);
                if (original.SequenceEqual(target)) continue;
                if (address >= 0x300)
                {
                    int slot = (address - 0x300) / 384;
                    DragonflyR1SeMouseMacro before, after;
                    if (!DragonflyR1SeMouseMacroCodec.TryParseSlotData(slot, original, out before) ||
                        !DragonflyR1SeMouseMacroCodec.TryParseSlotData(slot, target, out after) ||
                        !original.Take(31).SequenceEqual(target.Take(31)) ||
                        !TailMatches(original, target, 33 + 5 * Math.Max(original[31], target[31])))
                        throw new InvalidDataException("宏槽校验失败或保留区不同。");
                }
                else if (address >= 0x100)
                {
                    DragonflyR1SeMouseShortcutData chord;
                    if (!DragonflyR1SeMouseShortcutCodec.TryParseData(original, out chord) ||
                        !DragonflyR1SeMouseShortcutCodec.TryParseData(target, out chord) ||
                        !TailMatches(original, target, 2 + 3 * Math.Max(original[0], target[0])))
                        throw new InvalidDataException("快捷键校验失败。");
                }
                else if (address >= 0x60 && address <= 0x70)
                {
                    IList<DragonflyR1SeMouseButtonRecord> buttons;
                    if (!DragonflyR1SeMouseButtonCodec.TryParseBlock(original, out buttons) ||
                        !DragonflyR1SeMouseButtonCodec.TryParseBlock(target, out buttons))
                        throw new InvalidDataException("按键校验失败。");
                    for (int i = 0; i < 2; i++)
                        if (!buttons[i].CopyRawBytes().SequenceEqual(original.Skip(i * 4).Take(4)))
                            draft.SetButton((address - 0x60) / 4 + i, buttons[i]);
                }
                else
                {
                    int size = address >= 0x0C && address < 0x4C ? 4 : 2;
                    for (int offset = 0; offset < target.Length; offset += size)
                    {
                        byte[] part = target.Skip(offset).Take(size).ToArray();
                        if (part.SequenceEqual(original.Skip(offset).Take(size))) continue;
                        if (!DragonflyR1SeRawLayout.ValidChecksum(part) ||
                            !DragonflyR1SeRawLayout.ValidChecksum(original.Skip(offset).Take(size).ToArray()))
                            throw new InvalidDataException("配置字段校验失败。");
                    }
                }
                draft._regions[address] = target;
            }
            draft.ValidateBindings();
            foreach (DragonflyR1SeRawWrite write in draft.CreateWrites()) ValidateWrite(current, write);
            return draft;
        }

        private static bool TailMatches(byte[] current, byte[] saved, int end)
        {
            // A shorter replacement leaves bytes from the previous actions behind.
            // Only the union of the two known action ranges belongs to the edit.
            return current.Skip(end).SequenceEqual(saved.Skip(end));
        }

        public void SetLiftOff(int millimeters)
        {
            if (millimeters != 1 && millimeters != 2) throw new ArgumentOutOfRangeException("millimeters");
            Pair(0x0A, 0, (byte)millimeters);
        }

        public void SetFarDistance(bool enabled)
        {
            if (!Baseline.FarDistance.HasValue || Baseline.CopyFarDistanceReport().Skip(7).Take(9).Any(b => b != 0))
                throw new InvalidDataException("超远距离模式含未知参数。");
            _far = enabled;
        }

        public void SetStageColor(int stage, int rgb)
        {
            if (stage < 1 || stage > 8 || rgb < 0 || rgb > 0xFFFFFF)
                throw new ArgumentOutOfRangeException("stage");
            int index = stage - 1, start = index % 2 * 4;
            byte[] data = _regions[0x2C + index / 2 * 8];
            if (!DragonflyR1SeRawLayout.ValidChecksum(data.Skip(start).Take(4).ToArray()))
                throw new InvalidDataException("原始 DPI 颜色校验失败。");
            byte[] next = { (byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, 0 };
            DragonflyR1SeRawLayout.SetChecksum(next);
            Buffer.BlockCopy(next, 0, data, start, 4);
        }

        public void SetIndicator(int? effect, int? brightness, int? speed, bool? enabled)
        {
            if (effect < 1 || effect > 2 || (brightness.HasValue && brightness != 16 && brightness != 128 && brightness != 255) ||
                (speed.HasValue && speed != 1 && speed != 3 && speed != 5))
                throw new InvalidDataException("DPI 指示灯参数无效。");
            if (effect.HasValue) Pair(0x4C, 0, (byte)effect);
            if (brightness.HasValue) Pair(0x4C, 2, (byte)brightness);
            if (speed.HasValue) Pair(0x4C, 4, (byte)speed);
            if (enabled.HasValue) Pair(0x4C, 6, (byte)(enabled.Value ? 1 : 0));
        }

        public void SetButton(int slot, DragonflyR1SeMouseButtonRecord record)
        {
            int address = DragonflyR1SeMouseButtonCodec.GetRecordAddress(slot);
            if (record == null) throw new ArgumentNullException("record");
            if (!record.HasKnownClass || (record.KeyClass != 0 && record.KeyClass != 1 &&
                record.KeyClass != 2 && record.KeyClass != 3 && record.KeyClass != 4 && record.KeyClass != 9 &&
                record.KeyClass != 5 && record.KeyClass != 6 &&
                record.KeyClass != 7 && record.KeyClass != 11))
                throw new ArgumentException("This button action lacks a verified draft path.", "record");
            if (record.KeyClass == 9 && ((Baseline.FirmwareMajor << 8 | Baseline.FirmwareMinor) < 0x0211 ||
                record.Value2 != 0 || (record.Value1 != 255 && (record.Value1 < 161 || record.Value1 > 163))))
                throw new InvalidDataException("按键切档需要鼠标版本 0211 或更高。");
            if ((record.KeyClass == 3 && (record.Value1 < 1 || record.Value1 > 2 || record.Value2 != 0)) ||
                (record.KeyClass == 4 && (record.Value1 < 3 || record.Value2 > 3)))
                throw new InvalidDataException("横滚或连发参数无效。");
            int value = record.Value1;
            if ((record.KeyClass != 4 && record.KeyClass != 6 && record.Value2 != 0) ||
                ((record.KeyClass == 0 || record.KeyClass == 5 || record.KeyClass == 7) && value != 0) ||
                (record.KeyClass == 1 && !new[] { 0, 1, 2, 4, 8, 16 }.Contains(value)) ||
                (record.KeyClass == 2 && (value < 1 || value > 3)) ||
                (record.KeyClass == 11 && (value < 1 || value > 2)) ||
                (record.KeyClass == 6 && (value >= 7 || record.Value2 == 0)))
                throw new InvalidDataException("按键参数未通过型号校验。");
            int block = 0x60 + slot / 2 * 8;
            _regions[block] = DragonflyR1SeMouseButtonCodec.MergeRecord(
                _regions[block], (address - block) / 4, record);
        }

        public void SetShortcut(int slot, IList<DragonflyR1SeMouseShortcutAction> actions)
        {
            DragonflyR1SeMouseButtonCodec.GetRecordAddress(slot);
            int address = 0x100 + slot * 0x20;
            _regions[address] = DragonflyR1SeMouseShortcutCodec.MergeActions(_regions[address], actions);
            SetButton(slot, DragonflyR1SeMouseButtonCodec.CreateShortcutReference());
        }

        public void SetMacro(int slot, IList<DragonflyR1SeMouseMacroAction> actions)
        {
            int address = DragonflyR1SeMouseMacroCodec.GetReadableSlotAddress(slot);
            _regions[address] = DragonflyR1SeMouseMacroCodec.MergeSlotData(slot, _regions[address], actions);
        }

        public void SetDpi(int stage, int xDpi, int yDpi)
        {
            if (stage < 1 || stage > 8) throw new ArgumentOutOfRangeException("stage");
            byte[] data;
            if (!DragonflyR1SeMouseDpiCodec.TryEncodeAxes(xDpi, yDpi, out data))
                throw new ArgumentOutOfRangeException("xDpi", "Both DPI axes must use exact supported values.");
            int index = stage - 1;
            Buffer.BlockCopy(data, 0, _regions[0x0C + index / 2 * 8], index % 2 * 4, 4);
        }

        public void SetStageCount(int count)
        {
            if (count < 1 || count > 8) throw new ArgumentOutOfRangeException("count");
            Pair(0, 2, (byte)count);
            if (_regions[0][4] >= count) Pair(0, 4, (byte)(count - 1));
        }

        public void SetCurrentStage(int stage)
        {
            if (stage < 1 || stage > _regions[0][2]) throw new ArgumentOutOfRangeException("stage");
            Pair(0, 4, (byte)(stage - 1));
        }

        public void SetReportRate(int hertz)
        {
            int code = hertz == 125 ? 8 : hertz == 250 ? 4 : hertz == 500 ? 2 : hertz == 1000 ? 1 : 0;
            if (code == 0) throw new ArgumentOutOfRangeException("hertz");
            Pair(0, 0, (byte)code);
        }

        public void SetDebounce(int milliseconds)
        {
            if (milliseconds != 0 && milliseconds != 1 && milliseconds != 2 &&
                milliseconds != 4 && milliseconds != 8 && milliseconds != 15 && milliseconds != 20)
                throw new ArgumentOutOfRangeException("milliseconds");
            Pair(0xA9, 0, (byte)milliseconds);
        }

        public void SetMotionSync(bool enabled) { Pair(0xA9, 2, enabled ? (byte)1 : (byte)0); }
        public void SetLinearCorrection(bool enabled) { Pair(0xA9, 6, enabled ? (byte)1 : (byte)0); }
        public void SetRippleControl(bool enabled) { Pair(0xA9, 8, enabled ? (byte)1 : (byte)0); }

        public void SetSleepSeconds(int seconds)
        {
            int[] choices = { 10, 30, 50, 60, 120, 900, 1800 };
            byte[] codes = { 1, 3, 5, 6, 12, 90, 180 };
            int index = Array.IndexOf(choices, seconds);
            if (index < 0) throw new ArgumentOutOfRangeException("seconds");
            Pair(0xA9, 4, codes[index]);
        }

        private void Pair(int address, int offset, byte value)
        {
            byte[] data = _regions[address];
            if (((data[offset] + data[offset + 1]) & 255) != 0x55)
                throw new InvalidDataException("The original setting pair has an invalid checksum.");
            data[offset] = value;
            data[offset + 1] = unchecked((byte)(0x55 - value));
        }

        public int ChangedBlockCount { get { return CreateWrites().Count; } }

        internal void ValidateBindings()
        {
            bool primary = false;
            for (int i = 0; i < 6; i++)
            {
                byte[] data = _regions[0x60 + i / 2 * 8];
                int start = i % 2 * 4;
                if (data[start] == 1 && data[start + 1] == 1 && data[start + 2] == 0 &&
                    data[start + 3] == 0x53) primary = true;
                if (data[start] == 6 && data[start + 1] < 7)
                {
                    int address = 0x300 + data[start + 1] * 384;
                    if (_regions[address][31] == 0 && (!DragonflyR1SeRawBackup.Equal(_regions[address],
                        Baseline.CopyRegion(address)) || !DragonflyR1SeRawBackup.Equal(data, Baseline.CopyRegion(0x60 + i / 2 * 8))))
                        throw new InvalidDataException("请先为绑定的宏槽添加事件。");
                }
            }
            if (!primary) throw new InvalidDataException("请至少保留一个鼠标左键。");
        }

        internal IList<DragonflyR1SeRawWrite> CreateWrites()
        {
            byte[] main = _regions[0];
            if (main[2] < 1 || main[2] > 8 || main[4] >= main[2])
                throw new InvalidDataException("Invalid enabled DPI stage range.");
            for (int stage = 0; stage < main[2]; stage++)
            {
                byte[] raw = new byte[4];
                Buffer.BlockCopy(_regions[0x0C + stage / 2 * 8], stage % 2 * 4, raw, 0, 4);
                if (!DragonflyR1SeMouseDpiCodec.HasValidStageChecksum(raw))
                    throw new InvalidDataException("An enabled DPI stage has an invalid checksum.");
            }
            for (int slot = 0; slot < 6; slot++)
            {
                byte[] button = _regions[0x60 + slot / 2 * 8];
                int offset = slot % 2 * 4;
                byte[] original = Baseline.CopyRegion(0x60 + slot / 2 * 8);
                bool changed = false;
                for (int i = 0; i < 4; i++) changed |= original[offset + i] != button[offset + i];
                if (!changed) continue;
                if (button[offset] == 6)
                {
                    int macro = button[offset + 1];
                    DragonflyR1SeMouseMacro parsed;
                    if (macro >= 7 || !DragonflyR1SeMouseMacroCodec.TryParseSlotData(
                        macro, _regions[0x300 + macro * 384], out parsed))
                        throw new InvalidDataException("The new macro binding requires a complete checksum-valid slot.");
                }
                if (button[offset] == 5)
                {
                    DragonflyR1SeMouseShortcutData parsed;
                    if (!DragonflyR1SeMouseShortcutCodec.TryParseData(_regions[0x100 + slot * 0x20], out parsed))
                        throw new InvalidDataException("The new shortcut binding requires valid shortcut data.");
                }
            }
            List<DragonflyR1SeRawWrite> writes = new List<DragonflyR1SeRawWrite>();
            // Upload referenced data first; button binding is the last operation.
            foreach (DragonflyR1SeRawRegion region in DragonflyR1SeRawLayout.ConfigurationRegions)
                if (region.Address > 0 && (region.Address < 0x60 || region.Address > 0x70)) AddWrites(writes, region);
            AddWrites(writes, new DragonflyR1SeRawRegion(0, 6));
            for (int address = 0x60; address <= 0x70; address += 8)
                AddWrites(writes, new DragonflyR1SeRawRegion(address, 8));
            if (_far.HasValue && _far != Baseline.FarDistance)
                writes.Add(new DragonflyR1SeRawWrite(DragonflyR1SeRawWrite.Distance,
                    new[] { Baseline.CopyFarDistanceReport()[6] }, new[] { (byte)(_far.Value ? 1 : 0) }));
            return new ReadOnlyCollection<DragonflyR1SeRawWrite>(writes);
        }

        private void AddWrites(IList<DragonflyR1SeRawWrite> writes, DragonflyR1SeRawRegion region)
        {
            byte[] original = Baseline.CopyRegion(region.Address);
            byte[] desired = _regions[region.Address];
            if (region.Address >= 0x300)
            {
                // Use the same macro boundaries for upload, verification and full backup reads.
                foreach (DragonflyR1SeRawRegion chunk in DragonflyR1SeRawLayout.Chunks())
                {
                    int offset = chunk.Address - region.Address;
                    if (offset >= 0 && offset + chunk.Length <= region.Length)
                        AddWrite(writes, chunk.Address, original, desired, offset, chunk.Length);
                }
                return;
            }
            int stride = region.Address == 0 || region.Address == 0x0A || region.Address == 0x4C ? 2 :
                region.Address >= 0x60 && region.Address <= 0x70 ? 4 :
                region.Address >= 0x0C && region.Address < 0x4C ? 4 :
                region.Address == 0xA9 ? 2 : 10;
            for (int offset = 0; offset < original.Length; offset += stride)
                AddWrite(writes, region.Address + offset, original, desired, offset,
                    Math.Min(stride, original.Length - offset));
        }

        private static void AddWrite(IList<DragonflyR1SeRawWrite> writes, int address,
            byte[] original, byte[] desired, int offset, int count)
        {
            byte[] before = new byte[count], after = new byte[count];
            Buffer.BlockCopy(original, offset, before, 0, count);
            Buffer.BlockCopy(desired, offset, after, 0, count);
            if (!DragonflyR1SeRawBackup.Equal(before, after))
                writes.Add(new DragonflyR1SeRawWrite(address, before, after));
        }

        internal static void ValidateWrite(DragonflyR1SeRawBackup baseline, DragonflyR1SeRawWrite write)
        {
            if (write == null || write.Original == null || write.Desired == null ||
                write.Original.Length != write.Desired.Length || write.Original.Length < 1 ||
                write.Original.Length > 10 || DragonflyR1SeRawBackup.Equal(write.Original, write.Desired))
                throw new InvalidDataException("Invalid ATK pending write.");
            int address = write.Address, length = write.Original.Length;
            if (address == DragonflyR1SeRawWrite.Profile && length == 1 && write.Original[0] == baseline.ProfileIndex &&
                baseline.ProfileIndex <= 3 && write.Desired[0] <= 3) return;
            if (address == DragonflyR1SeRawWrite.Distance && length == 1 &&
                write.Original[0] == baseline.CopyFarDistanceReport()[6] && write.Original[0] <= 1 && write.Desired[0] <= 1 &&
                baseline.CopyFarDistanceReport().Skip(7).Take(9).All(b => b == 0)) return;
            bool allowed = address >= 0 && address <= 4 && address % 2 == 0 && length == 2 ||
                address == 0x0A && length == 2 ||
                address >= 0x0C && address <= 0x48 && (address - 0x0C) % 4 == 0 && length == 4 ||
                address >= 0x4C && address <= 0x52 && address % 2 == 0 && length == 2 ||
                address >= 0x60 && address <= 0x74 && (address - 0x60) % 4 == 0 && length == 4 ||
                address >= 0xA9 && address <= 0xB1 && (address - 0xA9) % 2 == 0 && length == 2;
            foreach (DragonflyR1SeRawRegion region in DragonflyR1SeRawLayout.ConfigurationRegions)
            {
                int offset = address - region.Address;
                if (offset < 0 || offset + length > region.Length) continue;
                // Keep legacy journal blocks recoverable; new macro writes use aligned RAW2 chunks.
                if (region.Address >= 0x300 && DragonflyR1SeRawLayout.Chunks().Any(
                    chunk => chunk.Address == address && chunk.Length == length)) allowed = true;
                if (region.Address >= 0x100 && offset % 10 == 0 &&
                    length == Math.Min(10, region.Length - offset)) allowed = true;
                byte[] raw = baseline.CopyRegion(region.Address);
                byte[] expected = new byte[length];
                Buffer.BlockCopy(raw, offset, expected, 0, length);
                if (!allowed || !DragonflyR1SeRawBackup.Equal(expected, write.Original))
                    throw new InvalidDataException("A pending write exceeds the editable layout or backup.");
                return;
            }
            throw new InvalidDataException("A pending write is outside the backup.");
        }
    }
}
