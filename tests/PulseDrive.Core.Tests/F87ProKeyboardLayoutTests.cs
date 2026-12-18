using System;
using System.Collections.Generic;
using PulseDrive.Core.Devices.Aula;
using PulseDrive.Core.Profiles;
using PulseDrive.Core.Protocols.Aula;

namespace PulseDrive.Core.Tests
{
    internal static class F87ProKeyboardLayoutTests
    {
        public static void Run(Action<bool, string> assert)
        {
            F87ProKeyboardLayout layout = F87ProKeyboardLayout.Official;
            assert(layout.Keys.Count == F87ProKeyboardLayout.OfficialKeyCount,
                "F87 official default layout contains all 87 keys.");
            assert(layout.Fn1MappingCount == F87ProKeyboardLayout.OfficialFn1MappingCount,
                "F87 official FN1 layer contains only its 37 explicit mappings.");

            HashSet<int> ledIndices = new HashSet<int>();
            for (int index = 0; index < layout.Keys.Count; index++)
            {
                F87ProKeyboardLayoutKey key = layout.Keys[index];
                assert(key.KeyNumber == index + 1, "F87 keys are ordered by their official K index.");
                assert(key.Width > 0 && key.Height > 0, "F87 key bounds have positive dimensions.");
                assert(ledIndices.Add(key.LedIndex), "F87 key LED indices are unique.");
                assert(key.LedIndex < F87ProKeyboardLayout.OfficialMatrixLength,
                    "F87 sparse LED index remains within the official matrix length.");
                assert(!String.IsNullOrWhiteSpace(key.Label), "F87 key labels are present.");
                assert(!String.IsNullOrWhiteSpace(key.OfficialCode), "F87 key code bytes are retained.");
                for (int otherIndex = index + 1; otherIndex < layout.Keys.Count; otherIndex++)
                {
                    F87ProKeyboardLayoutKey other = layout.Keys[otherIndex];
                    bool overlaps = Math.Max(key.Left, other.Left) < Math.Min(key.Right, other.Right) &&
                        Math.Max(key.Top, other.Top) < Math.Min(key.Bottom, other.Bottom);
                    assert(!overlaps, "F87 official key rectangles do not overlap.");
                }
            }

            F87ProKeyboardLayoutKey escape = Find(layout, 1);
            assert(escape.Label == "Esc", "F87 K1 label matches the official file.");
            assert(escape.OfficialCode == "0x02, 0x1B, 0x00",
                "F87 default key code bytes are retained without decoding.");
            assert(escape.Fn1RawValue == "0x09, 0x01, 0x07000004",
                "F87 FN1 mapping is retained as its original raw value.");

            F87ProKeyboardLayoutKey unmapped = Find(layout, 18);
            assert(!unmapped.HasFn1Mapping && unmapped.Fn1RawValue == null,
                "F87 keys without a FN1 entry are left explicitly unmapped.");

            F87ProKeyboardLayoutKey space = Find(layout, 81);
            assert(space.Label == "Space" && space.Width == 196,
                "F87 keyboard geometry preserves wider physical keys.");
            assert(Find(layout, 87).Fn1RawValue == "0x09, 0x01, 0x08040100",
                "F87 FN1 values are matched by K index, not source order.");

            F87RgbColor background = new F87RgbColor(12, 34, 56);
            F87RgbColor selectedColor = new F87RgbColor(90, 80, 70);
            IDictionary<int, F87RgbColor> colors =
                F87ProPerKeyColorMap.Create(background);
            assert(colors.Count == 126,
                "F87 key coloring starts from a complete LED matrix.");
            for (int index = 0; index <= 125; index++)
            {
                assert(colors.ContainsKey(index) &&
                    colors[index].Red == 12 &&
                    colors[index].Green == 34 &&
                    colors[index].Blue == 56,
                    "F87 non-key and key LED slots receive an explicit background color.");
            }

            F87ProPerKeyColorMap.AssignKeys(
                colors,
                layout,
                new int[] { 1, 81 },
                selectedColor);
            assert(colors[Find(layout, 1).LedIndex].Red == 90 &&
                colors[Find(layout, 81).LedIndex].Green == 80,
                "F87 selected physical keys map to their official LED indices.");
            assert(colors[Find(layout, 2).LedIndex].Red == 12,
                "F87 unselected physical keys keep their background color.");

            F87RgbColor priorColor = colors[Find(layout, 2).LedIndex];
            bool invalidKeyRejected = false;
            try
            {
                F87ProPerKeyColorMap.AssignKeys(
                    colors,
                    layout,
                    new int[] { 2, 88 },
                    selectedColor);
            }
            catch (ArgumentOutOfRangeException)
            {
                invalidKeyRejected = true;
            }
            assert(invalidKeyRejected &&
                colors[Find(layout, 2).LedIndex] == priorColor,
                "F87 invalid multi-key selections are rejected before changing any colors.");

            bool sparseColorMapRejected = false;
            try
            {
                F87ProPerKeyColorMap.AssignKeys(
                    new Dictionary<int, F87RgbColor>(),
                    layout,
                    new int[] { 1 },
                    selectedColor);
            }
            catch (ArgumentException)
            {
                sparseColorMapRejected = true;
            }
            assert(sparseColorMapRejected,
                "F87 key editing rejects a sparse matrix before any device write.");

            IList<F87ProKeyboardLayoutKey> forwardSelection =
                F87ProKeyboardLayoutSelection.SelectIntersecting(layout, 40, 44, 50, 60);
            assert(forwardSelection.Count == 2 &&
                forwardSelection[0].KeyNumber == 1 &&
                forwardSelection[1].KeyNumber == 14,
                "F87 box selection includes partially intersected keys in K order.");
            F87KeyAssignmentDraft layoutDraft =
                F87KeyAssignmentDraft.CreateOfficialBaseline();
            List<int> selectedKeyNumbers = new List<int>();
            foreach (F87ProKeyboardLayoutKey selectedKey in forwardSelection)
            {
                selectedKeyNumbers.Add(selectedKey.KeyNumber);
            }
            F87KeyAssignment selectedAssignment = new F87KeyAssignment(
                F87KeyAssignmentKind.KeyboardKey,
                "Escape");
            layoutDraft.SetMany(
                F87KeyAssignmentLayer.Key,
                selectedKeyNumbers,
                selectedAssignment);
            assert(
                layoutDraft.Get(F87KeyAssignmentLayer.Key, 1) == selectedAssignment &&
                layoutDraft.Get(F87KeyAssignmentLayer.Key, 14) == selectedAssignment &&
                layoutDraft.Get(F87KeyAssignmentLayer.Key, 2).Kind ==
                    F87KeyAssignmentKind.OfficialRaw,
                "F87 layout box selection can batch-assign exactly its intersected physical keys.");

            IList<F87ProKeyboardLayoutKey> reverseSelection =
                F87ProKeyboardLayoutSelection.SelectIntersecting(layout, 50, 60, 40, 44);
            assert(reverseSelection.Count == 2 &&
                reverseSelection[0].KeyNumber == 1 &&
                reverseSelection[1].KeyNumber == 14,
                "F87 box selection normalizes reverse drag direction.");

            IList<F87ProKeyboardLayoutKey> containedSelection =
                F87ProKeyboardLayoutSelection.SelectIntersecting(layout, 82, 60, 106, 84);
            assert(containedSelection.Count == 1 && containedSelection[0].KeyNumber == 16,
                "F87 box selection includes fully contained keys.");

            IList<F87ProKeyboardLayoutKey> edgeTouch =
                F87ProKeyboardLayoutSelection.SelectIntersecting(layout, 41, 21, 50, 45);
            assert(edgeTouch.Count == 0,
                "F87 box selection excludes keys touched only along their boundary.");

            IList<F87ProKeyboardLayoutKey> zeroArea =
                F87ProKeyboardLayoutSelection.SelectIntersecting(layout, 17, 21, 17, 45);
            assert(zeroArea.Count == 0,
                "F87 box selection treats a zero-area drag as an empty selection.");

            IList<F87ProKeyboardLayoutKey> outsideSelection =
                F87ProKeyboardLayoutSelection.SelectIntersecting(layout, 610, 220, 619, 235);
            assert(outsideSelection.Count == 0,
                "F87 box selection outside the keyboard returns no keys.");

            IList<F87ProKeyboardLayoutKey> exposed = layout.Keys;
            bool rejectedMutation = false;
            try
            {
                exposed[0] = exposed[1];
            }
            catch (NotSupportedException)
            {
                rejectedMutation = true;
            }

            assert(rejectedMutation, "F87 official layout data is immutable to callers.");
        }

        private static F87ProKeyboardLayoutKey Find(F87ProKeyboardLayout layout, int keyNumber)
        {
            foreach (F87ProKeyboardLayoutKey key in layout.Keys)
            {
                if (key.KeyNumber == keyNumber)
                {
                    return key;
                }
            }

            throw new InvalidOperationException("F87 key was not found: " + keyNumber);
        }
    }
}
