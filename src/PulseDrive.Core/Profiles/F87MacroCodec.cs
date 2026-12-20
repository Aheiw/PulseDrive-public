using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace PulseDrive.Core.Profiles
{
    public sealed class F87OfficialDeviceMacroRecord
    {
        private readonly byte[] _raw;
        private readonly IList<byte[]> _events;
        internal F87OfficialDeviceMacroRecord(string name, byte[] raw, IList<byte[]> events)
        {
            Name = name;
            _raw = (byte[])raw.Clone();
            _events = events;
        }
        public string Name { get; private set; }
        public byte[] RawBytes { get { return (byte[])_raw.Clone(); } }
        public IList<byte[]> RawEvents
        {
            get
            {
                List<byte[]> events = new List<byte[]>();
                foreach (byte[] item in _events) events.Add((byte[])item.Clone());
                return events.AsReadOnly();
            }
        }
    }

    // Offline OEM format only. This is intentionally separate from host .pdm.
    // OemDrv 91710C95..., 48CE60 (record), 48D5ED..48D690 (directory).
    public static class F87OfficialDeviceMacroCodec
    {
        private static readonly UnicodeEncoding StrictUtf16 =
            new UnicodeEncoding(false, false, true);

        public static F87OfficialDeviceMacroRecord DecodeRecord(byte[] record)
        {
            if (record == null || record.Length == 0 || record[0] > 60 ||
                (record[0] & 1) != 0 || record.Length < 1 + record[0] ||
                (record.Length - 1 - record[0]) % 4 != 0)
                throw new FormatException("Invalid official macro record length.");
            string name = StrictUtf16.GetString(record, 1, record[0]);
            if (name.IndexOf('\0') >= 0) throw new FormatException("Embedded zero in macro name.");
            List<byte[]> events = new List<byte[]>();
            for (int offset = 1 + record[0]; offset < record.Length; offset += 4)
            {
                byte[] item = new byte[4];
                Buffer.BlockCopy(record, offset, item, 0, 4);
                events.Add(item);
            }
            return new F87OfficialDeviceMacroRecord(name, record, events.AsReadOnly());
        }

        public static IList<F87OfficialDeviceMacroRecord> DecodeImage(byte[] image, int macroCount)
        {
            if (image == null || macroCount < 0 || macroCount > image.Length / 4)
                throw new FormatException("Invalid official macro directory count.");
            List<F87OfficialDeviceMacroRecord> records = new List<F87OfficialDeviceMacroRecord>();
            List<Tuple<int, int>> ranges = new List<Tuple<int, int>>();
            for (int index = 0; index < macroCount; index++)
            {
                int offset = BitConverter.ToUInt16(image, index * 4);
                int length = BitConverter.ToUInt16(image, index * 4 + 2);
                if (offset < macroCount * 4 || length == 0 || offset > image.Length - length)
                    throw new FormatException("Official macro directory points outside record data.");
                foreach (Tuple<int, int> range in ranges)
                    if (offset < range.Item2 && offset + length > range.Item1)
                        throw new FormatException("Overlapping official macro records.");
                byte[] record = new byte[length];
                Buffer.BlockCopy(image, offset, record, 0, length);
                records.Add(DecodeRecord(record));
                ranges.Add(Tuple.Create(offset, offset + length));
            }
            return records.AsReadOnly();
        }

        public static byte[] CreateOfflineImage(IList<byte[]> records, int maximumLength)
        {
            if (records == null) throw new ArgumentNullException("records");
            if (maximumLength <= 0 || maximumLength > UInt16.MaxValue)
                throw new ArgumentOutOfRangeException("maximumLength");
            long length = (long)records.Count * 4;
            foreach (byte[] record in records) { DecodeRecord(record); length += record.Length; }
            if (length > maximumLength)
                throw new NotSupportedException("Official macro data exceeds the supplied capacity.");
            byte[] image = new byte[(int)length];
            int offset = records.Count * 4;
            for (int index = 0; index < records.Count; index++)
            {
                byte[] record = records[index];
                Buffer.BlockCopy(BitConverter.GetBytes((ushort)offset), 0, image, index * 4, 2);
                Buffer.BlockCopy(BitConverter.GetBytes((ushort)record.Length), 0, image, index * 4 + 2, 2);
                Buffer.BlockCopy(record, 0, image, offset, record.Length);
                offset += record.Length;
            }
            return image;
        }

        public static byte[] CreateOfflineRecord(string name, IList<byte[]> officialEvents)
        {
            if (name == null || name.Length > 30 || name.IndexOf('\0') >= 0)
                throw new ArgumentException("The official name is limited to 30 UTF-16 units.", "name");
            if (officialEvents == null) throw new ArgumentNullException("officialEvents");
            List<byte[]> converted = new List<byte[]>();
            foreach (byte[] source in officialEvents) converted.Add(ConvertOfficialEvent(source));
            return PackDeviceRecord(name, converted);
        }

        internal static byte[] PackDeviceRecord(string name, IList<byte[]> converted)
        {
            if (name == null || name.Length > 30 || name.IndexOf('\0') >= 0)
                throw new ArgumentException("设备宏名称最多 30 个字符。");
            byte[] encodedName = StrictUtf16.GetBytes(name);
            foreach (byte[] item in converted)
                if (item == null || item.Length != 4) throw new InvalidDataException("设备宏事件长度错误。");
            if (1 + encodedName.Length + converted.Count * 4 > 4096)
                throw new NotSupportedException("Official macro record exceeds its 4096-byte conversion buffer.");
            byte[] record = new byte[1 + encodedName.Length + converted.Count * 4];
            record[0] = (byte)encodedName.Length;
            Buffer.BlockCopy(encodedName, 0, record, 1, encodedName.Length);
            for (int index = 0; index < converted.Count; index++)
                Buffer.BlockCopy(converted[index], 0, record, 1 + encodedName.Length + index * 4, 4);
            return record;
        }

        private static byte[] ConvertOfficialEvent(byte[] source)
        {
            if (source == null || source.Length != 12)
                throw new FormatException("An official source event is exactly 12 bytes.");
            int vk = BitConverter.ToUInt16(source, 0);
            int delay = BitConverter.ToInt32(source, 4);
            if (delay < 0 || delay > 0xFFFFF)
                throw new NotSupportedException("Delay is outside the official 20-bit raw range; units are unverified.");
            byte category = 0;
            byte code = 0;
            switch (vk)
            {
                case 0x10: case 0xA0: category = 1; code = 0xE1; break;
                case 0x11: case 0xA2: category = 1; code = 0xE0; break;
                case 0x12: case 0xA4: category = 1; code = 0xE2; break;
                case 0xA1: category = 1; code = 0xE5; break;
                case 0xA3: category = 1; code = 0xE4; break;
                case 0xA5: category = 1; code = 0xE6; break;
                case 0x5B: category = 1; code = 0xE3; break;
                case 0x5C: category = 1; code = 0xE7; break;
                // F3/F4 have a device-type dependent swap. Keep them unconverted.
                case 0xF0: category = 2; code = 1; break;
                case 0xF1: category = 2; code = 2; break;
                case 0xF2: category = 2; code = 4; break;
                case 0xF5: category = 5; code = source[8]; break;
                case 0xF6: category = 5; code = unchecked((byte)-source[8]); break;
                case 0xF8: category = 3; code = source[8]; break;
                case 0xF9: category = 4; code = source[8]; break;
                case 0xF3: case 0xF4:
                    throw new NotSupportedException("Macro button translation needs the confirmed board-type flag.");
                default:
                    if (vk > 255 || !F87OfficialRecordCodec.TryVk((byte)vk, out code) || code == 0)
                        throw new NotSupportedException("Unknown official macro event; preserve its source bytes.");
                    break;
            }
            if (code == 0) throw new NotSupportedException("Zero-valued movement event needs the OEM fallback branch.");
            byte flags = (byte)((category << 4) | (delay >> 16));
            if (category < 3 && BitConverter.ToUInt16(source, 2) == 0) flags |= 0x80;
            return new byte[] { flags, (byte)(delay >> 8), (byte)delay, code };
        }
    }

    public static class F87MacroCodec
    {
        public const int MaximumDocumentBytes = 65536;
        private const string Header = "PULSEDRIVE-F87-MACRO/2";
        private const string VersionOneHeader = "PULSEDRIVE-F87-MACRO/1";
        private static readonly UTF8Encoding StrictUtf8 = new UTF8Encoding(false, true);

        public static string Serialize(F87Macro macro)
        {
            if (macro == null)
            {
                throw new ArgumentNullException("macro");
            }

            StringBuilder document = new StringBuilder();
            document.Append(Header).Append('\n');
            document.Append("name=").Append(Encode(macro.Name)).Append('\n');
            document.Append("duration=").Append(
                macro.DurationMilliseconds.ToString(CultureInfo.InvariantCulture)).Append('\n');
            document.Append("loop=").Append(FormatLoopMode(macro.LoopMode)).Append('\n');
            document.Append("trigger=").Append(
                macro.TriggerKey == null ? "none" : Encode(macro.TriggerKey)).Append('\n');
            document.Append("count=").Append(
                macro.ExecutionCount.ToString(CultureInfo.InvariantCulture)).Append('\n');
            document.Append("events=").Append(
                macro.Events.Count.ToString(CultureInfo.InvariantCulture)).Append('\n');

            foreach (F87MacroEvent macroEvent in macro.Events)
            {
                document.Append(macroEvent.TimeMilliseconds.ToString(CultureInfo.InvariantCulture))
                    .Append('|')
                    .Append(FormatAction(macroEvent.Action))
                    .Append('|')
                    .Append(IsKeyAction(macroEvent.Action)
                        ? Encode(macroEvent.Key)
                        : macroEvent.Value.ToString(CultureInfo.InvariantCulture))
                    .Append('\n');
            }

            string result = document.ToString();
            if (StrictUtf8.GetByteCount(result) > MaximumDocumentBytes)
            {
                throw new FormatException("宏文件超过 64 KiB 大小限制。");
            }
            return result;
        }

        public static F87Macro Deserialize(string document)
        {
            if (document == null)
            {
                throw new ArgumentNullException("document");
            }
            if (document.Length > MaximumDocumentBytes)
            {
                throw new FormatException("宏文件超过 64 KiB 大小限制。");
            }

            try
            {
                document = document.Replace("\r\n", "\n");
                if (StrictUtf8.GetByteCount(document) > MaximumDocumentBytes)
                {
                    throw new FormatException("宏文件超过 64 KiB 大小限制。");
                }

                string[] lines = document.Split('\n');
                int lineCount = lines.Length;
                if (lineCount > 0 && lines[lineCount - 1].Length == 0)
                {
                    lineCount--;
                }
                bool versionOne = lines[0] == VersionOneHeader;
                if (lineCount < 6 || (!versionOne && lines[0] != Header))
                {
                    throw new FormatException("宏文件格式或版本不受支持。");
                }

                string name = Decode(ReadValue(lines[1], "name="));
                int duration = ReadInteger(ReadValue(lines[2], "duration="), "duration");
                F87MacroLoopMode loopMode = ParseLoopMode(ReadValue(lines[3], "loop="));
                string triggerKey = null;
                int countLine = 4;
                string countValue;
                if (lines[4].StartsWith("trigger=", StringComparison.Ordinal))
                {
                    string triggerValue = ReadValue(lines[4], "trigger=");
                    triggerKey = triggerValue == "none" ? null : Decode(triggerValue);
                    countLine = 5;
                }
                countValue = ReadValue(lines[countLine], "count=");
                int count = ReadInteger(countValue, "count");
                int eventCount = ReadInteger(
                    ReadValue(lines[countLine + 1], "events="),
                    "events");
                if (eventCount < 0 || eventCount > F87Macro.MaximumEventCount)
                {
                    throw new FormatException("宏事件数量超出限制。");
                }
                int firstEventLine = countLine + 2;
                if (lineCount != firstEventLine + eventCount)
                {
                    throw new FormatException("宏文件事件数量与内容不一致。");
                }

                List<F87MacroEvent> events = new List<F87MacroEvent>(eventCount);
                for (int index = 0; index < eventCount; index++)
                {
                    string[] fields = lines[index + firstEventLine].Split('|');
                    if (fields.Length != 3)
                    {
                        throw new FormatException("宏事件格式无效。");
                    }
                    int time = ReadInteger(fields[0], "event time");
                    F87MacroAction action = ParseAction(fields[1], versionOne);
                    if (IsKeyAction(action))
                    {
                        events.Add(new F87MacroEvent(time, action, Decode(fields[2])));
                    }
                    else
                    {
                        events.Add(new F87MacroEvent(time, action, ReadSignedInteger(fields[2])));
                    }
                }

                return new F87Macro(name, duration, loopMode, count, triggerKey, events);
            }
            catch (DecoderFallbackException error)
            {
                throw new FormatException("宏文件必须使用有效的 UTF-8 文本。", error);
            }
            catch (ArgumentException error)
            {
                throw new FormatException("宏文件参数无效。", error);
            }
        }

        public static F87Macro ReadFile(string path)
        {
            byte[] bytes = new byte[MaximumDocumentBytes + 1];
            int count = 0;
            using (FileStream stream = new FileStream(
                path,
                FileMode.Open,
                FileAccess.Read,
                FileShare.Read))
            {
                int read;
                while (count < bytes.Length &&
                    (read = stream.Read(bytes, count, bytes.Length - count)) != 0)
                {
                    count += read;
                }
            }
            if (count > MaximumDocumentBytes)
            {
                throw new FormatException("宏文件超过 64 KiB 大小限制。");
            }

            int offset = count >= 3 &&
                bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF
                ? 3
                : 0;
            try
            {
                return Deserialize(StrictUtf8.GetString(bytes, offset, count - offset));
            }
            catch (DecoderFallbackException error)
            {
                throw new FormatException("宏文件必须使用 UTF-8 编码。", error);
            }
        }

        public static void WriteFile(string path, F87Macro macro)
        {
            string contents = Serialize(macro);
            byte[] bytes = StrictUtf8.GetBytes(contents);
            string destination = Path.GetFullPath(path);
            string temporary = Path.Combine(
                Path.GetDirectoryName(destination),
                "." + Path.GetFileName(destination) + "." + Guid.NewGuid().ToString("N") + ".tmp");
            try
            {
                using (FileStream stream = new FileStream(
                    temporary,
                    FileMode.CreateNew,
                    FileAccess.Write,
                    FileShare.None))
                {
                    stream.Write(bytes, 0, bytes.Length);
                    stream.Flush(true);
                }
                if (File.Exists(destination))
                {
                    File.Replace(temporary, destination, null);
                }
                else
                {
                    File.Move(temporary, destination);
                }
            }
            finally
            {
                if (File.Exists(temporary))
                {
                    File.Delete(temporary);
                }
            }
        }

        private static string ReadValue(string line, string prefix)
        {
            if (line == null || !line.StartsWith(prefix, StringComparison.Ordinal))
            {
                throw new FormatException("宏文件字段缺失或顺序无效。");
            }
            return line.Substring(prefix.Length);
        }

        private static char FormatAction(F87MacroAction action)
        {
            switch (action)
            {
                case F87MacroAction.KeyDown: return 'D';
                case F87MacroAction.KeyUp: return 'U';
                case F87MacroAction.HorizontalMove: return 'X';
                case F87MacroAction.VerticalMove: return 'Y';
                case F87MacroAction.Wait: return 'W';
                case F87MacroAction.Wheel: return 'R';
                default: throw new ArgumentOutOfRangeException("action");
            }
        }

        private static F87MacroAction ParseAction(string value, bool versionOne)
        {
            switch (value)
            {
                case "D": return F87MacroAction.KeyDown;
                case "U": return F87MacroAction.KeyUp;
                case "X":
                    if (!versionOne) return F87MacroAction.HorizontalMove;
                    break;
                case "Y":
                    if (!versionOne) return F87MacroAction.VerticalMove;
                    break;
                case "W":
                    if (!versionOne) return F87MacroAction.Wait;
                    break;
                case "R":
                    if (!versionOne) return F87MacroAction.Wheel;
                    break;
            }
            throw new FormatException("宏事件动作无效。");
        }

        private static int ReadSignedInteger(string value)
        {
            int result;
            if (value == null ||
                value.Length == 0 ||
                !Int32.TryParse(
                    value,
                    NumberStyles.AllowLeadingSign,
                    CultureInfo.InvariantCulture,
                    out result))
            {
                throw new FormatException("宏事件数值无效。");
            }
            return result;
        }

        private static bool IsKeyAction(F87MacroAction action)
        {
            return action == F87MacroAction.KeyDown || action == F87MacroAction.KeyUp;
        }

        private static int ReadInteger(string value, string field)
        {
            int result;
            if (value == null ||
                value.Length == 0 ||
                !Int32.TryParse(
                    value,
                    NumberStyles.None,
                    CultureInfo.InvariantCulture,
                    out result))
            {
                throw new FormatException("宏文件中的 " + field + " 无效。");
            }
            return result;
        }

        private static string FormatLoopMode(F87MacroLoopMode mode)
        {
            switch (mode)
            {
                case F87MacroLoopMode.Once: return "once";
                case F87MacroLoopMode.FixedCount: return "count";
                case F87MacroLoopMode.UntilTriggerKeyReleased: return "release";
                case F87MacroLoopMode.UntilAnyKeyPressed: return "any";
                default: throw new ArgumentOutOfRangeException("mode");
            }
        }

        private static F87MacroLoopMode ParseLoopMode(string value)
        {
            switch (value)
            {
                case "once": return F87MacroLoopMode.Once;
                case "count": return F87MacroLoopMode.FixedCount;
                case "release": return F87MacroLoopMode.UntilTriggerKeyReleased;
                case "any": return F87MacroLoopMode.UntilAnyKeyPressed;
                default: throw new FormatException("宏循环模式无效。");
            }
        }

        private static string Encode(string value)
        {
            return Convert.ToBase64String(StrictUtf8.GetBytes(value));
        }

        private static string Decode(string value)
        {
            try
            {
                return StrictUtf8.GetString(Convert.FromBase64String(value));
            }
            catch (FormatException error)
            {
                throw new FormatException("宏文件文本字段编码无效。", error);
            }
        }
    }
}
