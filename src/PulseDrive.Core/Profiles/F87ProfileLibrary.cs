using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace PulseDrive.Core.Profiles
{
    public sealed class F87ProfileLibraryIssue
    {
        internal F87ProfileLibraryIssue(string path, string message)
        {
            Path = path;
            Message = message;
        }

        public string Path { get; private set; }
        public string Message { get; private set; }
    }

    public sealed class F87ProfileLibraryEntry
    {
        internal F87ProfileLibraryEntry(string path, F87Profile profile, string loadError)
        {
            Path = path;
            Profile = profile;
            LoadError = loadError;
        }

        public string Path { get; private set; }
        public F87Profile Profile { get; private set; }
        public string LoadError { get; private set; }
        public bool IsValid { get { return Profile != null; } }
    }

    public sealed class F87ProfileLibrary
    {
        private readonly string _directory;
        private IList<F87ProfileLibraryIssue> _lastLoadIssues =
            new List<F87ProfileLibraryIssue>().AsReadOnly();

        public F87ProfileLibrary(string directory)
        {
            if (String.IsNullOrWhiteSpace(directory))
            {
                throw new ArgumentException("配置档目录不能为空。", "directory");
            }
            _directory = System.IO.Path.GetFullPath(directory);
        }

        public IList<F87ProfileLibraryIssue> LastLoadIssues
        {
            get { return _lastLoadIssues; }
        }

        public IList<F87ProfileLibraryEntry> List()
        {
            string[] paths;
            try
            {
                paths = Directory.GetFiles(_directory, "*.pdprofile", SearchOption.TopDirectoryOnly);
            }
            catch (DirectoryNotFoundException)
            {
                _lastLoadIssues = new List<F87ProfileLibraryIssue>().AsReadOnly();
                return new List<F87ProfileLibraryEntry>().AsReadOnly();
            }
            catch (IOException error)
            {
                return DirectoryLoadFailure(error);
            }
            catch (UnauthorizedAccessException error)
            {
                return DirectoryLoadFailure(error);
            }
            catch (ArgumentException error)
            {
                return DirectoryLoadFailure(error);
            }
            catch (NotSupportedException error)
            {
                return DirectoryLoadFailure(error);
            }
            catch (System.Security.SecurityException error)
            {
                return DirectoryLoadFailure(error);
            }

            List<F87ProfileLibraryEntry> entries = new List<F87ProfileLibraryEntry>();
            List<F87ProfileLibraryIssue> issues = new List<F87ProfileLibraryIssue>();
            foreach (string path in paths)
            {
                try
                {
                    entries.Add(new F87ProfileLibraryEntry(
                        path,
                        F87ProfileCodec.ReadFile(path),
                        null));
                }
                catch (IOException error)
                {
                    AddInvalidEntry(path, error, entries, issues);
                }
                catch (UnauthorizedAccessException error)
                {
                    AddInvalidEntry(path, error, entries, issues);
                }
                catch (FormatException error)
                {
                    AddInvalidEntry(path, error, entries, issues);
                }
                catch (ArgumentException error)
                {
                    AddInvalidEntry(path, error, entries, issues);
                }
                catch (NotSupportedException error)
                {
                    AddInvalidEntry(path, error, entries, issues);
                }
                catch (System.Security.SecurityException error)
                {
                    AddInvalidEntry(path, error, entries, issues);
                }
            }
            _lastLoadIssues = issues.AsReadOnly();
            return entries
                .OrderBy(
                    entry => entry.IsValid
                        ? entry.Profile.Name
                        : System.IO.Path.GetFileName(entry.Path),
                    StringComparer.CurrentCultureIgnoreCase)
                .ToList()
                .AsReadOnly();
        }

        public F87ProfileLibraryEntry Create(F87Profile profile)
        {
            if (profile == null)
            {
                throw new ArgumentNullException("profile");
            }
            EnsureUniqueName(profile.Name, null);
            Directory.CreateDirectory(_directory);
            string path = NewPath();
            F87ProfileCodec.WriteFile(path, profile);
            return new F87ProfileLibraryEntry(path, profile, null);
        }

        public F87ProfileLibraryEntry Import(string sourcePath)
        {
            return Create(F87ProfileCodec.ReadFile(sourcePath));
        }

        public F87ProfileLibraryEntry Rename(string path, string name)
        {
            F87ProfileLibraryEntry current = ReadOwned(path);
            F87Profile renamed = current.Profile.Rename(name);
            EnsureUniqueName(renamed.Name, current.Path);
            F87ProfileCodec.WriteFile(current.Path, renamed);
            return new F87ProfileLibraryEntry(current.Path, renamed, null);
        }

        public F87ProfileLibraryEntry Copy(string path, string name)
        {
            F87ProfileLibraryEntry current = ReadOwned(path);
            return Create(current.Profile.Copy(name));
        }

        public void Export(string path, string destinationPath)
        {
            if (String.IsNullOrWhiteSpace(destinationPath))
            {
                throw new ArgumentException("导出文件路径不能为空。", "destinationPath");
            }
            F87Profile profile = ReadOwned(path).Profile;
            F87ProfileCodec.WriteFile(destinationPath, profile);
        }

        public void Delete(string path)
        {
            File.Delete(ResolveOwnedPath(path));
        }

        private F87ProfileLibraryEntry ReadOwned(string path)
        {
            string fullPath = ResolveOwnedPath(path);
            return new F87ProfileLibraryEntry(fullPath, F87ProfileCodec.ReadFile(fullPath), null);
        }

        private string ResolveOwnedPath(string path)
        {
            if (String.IsNullOrWhiteSpace(path))
            {
                throw new ArgumentException("配置档路径不能为空。", "path");
            }
            string fullPath = System.IO.Path.GetFullPath(path);
            if (!String.Equals(
                System.IO.Path.GetDirectoryName(fullPath),
                _directory,
                StringComparison.OrdinalIgnoreCase) ||
                !String.Equals(System.IO.Path.GetExtension(fullPath), ".pdprofile", StringComparison.OrdinalIgnoreCase) ||
                !File.Exists(fullPath))
            {
                throw new ArgumentException("只能操作 PulseDrive 配置档目录中的配置档。", "path");
            }
            return fullPath;
        }

        private void EnsureUniqueName(string name, string exceptPath)
        {
            foreach (F87ProfileLibraryEntry entry in List())
            {
                if (entry.IsValid &&
                    !String.Equals(entry.Path, exceptPath, StringComparison.OrdinalIgnoreCase) &&
                    String.Equals(entry.Profile.Name, name, StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidOperationException("已有同名配置档。");
                }
            }
        }

        private static void AddInvalidEntry(
            string path,
            Exception error,
            IList<F87ProfileLibraryEntry> entries,
            IList<F87ProfileLibraryIssue> issues)
        {
            entries.Add(new F87ProfileLibraryEntry(path, null, error.Message));
            issues.Add(new F87ProfileLibraryIssue(path, error.Message));
        }

        private IList<F87ProfileLibraryEntry> DirectoryLoadFailure(Exception error)
        {
            _lastLoadIssues = new List<F87ProfileLibraryIssue>
            {
                new F87ProfileLibraryIssue(_directory, error.Message)
            }.AsReadOnly();
            return new List<F87ProfileLibraryEntry>().AsReadOnly();
        }

        private string NewPath()
        {
            string path;
            do
            {
                path = System.IO.Path.Combine(_directory, Guid.NewGuid().ToString("N") + ".pdprofile");
            }
            while (File.Exists(path));
            return path;
        }
    }
}
