using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Xml;

namespace PulseDrive.Core.Profiles
{
    public static class F87KeyAssignmentDraftCodec
    {
        public const string Format = "pulsedrive-f87pro-assignment-draft";
        public const string Device = "aula-f87pro";
        public const int SchemaVersion = 1;
        public const int MaximumDocumentBytes = 32768;

        private static readonly UTF8Encoding StrictUtf8 =
            new UTF8Encoding(false, true);

        public static string Serialize(F87KeyAssignmentDraft draft)
        {
            if (draft == null)
            {
                throw new ArgumentNullException("draft");
            }

            DocumentData document = new DocumentData
            {
                Format = Format,
                SchemaVersion = SchemaVersion,
                Device = Device,
                Name = draft.Name,
                Key = ToRecords(draft.KeyAssignments),
                Fn1 = ToRecords(draft.Fn1Assignments)
            };

            using (MemoryStream stream = new MemoryStream())
            {
                new DataContractJsonSerializer(typeof(DocumentData))
                    .WriteObject(stream, document);
                byte[] bytes = stream.ToArray();
                if (bytes.Length > MaximumDocumentBytes)
                {
                    throw new FormatException(
                        "键位草稿超过 32 KiB 大小限制。");
                }
                return StrictUtf8.GetString(bytes);
            }
        }

        public static F87KeyAssignmentDraft Deserialize(string json)
        {
            if (json == null)
            {
                throw new ArgumentNullException("json");
            }

            byte[] bytes;
            try
            {
                bytes = StrictUtf8.GetBytes(json);
            }
            catch (EncoderFallbackException error)
            {
                throw new FormatException(
                    "键位草稿必须使用有效 UTF-8 文本。",
                    error);
            }
            if (bytes.Length > MaximumDocumentBytes)
            {
                throw new FormatException("键位草稿超过 32 KiB 大小限制。");
            }

            try
            {
                XmlDictionaryReaderQuotas quotas =
                    new XmlDictionaryReaderQuotas();
                quotas.MaxDepth = 8;
                quotas.MaxStringContentLength = 1024;
                quotas.MaxArrayLength = F87KeyAssignmentDraft.KeyCount;
                quotas.MaxBytesPerRead = MaximumDocumentBytes;
                quotas.MaxNameTableCharCount = 4096;

                DocumentData document;
                using (XmlDictionaryReader reader =
                    JsonReaderWriterFactory.CreateJsonReader(bytes, quotas))
                {
                    document = (DocumentData)new DataContractJsonSerializer(
                        typeof(DocumentData)).ReadObject(reader);
                }

                if (document == null ||
                    !String.Equals(document.Format, Format, StringComparison.Ordinal) ||
                    document.SchemaVersion != SchemaVersion ||
                    !String.Equals(document.Device, Device, StringComparison.Ordinal))
                {
                    throw new FormatException(
                        "此文件不是支持的 PulseDrive F87 Pro 键位草稿版本。");
                }

                return new F87KeyAssignmentDraft(
                    document.Name,
                    FromRecords(document.Key, "key"),
                    FromRecords(document.Fn1, "fn1"));
            }
            catch (XmlException error)
            {
                throw new FormatException("键位草稿 JSON 格式无效。", error);
            }
            catch (SerializationException error)
            {
                throw new FormatException("键位草稿 JSON 格式无效。", error);
            }
            catch (ArgumentException error)
            {
                throw new FormatException("键位草稿参数无效。", error);
            }
        }

        public static F87KeyAssignmentDraft ReadFile(string path)
        {
            if (String.IsNullOrWhiteSpace(path))
            {
                throw new ArgumentException("键位草稿路径不能为空。", "path");
            }

            byte[] bytes = new byte[MaximumDocumentBytes + 1];
            int count = 0;
            using (FileStream stream = new FileStream(
                path,
                FileMode.Open,
                FileAccess.Read,
                FileShare.Read))
            {
                int read;
                while (count < bytes.Length &&
                    (read = stream.Read(bytes, count, bytes.Length - count)) != 0)
                {
                    count += read;
                }
            }
            if (count > MaximumDocumentBytes)
            {
                throw new FormatException("键位草稿超过 32 KiB 大小限制。");
            }

            int offset = count >= 3 &&
                bytes[0] == 0xEF &&
                bytes[1] == 0xBB &&
                bytes[2] == 0xBF
                ? 3
                : 0;
            try
            {
                return Deserialize(StrictUtf8.GetString(
                    bytes,
                    offset,
                    count - offset));
            }
            catch (DecoderFallbackException error)
            {
                throw new FormatException(
                    "键位草稿必须使用 UTF-8 编码。",
                    error);
            }
        }

        public static void WriteFile(string path, F87KeyAssignmentDraft draft)
        {
            if (String.IsNullOrWhiteSpace(path))
            {
                throw new ArgumentException("键位草稿路径不能为空。", "path");
            }

            string contents = Serialize(draft);
            string destination = Path.GetFullPath(path);
            string directory = Path.GetDirectoryName(destination);
            if (String.IsNullOrEmpty(directory))
            {
                throw new ArgumentException("键位草稿路径无效。", "path");
            }
            Directory.CreateDirectory(directory);
            string temporary = Path.Combine(
                directory,
                "." + Path.GetFileName(destination) + "." +
                Guid.NewGuid().ToString("N") + ".tmp");
            try
            {
                using (FileStream stream = new FileStream(
                    temporary,
                    FileMode.CreateNew,
                    FileAccess.Write,
                    FileShare.None))
                {
                    byte[] bytes = StrictUtf8.GetBytes(contents);
                    stream.Write(bytes, 0, bytes.Length);
                    stream.Flush(true);
                }

                if (File.Exists(destination))
                {
                    File.Replace(temporary, destination, null);
                }
                else
                {
                    File.Move(temporary, destination);
                }
            }
            finally
            {
                if (File.Exists(temporary))
                {
                    File.Delete(temporary);
                }
            }
        }

        private static AssignmentData[] ToRecords(
            IList<F87KeyAssignment> assignments)
        {
            AssignmentData[] records =
                new AssignmentData[F87KeyAssignmentDraft.KeyCount];
            for (int index = 0; index < records.Length; index++)
            {
                F87KeyAssignment assignment = assignments[index];
                records[index] = new AssignmentData
                {
                    Key = index + 1,
                    Kind = assignment.Kind.ToString(),
                    Value = assignment.Value
                };
            }
            return records;
        }

        private static IList<F87KeyAssignment> FromRecords(
            AssignmentData[] records,
            string layer)
        {
            if (records == null ||
                records.Length != F87KeyAssignmentDraft.KeyCount)
            {
                throw new FormatException(
                    "键位草稿 " + layer + " 层必须包含 87 条记录。");
            }

            F87KeyAssignment[] assignments =
                new F87KeyAssignment[F87KeyAssignmentDraft.KeyCount];
            bool[] seen = new bool[assignments.Length];
            foreach (AssignmentData record in records)
            {
                if (record == null ||
                    record.Key < 1 ||
                    record.Key > assignments.Length ||
                    seen[record.Key - 1])
                {
                    throw new FormatException(
                        "键位草稿 " + layer + " 层包含重复或越界键位。");
                }

                F87KeyAssignmentKind kind;
                if (!TryParseKind(record.Kind, out kind))
                {
                    throw new FormatException(
                        "键位草稿包含未知的指派类别。");
                }

                try
                {
                    assignments[record.Key - 1] =
                        new F87KeyAssignment(kind, record.Value);
                }
                catch (ArgumentException error)
                {
                    throw new FormatException(
                        "键位草稿包含无效的指派值。",
                        error);
                }
                seen[record.Key - 1] = true;
            }

            for (int index = 0; index < seen.Length; index++)
            {
                if (!seen[index])
                {
                    throw new FormatException(
                        "键位草稿缺少 K" + (index + 1) + " 记录。");
                }
            }
            return assignments;
        }

        private static bool TryParseKind(
            string value,
            out F87KeyAssignmentKind kind)
        {
            kind = F87KeyAssignmentKind.Unassigned;
            if (String.Equals(value, "Unassigned", StringComparison.Ordinal))
            {
                return true;
            }
            if (String.Equals(value, "KeyboardKey", StringComparison.Ordinal))
            {
                kind = F87KeyAssignmentKind.KeyboardKey;
                return true;
            }
            if (String.Equals(value, "MouseButton", StringComparison.Ordinal))
            {
                kind = F87KeyAssignmentKind.MouseButton;
                return true;
            }
            if (String.Equals(value, "Media", StringComparison.Ordinal))
            {
                kind = F87KeyAssignmentKind.Media;
                return true;
            }
            if (String.Equals(value, "Builtin", StringComparison.Ordinal))
            {
                kind = F87KeyAssignmentKind.Builtin;
                return true;
            }
            if (String.Equals(value, "Chord", StringComparison.Ordinal))
            {
                kind = F87KeyAssignmentKind.Chord;
                return true;
            }
            if (String.Equals(value, "Macro", StringComparison.Ordinal))
            {
                kind = F87KeyAssignmentKind.Macro;
                return true;
            }
            if (String.Equals(value, "OfficialRaw", StringComparison.Ordinal))
            {
                kind = F87KeyAssignmentKind.OfficialRaw;
                return true;
            }
            return false;
        }

        [DataContract]
        private sealed class DocumentData
        {
            [DataMember(Name = "format", Order = 0)]
            public string Format;

            [DataMember(Name = "schemaVersion", Order = 1)]
            public int SchemaVersion;

            [DataMember(Name = "device", Order = 2)]
            public string Device;

            [DataMember(Name = "name", Order = 3)]
            public string Name;

            [DataMember(Name = "key", Order = 4)]
            public AssignmentData[] Key;

            [DataMember(Name = "fn1", Order = 5)]
            public AssignmentData[] Fn1;
        }

        [DataContract]
        private sealed class AssignmentData
        {
            [DataMember(Name = "key", Order = 0)]
            public int Key;

            [DataMember(Name = "kind", Order = 1)]
            public string Kind;

            [DataMember(Name = "value", Order = 2, EmitDefaultValue = false)]
            public string Value;
        }
    }
}
