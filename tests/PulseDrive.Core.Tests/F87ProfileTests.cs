using System;
using System.IO;
using System.Text;
using PulseDrive.Core.Profiles;
using PulseDrive.Core.Protocols.Aula;

namespace PulseDrive.Core.Tests
{
    internal static class F87ProfileTests
    {
        public static void Run(Action<bool, string> assert)
        {
            F87Profile original = new F87Profile(
                "办公配置",
                new F87ProfileSettings(1, 4, 2, true, 15, 3, null));
            string json = F87ProfileCodec.Serialize(original);
            F87Profile restored = F87ProfileCodec.Deserialize(json);
            assert(restored.Name == original.Name, "F87 profile retains Unicode names.");
            assert(restored.Settings.EffectId == 1, "F87 profile retains effect.");
            assert(restored.Settings.Brightness == 4, "F87 profile retains brightness.");
            assert(restored.Settings.Speed == 2, "F87 profile retains speed.");
            assert(restored.Settings.SpectrumMode, "F87 profile retains spectrum mode.");
            assert(restored.Settings.SleepMinutes == 15, "F87 profile retains sleep timer.");
            F87Profile shortTimer = new F87Profile("90s", new F87ProfileSettings(1, 4, 2, true, 1.5m, 3, null));
            string shortJson = F87ProfileCodec.Serialize(shortTimer);
            assert(F87ProfileCodec.Deserialize(shortJson).Settings.SleepMinutes == 1.5m,
                "F87 profile retains the official 90-second timer.");
            RejectsJson(assert, shortJson.Replace("\"sleepMinutes\":1.5", "\"sleepMinutes\":2.5"),
                "Unsupported fractional minutes remain invalid.");
            RejectsJson(assert, shortJson.Replace("\"sleepMinutes\":1.5", "\"sleepMinutes\":\"1.5\""),
                "The 90-second timer must be a number.");
            assert(restored.Settings.DebounceMilliseconds == 3, "F87 profile retains debounce.");
            assert(restored.Settings.Color == null, "F87 spectrum profile has no invented palette.");
            assert(json.IndexOf("frames", StringComparison.OrdinalIgnoreCase) < 0,
                "F87 profile never exports raw report frames.");

            F87Profile renamed = original.Rename("游戏");
            F87Profile copy = original.Copy("副本");
            assert(original.Name == "办公配置", "F87 rename leaves the source immutable.");
            assert(renamed.Name == "游戏" && copy.Name == "副本",
                "F87 profiles support rename and copy.");
            assert(Object.ReferenceEquals(copy.Settings, original.Settings),
                "F87 copied settings can be shared because they are immutable.");

            F87Profile colorProfile = new F87Profile(
                "单色",
                new F87ProfileSettings(17, 0, 4, false, 0, 1, new F87RgbColor(0, 128, 255)));
            F87Profile colorRestored = F87ProfileCodec.Deserialize(F87ProfileCodec.Serialize(colorProfile));
            assert(colorRestored.Settings.Color.Red == 0 &&
                colorRestored.Settings.Color.Green == 128 &&
                colorRestored.Settings.Color.Blue == 255,
                "F87 single-color profile retains explicit RGB.");
            F87Profile disabled = new F87Profile(
                "关闭",
                new F87ProfileSettings(0, 0, 0, false, 60, 5, null));
            assert(F87ProfileCodec.Deserialize(F87ProfileCodec.Serialize(disabled)).Settings.EffectId == 0,
                "F87 disabled effect does not require a color.");

            Rejects(assert, delegate { new F87ProfileSettings(21, 4, 2, true, 15, 3, null); },
                "F87 profiles reject unreadable custom effect 21.");
            Rejects(assert, delegate { new F87ProfileSettings(6, 4, 2, true, 15, 3, null); },
                "F87 profiles reject unverified effect IDs.");
            Rejects(assert, delegate { new F87ProfileSettings(1, 5, 2, true, 15, 3, null); },
                "F87 profiles bound brightness.");
            Rejects(assert, delegate { new F87ProfileSettings(1, 4, 5, true, 15, 3, null); },
                "F87 profiles bound speed.");
            Rejects(assert, delegate { new F87ProfileSettings(1, 4, 2, true, 61, 3, null); },
                "F87 profiles bound sleep.");
            Rejects(assert, delegate { new F87ProfileSettings(1, 4, 2, true, 15, 0, null); },
                "F87 profiles bound debounce.");
            Rejects(assert, delegate { new F87ProfileSettings(1, 4, 2, false, 15, 3, null); },
                "F87 profiles require explicit single-color RGB.");
            Rejects(assert, delegate {
                new F87ProfileSettings(1, 4, 2, true, 15, 3, new F87RgbColor(1, 2, 3));
            }, "F87 spectrum profiles reject ambiguous unused RGB.");
            Rejects(assert, delegate { original.Rename(" leading"); }, "F87 profile names reject padded text.");
            Rejects(assert, delegate { original.Rename("bad\nname"); }, "F87 profile names reject control text.");
            Rejects(assert, delegate { original.Rename(new string('a', 65)); }, "F87 profile names are bounded.");
            Rejects(assert, delegate { original.Rename("\uD800"); }, "F87 profile names reject broken Unicode.");

            RejectsJson(assert, json.Replace("\"schemaVersion\":1", "\"schemaVersion\":2"),
                "F87 import rejects unknown schema.");
            RejectsJson(assert, json.Replace("pulsedrive-f87pro-profile", "official-aula-profile"),
                "F87 import rejects official-format claims.");
            RejectsJson(assert, json.Replace("aula-f87pro-24g", "aula-f87pro-usb"),
                "F87 import rejects another device mode.");
            RejectsJson(assert, json.Replace("\"effectId\":1", "\"effectId\":21"),
                "F87 import rejects custom effect IDs.");
            RejectsJson(assert, json.Replace("\"brightness\":4", "\"brightness\":\"4\""),
                "F87 import rejects string-to-integer coercion.");
            RejectsJson(assert, json.Replace("\"brightness\":4", "\"brightness\":4.0"),
                "F87 import rejects non-integer numeric syntax.");
            RejectsJson(assert, json.Replace("\"brightness\":4", "\"brightness\":2147483648"),
                "F87 import rejects integer overflow.");
            RejectsJson(assert, json.Replace("\"spectrumMode\":true", "\"spectrumMode\":\"true\""),
                "F87 import rejects string-to-boolean coercion.");
            RejectsJson(assert, json.Replace("\"speed\":2", "\"speed\":2,\"speed\":3"),
                "F87 import rejects duplicate nested members.");
            RejectsJson(assert, json.Replace("\"schemaVersion\":1", "\"schemaVersion\":1,\"schemaVersion\":1"),
                "F87 import rejects duplicate root members.");
            RejectsJson(assert, json.Replace("\"speed\":2,", ""),
                "F87 import rejects missing required members.");
            RejectsJson(assert, json.Replace("\"speed\":2", "\"speed\":2,\"spedd\":3"),
                "F87 import rejects unknown nested members.");
            RejectsJson(assert, json.Replace("\"schemaVersion\":1", "\"schemaVersion\":1,\"extra\":false"),
                "F87 import rejects unknown root members.");
            RejectsJson(assert, json.Replace("\"speed\":2", "\"speed\":[2]"),
                "F87 import rejects unexpected arrays.");
            RejectsJson(assert, json.Replace("\"settings\":{", "\"settings\":{\"__type\":\"ForeignType\","),
                "F87 import rejects JSON type metadata.");
            RejectsJson(assert, F87ProfileCodec.Serialize(colorProfile).Replace("\"r\":0", "\"r\":256"),
                "F87 import bounds color bytes.");
            RejectsJson(assert, F87ProfileCodec.Serialize(colorProfile).Replace("\"g\":128", "\"g\":128,\"g\":0"),
                "F87 import rejects duplicate color members.");
            RejectsJson(assert, json + "{}",
                "F87 import rejects trailing JSON documents.");
            RejectsJson(assert, "[]", "F87 import rejects root arrays.");
            RejectsJson(assert, new string(' ', F87ProfileCodec.MaximumDocumentBytes + 1),
                "F87 import bounds document character count.");
            RejectsJson(assert, new string('\u4E2D', F87ProfileCodec.MaximumDocumentBytes / 2),
                "F87 import bounds document UTF-8 byte count.");
            RejectsJson(assert, json.Substring(0, json.Length - 1),
                "F87 import rejects truncated JSON.");

            string directory = Path.Combine(Path.GetTempPath(), "PulseDrive-profile-test-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            string path = Path.Combine(directory, "profile.pdprofile");
            string bomPath = Path.Combine(directory, "bom.pdprofile");
            string invalidPath = Path.Combine(directory, "invalid.pdprofile");
            try
            {
                F87ProfileCodec.WriteFile(path, original);
                assert(F87ProfileCodec.ReadFile(path).Name == original.Name,
                    "F87 profile file round trip succeeds.");
                F87ProfileCodec.WriteFile(path, renamed);
                assert(F87ProfileCodec.ReadFile(path).Name == renamed.Name,
                    "F87 profile atomic replacement retains the new document.");
                File.WriteAllText(bomPath, json, new UTF8Encoding(true));
                assert(F87ProfileCodec.ReadFile(bomPath).Name == original.Name,
                    "F87 import accepts a UTF-8 BOM.");
                File.WriteAllBytes(invalidPath, new byte[] { 0xFF, 0xFE });
                Rejects(assert, delegate { F87ProfileCodec.ReadFile(invalidPath); },
                    "F87 import rejects invalid UTF-8 bytes.");
                File.WriteAllBytes(invalidPath, new byte[F87ProfileCodec.MaximumDocumentBytes + 1]);
                Rejects(assert, delegate { F87ProfileCodec.ReadFile(invalidPath); },
                    "F87 file import is bounded before decoding.");
                assert(Directory.GetFiles(directory, "*.tmp").Length == 0,
                    "F87 profile writes leave no temporary files.");
            }
            finally
            {
                File.Delete(path);
                File.Delete(bomPath);
                File.Delete(invalidPath);
                Directory.Delete(directory);
            }
        }

        private static void RejectsJson(Action<bool, string> assert, string json, string message)
        {
            bool rejected = false;
            try
            {
                F87ProfileCodec.Deserialize(json);
            }
            catch (FormatException)
            {
                rejected = true;
            }
            assert(rejected, message);
        }

        private static void Rejects(Action<bool, string> assert, Action operation, string message)
        {
            bool rejected = false;
            try
            {
                operation();
            }
            catch (ArgumentException)
            {
                rejected = true;
            }
            catch (FormatException)
            {
                rejected = true;
            }
            assert(rejected, message);
        }
    }
}
