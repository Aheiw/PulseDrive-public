using System;
using System.Collections.Generic;

namespace PulseDrive.Core.Protocols.Aula
{
    public sealed class F87RgbColor
    {
        public F87RgbColor(byte red, byte green, byte blue)
        {
            Red = red;
            Green = green;
            Blue = blue;
        }

        public byte Red { get; private set; }
        public byte Green { get; private set; }
        public byte Blue { get; private set; }
    }

    public sealed class F87ProWirelessConfiguration
    {
        private readonly byte[][] _frames;

        internal F87ProWirelessConfiguration(byte[][] frames)
        {
            _frames = CloneFrames(frames);
            EffectId = _frames[0][15];
            DebounceMilliseconds = _frames[0][8] <= 4 ? _frames[0][8] + 1 : (int?)null;
            decimal minutes = _frames[1][15] / 2m;
            SleepMinutes = F87ProWirelessControlCodec.IsSupportedSleep(minutes) ? minutes : (decimal?)null;
            IsCustomMode = _frames[0][14] == 0x01;
            IsStandardLightingMode = _frames[0][14] == 0x00;

            int frameIndex;
            int offset;
            if (F87ProWirelessControlCodec.TryGetEffectLocation(EffectId, out frameIndex, out offset))
            {
                Brightness = _frames[frameIndex][offset] <= 4
                    ? _frames[frameIndex][offset]
                    : (int?)null;
                int speed = (_frames[frameIndex][offset + 1] >> 4) & 0x0F;
                Speed = speed <= 4 ? speed : (int?)null;
                int colorMode = _frames[frameIndex][offset + 1] & 0x0F;
                IsSpectrumMode = colorMode == 0x07
                    ? true
                    : colorMode == 0x00 ? false : (bool?)null;
            }
        }

        public int EffectId { get; private set; }
        public int? Brightness { get; private set; }
        public int? Speed { get; private set; }
        public bool? IsSpectrumMode { get; private set; }
        public decimal? SleepMinutes { get; private set; }
        public int? DebounceMilliseconds { get; private set; }
        public bool IsCustomMode { get; private set; }
        public bool IsStandardLightingMode { get; private set; }

        public IList<byte[]> CopyFrames()
        {
            List<byte[]> copy = new List<byte[]>(_frames.Length);
            for (int index = 0; index < _frames.Length; index++)
            {
                copy.Add((byte[])_frames[index].Clone());
            }
            return copy.AsReadOnly();
        }

        internal byte[][] CloneRawFrames()
        {
            return CloneFrames(_frames);
        }

        internal static byte[][] CloneFrames(IList<byte[]> frames)
        {
            byte[][] copy = new byte[frames.Count][];
            for (int index = 0; index < frames.Count; index++)
            {
                copy[index] = (byte[])frames[index].Clone();
            }
            return copy;
        }
    }

    public static class F87ProWirelessControlCodec
    {
        public const int ConfigurationFrameCount = 10;
        public const int ReportLength = 20;
        public const int MaximumLedIndex = 125;
        public const int CustomEffectId = 21;
        public const int PaletteFrameCount = 37;
        public const int PerKeyFrameCount = 28;

        private const byte ReportId = 0x13;
        private const byte ReadCommand = 0x44;
        private const byte WriteCommand = 0x04;
        private const byte PaletteCommand = 0x09;
        private const byte PerKeyCommand = 0x02;
        private const byte SaveCommand = 0x0A;
        private const byte ConfigurationSubcommand = 0x0A;
        private const byte PaletteSubcommand = 0x25;
        private const byte PerKeySubcommand = 0x1C;
        private const byte ConfirmSubcommand = 0x01;

        public static bool TryCreateConfiguration(
            IList<byte[]> frames,
            out F87ProWirelessConfiguration configuration)
        {
            configuration = null;
            byte[][] orderedFrames;
            if (!TryNormalizeFrames(frames, out orderedFrames))
            {
                return false;
            }

            configuration = new F87ProWirelessConfiguration(orderedFrames);
            return true;
        }

        public static bool FramesEqual(
            IList<byte[]> left,
            IList<byte[]> right,
            bool ignoreFirmwareTrailer)
        {
            byte[][] orderedLeft;
            byte[][] orderedRight;
            if (!TryNormalizeFrames(left, out orderedLeft) ||
                !TryNormalizeFrames(right, out orderedRight))
            {
                return false;
            }

            int count = ignoreFirmwareTrailer ? ConfigurationFrameCount - 1 : ConfigurationFrameCount;
            for (int frameIndex = 0; frameIndex < count; frameIndex++)
            {
                for (int byteIndex = 2; byteIndex < ReportLength - 1; byteIndex++)
                {
                    if (orderedLeft[frameIndex][byteIndex] != orderedRight[frameIndex][byteIndex])
                    {
                        return false;
                    }
                }
            }
            return true;
        }

        public static IList<byte[]> CreateEffectWriteFrames(
            IList<byte[]> configuration,
            int effectId,
            int brightness,
            int speed,
            bool spectrumMode)
        {
            ValidateConfiguration(configuration);
            ValidateEffect(effectId);
            if (brightness < 0 || brightness > 4)
            {
                throw new ArgumentOutOfRangeException("brightness");
            }
            if (speed < 0 || speed > 4)
            {
                throw new ArgumentOutOfRangeException("speed");
            }

            byte[][] frames = CreateWriteConfiguration(configuration);
            frames[0][14] = 0x00;
            frames[0][15] = (byte)effectId;
            if (effectId != 0)
            {
                frames[0][17] = (byte)(spectrumMode ? 0x01 : 0x03);
            }

            int frameIndex;
            int offset;
            if (TryGetEffectLocation(effectId, out frameIndex, out offset))
            {
                frames[frameIndex][offset] = (byte)brightness;
                frames[frameIndex][offset + 1] =
                    (byte)((speed << 4) | (spectrumMode ? 0x07 : 0x00));
            }

            RecalculateChecksums(frames);
            return AsReadOnly(frames);
        }

        public static bool IsSupportedSleep(decimal minutes)
        {
            // KB.ini SleepUI=90 corresponds to SleepHW=3. Other odd values are unknown.
            return minutes == 1.5m ||
                (minutes >= 0 && minutes <= 60 && minutes == Decimal.Truncate(minutes));
        }

        public static IList<byte[]> CreateSleepWriteFrames(
            IList<byte[]> configuration,
            decimal sleepMinutes)
        {
            ValidateConfiguration(configuration);
            if (!IsSupportedSleep(sleepMinutes))
            {
                throw new ArgumentOutOfRangeException("sleepMinutes");
            }

            byte[][] frames = CreateWriteConfiguration(configuration);
            frames[1][15] = (byte)(sleepMinutes * 2);
            RecalculateChecksums(frames);
            return AsReadOnly(frames);
        }

        public static IList<byte[]> CreateSettingsWriteFrames(
            IList<byte[]> configuration,
            int effectId,
            int brightness,
            int speed,
            bool spectrumMode,
            decimal sleepMinutes,
            int debounceMilliseconds)
        {
            if (!IsSupportedSleep(sleepMinutes))
            {
                throw new ArgumentOutOfRangeException("sleepMinutes");
            }
            if (debounceMilliseconds < 1 || debounceMilliseconds > 5)
            {
                throw new ArgumentOutOfRangeException("debounceMilliseconds");
            }

            byte[][] frames = F87ProWirelessConfiguration.CloneFrames(
                CreateEffectWriteFrames(configuration, effectId, brightness, speed, spectrumMode));
            frames[1][15] = (byte)(sleepMinutes * 2);
            frames[0][8] = (byte)(debounceMilliseconds - 1);
            RecalculateChecksums(frames);
            return AsReadOnly(frames);
        }

        public static IList<byte[]> CreateDebounceWriteFrames(
            IList<byte[]> configuration,
            int debounceMilliseconds)
        {
            ValidateConfiguration(configuration);
            if (debounceMilliseconds < 1 || debounceMilliseconds > 5)
            {
                throw new ArgumentOutOfRangeException("debounceMilliseconds");
            }

            byte[][] frames = CreateWriteConfiguration(configuration);
            frames[0][8] = (byte)(debounceMilliseconds - 1);
            RecalculateChecksums(frames);
            return AsReadOnly(frames);
        }

        public static IList<byte[]> CreateCustomModeWriteFrames(IList<byte[]> configuration)
        {
            ValidateConfiguration(configuration);
            byte[][] frames = CreateWriteConfiguration(configuration);
            frames[0][14] = 0x01;
            frames[0][15] = CustomEffectId;
            frames[0][17] = 0x01;
            RecalculateChecksums(frames);
            return AsReadOnly(frames);
        }

        public static IList<byte[]> CreatePaletteFrames(F87RgbColor color)
        {
            List<byte[]> frames = new List<byte[]>(PaletteFrameCount);
            for (int sequence = 0; sequence < PaletteFrameCount; sequence++)
            {
                byte[] payload = CreatePalettePayload(sequence, color);
                frames.Add(CreateFrame(PaletteCommand, PaletteSubcommand, sequence, payload));
            }
            return frames.AsReadOnly();
        }

        public static IList<byte[]> CreatePerKeyFrames(
            IDictionary<int, F87RgbColor> colors)
        {
            if (colors == null || colors.Count == 0)
            {
                throw new ArgumentException("At least one key color is required.", "colors");
            }

            byte[][] planes = new byte[3][];
            for (int plane = 0; plane < planes.Length; plane++)
            {
                planes[plane] = new byte[MaximumLedIndex + 1];
            }

            foreach (KeyValuePair<int, F87RgbColor> item in colors)
            {
                if (item.Key < 0 || item.Key > MaximumLedIndex)
                {
                    throw new ArgumentOutOfRangeException(
                        "colors",
                        "LED indices must be between 0 and 125.");
                }
                if (item.Value == null)
                {
                    throw new ArgumentException("Key colors cannot be null.", "colors");
                }

                planes[0][item.Key] = item.Value.Red;
                planes[1][item.Key] = item.Value.Green;
                planes[2][item.Key] = item.Value.Blue;
            }

            if (colors.Count != MaximumLedIndex + 1)
            {
                throw new ArgumentException(
                    "A per-key update must include every LED index because omitted colors cannot be read back and preserved.",
                    "colors");
            }

            List<byte[]> frames = new List<byte[]>(PerKeyFrameCount);
            int sequence = 0;
            for (int plane = 0; plane < planes.Length; plane++)
            {
                for (int chunk = 0; chunk < 9; chunk++)
                {
                    byte[] payload = new byte[15];
                    payload[0] = 0x0E;
                    Array.Copy(planes[plane], chunk * 14, payload, 1, 14);
                    frames.Add(CreateFrame(PerKeyCommand, PerKeySubcommand, sequence++, payload));
                }
            }

            byte[] trailer = new byte[15];
            trailer[0] = 0x06;
            trailer[3] = 0x5A;
            trailer[4] = 0xA5;
            frames.Add(CreateFrame(PerKeyCommand, PerKeySubcommand, sequence, trailer));
            return frames.AsReadOnly();
        }

        public static byte[] CreateSaveFrame()
        {
            byte[] payload = new byte[15];
            payload[0] = 0x04;
            payload[1] = 0x07;
            return CreateFrame(SaveCommand, ConfirmSubcommand, 0, payload);
        }

        public static bool IsExactEcho(byte[] request, byte[] response)
        {
            if (request == null || response == null ||
                request.Length != ReportLength ||
                response.Length != ReportLength)
            {
                return false;
            }
            for (int index = 0; index < ReportLength; index++)
            {
                if (request[index] != response[index])
                {
                    return false;
                }
            }
            return true;
        }

        public static bool IsSupportedEffect(int effectId)
        {
            switch (effectId)
            {
                case 0:
                case 1:
                case 2:
                case 3:
                case 4:
                case 5:
                case 7:
                case 8:
                case 10:
                case 11:
                case 12:
                case 13:
                case 15:
                case 16:
                case 17:
                    return true;
                default:
                    return false;
            }
        }

        private static byte[] CreatePalettePayload(int sequence, F87RgbColor color)
        {
            byte[] payload = new byte[15];
            payload[0] = sequence == 36 ? (byte)0x08 : (byte)0x0E;

            if (sequence >= 2 && sequence <= 20)
            {
                byte[][] patterns = {
                    new byte[] {
                        0x0E, 0x00, 0xFF, 0xFF, 0xFF, 0x00, 0xFF, 0x00,
                        0xFF, 0x00, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF
                    },
                    new byte[] {
                        0x0E, 0xFF, 0x00, 0x00, 0x00, 0xFF, 0x00, 0x00,
                        0x00, 0xFF, 0xFF, 0xFF, 0x00, 0xFF, 0x00
                    },
                    new byte[] {
                        0x0E, 0xFF, 0x00, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF,
                        0xFF, 0x00, 0x00, 0x00, 0xFF, 0x00, 0x00
                    }
                };
                Array.Copy(patterns[(sequence - 2) % patterns.Length], payload, payload.Length);
            }

            if (sequence == 1)
            {
                payload[8] = 0xFF;
                payload[12] = 0xFF;
                if (color != null)
                {
                    payload[8] = color.Red;
                    payload[9] = color.Green;
                    payload[10] = color.Blue;
                }
            }
            if (sequence == 36)
            {
                payload[3] = 0x5A;
                payload[4] = 0xA5;
            }
            return payload;
        }

        private static byte[] CreateFrame(
            byte command,
            byte subcommand,
            int sequence,
            byte[] payload)
        {
            if (sequence < 0 || sequence > 255)
            {
                throw new ArgumentOutOfRangeException("sequence");
            }
            if (payload == null || payload.Length > 15)
            {
                throw new ArgumentException("A wireless frame payload is limited to 15 bytes.", "payload");
            }

            byte[] frame = new byte[ReportLength];
            frame[0] = ReportId;
            frame[1] = command;
            frame[2] = subcommand;
            frame[3] = (byte)sequence;
            Array.Copy(payload, 0, frame, 4, payload.Length);
            frame[19] = Checksum(frame);
            return frame;
        }

        private static byte[][] CreateWriteConfiguration(IList<byte[]> configuration)
        {
            byte[][] frames;
            TryNormalizeFrames(configuration, out frames);
            for (int index = 0; index < frames.Length; index++)
            {
                frames[index][1] = WriteCommand;
            }
            return frames;
        }

        private static void ValidateConfiguration(IList<byte[]> configuration)
        {
            byte[][] orderedFrames;
            if (!TryNormalizeFrames(configuration, out orderedFrames))
            {
                throw new ArgumentException(
                    "The wireless configuration must contain ten valid, ordered F87 Pro frames.",
                    "configuration");
            }
        }

        private static bool TryNormalizeFrames(IList<byte[]> frames, out byte[][] orderedFrames)
        {
            orderedFrames = null;
            if (frames == null || frames.Count != ConfigurationFrameCount)
            {
                return false;
            }

            byte[] snapshot;
            if (!F87ProWirelessCodec.TryAssembleSettingsSnapshot(frames, out snapshot))
            {
                return false;
            }

            byte[][] ordered = new byte[ConfigurationFrameCount][];
            for (int index = 0; index < frames.Count; index++)
            {
                byte[] frame = frames[index];
                int sequence = frame[3];
                if (ordered[sequence] != null)
                {
                    return false;
                }
                ordered[sequence] = (byte[])frame.Clone();
            }

            for (int index = 0; index < ordered.Length; index++)
            {
                if (ordered[index] == null)
                {
                    return false;
                }
            }

            orderedFrames = ordered;
            return true;
        }

        private static void ValidateEffect(int effectId)
        {
            if (!IsSupportedEffect(effectId))
            {
                throw new ArgumentOutOfRangeException(
                    "effectId",
                    "The requested effect is not in the verified 2.4 GHz effect table.");
            }
        }

        internal static bool TryGetEffectLocation(int effectId, out int frameIndex, out int offset)
        {
            if (effectId >= 1 && effectId <= 6)
            {
                frameIndex = 4;
                offset = 7 + (effectId - 1) * 2;
                return true;
            }
            if (effectId >= 7 && effectId <= 13)
            {
                frameIndex = 5;
                offset = 5 + (effectId - 7) * 2;
                return true;
            }
            if (effectId >= 14 && effectId <= 18)
            {
                frameIndex = 6;
                offset = 5 + (effectId - 14) * 2;
                return true;
            }

            frameIndex = -1;
            offset = -1;
            return false;
        }

        private static void RecalculateChecksums(byte[][] frames)
        {
            for (int index = 0; index < frames.Length; index++)
            {
                frames[index][19] = Checksum(frames[index]);
            }
        }

        private static byte Checksum(byte[] frame)
        {
            int sum = 0;
            for (int index = 0; index < ReportLength - 1; index++)
            {
                sum += frame[index];
            }
            return (byte)sum;
        }

        private static IList<byte[]> AsReadOnly(byte[][] frames)
        {
            List<byte[]> result = new List<byte[]>(frames.Length);
            for (int index = 0; index < frames.Length; index++)
            {
                result.Add(frames[index]);
            }
            return result.AsReadOnly();
        }
    }
}
