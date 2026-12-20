using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using PulseDrive.Core.Devices.Aula;
using PulseDrive.Core.Protocols.Aula;
using PulseDrive.Core.Transport;

namespace PulseDrive.Core.Tests
{
    internal static class F87ProWiredRgbLightingServiceTests
    {
        private static int _assertions;

        public static int Run()
        {
            _assertions = 0;
            CandidateChangesOnlyObservedRgbSlot();
            CandidateRejectsInvalidSlotAndSignature();
            EndpointAndFingerprintAreGates();
            StaleBaselineDoesNotWrite();
            UnchangedCandidateDoesNotWrite();
            SuccessfulWriteBacksUpAndReadsBack();
            MismatchedReadbackRollsBack();
            FailedRollbackReportsUnknownState();
            return _assertions;
        }

        private static void CandidateChangesOnlyObservedRgbSlot()
        {
            byte[] current = CreateRgbBlock();
            F87RgbColor color = new F87RgbColor(0x12, 0x34, 0x56);
            byte[] candidate =
                F87ProWiredRgbLightingService.CreateCandidate(
                    current,
                    3,
                    color);
            int offset = F87ProWiredRgbLightingService.RgbDataOffset +
                (3 * F87ProWiredRgbLightingService.RgbSlotLength);

            Equal((byte)0x12, candidate[offset],
                "the RGB candidate writes the red component in the observed data region");
            Equal((byte)0x34, candidate[offset + 1],
                "the RGB candidate writes the green component in the observed data region");
            Equal((byte)0x56, candidate[offset + 2],
                "the RGB candidate writes the blue component in the observed data region");
            Equal((byte)0x5A, candidate[0x1FA],
                "the RGB candidate preserves the first block signature byte");
            Equal((byte)0xA5, candidate[0x1FB],
                "the RGB candidate preserves the second block signature byte");
            for (int index = 0; index < candidate.Length; index++)
            {
                if (index == offset || index == offset + 1 || index == offset + 2)
                {
                    continue;
                }
                Equal(current[index], candidate[index],
                    "the RGB candidate leaves unedited bytes unchanged");
            }
        }

        private static void CandidateRejectsInvalidSlotAndSignature()
        {
            byte[] current = CreateRgbBlock();
            Throws<ArgumentOutOfRangeException>(
                delegate
                {
                    F87ProWiredRgbLightingService.CreateCandidate(
                        current,
                        F87ProWiredRgbLightingService.RgbSlotCount,
                        new F87RgbColor(1, 2, 3));
                },
                "RGB slots above the observed range are rejected");

            byte[] invalid = (byte[])current.Clone();
            invalid[0x1FB] = 0;
            Throws<ArgumentException>(
                delegate
                {
                    F87ProWiredRgbLightingService.CreateCandidate(
                        invalid,
                        0,
                        new F87RgbColor(1, 2, 3));
                },
                "an RGB block without the validated signature is rejected");
        }

        private static void EndpointAndFingerprintAreGates()
        {
            FakeFeatureTransport transport =
                new FakeFeatureTransport(CreateRgbBlock());
            string directory = CreateTempDirectory();
            try
            {
                F87ProWiredRgbLightingService service =
                    new F87ProWiredRgbLightingService(transport, directory);
                byte[] current = CreateRgbBlock();
                byte[] candidate =
                    F87ProWiredRgbLightingService.CreateCandidate(
                        current,
                        2,
                        new F87RgbColor(4, 5, 6));

                Throws<ArgumentException>(
                    delegate
                    {
                        service.ApplyAsync(
                            CreateWrongEndpoint(),
                            current,
                            candidate,
                            TimeSpan.FromSeconds(2),
                            CancellationToken.None)
                            .GetAwaiter()
                            .GetResult();
                    },
                    "the RGB service rejects an unrelated HID collection");
                Equal(0, transport.SetCount + transport.GetCount,
                    "wrong endpoints never reach the RGB transport");

                transport.Fingerprint = new byte[]
                {
                    0x03, 0x00, 0x00, 0x00, 0x01, 0x0C
                };
                Throws<InvalidDataException>(
                    delegate
                    {
                        service.ApplyAsync(
                            CreateEndpoint(),
                            current,
                            candidate,
                            TimeSpan.FromSeconds(2),
                            CancellationToken.None)
                            .GetAwaiter()
                            .GetResult();
                    },
                    "a fingerprint mismatch stops before the RGB read and write");
                Equal(0, transport.WriteCount,
                    "a fingerprint mismatch never sends SetRgb");
            }
            finally
            {
                DeleteDirectory(directory);
            }
        }

        private static void StaleBaselineDoesNotWrite()
        {
            byte[] current = CreateRgbBlock();
            byte[] stale = (byte[])current.Clone();
            stale[F87ProWiredRgbLightingService.RgbDataOffset] ^= 0x01;
            byte[] candidate =
                F87ProWiredRgbLightingService.CreateCandidate(
                    stale,
                    4,
                    new F87RgbColor(7, 8, 9));
            FakeFeatureTransport transport = new FakeFeatureTransport(current);
            string directory = CreateTempDirectory();
            try
            {
                Throws<InvalidOperationException>(
                    delegate
                    {
                        new F87ProWiredRgbLightingService(transport, directory)
                            .ApplyAsync(
                                CreateEndpoint(),
                                stale,
                                candidate,
                                TimeSpan.FromSeconds(2),
                                CancellationToken.None)
                            .GetAwaiter()
                            .GetResult();
                    },
                    "a changed RGB baseline is rejected before writing");
                Equal(0, transport.WriteCount,
                    "a stale RGB baseline never sends SetRgb");
            }
            finally
            {
                DeleteDirectory(directory);
            }
        }

        private static void UnchangedCandidateDoesNotWrite()
        {
            byte[] current = CreateRgbBlock();
            FakeFeatureTransport transport = new FakeFeatureTransport(current);
            string directory = CreateTempDirectory();
            try
            {
                F87ProWiredRgbLightingResult result =
                    new F87ProWiredRgbLightingService(transport, directory)
                        .ApplyAsync(
                            CreateEndpoint(),
                            current,
                            current,
                            TimeSpan.FromSeconds(2),
                            CancellationToken.None)
                        .GetAwaiter()
                        .GetResult();
                True(!result.Changed && result.ReadbackVerified,
                    "an unchanged RGB candidate completes without a write");
                Equal(0, transport.WriteCount,
                    "an unchanged RGB candidate does not send SetRgb");
                True(String.IsNullOrEmpty(result.BackupPath),
                    "an unchanged RGB candidate does not create a backup");
            }
            finally
            {
                DeleteDirectory(directory);
            }
        }

        private static void SuccessfulWriteBacksUpAndReadsBack()
        {
            byte[] current = CreateRgbBlock();
            byte[] candidate =
                F87ProWiredRgbLightingService.CreateCandidate(
                    current,
                    8,
                    new F87RgbColor(0xA0, 0xB0, 0xC0));
            FakeFeatureTransport transport = new FakeFeatureTransport(current);
            string directory = CreateTempDirectory();
            try
            {
                F87ProWiredRgbLightingResult result =
                    new F87ProWiredRgbLightingService(transport, directory)
                        .ApplyAsync(
                            CreateEndpoint(),
                            current,
                            candidate,
                            TimeSpan.FromSeconds(3),
                            CancellationToken.None)
                        .GetAwaiter()
                        .GetResult();
                True(result.Changed && result.ReadbackVerified,
                    "a successful RGB transaction reports a verified change");
                Equal(1, transport.WriteCount,
                    "a successful RGB transaction sends one SetRgb frame");
                True(ArraysEqual(candidate, transport.RgbPayload),
                    "the fake device retains the candidate RGB block");
                True(File.Exists(result.BackupPath),
                    "a successful RGB transaction writes a backup");
                True(ArraysEqual(current, File.ReadAllBytes(result.BackupPath)),
                    "the RGB backup contains the original block");
            }
            finally
            {
                DeleteDirectory(directory);
            }
        }

        private static void MismatchedReadbackRollsBack()
        {
            byte[] current = CreateRgbBlock();
            byte[] candidate =
                F87ProWiredRgbLightingService.CreateCandidate(
                    current,
                    12,
                    new F87RgbColor(0x10, 0x20, 0x30));
            FakeFeatureTransport transport = new FakeFeatureTransport(current)
            {
                CorruptReadbackAfterWrite = true
            };
            string directory = CreateTempDirectory();
            try
            {
                F87ProWiredRgbLightingException error =
                    Throws<F87ProWiredRgbLightingException>(
                        delegate
                        {
                            new F87ProWiredRgbLightingService(
                                transport,
                                directory)
                                .ApplyAsync(
                                    CreateEndpoint(),
                                    current,
                                    candidate,
                                    TimeSpan.FromSeconds(3),
                                    CancellationToken.None)
                                .GetAwaiter()
                                .GetResult();
                        },
                        "a mismatched RGB readback raises a transaction exception");
                True(error.RollbackComplete,
                    "a mismatched RGB readback is followed by a verified rollback");
                Equal(2, transport.WriteCount,
                    "a mismatched RGB readback sends one write and one rollback");
                True(ArraysEqual(current, transport.RgbPayload),
                    "a verified RGB rollback restores the original block");
                True(File.Exists(error.BackupPath),
                    "a failed RGB transaction keeps the backup path");
            }
            finally
            {
                DeleteDirectory(directory);
            }
        }

        private static void FailedRollbackReportsUnknownState()
        {
            byte[] current = CreateRgbBlock();
            byte[] candidate =
                F87ProWiredRgbLightingService.CreateCandidate(
                    current,
                    14,
                    new F87RgbColor(0x40, 0x50, 0x60));
            FakeFeatureTransport transport = new FakeFeatureTransport(current)
            {
                CorruptReadbackAfterWrite = true,
                FailWriteNumber = 2
            };
            string directory = CreateTempDirectory();
            try
            {
                F87ProWiredRgbLightingException error =
                    Throws<F87ProWiredRgbLightingException>(
                        delegate
                        {
                            new F87ProWiredRgbLightingService(
                                transport,
                                directory)
                                .ApplyAsync(
                                    CreateEndpoint(),
                                    current,
                                    candidate,
                                    TimeSpan.FromSeconds(3),
                                    CancellationToken.None)
                                .GetAwaiter()
                                .GetResult();
                        },
                        "a failed RGB rollback raises a transaction exception");
                True(!error.RollbackComplete,
                    "a failed RGB rollback leaves device state explicitly unknown");
                True(ArraysEqual(candidate, transport.RgbPayload),
                    "a failed RGB rollback preserves the candidate state in the fake device");
                int requests = transport.SetCount;
                Throws<InvalidOperationException>(delegate
                {
                    new F87ProWiredRgbLightingService(transport, directory).ApplyAsync(
                        CreateEndpoint(), current, candidate, TimeSpan.FromSeconds(3),
                        CancellationToken.None).GetAwaiter().GetResult();
                }, "pending palette recovery blocks another instance");
                Equal(requests, transport.SetCount, "palette lockout precedes HID");
                transport.FailWriteNumber = null;
                F87RecoveryService recovery = new F87RecoveryService(transport, directory, directory);
                True(recovery.Inspect(CreateEndpoint()) == F87RecoveryKind.Palette, "detect palette");
                recovery.RecoverAsync(
                    CreateEndpoint(), F87RecoveryKind.Palette, TimeSpan.FromSeconds(3),
                    CancellationToken.None).GetAwaiter().GetResult();
                True(ArraysEqual(current, transport.RgbPayload), "palette recovery verifies original bytes");
                True(!File.Exists(DeviceWriteRecovery.GetPath(CreateEndpoint())),
                    "palette recovery clears shared lockout");
            }
            finally
            {
                DeleteDirectory(directory);
            }
        }

        private static HidEndpoint CreateEndpoint()
        {
            return new HidEndpoint(
                "f87-wired-rgb-test",
                0x258A,
                0x010C,
                0xFF00,
                0x0001,
                0,
                0,
                F87ProWiredFeatureCodec.FullRequestLength);
        }

        private static HidEndpoint CreateWrongEndpoint()
        {
            return new HidEndpoint(
                "f87-wrong-rgb-test",
                0x258A,
                0x010C,
                0xFF02,
                0x0002,
                20,
                20,
                0);
        }

        private static byte[] CreateRgbBlock()
        {
            byte[] rgb = new byte[F87ProWiredFeatureCodec.RgbLength];
            rgb[F87ProWiredRgbLightingService.RgbDataOffset] = 0x11;
            rgb[F87ProWiredRgbLightingService.RgbDataOffset + 1] = 0x22;
            rgb[F87ProWiredRgbLightingService.RgbDataOffset + 2] = 0x33;
            rgb[0x1FA] = 0x5A;
            rgb[0x1FB] = 0xA5;
            return rgb;
        }

        private static string CreateTempDirectory()
        {
            string path = Path.Combine(
                Path.GetTempPath(),
                "pulsedrive-f87-wired-rgb-" +
                Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(path);
            return path;
        }

        private static void DeleteDirectory(string path)
        {
            try
            {
                if (Directory.Exists(path))
                {
                    Directory.Delete(path, true);
                }
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }

        private static bool ArraysEqual(byte[] left, byte[] right)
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

        private static void True(bool condition, string message)
        {
            _assertions++;
            if (!condition)
            {
                throw new InvalidOperationException(
                    "Assertion failed: " + message);
            }
        }

        private static void Equal<T>(
            T expected,
            T actual,
            string message)
        {
            _assertions++;
            if (!Object.Equals(expected, actual))
            {
                throw new InvalidOperationException(
                    "Assertion failed: " + message +
                    "; expected " + expected + ", actual " + actual);
            }
        }

        private static TException Throws<TException>(
            Action action,
            string message)
            where TException : Exception
        {
            _assertions++;
            try
            {
                action();
            }
            catch (TException error)
            {
                return error;
            }
            throw new InvalidOperationException(
                "Assertion failed: " + message +
                "; expected " + typeof(TException).Name);
        }

        private sealed class FakeFeatureTransport :
            IHidFeatureReportTransport
        {
            public FakeFeatureTransport(byte[] rgbPayload)
            {
                RgbPayload = (byte[])rgbPayload.Clone();
                Fingerprint = new byte[]
                {
                    0x03, 0x00, 0x00, 0x00, 0x01, 0x0B
                };
            }

            public byte[] Fingerprint;
            public byte[] RgbPayload;
            public bool CorruptReadbackAfterWrite;
            public int? FailWriteNumber;
            public int SetCount;
            public int GetCount;
            public int WriteCount;

            private byte[] _pending;
            private F87ProWiredFeatureCommand _pendingCommand;

            public Task<byte[]> GetFeatureReportAsync(
                HidEndpoint endpoint,
                byte reportId,
                TimeSpan timeout,
                CancellationToken cancellationToken)
            {
                GetCount++;
                if (cancellationToken.IsCancellationRequested)
                {
                    return Task.FromCanceled<byte[]>(cancellationToken);
                }
                if (reportId != F87ProWiredFeatureCodec.ReportId ||
                    _pending == null)
                {
                    return Task.FromException<byte[]>(
                        new InvalidDataException("Unexpected feature read."));
                }

                byte[] result = (byte[])_pending.Clone();
                _pending = null;
                if (_pendingCommand == F87ProWiredFeatureCommand.GetRgb &&
                    CorruptReadbackAfterWrite &&
                    WriteCount > 0)
                {
                    CorruptReadbackAfterWrite = false;
                    result[8 + F87ProWiredRgbLightingService.RgbDataOffset] ^= 0x01;
                }
                return Task.FromResult(result);
            }

            public Task SetFeatureReportAsync(
                HidEndpoint endpoint,
                byte[] report,
                TimeSpan timeout,
                CancellationToken cancellationToken)
            {
                SetCount++;
                if (cancellationToken.IsCancellationRequested)
                {
                    return Task.FromCanceled(cancellationToken);
                }
                if (report == null ||
                    report.Length != F87ProWiredFeatureCodec.FullRequestLength ||
                    report[0] != F87ProWiredFeatureCodec.ReportId)
                {
                    return Task.FromException(
                        new InvalidDataException("Invalid feature request."));
                }

                byte[] body = new byte[
                    F87ProWiredFeatureCodec.RequestBodyLength];
                Buffer.BlockCopy(report, 1, body, 0, body.Length);
                F87ProWiredFeatureCommand command =
                    (F87ProWiredFeatureCommand)body[0];
                byte sub = body[1];
                if (command == F87ProWiredFeatureCommand.SetRgb)
                {
                    if (sub != 0 ||
                        body[2] != 0 ||
                        body[3] != 1 ||
                        body[4] != 0 ||
                        body[5] != 0 ||
                        body[6] != 2)
                    {
                        return Task.FromException(
                            new InvalidDataException(
                                "Unexpected SetRgb header."));
                    }
                    WriteCount++;
                    if (FailWriteNumber.HasValue &&
                        FailWriteNumber.Value == WriteCount)
                    {
                        return Task.FromException(
                            new IOException("Simulated SetRgb failure."));
                    }
                    Buffer.BlockCopy(
                        body,
                        F87ProWiredFeatureCodec.HeaderLength,
                        RgbPayload,
                        0,
                        RgbPayload.Length);
                    return Task.FromResult(0);
                }

                int length;
                byte[] payload;
                if (command == F87ProWiredFeatureCommand.GetFingerprint &&
                    sub == 1)
                {
                    length = F87ProWiredFeatureCodec.FingerprintLength;
                    payload = Fingerprint;
                }
                else if (command == F87ProWiredFeatureCommand.GetRgb &&
                    sub == 0)
                {
                    length = F87ProWiredFeatureCodec.RgbLength;
                    payload = RgbPayload;
                }
                else
                {
                    return Task.FromException(
                        new InvalidDataException(
                            "Unexpected F87 RGB command."));
                }

                byte[] expected = F87ProWiredFeatureCodec.CreateReadFrame(
                    command,
                    sub,
                    length,
                    0);
                if (!ArraysEqual(body, expected))
                {
                    return Task.FromException(
                        new InvalidDataException(
                            "Unexpected F87 RGB read frame."));
                }
                _pendingCommand = command;
                _pending = CreateReply(command, sub, payload);
                return Task.FromResult(0);
            }

            private static byte[] CreateReply(
                F87ProWiredFeatureCommand command,
                byte sub,
                byte[] payload)
            {
                byte[] report = new byte[
                    F87ProWiredFeatureCodec.FullRequestLength];
                report[0] = F87ProWiredFeatureCodec.ReportId;
                report[1] = (byte)command;
                report[2] = sub;
                report[3] = 0;
                report[4] = 1;
                report[5] = 0;
                report[6] = (byte)payload.Length;
                report[7] = (byte)(payload.Length >> 8);
                Buffer.BlockCopy(payload, 0, report, 8, payload.Length);
                return report;
            }

            private static bool ArraysEqual(byte[] left, byte[] right)
            {
                if (left.Length != right.Length)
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
}
