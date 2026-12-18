using System;
using System.Collections.Generic;
using System.IO;
using PulseDrive.Core.Profiles;

namespace PulseDrive.Core.Tests
{
    internal static class F87KeyAssignmentProfileLibraryTests
    {
        public static void Run(Action<bool, string> assert)
        {
            string root = Path.Combine(
                Path.GetTempPath(),
                "PulseDrive-f87-assignment-profiles-test-" +
                Guid.NewGuid().ToString("N"));
            string libraryDirectory = Path.Combine(root, "profiles");
            string importDirectory = Path.Combine(root, "import");
            Directory.CreateDirectory(importDirectory);
            try
            {
                F87KeyAssignmentProfileLibrary library =
                    new F87KeyAssignmentProfileLibrary(libraryDirectory);
                assert(library.List().Count == 0,
                    "A missing F87 keyboard profile library lists as empty.");

                F87KeyAssignmentDraft draft =
                    F87KeyAssignmentDraft.CreateOfficialBaseline();
                draft.Set(
                    F87KeyAssignmentLayer.Key,
                    1,
                    new F87KeyAssignment(
                        F87KeyAssignmentKind.KeyboardKey,
                        "Escape"));
                draft.Set(
                    F87KeyAssignmentLayer.Fn1,
                    2,
                    new F87KeyAssignment(
                        F87KeyAssignmentKind.Chord,
                        "Ctrl+Alt+Delete"));
                F87KeyAssignmentProfileEntry created =
                    library.Create(draft.Rename("Gaming"));
                assert(created.IsValid &&
                    created.Name == "Gaming" &&
                    Path.GetExtension(created.Path) == ".pdassign" &&
                    library.List().Count == 1,
                    "F87 keyboard profile creation uses the private .pdassign format.");

                F87KeyAssignmentProfileEntry copied =
                    library.Copy(created.Path, "Gaming Copy");
                assert(copied.IsValid &&
                    copied.Draft.Get(F87KeyAssignmentLayer.Key, 1).Value ==
                        "Escape" &&
                    copied.Draft.Get(F87KeyAssignmentLayer.Fn1, 2).Value ==
                        "Ctrl+Alt+Delete",
                    "F87 keyboard profile copy preserves both assignment layers.");

                bool duplicateCreateRejected = false;
                try
                {
                    library.Create(draft.Rename("GAMING"));
                }
                catch (InvalidOperationException)
                {
                    duplicateCreateRejected = true;
                }
                assert(duplicateCreateRejected,
                    "F87 keyboard profile names are unique without case sensitivity.");

                draft.Set(
                    F87KeyAssignmentLayer.Key,
                    1,
                    new F87KeyAssignment(
                        F87KeyAssignmentKind.KeyboardKey,
                        "F24"));
                F87KeyAssignmentProfileEntry updated =
                    library.Update(created.Path, draft.Rename("Gaming"));
                assert(updated.Draft.Get(
                        F87KeyAssignmentLayer.Key,
                        1).Value == "F24" &&
                    library.Load(created.Path).Draft.Get(
                        F87KeyAssignmentLayer.Fn1,
                        2).Value == "Ctrl+Alt+Delete",
                    "F87 keyboard profile update atomically preserves untouched layer data.");

                F87KeyAssignmentProfileEntry renamed =
                    library.Rename(copied.Path, "Office");
                assert(renamed.Name == "Office" &&
                    library.Load(copied.Path).Draft.Name == "Office",
                    "F87 keyboard profile rename retains its owned file path.");

                string exportedPath = Path.Combine(root, "export.pdassign");
                library.Export(renamed.Path, exportedPath);
                bool duplicateImportRejected = false;
                try
                {
                    library.Import(exportedPath);
                }
                catch (InvalidOperationException)
                {
                    duplicateImportRejected = true;
                }
                assert(duplicateImportRejected,
                    "F87 keyboard profile import rejects a duplicate name.");

                string renamedImportPath = Path.Combine(
                    importDirectory,
                    "office-copy.pdassign");
                F87KeyAssignmentDraftCodec.WriteFile(
                    renamedImportPath,
                    F87KeyAssignmentDraftCodec.ReadFile(exportedPath)
                        .Rename("Office Copy"));
                F87KeyAssignmentProfileEntry imported =
                    library.Import(renamedImportPath);
                assert(imported.Name == "Office Copy" &&
                    imported.Draft.Get(F87KeyAssignmentLayer.Key, 1).Value ==
                        "Escape",
                    "F87 keyboard profile import and export retain draft content.");

                string corruptPath = Path.Combine(
                    libraryDirectory,
                    "broken.pdassign");
                File.WriteAllText(corruptPath, "not a draft");
                IList<F87KeyAssignmentProfileEntry> entries = library.List();
                F87KeyAssignmentProfileEntry corrupt = FindEntry(
                    entries,
                    corruptPath);
                assert(entries.Count == 4 &&
                    corrupt != null &&
                    !corrupt.IsValid &&
                    !String.IsNullOrWhiteSpace(corrupt.LoadError),
                    "A corrupt F87 profile is isolated without hiding valid profiles.");

                string externalPath = Path.Combine(
                    importDirectory,
                    "external.pdassign");
                F87KeyAssignmentDraftCodec.WriteFile(
                    externalPath,
                    draft.Rename("External"));
                bool externalDeleteRejected = false;
                try
                {
                    library.Delete(externalPath);
                }
                catch (ArgumentException)
                {
                    externalDeleteRejected = true;
                }
                assert(externalDeleteRejected && File.Exists(externalPath),
                    "F87 keyboard profile deletion is limited to library-owned files.");

                library.Delete(corruptPath);
                library.Delete(imported.Path);
                library.Delete(renamed.Path);
                library.Delete(created.Path);
                assert(library.List().Count == 0,
                    "F87 keyboard profile delete removes selected valid and corrupt entries.");

                string invalidImport = Path.Combine(importDirectory, "invalid.pdassign");
                File.WriteAllText(invalidImport, "invalid");
                bool failedImportPreservedLibrary = false;
                try
                {
                    library.Import(invalidImport);
                }
                catch (FormatException)
                {
                    failedImportPreservedLibrary = library.List().Count == 0;
                }
                assert(failedImportPreservedLibrary,
                    "A failed F87 keyboard profile import creates no partial library entry.");
            }
            finally
            {
                if (Directory.Exists(root))
                {
                    Directory.Delete(root, true);
                }
            }
        }

        private static F87KeyAssignmentProfileEntry FindEntry(
            IList<F87KeyAssignmentProfileEntry> entries,
            string path)
        {
            foreach (F87KeyAssignmentProfileEntry entry in entries)
            {
                if (String.Equals(
                    entry.Path,
                    Path.GetFullPath(path),
                    StringComparison.OrdinalIgnoreCase))
                {
                    return entry;
                }
            }
            return null;
        }
    }
}
