using System;
using System.Collections.Generic;
using System.IO;

namespace PulseDrive.Core.Devices.Aula
{
    public sealed class F87BoardProfileEntry
    {
        internal F87BoardProfileEntry(string name, string error)
        {
            Name = name;
            Error = error;
        }
        public string Name { get; private set; }
        public string Error { get; private set; }
        public override string ToString() { return Name + (Error == null ? "" : "（文件损坏）"); }
    }

    public sealed class F87BoardLibrary
    {
        private readonly string _directory;
        public F87BoardLibrary(string directory) { _directory = Path.GetFullPath(directory); }
        private string PathFor(string name)
        {
            if (String.IsNullOrWhiteSpace(name) || name.Length > 64 || name != name.Trim() ||
                name.EndsWith(".", StringComparison.Ordinal) || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
                name == "." || name == "..") throw new ArgumentException("配置档名称无效。");
            return Path.Combine(_directory, name + ".pdf87raw");
        }
        private void CheckDirectory()
        {
            Directory.CreateDirectory(_directory);
            if ((File.GetAttributes(_directory) & FileAttributes.ReparsePoint) != 0)
                throw new IOException("配置目录不能是链接。");
        }
        private string Existing(string name)
        {
            CheckDirectory();
            string path = PathFor(name);
            if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
                throw new IOException("配置文件不能是链接。");
            return path;
        }
        public IList<F87BoardProfileEntry> List()
        {
            CheckDirectory();
            List<F87BoardProfileEntry> entries = new List<F87BoardProfileEntry>();
            foreach (string path in Directory.GetFiles(_directory, "*.pdf87raw"))
            {
                string name = Path.GetFileNameWithoutExtension(path), error = null;
                try { Load(name); }
                catch (InvalidDataException ex) { error = ex.Message; }
                catch (IOException ex) { error = ex.Message; }
                catch (ArgumentException ex) { error = ex.Message; }
                catch (UnauthorizedAccessException ex) { error = ex.Message; }
                entries.Add(new F87BoardProfileEntry(name, error));
            }
            entries.Sort((a, b) => StringComparer.CurrentCulture.Compare(a.Name, b.Name));
            return entries.AsReadOnly();
        }
        public F87Board Load(string name) { return F87Board.Load(Existing(name)); }
        public void Add(string name, F87Board board)
        {
            CheckDirectory();
            board.Save(PathFor(name));
        }
        public void Rename(string name, string next) { File.Move(Existing(name), PathFor(next)); }
        public void Delete(string name) { File.Delete(Existing(name)); }
    }
}
