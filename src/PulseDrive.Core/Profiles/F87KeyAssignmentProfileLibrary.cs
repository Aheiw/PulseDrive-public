using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace PulseDrive.Core.Profiles
{
    public sealed class F87KeyAssignmentProfileEntry
    {
        internal F87KeyAssignmentProfileEntry(
            string path,
            F87KeyAssignmentDraft draft,
            string loadError)
        {
            Path = path;
            Draft = draft;
            LoadError = loadError;
        }

        public string Path { get; private set; }
        public F87KeyAssignmentDraft Draft { get; private set; }
        public string LoadError { get; private set; }
        public string Name
        {
            get
            {
                return Draft == null
                    ? System.IO.Path.GetFileName(Path)
                    : Draft.Name;
            }
        }
        public bool IsValid { get { return Draft != null; } }

        public override string ToString()
        {
            return IsValid ? Name : Name + "（无法读取）";
        }
    }

    public sealed class F87KeyAssignmentProfileLibrary
    {
        private readonly string _directory;

        public F87KeyAssignmentProfileLibrary(string directory)
        {
            if (String.IsNullOrWhiteSpace(directory))
            {
                throw new ArgumentException(
                    "键位方案目录不能为空。",
                    "directory");
            }

            string fullDirectory = System.IO.Path.GetFullPath(directory);
            string root = System.IO.Path.GetPathRoot(fullDirectory);
            _directory = fullDirectory.Length > root.Length
                ? fullDirectory.TrimEnd(
                    System.IO.Path.DirectorySeparatorChar,
                    System.IO.Path.AltDirectorySeparatorChar)
                : fullDirectory;
        }

        public IList<F87KeyAssignmentProfileEntry> List()
        {
            if (!Directory.Exists(_directory))
            {
                return new List<F87KeyAssignmentProfileEntry>().AsReadOnly();
            }

            List<F87KeyAssignmentProfileEntry> entries =
                new List<F87KeyAssignmentProfileEntry>();
            foreach (string path in Directory.GetFiles(
                _directory,
                "*.pdassign",
                SearchOption.TopDirectoryOnly))
            {
                try
                {
                    entries.Add(new F87KeyAssignmentProfileEntry(
                        path,
                        F87KeyAssignmentDraftCodec.ReadFile(path),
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
                    entry => entry.IsValid ? entry.Name :
                        System.IO.Path.GetFileName(entry.Path),
                    StringComparer.CurrentCultureIgnoreCase)
                .ToList()
                .AsReadOnly();
        }

        public F87KeyAssignmentProfileEntry Load(string path)
        {
            string ownedPath = ResolveOwnedPath(path);
            return new F87KeyAssignmentProfileEntry(
                ownedPath,
                F87KeyAssignmentDraftCodec.ReadFile(ownedPath),
                null);
        }

        public F87KeyAssignmentProfileEntry Create(
            F87KeyAssignmentDraft draft)
        {
            if (draft == null)
            {
                throw new ArgumentNullException("draft");
            }

            EnsureUniqueName(draft.Name, null);
            Directory.CreateDirectory(_directory);
            string path = NewPath();
            F87KeyAssignmentDraftCodec.WriteFile(path, draft);
            return new F87KeyAssignmentProfileEntry(path, draft, null);
        }

        public F87KeyAssignmentProfileEntry Save(F87KeyAssignmentDraft draft)
        {
            if (draft == null)
            {
                throw new ArgumentNullException("draft");
            }

            F87KeyAssignmentProfileEntry existing =
                FindUniqueValidByName(draft.Name);
            if (existing == null)
            {
                return Create(draft);
            }
            return Update(existing.Path, draft);
        }

        public F87KeyAssignmentProfileEntry Copy(
            string path,
            string name)
        {
            F87KeyAssignmentDraft source = Load(path).Draft;
            return Create(source.Copy(name));
        }

        public F87KeyAssignmentProfileEntry Rename(
            string path,
            string name)
        {
            string ownedPath = ResolveOwnedPath(path);
            F87KeyAssignmentDraft renamed =
                F87KeyAssignmentDraftCodec.ReadFile(ownedPath).Rename(name);
            EnsureUniqueName(name, ownedPath);
            F87KeyAssignmentDraftCodec.WriteFile(ownedPath, renamed);
            return new F87KeyAssignmentProfileEntry(
                ownedPath,
                renamed,
                null);
        }

        public F87KeyAssignmentProfileEntry Update(
            string path,
            F87KeyAssignmentDraft draft)
        {
            if (draft == null)
            {
                throw new ArgumentNullException("draft");
            }

            string ownedPath = ResolveOwnedPath(path);
            EnsureUniqueName(draft.Name, ownedPath);
            F87KeyAssignmentDraftCodec.WriteFile(ownedPath, draft);
            return new F87KeyAssignmentProfileEntry(ownedPath, draft, null);
        }

        public F87KeyAssignmentProfileEntry Import(string sourcePath)
        {
            return Create(F87KeyAssignmentDraftCodec.ReadFile(sourcePath));
        }

        public void Export(string path, string destinationPath)
        {
            if (String.IsNullOrWhiteSpace(destinationPath))
            {
                throw new ArgumentException(
                    "键位方案导出路径不能为空。",
                    "destinationPath");
            }

            F87KeyAssignmentDraftCodec.WriteFile(
                destinationPath,
                Load(path).Draft);
        }

        public void Delete(string path)
        {
            File.Delete(ResolveOwnedPath(path));
        }

        private F87KeyAssignmentProfileEntry FindUniqueValidByName(
            string name)
        {
            F87KeyAssignmentProfileEntry match = null;
            foreach (F87KeyAssignmentProfileEntry entry in List())
            {
                if (!entry.IsValid ||
                    !String.Equals(
                        entry.Name,
                        name,
                        StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                if (match != null)
                {
                    throw new InvalidOperationException(
                        "键位方案存在重名文件；请先重命名或删除重复项。");
                }
                match = entry;
            }
            return match;
        }

        private string ResolveOwnedPath(string path)
        {
            if (String.IsNullOrWhiteSpace(path))
            {
                throw new ArgumentException(
                    "键位方案路径不能为空。",
                    "path");
            }

            string fullPath = System.IO.Path.GetFullPath(path);
            if (!String.Equals(
                    System.IO.Path.GetDirectoryName(fullPath),
                    _directory,
                    StringComparison.OrdinalIgnoreCase) ||
                !String.Equals(
                    System.IO.Path.GetExtension(fullPath),
                    ".pdassign",
                    StringComparison.OrdinalIgnoreCase) ||
                !File.Exists(fullPath))
            {
                throw new ArgumentException(
                    "只能操作本机键位方案库中的 .pdassign 文件。",
                    "path");
            }
            return fullPath;
        }

        private void EnsureUniqueName(string name, string exceptPath)
        {
            foreach (F87KeyAssignmentProfileEntry entry in List())
            {
                if (entry.IsValid &&
                    !String.Equals(
                        entry.Path,
                        exceptPath,
                        StringComparison.OrdinalIgnoreCase) &&
                    String.Equals(
                        entry.Name,
                        name,
                        StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidOperationException(
                        "键位方案库中已有同名方案。");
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
                    Guid.NewGuid().ToString("N") + ".pdassign");
            }
            while (File.Exists(path) || Directory.Exists(path));
            return path;
        }

        private static F87KeyAssignmentProfileEntry InvalidEntry(
            string path,
            Exception error)
        {
            return new F87KeyAssignmentProfileEntry(path, null, error.Message);
        }
    }
}
