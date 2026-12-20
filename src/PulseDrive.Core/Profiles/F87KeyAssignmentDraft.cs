using System;
using System.Collections.Generic;
using PulseDrive.Core.Devices.Aula;

namespace PulseDrive.Core.Profiles
{
    public enum F87KeyAssignmentLayer
    {
        Key,
        Fn1
    }

    public enum F87KeyAssignmentKind
    {
        Unassigned,
        KeyboardKey,
        MouseButton,
        Media,
        Builtin,
        Chord,
        Macro,
        OfficialRaw
    }

    public sealed class F87KeyAssignment
    {
        public const int MaximumValueLength = 128;

        public F87KeyAssignment(F87KeyAssignmentKind kind, string value)
        {
            if (kind < F87KeyAssignmentKind.Unassigned ||
                kind > F87KeyAssignmentKind.OfficialRaw)
            {
                throw new ArgumentOutOfRangeException("kind");
            }

            if (kind == F87KeyAssignmentKind.Unassigned)
            {
                if (value != null && value.Length != 0)
                {
                    throw new ArgumentException(
                        "未指派不能包含值。",
                        "value");
                }
                Value = null;
            }
            else
            {
                ValidateValue(value);
                if (kind == F87KeyAssignmentKind.KeyboardKey &&
                    !F87MacroKeyCatalog.IsSupported(value))
                {
                    throw new ArgumentException(
                        "键盘键必须使用本机支持的键名。",
                        "value");
                }
                if (kind == F87KeyAssignmentKind.Builtin &&
                    !F87BuiltinKeyCatalog.IsSupported(value))
                {
                    throw new ArgumentException(
                        "内置键盘功能必须使用已观察的功能名称。",
                        "value");
                }
                if (kind == F87KeyAssignmentKind.Chord)
                {
                    ValidateChord(value);
                }
                Value = value;
            }

            Kind = kind;
        }

        public F87KeyAssignmentKind Kind { get; private set; }
        public string Value { get; private set; }

        public bool IsUnassigned
        {
            get { return Kind == F87KeyAssignmentKind.Unassigned; }
        }

        public override bool Equals(object obj)
        {
            F87KeyAssignment other = obj as F87KeyAssignment;
            return other != null &&
                Kind == other.Kind &&
                String.Equals(Value, other.Value, StringComparison.Ordinal);
        }

        public override int GetHashCode()
        {
            return ((int)Kind * 397) ^
                (Value == null ? 0 : Value.GetHashCode());
        }

        private static void ValidateValue(string value)
        {
            if (String.IsNullOrWhiteSpace(value) ||
                value.Length > MaximumValueLength ||
                !String.Equals(value, value.Trim(), StringComparison.Ordinal))
            {
                throw new ArgumentException(
                    "键位指派值必须为 1 至 128 个字符且不能带首尾空格。",
                    "value");
            }

            for (int index = 0; index < value.Length; index++)
            {
                if (Char.IsControl(value[index]) ||
                    (Char.IsSurrogate(value[index]) &&
                    (!Char.IsHighSurrogate(value[index]) ||
                        index + 1 >= value.Length ||
                        !Char.IsLowSurrogate(value[index + 1]))))
                {
                    throw new ArgumentException(
                        "键位指派值包含无效字符。",
                        "value");
                }
                if (Char.IsHighSurrogate(value[index]))
                {
                    index++;
                }
            }
        }

        private static void ValidateChord(string value)
        {
            string[] keys = value.Split('+');
            if (keys.Length < 2 || keys.Length > 8)
            {
                throw new ArgumentException(
                    "组合键必须包含 2 至 8 个本机支持的键。",
                    "value");
            }

            HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (string key in keys)
            {
                if (!F87MacroKeyCatalog.IsSupported(key) || !seen.Add(key))
                {
                    throw new ArgumentException(
                        "组合键包含不支持或重复的键。",
                        "value");
                }
            }
        }
    }

    public sealed class F87MacroAssignmentReference
    {
        internal F87MacroAssignmentReference(
            F87KeyAssignmentLayer layer,
            int keyNumber)
        {
            Layer = layer;
            KeyNumber = keyNumber;
        }

        public F87KeyAssignmentLayer Layer { get; private set; }
        public int KeyNumber { get; private set; }
    }

    public static class F87BuiltinKeyCatalog
    {
        private static readonly HashSet<string> SupportedKeys =
            CreateSupportedKeys();

        public static IList<string> All
        {
            get
            {
                List<string> keys = new List<string>(SupportedKeys);
                keys.Sort(StringComparer.Ordinal);
                return keys.AsReadOnly();
            }
        }

        public static bool IsSupported(string value)
        {
            return value != null && SupportedKeys.Contains(value);
        }

        private static HashSet<string> CreateSupportedKeys()
        {
            return new HashSet<string>(StringComparer.Ordinal)
            {
                "Disable",
                "LockWin",
                "LockKeyboard",
                "ResetKeyboard",
                "Bluetooth1",
                "Bluetooth2",
                "Bluetooth3",
                "Wireless24G",
                "BatteryLighting",
                "WindowsMode",
                "AndroidMode",
                "MacMode",
                "IosMode"
            };
        }
    }

    public sealed class F87KeyAssignmentDraft
    {
        public const int KeyCount = F87ProKeyboardLayout.OfficialKeyCount;
        public const int MaximumNameLength = 64;

        private readonly List<F87KeyAssignment> _keyAssignments;
        private readonly List<F87KeyAssignment> _fn1Assignments;

        public F87KeyAssignmentDraft(
            string name,
            IList<F87KeyAssignment> keyAssignments,
            IList<F87KeyAssignment> fn1Assignments)
        {
            ValidateName(name);
            _keyAssignments = CopyAssignments(keyAssignments, "keyAssignments");
            _fn1Assignments = CopyAssignments(fn1Assignments, "fn1Assignments");
            Name = name;
        }

        public string Name { get; private set; }

        public IList<F87KeyAssignment> KeyAssignments
        {
            get { return _keyAssignments.AsReadOnly(); }
        }

        public IList<F87KeyAssignment> Fn1Assignments
        {
            get { return _fn1Assignments.AsReadOnly(); }
        }

        public F87KeyAssignment Get(
            F87KeyAssignmentLayer layer,
            int keyNumber)
        {
            return SelectLayer(layer)[ValidateKeyNumber(keyNumber) - 1];
        }

        public F87KeyAssignment GetCommonAssignment(
            F87KeyAssignmentLayer layer,
            IEnumerable<int> keyNumbers)
        {
            IList<F87KeyAssignment> assignments = SelectLayer(layer);
            List<int> indices = ValidateKeyNumbers(keyNumbers);
            F87KeyAssignment common = assignments[indices[0]];
            for (int index = 1; index < indices.Count; index++)
            {
                if (!AreEquivalentAssignments(
                    common,
                    assignments[indices[index]]))
                {
                    return null;
                }
            }

            return common;
        }

        private static bool AreEquivalentAssignments(
            F87KeyAssignment left,
            F87KeyAssignment right)
        {
            return left.Equals(right) ||
                (left.Kind == F87KeyAssignmentKind.Macro &&
                right.Kind == F87KeyAssignmentKind.Macro &&
                String.Equals(
                    left.Value,
                    right.Value,
                    StringComparison.OrdinalIgnoreCase));
        }

        public void Set(
            F87KeyAssignmentLayer layer,
            int keyNumber,
            F87KeyAssignment assignment)
        {
            if (assignment == null)
            {
                throw new ArgumentNullException("assignment");
            }
            SelectLayer(layer)[ValidateKeyNumber(keyNumber) - 1] = assignment;
        }

        public void SetMany(
            F87KeyAssignmentLayer layer,
            IEnumerable<int> keyNumbers,
            F87KeyAssignment assignment)
        {
            if (keyNumbers == null)
            {
                throw new ArgumentNullException("keyNumbers");
            }
            if (assignment == null)
            {
                throw new ArgumentNullException("assignment");
            }

            IList<F87KeyAssignment> assignments = SelectLayer(layer);
            List<int> indices = ValidateKeyNumbers(keyNumbers);
            foreach (int index in indices)
            {
                assignments[index] = assignment;
            }
        }

        public int RestoreOfficialAssignments(
            F87KeyAssignmentLayer layer,
            IEnumerable<int> keyNumbers)
        {
            IList<F87KeyAssignment> assignments = SelectLayer(layer);
            List<int> indices = ValidateKeyNumbers(keyNumbers);
            IList<F87KeyAssignment> official =
                CreateOfficialBaseline().SelectLayer(layer);
            int changedCount = 0;
            foreach (int index in indices)
            {
                if (!assignments[index].Equals(official[index]))
                {
                    changedCount++;
                    assignments[index] = official[index];
                }
            }

            return changedCount;
        }

        public F87KeyAssignmentDraft Rename(string name)
        {
            return new F87KeyAssignmentDraft(name, _keyAssignments, _fn1Assignments);
        }

        public F87KeyAssignmentDraft Copy(string name)
        {
            return Rename(name);
        }

        public int CountUnresolvedMacroReferences(
            IList<F87MacroLibraryEntry> macroEntries)
        {
            if (macroEntries == null)
            {
                throw new ArgumentNullException("macroEntries");
            }

            Dictionary<string, int> nameCounts =
                new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (F87MacroLibraryEntry entry in macroEntries)
            {
                if (entry == null || !entry.IsValid)
                {
                    continue;
                }

                int count;
                nameCounts.TryGetValue(entry.Macro.Name, out count);
                nameCounts[entry.Macro.Name] = count + 1;
            }

            int unresolved = 0;
            for (int index = 0; index < KeyCount; index++)
            {
                unresolved += IsUnresolvedMacroReference(
                    _keyAssignments[index],
                    nameCounts) ? 1 : 0;
                unresolved += IsUnresolvedMacroReference(
                    _fn1Assignments[index],
                    nameCounts) ? 1 : 0;
            }
            return unresolved;
        }

        public IList<F87MacroAssignmentReference> FindMacroReferences(
            string macroName)
        {
            if (String.IsNullOrWhiteSpace(macroName))
            {
                throw new ArgumentException("宏名称不能为空。", "macroName");
            }

            List<F87MacroAssignmentReference> references =
                new List<F87MacroAssignmentReference>();
            FindMacroReferences(
                _keyAssignments,
                F87KeyAssignmentLayer.Key,
                macroName,
                references);
            FindMacroReferences(
                _fn1Assignments,
                F87KeyAssignmentLayer.Fn1,
                macroName,
                references);
            return references.AsReadOnly();
        }

        public static F87KeyAssignmentDraft CreateOfficialBaseline()
        {
            List<F87KeyAssignment> key = new List<F87KeyAssignment>(KeyCount);
            List<F87KeyAssignment> fn1 = new List<F87KeyAssignment>(KeyCount);
            foreach (F87ProKeyboardLayoutKey layoutKey in
                F87ProKeyboardLayout.Official.Keys)
            {
                key.Add(new F87KeyAssignment(
                    F87KeyAssignmentKind.OfficialRaw,
                    layoutKey.OfficialCode));
                fn1.Add(layoutKey.HasFn1Mapping
                    ? new F87KeyAssignment(
                        F87KeyAssignmentKind.OfficialRaw,
                        layoutKey.Fn1RawValue)
                    : new F87KeyAssignment(
                        F87KeyAssignmentKind.Unassigned,
                        null));
            }

            return new F87KeyAssignmentDraft(
                "F87 Pro 官方原始基线",
                key,
                fn1);
        }

        private static List<F87KeyAssignment> CopyAssignments(
            IList<F87KeyAssignment> assignments,
            string parameterName)
        {
            if (assignments == null)
            {
                throw new ArgumentNullException(parameterName);
            }
            if (assignments.Count != KeyCount)
            {
                throw new ArgumentException(
                    "每一层必须恰好包含 87 个键位。",
                    parameterName);
            }

            List<F87KeyAssignment> copy =
                new List<F87KeyAssignment>(assignments.Count);
            foreach (F87KeyAssignment assignment in assignments)
            {
                if (assignment == null)
                {
                    throw new ArgumentException(
                        "键位指派不能为 null。",
                        parameterName);
                }
                copy.Add(assignment);
            }

            return copy;
        }

        private static void FindMacroReferences(
            IList<F87KeyAssignment> assignments,
            F87KeyAssignmentLayer layer,
            string macroName,
            IList<F87MacroAssignmentReference> references)
        {
            for (int index = 0; index < assignments.Count; index++)
            {
                F87KeyAssignment assignment = assignments[index];
                if (assignment.Kind == F87KeyAssignmentKind.Macro &&
                    String.Equals(
                        assignment.Value,
                        macroName,
                        StringComparison.OrdinalIgnoreCase))
                {
                    references.Add(new F87MacroAssignmentReference(
                        layer,
                        index + 1));
                }
            }
        }

        private static bool IsUnresolvedMacroReference(
            F87KeyAssignment assignment,
            IDictionary<string, int> nameCounts)
        {
            if (assignment.Kind != F87KeyAssignmentKind.Macro)
            {
                return false;
            }

            int count;
            return !nameCounts.TryGetValue(assignment.Value, out count) ||
                count != 1;
        }

        private IList<F87KeyAssignment> SelectLayer(F87KeyAssignmentLayer layer)
        {
            if (layer == F87KeyAssignmentLayer.Key)
            {
                return _keyAssignments;
            }
            if (layer == F87KeyAssignmentLayer.Fn1)
            {
                return _fn1Assignments;
            }
            throw new ArgumentOutOfRangeException("layer");
        }

        private static int ValidateKeyNumber(int keyNumber)
        {
            if (keyNumber < 1 || keyNumber > KeyCount)
            {
                throw new ArgumentOutOfRangeException("keyNumber");
            }
            return keyNumber;
        }

        private static List<int> ValidateKeyNumbers(
            IEnumerable<int> keyNumbers)
        {
            if (keyNumbers == null)
            {
                throw new ArgumentNullException("keyNumbers");
            }

            List<int> indices = new List<int>();
            HashSet<int> seen = new HashSet<int>();
            foreach (int keyNumber in keyNumbers)
            {
                int index = ValidateKeyNumber(keyNumber) - 1;
                if (!seen.Add(index))
                {
                    throw new ArgumentException(
                        "批量键位列表不能包含重复键。",
                        "keyNumbers");
                }
                indices.Add(index);
            }
            if (indices.Count == 0)
            {
                throw new ArgumentException(
                    "至少需要选择一个键位。",
                    "keyNumbers");
            }

            return indices;
        }

        private static void ValidateName(string name)
        {
            if (String.IsNullOrWhiteSpace(name) ||
                name.Length > MaximumNameLength ||
                !String.Equals(name, name.Trim(), StringComparison.Ordinal))
            {
                throw new ArgumentException(
                    "键位草稿名称必须为 1 至 64 个字符且不能带首尾空格。",
                    "name");
            }

            for (int index = 0; index < name.Length; index++)
            {
                if (Char.IsControl(name[index]) ||
                    (Char.IsSurrogate(name[index]) &&
                    (!Char.IsHighSurrogate(name[index]) ||
                        index + 1 >= name.Length ||
                        !Char.IsLowSurrogate(name[index + 1]))))
                {
                    throw new ArgumentException(
                        "键位草稿名称包含无效字符。",
                        "name");
                }
                if (Char.IsHighSurrogate(name[index]))
                {
                    index++;
                }
            }
        }
    }
}
