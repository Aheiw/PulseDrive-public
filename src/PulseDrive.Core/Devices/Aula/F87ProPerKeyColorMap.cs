using System;
using System.Collections.Generic;
using PulseDrive.Core.Protocols.Aula;

namespace PulseDrive.Core.Devices.Aula
{
    // OemDrv 91710C95..., 48E419..48E552. F87 GameRGBIndex=0,1,2.
    // Channel stride is 126 but the transmitted length is MatrixLen(128)*3.
    // Offline conversion only; trailing bytes retain the caller's baseline.
    public static class F87ProOfficialPerKeyColorCodec
    {
        public const int ChannelStride = 126;
        public const int PayloadLength = 384;

        public static byte[] CreateCandidate(
            byte[] current, IDictionary<int, F87RgbColor> changes)
        {
            if (current == null || current.Length != PayloadLength)
                throw new ArgumentException("A complete 384-byte color baseline is required.", "current");
            if (changes == null) throw new ArgumentNullException("changes");
            byte[] result = (byte[])current.Clone();
            foreach (KeyValuePair<int, F87RgbColor> change in changes)
            {
                if (change.Key < 0 || change.Key >= ChannelStride || change.Value == null)
                    throw new ArgumentException("Invalid official color index or value.", "changes");
                result[change.Key] = change.Value.Red;
                result[ChannelStride + change.Key] = change.Value.Green;
                result[ChannelStride * 2 + change.Key] = change.Value.Blue;
            }
            return result;
        }
    }

    public static class F87ProPerKeyColorMap
    {
        public static IDictionary<int, F87RgbColor> Create(F87RgbColor defaultColor)
        {
            if (defaultColor == null)
            {
                throw new ArgumentNullException("defaultColor");
            }

            Dictionary<int, F87RgbColor> colors =
                new Dictionary<int, F87RgbColor>(
                    F87ProWirelessControlCodec.MaximumLedIndex + 1);
            for (int index = 0;
                index <= F87ProWirelessControlCodec.MaximumLedIndex;
                index++)
            {
                colors.Add(index, defaultColor);
            }

            return colors;
        }

        public static void AssignKeys(
            IDictionary<int, F87RgbColor> colors,
            F87ProKeyboardLayout layout,
            IEnumerable<int> keyNumbers,
            F87RgbColor color)
        {
            if (colors == null)
            {
                throw new ArgumentNullException("colors");
            }
            if (layout == null)
            {
                throw new ArgumentNullException("layout");
            }
            if (keyNumbers == null)
            {
                throw new ArgumentNullException("keyNumbers");
            }
            if (color == null)
            {
                throw new ArgumentNullException("color");
            }

            ValidateCompleteMatrix(colors);
            Dictionary<int, F87ProKeyboardLayoutKey> keys =
                new Dictionary<int, F87ProKeyboardLayoutKey>();
            foreach (F87ProKeyboardLayoutKey key in layout.Keys)
            {
                keys.Add(key.KeyNumber, key);
            }

            List<int> ledIndices = new List<int>();
            foreach (int keyNumber in keyNumbers)
            {
                F87ProKeyboardLayoutKey key;
                if (!keys.TryGetValue(keyNumber, out key))
                {
                    throw new ArgumentOutOfRangeException(
                        "keyNumbers",
                        "A selected key is not in the official F87 layout.");
                }
                if (key.LedIndex < 0 ||
                    key.LedIndex > F87ProWirelessControlCodec.MaximumLedIndex)
                {
                    throw new ArgumentOutOfRangeException(
                        "layout",
                        "A selected key LED index is outside the writable color matrix.");
                }

                ledIndices.Add(key.LedIndex);
            }

            if (ledIndices.Count == 0)
            {
                throw new ArgumentException(
                    "At least one F87 key must be selected.",
                    "keyNumbers");
            }

            foreach (int ledIndex in ledIndices)
            {
                colors[ledIndex] = color;
            }
        }

        private static void ValidateCompleteMatrix(
            IDictionary<int, F87RgbColor> colors)
        {
            int expectedCount = F87ProWirelessControlCodec.MaximumLedIndex + 1;
            if (colors.Count != expectedCount)
            {
                throw new ArgumentException(
                    "The color map must contain every LED index from 0 through 125.",
                    "colors");
            }

            for (int index = 0; index < expectedCount; index++)
            {
                F87RgbColor current;
                if (!colors.TryGetValue(index, out current) || current == null)
                {
                    throw new ArgumentException(
                        "The color map must contain a non-null color for every LED index.",
                        "colors");
                }
            }
        }
    }
}
