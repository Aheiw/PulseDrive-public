using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace PulseDrive.Core.Profiles
{
    public sealed class F87MacroLibraryEntry
    {
        internal F87MacroLibraryEntry(string path, F87Macro macro, string loadError)
        {
            Path = path;
            Macro = macro;
            LoadError = loadError;
        }

        public string Path { get; private set; }
        public F87Macro Macro { get; private set; }
        public string LoadError { get; private set; }
        public bool IsValid { get { return Macro != null; } }
    }

    public sealed class F87MacroLibrary
    {
        private readonly string _directory;

        public F87MacroLibrary(string directory)
        {
            if (String.IsNullOrWhiteSpace(directory))
            {
                throw new ArgumentException("宏库目录不能为空。", "directory");
            }
            string fullDirectory = System.IO.Path.GetFullPath(directory);
            string root = System.IO.Path.GetPathRoot(fullDirectory);
            _directory = fullDirectory.Length > root.Length
                ? fullDirectory.TrimEnd(
                    System.IO.Path.DirectorySeparatorChar,
                    System.IO.Path.AltDirectorySeparatorChar)
                : fullDirectory;
        }

        public IList<F87MacroLibraryEntry> List()
        {
            if (!Directory.Exists(_directory))
            {
                return new List<F87MacroLibraryEntry>().AsReadOnly();
            }

            List<F87MacroLibraryEntry> entries = new List<F87MacroLibraryEntry>();
            foreach (string path in Directory.GetFiles(
                _directory,
                "*.pdm",
                SearchOption.TopDirectoryOnly))
            {
                try
                {
                    entries.Add(new F87MacroLibraryEntry(
                        path,
                        F87MacroCodec.ReadFile(path),
                        null));
                }
                catch (IOException error)
                {
                    entries.Add(InvalidEntry(path, error));
                }
                catch (UnauthorizedAccessException error)
                {
                    entries.Add(InvalidEntry(path, error));
                }
                catch (FormatException error)
                {
                    entries.Add(InvalidEntry(path, error));
                }
                catch (ArgumentException error)
                {
                    entries.Add(InvalidEntry(path, error));
                }
                catch (NotSupportedException error)
                {
                    entries.Add(InvalidEntry(path, error));
                }
            }

            return entries
                .OrderBy(
                    entry => entry.IsValid ? entry.Macro.Name : System.IO.Path.GetFileName(entry.Path),
                    StringComparer.CurrentCultureIgnoreCase)
                .ToList()
                .AsReadOnly();
        }

        public F87MacroLibraryEntry FindUniqueValidByName(string name)
        {
            if (String.IsNullOrWhiteSpace(name))
            {
                return null;
            }

            F87MacroLibraryEntry match = null;
            foreach (F87MacroLibraryEntry entry in List())
            {
                if (!entry.IsValid ||
                    !String.Equals(
                        entry.Macro.Name,
                        name,
                        StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }
                if (match != null)
                {
                    return null;
                }
                match = entry;
            }

            return match;
        }

        public F87MacroLibraryEntry Create(F87Macro macro)
        {
            if (macro == null)
            {
                throw new ArgumentNullException("macro");
            }

            EnsureUniqueName(macro.Name, null);
            Directory.CreateDirectory(_directory);
            string path = NewPath();
            F87MacroCodec.WriteFile(path, macro);
            return new F87MacroLibraryEntry(path, macro, null);
        }

        public F87MacroLibraryEntry Import(string sourcePath)
        {
            return Create(F87MacroCodec.ReadFile(sourcePath));
        }

        public void Export(string path, string destinationPath)
        {
            if (String.IsNullOrWhiteSpace(destinationPath))
            {
                throw new ArgumentException("导出宏文件路径不能为空。", "destinationPath");
            }

            F87Macro macro = ReadOwned(path);
            F87MacroCodec.WriteFile(destinationPath, macro);
        }

        public F87MacroLibraryEntry Copy(string path, string name)
        {
            F87Macro source = ReadOwned(path);
            return Create(WithName(source, name));
        }

        public F87MacroLibraryEntry Rename(string path, string name)
        {
            string ownedPath = ResolveOwnedPath(path);
            F87Macro renamed = WithName(F87MacroCodec.ReadFile(ownedPath), name);
            EnsureUniqueName(renamed.Name, ownedPath);
            F87MacroCodec.WriteFile(ownedPath, renamed);
            return new F87MacroLibraryEntry(ownedPath, renamed, null);
        }

        public F87MacroLibraryEntry Update(string path, F87Macro macro)
        {
            if (macro == null)
            {
                throw new ArgumentNullException("macro");
            }

            string ownedPath = ResolveOwnedPath(path);
            EnsureUniqueName(macro.Name, ownedPath);
            F87MacroCodec.WriteFile(ownedPath, macro);
            return new F87MacroLibraryEntry(ownedPath, macro, null);
        }

        public void Delete(string path)
        {
            File.Delete(ResolveOwnedPath(path));
        }

        private F87Macro ReadOwned(string path)
        {
            return F87MacroCodec.ReadFile(ResolveOwnedPath(path));
        }

        private string ResolveOwnedPath(string path)
        {
            if (String.IsNullOrWhiteSpace(path))
            {
                throw new ArgumentException("宏文件路径不能为空。", "path");
            }

            string fullPath = System.IO.Path.GetFullPath(path);
            if (!String.Equals(
                System.IO.Path.GetDirectoryName(fullPath),
                _directory,
                StringComparison.OrdinalIgnoreCase) ||
                !String.Equals(
                    System.IO.Path.GetExtension(fullPath),
                    ".pdm",
                    StringComparison.OrdinalIgnoreCase) ||
                !File.Exists(fullPath))
            {
                throw new ArgumentException("只能操作宏库目录中的宏文件。", "path");
            }
            return fullPath;
        }

        private void EnsureUniqueName(string name, string exceptPath)
        {
            foreach (F87MacroLibraryEntry entry in List())
            {
                if (entry.IsValid &&
                    !String.Equals(entry.Path, exceptPath, StringComparison.OrdinalIgnoreCase) &&
                    String.Equals(entry.Macro.Name, name, StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidOperationException("宏库中已有同名宏。");
                }
            }
        }

        private string NewPath()
        {
            string path;
            do
            {
                path = System.IO.Path.Combine(
                    _directory,
                    Guid.NewGuid().ToString("N") + ".pdm");
            }
            while (File.Exists(path) || Directory.Exists(path));
            return path;
        }

        private static F87Macro WithName(F87Macro macro, string name)
        {
            return new F87Macro(
                name,
                macro.DurationMilliseconds,
                macro.LoopMode,
                macro.ExecutionCount,
                macro.TriggerKey,
                macro.Events);
        }

        private static F87MacroLibraryEntry InvalidEntry(string path, Exception error)
        {
            return new F87MacroLibraryEntry(path, null, error.Message);
        }
    }
}
