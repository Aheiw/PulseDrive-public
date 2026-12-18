using System;
using System.Collections.Generic;
using System.IO;
using PulseDrive.Core.Profiles;

namespace PulseDrive.Core.Tests
{
    internal static class F87KeyAssignmentDraftTests
    {
        public static void Run(Action<bool, string> assert)
        {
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
    }
}
