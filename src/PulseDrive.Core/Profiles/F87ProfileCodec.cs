using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Xml;
using PulseDrive.Core.Protocols.Aula;

namespace PulseDrive.Core.Profiles
{
    public static class F87ProfileCodec
    {
        public const string Format = "pulsedrive-f87pro-profile";
        public const string Device = "aula-f87pro-24g";
        public const int SchemaVersion = 1;
        public const int MaximumDocumentBytes = 16384;

        private static readonly UTF8Encoding StrictUtf8 = new UTF8Encoding(false, true);

        public static string Serialize(F87Profile profile)
        {
            if (profile == null)
            {
                throw new ArgumentNullException("profile");
            }

            F87ProfileSettings settings = profile.Settings;
            DocumentData document = new DocumentData();
            document.Format = Format;
            document.SchemaVersion = SchemaVersion;
            document.Device = Device;
            document.Name = profile.Name;
            document.Settings = new SettingsData();
            document.Settings.EffectId = settings.EffectId;
            document.Settings.Brightness = settings.Brightness;
            document.Settings.Speed = settings.Speed;
            document.Settings.SpectrumMode = settings.SpectrumMode;
            document.Settings.SleepMinutes = settings.SleepMinutes == 1.5m
                ? 1.5m : Decimal.Truncate(settings.SleepMinutes);
            document.Settings.DebounceMilliseconds = settings.DebounceMilliseconds;
            if (settings.Color != null)
            {
                document.Settings.Color = new ColorData();
                document.Settings.Color.Red = settings.Color.Red;
                document.Settings.Color.Green = settings.Color.Green;
                document.Settings.Color.Blue = settings.Color.Blue;
            }

            using (MemoryStream stream = new MemoryStream())
            {
                new DataContractJsonSerializer(typeof(DocumentData)).WriteObject(stream, document);
                return StrictUtf8.GetString(stream.ToArray());
            }
        }

        public static F87Profile Deserialize(string json)
        {
            if (json == null)
            {
                throw new ArgumentNullException("json");
            }
            if (json.Length > MaximumDocumentBytes)
            {
                throw new FormatException("配置档超过 16 KiB 大小限制。");
            }

            try
            {
                ValidateJsonDocument(json);
                byte[] bytes = StrictUtf8.GetBytes(json);
                if (bytes.Length > MaximumDocumentBytes)
                {
                    throw new FormatException("配置档超过 16 KiB 大小限制。");
                }

                XmlDictionaryReaderQuotas quotas = new XmlDictionaryReaderQuotas();
                quotas.MaxDepth = 5;
                quotas.MaxStringContentLength = 1024;
                quotas.MaxArrayLength = 32;
                quotas.MaxBytesPerRead = MaximumDocumentBytes;
                quotas.MaxNameTableCharCount = 2048;
                XmlDocument tree = new XmlDocument();
                tree.XmlResolver = null;
                using (XmlDictionaryReader reader =
                    JsonReaderWriterFactory.CreateJsonReader(bytes, quotas))
                {
                    tree.Load(reader);
                }

                // Validate the framework JSON infoset to reject duplicate/unknown keys and type coercion.
                Dictionary<string, XmlElement> root = ReadObject(
                    tree.DocumentElement,
                    new string[] { "format", "schemaVersion", "device", "name", "settings" },
                    null);
                if (!String.Equals(ReadString(root["format"]), Format, StringComparison.Ordinal) ||
                    !String.Equals(ReadString(root["device"]), Device, StringComparison.Ordinal) ||
                    ReadInteger(root["schemaVersion"]) != SchemaVersion)
                {
                    throw new FormatException("此文件不是支持的 PulseDrive F87 Pro 配置档版本。");
                }

                Dictionary<string, XmlElement> settings = ReadObject(
                    root["settings"],
                    new string[] {
                        "effectId", "brightness", "speed", "spectrumMode",
                        "sleepMinutes", "debounceMilliseconds"
                    },
                    new string[] { "color" });
                F87RgbColor color = null;
                XmlElement colorElement;
                if (settings.TryGetValue("color", out colorElement) &&
                    colorElement.GetAttribute("type") != "null")
                {
                    Dictionary<string, XmlElement> components = ReadObject(
                        colorElement,
                        new string[] { "r", "g", "b" },
                        null);
                    color = new F87RgbColor(
                        ReadByte(components["r"]),
                        ReadByte(components["g"]),
                        ReadByte(components["b"]));
                }
                else if (colorElement != null)
                {
                    RequireType(colorElement, "null", false);
                    if (colorElement.InnerText.Length != 0)
                    {
                        throw new FormatException("配置档颜色字段无效。");
                    }
                }

                return new F87Profile(
                    ReadString(root["name"]),
                    new F87ProfileSettings(
                        ReadInteger(settings["effectId"]),
                        ReadInteger(settings["brightness"]),
                        ReadInteger(settings["speed"]),
                        ReadBoolean(settings["spectrumMode"]),
                        ReadSleepMinutes(settings["sleepMinutes"]),
                        ReadInteger(settings["debounceMilliseconds"]),
                        color));
            }
            catch (XmlException error)
            {
                throw new FormatException("配置档 JSON 格式无效。", error);
            }
            catch (SerializationException error)
            {
                throw new FormatException("配置档 JSON 格式无效。", error);
            }
            catch (ArgumentException error)
            {
                throw new FormatException("配置档参数无效。", error);
            }
        }

        private static decimal ReadSleepMinutes(XmlElement element)
        {
            if (element.GetAttribute("type") == "number" && element.InnerText == "1.5")
                return 1.5m;
            return ReadInteger(element);
        }

        public static F87Profile ReadFile(string path)
        {
            byte[] bytes = new byte[MaximumDocumentBytes + 1];
            int count = 0;
            using (FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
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
                throw new FormatException("配置档超过 16 KiB 大小限制。");
            }
            int offset = count >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF ? 3 : 0;
            try
            {
                return Deserialize(StrictUtf8.GetString(bytes, offset, count - offset));
            }
            catch (DecoderFallbackException error)
            {
                throw new FormatException("配置档必须使用 UTF-8 编码。", error);
            }
        }

        public static void WriteFile(string path, F87Profile profile)
        {
            string contents = Serialize(profile);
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

        private static Dictionary<string, XmlElement> ReadObject(
            XmlElement element,
            string[] required,
            string[] optional)
        {
            RequireType(element, "object", true);
            HashSet<string> allowed = new HashSet<string>(required, StringComparer.Ordinal);
            if (optional != null)
            {
                allowed.UnionWith(optional);
            }
            Dictionary<string, XmlElement> result =
                new Dictionary<string, XmlElement>(StringComparer.Ordinal);
            foreach (XmlNode node in element.ChildNodes)
            {
                XmlElement member = node as XmlElement;
                if (member == null ||
                    member.NamespaceURI.Length != 0 ||
                    !allowed.Contains(member.Name) ||
                    result.ContainsKey(member.Name))
                {
                    throw new FormatException("配置档包含未知、重复或无效的字段。");
                }
                result.Add(member.Name, member);
            }
            foreach (string name in required)
            {
                if (!result.ContainsKey(name))
                {
                    throw new FormatException("配置档缺少必要字段：" + name + "。");
                }
            }
            return result;
        }

        private static void RequireType(XmlElement element, string type, bool allowChildren)
        {
            if (element == null ||
                element.Attributes.Count != 1 ||
                element.GetAttribute("type") != type ||
                (!allowChildren && element.SelectSingleNode("*") != null))
            {
                throw new FormatException("配置档字段类型无效。");
            }
        }

        private static string ReadString(XmlElement element)
        {
            RequireType(element, "string", false);
            return element.InnerText;
        }

        private static int ReadInteger(XmlElement element)
        {
            RequireType(element, "number", false);
            int value;
            if (!Int32.TryParse(
                element.InnerText,
                NumberStyles.AllowLeadingSign,
                CultureInfo.InvariantCulture,
                out value))
            {
                throw new FormatException("配置档数字字段必须是有效整数。");
            }
            return value;
        }

        private static byte ReadByte(XmlElement element)
        {
            int value = ReadInteger(element);
            if (value < Byte.MinValue || value > Byte.MaxValue)
            {
                throw new FormatException("RGB 颜色分量必须在 0 至 255 之间。");
            }
            return (byte)value;
        }

        private static bool ReadBoolean(XmlElement element)
        {
            RequireType(element, "boolean", false);
            if (element.InnerText != "true" && element.InnerText != "false")
            {
                throw new FormatException("配置档布尔字段无效。");
            }
            return element.InnerText == "true";
        }

        private static void ValidateJsonDocument(string json)
        {
            JsonSyntaxValidator validator = new JsonSyntaxValidator(json);
            validator.Validate();
        }

        private sealed class JsonSyntaxValidator
        {
            private readonly string _text;
            private int _position;

            public JsonSyntaxValidator(string text)
            {
                _text = text;
            }

            public void Validate()
            {
                SkipWhitespace();
                ParseValue(0);
                SkipWhitespace();
                if (_position != _text.Length)
                {
                    throw new FormatException("配置档 JSON 文档后包含多余内容。");
                }
            }

            private void ParseValue(int depth)
            {
                if (_position >= _text.Length)
                {
                    Fail();
                }

                char current = _text[_position];
                if (current == '{')
                {
                    ParseObject(depth + 1);
                }
                else if (current == '[')
                {
                    ParseArray(depth + 1);
                }
                else if (current == '"')
                {
                    ParseString();
                }
                else if (current == 't')
                {
                    ParseLiteral("true");
                }
                else if (current == 'f')
                {
                    ParseLiteral("false");
                }
                else if (current == 'n')
                {
                    ParseLiteral("null");
                }
                else if (current == '-' || IsDigit(current))
                {
                    ParseNumber();
                }
                else
                {
                    Fail();
                }
            }

            private void ParseObject(int depth)
            {
                EnsureDepth(depth);
                _position++;
                SkipWhitespace();
                if (Consume('}'))
                {
                    return;
                }

                while (true)
                {
                    if (_position >= _text.Length || _text[_position] != '"')
                    {
                        Fail();
                    }
                    ParseString();
                    SkipWhitespace();
                    Require(':');
                    SkipWhitespace();
                    ParseValue(depth);
                    SkipWhitespace();
                    if (Consume('}'))
                    {
                        return;
                    }
                    Require(',');
                    SkipWhitespace();
                }
            }

            private void ParseArray(int depth)
            {
                EnsureDepth(depth);
                _position++;
                SkipWhitespace();
                if (Consume(']'))
                {
                    return;
                }

                while (true)
                {
                    ParseValue(depth);
                    SkipWhitespace();
                    if (Consume(']'))
                    {
                        return;
                    }
                    Require(',');
                    SkipWhitespace();
                }
            }

            private void ParseString()
            {
                Require('"');
                while (_position < _text.Length)
                {
                    char current = _text[_position++];
                    if (current == '"')
                    {
                        return;
                    }
                    if (current < 0x20)
                    {
                        Fail();
                    }
                    if (current != '\\')
                    {
                        continue;
                    }

                    if (_position >= _text.Length)
                    {
                        Fail();
                    }
                    char escape = _text[_position++];
                    if (escape == '"' || escape == '\\' || escape == '/' ||
                        escape == 'b' || escape == 'f' || escape == 'n' ||
                        escape == 'r' || escape == 't')
                    {
                        continue;
                    }
                    if (escape != 'u' || _position + 4 > _text.Length)
                    {
                        Fail();
                    }
                    for (int index = 0; index < 4; index++)
                    {
                        if (!IsHexDigit(_text[_position++]))
                        {
                            Fail();
                        }
                    }
                }
                Fail();
            }

            private void ParseNumber()
            {
                Consume('-');
                if (_position >= _text.Length)
                {
                    Fail();
                }
                if (_text[_position] == '0')
                {
                    _position++;
                    if (_position < _text.Length && IsDigit(_text[_position]))
                    {
                        Fail();
                    }
                }
                else
                {
                    if (!IsNonZeroDigit(_text[_position]))
                    {
                        Fail();
                    }
                    while (_position < _text.Length && IsDigit(_text[_position]))
                    {
                        _position++;
                    }
                }

                if (Consume('.'))
                {
                    int fractionStart = _position;
                    while (_position < _text.Length && IsDigit(_text[_position]))
                    {
                        _position++;
                    }
                    if (fractionStart == _position)
                    {
                        Fail();
                    }
                }
                if (_position < _text.Length &&
                    (_text[_position] == 'e' || _text[_position] == 'E'))
                {
                    _position++;
                    if (_position < _text.Length &&
                        (_text[_position] == '+' || _text[_position] == '-'))
                    {
                        _position++;
                    }
                    int exponentStart = _position;
                    while (_position < _text.Length && IsDigit(_text[_position]))
                    {
                        _position++;
                    }
                    if (exponentStart == _position)
                    {
                        Fail();
                    }
                }
            }

            private void ParseLiteral(string literal)
            {
                if (_position + literal.Length > _text.Length ||
                    String.CompareOrdinal(_text, _position, literal, 0, literal.Length) != 0)
                {
                    Fail();
                }
                _position += literal.Length;
            }

            private void SkipWhitespace()
            {
                while (_position < _text.Length)
                {
                    char current = _text[_position];
                    if (current != ' ' && current != '\t' && current != '\r' && current != '\n')
                    {
                        return;
                    }
                    _position++;
                }
            }

            private bool Consume(char expected)
            {
                if (_position < _text.Length && _text[_position] == expected)
                {
                    _position++;
                    return true;
                }
                return false;
            }

            private void Require(char expected)
            {
                if (!Consume(expected))
                {
                    Fail();
                }
            }

            private static bool IsDigit(char value)
            {
                return value >= '0' && value <= '9';
            }

            private static bool IsNonZeroDigit(char value)
            {
                return value >= '1' && value <= '9';
            }

            private static bool IsHexDigit(char value)
            {
                return IsDigit(value) ||
                    (value >= 'a' && value <= 'f') ||
                    (value >= 'A' && value <= 'F');
            }

            private static void EnsureDepth(int depth)
            {
                if (depth > 5)
                {
                    throw new FormatException("配置档 JSON 嵌套超过深度限制。");
                }
            }

            private static void Fail()
            {
                throw new FormatException("配置档 JSON 语法无效。");
            }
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
            [DataMember(Name = "settings", Order = 4)]
            public SettingsData Settings;
        }

        [DataContract]
        private sealed class SettingsData
        {
            [DataMember(Name = "effectId", Order = 0)]
            public int EffectId;
            [DataMember(Name = "brightness", Order = 1)]
            public int Brightness;
            [DataMember(Name = "speed", Order = 2)]
            public int Speed;
            [DataMember(Name = "spectrumMode", Order = 3)]
            public bool SpectrumMode;
            [DataMember(Name = "sleepMinutes", Order = 4)]
            public decimal SleepMinutes;
            [DataMember(Name = "debounceMilliseconds", Order = 5)]
            public int DebounceMilliseconds;
            [DataMember(Name = "color", Order = 6, EmitDefaultValue = false)]
            public ColorData Color;
        }

        [DataContract]
        private sealed class ColorData
        {
            [DataMember(Name = "r", Order = 0)]
            public int Red;
            [DataMember(Name = "g", Order = 1)]
            public int Green;
            [DataMember(Name = "b", Order = 2)]
            public int Blue;
        }
    }
}
