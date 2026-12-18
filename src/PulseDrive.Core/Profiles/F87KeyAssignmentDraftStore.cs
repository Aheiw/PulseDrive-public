using System;
using System.IO;

namespace PulseDrive.Core.Profiles
{
    public sealed class F87KeyAssignmentDraftStore
    {
        private readonly string _path;

        public F87KeyAssignmentDraftStore(string path)
        {
            if (String.IsNullOrWhiteSpace(path))
            {
                throw new ArgumentException("键位草稿存储路径不能为空。", "path");
            }
            _path = Path.GetFullPath(path);
        }

        public bool Exists
        {
            get { return File.Exists(_path); }
        }

        public F87KeyAssignmentDraft Load()
        {
            return F87KeyAssignmentDraftCodec.ReadFile(_path);
        }

        public void Save(F87KeyAssignmentDraft draft)
        {
            F87KeyAssignmentDraftCodec.WriteFile(_path, draft);
        }
    }
}
