using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace PulseDrive.Core.Protocols.Atk
{
    public static class DragonflyR1SeMouseDpiCodec
    {
        public const int MinimumDpi = 200;
        public const int MaximumDpi = 18000;
        public const int StageLength = 4;
        public const int BlockLength = 8;
        public const int StagesPerBlock = 2;

        private const int ChecksumTarget = 0x55;
        private const int DpiStep = 50;
        private const int MaximumLookupDpi = 10000;
        private const int FirstDoubledLookupDpi = 5050;
        private const int LastDoubledLookupDpi = 9000;

        // Auxiliary-DIRXzF2Z.js maps targets 50..10000 by 50 DPI, omitting these codes.
        private static readonly byte[] MissingDpiCodes =
        {
            7, 13, 20, 26, 33, 40, 46, 53, 60, 66,
            73, 80, 86, 93, 100, 106, 113, 120, 126, 133,
            140, 146, 153, 160, 166, 173, 180, 186, 193, 200,
            206, 213, 220, 226, 233
        };

        private static readonly byte[] DpiCodes = CreateDpiCodes();
        private static readonly IList<int> SupportedValues = CreateSupportedDpiValues();

        public static IList<int> SupportedDpiValues()
        {
            return SupportedValues;
        }

        public static bool TryEncodeStage(int dpi, out byte[] rawStage)
        {
            return TryEncodeAxes(dpi, dpi, out rawStage);
        }

        public static bool TryEncodeAxes(int xDpi, int yDpi, out byte[] rawStage)
        {
            rawStage = null;
            int xTarget, yTarget, xIndex, yIndex;
            bool xDoubled, yDoubled;
            if (!TryGetEncoding(xDpi, out xTarget, out xDoubled, out xIndex) ||
                !TryGetEncoding(yDpi, out yTarget, out yDoubled, out yIndex))
            {
                return false;
            }

            byte[] encoded = new byte[StageLength];
            encoded[0] = DpiCodes[xIndex];
            encoded[1] = DpiCodes[yIndex];
            encoded[2] = (byte)((xDoubled ? 0x02 : 0) | (yDoubled ? 0x20 : 0));
            encoded[3] = unchecked((byte)(
                ChecksumTarget - encoded[0] - encoded[1] - encoded[2]));
            rawStage = encoded;
            return true;
        }

        public static bool TryDecodeStage(byte[] rawStage, out int dpi)
        {
            dpi = 0;
            int xDpi, yDpi;
            if (!TryDecodeAxes(rawStage, out xDpi, out yDpi) || xDpi != yDpi)
            {
                return false;
            }

            dpi = xDpi;
            return true;
        }

        public static bool TryDecodeAxes(byte[] rawStage, out int xDpi, out int yDpi)
        {
            xDpi = 0;
            yDpi = 0;
            int xValue, yValue;
            if (!HasValidStageChecksum(rawStage) || (rawStage[2] & ~0x22) != 0 ||
                !TryDecodeAxis(rawStage[0], (rawStage[2] & 0x02) != 0, out xValue) ||
                !TryDecodeAxis(rawStage[1], (rawStage[2] & 0x20) != 0, out yValue))
            {
                return false;
            }

            byte[] canonical;
            if (!TryEncodeAxes(xValue, yValue, out canonical) || !BytesEqual(rawStage, canonical))
                return false;
            xDpi = xValue;
            yDpi = yValue;
            return true;
        }

        public static bool HasValidStageChecksum(byte[] rawStage)
        {
            return rawStage != null && rawStage.Length == StageLength &&
                ((rawStage[0] + rawStage[1] + rawStage[2] + rawStage[3]) & 0xFF) == ChecksumTarget;
        }

        public static bool TryValidateBlock(byte[] block)
        {
            if (block == null || block.Length != BlockLength)
            {
                return false;
            }

            int xDpi, yDpi;
            return TryDecodeAxes(CopyStage(block, 0), out xDpi, out yDpi) &&
                   TryDecodeAxes(CopyStage(block, StageLength), out xDpi, out yDpi);
        }

        private static bool TryDecodeAxis(byte code, bool doubled, out int dpi)
        {
            dpi = 0;
            int codeIndex = FindCodeIndex(code);
            if (codeIndex < 0)
            {
                return false;
            }

            int target = DpiStep * (codeIndex + 1);
            if (doubled)
            {
                if (!HasDoubleEncoding(target))
                {
                    return false;
                }
                target *= 2;
            }

            if (target < MinimumDpi || target > MaximumDpi)
            {
                return false;
            }

            dpi = target;
            return true;
        }

        private static bool TryGetEncoding(
            int dpi,
            out int target,
            out bool doubled,
            out int codeIndex)
        {
            target = dpi;
            doubled = false;
            codeIndex = -1;

            if (dpi < MinimumDpi || dpi > MaximumDpi)
            {
                return false;
            }

            if (dpi > MaximumLookupDpi)
            {
                if ((dpi % 100) != 0)
                {
                    return false;
                }

                target = dpi / 2;
                doubled = true;
                if (!HasDoubleEncoding(target))
                {
                    return false;
                }
            }

            if ((target % DpiStep) != 0 ||
                target < DpiStep ||
                target > MaximumLookupDpi)
            {
                return false;
            }

            codeIndex = (target / DpiStep) - 1;
            return codeIndex >= 0 && codeIndex < DpiCodes.Length;
        }

        private static bool HasDoubleEncoding(int target)
        {
            return target >= FirstDoubledLookupDpi &&
                   target <= LastDoubledLookupDpi &&
                   (target % DpiStep) == 0;
        }

        private static byte[] CreateDpiCodes()
        {
            List<byte> codes = new List<byte>(200);
            int missingIndex = 0;
            for (int code = 1; code <= 235; code++)
            {
                if (missingIndex < MissingDpiCodes.Length &&
                    MissingDpiCodes[missingIndex] == code)
                {
                    missingIndex++;
                    continue;
                }

                codes.Add((byte)code);
            }

            if (codes.Count != 200 || missingIndex != MissingDpiCodes.Length)
            {
                throw new InvalidOperationException("The official DPI lookup table is inconsistent.");
            }

            return codes.ToArray();
        }

        private static IList<int> CreateSupportedDpiValues()
        {
            List<int> values = new List<int>(277);
            for (int index = 0; index < DpiCodes.Length; index++)
            {
                int target = DpiStep * (index + 1);
                if (target >= MinimumDpi)
                {
                    values.Add(target);
                }

                if (HasDoubleEncoding(target))
                {
                    values.Add(target * 2);
                }
            }

            values.Sort();
            return new ReadOnlyCollection<int>(values);
        }

        private static int FindCodeIndex(byte code)
        {
            for (int index = 0; index < DpiCodes.Length; index++)
            {
                if (DpiCodes[index] == code)
                {
                    return index;
                }
            }

            return -1;
        }

        private static byte[] CopyStage(byte[] block, int offset)
        {
            byte[] stage = new byte[StageLength];
            Buffer.BlockCopy(block, offset, stage, 0, StageLength);
            return stage;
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
