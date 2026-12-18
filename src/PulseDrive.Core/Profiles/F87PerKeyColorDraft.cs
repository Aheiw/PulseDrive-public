using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using PulseDrive.Core.Protocols.Aula;

namespace PulseDrive.Core.Profiles
{
    public sealed class F87PerKeyColorDraft
    {
        public const int LedCount = 126;

        private readonly F87RgbColor[] _colors;

        public F87PerKeyColorDraft(IDictionary<int, F87RgbColor> colors)
        {
            if (colors == null)
            {
                throw new ArgumentNullException("colors");
            }
            if (colors.Count != LedCount)
            {
                throw new ArgumentException(
                    "A color draft must contain every LED index from 0 through 125.",
                    "colors");
            }

            _colors = new F87RgbColor[LedCount];
            for (int index = 0; index < LedCount; index++)
            {
                F87RgbColor color;
                if (!colors.TryGetValue(index, out color) || color == null)
                {
                    throw new ArgumentException(
                        "A color draft must contain a color for every LED index.",
                        "colors");
                }
                _colors[index] = color;
            }
        }

        public IDictionary<int, F87RgbColor> CopyColors()
        {
            Dictionary<int, F87RgbColor> copy =
                new Dictionary<int, F87RgbColor>(LedCount);
            for (int index = 0; index < _colors.Length; index++)
            {
                copy.Add(index, _colors[index]);
            }
            return copy;
        }

        internal F87RgbColor GetColor(int index)
        {
            return _colors[index];
        }
    }

    public static class F87PerKeyColorDraftCodec
    {
        public const string FileExtension = ".pdrgb";
        public const int MaximumFileBytes = 4096;

        private const string Header =
            "PULSEDRIVE-F87-PER-KEY-RGB-DRAFT-V1";
        private static readonly UTF8Encoding StrictUtf8 =
            new UTF8Encoding(false, true);

        public static string Serialize(F87PerKeyColorDraft draft)
        {
            if (draft == null)
            {
                throw new ArgumentNullException("draft");
            }

            StringBuilder text = new StringBuilder(1600);
            text.Append(Header).Append('\n');
            for (int index = 0; index < F87PerKeyColorDraft.LedCount; index++)
            {
                F87RgbColor color = draft.GetColor(index);
                text.Append(index.ToString("D3", CultureInfo.InvariantCulture))
                    .Append("=#")
                    .Append(color.Red.ToString("X2", CultureInfo.InvariantCulture))
                    .Append(color.Green.ToString("X2", CultureInfo.InvariantCulture))
                    .Append(color.Blue.ToString("X2", CultureInfo.InvariantCulture))
                    .Append('\n');
            }

            string result = text.ToString();
            if (StrictUtf8.GetByteCount(result) > MaximumFileBytes)
            {
                throw new InvalidOperationException(
                    "The serialized F87 color draft exceeds its size limit.");
            }
            return result;
        }

        public static F87PerKeyColorDraft Deserialize(string text)
        {
            if (text == null)
            {
                throw new ArgumentNullException("text");
            }

            int byteCount;
            try
            {
                byteCount = StrictUtf8.GetByteCount(text);
            }
            catch (EncoderFallbackException error)
            {
                throw new FormatException(
                    "The F87 color draft contains invalid Unicode.",
                    error);
            }
            if (byteCount > MaximumFileBytes)
            {
                throw new FormatException(
                    "The F87 color draft exceeds the 4 KiB size limit.");
            }

            string normalized = text.Replace("\r\n", "\n");
            if (normalized.IndexOf('\r') >= 0 ||
                !normalized.EndsWith("\n", StringComparison.Ordinal))
            {
                throw new FormatException(
                    "The F87 color draft must use complete LF or CRLF lines.");
            }

            string[] lines = normalized.Split('\n');
            if (lines.Length != F87PerKeyColorDraft.LedCount + 2 ||
                !String.Equals(lines[0], Header, StringComparison.Ordinal) ||
                lines[lines.Length - 1].Length != 0)
            {
                throw new FormatException(
                    "The F87 color draft header or record count is invalid.");
            }

            Dictionary<int, F87RgbColor> colors =
                new Dictionary<int, F87RgbColor>(F87PerKeyColorDraft.LedCount);
            for (int index = 0; index < F87PerKeyColorDraft.LedCount; index++)
            {
                string line = lines[index + 1];
                if (line.Length != 11 ||
                    line[3] != '=' ||
                    line[4] != '#' ||
                    !String.Equals(
                        line.Substring(0, 3),
                        index.ToString("D3", CultureInfo.InvariantCulture),
                        StringComparison.Ordinal))
                {
                    throw new FormatException(
                        "The F87 color draft records must list each LED index once in order.");
                }

                byte red;
                byte green;
                byte blue;
                if (!Byte.TryParse(
                        line.Substring(5, 2),
                        NumberStyles.AllowHexSpecifier,
                        CultureInfo.InvariantCulture,
                        out red) ||
                    !Byte.TryParse(
                        line.Substring(7, 2),
                        NumberStyles.AllowHexSpecifier,
                        CultureInfo.InvariantCulture,
                        out green) ||
                    !Byte.TryParse(
                        line.Substring(9, 2),
                        NumberStyles.AllowHexSpecifier,
                        CultureInfo.InvariantCulture,
                        out blue))
                {
                    throw new FormatException(
                        "The F87 color draft contains an invalid RGB value.");
                }
                colors.Add(index, new F87RgbColor(red, green, blue));
            }

            return new F87PerKeyColorDraft(colors);
        }

        public static F87PerKeyColorDraft ReadFile(string path)
        {
            if (String.IsNullOrWhiteSpace(path))
            {
                throw new ArgumentException("A color draft path is required.", "path");
            }

            byte[] bytes = new byte[MaximumFileBytes + 1];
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
            if (count > MaximumFileBytes)
            {
                throw new FormatException(
                    "The F87 color draft exceeds the 4 KiB size limit.");
            }

            try
            {
                return Deserialize(StrictUtf8.GetString(bytes, 0, count));
            }
            catch (DecoderFallbackException error)
            {
                throw new FormatException(
                    "The F87 color draft must be valid UTF-8 without a byte-order mark.",
                    error);
            }
        }

        public static void WriteFile(string path, F87PerKeyColorDraft draft)
        {
            if (String.IsNullOrWhiteSpace(path))
            {
                throw new ArgumentException("A color draft path is required.", "path");
            }

            byte[] bytes = StrictUtf8.GetBytes(Serialize(draft));
            string destination = Path.GetFullPath(path);
            string directory = Path.GetDirectoryName(destination);
            if (String.IsNullOrEmpty(directory) || !Directory.Exists(directory))
            {
                throw new DirectoryNotFoundException(
                    "The selected color draft directory does not exist.");
            }

            string temporary = Path.Combine(
                directory,
                ".pdrgb-" + Guid.NewGuid().ToString("N") + ".tmp");
            try
            {
                using (FileStream stream = new FileStream(
                    temporary,
                    FileMode.CreateNew,
                    FileAccess.Write,
                    FileShare.None))
                {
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
    }
}
