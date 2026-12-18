using System;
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

            byte usage;
            return TryEncode(assignment, out usage);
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

        public static byte[] Apply(
            byte[] currentReport,
            F87KeyAssignmentLayer layer,
            int keyNumber,
            F87KeyAssignment assignment)
        {
            if (layer != F87KeyAssignmentLayer.Key)
            {
                throw new NotSupportedException(
                    "Only the wired KEY layer has a captured template; FN1 writes remain disabled.");
            }
            ValidateReport(currentReport, layer);
            if (assignment == null)
            {
                throw new ArgumentNullException("assignment");
            }
            if (!IsWritableTargetKey(keyNumber))
            {
                throw new NotSupportedException(
                    "This physical key is locked or has no validated keybind slot.");
            }

            byte usage;
            if (!TryEncode(assignment, out usage))
            {
                throw new NotSupportedException(
                    "Only a basic keyboard key or an unassigned value can be written.");
            }

            int offset = SlotOffset + GetMatrixSlot(keyNumber) * 4;
            if (offset + 3 >= TrailerOffset)
            {
                throw new InvalidDataException(
                    "The selected key overlaps the keybind report trailer.");
            }

            byte[] next = (byte[])currentReport.Clone();
            next[offset] = 0x00;
            next[offset + 1] = 0x00;
            next[offset + 2] = 0x00;
            next[offset + 3] = usage;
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

        private static bool TryEncode(
            F87KeyAssignment assignment,
            out byte usage)
        {
            usage = 0;
            if (assignment.Kind == F87KeyAssignmentKind.Unassigned)
            {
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
                    usage = (byte)(0x04 + value - 'A');
                    return true;
                }
                if (value >= '1' && value <= '9')
                {
                    usage = (byte)(0x1E + value - '1');
                    return true;
                }
                if (value == '0')
                {
                    usage = 0x27;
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
                    functionNumber <= 12)
                {
                    usage = (byte)(0x39 + functionNumber);
                    return true;
                }
            }

            switch (name)
            {
                case "Ctrl": usage = 0xE0; return true;
                case "Shift": usage = 0xE1; return true;
                case "Alt": usage = 0xE2; return true;
                case "Enter": usage = 0x28; return true;
                case "Escape": usage = 0x29; return true;
                case "Backspace": usage = 0x2A; return true;
                case "Tab": usage = 0x2B; return true;
                case "Space": usage = 0x2C; return true;
                case "CapsLock": usage = 0x39; return true;
                case "Insert": usage = 0x49; return true;
                case "Home": usage = 0x4A; return true;
                case "PageUp": usage = 0x4B; return true;
                case "Delete": usage = 0x4C; return true;
                case "End": usage = 0x4D; return true;
                case "PageDown": usage = 0x4E; return true;
                case "Right": usage = 0x4F; return true;
                case "Left": usage = 0x50; return true;
                case "Down": usage = 0x51; return true;
                case "Up": usage = 0x52; return true;
                case "Minus": usage = 0x2D; return true;
                case "Equal": usage = 0x2E; return true;
                case "LeftBracket": usage = 0x2F; return true;
                case "RightBracket": usage = 0x30; return true;
                case "Backslash": usage = 0x31; return true;
                case "Hash": usage = 0x32; return true;
                case "Semicolon": usage = 0x33; return true;
                case "Quote": usage = 0x34; return true;
                case "Grave": usage = 0x35; return true;
                case "Comma": usage = 0x36; return true;
                case "Period": usage = 0x37; return true;
                case "Slash": usage = 0x38; return true;
                case "PrintScreen": usage = 0x46; return true;
                case "ScrollLock": usage = 0x47; return true;
                case "Pause": usage = 0x48; return true;
                case "NumLock": usage = 0x53; return true;
                case "NumDivide": usage = 0x54; return true;
                case "NumMultiply": usage = 0x55; return true;
                case "NumMinus": usage = 0x56; return true;
                case "NumPlus": usage = 0x57; return true;
                case "NumEnter": usage = 0x58; return true;
                case "Num1": usage = 0x59; return true;
                case "Num2": usage = 0x5A; return true;
                case "Num3": usage = 0x5B; return true;
                case "Num4": usage = 0x5C; return true;
                case "Num5": usage = 0x5D; return true;
                case "Num6": usage = 0x5E; return true;
                case "Num7": usage = 0x5F; return true;
                case "Num8": usage = 0x60; return true;
                case "Num9": usage = 0x61; return true;
                case "Num0": usage = 0x62; return true;
                case "NumDecimal": usage = 0x63; return true;
                case "BackslashIso": usage = 0x64; return true;
                case "Application": usage = 0x65; return true;
                case "NumComma": usage = 0x85; return true;
                case "F13": usage = 0x68; return true;
                case "Ro": usage = 0x87; return true;
                case "Kana": usage = 0x88; return true;
                case "Yen": usage = 0x89; return true;
                case "Convert": usage = 0x8A; return true;
                case "NonConvert": usage = 0x8B; return true;
                case "Hangul": usage = 0x90; return true;
                case "Hanja": usage = 0x91; return true;
                default:
                    return assignment.Kind == F87KeyAssignmentKind.Unassigned;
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
