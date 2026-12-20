using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Xml;
using PulseDrive.Core.Devices.Aula;

namespace PulseDrive.Core.Profiles
{
    public static class F87OfficialRecordCodec
    {
        public const string OfficialSha256 =
            "91710C954C1B1BCC1B0C15D10E0D4FA2543D68816E8B9901FFB29EDA22935988";

        // Exact pairs {HID,VK} from VA 607290, 115 entries; lookup at 475290.
        private static readonly byte[] VkTable = Convert.FromBase64String(
            "ZOIpGzpwO3E8cj1zPnQ/dUB2QXdCeEN5RHpFe2h8BEEFQgZDB0QIRQlGCkcLSAxJDUoOSw9MEE0RThJPE1AUURVSFlMXVBhVGVYaVxtYHFkdWh4xHzIgMyE0IjUjNiQ3JTgmOScwKwk5FCgNKggsIC/bMN0x3DO6NN42vDe+OL81wC67Lb1GLEeRSBNJLUokSyFMLk0jTiJSJlEoUCVPJ1lhWmJbY1xkXWVeZl9nYGhhaWJgV2tWbVVqVG9TkFj9Y27gouGg4qTjW+Sj5aHmpedcZV2FwofBicMy2IraiNeL65DEkcU=");
        private static readonly uint[] ConsumerValues =
        {
            0x83010002, 0xCD000002, 0xB7000002, 0xB6000002, 0xB5000002,
            0xE9000002, 0xEA000002, 0xE2000002, 0x6F000002, 0x70000002,
            0, 0, 0, 0, 0,
            0x8A010002, 0x92010002, 0x94010002, 0x21020002, 0x23020002,
            0x24020002, 0x25020002, 0x26020002, 0x27020002, 0x2A020002
        };

        // Offline conversion only. A successful conversion is not write authority.
        public static bool TryConvert(byte[] record, out byte[] matrixValue, out string evidence)
        {
            matrixValue = null;
            evidence = "Unsupported record; preserve all 16 bytes.";
            if (record == null || record.Length != 16) return false;
            uint tag = BitConverter.ToUInt32(record, 0);
            uint minor = tag & 0xFFFFFF;
            byte major = record[3];
            if (tag == 0)
            {
                evidence = "48D306: tag zero is skipped; firmware zero behavior is unverified.";
                return false;
            }
            if (major == 9)
            {
                matrixValue = new byte[4];
                Buffer.BlockCopy(record, 8, matrixValue, 0, 4);
                if (minor != 0) Array.Reverse(matrixValue);
                evidence = minor == 0 ? "48CADE -> 48C88E: action copied." :
                    "48CAE6 -> 463190: action bytes reversed.";
            }
            else if (major == 8 && minor == 0xA2)
            {
                matrixValue = new byte[4];
                evidence = "426972/426986: disable; 48CDAC[A2] -> 48CB30: explicit zero action.";
            }
            else if (major == 3 || major == 4)
            {
                if (minor < 0x21 || minor > 0x39 ||
                    ConsumerValues[minor - 0x21] == 0) return false;
                matrixValue = BitConverter.GetBytes(ConsumerValues[minor - 0x21]);
                evidence = "48C839/48CBBD -> 48CDF4: consumer action.";
            }
            else if (major == 1)
            {
                // The optional board flag can swap Back/Forward. Keep those raw
                // until that argument is proved for this target.
                uint value;
                switch (minor)
                {
                    case 0x11: value = 0x00010101; break;
                    case 0x12: value = 0x00010301; break;
                    case 0x13: value = 0x00010201; break;
                    case 0x16: value = 0x00020101; break;
                    case 0x17: value = 0x32030101; break;
                    case 0x19: value = 0x00000801; break;
                    case 0x1A: value = 0x00000901; break;
                    case 0x1B: value = 0x32FF0701; break;
                    case 0x1C: value = 0x32FF0601; break;
                    default: return false;
                }
                matrixValue = BitConverter.GetBytes(value);
                evidence = "48CC34 -> 48C7B6..48C7FC: mouse constant.";
            }
            else if (major == 2)
            {
                byte vk1 = record[5];
                if (record[4] == 0 && (vk1 == 0xFA || vk1 == 0xFB))
                {
                    matrixValue = new byte[] { 0x0D, (byte)(vk1 - 0xFA), 0, 0 };
                    evidence = "48C85F..48C880: Fn selector.";
                }
                else if (vk1 >= 1 && vk1 <= 5)
                {
                    matrixValue = new byte[4];
                    Buffer.BlockCopy(record, 8, matrixValue, 0, 4);
                    evidence = "48C883..48C893: mouse VK action copied.";
                }
                else
                {
                    int consumer = SpecialConsumerIndex(vk1);
                    if (consumer >= 0)
                    {
                        matrixValue = BitConverter.GetBytes(ConsumerValues[consumer]);
                        evidence = "48CC98/48CC64: special VK consumer branch.";
                    }
                    else if (vk1 == 0x40)
                    {
                        matrixValue = new byte[] { 0, 0, 0, 0x2C };
                        evidence = "48C913: special VK 40 maps to Space.";
                    }
                    else
                    {
                        byte hid1;
                        byte hid2;
                        if (!TryVk(vk1, out hid1) || !TryVk(record[6], out hid2))
                        {
                            evidence = "475290 would drop an unmapped VK; kept raw.";
                            return false;
                        }
                        matrixValue = new byte[] { 0, record[4], hid2, hid1 };
                        evidence = "48C91D..48C98F / 475290 / 607290: keyboard and modifiers.";
                    }
                }
            }
            if (matrixValue != null &&
                BitConverter.ToUInt32(matrixValue, 0) == UInt32.MaxValue)
            {
                matrixValue = null;
                evidence = "48D31F: FFFFFFFF is a conversion error.";
            }
            return matrixValue != null;
        }

        private static int SpecialConsumerIndex(byte vk)
        {
            if (vk >= 0x88 && vk <= 0x8F) return vk - 0x88;
            switch (vk)
            {
                case 0x99: return 0x31 - 0x21;
                case 0x9A: return 0x32 - 0x21;
                case 0x9B: return 0x34 - 0x21;
                default: return -1;
            }
        }

        internal static bool TryVk(byte vk, out byte hid)
        {
            hid = 0;
            if (vk == 0) return true;
            for (int i = 0; i < VkTable.Length; i += 2)
            {
                if (VkTable[i + 1] != vk) continue;
                hid = VkTable[i];
                return true;
            }
            return false;
        }

        internal static bool ContainsHid(byte hid)
        {
            if (hid == 0) return true;
            for (int i = 0; i < VkTable.Length; i += 2)
                if (VkTable[i] == hid) return true;
            return false;
        }

        public static bool TryConvertFactory(
            F87ProKeyboardLayoutKey key, F87KeyAssignmentLayer layer, out byte[] value)
        {
            if (key == null) throw new ArgumentNullException("key");
            string text = layer == F87KeyAssignmentLayer.Key ? key.OfficialCode : key.Fn1RawValue;
            value = null;
            if (text == null) return false;
            string[] fields = text.Split(',');
            byte[] record = new byte[16];
            record[3] = Convert.ToByte(fields[0].Trim(), 16);
            if (record[3] == 9)
            {
                uint minor = Convert.ToUInt32(fields[1].Trim(), 16);
                byte[] tag = BitConverter.GetBytes(0x09000000U | minor);
                Buffer.BlockCopy(tag, 0, record, 0, 4);
                Buffer.BlockCopy(BitConverter.GetBytes(
                    Convert.ToUInt32(fields[2].Trim(), 16)), 0, record, 8, 4);
            }
            else if (record[3] == 2)
            {
                uint keyboard = F87OfficialProfileReader.GetFactoryKeyboardValue(key);
                Buffer.BlockCopy(BitConverter.GetBytes(keyboard), 0, record, 4, 4);
            }
            else return false;
            string evidence;
            return TryConvert(record, out value, out evidence);
        }
    }

    // Only the single-profile BYCOMBO4 layout observed with the F87 Pro v2.01 driver.
    public static class F87OfficialProfileReader
    {
        private const int FileSize = 0x3400;
        private const int FirstKey = 0x3C;
        private const int LayerSize = 0x900;
        private const int RecordSize = 16;

        public static F87KeyAssignmentDraft ReadFile(string path)
        {
            using (FileStream stream = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            using (BinaryReader reader = new BinaryReader(stream))
            {
                if (stream.Length != FileSize)
                    throw new FormatException("仅支持 F87 Pro 单配置 profile.dct。");
                return Decode(reader.ReadBytes(FileSize));
            }
        }

        public static F87KeyAssignmentDraft Decode(byte[] data)
        {
            if (data == null || data.Length != FileSize)
                throw new FormatException("F87 Pro 配置长度不匹配。");

            F87KeyAssignmentDraft draft = F87KeyAssignmentDraft.CreateOfficialBaseline()
                .Rename("F87 Pro 官方本机配置");
            foreach (F87ProKeyboardLayoutKey key in F87ProKeyboardLayout.Official.Keys)
            {
                int offset = FirstKey + (key.KeyNumber - 1) * RecordSize;
                // Two independent index bytes per physical key distinguish this board
                // from other OEM layouts. The FN1 records have no index table.
                if (data[offset + 12] != key.LedIndex || data[offset + 13] != key.LedIndex)
                    throw new FormatException("配置的物理键位与 F87 Pro 不匹配。");

                draft.Set(F87KeyAssignmentLayer.Key, key.KeyNumber,
                    DecodeRecord(data, offset, key, false));
                draft.Set(F87KeyAssignmentLayer.Fn1, key.KeyNumber,
                    DecodeRecord(data, offset + LayerSize, key, true));
            }
            return draft;
        }

        private static F87KeyAssignment DecodeRecord(
            byte[] data, int offset, F87ProKeyboardLayoutKey key, bool fn)
        {
            uint tag = BitConverter.ToUInt32(data, offset);
            uint value = BitConverter.ToUInt32(data, offset + 4);
            uint action = BitConverter.ToUInt32(data, offset + 8);
            uint tail = BitConverter.ToUInt32(data, offset + 12);
            if (tail == (uint)(fn ? 0 : key.LedIndex * 257))
            {
                if (tag == 0x080000A2 && value == 0 && action == 0)
                    return new F87KeyAssignment(F87KeyAssignmentKind.Builtin, "Disable");
                // A skipped source record creates zero bytes in the host builder.
                // That does not prove "disabled" or "inherit default" in firmware.
                if (fn && tag == 0x09000001 && value == 0 && key.HasFn1Mapping &&
                    action == Convert.ToUInt32(key.Fn1RawValue.Split(',')[2].Trim(), 16))
                    return new F87KeyAssignment(F87KeyAssignmentKind.OfficialRaw, key.Fn1RawValue);
                if (tag == 0x02000000 && action == 0)
                {
                    if (!fn && value == DefaultValue(key))
                        return new F87KeyAssignment(F87KeyAssignmentKind.OfficialRaw, key.OfficialCode);
                    string name = KeyName(value);
                    if (name != null)
                        return new F87KeyAssignment(F87KeyAssignmentKind.KeyboardKey, name);
                    F87KeyAssignment chord = DecodeKeyboardCombination(value);
                    if (chord != null) return chord;
                }
                // OemDrv 91710C95...: 0x48C839 and 0x48CBBD dispatch
                // record majors 3/4 through the consumer-action table.
                uint major = tag >> 24;
                if ((major == 3 || major == 4) && value == 0 && action == 0)
                {
                    string name = MediaName(tag & 0x00FFFFFF);
                    if (name != null)
                        return new F87KeyAssignment(F87KeyAssignmentKind.Media, name);
                }
            }
            // Keep all bytes for unknown actions. This prefix cannot match a writable baseline.
            return new F87KeyAssignment(F87KeyAssignmentKind.OfficialRaw,
                "DCT:" + BitConverter.ToString(data, offset, RecordSize).Replace("-", ""));
        }

        private static F87KeyAssignment DecodeKeyboardCombination(uint value)
        {
            // The high byte contains source metadata for standalone modifier
            // selections; keep unfamiliar metadata raw rather than discarding it.
            if ((value & 0xFF000000) != 0) return null;
            List<string> names = new List<string>();
            string[] modifiers =
                { "LCtrl", "LShift", "LAlt", "LWin", "RCtrl", "RShift", "RAlt", "RWin" };
            for (int bit = 0; bit < 8; bit++)
                if ((value & (1U << bit)) != 0) names.Add(modifiers[bit]);
            for (int i = 1; i <= 2; i++)
            {
                byte vk = (byte)(value >> (i * 8));
                if (vk == 0) continue;
                string name = KeyName((uint)vk << 8);
                if (name == null || names.Contains(name)) return null;
                names.Add(name);
            }
            if (names.Count == 0) return null;
            F87KeyAssignment assignment = names.Count == 1
                ? new F87KeyAssignment(F87KeyAssignmentKind.KeyboardKey, names[0])
                : new F87KeyAssignment(F87KeyAssignmentKind.Chord, String.Join("+", names));
            byte[] record = new byte[16];
            record[3] = 2;
            Buffer.BlockCopy(BitConverter.GetBytes(value), 0, record, 4, 4);
            byte[] expected;
            string evidence;
            if (!F87OfficialRecordCodec.TryConvert(record, out expected, out evidence)) return null;
            byte[] matrix = new byte[512];
            matrix[510] = 0x5A;
            matrix[511] = 0xA5;
            if (!F87ProWiredKeyAssignmentCodec.CanApply(50, assignment)) return null;
            byte[] encoded = F87ProWiredKeyAssignmentCodec.Apply(
                matrix, F87KeyAssignmentLayer.Key, 50, assignment);
            for (int i = 0; i < 4; i++)
                if (encoded[9 * 4 + i] != expected[i]) return null;
            return assignment;
        }

        private static string MediaName(uint action)
        {
            switch (action)
            {
                case 0x21: return "Player";
                case 0x22: return "PlayPause";
                case 0x23: return "Stop";
                case 0x24: return "Previous";
                case 0x25: return "Next";
                case 0x26: return "VolumeUp";
                case 0x27: return "VolumeDown";
                case 0x28: return "Mute";
                case 0x29: return "BrightnessUp";
                case 0x2A: return "BrightnessDown";
                case 0x30: return "Mail";
                case 0x31: return "Calculator";
                case 0x32: return "MyComputer";
                case 0x33: return "Search";
                case 0x34: return "BrowserHome";
                case 0x35: return "BrowserBack";
                case 0x36: return "BrowserForward";
                case 0x37: return "BrowserStop";
                case 0x38: return "BrowserRefresh";
                case 0x39: return "Favorites";
                default: return null;
            }
        }

        internal static uint GetFactoryKeyboardValue(F87ProKeyboardLayoutKey key)
        {
            return DefaultValue(key);
        }

        private static uint DefaultValue(F87ProKeyboardLayoutKey key)
        {
            switch (key.Label)
            {
                case "LShift": return 0x10000002;
                case "RShift": return 0xA1000020;
                case "LCtrl": return 0x11000001;
                case "RCtrl": return 0xA3000010;
                case "LWin": return 0x5B000008;
                case "LAlt": return 0x12000004;
                case "RAlt": return 0xA5000040;
                default: return Convert.ToUInt32(key.OfficialCode.Split(',')[1].Trim(), 16) << 8;
            }
        }

        private static string KeyName(uint value)
        {
            if ((value & 0xFFFF00FF) == 0)
            {
                int vk = (int)(value >> 8);
                if (vk >= 0x60 && vk <= 0x69) return "Num" + (char)('0' + vk - 0x60);
                if ((vk >= '0' && vk <= '9') || (vk >= 'A' && vk <= 'Z'))
                    return ((char)vk).ToString();
            }
            foreach (F87ProKeyboardLayoutKey target in F87ProKeyboardLayout.Official.Keys)
            {
                if (DefaultValue(target) != value) continue;
                switch (target.Label)
                {
                    case "Esc": return "Escape";
                    case "PrtSc": return "PrintScreen";
                    case "SrcLock": return "ScrollLock";
                    case "PgUp": return "PageUp";
                    case "PgDn": return "PageDown";
                    case "App": return "Application";
                    default: return F87MacroKeyCatalog.IsSupported(target.Label) ? target.Label : null;
                }
            }
            return null;
        }
    }

    public static class F87KeyAssignmentDraftCodec
    {
        public const string Format = "pulsedrive-f87pro-assignment-draft";
        public const string Device = "aula-f87pro";
        public const int SchemaVersion = 1;
        public const int MaximumDocumentBytes = 32768;

        private static readonly UTF8Encoding StrictUtf8 =
            new UTF8Encoding(false, true);

        public static string Serialize(F87KeyAssignmentDraft draft)
        {
            if (draft == null)
            {
                throw new ArgumentNullException("draft");
            }

            DocumentData document = new DocumentData
            {
                Format = Format,
                SchemaVersion = SchemaVersion,
                Device = Device,
                Name = draft.Name,
                Key = ToRecords(draft.KeyAssignments),
                Fn1 = ToRecords(draft.Fn1Assignments)
            };

            using (MemoryStream stream = new MemoryStream())
            {
                new DataContractJsonSerializer(typeof(DocumentData))
                    .WriteObject(stream, document);
                byte[] bytes = stream.ToArray();
                if (bytes.Length > MaximumDocumentBytes)
                {
                    throw new FormatException(
                        "键位草稿超过 32 KiB 大小限制。");
                }
                return StrictUtf8.GetString(bytes);
            }
        }

        public static F87KeyAssignmentDraft Deserialize(string json)
        {
            if (json == null)
            {
                throw new ArgumentNullException("json");
            }

            byte[] bytes;
            try
            {
                bytes = StrictUtf8.GetBytes(json);
            }
            catch (EncoderFallbackException error)
            {
                throw new FormatException(
                    "键位草稿必须使用有效 UTF-8 文本。",
                    error);
            }
            if (bytes.Length > MaximumDocumentBytes)
            {
                throw new FormatException("键位草稿超过 32 KiB 大小限制。");
            }

            try
            {
                XmlDictionaryReaderQuotas quotas =
                    new XmlDictionaryReaderQuotas();
                quotas.MaxDepth = 8;
                quotas.MaxStringContentLength = 1024;
                quotas.MaxArrayLength = F87KeyAssignmentDraft.KeyCount;
                quotas.MaxBytesPerRead = MaximumDocumentBytes;
                quotas.MaxNameTableCharCount = 4096;

                DocumentData document;
                using (XmlDictionaryReader reader =
                    JsonReaderWriterFactory.CreateJsonReader(bytes, quotas))
                {
                    document = (DocumentData)new DataContractJsonSerializer(
                        typeof(DocumentData)).ReadObject(reader);
                }

                if (document == null ||
                    !String.Equals(document.Format, Format, StringComparison.Ordinal) ||
                    document.SchemaVersion != SchemaVersion ||
                    !String.Equals(document.Device, Device, StringComparison.Ordinal))
                {
                    throw new FormatException(
                        "此文件不是支持的 PulseDrive F87 Pro 键位草稿版本。");
                }

                return new F87KeyAssignmentDraft(
                    document.Name,
                    FromRecords(document.Key, "key"),
                    FromRecords(document.Fn1, "fn1"));
            }
            catch (XmlException error)
            {
                throw new FormatException("键位草稿 JSON 格式无效。", error);
            }
            catch (SerializationException error)
            {
                throw new FormatException("键位草稿 JSON 格式无效。", error);
            }
            catch (ArgumentException error)
            {
                throw new FormatException("键位草稿参数无效。", error);
            }
        }

        public static F87KeyAssignmentDraft ReadFile(string path)
        {
            if (String.IsNullOrWhiteSpace(path))
            {
                throw new ArgumentException("键位草稿路径不能为空。", "path");
            }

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
                throw new FormatException("键位草稿超过 32 KiB 大小限制。");
            }

            int offset = count >= 3 &&
                bytes[0] == 0xEF &&
                bytes[1] == 0xBB &&
                bytes[2] == 0xBF
                ? 3
                : 0;
            try
            {
                return Deserialize(StrictUtf8.GetString(
                    bytes,
                    offset,
                    count - offset));
            }
            catch (DecoderFallbackException error)
            {
                throw new FormatException(
                    "键位草稿必须使用 UTF-8 编码。",
                    error);
            }
        }

        public static void WriteFile(string path, F87KeyAssignmentDraft draft)
        {
            if (String.IsNullOrWhiteSpace(path))
            {
                throw new ArgumentException("键位草稿路径不能为空。", "path");
            }

            string contents = Serialize(draft);
            string destination = Path.GetFullPath(path);
            string directory = Path.GetDirectoryName(destination);
            if (String.IsNullOrEmpty(directory))
            {
                throw new ArgumentException("键位草稿路径无效。", "path");
            }
            Directory.CreateDirectory(directory);
            string temporary = Path.Combine(
                directory,
                "." + Path.GetFileName(destination) + "." +
                Guid.NewGuid().ToString("N") + ".tmp");
            try
            {
                using (FileStream stream = new FileStream(
                    temporary,
                    FileMode.CreateNew,
                    FileAccess.Write,
                    FileShare.None))
                {
                    byte[] bytes = StrictUtf8.GetBytes(contents);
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

        private static AssignmentData[] ToRecords(
            IList<F87KeyAssignment> assignments)
        {
            AssignmentData[] records =
                new AssignmentData[F87KeyAssignmentDraft.KeyCount];
            for (int index = 0; index < records.Length; index++)
            {
                F87KeyAssignment assignment = assignments[index];
                records[index] = new AssignmentData
                {
                    Key = index + 1,
                    Kind = assignment.Kind.ToString(),
                    Value = assignment.Value
                };
            }
            return records;
        }

        private static IList<F87KeyAssignment> FromRecords(
            AssignmentData[] records,
            string layer)
        {
            if (records == null ||
                records.Length != F87KeyAssignmentDraft.KeyCount)
            {
                throw new FormatException(
                    "键位草稿 " + layer + " 层必须包含 87 条记录。");
            }

            F87KeyAssignment[] assignments =
                new F87KeyAssignment[F87KeyAssignmentDraft.KeyCount];
            bool[] seen = new bool[assignments.Length];
            foreach (AssignmentData record in records)
            {
                if (record == null ||
                    record.Key < 1 ||
                    record.Key > assignments.Length ||
                    seen[record.Key - 1])
                {
                    throw new FormatException(
                        "键位草稿 " + layer + " 层包含重复或越界键位。");
                }

                F87KeyAssignmentKind kind;
                if (!TryParseKind(record.Kind, out kind))
                {
                    throw new FormatException(
                        "键位草稿包含未知的指派类别。");
                }

                try
                {
                    assignments[record.Key - 1] =
                        new F87KeyAssignment(kind, record.Value);
                }
                catch (ArgumentException error)
                {
                    throw new FormatException(
                        "键位草稿包含无效的指派值。",
                        error);
                }
                seen[record.Key - 1] = true;
            }

            for (int index = 0; index < seen.Length; index++)
            {
                if (!seen[index])
                {
                    throw new FormatException(
                        "键位草稿缺少 K" + (index + 1) + " 记录。");
                }
            }
            return assignments;
        }

        private static bool TryParseKind(
            string value,
            out F87KeyAssignmentKind kind)
        {
            kind = F87KeyAssignmentKind.Unassigned;
            if (String.Equals(value, "Unassigned", StringComparison.Ordinal))
            {
                return true;
            }
            if (String.Equals(value, "KeyboardKey", StringComparison.Ordinal))
            {
                kind = F87KeyAssignmentKind.KeyboardKey;
                return true;
            }
            if (String.Equals(value, "MouseButton", StringComparison.Ordinal))
            {
                kind = F87KeyAssignmentKind.MouseButton;
                return true;
            }
            if (String.Equals(value, "Media", StringComparison.Ordinal))
            {
                kind = F87KeyAssignmentKind.Media;
                return true;
            }
            if (String.Equals(value, "Builtin", StringComparison.Ordinal))
            {
                kind = F87KeyAssignmentKind.Builtin;
                return true;
            }
            if (String.Equals(value, "Chord", StringComparison.Ordinal))
            {
                kind = F87KeyAssignmentKind.Chord;
                return true;
            }
            if (String.Equals(value, "Macro", StringComparison.Ordinal))
            {
                kind = F87KeyAssignmentKind.Macro;
                return true;
            }
            if (String.Equals(value, "OfficialRaw", StringComparison.Ordinal))
            {
                kind = F87KeyAssignmentKind.OfficialRaw;
                return true;
            }
            return false;
        }

        [DataContract]
        private sealed class DocumentData
        {
            [DataMember(Name = "format", Order = 0)]
            public string Format;

            [DataMember(Name = "schemaVersion", Order = 1)]
            public int SchemaVersion;

            [DataMember(Name = "device", Order = 2)]
            public string Device;

            [DataMember(Name = "name", Order = 3)]
            public string Name;

            [DataMember(Name = "key", Order = 4)]
            public AssignmentData[] Key;

            [DataMember(Name = "fn1", Order = 5)]
            public AssignmentData[] Fn1;
        }

        [DataContract]
        private sealed class AssignmentData
        {
            [DataMember(Name = "key", Order = 0)]
            public int Key;

            [DataMember(Name = "kind", Order = 1)]
            public string Kind;

            [DataMember(Name = "value", Order = 2, EmitDefaultValue = false)]
            public string Value;
        }
    }
}
