using System;
using System.Collections.Generic;
using PulseDrive.Core.Protocols.Aula;

namespace PulseDrive.Core.Tests
{
    internal static class F87ProWiredFeatureCodecTests
    {
        public static void Run(Action<bool, string> assert)
        {
            ReadFrameUsesTheObservedBodyLayout(assert);
            ReadFrameRejectsUnknownCommandsAndBounds(assert);
            ReplyParserAcceptsBothWindowsBufferShapes(assert);
            ReplyParserRejectsHeaderAndLengthMismatches(assert);
            FingerprintAndSignaturesAreStrict(assert);
            SafeUpdateChecksOnlyDocumentedWritableRegions(assert);
            WriteFramesPreserveTheCompletePayload(assert);
            WindowsFeatureReportAddsTheReportId(assert);
            OfficialLiteralRequestVectors(assert);
        }

        private static void OfficialLiteralRequestVectors(Action<bool, string> assert)
        {
            // OemDrv SHA256 91710C954C1B1BCC1B0C15D10E0D4FA2543D68816E8B9901FFB29EDA22935988.
            // Header builder 0x48B539..0x48B57C; identity 0x48C4B0;
            // matrix reader 0x48B6C0; setter 0x48B680.
            byte[][] headers =
            {
                new byte[] { 0x06, 0x82, 0x01, 0, 1, 0, 6, 0 },
                new byte[] { 0x06, 0x83, 0x00, 0, 1, 0, 0, 2 },
                new byte[] { 0x06, 0x83, 0x01, 0, 1, 0, 0, 2 }
            };
            F87ProWiredFeatureCommand[] commands =
            {
                F87ProWiredFeatureCommand.GetFingerprint,
                F87ProWiredFeatureCommand.GetMatrix,
                F87ProWiredFeatureCommand.GetMatrix
            };
            for (int index = 0; index < headers.Length; index++)
            {
                byte[] expected = new byte[520];
                Buffer.BlockCopy(headers[index], 0, expected, 0, 8);
                byte[] actual = F87ProWiredFeatureCodec.ToWindowsFeatureReport(
                    F87ProWiredFeatureCodec.CreateReadFrame(
                        commands[index], headers[index][2], index == 0 ? 6 : 512, 0));
                assert(BytesEqual(expected, actual),
                    "F87 read frame matches an independent official literal, including padding.");
            }
            byte[] payload = new byte[512];
            payload[4] = 0x02;
            payload[7] = 0xEA;
            payload[510] = 0x5A;
            payload[511] = 0xA5;
            byte[] expectedWrite = new byte[520];
            byte[] writeHeader = { 0x06, 0x03, 0x01, 0, 1, 0, 0, 2 };
            Buffer.BlockCopy(writeHeader, 0, expectedWrite, 0, 8);
            Buffer.BlockCopy(payload, 0, expectedWrite, 8, 512);
            IList<byte[]> frames = F87ProWiredFeatureCodec.CreateWriteFrames(
                F87ProWiredFeatureCommand.SetMatrix, 1, payload, payload);
            assert(frames.Count == 1 && BytesEqual(expectedWrite,
                F87ProWiredFeatureCodec.ToWindowsFeatureReport(frames[0])),
                "F87 FN1 write matches the official literal header and unchanged payload.");
        }

        private static void ReadFrameUsesTheObservedBodyLayout(
            Action<bool, string> assert)
        {
            byte[] frame = F87ProWiredFeatureCodec.CreateReadFrame(
                F87ProWiredFeatureCommand.GetLed,
                0,
                F87ProWiredFeatureCodec.LedLength,
                0);

            assert(
                frame.Length == F87ProWiredFeatureCodec.RequestBodyLength,
                "F87 wired read frame uses the 519-byte report body.");
            assert(
                frame[0] == (byte)F87ProWiredFeatureCommand.GetLed &&
                frame[1] == 0 &&
                frame[2] == 0 &&
                frame[3] == 1 &&
                frame[4] == 0 &&
                frame[5] == F87ProWiredFeatureCodec.LedLength &&
                frame[6] == 0,
                "F87 wired read frame encodes command, subcommand, packet and length.");

            for (int index = F87ProWiredFeatureCodec.HeaderLength;
                index < frame.Length;
                index++)
            {
                if (frame[index] != 0)
                {
                    assert(false, "F87 wired read frame body is zero-filled.");
                    return;
                }
            }
            assert(true, "F87 wired read frame body is zero-filled.");

            byte[] matrixFrame = F87ProWiredFeatureCodec.CreateReadFrame(
                F87ProWiredFeatureCommand.GetMatrix,
                3,
                F87ProWiredFeatureCodec.MatrixLength,
                0);
            assert(
                matrixFrame[0] == (byte)F87ProWiredFeatureCommand.GetMatrix &&
                matrixFrame[1] == 3 &&
                matrixFrame[3] == 1 &&
                matrixFrame[5] == 0 &&
                matrixFrame[6] == 2,
                "F87 matrix reads preserve the two-byte 512-byte payload length.");
        }

        private static void ReadFrameRejectsUnknownCommandsAndBounds(
            Action<bool, string> assert)
        {
            Throws<ArgumentException>(
                delegate
                {
                    F87ProWiredFeatureCodec.CreateReadFrame(
                        F87ProWiredFeatureCommand.SetLed,
                        0,
                        F87ProWiredFeatureCodec.LedLength,
                        0);
                },
                assert,
                "F87 wired read frame rejects a write command.");

            Throws<ArgumentOutOfRangeException>(
                delegate
                {
                    F87ProWiredFeatureCodec.CreateReadFrame(
                        F87ProWiredFeatureCommand.GetFingerprint,
                        0,
                        F87ProWiredFeatureCodec.FingerprintLength,
                        0);
                },
                assert,
                "F87 fingerprint read requires subcommand one.");

            Throws<ArgumentException>(
                delegate
                {
                    F87ProWiredFeatureCodec.CreateReadFrame(
                        F87ProWiredFeatureCommand.GetLed,
                        0,
                        F87ProWiredFeatureCodec.LedLength - 1,
                        0);
                },
                assert,
                "F87 wired read frame rejects an unexpected payload length.");

            Throws<ArgumentOutOfRangeException>(
                delegate
                {
                    F87ProWiredFeatureCodec.CreateReadFrame(
                        F87ProWiredFeatureCommand.GetLed,
                        0,
                        F87ProWiredFeatureCodec.LedLength,
                        1);
                },
                assert,
                "F87 wired read frame rejects a packet index outside the packet count.");
        }

        private static void ReplyParserAcceptsBothWindowsBufferShapes(
            Action<bool, string> assert)
        {
            byte[] expected = new byte[F87ProWiredFeatureCodec.LedLength];
            for (int index = 0; index < expected.Length; index++)
            {
                expected[index] = (byte)(index ^ 0x5A);
            }

            byte[] bodyReply = CreateReply(
                F87ProWiredFeatureCommand.GetLed,
                0,
                0,
                1,
                expected,
                false);
            byte[] parsed;
            bool parsedBody = F87ProWiredFeatureCodec.TryParseReply(
                bodyReply,
                F87ProWiredFeatureCommand.GetLed,
                0,
                expected.Length,
                0,
                out parsed);
            assert(parsedBody && BytesEqual(expected, parsed),
                "F87 wired parser accepts a report body without Report ID.");

            byte[] fullReply = CreateReply(
                F87ProWiredFeatureCommand.GetLed,
                0,
                0,
                1,
                expected,
                true);
            parsed = null;
            bool parsedFull = F87ProWiredFeatureCodec.TryParseReply(
                fullReply,
                F87ProWiredFeatureCommand.GetLed,
                0,
                expected.Length,
                0,
                out parsed);
            assert(parsedFull && BytesEqual(expected, parsed),
                "F87 wired parser accepts a Windows buffer with Report ID 0x06.");

            byte[] paddedReply = CreateFixedWindowsReply(
                F87ProWiredFeatureCommand.GetLed,
                0,
                0,
                1,
                expected);
            parsed = null;
            bool parsedPadded = F87ProWiredFeatureCodec.TryParseReply(
                paddedReply,
                F87ProWiredFeatureCommand.GetLed,
                0,
                expected.Length,
                0,
                out parsed);
            assert(parsedPadded && BytesEqual(expected, parsed),
                "F87 wired parser accepts a zero-padded 520-byte Windows Feature buffer.");

            byte[] wrongReportId = (byte[])paddedReply.Clone();
            wrongReportId[0] = 0x07;
            assert(
                !F87ProWiredFeatureCodec.TryParseReply(
                    wrongReportId,
                    F87ProWiredFeatureCommand.GetLed,
                    0,
                    expected.Length,
                    0,
                    out parsed),
                "F87 wired parser rejects a 520-byte buffer with the wrong Report ID.");

            byte[] nonzeroPadding = (byte[])paddedReply.Clone();
            nonzeroPadding[nonzeroPadding.Length - 1] = 0x01;
            assert(
                !F87ProWiredFeatureCodec.TryParseReply(
                    nonzeroPadding,
                    F87ProWiredFeatureCommand.GetLed,
                    0,
                    expected.Length,
                    0,
                    out parsed),
                "F87 wired parser rejects nonzero data beyond the declared payload.");

            byte[] unexpectedLength = new byte[
                F87ProWiredFeatureCodec.FullRequestLength - 1];
            unexpectedLength[0] = F87ProWiredFeatureCodec.ReportId;
            assert(
                !F87ProWiredFeatureCodec.TryParseReply(
                    unexpectedLength,
                    F87ProWiredFeatureCommand.GetLed,
                    0,
                    expected.Length,
                    0,
                    out parsed),
                "F87 wired parser rejects an unexpected fixed-buffer length.");
        }

        private static void ReplyParserRejectsHeaderAndLengthMismatches(
            Action<bool, string> assert)
        {
            byte[] payload = new byte[F87ProWiredFeatureCodec.FingerprintLength];
            byte[] valid = CreateReply(
                F87ProWiredFeatureCommand.GetFingerprint,
                1,
                0,
                1,
                payload,
                false);
            byte[] parsed;
            assert(
                F87ProWiredFeatureCodec.TryParseReply(
                    valid,
                    F87ProWiredFeatureCommand.GetFingerprint,
                    1,
                    payload.Length,
                    0,
                    out parsed),
                "F87 wired parser accepts a valid fingerprint response.");

            byte[] wrongCommand = (byte[])valid.Clone();
            wrongCommand[0] = (byte)F87ProWiredFeatureCommand.GetLed;
            assert(
                !F87ProWiredFeatureCodec.TryParseReply(
                    wrongCommand,
                    F87ProWiredFeatureCommand.GetFingerprint,
                    1,
                    payload.Length,
                    0,
                    out parsed),
                "F87 wired parser rejects a command mismatch.");

            byte[] wrongPacketCount = (byte[])valid.Clone();
            wrongPacketCount[3] = 2;
            assert(
                !F87ProWiredFeatureCodec.TryParseReply(
                    wrongPacketCount,
                    F87ProWiredFeatureCommand.GetFingerprint,
                    1,
                    payload.Length,
                    0,
                    out parsed),
                "F87 wired parser rejects a packet-count mismatch.");

            byte[] wrongLength = (byte[])valid.Clone();
            wrongLength[5] = 5;
            assert(
                !F87ProWiredFeatureCodec.TryParseReply(
                    wrongLength,
                    F87ProWiredFeatureCommand.GetFingerprint,
                    1,
                    payload.Length,
                    0,
                    out parsed),
                "F87 wired parser rejects a payload-length mismatch.");

            byte[] truncated = new byte[valid.Length - 1];
            Buffer.BlockCopy(valid, 0, truncated, 0, truncated.Length);
            assert(
                !F87ProWiredFeatureCodec.TryParseReply(
                    truncated,
                    F87ProWiredFeatureCommand.GetFingerprint,
                    1,
                    payload.Length,
                    0,
                    out parsed),
                "F87 wired parser rejects truncated reports.");
        }

        private static void FingerprintAndSignaturesAreStrict(
            Action<bool, string> assert)
        {
            byte[] fingerprint = { 0x03, 0x00, 0x00, 0x00, 0x01, 0x0B };
            byte[] fingerprintReply = CreateReply(
                F87ProWiredFeatureCommand.GetFingerprint,
                1,
                0,
                1,
                fingerprint,
                true);
            byte[] parsedFingerprint;
            assert(
                F87ProWiredFeatureCodec.TryParseFingerprintReply(
                    fingerprintReply,
                    out parsedFingerprint) &&
                BytesEqual(fingerprint, parsedFingerprint),
                "F87 fingerprint parser accepts the observed six-byte fingerprint.");

            fingerprint[5] = 0x0A;
            fingerprintReply = CreateReply(
                F87ProWiredFeatureCommand.GetFingerprint,
                1,
                0,
                1,
                fingerprint,
                false);
            assert(
                !F87ProWiredFeatureCodec.TryParseFingerprintReply(
                    fingerprintReply,
                    out parsedFingerprint) &&
                parsedFingerprint == null,
                "F87 fingerprint parser rejects an unrecognized fingerprint.");

            byte[] led = CreateSignedBuffer(
                F87ProWiredFeatureCodec.LedLength,
                0x7E,
                0x5A,
                0x7F,
                0xA5);
            byte[] rgb = CreateSignedBuffer(
                F87ProWiredFeatureCodec.RgbLength,
                0x1FA,
                0x5A,
                0x1FB,
                0xA5);
            byte[] matrix = new byte[F87ProWiredFeatureCodec.MatrixLength];
            matrix[0x1FC] = 0;
            matrix[0x1FD] = 0;
            matrix[0x1FE] = 0x5A;
            matrix[0x1FF] = 0xA5;

            assert(F87ProWiredFeatureCodec.HasLedSignature(led),
                "F87 LED data requires the trailing 5A A5 signature.");
            assert(F87ProWiredFeatureCodec.HasRgbSignature(rgb),
                "F87 RGB data requires the trailing 5A A5 signature.");
            assert(F87ProWiredFeatureCodec.HasMatrixSignature(matrix),
                "F87 matrix data requires the documented four-byte signature.");

            led[0x7F] = 0;
            rgb[0x1FB] = 0;
            matrix[0x1FE] = 0;
            assert(!F87ProWiredFeatureCodec.HasLedSignature(led),
                "F87 LED signature mismatch is rejected.");
            assert(!F87ProWiredFeatureCodec.HasRgbSignature(rgb),
                "F87 RGB signature mismatch is rejected.");
            assert(!F87ProWiredFeatureCodec.HasMatrixSignature(matrix),
                "F87 matrix signature mismatch is rejected.");
        }

        private static void SafeUpdateChecksOnlyDocumentedWritableRegions(
            Action<bool, string> assert)
        {
            byte[] currentLed = new byte[F87ProWiredFeatureCodec.LedLength];
            currentLed[0x7E] = 0x5A;
            currentLed[0x7F] = 0xA5;
            currentLed[0x03] = 1;
            currentLed[0x0A] = 1;
            currentLed[0x18] = 2;
            byte[] nextLed = (byte[])currentLed.Clone();
            nextLed[0x3A] = 2;
            assert(F87ProWiredFeatureCodec.IsSafeLedUpdate(currentLed, nextLed),
                "F87 LED safety check permits an official LED slot change.");
            nextLed = (byte[])currentLed.Clone();
            nextLed[0] = 1;
            assert(!F87ProWiredFeatureCodec.IsSafeLedUpdate(currentLed, nextLed),
                "F87 LED safety check rejects a change outside writable fields.");

            byte[] currentRgb = new byte[F87ProWiredFeatureCodec.RgbLength];
            currentRgb[0x1FA] = 0x5A;
            currentRgb[0x1FB] = 0xA5;
            byte[] nextRgb = (byte[])currentRgb.Clone();
            nextRgb[0x15] = 0x7F;
            assert(F87ProWiredFeatureCodec.IsSafeRgbUpdate(currentRgb, nextRgb),
                "F87 RGB safety check permits a per-key color byte change.");
            nextRgb = (byte[])currentRgb.Clone();
            nextRgb[0x14] = 0x7F;
            assert(!F87ProWiredFeatureCodec.IsSafeRgbUpdate(currentRgb, nextRgb),
                "F87 RGB safety check rejects a header change.");

            byte[] currentMatrix = new byte[F87ProWiredFeatureCodec.MatrixLength];
            currentMatrix[0x1FE] = 0x5A;
            currentMatrix[0x1FF] = 0xA5;
            byte[] nextMatrix = (byte[])currentMatrix.Clone();
            nextMatrix[0] = 0x12;
            assert(F87ProWiredFeatureCodec.IsSafeMatrixUpdate(currentMatrix, nextMatrix),
                "F87 matrix safety check permits a writable key slot.");
            nextMatrix = (byte[])currentMatrix.Clone();
            nextMatrix[6 * 4] = 0x12;
            assert(!F87ProWiredFeatureCodec.IsSafeMatrixUpdate(currentMatrix, nextMatrix),
                "F87 matrix safety check rejects a reserved slot.");
        }

        private static void WriteFramesPreserveTheCompletePayload(
            Action<bool, string> assert)
        {
            byte[] led = new byte[F87ProWiredFeatureCodec.LedLength];
            led[0x03] = 1;
            led[0x0A] = 1;
            led[0x18] = 2;
            led[0x7E] = 0x5A;
            led[0x7F] = 0xA5;
            byte[] nextLed = (byte[])led.Clone();
            nextLed[0x3A] = 1;
            IList<byte[]> frames = F87ProWiredFeatureCodec.CreateWriteFrames(
                F87ProWiredFeatureCommand.SetLed,
                0,
                led,
                nextLed);

            assert(frames.Count == 1 && frames[0].Length ==
                F87ProWiredFeatureCodec.RequestBodyLength,
                "F87 LED write is emitted as one fixed-size report body.");
            assert(
                frames[0][0] == (byte)F87ProWiredFeatureCommand.SetLed &&
                frames[0][1] == 0 &&
                frames[0][3] == 1 &&
                frames[0][5] == F87ProWiredFeatureCodec.LedLength &&
                frames[0][6] == 0 &&
                frames[0][F87ProWiredFeatureCodec.HeaderLength + 0x3A] == 1 &&
                frames[0][F87ProWiredFeatureCodec.HeaderLength + 0x7E] == 0x5A &&
                frames[0][F87ProWiredFeatureCodec.HeaderLength + 0x7F] == 0xA5,
                "F87 candidate LED write preserves the validated full payload.");

            Throws<ArgumentException>(
                delegate
                {
                    F87ProWiredFeatureCodec.CreateWriteFrames(
                        F87ProWiredFeatureCommand.SetLed,
                        0,
                        led,
                        new byte[F87ProWiredFeatureCodec.LedLength - 1]);
                },
                assert,
                "F87 wired write rejects a truncated payload.");
            Throws<ArgumentException>(
                delegate
                {
                    F87ProWiredFeatureCodec.CreateWriteFrames(
                        F87ProWiredFeatureCommand.GetLed,
                        0,
                        led,
                        nextLed);
                },
                assert,
                "F87 wired write rejects a read command.");

            byte[] unsafeLed = (byte[])led.Clone();
            unsafeLed[0] = 1;
            Throws<ArgumentException>(
                delegate
                {
                    F87ProWiredFeatureCodec.CreateWriteFrames(
                        F87ProWiredFeatureCommand.SetLed,
                        0,
                        led,
                        unsafeLed);
                },
                assert,
                "F87 candidate write-frame creation rejects changes outside validated writable fields.");
        }

        private static void WindowsFeatureReportAddsTheReportId(
            Action<bool, string> assert)
        {
            byte[] body = F87ProWiredFeatureCodec.CreateReadFrame(
                F87ProWiredFeatureCommand.GetFingerprint,
                1,
                F87ProWiredFeatureCodec.FingerprintLength,
                0);
            byte[] report =
                F87ProWiredFeatureCodec.ToWindowsFeatureReport(body);

            assert(
                report.Length == F87ProWiredFeatureCodec.FullRequestLength &&
                report[0] == F87ProWiredFeatureCodec.ReportId,
                "F87 Windows Feature report includes Report ID and full descriptor length.");
            for (int index = 0; index < body.Length; index++)
            {
                if (report[index + 1] != body[index])
                {
                    assert(false,
                        "F87 Windows Feature report preserves the complete protocol body.");
                    return;
                }
            }
            assert(true,
                "F87 Windows Feature report preserves the complete protocol body.");

            Throws<ArgumentException>(
                delegate
                {
                    F87ProWiredFeatureCodec.ToWindowsFeatureReport(
                        new byte[F87ProWiredFeatureCodec.RequestBodyLength - 1]);
                },
                assert,
                "F87 Windows Feature report rejects a truncated body.");
        }

        private static byte[] CreateReply(
            F87ProWiredFeatureCommand command,
            byte sub,
            int packetIndex,
            int packetCount,
            byte[] payload,
            bool includeReportId)
        {
            int offset = includeReportId ? 1 : 0;
            byte[] report = new byte[
                offset + F87ProWiredFeatureCodec.HeaderLength + payload.Length];
            if (includeReportId)
            {
                report[0] = F87ProWiredFeatureCodec.ReportId;
            }

            report[offset] = (byte)command;
            report[offset + 1] = sub;
            report[offset + 2] = 0;
            report[offset + 3] = (byte)packetCount;
            report[offset + 4] = (byte)packetIndex;
            report[offset + 5] = (byte)payload.Length;
            report[offset + 6] = (byte)(payload.Length >> 8);
            Buffer.BlockCopy(
                payload,
                0,
                report,
                offset + F87ProWiredFeatureCodec.HeaderLength,
                payload.Length);
            return report;
        }

        private static byte[] CreateFixedWindowsReply(
            F87ProWiredFeatureCommand command,
            byte sub,
            int packetIndex,
            int packetCount,
            byte[] payload)
        {
            byte[] compact = CreateReply(
                command,
                sub,
                packetIndex,
                packetCount,
                payload,
                true);
            byte[] padded = new byte[F87ProWiredFeatureCodec.FullRequestLength];
            Buffer.BlockCopy(compact, 0, padded, 0, compact.Length);
            return padded;
        }

        private static byte[] CreateSignedBuffer(
            int length,
            int firstOffset,
            byte first,
            int secondOffset,
            byte second)
        {
            byte[] result = new byte[length];
            result[firstOffset] = first;
            result[secondOffset] = second;
            return result;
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

        private static void Throws<TException>(
            Action action,
            Action<bool, string> assert,
            string message)
            where TException : Exception
        {
            bool thrown = false;
            try
            {
                action();
            }
            catch (TException)
            {
                thrown = true;
            }
            assert(thrown, message);
        }
    }
}
