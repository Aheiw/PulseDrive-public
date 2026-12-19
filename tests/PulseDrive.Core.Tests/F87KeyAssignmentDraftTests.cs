using System;
using System.Collections.Generic;
using System.IO;
using PulseDrive.Core.Devices.Aula;
using PulseDrive.Core.Profiles;

namespace PulseDrive.Core.Tests
{
    internal static class F87KeyAssignmentDraftTests
    {
        public static void Run(Action<bool, string> assert)
        {
            CheckOfficialImport(assert);
            F87KeyAssignmentDraft baseline =
                F87KeyAssignmentDraft.CreateOfficialBaseline();
            assert(
                baseline.KeyAssignments.Count == 87 &&
                baseline.Fn1Assignments.Count == 87,
                "F87 assignment baseline contains two complete 87-key layers.");
            assert(
                baseline.Get(F87KeyAssignmentLayer.Key, 1).Kind ==
                    F87KeyAssignmentKind.OfficialRaw &&
                baseline.Get(F87KeyAssignmentLayer.Key, 1).Value ==
                    "0x02, 0x1B, 0x00",
                "F87 KEY baseline preserves the official raw code.");
            assert(
                baseline.Get(F87KeyAssignmentLayer.Fn1, 18).IsUnassigned &&
                baseline.Get(F87KeyAssignmentLayer.Fn1, 1).Value ==
                    "0x09, 0x01, 0x07000004",
                "F87 FN1 baseline preserves mapped and missing entries explicitly.");

            bool immutable = false;
            try
            {
                baseline.KeyAssignments[0] =
                    new F87KeyAssignment(
                        F87KeyAssignmentKind.Unassigned,
                        null);
            }
            catch (NotSupportedException)
            {
                immutable = true;
            }
            assert(
                immutable,
                "F87 assignment layers are immutable to callers; edits use Set.");

            baseline.Set(
                F87KeyAssignmentLayer.Key,
                1,
                new F87KeyAssignment(
                    F87KeyAssignmentKind.KeyboardKey,
                    "Escape"));
            baseline.Set(
                F87KeyAssignmentLayer.Fn1,
                2,
                new F87KeyAssignment(
                    F87KeyAssignmentKind.Chord,
                    "Ctrl+Alt+Delete"));
            baseline.Set(
                F87KeyAssignmentLayer.Key,
                3,
                new F87KeyAssignment(
                    F87KeyAssignmentKind.Macro,
                    "Office"));
            baseline.Set(
                F87KeyAssignmentLayer.Key,
                4,
                new F87KeyAssignment(
                    F87KeyAssignmentKind.Builtin,
                    "LockWin"));
            assert(
                baseline.Get(F87KeyAssignmentLayer.Key, 1).Value == "Escape" &&
                baseline.Get(F87KeyAssignmentLayer.Fn1, 2).Kind ==
                    F87KeyAssignmentKind.Chord &&
                baseline.Get(F87KeyAssignmentLayer.Key, 3).Value == "Office",
                "F87 assignment edits update only the selected layer and key.");

            F87KeyAssignmentDraft batchDraft =
                F87KeyAssignmentDraft.CreateOfficialBaseline();
            F87KeyAssignment repeatedAssignment = new F87KeyAssignment(
                F87KeyAssignmentKind.KeyboardKey,
                "Escape");
            batchDraft.SetMany(
                F87KeyAssignmentLayer.Key,
                new int[] { 5, 3 },
                repeatedAssignment);
            assert(
                batchDraft.Get(F87KeyAssignmentLayer.Key, 3) == repeatedAssignment &&
                batchDraft.Get(F87KeyAssignmentLayer.Key, 5) == repeatedAssignment &&
                batchDraft.Get(F87KeyAssignmentLayer.Key, 4).Kind ==
                    F87KeyAssignmentKind.OfficialRaw,
                "F87 multi-key assignment changes only the selected KEY entries.");
            assert(
                batchDraft.GetCommonAssignment(
                    F87KeyAssignmentLayer.Key,
                    new int[] { 3, 5 }) == repeatedAssignment &&
                batchDraft.GetCommonAssignment(
                    F87KeyAssignmentLayer.Key,
                    new int[] { 3, 4 }) == null,
                "F87 multi-key query distinguishes common and mixed assignments.");
            assert(
                batchDraft.GetCommonAssignment(
                    F87KeyAssignmentLayer.Key,
                    new int[] { 3 }) == repeatedAssignment,
                "F87 single-key common-assignment query returns that key's assignment.");
            bool emptyCommonSelectionRejected = false;
            try
            {
                batchDraft.GetCommonAssignment(
                    F87KeyAssignmentLayer.Key,
                    new int[0]);
            }
            catch (ArgumentException)
            {
                emptyCommonSelectionRejected = true;
            }
            assert(
                emptyCommonSelectionRejected,
                "F87 common-assignment query rejects an empty selection.");
            batchDraft.SetMany(
                F87KeyAssignmentLayer.Fn1,
                new int[] { 3, 5 },
                new F87KeyAssignment(
                    F87KeyAssignmentKind.Unassigned,
                    null));
            assert(
                batchDraft.Get(F87KeyAssignmentLayer.Fn1, 3).IsUnassigned &&
                batchDraft.Get(F87KeyAssignmentLayer.Fn1, 5).IsUnassigned &&
                batchDraft.Get(F87KeyAssignmentLayer.Key, 3) == repeatedAssignment,
                "F87 multi-key assignment targets only the selected layer.");

            F87KeyAssignmentDraft restoreDraft =
                F87KeyAssignmentDraft.CreateOfficialBaseline();
            F87KeyAssignment restoredKeyOriginal =
                restoreDraft.Get(F87KeyAssignmentLayer.Key, 3);
            F87KeyAssignment restoredFn1Original =
                restoreDraft.Get(F87KeyAssignmentLayer.Fn1, 3);
            F87KeyAssignment untouchedKeyOriginal =
                restoreDraft.Get(F87KeyAssignmentLayer.Key, 4);
            restoreDraft.SetMany(
                F87KeyAssignmentLayer.Key,
                new int[] { 3, 4 },
                repeatedAssignment);
            restoreDraft.Set(
                F87KeyAssignmentLayer.Fn1,
                3,
                repeatedAssignment);
            int restoredCount = restoreDraft.RestoreOfficialAssignments(
                F87KeyAssignmentLayer.Key,
                new int[] { 3, 4 });
            assert(
                restoredCount == 2 &&
                restoreDraft.Get(F87KeyAssignmentLayer.Key, 3).Equals(
                    restoredKeyOriginal) &&
                restoreDraft.Get(F87KeyAssignmentLayer.Key, 4).Equals(
                    untouchedKeyOriginal) &&
                restoreDraft.Get(F87KeyAssignmentLayer.Fn1, 3).Equals(
                    repeatedAssignment) &&
                !restoreDraft.Get(F87KeyAssignmentLayer.Fn1, 3).Equals(
                    restoredFn1Original),
                "F87 selected-key restore changes only the requested layer and keys.");
            assert(
                restoreDraft.RestoreOfficialAssignments(
                    F87KeyAssignmentLayer.Key,
                    new int[] { 3, 4 }) == 0,
                "F87 selected-key restore reports when the selection is already at baseline.");
            F87KeyAssignment changedBeforeInvalidRestore =
                new F87KeyAssignment(
                    F87KeyAssignmentKind.KeyboardKey,
                    "Escape");
            restoreDraft.Set(
                F87KeyAssignmentLayer.Key,
                3,
                changedBeforeInvalidRestore);
            bool invalidRestoreRejected = false;
            try
            {
                restoreDraft.RestoreOfficialAssignments(
                    F87KeyAssignmentLayer.Key,
                    new int[] { 3, 88 });
            }
            catch (ArgumentOutOfRangeException)
            {
                invalidRestoreRejected = true;
            }
            assert(
                invalidRestoreRejected &&
                restoreDraft.Get(F87KeyAssignmentLayer.Key, 3).Equals(
                    changedBeforeInvalidRestore),
                "F87 invalid selected-key restore is rejected before changing any key.");

            F87KeyAssignment unchangedAssignment =
                batchDraft.Get(F87KeyAssignmentLayer.Key, 8);
            bool invalidBatchRejected = false;
            try
            {
                batchDraft.SetMany(
                    F87KeyAssignmentLayer.Key,
                    new int[] { 8, 88 },
                    repeatedAssignment);
            }
            catch (ArgumentOutOfRangeException)
            {
                invalidBatchRejected = true;
            }
            assert(
                invalidBatchRejected &&
                batchDraft.Get(F87KeyAssignmentLayer.Key, 8) == unchangedAssignment,
                "F87 invalid multi-key selection is rejected before any assignment changes.");

            bool duplicateBatchRejected = false;
            try
            {
                batchDraft.SetMany(
                    F87KeyAssignmentLayer.Key,
                    new int[] { 8, 8 },
                    repeatedAssignment);
            }
            catch (ArgumentException)
            {
                duplicateBatchRejected = true;
            }
            assert(
                duplicateBatchRejected,
                "F87 multi-key assignment rejects duplicate key numbers.");

            F87KeyAssignment unchangedAfterEmptyBatch =
                batchDraft.Get(F87KeyAssignmentLayer.Key, 3);
            bool emptyBatchRejected = false;
            try
            {
                batchDraft.SetMany(
                    F87KeyAssignmentLayer.Key,
                    new int[0],
                    repeatedAssignment);
            }
            catch (ArgumentException)
            {
                emptyBatchRejected = true;
            }
            assert(
                emptyBatchRejected &&
                batchDraft.Get(F87KeyAssignmentLayer.Key, 3) ==
                    unchangedAfterEmptyBatch,
                "F87 multi-key assignment rejects an empty selection without changing the draft.");

            string batchJson = F87KeyAssignmentDraftCodec.Serialize(batchDraft);
            F87KeyAssignmentDraft batchRoundTrip =
                F87KeyAssignmentDraftCodec.Deserialize(batchJson);
            assert(
                batchRoundTrip.Get(F87KeyAssignmentLayer.Key, 3).Equals(
                    repeatedAssignment) &&
                batchRoundTrip.Get(F87KeyAssignmentLayer.Key, 5).Equals(
                    repeatedAssignment) &&
                batchRoundTrip.Get(F87KeyAssignmentLayer.Fn1, 3).IsUnassigned &&
                batchRoundTrip.Get(F87KeyAssignmentLayer.Fn1, 5).IsUnassigned &&
                batchRoundTrip.Get(F87KeyAssignmentLayer.Key, 4).Kind ==
                    F87KeyAssignmentKind.OfficialRaw,
                "F87 multi-key KEY and FN1 draft changes survive JSON export and reload.");
            F87KeyAssignmentDraft mixedRenameSource =
                F87KeyAssignmentDraft.CreateOfficialBaseline();
            F87KeyAssignment firstMixedAssignment =
                mixedRenameSource.Get(F87KeyAssignmentLayer.Key, 1);
            F87KeyAssignment secondMixedAssignment =
                mixedRenameSource.Get(F87KeyAssignmentLayer.Key, 2);
            F87KeyAssignmentDraft renamedMixedDraft =
                mixedRenameSource.Rename("Mixed selection");
            assert(
                renamedMixedDraft.GetCommonAssignment(
                    F87KeyAssignmentLayer.Key,
                    new int[] { 1, 2 }) == null &&
                renamedMixedDraft.Get(F87KeyAssignmentLayer.Key, 1) ==
                    firstMixedAssignment &&
                renamedMixedDraft.Get(F87KeyAssignmentLayer.Key, 2) ==
                    secondMixedAssignment,
                "F87 renaming a draft preserves mixed per-key assignments.");

            string json = F87KeyAssignmentDraftCodec.Serialize(baseline);
            F87KeyAssignmentDraft roundTrip =
                F87KeyAssignmentDraftCodec.Deserialize(json);
            assert(
                roundTrip.Name == baseline.Name &&
                roundTrip.Get(F87KeyAssignmentLayer.Key, 1).Value == "Escape" &&
                roundTrip.Get(F87KeyAssignmentLayer.Fn1, 2).Value ==
                    "Ctrl+Alt+Delete" &&
                roundTrip.Get(F87KeyAssignmentLayer.Key, 3).Kind ==
                    F87KeyAssignmentKind.Macro &&
                roundTrip.Get(F87KeyAssignmentLayer.Key, 3).Value == "Office" &&
                roundTrip.Get(F87KeyAssignmentLayer.Key, 4).Kind ==
                    F87KeyAssignmentKind.Builtin &&
                roundTrip.Get(F87KeyAssignmentLayer.Key, 4).Value == "LockWin",
                "F87 assignment drafts round-trip macro and built-in references through the private JSON format.");
            F87KeyAssignmentDraft referenceDraft =
                F87KeyAssignmentDraft.CreateOfficialBaseline();
            referenceDraft.Set(
                F87KeyAssignmentLayer.Key,
                3,
                new F87KeyAssignment(
                    F87KeyAssignmentKind.Macro,
                    "Office"));
            IList<F87MacroAssignmentReference> officeReferences =
                referenceDraft.FindMacroReferences("oFfIcE");
            assert(
                officeReferences.Count == 1 &&
                officeReferences[0].Layer == F87KeyAssignmentLayer.Key &&
                officeReferences[0].KeyNumber == 3,
                "F87 macro reference lookup finds a matching KEY assignment case-insensitively.");
            referenceDraft.Set(
                F87KeyAssignmentLayer.Fn1,
                7,
                new F87KeyAssignment(
                    F87KeyAssignmentKind.Macro,
                    "Office"));
            officeReferences = referenceDraft.FindMacroReferences("Office");
            assert(
                officeReferences.Count == 2 &&
                officeReferences[0].Layer == F87KeyAssignmentLayer.Key &&
                officeReferences[0].KeyNumber == 3 &&
                officeReferences[1].Layer == F87KeyAssignmentLayer.Fn1 &&
                officeReferences[1].KeyNumber == 7,
                "F87 macro reference lookup lists KEY and FN1 locations in stable order.");

            string macroRoot = Path.Combine(
                Path.GetTempPath(),
                "PulseDrive-f87-assignment-macro-test-" +
                Guid.NewGuid().ToString("N"));
            string macroDirectory = Path.Combine(macroRoot, "library");
            try
            {
                F87MacroLibrary macroLibrary =
                    new F87MacroLibrary(macroDirectory);
                F87MacroLibraryEntry officeMacro = macroLibrary.Create(
                    new F87Macro(
                        "Office",
                        250,
                        F87MacroLoopMode.Once,
                        1,
                        new List<F87MacroEvent>()));
                assert(
                    baseline.CountUnresolvedMacroReferences(macroLibrary.List()) == 0,
                    "F87 drafts accept a unique valid macro reference.");

                baseline.Set(
                    F87KeyAssignmentLayer.Fn1,
                    4,
                    new F87KeyAssignment(
                        F87KeyAssignmentKind.Macro,
                        "Missing"));
                assert(
                    baseline.CountUnresolvedMacroReferences(macroLibrary.List()) == 1,
                    "F87 draft validation counts missing references across KEY and FN1.");

                string duplicatePath =
                    Path.Combine(macroDirectory, "duplicate.pdm");
                F87MacroCodec.WriteFile(
                    duplicatePath,
                    new F87Macro(
                        "OFFICE",
                        250,
                        F87MacroLoopMode.Once,
                        1,
                        new List<F87MacroEvent>()));
                assert(
                    baseline.CountUnresolvedMacroReferences(macroLibrary.List()) == 2,
                    "F87 draft validation rejects ambiguous names case-insensitively.");

                File.WriteAllText(
                    Path.Combine(macroDirectory, "broken.pdm"),
                    "not a macro");
                File.Delete(officeMacro.Path);
                File.Delete(duplicatePath);
                assert(
                    baseline.CountUnresolvedMacroReferences(macroLibrary.List()) == 2,
                    "Corrupt macro files do not satisfy draft references.");
            }
            finally
            {
                if (Directory.Exists(macroRoot))
                {
                    Directory.Delete(macroRoot, true);
                }
            }

            bool invalidKeyboardRejected = false;
            try
            {
                new F87KeyAssignment(
                    F87KeyAssignmentKind.KeyboardKey,
                    "NotAKey");
            }
            catch (ArgumentException)
            {
                invalidKeyboardRejected = true;
            }
            assert(
                invalidKeyboardRejected,
                "F87 keyboard assignments reject unknown local key names.");

            bool invalidChordRejected = false;
            try
            {
                new F87KeyAssignment(
                    F87KeyAssignmentKind.Chord,
                    "Ctrl+Ctrl");
            }
            catch (ArgumentException)
            {
                invalidChordRejected = true;
            }
            assert(
                invalidChordRejected,
                "F87 chord assignments reject duplicate keys.");

            bool invalidBuiltinRejected = false;
            try
            {
                new F87KeyAssignment(
                    F87KeyAssignmentKind.Builtin,
                    "FnG");
            }
            catch (ArgumentException)
            {
                invalidBuiltinRejected = true;
            }
            assert(
                invalidBuiltinRejected,
                "F87 built-in assignments reject the unverified Fn+G candidate.");

            string root = Path.Combine(
                Path.GetTempPath(),
                "PulseDrive-f87-assignment-test-" +
                Guid.NewGuid().ToString("N"));
            string path = Path.Combine(root, "draft.pdassign");
            try
            {
                F87KeyAssignmentDraftCodec.WriteFile(path, baseline);
                F87KeyAssignmentDraft fromFile =
                    F87KeyAssignmentDraftCodec.ReadFile(path);
                assert(
                    fromFile.Get(F87KeyAssignmentLayer.Key, 1).Value ==
                        "Escape",
                    "F87 assignment drafts use an atomic UTF-8 file format.");

                string invalidKind = json.Replace(
                    "\"kind\":\"KeyboardKey\"",
                    "\"kind\":\"FutureKind\"");
                bool malformedRejected = false;
                try
                {
                    F87KeyAssignmentDraftCodec.Deserialize(invalidKind);
                }
                catch (FormatException)
                {
                    malformedRejected = true;
                }
                assert(
                    !String.IsNullOrEmpty(json) &&
                    malformedRejected,
                    "F87 assignment codec rejects unknown assignment kinds.");

            string numericKind = json.Replace(
                "\"kind\":\"KeyboardKey\"",
                "\"kind\":\"1\"");
            bool numericRejected = false;
            try
            {
                F87KeyAssignmentDraftCodec.Deserialize(numericKind);
            }
            catch (FormatException)
            {
                numericRejected = true;
            }
            assert(
                numericRejected,
                "F87 assignment codec rejects numeric enum aliases.");
            }
            finally
            {
                if (Directory.Exists(root))
                {
                    Directory.Delete(root, true);
                }
            }

            bool invalidLayerRejected = false;
            try
            {
                baseline.Get((F87KeyAssignmentLayer)99, 1);
            }
            catch (ArgumentOutOfRangeException)
            {
                invalidLayerRejected = true;
            }
            assert(
                invalidLayerRejected,
                "F87 assignment access rejects unknown layers.");
        }

        private static void CheckOfficialImport(Action<bool, string> assert)
        {
            byte[] file = new byte[0x3400];
            foreach (F87ProKeyboardLayoutKey key in F87ProKeyboardLayout.Official.Keys)
            {
                int offset = 0x3C + 16 * (key.KeyNumber - 1);
                file[offset + 12] = file[offset + 13] = (byte)key.LedIndex;
                file[offset + 3] = 2;
                file[offset + 5] = Convert.ToByte(key.OfficialCode.Split(',')[1].Trim(), 16);
            }
            file[0x41] = 0x42;
            file[0x93C] = 1;
            file[0x93F] = 9;
            file[0x944] = 4;
            file[0x947] = 7;
            file[0x94F] = 2;
            file[0x951] = 0x67;
            file[0x95F] = 4;
            file[0x95C] = 0x2B;
            F87KeyAssignmentDraft draft = F87OfficialProfileReader.Decode(file);
            assert(draft.KeyAssignments[0].Value == "B", "OEM KEY remap uses the target virtual key.");
            assert(draft.KeyAssignments[1].Value == "0x02, 0x70, 0x00", "Unchanged OEM KEY preserves its baseline.");
            assert(draft.Fn1Assignments[0].Value == "0x09, 0x01, 0x07000004", "FN1 action is little endian.");
            assert(draft.Fn1Assignments[1].Value == "Num7", "FN1 numeric keypad remap is decoded.");
            F87KeyAssignment emptyFn1 = F87KeyAssignmentDraftCodec.Deserialize(
                F87KeyAssignmentDraftCodec.Serialize(draft)).Fn1Assignments[3];
            assert(emptyFn1.Kind == F87KeyAssignmentKind.OfficialRaw &&
                emptyFn1.Value == "DCT:00000000000000000000000000000000",
                "An empty FN1 record preserves all bytes without assigning firmware semantics.");
            F87KeyAssignment unknown = F87KeyAssignmentDraftCodec.Deserialize(
                F87KeyAssignmentDraftCodec.Serialize(draft)).Fn1Assignments[2];
            assert(unknown.Kind == F87KeyAssignmentKind.OfficialRaw &&
                unknown.Value == "DCT:2B000004000000000000000000000000",
                "Unknown OEM actions survive export without becoming executable.");
            CheckOfficialMediaImport(file, assert);
            CheckOfficialConversionFixtures(assert);
            file[0x48] = 1;
            foreach (byte[] invalid in new[] { file, new byte[0x33FF], new byte[0x3401] })
            {
                bool rejected = false;
                try { F87OfficialProfileReader.Decode(invalid); }
                catch (FormatException) { rejected = true; }
                assert(rejected, "Reject a foreign or incorrectly sized OEM profile.");
            }
        }

        private static void CheckOfficialConversionFixtures(Action<bool, string> assert)
        {
            // Fixed outputs from OemDrv 91710C95..., not encoder/decoder round trips.
            string[] records =
            {
                "01000009000000000400000700000000",
                "00000009000000000400000700000000",
                "11000001000000000000000000000000",
                "12000001000000000000000000000000",
                "13000001000000000000000000000000",
                "00000002704142000000000000000000",
                "00000002010000110000000000000000",
                "0000000200FA00000000000000000000",
                "00000002008800000000000000000000",
                "00000002004000000000000000000000"
            };
            string[] expected =
            {
                "07-00-00-04", "04-00-00-07",
                "01-01-01-00", "01-03-01-00", "01-02-01-00",
                "00-70-05-04", "00-01-00-00", "0D-00-00-00",
                "02-00-01-83", "00-00-00-2C"
            };
            for (int i = 0; i < records.Length; i++)
            {
                byte[] record = ParseHexRecord(records[i]);
                byte[] wire;
                string evidence;
                assert(F87OfficialRecordCodec.TryConvert(record, out wire, out evidence) &&
                    BitConverter.ToString(wire) == expected[i] && evidence.Length != 0,
                    "official literal record-to-matrix conversion " + i);
            }
            byte[] ignored;
            string missing;
            assert(!F87OfficialRecordCodec.TryConvert(new byte[16], out ignored, out missing),
                "tag-zero records are skipped without assigning firmware semantics");
            assert(!F87OfficialRecordCodec.TryConvert(
                ParseHexRecord("0000000200FE00000000000000000000"), out ignored, out missing),
                "an unknown VK is preserved rather than silently becoming zero");
            byte[] baseline = new byte[512];
            baseline[510] = 0x5A;
            baseline[511] = 0xA5;
            baseline[200] = 0x91;
            int count;
            byte[] restored = F87ProWiredKeyAssignmentCodec.CreateDraftMatrix(
                F87KeyAssignmentDraft.CreateOfficialBaseline(),
                F87KeyAssignmentLayer.Key, baseline, new int[] { 50 }, out count);
            assert(count == 1 && restored[39] == 0x04 && restored[200] == 0x91,
                "explicit factory restoration changes only selected K50 slot 9 to A");
            F87ProKeyboardLayoutKey reset = F87ProKeyboardLayout.Official.Keys[0];
            byte[] factoryFn;
            assert(F87OfficialRecordCodec.TryConvertFactory(
                reset, F87KeyAssignmentLayer.Fn1, out factoryFn) &&
                BitConverter.ToString(factoryFn) == "07-00-00-04",
                "factory FN1 major9 conversion matches the official byte swap");
        }

        private static byte[] ParseHexRecord(string hex)
        {
            byte[] record = new byte[16];
            for (int i = 0; i < 16; i++) record[i] = Convert.ToByte(hex.Substring(i * 2, 2), 16);
            return record;
        }

        private static void CheckOfficialMediaImport(
            byte[] baseline, Action<bool, string> assert)
        {
            // Independent literals from OemDrv 91710C95... 0x48CDF4
            // and its branch immediates, not generated by our media encoder.
            byte[] actions =
            {
                0x21, 0x22, 0x23, 0x24, 0x25, 0x26, 0x27, 0x28, 0x29, 0x2A,
                0x30, 0x31, 0x32, 0x33, 0x34, 0x35, 0x36, 0x37, 0x38, 0x39
            };
            string[] names =
            {
                "Player", "PlayPause", "Stop", "Previous", "Next",
                "VolumeUp", "VolumeDown", "Mute", "BrightnessUp", "BrightnessDown",
                "Mail", "Calculator", "MyComputer", "Search", "BrowserHome",
                "BrowserBack", "BrowserForward", "BrowserStop", "BrowserRefresh", "Favorites"
            };
            uint[] wire =
            {
                0x83010002, 0xCD000002, 0xB7000002, 0xB6000002, 0xB5000002,
                0xE9000002, 0xEA000002, 0xE2000002, 0x6F000002, 0x70000002,
                0x8A010002, 0x92010002, 0x94010002, 0x21020002, 0x23020002,
                0x24020002, 0x25020002, 0x26020002, 0x27020002, 0x2A020002
            };
            const int keyNumber = 50;
            int keyOffset = 0x3C + (keyNumber - 1) * 16;
            foreach (byte major in new byte[] { 3, 4 })
            foreach (F87KeyAssignmentLayer layer in new[]
                { F87KeyAssignmentLayer.Key, F87KeyAssignmentLayer.Fn1 })
            for (int index = 0; index < actions.Length; index++)
            {
                byte[] file = (byte[])baseline.Clone();
                int offset = keyOffset +
                    (layer == F87KeyAssignmentLayer.Fn1 ? 0x900 : 0);
                Array.Clear(file, offset, 12);
                file[offset] = actions[index];
                file[offset + 3] = major;
                F87KeyAssignment assignment =
                    F87OfficialProfileReader.Decode(file).Get(layer, keyNumber);
                assert(assignment.Kind == F87KeyAssignmentKind.Media &&
                    assignment.Value == names[index],
                    "OEM consumer records decode for both majors and layers.");
                byte[] report = new byte[512];
                report[200] = 0x91;
                report[510] = 0x5A;
                report[511] = 0xA5;
                byte[] updated = F87ProWiredKeyAssignmentCodec.Apply(
                    report, layer, keyNumber, assignment);
                // KB.ini K50 ends with matrix slot 9; the binary uses layout +0x0C.
                byte[] expected = (byte[])report.Clone();
                Buffer.BlockCopy(BitConverter.GetBytes(wire[index]), 0, expected, 9 * 4, 4);
                assert(BitConverter.ToString(updated) == BitConverter.ToString(expected),
                    "Imported consumer action matches official slot 9 and leaves all other bytes intact.");
            }

            // The user's stored FN1 Up/Down records are custom mappings.
            byte[] localExample = (byte[])baseline.Clone();
            int up = 0x93C + (76 - 1) * 16;
            int down = 0x93C + (86 - 1) * 16;
            Array.Clear(localExample, up, 16);
            Array.Clear(localExample, down, 16);
            localExample[up] = 0x27;
            localExample[up + 3] = 4;
            localExample[down] = 0x26;
            localExample[down + 3] = 4;
            F87KeyAssignmentDraft localDraft = F87OfficialProfileReader.Decode(localExample);
            assert(localDraft.Get(F87KeyAssignmentLayer.Fn1, 76).Value == "VolumeDown" &&
                localDraft.Get(F87KeyAssignmentLayer.Fn1, 86).Value == "VolumeUp",
                "Stored FN1 Up/Down volume mappings are not silently inverted.");

            foreach (int changedByte in new[] { 1, 2, 3, 4, 7, 8, 11, 12, 15 })
            {
                byte[] file = (byte[])baseline.Clone();
                int offset = keyOffset + 0x900;
                Array.Clear(file, offset, 16);
                file[offset] = 0x26;
                file[offset + 3] = 4;
                file[offset + changedByte] |= 0x80;
                F87KeyAssignment assignment =
                    F87OfficialProfileReader.Decode(file).Get(
                        F87KeyAssignmentLayer.Fn1, keyNumber);
                string raw = "DCT:" + BitConverter.ToString(file, offset, 16).Replace("-", "");
                F87KeyAssignment restored = F87KeyAssignmentDraftCodec.Deserialize(
                    F87KeyAssignmentDraftCodec.Serialize(
                        F87OfficialProfileReader.Decode(file))).Get(
                            F87KeyAssignmentLayer.Fn1, keyNumber);
                assert(assignment.Kind == F87KeyAssignmentKind.OfficialRaw &&
                    assignment.Value == raw && restored.Value == raw &&
                    !F87ProWiredKeyAssignmentCodec.CanApply(keyNumber, assignment),
                    "Unproved media parameters and tails remain byte-exact, non-writable raw records.");
            }
        }
    }
}
