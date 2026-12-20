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
    internal static class F87ProWiredLightingServiceTests
    {
        private static int _assertions;

        public static int Run()
        {
            _assertions = 0;
            CandidateChangesOnlyObservedFields();
            CandidateRejectsUnsupportedValues();
            SleepUsesOfficialHardwareValues();
            EndpointAndFingerprintAreGates();
            StaleBaselineDoesNotWrite();
            UnchangedCandidateDoesNotWrite();
            SuccessfulWriteBacksUpAndReadsBack();
            MismatchedReadbackRollsBack();
            FailedRollbackReportsUnknownState();
            KeyColorTransactions();
            return _assertions;
        }

        private static void KeyColorTransactions()
        {
            for (int fault = 0; fault < 5; fault++)
            {
                byte[] baseline = new byte[384];
                for (int i = 0; i < baseline.Length; i++) baseline[i] = (byte)(i * 13);
                FakeFeatureTransport transport = new FakeFeatureTransport(CreateLedBlock())
                {
                    Colors = (byte[])baseline.Clone(),
                    CorruptColorReadback = fault == 1 || fault == 2,
                    FailWriteNumber = fault == 2 ? (int?)2 : null
                };
                if (fault == 3) transport.Fingerprint[0] ^= 0x80;
                if (fault == 4) transport.Colors[15] ^= 1;
                string directory = CreateTempDirectory();
                try
                {
                    F87ProWiredKeyColorService service = new F87ProWiredKeyColorService(transport, directory);
                    Dictionary<int, F87RgbColor> changes = new Dictionary<int, F87RgbColor>();
                    changes.Add(90, new F87RgbColor(12, 34, 56));
                    Action apply = delegate
                    {
                        service.ApplyAsync(CreateEndpoint(), baseline, changes,
                            TimeSpan.FromSeconds(3), CancellationToken.None).GetAwaiter().GetResult();
                    };
                    if (fault == 0)
                    {
                        apply();
                        Equal((byte)12, transport.Colors[90], "06 colors use planar red");
                        Equal((byte)34, transport.Colors[216], "06 colors use 126-byte green stride");
                        Equal((byte)56, transport.Colors[342], "06 colors use 126-byte blue stride");
                        for (int i = 0; i < baseline.Length; i++)
                            if (i != 90 && i != 216 && i != 342)
                                Equal(baseline[i], transport.Colors[i], "06 preserves unknown and tail bytes");
                        byte[] observed = new F87ProWiredReadService(transport).ReadKeyColorsAsync(
                            CreateEndpoint(), TimeSpan.FromSeconds(3), CancellationToken.None).GetAwaiter().GetResult();
                        True(ArraysEqual(observed, transport.Colors), "86 reads complete colors with identity validation");
                    }
                    else if (fault < 3)
                    {
                        F87ProWiredKeyColorException error = Throws<F87ProWiredKeyColorException>(
                            apply, "color readback fault enters recovery");
                        Equal(fault == 1, error.RollbackComplete, "color rollback result is explicit");
                        if (fault == 2)
                        {
                            int requests = transport.SetCount;
                            Throws<InvalidOperationException>(apply, "pending colors block next instance");
                            Equal(requests, transport.SetCount, "color lockout precedes HID");
                            transport.FailWriteNumber = null;
                            F87RecoveryService recovery = new F87RecoveryService(transport, directory, directory);
                            True(recovery.Inspect(CreateEndpoint()) == F87RecoveryKind.Colors, "detect planar colors");
                            recovery.RecoverAsync(CreateEndpoint(), F87RecoveryKind.Colors,
                                TimeSpan.FromSeconds(3), CancellationToken.None).GetAwaiter().GetResult();
                        }
                        True(ArraysEqual(baseline, transport.Colors), "color failure restores complete baseline");
                    }
                    else
                    {
                        if (fault == 3) Throws<InvalidDataException>(apply, "wrong identity blocks color write");
                        else Throws<InvalidOperationException>(apply, "stale colors block write");
                        Equal(0, transport.WriteCount, "identity and stale baseline never write");
                    }
                }
                finally { DeleteDirectory(directory); }
            }
        }

        private static void CandidateChangesOnlyObservedFields()
        {
            byte[] current = CreateLedBlock();
            byte[] candidate =
                F87ProWiredLightingService.CreateCandidate(
                    current,
                    4,
                    18,
                    15);

            Equal((byte)4, candidate[0x03],
                "the LED candidate changes the observed debounce field");
            Equal((byte)18, candidate[0x0A],
                "the LED candidate changes the observed effect field");
            Equal((byte)30, candidate[0x18],
                "the LED candidate changes the observed sleep field");
            Equal((byte)0x5A, candidate[0x7E],
                "the LED candidate preserves the first block signature byte");
            Equal((byte)0xA5, candidate[0x7F],
                "the LED candidate preserves the second block signature byte");
            for (int index = 0; index < candidate.Length; index++)
            {
                if (index == 0x03 || index == 0x0A || index == 0x18)
                {
                    continue;
                }
                Equal(current[index], candidate[index],
                    "the LED candidate leaves unedited bytes unchanged");
            }
        }

        private static void CandidateRejectsUnsupportedValues()
        {
            byte[] current = CreateLedBlock();
            Throws<ArgumentOutOfRangeException>(
                delegate
                {
                    F87ProWiredLightingService.CreateCandidate(
                        current,
                        null,
                        0,
                        null);
                },
                "effect zero is not an observed writable value");
            Throws<ArgumentOutOfRangeException>(
                delegate
                {
                    F87ProWiredLightingService.CreateCandidate(
                        current,
                        null,
                        19,
                        null);
                },
                "effect values above the observed range are rejected");
            Throws<ArgumentOutOfRangeException>(
                delegate
                {
                    F87ProWiredLightingService.CreateCandidate(
                        current,
                        5,
                        null,
                        null);
                },
                "debounce values above the observed range are rejected");
            Throws<ArgumentOutOfRangeException>(
                delegate
                {
                    F87ProWiredLightingService.CreateCandidate(
                        current,
                        null,
                        null,
                        7);
                },
                "unsupported sleep values are rejected");
        }

        private static void SleepUsesOfficialHardwareValues()
        {
            // Current F87PRO KB.ini SleepUI seconds and SleepHW, respectively.
            int[] seconds = { 60, 90, 120, 180, 240, 300, 600, 900, 1200 };
            byte[] hardware = { 2, 3, 4, 6, 8, 10, 20, 30, 40 };
            byte[] current = CreateLedBlock();
            for (int index = 0; index < seconds.Length; index++)
            {
                decimal minutes = seconds[index] / 60m;
                byte[] candidate = F87ProWiredLightingService.CreateCandidate(
                    current, null, null, minutes);
                Equal(hardware[index], candidate[0x18],
                    "official sleep selection is converted from minutes to its hardware byte");
                for (int offset = 0; offset < candidate.Length; offset++)
                    Equal(offset == 0x18 ? hardware[index] : current[offset], candidate[offset],
                        "sleep conversion preserves every unrelated LED byte");
            }
            foreach (decimal minutes in new decimal[] { -1, 0, 1.25m, 2.5m, 7, 30, Decimal.MaxValue })
            {
                Throws<ArgumentOutOfRangeException>(delegate
                {
                    F87ProWiredLightingService.CreateCandidate(current, null, null, minutes);
                }, "values outside the official sleep table are rejected");
            }
        }

        private static void EndpointAndFingerprintAreGates()
        {
            FakeFeatureTransport transport = new FakeFeatureTransport(
                CreateLedBlock());
            string directory = CreateTempDirectory();
            try
            {
                F87ProWiredLightingService service =
                    new F87ProWiredLightingService(transport, directory);
                byte[] current = CreateLedBlock();
                byte[] candidate =
                    F87ProWiredLightingService.CreateCandidate(
                        current,
                        null,
                        4,
                        null);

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
                    "the LED service rejects an unrelated HID collection");
                Equal(0, transport.SetCount + transport.GetCount,
                    "wrong endpoints never reach the transport");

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
                    "a fingerprint mismatch stops before LED reads and writes");
                Equal(0, transport.WriteCount,
                    "a fingerprint mismatch never sends SetLed");
            }
            finally
            {
                DeleteDirectory(directory);
            }
        }

        private static void StaleBaselineDoesNotWrite()
        {
            byte[] current = CreateLedBlock();
            byte[] stale = (byte[])current.Clone();
            stale[0x0A] = 2;
            byte[] candidate =
                F87ProWiredLightingService.CreateCandidate(
                    stale,
                    null,
                    4,
                    null);
            FakeFeatureTransport transport = new FakeFeatureTransport(current);
            string directory = CreateTempDirectory();
            try
            {
                Throws<InvalidOperationException>(
                    delegate
                    {
                        new F87ProWiredLightingService(transport, directory)
                            .ApplyAsync(
                                CreateEndpoint(),
                                stale,
                                candidate,
                                TimeSpan.FromSeconds(2),
                                CancellationToken.None)
                            .GetAwaiter()
                            .GetResult();
                    },
                    "a changed LED baseline is rejected before writing");
                Equal(0, transport.WriteCount,
                    "a stale LED baseline never sends SetLed");
            }
            finally
            {
                DeleteDirectory(directory);
            }
        }

        private static void UnchangedCandidateDoesNotWrite()
        {
            byte[] current = CreateLedBlock();
            FakeFeatureTransport transport = new FakeFeatureTransport(current);
            string directory = CreateTempDirectory();
            try
            {
                F87ProWiredLightingResult result =
                    new F87ProWiredLightingService(transport, directory)
                        .ApplyAsync(
                            CreateEndpoint(),
                            current,
                            current,
                            TimeSpan.FromSeconds(2),
                            CancellationToken.None)
                        .GetAwaiter()
                        .GetResult();
                True(!result.Changed && result.ReadbackVerified,
                    "an unchanged candidate completes without a write");
                Equal(0, transport.WriteCount,
                    "an unchanged candidate does not send SetLed");
                True(String.IsNullOrEmpty(result.BackupPath),
                    "an unchanged candidate does not create a backup");
            }
            finally
            {
                DeleteDirectory(directory);
            }
        }

        private static void SuccessfulWriteBacksUpAndReadsBack()
        {
            byte[] current = CreateLedBlock();
            byte[] candidate =
                F87ProWiredLightingService.CreateCandidate(
                    current,
                    3,
                    9,
                    20);
            FakeFeatureTransport transport = new FakeFeatureTransport(current);
            string directory = CreateTempDirectory();
            try
            {
                F87ProWiredLightingResult result =
                    new F87ProWiredLightingService(transport, directory)
                        .ApplyAsync(
                            CreateEndpoint(),
                            current,
                            candidate,
                            TimeSpan.FromSeconds(3),
                            CancellationToken.None)
                        .GetAwaiter()
                        .GetResult();
                True(result.Changed && result.ReadbackVerified,
                    "a successful LED transaction reports a verified change");
                Equal(1, transport.WriteCount,
                    "a successful LED transaction sends one SetLed frame");
                True(ArraysEqual(candidate, transport.LedPayload),
                    "the fake device retains the candidate LED block");
                True(File.Exists(result.BackupPath),
                    "a successful LED transaction writes a backup");
                True(ArraysEqual(
                    current,
                    File.ReadAllBytes(result.BackupPath)),
                    "the backup contains the original LED block");
            }
            finally
            {
                DeleteDirectory(directory);
            }
        }

        private static void MismatchedReadbackRollsBack()
        {
            byte[] current = CreateLedBlock();
            byte[] candidate =
                F87ProWiredLightingService.CreateCandidate(
                    current,
                    null,
                    12,
                    null);
            FakeFeatureTransport transport = new FakeFeatureTransport(current)
            {
                CorruptReadbackAfterWrite = true
            };
            string directory = CreateTempDirectory();
            try
            {
                F87ProWiredLightingException error = Throws<
                    F87ProWiredLightingException>(
                    delegate
                    {
                        new F87ProWiredLightingService(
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
                    "a mismatched LED readback raises a transaction exception");
                True(error.RollbackComplete,
                    "a mismatched LED readback is followed by a verified rollback");
                Equal(2, transport.WriteCount,
                    "a mismatched LED readback sends one write and one rollback");
                True(ArraysEqual(current, transport.LedPayload),
                    "a verified rollback restores the original LED block");
                True(File.Exists(error.BackupPath),
                    "a failed LED transaction keeps the backup path");
            }
            finally
            {
                DeleteDirectory(directory);
            }
        }

        private static void FailedRollbackReportsUnknownState()
        {
            byte[] current = CreateLedBlock();
            byte[] candidate =
                F87ProWiredLightingService.CreateCandidate(
                    current,
                    null,
                    13,
                    null);
            FakeFeatureTransport transport = new FakeFeatureTransport(current)
            {
                CorruptReadbackAfterWrite = true,
                FailWriteNumber = 2
            };
            string directory = CreateTempDirectory();
            try
            {
                F87ProWiredLightingException error = Throws<
                    F87ProWiredLightingException>(
                    delegate
                    {
                        new F87ProWiredLightingService(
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
                    "a failed LED rollback raises a transaction exception");
                True(!error.RollbackComplete,
                    "a failed rollback leaves the device state explicitly unknown");
                True(ArraysEqual(candidate, transport.LedPayload),
                    "a failed rollback preserves the candidate state in the fake device");
                int count = transport.SetCount;
                Throws<InvalidOperationException>(delegate
                {
                    new F87ProWiredLightingService(transport, directory).ApplyAsync(
                        CreateEndpoint(), current, candidate, TimeSpan.FromSeconds(3),
                        CancellationToken.None).GetAwaiter().GetResult();
                }, "a new instance refuses writes while LED recovery is pending");
                Equal(count, transport.SetCount, "pending recovery blocks before HID");
                string journal = error.BackupPath + ".recovery";
                byte[] saved = File.ReadAllBytes(error.BackupPath);
                byte[] corrupt = (byte[])saved.Clone();
                corrupt[20] ^= 1;
                File.WriteAllBytes(error.BackupPath, corrupt);
                Throws<InvalidDataException>(delegate
                {
                    new F87ProWiredLightingService(transport, directory).RecoverInterruptedApplyAsync(
                        CreateEndpoint(), journal, TimeSpan.FromSeconds(3),
                        CancellationToken.None).GetAwaiter().GetResult();
                }, "tampered LED backup cannot be restored");
                Equal(count, transport.SetCount, "backup hash validation precedes HID");
                File.WriteAllBytes(error.BackupPath, saved);
                transport.FailWriteNumber = null;
                F87RecoveryService recovery = new F87RecoveryService(transport, directory, directory);
                True(recovery.Inspect(CreateEndpoint()) == F87RecoveryKind.Lighting, "detect LED journal");
                Throws<InvalidOperationException>(delegate
                {
                    recovery.RecoverAsync(CreateEndpoint(), F87RecoveryKind.Palette, TimeSpan.FromSeconds(3),
                        CancellationToken.None).GetAwaiter().GetResult();
                }, "unrelated recovery cannot be used");
                byte[] valid = File.ReadAllBytes(journal);
                File.AppendAllText(journal, "changed");
                Throws<InvalidDataException>(delegate { recovery.Inspect(CreateEndpoint()); }, "journal digest mismatch");
                Equal(count, transport.SetCount, "misrouted and damaged journals never use HID");
                File.WriteAllBytes(journal, valid);
                recovery.RecoverAsync(
                    CreateEndpoint(), F87RecoveryKind.Lighting, TimeSpan.FromSeconds(3),
                    CancellationToken.None).GetAwaiter().GetResult();
                True(recovery.Inspect(CreateEndpoint()) == F87RecoveryKind.None, "recovery is complete");
                True(ArraysEqual(current, transport.LedPayload), "explicit recovery restores exact LED bytes");
                True(!File.Exists(DeviceWriteRecovery.GetPath(CreateEndpoint())),
                    "verified LED recovery clears cross-service lockout");
            }
            finally
            {
                DeleteDirectory(directory);
            }
        }

        private static HidEndpoint CreateEndpoint()
        {
            return new HidEndpoint(
                "f87-wired-lighting-test",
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
                "f87-wrong-lighting-test",
                0x258A,
                0x010C,
                0xFF02,
                0x0002,
                20,
                20,
                0);
        }

        private static byte[] CreateLedBlock()
        {
            byte[] led = new byte[F87ProWiredFeatureCodec.LedLength];
            led[0x03] = 2;
            led[0x0A] = 3;
            led[0x18] = 10;
            led[0x7E] = 0x5A;
            led[0x7F] = 0xA5;
            return led;
        }

        private static string CreateTempDirectory()
        {
            string path = Path.Combine(
                Path.GetTempPath(),
                "pulsedrive-f87-wired-led-" +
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
            public FakeFeatureTransport(byte[] ledPayload)
            {
                LedPayload = (byte[])ledPayload.Clone();
                Fingerprint = new byte[]
                {
                    0x03, 0x00, 0x00, 0x00, 0x01, 0x0B
                };
            }

            public byte[] Fingerprint;
            public byte[] LedPayload;
            public byte[] Colors;
            public bool CorruptColorReadback;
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
                    return Task.FromCanceled<byte[]>(
                        cancellationToken);
                }
                if (reportId != F87ProWiredFeatureCodec.ReportId ||
                    _pending == null)
                {
                    return Task.FromException<byte[]>(
                        new InvalidDataException("Unexpected feature read."));
                }

                byte[] result = (byte[])_pending.Clone();
                _pending = null;
                if (_pendingCommand == F87ProWiredFeatureCommand.GetKeyColors &&
                    CorruptColorReadback && WriteCount > 0)
                {
                    CorruptColorReadback = false;
                    result[8 + 90] ^= 1;
                }
                if (_pendingCommand == F87ProWiredFeatureCommand.GetLed &&
                    CorruptReadbackAfterWrite &&
                    WriteCount > 0)
                {
                    CorruptReadbackAfterWrite = false;
                    result[8 + 0x0A] ^= 0x01;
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
                if (command == F87ProWiredFeatureCommand.SetKeyColors)
                {
                    WriteCount++;
                    if (FailWriteNumber == WriteCount)
                        return Task.FromException(new IOException("Simulated color write failure."));
                    if (body[5] != 0x80 || body[6] != 1 || body[1] != 0)
                        return Task.FromException(new InvalidDataException("Unexpected color length or layer."));
                    Buffer.BlockCopy(body, 7, Colors, 0, 384);
                    return Task.FromResult(0);
                }
                if (command == F87ProWiredFeatureCommand.GetKeyColors)
                {
                    _pendingCommand = command;
                    _pending = CreateReply(command, body[1], Colors);
                    return Task.FromResult(0);
                }
                byte sub = body[1];
                if (command == F87ProWiredFeatureCommand.SetLed)
                {
                    if (sub != 0 ||
                        body[2] != 0 ||
                        body[3] != 1 ||
                        body[4] != 0 ||
                        body[5] != F87ProWiredFeatureCodec.LedLength ||
                        body[6] != 0)
                    {
                        return Task.FromException(
                            new InvalidDataException(
                                "Unexpected SetLed header."));
                    }
                    WriteCount++;
                    if (FailWriteNumber.HasValue &&
                        FailWriteNumber.Value == WriteCount)
                    {
                        return Task.FromException(
                            new IOException("Simulated SetLed failure."));
                    }
                    Buffer.BlockCopy(
                        body,
                        F87ProWiredFeatureCodec.HeaderLength,
                        LedPayload,
                        0,
                        LedPayload.Length);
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
                else if (command == F87ProWiredFeatureCommand.GetLed &&
                    sub == 0)
                {
                    length = F87ProWiredFeatureCodec.LedLength;
                    payload = LedPayload;
                }
                else
                {
                    return Task.FromException(
                        new InvalidDataException(
                            "Unexpected F87 lighting command."));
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
                            "Unexpected F87 lighting read frame."));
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
        }
    }
}
