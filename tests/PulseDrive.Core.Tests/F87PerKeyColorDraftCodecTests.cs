using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using PulseDrive.Core.Devices.Aula;
using PulseDrive.Core.Profiles;
using PulseDrive.Core.Protocols.Aula;

namespace PulseDrive.Core.Tests
{
    internal static class F87PerKeyColorDraftCodecTests
    {
        public static void Run(Action<bool, string> assert)
        {
            VerifyOfficialPlanarColors(assert);
            IDictionary<int, F87RgbColor> colors = CreateColors();
            F87PerKeyColorDraft draft = new F87PerKeyColorDraft(colors);
            string encoded = F87PerKeyColorDraftCodec.Serialize(draft);
            F87PerKeyColorDraft decoded =
                F87PerKeyColorDraftCodec.Deserialize(encoded);
            IDictionary<int, F87RgbColor> decodedColors = decoded.CopyColors();

            assert(
                decodedColors.Count == F87PerKeyColorDraft.LedCount,
                "F87 color draft round-trips all 126 LED indices.");
            for (int index = 0; index < F87PerKeyColorDraft.LedCount; index++)
            {
                assert(
                    decodedColors[index].Red == colors[index].Red &&
                    decodedColors[index].Green == colors[index].Green &&
                    decodedColors[index].Blue == colors[index].Blue,
                    "F87 color draft preserves RGB values at every index.");
            }
            assert(
                encoded.StartsWith(
                    "PULSEDRIVE-F87-PER-KEY-RGB-DRAFT-V1\n",
                    StringComparison.Ordinal),
                "F87 color draft uses an explicit PulseDrive-private version header.");
            assert(
                Encoding.UTF8.GetByteCount(encoded) <=
                    F87PerKeyColorDraftCodec.MaximumFileBytes,
                "F87 color draft serialization stays within its file-size limit.");

            IDictionary<int, F87RgbColor> copy = decoded.CopyColors();
            copy[0] = new F87RgbColor(0, 0, 0);
            assert(
                decoded.CopyColors()[0].Red != 0 ||
                    decoded.CopyColors()[0].Green != 0 ||
                    decoded.CopyColors()[0].Blue != 0,
                "F87 color draft returns a detached color-map copy.");

            IDictionary<int, F87RgbColor> missing = CreateColors();
            missing.Remove(125);
            Throws<ArgumentException>(
                delegate { new F87PerKeyColorDraft(missing); },
                "a color draft rejects a missing LED index");

            IDictionary<int, F87RgbColor> extra = CreateColors();
            extra.Add(126, new F87RgbColor(1, 2, 3));
            Throws<ArgumentException>(
                delegate { new F87PerKeyColorDraft(extra); },
                "a color draft rejects an out-of-range extra LED index");

            IDictionary<int, F87RgbColor> nullColor = CreateColors();
            nullColor[12] = null;
            Throws<ArgumentException>(
                delegate { new F87PerKeyColorDraft(nullColor); },
                "a color draft rejects a null color value");

            Throws<FormatException>(
                delegate
                {
                    F87PerKeyColorDraftCodec.Deserialize(
                        encoded.Replace(
                            "001=#",
                            "000=#"));
                },
                "a color draft rejects duplicate or out-of-order indices");
            Throws<FormatException>(
                delegate
                {
                    F87PerKeyColorDraftCodec.Deserialize(
                        encoded.Replace(
                            "001=#",
                            "001=XX"));
                },
                "a color draft rejects malformed RGB records");
            Throws<FormatException>(
                delegate
                {
                    F87PerKeyColorDraftCodec.Deserialize(
                        encoded.Replace(
                            "PULSEDRIVE-F87-PER-KEY-RGB-DRAFT-V1",
                            "AULA-F87-RGB"));
                },
                "a color draft rejects unknown formats and versions");
            Throws<FormatException>(
                delegate
                {
                    F87PerKeyColorDraftCodec.Deserialize(
                        encoded.Substring(0, encoded.Length - 12));
                },
                "a color draft rejects missing records");
            Throws<FormatException>(
                delegate
                {
                    F87PerKeyColorDraftCodec.Deserialize(
                        "\uFEFF" + encoded);
                },
                "a color draft rejects a Unicode byte-order mark");
            Throws<FormatException>(
                delegate
                {
                    F87PerKeyColorDraftCodec.Deserialize(
                        encoded.Replace("\n", "\r"));
                },
                "a color draft rejects bare carriage-return line endings");
            Throws<FormatException>(
                delegate
                {
                    F87PerKeyColorDraftCodec.Deserialize(
                        new String(' ', F87PerKeyColorDraftCodec.MaximumFileBytes + 1));
                },
                "a color draft rejects content beyond the size limit");
            Throws<FormatException>(
                delegate
                {
                    F87PerKeyColorDraftCodec.Deserialize(
                        encoded.Substring(0, encoded.Length - 1) + "\uD800\n");
                },
                "a color draft rejects malformed Unicode input");

            string root = Path.Combine(
                Path.GetTempPath(),
                "PulseDrive-F87-Rgb-Draft-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            try
            {
                string path = Path.Combine(root, "colors.pdrgb");
                F87PerKeyColorDraftCodec.WriteFile(path, draft);
                F87PerKeyColorDraft fromFile =
                    F87PerKeyColorDraftCodec.ReadFile(path);
                assert(
                    F87PerKeyColorDraftCodec.Serialize(fromFile) == encoded,
                    "F87 color draft file round-trips using strict UTF-8.");

                F87PerKeyColorDraftCodec.WriteFile(
                    path,
                    new F87PerKeyColorDraft(CreateSolidColors(7, 8, 9)));
                F87PerKeyColorDraft overwritten =
                    F87PerKeyColorDraftCodec.ReadFile(path);
                assert(
                    overwritten.CopyColors()[125].Red == 7 &&
                    overwritten.CopyColors()[125].Green == 8 &&
                    overwritten.CopyColors()[125].Blue == 9,
                    "F87 color draft save atomically replaces an existing file.");
                assert(
                    Directory.GetFiles(root, ".pdrgb-*.tmp").Length == 0,
                    "F87 color draft save leaves no temporary files.");

                string oversizedPath = Path.Combine(root, "oversized.pdrgb");
                File.WriteAllBytes(
                    oversizedPath,
                    new byte[F87PerKeyColorDraftCodec.MaximumFileBytes + 1]);
                Throws<FormatException>(
                    delegate { F87PerKeyColorDraftCodec.ReadFile(oversizedPath); },
                    "F87 color draft file loading enforces the byte-size limit.");

                string invalidUtf8Path = Path.Combine(root, "invalid-utf8.pdrgb");
                File.WriteAllBytes(invalidUtf8Path, new byte[] { 0xC3, 0x28 });
                Throws<FormatException>(
                    delegate { F87PerKeyColorDraftCodec.ReadFile(invalidUtf8Path); },
                    "F87 color draft file loading rejects invalid UTF-8.");
            }
            finally
            {
                Directory.Delete(root, true);
            }
        }

        private static void VerifyOfficialPlanarColors(Action<bool, string> assert)
        {
            byte[] baseline = new byte[384];
            for (int i = 0; i < baseline.Length; i++) baseline[i] = (byte)(i % 251);
            byte[] next = F87ProOfficialPerKeyColorCodec.CreateCandidate(baseline,
                new Dictionary<int, F87RgbColor> { { 9, new F87RgbColor(0x12, 0x34, 0x56) } });
            assert(next[9] == 0x12 && next[135] == 0x34 && next[261] == 0x56,
                "Official per-key colors use three 126-byte planes, not the 0A palette.");
            bool preserved = true;
            for (int i = 0; i < next.Length; i++)
                if (i != 9 && i != 135 && i != 261 && next[i] != baseline[i]) preserved = false;
            assert(preserved && baseline[9] == 9,
                "A color edit preserves every other index and all six trailing bytes.");
            byte[] read = F87ProWiredFeatureCodec.ToWindowsFeatureReport(
                F87ProWiredFeatureCodec.CreateReadFrame(
                    F87ProWiredFeatureCommand.GetKeyColors, 0, 384, 0));
            assert(BitConverter.ToString(read, 0, 8) == "06-86-00-00-01-00-80-01",
                "Official per-key read request uses 86 and MatrixLen*3, with Windows Report ID06.");
            byte[] write = F87ProWiredFeatureCodec.ToWindowsFeatureReport(
                F87ProWiredFeatureCodec.CreateWriteFrames(
                    F87ProWiredFeatureCommand.SetKeyColors, 0, baseline, next)[0]);
            assert(BitConverter.ToString(write, 0, 8) == "06-06-00-00-01-00-80-01" &&
                write[17] == 0x12 && write[143] == 0x34 && write[269] == 0x56,
                "Official per-key setter uses command06 and literal planar offsets.");
            byte[] invalid = (byte[])next.Clone();
            invalid[383] ^= 1;
            Throws<ArgumentException>(delegate
            {
                F87ProWiredFeatureCodec.CreateWriteFrames(
                    F87ProWiredFeatureCommand.SetKeyColors, 0, baseline, invalid);
            }, "Unknown color tail bytes cannot be rewritten.");
            Throws<ArgumentException>(delegate
            {
                F87ProOfficialPerKeyColorCodec.CreateCandidate(new byte[378],
                    new Dictionary<int, F87RgbColor>());
            }, "Official color payload is not shortened to the channel stride.");
        }

        private static IDictionary<int, F87RgbColor> CreateColors()
        {
            Dictionary<int, F87RgbColor> colors =
                new Dictionary<int, F87RgbColor>(F87PerKeyColorDraft.LedCount);
            for (int index = 0; index < F87PerKeyColorDraft.LedCount; index++)
            {
                colors.Add(
                    index,
                    new F87RgbColor(
                        (byte)index,
                        (byte)(255 - index),
                        (byte)(index * 2)));
            }
            return colors;
        }

        private static IDictionary<int, F87RgbColor> CreateSolidColors(
            byte red,
            byte green,
            byte blue)
        {
            Dictionary<int, F87RgbColor> colors =
                new Dictionary<int, F87RgbColor>(F87PerKeyColorDraft.LedCount);
            for (int index = 0; index < F87PerKeyColorDraft.LedCount; index++)
            {
                colors.Add(index, new F87RgbColor(red, green, blue));
            }
            return colors;
        }

        private static void Throws<TException>(Action action, string message)
            where TException : Exception
        {
            try
            {
                action();
            }
            catch (TException)
            {
                return;
            }
            throw new InvalidOperationException(
                "Assertion failed: " + message);
        }
    }
}
