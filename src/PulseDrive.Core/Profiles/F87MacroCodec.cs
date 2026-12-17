using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace PulseDrive.Core.Profiles
{
    public static class F87MacroCodec
    {
        public const int MaximumDocumentBytes = 65536;
        private const string Header = "PULSEDRIVE-F87-MACRO/2";
        private const string VersionOneHeader = "PULSEDRIVE-F87-MACRO/1";
        private static readonly UTF8Encoding StrictUtf8 = new UTF8Encoding(false, true);

        public static string Serialize(F87Macro macro)
        {
            if (macro == null)
            {
                throw new ArgumentNullException("macro");
            }

            StringBuilder document = new StringBuilder();
            document.Append(Header).Append('\n');
            document.Append("name=").Append(Encode(macro.Name)).Append('\n');
            document.Append("duration=").Append(
                macro.DurationMilliseconds.ToString(CultureInfo.InvariantCulture)).Append('\n');
            document.Append("loop=").Append(FormatLoopMode(macro.LoopMode)).Append('\n');
            document.Append("trigger=").Append(
                macro.TriggerKey == null ? "none" : Encode(macro.TriggerKey)).Append('\n');
            document.Append("count=").Append(
                macro.ExecutionCount.ToString(CultureInfo.InvariantCulture)).Append('\n');
            document.Append("events=").Append(
                macro.Events.Count.ToString(CultureInfo.InvariantCulture)).Append('\n');

            foreach (F87MacroEvent macroEvent in macro.Events)
            {
                document.Append(macroEvent.TimeMilliseconds.ToString(CultureInfo.InvariantCulture))
                    .Append('|')
                    .Append(FormatAction(macroEvent.Action))
                    .Append('|')
                    .Append(IsKeyAction(macroEvent.Action)
                        ? Encode(macroEvent.Key)
                        : macroEvent.Value.ToString(CultureInfo.InvariantCulture))
                    .Append('\n');
            }

            string result = document.ToString();
            if (StrictUtf8.GetByteCount(result) > MaximumDocumentBytes)
            {
                throw new FormatException("宏文件超过 64 KiB 大小限制。");
            }
            return result;
        }

        public static F87Macro Deserialize(string document)
        {
            if (document == null)
            {
                throw new ArgumentNullException("document");
            }
            if (document.Length > MaximumDocumentBytes)
            {
                throw new FormatException("宏文件超过 64 KiB 大小限制。");
            }

            try
            {
                document = document.Replace("\r\n", "\n");
                if (StrictUtf8.GetByteCount(document) > MaximumDocumentBytes)
                {
                    throw new FormatException("宏文件超过 64 KiB 大小限制。");
                }

                string[] lines = document.Split('\n');
                int lineCount = lines.Length;
                if (lineCount > 0 && lines[lineCount - 1].Length == 0)
                {
                    lineCount--;
                }
                bool versionOne = lines[0] == VersionOneHeader;
                if (lineCount < 6 || (!versionOne && lines[0] != Header))
                {
                    throw new FormatException("宏文件格式或版本不受支持。");
                }

                string name = Decode(ReadValue(lines[1], "name="));
                int duration = ReadInteger(ReadValue(lines[2], "duration="), "duration");
                F87MacroLoopMode loopMode = ParseLoopMode(ReadValue(lines[3], "loop="));
                string triggerKey = null;
                int countLine = 4;
                string countValue;
                if (lines[4].StartsWith("trigger=", StringComparison.Ordinal))
                {
                    string triggerValue = ReadValue(lines[4], "trigger=");
                    triggerKey = triggerValue == "none" ? null : Decode(triggerValue);
                    countLine = 5;
                }
                countValue = ReadValue(lines[countLine], "count=");
                int count = ReadInteger(countValue, "count");
                int eventCount = ReadInteger(
                    ReadValue(lines[countLine + 1], "events="),
                    "events");
                if (eventCount < 0 || eventCount > F87Macro.MaximumEventCount)
                {
                    throw new FormatException("宏事件数量超出限制。");
                }
                int firstEventLine = countLine + 2;
                if (lineCount != firstEventLine + eventCount)
                {
                    throw new FormatException("宏文件事件数量与内容不一致。");
                }

                List<F87MacroEvent> events = new List<F87MacroEvent>(eventCount);
                for (int index = 0; index < eventCount; index++)
                {
                    string[] fields = lines[index + firstEventLine].Split('|');
                    if (fields.Length != 3)
                    {
                        throw new FormatException("宏事件格式无效。");
                    }
                    int time = ReadInteger(fields[0], "event time");
                    F87MacroAction action = ParseAction(fields[1], versionOne);
                    if (IsKeyAction(action))
                    {
                        events.Add(new F87MacroEvent(time, action, Decode(fields[2])));
                    }
                    else
                    {
                        events.Add(new F87MacroEvent(time, action, ReadSignedInteger(fields[2])));
                    }
                }

                return new F87Macro(name, duration, loopMode, count, triggerKey, events);
            }
            catch (DecoderFallbackException error)
            {
                throw new FormatException("宏文件必须使用有效的 UTF-8 文本。", error);
            }
            catch (ArgumentException error)
            {
                throw new FormatException("宏文件参数无效。", error);
            }
        }

        public static F87Macro ReadFile(string path)
        {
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
                throw new FormatException("宏文件超过 64 KiB 大小限制。");
            }

            int offset = count >= 3 &&
                bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF
                ? 3
                : 0;
            try
            {
                return Deserialize(StrictUtf8.GetString(bytes, offset, count - offset));
            }
            catch (DecoderFallbackException error)
            {
                throw new FormatException("宏文件必须使用 UTF-8 编码。", error);
            }
        }

        public static void WriteFile(string path, F87Macro macro)
        {
            string contents = Serialize(macro);
            byte[] bytes = StrictUtf8.GetBytes(contents);
            string destination = Path.GetFullPath(path);
            string temporary = Path.Combine(
                Path.GetDirectoryName(destination),
                "." + Path.GetFileName(destination) + "." + Guid.NewGuid().ToString("N") + ".tmp");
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

        private static string ReadValue(string line, string prefix)
        {
            if (line == null || !line.StartsWith(prefix, StringComparison.Ordinal))
            {
                throw new FormatException("宏文件字段缺失或顺序无效。");
            }
            return line.Substring(prefix.Length);
        }

        private static char FormatAction(F87MacroAction action)
        {
            switch (action)
            {
                case F87MacroAction.KeyDown: return 'D';
                case F87MacroAction.KeyUp: return 'U';
                case F87MacroAction.HorizontalMove: return 'X';
                case F87MacroAction.VerticalMove: return 'Y';
                case F87MacroAction.Wait: return 'W';
                default: throw new ArgumentOutOfRangeException("action");
            }
        }

        private static F87MacroAction ParseAction(string value, bool versionOne)
        {
            switch (value)
            {
                case "D": return F87MacroAction.KeyDown;
                case "U": return F87MacroAction.KeyUp;
                case "X":
                    if (!versionOne) return F87MacroAction.HorizontalMove;
                    break;
                case "Y":
                    if (!versionOne) return F87MacroAction.VerticalMove;
                    break;
                case "W":
                    if (!versionOne) return F87MacroAction.Wait;
                    break;
            }
            throw new FormatException("宏事件动作无效。");
        }

        private static int ReadSignedInteger(string value)
        {
            int result;
            if (value == null ||
                value.Length == 0 ||
                !Int32.TryParse(
                    value,
                    NumberStyles.AllowLeadingSign,
                    CultureInfo.InvariantCulture,
                    out result))
            {
                throw new FormatException("宏事件数值无效。");
            }
            return result;
        }

        private static bool IsKeyAction(F87MacroAction action)
        {
            return action == F87MacroAction.KeyDown || action == F87MacroAction.KeyUp;
        }

        private static int ReadInteger(string value, string field)
        {
            int result;
            if (value == null ||
                value.Length == 0 ||
                !Int32.TryParse(
                    value,
                    NumberStyles.None,
                    CultureInfo.InvariantCulture,
                    out result))
            {
                throw new FormatException("宏文件中的 " + field + " 无效。");
            }
            return result;
        }

        private static string FormatLoopMode(F87MacroLoopMode mode)
        {
            switch (mode)
            {
                case F87MacroLoopMode.Once: return "once";
                case F87MacroLoopMode.FixedCount: return "count";
                case F87MacroLoopMode.UntilTriggerKeyReleased: return "release";
                case F87MacroLoopMode.UntilAnyKeyPressed: return "any";
                default: throw new ArgumentOutOfRangeException("mode");
            }
        }

        private static F87MacroLoopMode ParseLoopMode(string value)
        {
            switch (value)
            {
                case "once": return F87MacroLoopMode.Once;
                case "count": return F87MacroLoopMode.FixedCount;
                case "release": return F87MacroLoopMode.UntilTriggerKeyReleased;
                case "any": return F87MacroLoopMode.UntilAnyKeyPressed;
                default: throw new FormatException("宏循环模式无效。");
            }
        }

        private static string Encode(string value)
        {
            return Convert.ToBase64String(StrictUtf8.GetBytes(value));
        }

        private static string Decode(string value)
        {
            try
            {
                return StrictUtf8.GetString(Convert.FromBase64String(value));
            }
            catch (FormatException error)
            {
                throw new FormatException("宏文件文本字段编码无效。", error);
            }
        }
    }
}
