using System;
using System.Collections.Generic;
using PulseDrive.Core.Protocols.Atk;

namespace PulseDrive.Core.Tests
{
    internal static class AtkMouseDpiCodecTests
    {
        internal static void Run(Action<bool, string> assert)
        {
            if (assert == null)
            {
                throw new ArgumentNullException("assert");
            }

            OfficialExamplesMatchEncodedSlots(assert);
            SupportedValuesRoundTrip(assert);
            UnsupportedValuesAreRejected(assert);
            DecoderRejectsInvalidAndNoncanonicalSlots(assert);
            BlockValidationChecksBothStages(assert);
            IndependentAxesMatchOfficialExamples(assert);
        }

        private static void OfficialExamplesMatchEncodedSlots(Action<bool, string> assert)
        {
            AssertEncoded(
                200,
                new byte[] { 4, 4, 0x00, 0x4D },
                assert,
                "ATK DPI encodes the 200 DPI lower bound using the official jX code.");
            AssertEncoded(
                10000,
                new byte[] { 235, 235, 0x00, 0x7F },
                assert,
                "ATK DPI encodes 10000 DPI using the official jX code.");
            AssertEncoded(
                10100,
                new byte[] { 118, 118, 0x22, 0x47 },
                assert,
                "ATK DPI uses the official doubled encoding above 10000 DPI.");
            AssertEncoded(
                18000,
                new byte[] { 211, 211, 0x22, 0x8D },
                assert,
                "ATK DPI encodes the 18000 DPI upper bound.");
        }

        private static void IndependentAxesMatchOfficialExamples(Action<bool, string> assert)
        {
            // Auxiliary-DIRXzF2Z.js, SHA256 EB22C5E8...D9317AE2, exported e/x.
            byte[][] fixtures =
            {
                new byte[] { 0x12, 0x25, 0, 0x1E },
                new byte[] { 0x76, 0x25, 0x02, 0xB8 },
                new byte[] { 0x12, 0xD3, 0x20, 0x50 },
                new byte[] { 0x76, 0xD3, 0x22, 0xEA }
            };
            int[] xs = { 800, 10100, 800, 10100 };
            int[] ys = { 1600, 1600, 18000, 18000 };
            for (int index = 0; index < fixtures.Length; index++)
            {
                byte[] raw;
                int xDpi, yDpi;
                assert(DragonflyR1SeMouseDpiCodec.TryEncodeAxes(xs[index], ys[index], out raw) &&
                    BytesEqual(raw, fixtures[index]),
                    "DPI axes use the official independent X bit 1 and Y bit 5.");
                assert(DragonflyR1SeMouseDpiCodec.TryDecodeAxes(fixtures[index], out xDpi, out yDpi) &&
                    xDpi == xs[index] && yDpi == ys[index],
                    "Fixed official DPI axis examples decode independently.");
            }
            int x, y;
            assert(!DragonflyR1SeMouseDpiCodec.TryDecodeAxes(
                new byte[] { 0x76, 0x76, 0x24, 0x45 }, out x, out y),
                "The historical wrong 0x24 double flag is rejected instead of canonicalized.");
            assert(DragonflyR1SeMouseDpiCodec.HasValidStageChecksum(
                new byte[] { 7, 7, 0, 0x47 }),
                "An unknown sensor code can remain a checksum-valid raw observation.");
        }

        private static void SupportedValuesRoundTrip(Action<bool, string> assert)
        {
            IList<int> values = DragonflyR1SeMouseDpiCodec.SupportedDpiValues();
            assert(values.Count == 277,
                "ATK DPI exposes only official R1 SE and R1 SE+ values within 200..18000 DPI.");
            assert(values[0] == DragonflyR1SeMouseDpiCodec.MinimumDpi &&
                   values[values.Count - 1] == DragonflyR1SeMouseDpiCodec.MaximumDpi,
                "ATK DPI supported values include both official bounds.");

            int previous = 0;
            for (int index = 0; index < values.Count; index++)
            {
                int dpi = values[index];
                assert(dpi > previous,
                    "ATK DPI supported values are unique and sorted.");
                previous = dpi;

                byte[] rawStage;
                int decodedDpi = 0;
                assert(
                    DragonflyR1SeMouseDpiCodec.TryEncodeStage(dpi, out rawStage) &&
                    DragonflyR1SeMouseDpiCodec.TryDecodeStage(rawStage, out decodedDpi) &&
                    decodedDpi == dpi,
                    "Every ATK supported DPI value round-trips through the official codec.");
            }
        }

        private static void UnsupportedValuesAreRejected(Action<bool, string> assert)
        {
            int[] unsupported =
            {
                0,
                50,
                150,
                199,
                201,
                10050,
                10051,
                10150,
                17950,
                18001,
                18050,
                20000
            };

            for (int index = 0; index < unsupported.Length; index++)
            {
                byte[] rawStage;
                assert(
                    !DragonflyR1SeMouseDpiCodec.TryEncodeStage(unsupported[index], out rawStage) &&
                    rawStage == null,
                    "ATK DPI rejects values outside the exact official UX/TX round-trip set.");
            }
        }

        private static void DecoderRejectsInvalidAndNoncanonicalSlots(Action<bool, string> assert)
        {
            int dpi;
            assert(!DragonflyR1SeMouseDpiCodec.TryDecodeStage(null, out dpi),
                "ATK DPI decoder rejects null.");
            assert(!DragonflyR1SeMouseDpiCodec.TryDecodeStage(new byte[3], out dpi),
                "ATK DPI decoder rejects a truncated stage.");
            assert(!DragonflyR1SeMouseDpiCodec.TryDecodeStage(new byte[5], out dpi),
                "ATK DPI decoder rejects an oversized stage.");

            byte[] valid;
            DragonflyR1SeMouseDpiCodec.TryEncodeStage(800, out valid);

            byte[] badChecksum = (byte[])valid.Clone();
            badChecksum[3] ^= 1;
            assert(!DragonflyR1SeMouseDpiCodec.TryDecodeStage(badChecksum, out dpi),
                "ATK DPI decoder rejects a stage checksum other than 0x55.");

            byte[] differentAxes = (byte[])valid.Clone();
            differentAxes[1]++;
            SetStageChecksum(differentAxes);
            assert(!DragonflyR1SeMouseDpiCodec.TryDecodeStage(differentAxes, out dpi),
                "ATK DPI decoder rejects stages whose x and y codes differ.");

            byte[] unknownCode = { 7, 7, 0x00, 0x47 };
            assert(!DragonflyR1SeMouseDpiCodec.TryDecodeStage(unknownCode, out dpi),
                "ATK DPI decoder rejects a valid-checksum code omitted from the official jX table.");

            byte[] noncanonicalFlags = (byte[])valid.Clone();
            noncanonicalFlags[2] = 0x04;
            SetStageChecksum(noncanonicalFlags);
            assert(!DragonflyR1SeMouseDpiCodec.TryDecodeStage(noncanonicalFlags, out dpi),
                "ATK DPI decoder rejects reserved flags that do not match official UX output.");

            byte[] invalidDoubleFlag = (byte[])valid.Clone();
            invalidDoubleFlag[2] = 0x24;
            SetStageChecksum(invalidDoubleFlag);
            assert(!DragonflyR1SeMouseDpiCodec.TryDecodeStage(invalidDoubleFlag, out dpi),
                "ATK DPI decoder rejects double flags for jX entries without double encoding.");
        }

        private static void BlockValidationChecksBothStages(Action<bool, string> assert)
        {
            byte[] first;
            byte[] second;
            DragonflyR1SeMouseDpiCodec.TryEncodeStage(400, out first);
            DragonflyR1SeMouseDpiCodec.TryEncodeStage(18000, out second);
            byte[] block = new byte[DragonflyR1SeMouseDpiCodec.BlockLength];
            Buffer.BlockCopy(first, 0, block, 0, first.Length);
            Buffer.BlockCopy(second, 0, block, first.Length, second.Length);

            assert(DragonflyR1SeMouseDpiCodec.TryValidateBlock(block),
                "ATK DPI accepts a valid two-stage EEPROM block.");
            assert(!DragonflyR1SeMouseDpiCodec.TryValidateBlock(null),
                "ATK DPI rejects a null EEPROM block.");
            assert(!DragonflyR1SeMouseDpiCodec.TryValidateBlock(new byte[7]),
                "ATK DPI rejects a malformed EEPROM block length.");

            block[DragonflyR1SeMouseDpiCodec.StageLength + 3] ^= 1;
            assert(!DragonflyR1SeMouseDpiCodec.TryValidateBlock(block),
                "ATK DPI rejects a block when either stage checksum is invalid.");
        }

        private static void AssertEncoded(
            int dpi,
            byte[] expected,
            Action<bool, string> assert,
            string message)
        {
            byte[] encoded;
            assert(DragonflyR1SeMouseDpiCodec.TryEncodeStage(dpi, out encoded) &&
                   BytesEqual(encoded, expected),
                message);
        }

        private static void SetStageChecksum(byte[] stage)
        {
            stage[3] = unchecked((byte)(
                0x55 - stage[0] - stage[1] - stage[2]));
        }

        private static bool BytesEqual(byte[] left, byte[] right)
        {
            if (left == null || right == null || left.Length != right.Length)
            {
                return false;
            }

            for (int index = 0; index < left.Length; index++)
            {
                if (left[index] != right[index])
                {
                    return false;
                }
            }

            return true;
        }
    }
}
