using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using PulseDrive.Core.Profiles;
using PulseDrive.Core.Protocols.Aula;

namespace PulseDrive.Core.Tests
{
    internal static class F87ProfileLibraryTests
    {
        public static void Run(Action<bool, string> assert)
        {
            string root = Path.Combine(
                Path.GetTempPath(),
                "PulseDrive-profile-library-test-" + Guid.NewGuid().ToString("N"));
            string importDirectory = Path.Combine(root, "import");
            Directory.CreateDirectory(importDirectory);
            try
            {
                F87ProfileLibrary missingLibrary = new F87ProfileLibrary(
                    Path.Combine(root, "not-created"));
                assert(
                    missingLibrary.List().Count == 0 &&
                    missingLibrary.LastLoadIssues.Count == 0,
                    "F87 library treats a missing profile directory as an empty library.");

                string directoryPathIsFile = Path.Combine(root, "not-a-directory");
                File.WriteAllText(directoryPathIsFile, "not a directory");
                F87ProfileLibrary invalidDirectoryLibrary =
                    new F87ProfileLibrary(directoryPathIsFile);
                assert(
                    invalidDirectoryLibrary.List().Count == 0 &&
                    invalidDirectoryLibrary.LastLoadIssues.Count == 1 &&
                    invalidDirectoryLibrary.LastLoadIssues[0].Path == directoryPathIsFile,
                    "F87 library does not treat directory enumeration errors as an empty library.");

                F87ProfileLibrary library = new F87ProfileLibrary(Path.Combine(root, "library"));
                F87Profile source = new F87Profile(
                    "Office",
                    new F87ProfileSettings(1, 3, 2, true, 20, 3, null));
                string importPath = Path.Combine(importDirectory, "external.pdprofile");
                F87ProfileCodec.WriteFile(importPath, source);
                F87ProfileLibraryEntry imported = library.Import(importPath);
                assert(imported.Profile.Name == "Office", "F87 library imports a validated profile.");
                assert(library.List().Count == 1, "F87 library lists imported profiles.");

                F87ProfileLibraryEntry copy = library.Copy(imported.Path, "Office Copy");
                assert(copy.Profile.Name == "Office Copy", "F87 library copies profiles.");
                F87ProfileLibraryEntry renamed = library.Rename(copy.Path, "Gaming");
                assert(renamed.Profile.Name == "Gaming", "F87 library renames profiles.");
                assert(library.List().Count == 2, "F87 rename preserves the library entry count.");

                bool duplicateRejected = false;
                try
                {
                    library.Create(source.Rename("gaming"));
                }
                catch (InvalidOperationException)
                {
                    duplicateRejected = true;
                }
                assert(duplicateRejected, "F87 library rejects case-insensitive duplicate names.");

                string exportedPath = Path.Combine(root, "exported.pdprofile");
                library.Export(renamed.Path, exportedPath);
                assert(
                    F87ProfileCodec.ReadFile(exportedPath).Name == "Gaming",
                    "F87 library exports a portable PulseDrive profile.");

                string corruptPath = Path.Combine(
                    Path.GetDirectoryName(imported.Path),
                    "broken.pdprofile");
                File.WriteAllText(corruptPath, "not a profile");
                string invalidUtf8Path = Path.Combine(
                    Path.GetDirectoryName(imported.Path),
                    "invalid-utf8.pdprofile");
                File.WriteAllBytes(invalidUtf8Path, new byte[] { 0xC3, 0x28 });
                IList<F87ProfileLibraryEntry> withCorrupt = library.List();
                assert(
                    withCorrupt.Count == 4 &&
                    library.LastLoadIssues.Count == 2,
                    "F87 library lists malformed profiles separately from readable profiles.");
                assert(
                    library.LastLoadIssues[0].Path != library.LastLoadIssues[1].Path &&
                    !String.IsNullOrWhiteSpace(library.LastLoadIssues[0].Message) &&
                    !String.IsNullOrWhiteSpace(library.LastLoadIssues[1].Message) &&
                    withCorrupt.Count(entry => entry.IsValid) == 2 &&
                    withCorrupt.Count(entry => !entry.IsValid) == 2,
                    "F87 library records each unreadable profile path and marks entries deletable.");

                F87ProfileLibraryEntry createdBesideCorrupt = library.Create(
                    source.Rename("Meeting"));
                F87ProfileLibraryEntry renamedBesideCorrupt = library.Rename(
                    createdBesideCorrupt.Path,
                    "Desk");
                assert(
                    renamedBesideCorrupt.Profile.Name == "Desk" &&
                    library.List().Count == 5 &&
                    library.LastLoadIssues.Count == 2,
                    "F87 library create, rename, and refresh continue beside corrupt profiles.");
                library.Delete(corruptPath);
                assert(
                    !File.Exists(corruptPath) &&
                    library.List().Count == 4 &&
                    library.LastLoadIssues.Count == 1,
                    "F87 library can delete one corrupt profile without hiding other entries.");

                bool outsidePathRejected = false;
                try
                {
                    library.Delete(importPath);
                }
                catch (ArgumentException)
                {
                    outsidePathRejected = true;
                }
                assert(outsidePathRejected, "F87 library cannot rename or delete external paths.");

                library.Delete(renamed.Path);
                library.Delete(invalidUtf8Path);
                library.Delete(renamedBesideCorrupt.Path);
                assert(
                    library.List().Count == 1 &&
                    library.LastLoadIssues.Count == 0,
                    "F87 library refreshes after deleting valid and invalid profiles.");
            }
            finally
            {
                Directory.Delete(root, true);
            }
        }
    }
}
