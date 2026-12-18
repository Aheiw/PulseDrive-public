using System;
using System.Collections.Generic;

namespace PulseDrive.Core.Profiles
{
    public enum F87MacroReferencePreviewState
    {
        NotMacro,
        MixedSelection,
        NoReference,
        LibraryUnavailable,
        Missing,
        Ambiguous,
        Resolved
    }

    public sealed class F87MacroReferencePreview
    {
        private F87MacroReferencePreview(
            F87MacroReferencePreviewState state,
            string macroName,
            F87Macro macro,
            int selectedKeyCount,
            int matchCount,
            int invalidEntryCount,
            bool isPending)
        {
            State = state;
            MacroName = macroName;
            Macro = macro;
            SelectedKeyCount = selectedKeyCount;
            MatchCount = matchCount;
            InvalidEntryCount = invalidEntryCount;
            IsPending = isPending;
        }

        public F87MacroReferencePreviewState State { get; private set; }
        public string MacroName { get; private set; }
        public F87Macro Macro { get; private set; }
        public int SelectedKeyCount { get; private set; }
        public int MatchCount { get; private set; }
        public int InvalidEntryCount { get; private set; }
        public bool IsPending { get; private set; }

        public static F87MacroReferencePreview Resolve(
            F87KeyAssignmentDraft draft,
            F87KeyAssignmentLayer layer,
            IList<int> keyNumbers,
            IList<F87MacroLibraryEntry> macroEntries,
            string pendingMacroName)
        {
            if (draft == null)
            {
                throw new ArgumentNullException("draft");
            }
            if (keyNumbers == null)
            {
                throw new ArgumentNullException("keyNumbers");
            }
            F87KeyAssignment commonAssignment =
                draft.GetCommonAssignment(layer, keyNumbers);
            if (macroEntries == null)
            {
                return new F87MacroReferencePreview(
                    F87MacroReferencePreviewState.LibraryUnavailable,
                    pendingMacroName ??
                        (commonAssignment != null &&
                         commonAssignment.Kind == F87KeyAssignmentKind.Macro
                            ? commonAssignment.Value
                            : null),
                    null,
                    keyNumbers.Count,
                    0,
                    0,
                    !String.IsNullOrWhiteSpace(pendingMacroName));
            }

            string macroName = pendingMacroName;
            bool isPending = !String.IsNullOrWhiteSpace(pendingMacroName);
            if (!isPending)
            {
                if (commonAssignment == null)
                {
                    return Create(
                        F87MacroReferencePreviewState.MixedSelection,
                        null,
                        null,
                        keyNumbers.Count,
                        0,
                        macroEntries,
                        false);
                }
                if (commonAssignment.Kind != F87KeyAssignmentKind.Macro)
                {
                    return Create(
                        F87MacroReferencePreviewState.NotMacro,
                        null,
                        null,
                        keyNumbers.Count,
                        0,
                        macroEntries,
                        false);
                }

                macroName = commonAssignment.Value;
            }

            if (String.IsNullOrWhiteSpace(macroName))
            {
                return Create(
                    F87MacroReferencePreviewState.NoReference,
                    null,
                    null,
                    keyNumbers.Count,
                    0,
                    macroEntries,
                    false);
            }

            F87MacroLibraryEntry match = null;
            int matchCount = 0;
            foreach (F87MacroLibraryEntry entry in macroEntries)
            {
                if (entry == null ||
                    !entry.IsValid ||
                    !String.Equals(
                        entry.Macro.Name,
                        macroName,
                        StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                match = entry;
                matchCount++;
            }

            if (matchCount == 1)
            {
                return Create(
                    F87MacroReferencePreviewState.Resolved,
                    match.Macro.Name,
                    match.Macro,
                    keyNumbers.Count,
                    matchCount,
                    macroEntries,
                    isPending);
            }

            return Create(
                matchCount > 1
                    ? F87MacroReferencePreviewState.Ambiguous
                    : F87MacroReferencePreviewState.Missing,
                macroName,
                null,
                keyNumbers.Count,
                matchCount,
                macroEntries,
                isPending);
        }

        private static F87MacroReferencePreview Create(
            F87MacroReferencePreviewState state,
            string macroName,
            F87Macro macro,
            int selectedKeyCount,
            int matchCount,
            IList<F87MacroLibraryEntry> macroEntries,
            bool isPending)
        {
            int invalidEntryCount = 0;
            foreach (F87MacroLibraryEntry entry in macroEntries)
            {
                if (entry != null && !entry.IsValid)
                {
                    invalidEntryCount++;
                }
            }

            return new F87MacroReferencePreview(
                state,
                macroName,
                macro,
                selectedKeyCount,
                matchCount,
                invalidEntryCount,
                isPending);
        }
    }
}
