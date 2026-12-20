using System;
using System.Collections.Generic;

namespace PulseDrive.Core.Protocols.Aula
{
    public enum F87ProWiredFeatureCommand : byte
    {
        GetFingerprint = 0x82,
        SetLed = 0x04,
        GetLed = 0x84,
        SetMatrix = 0x03,
        GetMatrix = 0x83,
        GetMacros = 0x85,
        SetKeyColors = 0x06,
        GetKeyColors = 0x86,
        // Legacy names retained for the separate palette block.
        SetRgb = 0x0A,
        GetRgb = 0x8A
    }

    /// <summary>
    /// Pure codec for the F87 Pro wired Feature Report 0x06 candidate.
    /// Header/layer encoding is also confirmed by OemDrv 91710C95...
    /// at 0x48B440/0x48B6C0; see docs/aula-official-protocol-2026-12-19.md.
    /// The request body is 519 bytes; Windows HID buffers
    /// include the report ID and are therefore 520 bytes. This codec never
    /// opens a device or proves target-device compatibility.
    /// </summary>
    public static class F87ProWiredFeatureCodec
    {
        public const byte ReportId = 0x06;
        public const int RequestBodyLength = 519;
        public const int FullRequestLength = 520;
        public const int HeaderLength = 7;
        public const int MaximumPayloadPerPacket = 512;
        public const int FingerprintLength = 6;
        public const int LedLength = 128;
        public const int RgbLength = 512;
        public const int MatrixLength = 512;
        public const int KeyColorsLength = 384;
        // F87PRO KB.ini uses the OemDrv MacroBufferSize default (410B55).
        public const int MacroLength = 4096;

        private const int LedSignatureOffset = 0x7E;
        private const int RgbSignatureOffset = 0x1FA;
        private const int MatrixSignatureOffset = 0x1FC;
        private const byte SignatureFirst = 0x5A;
        private const byte SignatureSecond = 0xA5;

        private static readonly int[] WritableMatrixSlots =
        {
            0, 12, 18, 24, 30, 36, 42, 48, 54, 60, 66, 72, 78,
            1, 7, 13, 19, 25, 31, 37, 43, 49, 55, 61, 67, 73, 79,
            84, 90, 96, 2, 8, 14, 20, 26, 32, 38, 44, 50, 56, 62,
            68, 74, 80, 86, 85, 91, 97, 3, 9, 15, 21, 27, 33, 39,
            45, 51, 57, 63, 69, 81, 92, 98, 4, 10, 16, 22, 28, 34,
            40, 46, 52, 58, 64, 82, 94, 83, 5, 11, 17, 35, 53, 59,
            65, 89, 95, 101
        };

        public static byte[] CreateReadFrame(
            F87ProWiredFeatureCommand command,
            byte sub,
            int totalLength,
            int packetIndex)
        {
            ValidateReadCommand(command);
            ValidateSubcommand(command, sub);
            if (totalLength != ExpectedPayloadLength(command))
            {
                throw new ArgumentException(
                    "The payload length does not match the validated command.",
                    "totalLength");
            }

            int packetCount = (totalLength + MaximumPayloadPerPacket - 1) /
                MaximumPayloadPerPacket;
            if (packetCount > Byte.MaxValue ||
                packetIndex < 0 ||
                packetIndex >= packetCount)
            {
                throw new ArgumentOutOfRangeException("packetIndex");
            }

            int remaining = totalLength - packetIndex * MaximumPayloadPerPacket;
            int payloadLength = Math.Min(MaximumPayloadPerPacket, remaining);
            return CreateFrame(
                (byte)command,
                sub,
                packetCount,
                packetIndex,
                payloadLength,
                null);
        }

        public static byte[] ToWindowsFeatureReport(byte[] reportBody)
        {
            if (reportBody == null || reportBody.Length != RequestBodyLength)
            {
                throw new ArgumentException(
                    "The report body must match the full F87 Pro feature report size.",
                    "reportBody");
            }

            byte[] report = new byte[FullRequestLength];
            report[0] = ReportId;
            Buffer.BlockCopy(reportBody, 0, report, 1, reportBody.Length);
            return report;
        }

        public static bool TryParseReply(
            byte[] report,
            F87ProWiredFeatureCommand command,
            byte expectedSub,
            int totalLength,
            int packetIndex,
            out byte[] payload)
        {
            payload = null;
            if (report == null ||
                totalLength != ExpectedPayloadLength(command) ||
                packetIndex < 0)
            {
                return false;
            }

            int packetCount = (totalLength + MaximumPayloadPerPacket - 1) /
                MaximumPayloadPerPacket;
            if (packetCount > Byte.MaxValue || packetIndex >= packetCount)
            {
                return false;
            }

            int expectedLength = Math.Min(
                MaximumPayloadPerPacket,
                totalLength - packetIndex * MaximumPayloadPerPacket);
            int bodyOffset;
            if (report.Length == HeaderLength + expectedLength)
            {
                bodyOffset = 0;
            }
            else if (report.Length == HeaderLength + expectedLength + 1 &&
                report[0] == ReportId)
            {
                bodyOffset = 1;
            }
            else if (report.Length == RequestBodyLength &&
                report[0] == (byte)command)
            {
                // Some HID wrappers omit the report ID but retain the fixed
                // 519-byte feature buffer. The protocol payload remains
                // bounded by the echoed length field below.
                bodyOffset = 0;
            }
            else if (report.Length == FullRequestLength &&
                report[0] == ReportId)
            {
                // Windows HidD_GetFeature returns the endpoint's fixed
                // feature length. Small replies are zero-padded to 520 bytes.
                bodyOffset = 1;
            }
            else
            {
                return false;
            }

            if (report[bodyOffset] != (byte)command ||
                report[bodyOffset + 1] != expectedSub ||
                report[bodyOffset + 2] != 0 ||
                report[bodyOffset + 3] != packetCount ||
                report[bodyOffset + 4] != packetIndex ||
                report[bodyOffset + 5] != (byte)expectedLength ||
                report[bodyOffset + 6] != (byte)(expectedLength >> 8))
            {
                return false;
            }

            if ((report.Length == RequestBodyLength &&
                    report[0] == (byte)command ||
                report.Length == FullRequestLength &&
                    report[0] == ReportId) &&
                !HasZeroPadding(
                    report,
                    bodyOffset + HeaderLength + expectedLength))
            {
                return false;
            }

            payload = new byte[expectedLength];
            Buffer.BlockCopy(
                report,
                bodyOffset + HeaderLength,
                payload,
                0,
                expectedLength);
            return true;
        }

        private static bool HasZeroPadding(byte[] report, int start)
        {
            for (int index = start; index < report.Length; index++)
            {
                if (report[index] != 0)
                {
                    return false;
                }
            }
            return true;
        }

        public static bool TryParseFingerprintReply(
            byte[] report,
            out byte[] fingerprint)
        {
            if (!TryParseReply(
                report,
                F87ProWiredFeatureCommand.GetFingerprint,
                1,
                FingerprintLength,
                0,
                out fingerprint))
            {
                return false;
            }

            if (!IsF87ProFingerprint(fingerprint))
            {
                fingerprint = null;
                return false;
            }
            return true;
        }

        public static bool IsF87ProFingerprint(byte[] fingerprint)
        {
            if (fingerprint == null || fingerprint.Length != FingerprintLength)
            {
                return false;
            }

            byte[] expected = { 0x03, 0x00, 0x00, 0x00, 0x01, 0x0B };
            for (int index = 0; index < expected.Length; index++)
            {
                if (fingerprint[index] != expected[index])
                {
                    return false;
                }
            }
            return true;
        }

        public static bool HasLedSignature(byte[] data)
        {
            return HasSignature(data, LedLength, LedSignatureOffset);
        }

        public static bool HasRgbSignature(byte[] data)
        {
            return HasSignature(data, RgbLength, RgbSignatureOffset);
        }

        public static bool HasMatrixSignature(byte[] data)
        {
            return data != null &&
                   data.Length == MatrixLength &&
                   data[MatrixSignatureOffset] == 0 &&
                   data[MatrixSignatureOffset + 1] == 0 &&
                   data[MatrixSignatureOffset + 2] == SignatureFirst &&
                   data[MatrixSignatureOffset + 3] == SignatureSecond;
        }

        public static bool IsSafeLedUpdate(byte[] current, byte[] next)
        {
            if (!HasLedSignature(current) || !HasLedSignature(next))
            {
                return false;
            }

            for (int offset = 0; offset < LedLength; offset++)
            {
                if (current[offset] == next[offset])
                {
                    continue;
                }
                if (!IsWritableLedOffset(offset))
                {
                    return false;
                }
            }

            bool modeChanged = current[9] != next[9] || current[10] != next[10];
            return (current[3] == next[3] || next[3] <= 4) &&
                   (!modeChanged || (next[9] == 1 && next[10] == 21) ||
                       (next[9] == 0 && next[10] <= 18)) &&
                   (current[0x18] == next[0x18] || next[0x18] == 0 ||
                       IsSupportedSleepHardwareValue(next[0x18])) &&
                   AreLedSlotsInRange(current, next);
        }

        public static bool IsSafeRgbUpdate(byte[] current, byte[] next)
        {
            if (!HasRgbSignature(current) || !HasRgbSignature(next))
            {
                return false;
            }

            for (int offset = 0; offset < RgbLength; offset++)
            {
                if (current[offset] != next[offset] &&
                    (offset < 0x15 || offset >= 0x15 * 14))
                {
                    return false;
                }
            }
            return true;
        }

        public static bool IsSafeMatrixUpdate(byte[] current, byte[] next)
        {
            if (!HasMatrixSignature(current) || !HasMatrixSignature(next))
            {
                return false;
            }

            for (int slot = 0; slot < MatrixLength / 4; slot++)
            {
                if (SlotsEqual(current, next, slot))
                {
                    continue;
                }
                if (!IsWritableMatrixSlot(slot))
                {
                    return false;
                }
            }
            return true;
        }

        public static IList<byte[]> CreateWriteFrames(
            F87ProWiredFeatureCommand command,
            byte sub,
            byte[] current,
            byte[] next)
        {
            ValidateWriteCommand(command);
            ValidateSubcommand(command, sub);
            bool safe;
            switch (command)
            {
                case F87ProWiredFeatureCommand.SetLed:
                    safe = IsSafeLedUpdate(current, next);
                    break;
                case F87ProWiredFeatureCommand.SetRgb:
                    safe = IsSafeRgbUpdate(current, next);
                    break;
                case F87ProWiredFeatureCommand.SetMatrix:
                    safe = IsSafeMatrixUpdate(current, next);
                    break;
                case F87ProWiredFeatureCommand.SetKeyColors:
                    safe = current != null && next != null &&
                        current.Length == KeyColorsLength && next.Length == KeyColorsLength;
                    if (safe)
                        for (int i = 378; i < KeyColorsLength; i++)
                            if (current[i] != next[i]) safe = false;
                    break;
                default:
                    throw new ArgumentException(
                        "Only validated F87 Pro wired write commands are supported.",
                        "command");
            }
            if (!safe)
            {
                throw new ArgumentException(
                    "The candidate update failed its current-data, signature, or writable-region checks.",
                    "next");
            }

            return CreateWriteFramesCore(command, sub, next);
        }

        internal static IList<byte[]> CreateMacroFrames(byte[] data)
        {
            if (data == null || data.Length != MacroLength)
                throw new InvalidOperationException("宏区必须完整。");
            return CreateWriteFramesCore((F87ProWiredFeatureCommand)5, 0, data);
        }

        internal static byte[] MusicFrame(byte[] data)
        {
            if (data == null || data.Length < 1 || data.Length > MaximumPayloadPerPacket)
                throw new ArgumentException("音乐帧长度错误。");
            return ToWindowsFeatureReport(CreateFrame(8, 0, 1, 0, data.Length, data));
        }

        private static IList<byte[]> CreateWriteFramesCore(
            F87ProWiredFeatureCommand command,
            byte sub,
            byte[] data)
        {
            int packetCount = (data.Length + MaximumPayloadPerPacket - 1) /
                MaximumPayloadPerPacket;
            if (packetCount > Byte.MaxValue)
            {
                throw new ArgumentOutOfRangeException("data");
            }

            List<byte[]> frames = new List<byte[]>(packetCount);
            for (int packetIndex = 0; packetIndex < packetCount; packetIndex++)
            {
                int sourceOffset = packetIndex * MaximumPayloadPerPacket;
                int payloadLength = Math.Min(
                    MaximumPayloadPerPacket,
                    data.Length - sourceOffset);
                byte[] chunk = new byte[payloadLength];
                Buffer.BlockCopy(data, sourceOffset, chunk, 0, payloadLength);
                frames.Add(CreateFrame(
                    (byte)command,
                    sub,
                    packetCount,
                    packetIndex,
                    payloadLength,
                    chunk));
            }
            return frames.AsReadOnly();
        }

        private static byte[] CreateFrame(
            byte command,
            byte sub,
            int packetCount,
            int packetIndex,
            int payloadLength,
            byte[] data)
        {
            if (packetCount <= 0 || packetCount > Byte.MaxValue ||
                packetIndex < 0 || packetIndex >= packetCount ||
                payloadLength < 0 ||
                payloadLength > MaximumPayloadPerPacket ||
                (data != null && data.Length != payloadLength))
            {
                throw new ArgumentOutOfRangeException("payloadLength");
            }

            byte[] frame = new byte[RequestBodyLength];
            frame[0] = command;
            frame[1] = sub;
            frame[2] = 0;
            frame[3] = (byte)packetCount;
            frame[4] = (byte)packetIndex;
            frame[5] = (byte)payloadLength;
            frame[6] = (byte)(payloadLength >> 8);
            if (data != null)
            {
                Buffer.BlockCopy(data, 0, frame, HeaderLength, data.Length);
            }
            return frame;
        }

        private static bool HasSignature(
            byte[] data,
            int expectedLength,
            int offset)
        {
            return data != null &&
                   data.Length == expectedLength &&
                   data[offset] == SignatureFirst &&
                   data[offset + 1] == SignatureSecond;
        }

        private static bool IsWritableLedOffset(int offset)
        {
            if (offset == 0x03 || offset == 0x09 || offset == 0x0A || offset == 0x18)
            {
                return true;
            }

            return offset >= 0x3A &&
                   offset < 0x3A + (18 * 2);
        }

        private static bool AreLedSlotsInRange(byte[] original, byte[] data)
        {
            for (int index = 0; index < 18; index++)
            {
                int offset = 0x3A + (index * 2);
                int changed = original[offset + 1] ^ data[offset + 1];
                if ((original[offset] != data[offset] && data[offset] > 4) ||
                    ((changed & 0xF0) != 0 && (data[offset + 1] >> 4) > 4) ||
                    ((changed & 15) != 0 && (data[offset + 1] & 15) > 7))
                {
                    return false;
                }
            }
            return true;
        }

        public static bool IsSupportedSleepMinutes(decimal minutes)
        {
            if (minutes < 1m || minutes > 20m) return false;
            decimal hardwareValue = minutes * 2m;
            return hardwareValue >= 0 && hardwareValue <= Byte.MaxValue &&
                hardwareValue == Decimal.Truncate(hardwareValue) &&
                IsSupportedSleepHardwareValue((int)hardwareValue);
        }

        public static bool IsSupportedSleepHardwareValue(int value)
        {
            switch (value)
            {
                case 2:
                case 3:
                case 4:
                case 6:
                case 8:
                case 10:
                case 20:
                case 30:
                case 40:
                    return true;
                default:
                    return false;
            }
        }

        public static bool IsWritableMatrixSlot(int slot)
        {
            for (int index = 0; index < WritableMatrixSlots.Length; index++)
            {
                if (WritableMatrixSlots[index] == slot)
                {
                    return true;
                }
            }
            return false;
        }

        private static bool SlotsEqual(byte[] left, byte[] right, int slot)
        {
            int offset = slot * 4;
            return left[offset] == right[offset] &&
                   left[offset + 1] == right[offset + 1] &&
                   left[offset + 2] == right[offset + 2] &&
                   left[offset + 3] == right[offset + 3];
        }

        private static void ValidateReadCommand(F87ProWiredFeatureCommand command)
        {
            if (command != F87ProWiredFeatureCommand.GetFingerprint &&
                command != F87ProWiredFeatureCommand.GetMacros &&
                command != F87ProWiredFeatureCommand.GetLed &&
                command != F87ProWiredFeatureCommand.GetMatrix &&
                command != F87ProWiredFeatureCommand.GetKeyColors &&
                command != F87ProWiredFeatureCommand.GetRgb)
            {
                throw new ArgumentException(
                    "Only validated F87 Pro wired read commands are supported.",
                    "command");
            }
        }

        private static int ExpectedPayloadLength(
            F87ProWiredFeatureCommand command)
        {
            switch (command)
            {
                case F87ProWiredFeatureCommand.GetFingerprint:
                    return FingerprintLength;
                case F87ProWiredFeatureCommand.GetMacros:
                    return MacroLength;
                case F87ProWiredFeatureCommand.GetLed:
                    return LedLength;
                case F87ProWiredFeatureCommand.GetMatrix:
                    return MatrixLength;
                case F87ProWiredFeatureCommand.GetRgb:
                    return RgbLength;
                case F87ProWiredFeatureCommand.SetKeyColors:
                case F87ProWiredFeatureCommand.GetKeyColors:
                    return KeyColorsLength;
                case F87ProWiredFeatureCommand.SetLed:
                    return LedLength;
                case F87ProWiredFeatureCommand.SetMatrix:
                    return MatrixLength;
                case F87ProWiredFeatureCommand.SetRgb:
                    return RgbLength;
                default:
                    return 0;
            }
        }

        private static void ValidateWriteCommand(F87ProWiredFeatureCommand command)
        {
            if (command != F87ProWiredFeatureCommand.SetLed &&
                command != F87ProWiredFeatureCommand.SetMatrix &&
                command != F87ProWiredFeatureCommand.SetKeyColors &&
                command != F87ProWiredFeatureCommand.SetRgb)
            {
                throw new ArgumentException(
                    "Only validated F87 Pro wired write commands are supported.",
                    "command");
            }
        }

        private static void ValidateSubcommand(
            F87ProWiredFeatureCommand command,
            byte sub)
        {
            if (command == F87ProWiredFeatureCommand.GetFingerprint)
            {
                if (sub != 1)
                {
                    throw new ArgumentOutOfRangeException("sub");
                }
                return;
            }
            if (command == F87ProWiredFeatureCommand.GetMatrix ||
                command == F87ProWiredFeatureCommand.SetMatrix)
            {
                if (sub > 3)
                {
                    throw new ArgumentOutOfRangeException("sub");
                }
                return;
            }
            if (sub != 0)
            {
                throw new ArgumentOutOfRangeException("sub");
            }
        }
    }
}
