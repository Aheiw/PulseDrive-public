using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

namespace PulseDrive.Core.Devices.Aula
{
    public enum F87ProWiredMatrixValueKind
    {
        Empty,
        Keyboard,
        Mouse,
        Multimedia,
        Macro,
        BuiltIn,
        Lighting,
        Fn,
        Unknown
    }

    public enum F87ProWiredMatrixEmptyMeaning
    {
        NotEmpty,
        NoFunction,
        InheritDefault,
        Unverified
    }

    public sealed class F87ProWiredMatrixSlot
    {
        private readonly byte[] _rawBytes;

        internal F87ProWiredMatrixSlot(
            byte layer,
            int slot,
            string keyLabel,
            F87ProWiredMatrixValueKind kind,
            string description,
            byte[] rawBytes,
            bool fullyDecoded,
            F87ProWiredMatrixEmptyMeaning emptyMeaning)
        {
            Layer = layer;
            Slot = slot;
            KeyLabel = keyLabel;
            Kind = kind;
            Description = description;
            _rawBytes = (byte[])rawBytes.Clone();
            IsFullyDecoded = fullyDecoded;
            EmptyMeaning = emptyMeaning;
        }

        public byte Layer { get; private set; }
        public int Slot { get; private set; }
        public string KeyLabel { get; private set; }
        public F87ProWiredMatrixValueKind Kind { get; private set; }
        public string Description { get; private set; }
        public bool IsFullyDecoded { get; private set; }
        public F87ProWiredMatrixEmptyMeaning EmptyMeaning { get; private set; }
        public byte[] RawBytes { get { return (byte[])_rawBytes.Clone(); } }
        public string RawHex
        {
            get
            {
                return String.Format(
                    CultureInfo.InvariantCulture,
                    "{0:X2} {1:X2} {2:X2} {3:X2}",
                    _rawBytes[0],
                    _rawBytes[1],
                    _rawBytes[2],
                    _rawBytes[3]);
            }
        }
    }

    /// <summary>
    /// Read-only interpretation of the F87 Pro wired key matrix. This class
    /// never creates HID reports or executes a decoded assignment.
    /// </summary>
    public static class F87ProWiredMatrixDecoder
    {
        public const int MatrixSlotCount = 128;
        public const int SignatureSlot = MatrixSlotCount - 1;
        public const int AssignmentSlotCount = SignatureSlot;

        private static readonly Dictionary<int, string> KeyLabels = CreateKeyLabels();
        private static readonly Dictionary<byte, string> Modifiers = CreateModifiers();
        private static readonly Dictionary<int, string> KeyboardUsages = CreateKeyboardUsages();
        private static readonly Dictionary<int, string> MediaUsages = CreateMediaUsages();

        public static IList<F87ProWiredMatrixSlot> DecodeLayer(
            byte layer,
            byte[] matrix)
        {
            if (layer > 3)
            {
                throw new ArgumentOutOfRangeException("layer");
            }
            if (!PulseDrive.Core.Protocols.Aula.F87ProWiredFeatureCodec
                .HasMatrixSignature(matrix))
            {
                throw new InvalidDataException(
                    "The F87 Pro wired matrix length or signature is invalid.");
            }

            List<F87ProWiredMatrixSlot> decoded =
                new List<F87ProWiredMatrixSlot>(AssignmentSlotCount);
            for (int slot = 0; slot < AssignmentSlotCount; slot++)
            {
                int offset = slot * 4;
                byte[] raw =
                {
                    matrix[offset],
                    matrix[offset + 1],
                    matrix[offset + 2],
                    matrix[offset + 3]
                };

                string label;
                KeyLabels.TryGetValue(slot, out label);
                decoded.Add(DecodeValue(layer, slot, label, raw));
            }

            return decoded.AsReadOnly();
        }

        private static F87ProWiredMatrixSlot DecodeValue(
            byte layer,
            int slot,
            string keyLabel,
            byte[] raw)
        {
            byte type = raw[0];
            byte first = raw[1];
            byte second = raw[2];
            byte third = raw[3];

            if (type == 0 && first == 0 && second == 0 && third == 0)
            {
                if (layer == 1)
                {
                    return Create(
                        layer,
                        slot,
                        keyLabel,
                        F87ProWiredMatrixValueKind.Empty,
                        "沿用默认层映射",
                        raw,
                        true,
                        F87ProWiredMatrixEmptyMeaning.InheritDefault);
                }
                if (layer == 0)
                {
                    return Create(
                        layer,
                        slot,
                        keyLabel,
                        F87ProWiredMatrixValueKind.Empty,
                        "无功能",
                        raw,
                        true,
                        F87ProWiredMatrixEmptyMeaning.NoFunction);
                }
                return Create(
                    layer,
                    slot,
                    keyLabel,
                    F87ProWiredMatrixValueKind.Empty,
                    "空值（FN2/Tap 层行为未验证）",
                    raw,
                    false,
                    F87ProWiredMatrixEmptyMeaning.Unverified);
            }

            switch (type)
            {
                case 0x00:
                    return DecodeKeyboard(layer, slot, keyLabel, raw);
                case 0x01:
                    return DecodeMouse(layer, slot, keyLabel, raw);
                case 0x02:
                    return DecodeMedia(layer, slot, keyLabel, raw);
                case 0x03:
                    return Create(
                        layer,
                        slot,
                        keyLabel,
                        F87ProWiredMatrixValueKind.Macro,
                        "宏（未解析，仅保留原始值）",
                        raw,
                        false,
                        F87ProWiredMatrixEmptyMeaning.NotEmpty);
                case 0x07:
                    return DecodeBuiltin(layer, slot, keyLabel, raw);
                case 0x08:
                    return DecodeLighting(layer, slot, keyLabel, raw);
                case 0x0D:
                    return DecodeFn(layer, slot, keyLabel, raw);
                default:
                    return Create(
                        layer,
                        slot,
                        keyLabel,
                        F87ProWiredMatrixValueKind.Unknown,
                        "未知类型（仅保留原始值）",
                        raw,
                        false,
                        F87ProWiredMatrixEmptyMeaning.NotEmpty);
            }
        }

        private static F87ProWiredMatrixSlot DecodeKeyboard(
            byte layer,
            int slot,
            string keyLabel,
            byte[] raw)
        {
            List<string> parts = new List<string>();
            bool fullyDecoded = true;
            for (int bit = 0; bit < 8; bit++)
            {
                if ((raw[1] & (1 << bit)) != 0)
                {
                    parts.Add(Modifiers[(byte)bit]);
                }
            }

            AddUsage(parts, raw[3], ref fullyDecoded);
            AddUsage(parts, raw[2], ref fullyDecoded);

            return Create(
                layer,
                slot,
                keyLabel,
                F87ProWiredMatrixValueKind.Keyboard,
                parts.Count == 0
                    ? "键盘键（无可识别用法码）"
                    : "键盘：" + String.Join(" + ", parts.ToArray()),
                raw,
                fullyDecoded,
                F87ProWiredMatrixEmptyMeaning.NotEmpty);
        }

        private static F87ProWiredMatrixSlot DecodeMouse(
            byte layer,
            int slot,
            string keyLabel,
            byte[] raw)
        {
            string button = MouseButtonName(raw[1]);
            bool fullyDecoded = button != null ||
                ((raw[1] == 8 || raw[1] == 9) &&
                 raw[2] == 0 &&
                 raw[3] == 0);
            string description;
            if (raw[1] == 8 || raw[1] == 9)
            {
                description = raw[1] == 8 ? "鼠标滚轮上" : "鼠标滚轮下";
                if (raw[2] != 0 || raw[3] != 0)
                {
                    description += String.Format(
                        CultureInfo.InvariantCulture,
                        "（连击参数 {0}, {1}）",
                        raw[2],
                        raw[3]);
                    fullyDecoded = false;
                }
            }
            else if (button != null)
            {
                description = "鼠标" + button;
                if (raw[2] > 0)
                {
                    description += String.Format(
                        CultureInfo.InvariantCulture,
                        "（连击 {0} 次，间隔原始值 {1}）",
                        raw[2],
                        raw[3]);
                }
                else if (raw[3] != 0)
                {
                    description += String.Format(
                        CultureInfo.InvariantCulture,
                        "（间隔原始值 {0}）",
                        raw[3]);
                    fullyDecoded = false;
                }
                else
                {
                    fullyDecoded = false;
                }
            }
            else
            {
                description = String.Format(
                    CultureInfo.InvariantCulture,
                    "鼠标（未知按钮 {0}，连击参数 {1}, {2}）",
                    raw[1],
                    raw[2],
                    raw[3]);
            }

            return Create(
                layer,
                slot,
                keyLabel,
                F87ProWiredMatrixValueKind.Mouse,
                description,
                raw,
                fullyDecoded,
                F87ProWiredMatrixEmptyMeaning.NotEmpty);
        }

        private static F87ProWiredMatrixSlot DecodeMedia(
            byte layer,
            int slot,
            string keyLabel,
            byte[] raw)
        {
            int usage = (raw[2] << 8) | raw[3];
            string name;
            bool known = MediaUsages.TryGetValue(usage, out name);
            if (raw[1] != 0)
            {
                known = false;
            }

            string description = name == null
                ? String.Format(
                    CultureInfo.InvariantCulture,
                    "多媒体用法码 0x{0:X3}（未知）",
                    usage)
                : "多媒体：" + name;
            if (raw[1] != 0)
            {
                description += "（保留字段非零，未验证）";
            }

            return Create(
                layer,
                slot,
                keyLabel,
                F87ProWiredMatrixValueKind.Multimedia,
                description,
                raw,
                known,
                F87ProWiredMatrixEmptyMeaning.NotEmpty);
        }

        private static F87ProWiredMatrixSlot DecodeBuiltin(
            byte layer,
            int slot,
            string keyLabel,
            byte[] raw)
        {
            string name = BuiltinName(raw[3]);
            bool known = name != null && raw[1] == 0 && raw[2] == 0;
            if (raw[3] == 0x0A)
            {
                known = false;
            }
            string description = known
                ? "键盘内置功能：" + name
                : raw[3] == 0x0A && raw[1] == 0 && raw[2] == 0
                    ? "键盘内置功能号 0x0A（Fn+G 含义未确认）"
                    : String.Format(
                    CultureInfo.InvariantCulture,
                    "键盘内置功能号 0x{0:X2}（未知或字段未验证）",
                    raw[3]);

            return Create(
                layer,
                slot,
                keyLabel,
                F87ProWiredMatrixValueKind.BuiltIn,
                description,
                raw,
                known,
                F87ProWiredMatrixEmptyMeaning.NotEmpty);
        }

        private static F87ProWiredMatrixSlot DecodeLighting(
            byte layer,
            int slot,
            string keyLabel,
            byte[] raw)
        {
            string item = LightingItem(raw[1]);
            string direction = LightingDirection(raw[2]);
            string area = LightingArea(raw[3]);
            bool known = item != null && direction != null && area != null;
            string description = known
                ? String.Format(
                    CultureInfo.InvariantCulture,
                    "灯光控制：{0}{1}（{2}）",
                    area,
                    item,
                    direction)
                : String.Format(
                    CultureInfo.InvariantCulture,
                    "灯光控制（未知字段 {0:X2} {1:X2} {2:X2}）",
                    raw[1],
                    raw[2],
                    raw[3]);

            return Create(
                layer,
                slot,
                keyLabel,
                F87ProWiredMatrixValueKind.Lighting,
                description,
                raw,
                known,
                F87ProWiredMatrixEmptyMeaning.NotEmpty);
        }

        private static F87ProWiredMatrixSlot DecodeFn(
            byte layer,
            int slot,
            string keyLabel,
            byte[] raw)
        {
            bool layoutValid = raw[2] == 0 && raw[3] == 0 && raw[1] <= 1;
            string description = layoutValid
                ? raw[1] == 0 ? "Fn 键：FN1" : "Fn 键：FN2"
                : "Fn 键值（字段未识别）";

            return Create(
                layer,
                slot,
                keyLabel,
                layoutValid
                    ? F87ProWiredMatrixValueKind.Fn
                    : F87ProWiredMatrixValueKind.Unknown,
                description,
                raw,
                layoutValid,
                F87ProWiredMatrixEmptyMeaning.NotEmpty);
        }

        private static void AddUsage(
            IList<string> parts,
            byte usage,
            ref bool fullyDecoded)
        {
            if (usage == 0)
            {
                return;
            }

            string name;
            if (KeyboardUsages.TryGetValue(usage, out name))
            {
                parts.Add(name);
            }
            else
            {
                parts.Add(String.Format(
                    CultureInfo.InvariantCulture,
                    "未知 HID 0x{0:X2}",
                    usage));
                fullyDecoded = false;
            }
        }

        private static string MouseButtonName(byte button)
        {
            switch (button)
            {
                case 1: return "左键";
                case 2: return "右键";
                case 3: return "中键";
                case 4: return "后退";
                case 5: return "前进";
                default: return null;
            }
        }

        private static string BuiltinName(byte feature)
        {
            switch (feature)
            {
                case 0x01: return "锁 Win 键";
                case 0x02: return "锁键盘";
                case 0x04: return "复位键盘";
                case 0x05: return "蓝牙设备 1";
                case 0x06: return "蓝牙设备 2";
                case 0x07: return "蓝牙设备 3";
                case 0x08: return "2.4G 模式";
                case 0x0A: return "Fn+G 功能（含义未确认）";
                case 0x0C: return "灯带显示电量";
                case 0x18: return "Windows 模式";
                case 0x19: return "Android 模式";
                case 0x1A: return "Mac 模式";
                case 0x1B: return "iOS 模式";
                default: return null;
            }
        }

        private static string LightingItem(byte item)
        {
            switch (item)
            {
                case 0: return "灯效";
                case 2: return "颜色";
                case 3: return "亮度";
                case 4: return "速度";
                default: return null;
            }
        }

        private static string LightingDirection(byte direction)
        {
            switch (direction)
            {
                case 0: return "循环切换";
                case 1: return "增加";
                case 2: return "减少";
                default: return null;
            }
        }

        private static string LightingArea(byte area)
        {
            switch (area)
            {
                case 0: return "键盘背光";
                case 1: return "侧灯";
                case 2: return "灯带";
                default: return null;
            }
        }

        private static F87ProWiredMatrixSlot Create(
            byte layer,
            int slot,
            string keyLabel,
            F87ProWiredMatrixValueKind kind,
            string description,
            byte[] raw,
            bool fullyDecoded,
            F87ProWiredMatrixEmptyMeaning emptyMeaning)
        {
            return new F87ProWiredMatrixSlot(
                layer,
                slot,
                keyLabel,
                kind,
                description,
                raw,
                fullyDecoded,
                emptyMeaning);
        }

        private static Dictionary<int, string> CreateKeyLabels()
        {
            Dictionary<int, string> labels = new Dictionary<int, string>();
            foreach (F87ProKeyboardLayoutKey key in F87ProKeyboardLayout.Official.Keys)
            {
                labels.Add(key.LedIndex, key.Label);
            }
            return labels;
        }

        private static Dictionary<byte, string> CreateModifiers()
        {
            return new Dictionary<byte, string>
            {
                { 0, "LCtrl" },
                { 1, "LShift" },
                { 2, "LAlt" },
                { 3, "LWin" },
                { 4, "RCtrl" },
                { 5, "RShift" },
                { 6, "RAlt" },
                { 7, "RWin" }
            };
        }

        private static Dictionary<int, string> CreateKeyboardUsages()
        {
            Dictionary<int, string> usages = new Dictionary<int, string>();
            for (int index = 0; index < 26; index++)
            {
                usages.Add(0x04 + index, ((char)('A' + index)).ToString());
            }
            for (int index = 0; index < 9; index++)
            {
                usages.Add(0x1E + index, ((char)('1' + index)).ToString());
            }
            usages[0x27] = "0";

            string[] punctuation =
            {
                "Enter", "Esc", "Backspace", "Tab", "Space", "-", "=", "[", "]", "\\",
                "#(ISO)", ";", "'", "`", ",", ".", "/", "CapsLock"
            };
            for (int index = 0; index < punctuation.Length; index++)
            {
                usages[0x28 + index] = punctuation[index];
            }

            for (int index = 0; index < 12; index++)
            {
                usages[0x3A + index] = "F" + (index + 1).ToString(CultureInfo.InvariantCulture);
            }
            usages[0x46] = "PrtSc";
            usages[0x47] = "ScrLk";
            usages[0x48] = "Pause";
            usages[0x49] = "Insert";
            usages[0x4A] = "Home";
            usages[0x4B] = "PgUp";
            usages[0x4C] = "Delete";
            usages[0x4D] = "End";
            usages[0x4E] = "PgDn";
            usages[0x4F] = "Right";
            usages[0x50] = "Left";
            usages[0x51] = "Down";
            usages[0x52] = "Up";
            usages[0x53] = "NumLock";
            usages[0x54] = "Num /";
            usages[0x55] = "Num *";
            usages[0x56] = "Num -";
            usages[0x57] = "Num +";
            usages[0x58] = "Num Enter";
            for (int index = 0; index < 9; index++)
            {
                usages[0x59 + index] =
                    "Num " + (index + 1).ToString(CultureInfo.InvariantCulture);
            }
            usages[0x62] = "Num 0";
            usages[0x63] = "Num .";
            usages[0x64] = "\\(ISO)";
            usages[0x67] = "Num =";
            usages[0x65] = "App";
            usages[0x68] = "F13";
            for (int index = 0; index < 11; index++)
            {
                usages[0x69 + index] =
                    "F" + (index + 14).ToString(CultureInfo.InvariantCulture);
            }
            usages[0x74] = "Execute";
            usages[0x75] = "Help";
            usages[0x76] = "Menu";
            usages[0x77] = "Select";
            usages[0x78] = "Stop";
            usages[0x79] = "Again";
            usages[0x7A] = "Undo";
            usages[0x7B] = "Cut";
            usages[0x7C] = "Copy";
            usages[0x7D] = "Paste";
            usages[0x7E] = "Find";
            usages[0x85] = "Num ,";
            usages[0x87] = "Ro";
            usages[0x88] = "Kana";
            usages[0x89] = "¥";
            usages[0x8A] = "Convert";
            usages[0x8B] = "Non-convert";
            usages[0x90] = "한/영";
            usages[0x91] = "한자";
            for (int index = 0; index < 8; index++)
            {
                usages[0xE0 + index] = Modifiers[(byte)index];
            }
            return usages;
        }

        private static Dictionary<int, string> CreateMediaUsages()
        {
            return new Dictionary<int, string>
            {
                { 0x0CD, "播放/暂停" },
                { 0x0E2, "静音" },
                { 0x0B7, "停止播放" },
                { 0x0B6, "上一曲" },
                { 0x0B5, "下一曲" },
                { 0x0E9, "音量 +" },
                { 0x0EA, "音量 -" },
                { 0x223, "浏览器主页" },
                { 0x192, "计算器" },
                { 0x18A, "邮件" },
                { 0x194, "我的电脑" },
                { 0x22A, "收藏夹" },
                { 0x06F, "屏幕亮度 +" },
                { 0x070, "屏幕亮度 -" },
                { 0x183, "播放器" },
                { 0x221, "搜索" },
                { 0x224, "浏览器后退" },
                { 0x225, "浏览器前进" },
                { 0x226, "浏览器停止" },
                { 0x227, "浏览器刷新" }
            };
        }
    }
}
