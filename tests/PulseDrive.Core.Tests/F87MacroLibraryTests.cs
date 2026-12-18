using System;
using System.Collections.Generic;
using System.IO;
using PulseDrive.Core.Profiles;

namespace PulseDrive.Core.Tests
{
    internal static class F87MacroLibraryTests
    {
        public static void Run(Action<bool, string> assert)
        {
            string root = Path.Combine(
                Path.GetTempPath(),
                "PulseDrive-macro-library-test-" + Guid.NewGuid().ToString("N"));
            string libraryDirectory = Path.Combine(root, "library");
            string importDirectory = Path.Combine(root, "import");
            Directory.CreateDirectory(importDirectory);
            try
            {
                F87MacroLibrary library = new F87MacroLibrary(libraryDirectory);
                assert(library.List().Count == 0, "An absent macro library lists as empty.");
                F87MacroLibrary trailingSeparatorLibrary = new F87MacroLibrary(
                    libraryDirectory + Path.DirectorySeparatorChar);
                assert(trailingSeparatorLibrary.List().Count == 0,
                    "Macro library normalizes a directory with a trailing separator.");

                F87Macro source = CreateMacro(
                    "../../CON",
                    new List<F87MacroEvent>
                    {
                        new F87MacroEvent(0, F87MacroAction.KeyDown, "A"),
                        new F87MacroEvent(80, F87MacroAction.KeyUp, "A")
                    });
                F87MacroLibraryEntry created = library.Create(source);
                assert(created.IsValid && created.Macro.Name == source.Name,
                    "Macro library creates and returns a valid local entry.");
                assert(library.FindUniqueValidByName(source.Name).Path == created.Path &&
                    library.FindUniqueValidByName("missing") == null,
                    "Macro lookup resolves an existing entry and rejects missing names.");
                assert(
                    String.Equals(
                        Path.GetDirectoryName(created.Path),
                        Path.GetFullPath(libraryDirectory),
                        StringComparison.OrdinalIgnoreCase) &&
                    Path.GetExtension(created.Path) == ".pdm" &&
                    IsGuidFileName(created.Path),
                    "Macro filenames are generated safely and do not use the macro name.");
                assert(library.List().Count == 1, "Macro library lists created macros.");

                F87MacroLibraryEntry renamed = library.Rename(created.Path, "Office");
                assert(renamed.Macro.Name == "Office" && renamed.Path == created.Path,
                    "Macro library renames a macro without changing its library path.");
                F87MacroLibraryEntry selfRenamed = library.Rename(renamed.Path, "office");
                assert(selfRenamed.Macro.Name == "office",
                    "A macro can change only the case of its own unique name.");

                F87MacroLibraryEntry copy = library.Copy(selfRenamed.Path, "Office Copy");
                assert(copy.Macro.Name == "Office Copy" &&
                    copy.Macro.Events.Count == source.Events.Count &&
                    copy.Macro.Events[1].TimeMilliseconds == 80,
                    "Macro library copies the complete event sequence under a new name.");

                F87Macro updated = new F87Macro(
                    "Office Copy",
                    500,
                    F87MacroLoopMode.Once,
                    1,
                    new List<F87MacroEvent>
                    {
                        new F87MacroEvent(20, F87MacroAction.KeyDown, "B"),
                        new F87MacroEvent(100, F87MacroAction.KeyUp, "B")
                    });
                F87MacroLibraryEntry updatedEntry = library.Update(copy.Path, updated);
                assert(updatedEntry.Macro.DurationMilliseconds == 500 &&
                    F87MacroCodec.ReadFile(copy.Path).Events[0].Key == "B",
                    "Macro library updates a selected macro while preserving its path.");

                bool duplicateCreateRejected = false;
                try
                {
                    library.Create(CreateMacro("OFFICE", new List<F87MacroEvent>()));
                }
                catch (InvalidOperationException)
                {
                    duplicateCreateRejected = true;
                }
                assert(duplicateCreateRejected,
                    "Macro library rejects case-insensitive duplicate names.");

                bool duplicateRenameRejected = false;
                try
                {
                    library.Rename(copy.Path, "Office");
                }
                catch (InvalidOperationException)
                {
                    duplicateRenameRejected = true;
                }
                assert(duplicateRenameRejected,
                    "Macro library rejects renaming to another entry's name.");

                string exportedPath = Path.Combine(root, "exported.pdm");
                library.Export(selfRenamed.Path, exportedPath);
                assert(F87MacroCodec.ReadFile(exportedPath).Name == "office" &&
                    F87MacroCodec.ReadFile(exportedPath).Events.Count == source.Events.Count,
                    "Macro library exports a portable PulseDrive macro file.");

                string importPath = Path.Combine(importDirectory, "external.pdm");
                F87MacroCodec.WriteFile(importPath, CreateMacro(
                    "Imported",
                    new List<F87MacroEvent>()));
                F87MacroLibraryEntry imported = library.Import(importPath);
                assert(imported.Macro.Name == "Imported" &&
                    Path.GetDirectoryName(imported.Path) == Path.GetFullPath(libraryDirectory),
                    "Macro library imports a validated external macro into its isolated directory.");

                bool externalRenameRejected = false;
                bool externalDeleteRejected = false;
                try
                {
                    library.Rename(importPath, "External");
                }
                catch (ArgumentException)
                {
                    externalRenameRejected = true;
                }
                try
                {
                    library.Delete(importPath);
                }
                catch (ArgumentException)
                {
                    externalDeleteRejected = true;
                }
                assert(externalRenameRejected && externalDeleteRejected &&
                    File.Exists(importPath),
                    "Rename and delete reject external files without modifying them.");

                string corruptPath = Path.Combine(libraryDirectory, "broken.pdm");
                File.WriteAllText(corruptPath, "not a macro");
                IList<F87MacroLibraryEntry> withCorrupt = library.List();
                F87MacroLibraryEntry corruptEntry = FindEntry(withCorrupt, corruptPath);
                assert(withCorrupt.Count == 4 &&
                    corruptEntry != null &&
                    !corruptEntry.IsValid &&
                    !String.IsNullOrWhiteSpace(corruptEntry.LoadError),
                    "A corrupt macro is isolated as an error entry without hiding valid macros.");
                assert(library.FindUniqueValidByName("Office").IsValid &&
                    library.FindUniqueValidByName("broken") == null,
                    "Macro lookup ignores corrupt files and returns only valid entries.");

                string duplicatePath = Path.Combine(libraryDirectory, "duplicate.pdm");
                F87MacroCodec.WriteFile(
                    duplicatePath,
                    CreateMacro("OFFICE", new List<F87MacroEvent>()));
                assert(library.FindUniqueValidByName("office") == null,
                    "Macro lookup rejects ambiguous duplicate names.");
                File.Delete(duplicatePath);

                library.Delete(corruptPath);
                library.Delete(copy.Path);
                library.Delete(imported.Path);
                library.Delete(selfRenamed.Path);
                assert(library.List().Count == 0,
                    "Macro library deletes selected valid and corrupt local entries.");

                bool importFailurePreservedLibrary = false;
                string invalidImport = Path.Combine(importDirectory, "invalid.pdm");
                File.WriteAllText(invalidImport, "invalid");
                try
                {
                    library.Import(invalidImport);
                }
                catch (FormatException)
                {
                    importFailurePreservedLibrary = library.List().Count == 0;
                }
                assert(importFailurePreservedLibrary,
                    "A failed macro import does not leave a partial library entry.");

                string wrongExtension = Path.Combine(libraryDirectory, "external.txt");
                File.WriteAllText(wrongExtension, "not a macro");
                bool wrongExtensionRejected = false;
                try
                {
                    library.Delete(wrongExtension);
                }
                catch (ArgumentException)
                {
                    wrongExtensionRejected = true;
                }
                assert(wrongExtensionRejected && File.Exists(wrongExtension),
                    "Macro library operations reject files outside the .pdm entry set.");
            }
            finally
            {
                if (Directory.Exists(root))
                {
                    Directory.Delete(root, true);
                }
            }
        }

        private static F87Macro CreateMacro(string name, IList<F87MacroEvent> events)
        {
            return new F87Macro(
                name,
                250,
                F87MacroLoopMode.Once,
                1,
                events);
        }

        private static F87MacroLibraryEntry FindEntry(
            IList<F87MacroLibraryEntry> entries,
            string path)
        {
            foreach (F87MacroLibraryEntry entry in entries)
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

        private static bool IsGuidFileName(string path)
        {
            Guid value;
            return Guid.TryParseExact(Path.GetFileNameWithoutExtension(path), "N", out value);
        }
    }
}
