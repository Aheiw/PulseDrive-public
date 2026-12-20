using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using PulseDrive.Core.Devices.Aula;
using PulseDrive.Core.Protocols.Aula;

namespace PulseDrive.Core.Profiles
{
    public static class F87ProWiredKeyAssignmentCodec
    {
        private const int ReportLength = 520;
        private const int SlotOffset = 8;
        private const int TrailerOffset = 518;
        private const string FactoryBaseTemplate =
            "BgMAAAEAAAIAAAApAAAANQAAACsAAAA5AAIAAAABAAAAAAAAAAAAHgAAABQAAAAEAAAAHQAIAAAAAAA6AAAAHwAAABoAAAAWAAAAGwAEAAAAAAA7AAAAIAAAAAgAAAAHAAAABgAAAAAAAAA8AAAAIQAAABUAAAAJAAAAGQAAAAAAAAA9AAAAIgAAABcAAAAKAAAABQAAACwAAAA+AAAAIwAAABwAAAALAAAAEQAAAAAAAAA/AAAAJAAAABgAAAANAAAAEAAAAAAAAABAAAAAJQAAAAwAAAAOAAAANgBAAAAAAABBAAAAJgAAABIAAAAPAAAANw0AAAAAAABCAAAAJwAAABMAAAAzAAAAOAAAAGUAAABDAAAALQAAAC8AAAA0AAAAAAAAAAAAAABEAAAALgAAADAAAAAAAAAAAAAAAAAAAABFAAAAKgAAADEAAAAoACAAAAAQAAAAAABGAAAASQAAAEwAAAAAAAAAAAAAAFAAAABHAAAASgAAAE0AAAAAAAAAUgAAAFEAAABIAAAASwAAAE4AAAAAAAAAAAAAAE8AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAABapQ==";

        public static bool CanApply(
            int keyNumber,
            F87KeyAssignment assignment)
        {
            if (assignment == null || !IsWritableTargetKey(keyNumber))
            {
                return false;
            }

            byte type;
            byte first;
            byte second;
            byte third;
            return TryEncode(
                assignment,
                out type,
                out first,
                out second,
                out third);
        }

        public static bool CanWriteWithOfficialEvidence(int keyNumber, F87KeyAssignment assignment)
        {
            if (!CanApply(keyNumber, assignment) ||
                assignment.Kind == F87KeyAssignmentKind.Unassigned) return false;
            byte type, first, second, third;
            if (!TryEncode(assignment, out type, out first, out second, out third)) return false;
            if (assignment.Kind == F87KeyAssignmentKind.Builtin && assignment.Value == "Disable") return true;
            if (type == 0)
                return F87OfficialRecordCodec.ContainsHid(second) &&
                    F87OfficialRecordCodec.ContainsHid(third) &&
                    (first != 0 || second != 0 || third != 0);
            if (assignment.Kind == F87KeyAssignmentKind.MouseButton)
                return assignment.Value != "Back" && assignment.Value != "Forward";
            if (assignment.Kind == F87KeyAssignmentKind.Media) return true;
            if (assignment.Kind == F87KeyAssignmentKind.Builtin)
            {
                foreach (F87ProKeyboardLayoutKey key in F87ProKeyboardLayout.Official.Keys)
                {
                    byte[] factory;
                    if (F87OfficialRecordCodec.TryConvertFactory(key, F87KeyAssignmentLayer.Fn1, out factory) &&
                        factory[0] == type && factory[1] == first &&
                        factory[2] == second && factory[3] == third) return true;
                }
            }
            return false;
        }

        public static byte[] CreateFactoryBaseReport()
        {
            byte[] report = Convert.FromBase64String(FactoryBaseTemplate);
            ValidateReport(report, F87KeyAssignmentLayer.Key);
            return report;
        }

        public static byte[] CreateDraftReport(
            F87KeyAssignmentDraft draft,
            out int appliedKeyCount)
        {
            return CreateDraftReport(
                draft,
                CreateFactoryBaseReport(),
                out appliedKeyCount);
        }

        public static byte[] CreateDraftReport(
            F87KeyAssignmentDraft draft,
            byte[] baseReport,
            out int appliedKeyCount)
        {
            if (draft == null)
            {
                throw new ArgumentNullException("draft");
            }

            ValidateReport(baseReport, F87KeyAssignmentLayer.Key);
            byte[] report = (byte[])baseReport.Clone();
            appliedKeyCount = 0;
            foreach (F87ProKeyboardLayoutKey key in
                F87ProKeyboardLayout.Official.Keys)
            {
                F87KeyAssignment assignment = draft.Get(
                    F87KeyAssignmentLayer.Key,
                    key.KeyNumber);

                if (assignment.Kind == F87KeyAssignmentKind.OfficialRaw)
                {
                    if (!String.Equals(
                        assignment.Value,
                        key.OfficialCode,
                        StringComparison.Ordinal))
                    {
                        throw new NotSupportedException(
                            "K" + key.KeyNumber.ToString(
                                CultureInfo.InvariantCulture) +
                            " has a non-baseline raw value that cannot be encoded.");
                    }
                    continue;
                }

                if (!CanApply(key.KeyNumber, assignment))
                {
                    throw new NotSupportedException(
                        "K" + key.KeyNumber.ToString(
                            CultureInfo.InvariantCulture) +
                        " uses a mapping that the wired KEY report cannot encode.");
                }

                report = Apply(
                    report,
                    F87KeyAssignmentLayer.Key,
                    key.KeyNumber,
                    assignment);
                appliedKeyCount++;
            }

            if (appliedKeyCount == 0)
            {
                throw new NotSupportedException(
                    "The draft has no writable KEY assignments; refusing to send a factory-only layer.");
            }

            return report;
        }

        public static byte[] CreateDraftMatrix(
            F87KeyAssignmentDraft draft,
            F87KeyAssignmentLayer layer,
            byte[] baseMatrix,
            out int appliedKeyCount)
        {
            return CreateDraftMatrix(
                draft,
                layer,
                baseMatrix,
                null,
                out appliedKeyCount);
        }

        public static byte[] CreateDraftMatrix(
            F87KeyAssignmentDraft draft,
            F87KeyAssignmentLayer layer,
            byte[] baseMatrix,
            IEnumerable<int> selectedKeyNumbers,
            out int appliedKeyCount)
        {
            if (draft == null)
            {
                throw new ArgumentNullException("draft");
            }
            if (layer != F87KeyAssignmentLayer.Key &&
                layer != F87KeyAssignmentLayer.Fn1)
            {
                throw new ArgumentOutOfRangeException("layer");
            }
            if (!F87ProWiredFeatureCodec.HasMatrixSignature(baseMatrix))
            {
                throw new ArgumentException(
                    "A signed current F87 matrix is required.",
                    "baseMatrix");
            }

            HashSet<int> selectedKeys = null;
            if (selectedKeyNumbers != null)
            {
                selectedKeys = new HashSet<int>();
                foreach (int keyNumber in selectedKeyNumbers)
                {
                    if (!IsWritableTargetKey(keyNumber))
                    {
                        throw new NotSupportedException(
                            "K" + keyNumber.ToString(
                                CultureInfo.InvariantCulture) +
                            " is not a writable physical key.");
                    }
                    if (!selectedKeys.Add(keyNumber))
                    {
                        throw new ArgumentException(
                            "The selected key list contains a duplicate key.",
                            "selectedKeyNumbers");
                    }
                }
                if (selectedKeys.Count == 0)
                {
                    throw new ArgumentException(
                        "At least one writable key must be selected.",
                        "selectedKeyNumbers");
                }
            }

            byte[] matrix = (byte[])baseMatrix.Clone();
            appliedKeyCount = 0;
            foreach (F87ProKeyboardLayoutKey key in
                F87ProKeyboardLayout.Official.Keys)
            {
                if (selectedKeys != null &&
                    !selectedKeys.Contains(key.KeyNumber))
                {
                    continue;
                }

                F87KeyAssignment assignment = draft.Get(layer, key.KeyNumber);
                string officialValue = layer == F87KeyAssignmentLayer.Key
                    ? key.OfficialCode
                    : key.Fn1RawValue;

                if (assignment.Kind == F87KeyAssignmentKind.OfficialRaw)
                {
                    if (!String.Equals(
                        assignment.Value,
                        officialValue,
                        StringComparison.Ordinal))
                    {
                        throw new NotSupportedException(
                            "K" + key.KeyNumber.ToString(
                                CultureInfo.InvariantCulture) +
                            " has a non-baseline raw value that cannot be encoded.");
                    }
                    if (selectedKeys != null)
                    {
                        byte[] factoryValue;
                        if (!F87OfficialRecordCodec.TryConvertFactory(key, layer, out factoryValue))
                            throw new NotSupportedException("The selected factory mapping has no confirmed conversion.");
                        int factoryOffset = key.LedIndex * 4;
                        bool factoryChanged = false;
                        for (int i = 0; i < 4; i++)
                        {
                            if (matrix[factoryOffset + i] != factoryValue[i]) factoryChanged = true;
                            matrix[factoryOffset + i] = factoryValue[i];
                        }
                        if (factoryChanged) appliedKeyCount++;
                    }
                    continue;
                }

                if (layer == F87KeyAssignmentLayer.Fn1 &&
                    officialValue == null &&
                    assignment.Kind == F87KeyAssignmentKind.Unassigned)
                {
                    continue;
                }

                if (!CanApply(key.KeyNumber, assignment))
                {
                    throw new NotSupportedException(
                        "K" + key.KeyNumber.ToString(
                            CultureInfo.InvariantCulture) +
                        " uses a mapping that the wired layer report cannot encode.");
                }

                byte[] updatedMatrix = Apply(
                    matrix,
                    layer,
                    key.KeyNumber,
                    assignment);
                int slotOffset = GetMatrixSlot(key.KeyNumber) * 4;
                bool changed = false;
                for (int index = 0; index < 4; index++)
                {
                    if (matrix[slotOffset + index] !=
                        updatedMatrix[slotOffset + index])
                    {
                        changed = true;
                        break;
                    }
                }
                if (!changed)
                {
                    continue;
                }

                matrix = updatedMatrix;
                appliedKeyCount++;
            }

            if (appliedKeyCount == 0)
            {
                throw new NotSupportedException(
                    "The draft has no changed writable assignments for this layer.");
            }

            return matrix;
        }

        public static byte[] Apply(
            byte[] currentReport,
            F87KeyAssignmentLayer layer,
            int keyNumber,
            F87KeyAssignment assignment)
        {
            if (layer != F87KeyAssignmentLayer.Key &&
                layer != F87KeyAssignmentLayer.Fn1)
            {
                throw new NotSupportedException(
                    "Only the wired KEY and FN1 candidate layers are supported.");
            }
            if (assignment == null)
            {
                throw new ArgumentNullException("assignment");
            }
            int payloadOffset;
            if (currentReport != null &&
                currentReport.Length == F87ProWiredFeatureCodec.MatrixLength)
            {
                if (!F87ProWiredFeatureCodec.HasMatrixSignature(currentReport))
                {
                    throw new InvalidDataException(
                        "The F87 Pro matrix signature is invalid.");
                }
                payloadOffset = 0;
            }
            else
            {
                if (layer != F87KeyAssignmentLayer.Key)
                {
                    throw new NotSupportedException(
                        "FN1 updates require a signed current matrix payload.");
                }
                ValidateReport(currentReport, layer);
                payloadOffset = SlotOffset;
            }
            if (!IsWritableTargetKey(keyNumber))
            {
                throw new NotSupportedException(
                    "This physical key is locked or has no validated keybind slot.");
            }

            byte type;
            byte first;
            byte second;
            byte third;
            if (!TryEncode(
                    assignment,
                    out type,
                    out first,
                    out second,
                    out third))
            {
                throw new NotSupportedException(
                    "Only an observed keyboard, mouse, media, built-in, supported chord, or unassigned value can be written.");
            }

            int offset = payloadOffset + GetMatrixSlot(keyNumber) * 4;
            int upperBound = payloadOffset == 0
                ? F87ProWiredFeatureCodec.MatrixLength - 4
                : TrailerOffset - 4;
            if (offset > upperBound)
            {
                throw new InvalidDataException(
                    "The selected key overlaps the keybind report trailer.");
            }

            byte[] next = (byte[])currentReport.Clone();
            next[offset] = type;
            next[offset + 1] = first;
            next[offset + 2] = second;
            next[offset + 3] = third;
            return next;
        }

        public static bool IsWritableTargetKey(int keyNumber)
        {
            F87ProKeyboardLayoutKey key = FindKeyOrNull(keyNumber);
            if (key == null ||
                String.Equals(key.Label, "FN", StringComparison.OrdinalIgnoreCase) ||
                IsFunctionKey(key.Label))
            {
                return false;
            }

            return F87ProWiredFeatureCodec.IsWritableMatrixSlot(key.LedIndex);
        }

        public static int GetMatrixSlot(int keyNumber)
        {
            if (!IsWritableTargetKey(keyNumber))
            {
                throw new NotSupportedException(
                    "This physical key is locked or has no validated keybind slot.");
            }
            return FindKey(keyNumber).LedIndex;
        }

        public static bool IsValidReport(
            byte[] report,
            F87KeyAssignmentLayer layer)
        {
            try
            {
                ValidateReport(report, layer);
                return true;
            }
            catch (ArgumentException)
            {
                return false;
            }
            catch (InvalidDataException)
            {
                return false;
            }
            catch (NotSupportedException)
            {
                return false;
            }
        }

        private static void ValidateReport(
            byte[] report,
            F87KeyAssignmentLayer layer)
        {
            if (report == null || report.Length != ReportLength)
            {
                throw new ArgumentException(
                    "The AULA keybind report must be exactly 520 bytes.",
                    "report");
            }
            if (layer != F87KeyAssignmentLayer.Key)
            {
                throw new NotSupportedException(
                    "Only the wired KEY layer template is supported.");
            }
            if (report[0] != 0x06 ||
                report[1] != 0x03 ||
                report[2] != 0x00 ||
                report[3] != 0x00 ||
                report[4] != 0x01 ||
                report[5] != 0x00 ||
                report[TrailerOffset] != 0x5A ||
                report[TrailerOffset + 1] != 0xA5)
            {
                throw new InvalidDataException(
                    "The AULA keybind report header, layer, or trailer is invalid.");
            }
        }

        public static byte MacroUsage(string key)
        {
            byte type, mask, second, code;
            if (!TryEncode(new F87KeyAssignment(F87KeyAssignmentKind.KeyboardKey, key),
                out type, out mask, out second, out code) || type != 0 || second != 0)
                throw new NotSupportedException("此宏按键无法转换为设备事件：" + key);
            for (int i = 0; i < 8; i++)
                if (mask == (1 << i)) return (byte)(0xE0 + i);
            if (mask != 0 || code == 0 || !F87OfficialRecordCodec.ContainsHid(code))
                throw new NotSupportedException("此宏按键缺少设备编码：" + key);
            return code;
        }

        private static bool TryEncode(
            F87KeyAssignment assignment,
            out byte type,
            out byte first,
            out byte second,
            out byte third)
        {
            type = 0;
            first = 0;
            second = 0;
            third = 0;
            if (assignment.Kind == F87KeyAssignmentKind.Unassigned)
            {
                return true;
            }

            if (assignment.Kind == F87KeyAssignmentKind.Chord)
            {
                return TryEncodeChord(
                    assignment.Value,
                    out type,
                    out first,
                    out second,
                    out third);
            }

            if (assignment.Kind == F87KeyAssignmentKind.Builtin)
            {
                if (assignment.Value == "Disable") return true;
                type = 0x07;
                switch (assignment.Value)
                {
                    case "LockWin": third = 0x01; return true;
                    case "LockKeyboard": third = 0x02; return true;
                    case "ResetKeyboard": third = 0x04; return true;
                    case "Bluetooth1": third = 0x05; return true;
                    case "Bluetooth2": third = 0x06; return true;
                    case "Bluetooth3": third = 0x07; return true;
                    case "Wireless24G": third = 0x08; return true;
                    case "BatteryLighting": third = 0x0C; return true;
                    case "WindowsMode": third = 0x18; return true;
                    case "AndroidMode": third = 0x19; return true;
                    case "MacMode": third = 0x1A; return true;
                    case "IosMode": third = 0x1B; return true;
                    default:
                        return false;
                }
            }

            if (assignment.Kind == F87KeyAssignmentKind.MouseButton)
            {
                type = 0x01;
                switch (assignment.Value)
                {
                    case "Left": first = 1; second = 1; return true;
                    case "Right": first = 2; second = 1; return true;
                    case "Middle": first = 3; second = 1; return true;
                    case "DoubleClick": first = 1; second = 2; return true;
                    case "Back": first = 4; second = 1; return true;
                    case "Forward": first = 5; second = 1; return true;
                    case "WheelUp": first = 8; return true;
                    case "WheelDown": first = 9; return true;
                    default:
                        return false;
                }
            }

            if (assignment.Kind == F87KeyAssignmentKind.Media)
            {
                int mediaUsage;
                switch (assignment.Value)
                {
                    case "PlayPause": mediaUsage = 0x0CD; break;
                    case "Mute": mediaUsage = 0x0E2; break;
                    case "Stop": mediaUsage = 0x0B7; break;
                    case "Previous": mediaUsage = 0x0B6; break;
                    case "Next": mediaUsage = 0x0B5; break;
                    case "VolumeUp": mediaUsage = 0x0E9; break;
                    case "VolumeDown": mediaUsage = 0x0EA; break;
                    case "BrowserHome": mediaUsage = 0x223; break;
                    case "Calculator": mediaUsage = 0x192; break;
                    case "Mail": mediaUsage = 0x18A; break;
                    case "MyComputer": mediaUsage = 0x194; break;
                    case "Favorites": mediaUsage = 0x22A; break;
                    case "BrightnessUp": mediaUsage = 0x06F; break;
                    case "BrightnessDown": mediaUsage = 0x070; break;
                    case "Player": mediaUsage = 0x183; break;
                    case "Search": mediaUsage = 0x221; break;
                    case "BrowserBack": mediaUsage = 0x224; break;
                    case "BrowserForward": mediaUsage = 0x225; break;
                    case "BrowserStop": mediaUsage = 0x226; break;
                    case "BrowserRefresh": mediaUsage = 0x227; break;
                    default:
                        return false;
                }

                type = 0x02;
                second = (byte)(mediaUsage >> 8);
                third = (byte)mediaUsage;
                return true;
            }

            if (assignment.Kind != F87KeyAssignmentKind.KeyboardKey)
            {
                return false;
            }

            string name = assignment.Value;
            if (name != null && name.Length == 1)
            {
                char value = name[0];
                if (value >= 'A' && value <= 'Z')
                {
                    third = (byte)(0x04 + value - 'A');
                    return true;
                }
                if (value >= '1' && value <= '9')
                {
                    third = (byte)(0x1E + value - '1');
                    return true;
                }
                if (value == '0')
                {
                    third = 0x27;
                    return true;
                }
            }

            if (name != null &&
                name.Length >= 2 &&
                name[0] == 'F')
            {
                int functionNumber;
                if (Int32.TryParse(
                        name.Substring(1),
                        NumberStyles.None,
                        CultureInfo.InvariantCulture,
                        out functionNumber) &&
                    functionNumber >= 1 &&
                    functionNumber <= 24)
                {
                    third = (byte)(functionNumber <= 12
                        ? 0x39 + functionNumber
                        : 0x5B + functionNumber);
                    return true;
                }
            }

            switch (name)
            {
                case "Ctrl":
                case "LCtrl": first = 0x01; return true;
                case "Shift":
                case "LShift": first = 0x02; return true;
                case "Alt":
                case "LAlt": first = 0x04; return true;
                case "LWin": first = 0x08; return true;
                case "RCtrl": first = 0x10; return true;
                case "RShift": first = 0x20; return true;
                case "RAlt": first = 0x40; return true;
                case "RWin": first = 0x80; return true;
                case "Enter": third = 0x28; return true;
                case "Escape": third = 0x29; return true;
                case "Backspace": third = 0x2A; return true;
                case "Tab": third = 0x2B; return true;
                case "Space": third = 0x2C; return true;
                case "CapsLock": third = 0x39; return true;
                case "Insert": third = 0x49; return true;
                case "Home": third = 0x4A; return true;
                case "PageUp": third = 0x4B; return true;
                case "Delete": third = 0x4C; return true;
                case "End": third = 0x4D; return true;
                case "PageDown": third = 0x4E; return true;
                case "Right": third = 0x4F; return true;
                case "Left": third = 0x50; return true;
                case "Down": third = 0x51; return true;
                case "Up": third = 0x52; return true;
                case "Minus": third = 0x2D; return true;
                case "Equal": third = 0x2E; return true;
                case "LeftBracket": third = 0x2F; return true;
                case "RightBracket": third = 0x30; return true;
                case "Backslash": third = 0x31; return true;
                case "Hash": third = 0x32; return true;
                case "Semicolon": third = 0x33; return true;
                case "Quote": third = 0x34; return true;
                case "Grave": third = 0x35; return true;
                case "Comma": third = 0x36; return true;
                case "Period": third = 0x37; return true;
                case "Slash": third = 0x38; return true;
                case "PrintScreen": third = 0x46; return true;
                case "ScrollLock": third = 0x47; return true;
                case "Pause": third = 0x48; return true;
                case "NumLock": third = 0x53; return true;
                case "NumDivide": third = 0x54; return true;
                case "NumMultiply": third = 0x55; return true;
                case "NumMinus": third = 0x56; return true;
                case "NumPlus": third = 0x57; return true;
                case "NumEnter": third = 0x58; return true;
                case "Num1": third = 0x59; return true;
                case "Num2": third = 0x5A; return true;
                case "Num3": third = 0x5B; return true;
                case "Num4": third = 0x5C; return true;
                case "Num5": third = 0x5D; return true;
                case "Num6": third = 0x5E; return true;
                case "Num7": third = 0x5F; return true;
                case "Num8": third = 0x60; return true;
                case "Num9": third = 0x61; return true;
                case "Num0": third = 0x62; return true;
                case "NumDecimal": third = 0x63; return true;
                case "NumEqual": third = 0x67; return true;
                case "Execute": third = 0x74; return true;
                case "Help": third = 0x75; return true;
                case "Menu": third = 0x76; return true;
                case "Select": third = 0x77; return true;
                case "Stop": third = 0x78; return true;
                case "Again": third = 0x79; return true;
                case "Undo": third = 0x7A; return true;
                case "Cut": third = 0x7B; return true;
                case "Copy": third = 0x7C; return true;
                case "Paste": third = 0x7D; return true;
                case "Find": third = 0x7E; return true;
                case "BackslashIso": third = 0x64; return true;
                case "Application": third = 0x65; return true;
                case "NumComma": third = 0x85; return true;
                case "Ro": third = 0x87; return true;
                case "Kana": third = 0x88; return true;
                case "Yen": third = 0x89; return true;
                case "Convert": third = 0x8A; return true;
                case "NonConvert": third = 0x8B; return true;
                case "Hangul": third = 0x90; return true;
                case "Hanja": third = 0x91; return true;
                default:
                    return assignment.Kind == F87KeyAssignmentKind.Unassigned;
            }
        }

        private static bool TryEncodeChord(
            string value,
            out byte type,
            out byte first,
            out byte second,
            out byte third)
        {
            type = 0;
            first = 0;
            second = 0;
            third = 0;
            string[] parts = value.Split('+');
            int ordinaryKeyCount = 0;
            foreach (string part in parts)
            {
                byte modifier;
                if (TryEncodeChordModifier(part, out modifier))
                {
                    if ((first & modifier) != 0)
                    {
                        return false;
                    }
                    first |= modifier;
                    continue;
                }

                byte partType;
                byte partFirst;
                byte partSecond;
                byte partThird;
                if (!TryEncode(
                        new F87KeyAssignment(
                            F87KeyAssignmentKind.KeyboardKey,
                            part),
                        out partType,
                        out partFirst,
                        out partSecond,
                        out partThird) ||
                    partType != 0 ||
                    partFirst != 0 ||
                    partSecond != 0 ||
                    partThird == 0)
                {
                    return false;
                }

                if (ordinaryKeyCount == 0)
                {
                    third = partThird;
                }
                else if (ordinaryKeyCount == 1)
                {
                    second = partThird;
                }
                else
                {
                    return false;
                }
                ordinaryKeyCount++;
            }

            return ordinaryKeyCount > 0 || first != 0;
        }

        private static bool TryEncodeChordModifier(
            string name,
            out byte modifier)
        {
            switch (name)
            {
                case "Ctrl":
                case "LCtrl":
                    modifier = 0x01;
                    return true;
                case "Shift":
                case "LShift":
                    modifier = 0x02;
                    return true;
                case "Alt":
                case "LAlt":
                    modifier = 0x04;
                    return true;
                case "LWin":
                    modifier = 0x08;
                    return true;
                case "RCtrl":
                    modifier = 0x10;
                    return true;
                case "RShift":
                    modifier = 0x20;
                    return true;
                case "RAlt":
                    modifier = 0x40;
                    return true;
                case "RWin":
                    modifier = 0x80;
                    return true;
                default:
                    modifier = 0;
                    return false;
            }
        }

        private static bool IsFunctionKey(string label)
        {
            if (String.IsNullOrEmpty(label) || label[0] != 'F')
            {
                return false;
            }

            int number;
            return Int32.TryParse(
                    label.Substring(1),
                    NumberStyles.None,
                    CultureInfo.InvariantCulture,
                    out number) &&
                number >= 1 &&
                number <= 12;
        }

        private static F87ProKeyboardLayoutKey FindKey(int keyNumber)
        {
            F87ProKeyboardLayoutKey key = FindKeyOrNull(keyNumber);
            if (key == null)
            {
                throw new ArgumentOutOfRangeException("keyNumber");
            }
            return key;
        }

        private static F87ProKeyboardLayoutKey FindKeyOrNull(int keyNumber)
        {
            if (keyNumber < 1 ||
                keyNumber > F87ProKeyboardLayout.OfficialKeyCount)
            {
                return null;
            }

            foreach (F87ProKeyboardLayoutKey key in
                F87ProKeyboardLayout.Official.Keys)
            {
                if (key.KeyNumber == keyNumber)
                {
                    return key;
                }
            }
            return null;
        }
    }
}
