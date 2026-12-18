using System;
using System.Collections.Generic;
using System.IO;
using PulseDrive.Core.Profiles;

namespace PulseDrive.Core.Tests
{
    internal static class F87MacroReferencePreviewTests
    {
        public static void Run(Action<bool, string> assert)
        {
            string root = Path.Combine(
                Path.GetTempPath(),
                "PulseDrive-f87-macro-reference-preview-" +
                Guid.NewGuid().ToString("N"));
            try
            {
                F87MacroLibrary library = new F87MacroLibrary(root);
                F87Macro once = CreateMacro(
                    "Office",
                    250,
                    F87MacroLoopMode.Once,
                    1,
                    null,
                    new List<F87MacroEvent>());
                F87MacroLibraryEntry onceEntry = library.Create(once);
                F87MacroLibraryEntry fixedEntry = library.Create(CreateMacro(
                    "Repeat",
                    400,
                    F87MacroLoopMode.FixedCount,
                    3,
                    null,
                    new List<F87MacroEvent>
                    {
                        new F87MacroEvent(0, F87MacroAction.KeyDown, "A"),
                        new F87MacroEvent(120, F87MacroAction.KeyUp, "A")
                    }));
                F87MacroLibraryEntry triggerEntry = library.Create(CreateMacro(
                    "Hold",
                    600,
                    F87MacroLoopMode.UntilTriggerKeyReleased,
                    0,
                    "Space",
                    new List<F87MacroEvent>
                    {
                        new F87MacroEvent(0, F87MacroAction.KeyDown, "B")
                    }));
                F87MacroLibraryEntry anyKeyEntry = library.Create(CreateMacro(
                    "Until key",
                    800,
                    F87MacroLoopMode.UntilAnyKeyPressed,
                    0,
                    null,
                    new List<F87MacroEvent>
                    {
                        new F87MacroEvent(5, F87MacroAction.Wait, 10)
                    }));

                F87KeyAssignmentDraft draft =
                    F87KeyAssignmentDraft.CreateOfficialBaseline();
                draft.Set(
                    F87KeyAssignmentLayer.Key,
                    1,
                    MacroAssignment("Office"));
                draft.Set(
                    F87KeyAssignmentLayer.Key,
                    2,
                    MacroAssignment("OFFICE"));

                F87MacroReferencePreview saved =
                    F87MacroReferencePreview.Resolve(
                        draft,
                        F87KeyAssignmentLayer.Key,
                        new int[] { 1, 2 },
                        library.List(),
                        null);
                assert(
                    saved.State == F87MacroReferencePreviewState.Resolved &&
                    !saved.IsPending &&
                    saved.SelectedKeyCount == 2 &&
                    saved.Macro.Name == onceEntry.Macro.Name &&
                    saved.Macro.DurationMilliseconds == 250 &&
                    saved.Macro.LoopMode == F87MacroLoopMode.Once &&
                    saved.Macro.ExecutionCount == 1 &&
                    saved.Macro.TriggerKey == null &&
                    saved.Macro.Events.Count == 0,
                    "A saved multi-key macro reference resolves case-insensitively and preserves preview details.");

                draft.Set(
                    F87KeyAssignmentLayer.Key,
                    2,
                    new F87KeyAssignment(
                        F87KeyAssignmentKind.KeyboardKey,
                        "Escape"));
                F87MacroReferencePreview mixed =
                    F87MacroReferencePreview.Resolve(
                        draft,
                        F87KeyAssignmentLayer.Key,
                        new int[] { 1, 2 },
                        library.List(),
                        null);
                assert(
                    mixed.State == F87MacroReferencePreviewState.MixedSelection &&
                    mixed.Macro == null &&
                    mixed.SelectedKeyCount == 2,
                    "Mixed selections never display the first key's macro as a shared reference.");

                F87MacroReferencePreview pending =
                    F87MacroReferencePreview.Resolve(
                        draft,
                        F87KeyAssignmentLayer.Key,
                        new int[] { 1, 2 },
                        library.List(),
                        "Repeat");
                assert(
                    pending.State == F87MacroReferencePreviewState.Resolved &&
                    pending.IsPending &&
                    pending.Macro.Name == fixedEntry.Macro.Name &&
                    pending.Macro.LoopMode == F87MacroLoopMode.FixedCount &&
                    pending.Macro.ExecutionCount == 3 &&
                    pending.Macro.Events.Count == 2 &&
                    draft.GetCommonAssignment(
                        F87KeyAssignmentLayer.Key,
                        new int[] { 1, 2 }) == null,
                    "A selected pending macro previews its fixed loop count and events without changing the draft.");

                F87MacroReferencePreview trigger =
                    F87MacroReferencePreview.Resolve(
                        draft,
                        F87KeyAssignmentLayer.Key,
                        new int[] { 1 },
                        library.List(),
                        "Hold");
                F87MacroReferencePreview anyKey =
                    F87MacroReferencePreview.Resolve(
                        draft,
                        F87KeyAssignmentLayer.Key,
                        new int[] { 1 },
                        library.List(),
                        "Until key");
                assert(
                    trigger.Macro.Name == triggerEntry.Macro.Name &&
                    trigger.Macro.LoopMode ==
                        F87MacroLoopMode.UntilTriggerKeyReleased &&
                    trigger.Macro.TriggerKey == "Space" &&
                    anyKey.Macro.Name == anyKeyEntry.Macro.Name &&
                    anyKey.Macro.LoopMode ==
                        F87MacroLoopMode.UntilAnyKeyPressed &&
                    anyKey.Macro.TriggerKey == null,
                    "Trigger-release and any-key loop previews preserve their distinct trigger semantics.");

                F87MacroReferencePreview notMacro =
                    F87MacroReferencePreview.Resolve(
                        draft,
                        F87KeyAssignmentLayer.Key,
                        new int[] { 2 },
                        library.List(),
                        null);
                F87MacroReferencePreview missing =
                    F87MacroReferencePreview.Resolve(
                        draft,
                        F87KeyAssignmentLayer.Key,
                        new int[] { 1 },
                        library.List(),
                        "Missing");
                F87MacroReferencePreview unavailable =
                    F87MacroReferencePreview.Resolve(
                        draft,
                        F87KeyAssignmentLayer.Key,
                        new int[] { 1 },
                        null,
                        null);
                assert(
                    notMacro.State == F87MacroReferencePreviewState.NotMacro &&
                    missing.State == F87MacroReferencePreviewState.Missing &&
                    missing.Macro == null &&
                    unavailable.State ==
                        F87MacroReferencePreviewState.LibraryUnavailable &&
                    unavailable.Macro == null &&
                    unavailable.MacroName == "Office",
                    "Non-macro, missing, and unavailable-library states never invent macro details.");

                string corruptPath = Path.Combine(root, "corrupt.pdm");
                File.WriteAllText(corruptPath, "not a macro");
                F87MacroReferencePreview withCorrupt =
                    F87MacroReferencePreview.Resolve(
                        draft,
                        F87KeyAssignmentLayer.Key,
                        new int[] { 1 },
                        library.List(),
                        "Missing");
                assert(
                    withCorrupt.State == F87MacroReferencePreviewState.Missing &&
                    withCorrupt.InvalidEntryCount == 1,
                    "Corrupt macro files remain unresolved and are counted separately.");

                F87MacroCodec.WriteFile(
                    Path.Combine(root, "duplicate.pdm"),
                    CreateMacro(
                        "office",
                        250,
                        F87MacroLoopMode.Once,
                        1,
                        null,
                        new List<F87MacroEvent>()));
                F87MacroReferencePreview duplicate =
                    F87MacroReferencePreview.Resolve(
                        draft,
                        F87KeyAssignmentLayer.Key,
                        new int[] { 1 },
                        library.List(),
                        "Office");
                assert(
                    duplicate.State == F87MacroReferencePreviewState.Ambiguous &&
                    duplicate.MatchCount == 2 &&
                    duplicate.Macro == null,
                    "Case-insensitive duplicate macro names never resolve to an arbitrary entry.");

                bool emptySelectionRejected = false;
                try
                {
                    F87MacroReferencePreview.Resolve(
                        draft,
                        F87KeyAssignmentLayer.Key,
                        new int[0],
                        library.List(),
                        null);
                }
                catch (ArgumentException)
                {
                    emptySelectionRejected = true;
                }
                assert(
                    emptySelectionRejected,
                    "Macro preview rejects an empty key selection.");
            }
            finally
            {
                if (Directory.Exists(root))
                {
                    Directory.Delete(root, true);
                }
            }
        }

        private static F87KeyAssignment MacroAssignment(string name)
        {
            return new F87KeyAssignment(
                F87KeyAssignmentKind.Macro,
                name);
        }

        private static F87Macro CreateMacro(
            string name,
            int duration,
            F87MacroLoopMode loopMode,
            int executionCount,
            string triggerKey,
            IList<F87MacroEvent> events)
        {
            return new F87Macro(
                name,
                duration,
                loopMode,
                executionCount,
                triggerKey,
                events);
        }
    }
}
