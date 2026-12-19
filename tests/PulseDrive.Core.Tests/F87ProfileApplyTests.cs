using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using PulseDrive.Core.Devices.Aula;
using PulseDrive.Core.Profiles;
using PulseDrive.Core.Protocols.Aula;
using PulseDrive.Core.Transport;

namespace PulseDrive.Core.Tests
{
    public static class F87ProfileApplyTests
    {
        private static int _assertions;
        private static Action<bool, string> _assert;

        public static int Run(Action<bool, string> assert)
        {
            if (assert == null)
            {
                throw new ArgumentNullException("assert");
            }

            _assertions = 0;
            _assert = assert;
            try
            {
                ProfileApplyUsesOneTransactionAndPreservesOtherBytes();
                UnchangedProfileDoesNotWriteOrCreateBackup();
                SingleColorProfileRequiresColorRecovery();
                InvalidWirelessIdentityStopsBeforeWrite();
                InvalidConnectionStopsSettingsRead();
                CancelledConfigurationTransactionRestoresAndRethrows();
                StaleBaselineIsRejectedWithoutWrites();
                ReadWaitsForTheSameEndpointTransactionGate();
                TurningLightingOffPreservesUnmappedEffectData();
                UnknownConfigurationValuesRemainUnknown();
                BoundedRefreshAndNinetySecondTimer();
                return _assertions;
            }
            finally
            {
                _assert = null;
            }
        }

        private static void ProfileApplyUsesOneTransactionAndPreservesOtherBytes()
        {
            string backupDirectory = CreateTemporaryDirectory();
            try
            {
                HidEndpoint endpoint = CreateEndpoint();
                FakeF87Transport transport = new FakeF87Transport(CreateKnownConfiguration(), backupDirectory);
                F87ProWirelessControlService service =
                    new F87ProWirelessControlService(transport, backupDirectory);
                F87ProWirelessConfiguration baseline = ReadBaseline(service, endpoint);
                Equal("07-05-44", BitConverter.ToString(transport.Commands.ToArray()),
                    "settings reads follow status, identity, then snapshot under one transaction");
                F87ProfileSettings settings = new F87ProfileSettings(
                    2,
                    4,
                    1,
                    true,
                    22,
                    5,
                    null);

                F87WirelessApplyResult result = service.ApplyProfileAsync(
                    endpoint,
                    baseline,
                    settings,
                    TimeSpan.FromSeconds(5),
                    CancellationToken.None).GetAwaiter().GetResult();

                Verify(result.Changed, "a changed profile reports that device writes were performed");
                Verify(File.Exists(result.BackupPath), "a profile transaction saves a readable backup");
                Verify(transport.BackupExistedBeforeFirstWrite, "the backup exists before the first write");
                Equal(10, transport.ConfigurationWriteCount, "all ten configuration reports use one batch");
                Equal(0, transport.PaletteWriteCount, "spectrum profiles do not send color palette data");
                Equal(1, transport.SaveCount, "all profile fields share one save command");
                Equal(2, transport.StatusReadCount, "apply repeats the connection observation once");
                Equal(2, transport.IdentityReadCount, "apply verifies identity before its baseline refresh");
                Equal((byte)7, transport.Commands[3], "apply begins with status");
                Equal((byte)5, transport.Commands[4], "apply queries identity after status");
                Equal((byte)0x44, transport.Commands[5], "apply reads the baseline after identity");

                IList<byte[]> expected = F87ProWirelessControlCodec.CreateSettingsWriteFrames(
                    baseline.CopyFrames(),
                    settings.EffectId,
                    settings.Brightness,
                    settings.Speed,
                    settings.SpectrumMode,
                    settings.SleepMinutes,
                    settings.DebounceMilliseconds);
                IList<byte[]> actual = result.Configuration.CopyFrames();
                for (int frameIndex = 0; frameIndex < F87ProWirelessControlCodec.ConfigurationFrameCount; frameIndex++)
                {
                    for (int byteIndex = 2; byteIndex < F87ProWirelessControlCodec.ReportLength - 1; byteIndex++)
                    {
                        Equal(
                            expected[frameIndex][byteIndex],
                            actual[frameIndex][byteIndex],
                            "profile update preserves all unselected configuration payload bytes");
                    }
                }
                Equal(2, result.Configuration.EffectId, "the new effect is read back");
                Equal(22, result.Configuration.SleepMinutes.Value, "sleep is read back");
                Equal(5, result.Configuration.DebounceMilliseconds.Value, "debounce is read back");
            }
            finally
            {
                DeleteTemporaryDirectory(backupDirectory);
            }
        }

        private static void UnchangedProfileDoesNotWriteOrCreateBackup()
        {
            string backupDirectory = CreateTemporaryDirectory();
            try
            {
                HidEndpoint endpoint = CreateEndpoint();
                FakeF87Transport transport = new FakeF87Transport(CreateKnownConfiguration(), backupDirectory);
                F87ProWirelessControlService service =
                    new F87ProWirelessControlService(transport, backupDirectory);
                F87ProWirelessConfiguration baseline = ReadBaseline(service, endpoint);
                F87ProfileSettings settings = new F87ProfileSettings(
                    1,
                    2,
                    2,
                    true,
                    10,
                    2,
                    null);

                F87WirelessApplyResult result = service.ApplyProfileAsync(
                    endpoint,
                    baseline,
                    settings,
                    TimeSpan.FromSeconds(3),
                    CancellationToken.None).GetAwaiter().GetResult();

                Verify(!result.Changed, "an identical readable profile is reported as a no-op");
                Verify(result.BackupPath == null, "a no-op does not claim a backup was created");
                Equal(0, transport.ConfigurationWriteCount, "a no-op sends no configuration frames");
                Equal(0, transport.SaveCount, "a no-op does not persist settings again");
                Equal(0, Directory.GetFiles(backupDirectory, "*.pdbak").Length, "a no-op creates no backup file");
            }
            finally
            {
                DeleteTemporaryDirectory(backupDirectory);
            }
        }

        private static void SingleColorProfileRequiresColorRecovery()
        {
            string backupDirectory = CreateTemporaryDirectory();
            try
            {
                HidEndpoint endpoint = CreateEndpoint();
                FakeF87Transport transport = new FakeF87Transport(CreateKnownConfiguration(), backupDirectory);
                F87ProWirelessControlService service =
                    new F87ProWirelessControlService(transport, backupDirectory);
                F87ProWirelessConfiguration baseline = ReadBaseline(service, endpoint);
                int readsBeforeRejection = transport.IdentityReadCount;
                F87RgbColor color = new F87RgbColor(12, 34, 56);
                F87ProfileSettings settings = new F87ProfileSettings(
                    1,
                    2,
                    2,
                    false,
                    10,
                    2,
                    color);

                Throws<NotSupportedException>(delegate
                {
                    service.ApplyProfileAsync(endpoint, baseline, settings,
                        TimeSpan.FromSeconds(8), CancellationToken.None).GetAwaiter().GetResult();
                }, "single-color upload is blocked until color backup/readback and recovery are proved");
                Throws<NotSupportedException>(delegate
                {
                    service.ApplyPerKeyColorsAsync(endpoint, baseline,
                        F87ProPerKeyColorMap.Create(color),
                        TimeSpan.FromSeconds(8), CancellationToken.None).GetAwaiter().GetResult();
                }, "per-key color upload has the same recovery requirement");
                Equal(0, transport.ConfigurationWriteCount, "color rejection does not write settings");
                Equal(0, transport.PaletteWriteCount, "color rejection does not write palette bytes");
                Equal(0, transport.SaveCount, "color rejection does not persist anything");
                Equal(readsBeforeRejection, transport.IdentityReadCount,
                    "color rejection happens before additional HID access");
            }
            finally
            {
                DeleteTemporaryDirectory(backupDirectory);
            }
        }

        private static void InvalidWirelessIdentityStopsBeforeWrite()
        {
            string backupDirectory = CreateTemporaryDirectory();
            try
            {
                HidEndpoint endpoint = CreateEndpoint();
                FakeF87Transport transport = new FakeF87Transport(CreateKnownConfiguration(), backupDirectory);
                F87ProWirelessControlService service =
                    new F87ProWirelessControlService(transport, backupDirectory);
                F87ProWirelessConfiguration baseline = ReadBaseline(service, endpoint);
                for (int fault = 1; fault <= 3; fault++)
                {
                    transport.IdentityFault = fault;
                    int reads = transport.SnapshotReadCount;
                    try
                    {
                        service.ApplySleepAsync(endpoint, baseline, 12,
                            TimeSpan.FromSeconds(2), CancellationToken.None).GetAwaiter().GetResult();
                        Verify(false, "bad identity must be refused");
                    }
                    catch (InvalidDataException) { Verify(fault < 3, "wrong/truncated identity rejected"); }
                    catch (TimeoutException) { Verify(fault == 3, "identity timeout propagated without retry"); }
                    Equal(reads, transport.SnapshotReadCount, "identity failure stops before baseline refresh");
                    Equal(0, transport.ConfigurationWriteCount, "identity failure sends no setting writes");
                    Equal(0, transport.SaveCount, "identity failure sends no save");
                }
                Equal(4, transport.IdentityReadCount,
                    "the initial read and each failed operation make one identity query");
            }
            finally
            {
                DeleteTemporaryDirectory(backupDirectory);
            }
        }

        private static void InvalidConnectionStopsSettingsRead()
        {
            string directory = CreateTemporaryDirectory();
            try
            {
                HidEndpoint endpoint = CreateEndpoint();
                FakeF87Transport waiting = new FakeF87Transport(CreateKnownConfiguration(), directory);
                waiting.ReceiverStatus = 0;
                F87ProWirelessControlService service = new F87ProWirelessControlService(waiting, directory);
                Throws<NotSupportedException>(delegate
                {
                    ReadBaseline(service, endpoint);
                }, "settings cannot bypass the notification wait on a transport without continuous input");
                Equal(1, waiting.StatusReadCount, "waiting connection sends one status query");
                Equal(0, waiting.IdentityReadCount, "waiting connection does not query identity");
                Equal(0, waiting.SnapshotReadCount, "waiting connection does not request configuration");

                for (int fault = 1; fault <= 3; fault++)
                {
                    FakeF87Transport invalid = new FakeF87Transport(CreateKnownConfiguration(), directory);
                    invalid.IdentityFault = fault;
                    service = new F87ProWirelessControlService(invalid, directory);
                    try
                    {
                        ReadBaseline(service, endpoint);
                        Verify(false, "invalid identity must stop settings read");
                    }
                    catch (InvalidDataException) { Verify(fault < 3, "invalid identity blocks settings read"); }
                    catch (F87ProWirelessConnectionTimeoutException error)
                    {
                        Verify(fault == 3 && error.Stage == F87ProWirelessConnectionStage.Identity,
                            "settings read preserves the identity timeout stage");
                    }
                    Equal(1, invalid.StatusReadCount, "failed settings read does not retry connection");
                    Equal(1, invalid.IdentityReadCount, "failed settings read queries identity once");
                    Equal(0, invalid.SnapshotReadCount, "identity failure prevents configuration reads");
                    Equal(0, invalid.ConfigurationWriteCount, "failed read sends no configuration writes");
                }
            }
            finally { DeleteTemporaryDirectory(directory); }
        }

        private static void CancelledConfigurationTransactionRestoresAndRethrows()
        {
            string backupDirectory = CreateTemporaryDirectory();
            CancellationTokenSource cancellation = new CancellationTokenSource();
            try
            {
                HidEndpoint endpoint = CreateEndpoint();
                FakeF87Transport transport = new FakeF87Transport(
                    CreateKnownConfiguration(),
                    backupDirectory);
                transport.CancelOnConfigurationWriteNumber = 3;
                transport.CancellationSource = cancellation;
                F87ProWirelessControlService service =
                    new F87ProWirelessControlService(transport, backupDirectory);
                F87ProWirelessConfiguration baseline = ReadBaseline(service, endpoint);
                IList<byte[]> original = baseline.CopyFrames();
                F87ProfileSettings settings = new F87ProfileSettings(
                    2,
                    4,
                    1,
                    true,
                    22,
                    5,
                    null);

                Throws<OperationCanceledException>(
                    delegate
                    {
                        service.ApplyProfileAsync(
                                endpoint,
                                baseline,
                                settings,
                                TimeSpan.FromSeconds(8),
                                cancellation.Token)
                            .GetAwaiter()
                            .GetResult();
                    },
                    "a cancelled readable transaction preserves caller cancellation after rollback");

                F87ProWirelessConfiguration restored = ReadBaseline(service, endpoint);
                Verify(
                    F87ProWirelessControlCodec.FramesEqual(
                        original,
                        restored.CopyFrames(),
                        false),
                    "a cancelled readable transaction restores every configuration byte");
                Verify(
                    transport.SaveCount >= 1,
                    "a cancelled transaction persists the best-effort rollback");
            }
            finally
            {
                cancellation.Dispose();
                DeleteTemporaryDirectory(backupDirectory);
            }
        }

        private static void StaleBaselineIsRejectedWithoutWrites()
        {
            string backupDirectory = CreateTemporaryDirectory();
            try
            {
                HidEndpoint endpoint = CreateEndpoint();
                FakeF87Transport transport = new FakeF87Transport(CreateKnownConfiguration(), backupDirectory);
                F87ProWirelessControlService service =
                    new F87ProWirelessControlService(transport, backupDirectory);
                F87ProWirelessConfiguration baseline = ReadBaseline(service, endpoint);
                transport.ChangeConfigurationByte(2, 7, 0x5C);
                F87ProfileSettings settings = new F87ProfileSettings(
                    2,
                    4,
                    1,
                    true,
                    22,
                    5,
                    null);

                Throws<InvalidOperationException>(
                    delegate
                    {
                        service.ApplyProfileAsync(
                                endpoint,
                                baseline,
                                settings,
                                TimeSpan.FromSeconds(3),
                                CancellationToken.None)
                            .GetAwaiter()
                            .GetResult();
                    },
                    "a stale baseline is rejected");

                Equal(0, transport.ConfigurationWriteCount, "stale data causes no configuration writes");
                Equal(0, transport.PaletteWriteCount, "stale data causes no palette writes");
                Equal(0, transport.SaveCount, "stale data causes no save command");
                Equal(0, Directory.GetFiles(backupDirectory, "*.pdbak").Length,
                    "stale data does not produce a misleading backup");
            }
            finally
            {
                DeleteTemporaryDirectory(backupDirectory);
            }
        }

        private static void ReadWaitsForTheSameEndpointTransactionGate()
        {
            string backupDirectory = CreateTemporaryDirectory();
            try
            {
                HidEndpoint endpoint = CreateEndpoint();
                FakeF87Transport transport = new FakeF87Transport(CreateKnownConfiguration(), backupDirectory);
                F87ProWirelessControlService service =
                    new F87ProWirelessControlService(transport, backupDirectory);
                using (DeviceTransactionGate.AcquireAsync(
                    endpoint,
                    TimeSpan.FromSeconds(1),
                    CancellationToken.None).GetAwaiter().GetResult())
                {
                    Throws<TimeoutException>(
                        delegate
                        {
                            service.ReadAsync(
                                    endpoint,
                                    TimeSpan.FromMilliseconds(40),
                                    CancellationToken.None)
                                .GetAwaiter()
                                .GetResult();
                        },
                        "a settings read times out while another transaction owns the endpoint");
                }

                Equal(0, transport.SnapshotReadCount, "the blocked read sends no HID request");
            }
            finally
            {
                DeleteTemporaryDirectory(backupDirectory);
            }
        }

        private static void BoundedRefreshAndNinetySecondTimer()
        {
            string directory = CreateTemporaryDirectory();
            try
            {
                FakeF87Transport transport = new FakeF87Transport(CreateKnownConfiguration(), directory);
                HidEndpoint endpoint = CreateEndpoint();
                F87ProWirelessControlService service = new F87ProWirelessControlService(transport, directory);
                F87ProWirelessConfiguration baseline = service.ReadWhileWakingAsync(endpoint, CancellationToken.None)
                    .GetAwaiter().GetResult();
                Equal(1, transport.SnapshotReadCount, "refresh requests configuration once after connection");
                transport.TimeoutReads = 1;
                Throws<TimeoutException>(delegate {
                    service.ReadWhileWakingAsync(endpoint, CancellationToken.None).GetAwaiter().GetResult();
                }, "a failed settings refresh is not blindly retried");
                Equal(2, transport.SnapshotReadCount, "a refresh timeout sends only one snapshot query");
                Equal(2, transport.StatusReadCount, "each refresh makes one connection observation");
                transport.TimeoutReads = 1;
                Throws<TimeoutException>(delegate {
                    service.ApplySleepAsync(endpoint, baseline, 1.5m, TimeSpan.FromSeconds(3), CancellationToken.None)
                        .GetAwaiter().GetResult();
                }, "A failed pre-write baseline is not retried.");
                Equal(0, transport.ConfigurationWriteCount, "Timeout does not send settings.");
                F87WirelessApplyResult result = service.ApplySleepAsync(
                    endpoint, baseline, 1.5m, TimeSpan.FromSeconds(3), CancellationToken.None).GetAwaiter().GetResult();
                Equal((byte)3, result.Configuration.CopyFrames()[1][15], "The 90-second timer uses hardware value 3.");
                Equal(1.5m, result.Configuration.SleepMinutes.Value, "A 90-second timer reads back exactly.");
            }
            finally { DeleteTemporaryDirectory(directory); }
        }

        private static void UnknownConfigurationValuesRemainUnknown()
        {
            List<byte[]> frames = CreateKnownConfiguration();
            SetFramePayload(frames, 0, 14, 2);
            SetFramePayload(frames, 1, 15, 21);
            SetFramePayload(frames, 4, 8, 0x52);

            F87ProWirelessConfiguration configuration;
            Verify(
                F87ProWirelessControlCodec.TryCreateConfiguration(frames, out configuration),
                "unknown values with valid report checksums still form a configuration");
            Verify(!configuration.IsCustomMode, "an unknown lighting mode is not mislabelled as custom");
            Verify(!configuration.IsStandardLightingMode,
                "an unknown lighting mode is not mislabelled as standard");
            Verify(!configuration.IsSpectrumMode.HasValue,
                "an unknown low-nibble color mode remains unknown");
            Verify(!configuration.Speed.HasValue, "an unsupported speed remains unknown");
            Verify(!configuration.SleepMinutes.HasValue, "an odd sleep encoding remains unknown");
        }

        private static void TurningLightingOffPreservesUnmappedEffectData()
        {
            string backupDirectory = CreateTemporaryDirectory();
            try
            {
                List<byte[]> frames = CreateKnownConfiguration();
                SetFramePayload(frames, 0, 17, 0xA6);
                HidEndpoint endpoint = CreateEndpoint();
                FakeF87Transport transport = new FakeF87Transport(frames, backupDirectory);
                F87ProWirelessControlService service =
                    new F87ProWirelessControlService(transport, backupDirectory);
                F87ProWirelessConfiguration baseline = ReadBaseline(service, endpoint);
                F87ProfileSettings settings = new F87ProfileSettings(
                    0,
                    0,
                    0,
                    false,
                    10,
                    2,
                    null);

                F87WirelessApplyResult result = service.ApplyProfileAsync(
                    endpoint,
                    baseline,
                    settings,
                    TimeSpan.FromSeconds(5),
                    CancellationToken.None).GetAwaiter().GetResult();

                Equal(0, result.Configuration.EffectId, "the off profile selects the disabled effect");
                Equal((byte)0xA6, result.Configuration.CopyFrames()[0][17],
                    "turning lighting off preserves the unmapped prior effect-data byte");
                Equal(10, transport.ConfigurationWriteCount, "turning lighting off persists the configuration batch");
                Equal(0, transport.PaletteWriteCount, "turning lighting off sends no palette data");
            }
            finally
            {
                DeleteTemporaryDirectory(backupDirectory);
            }
        }

        private static F87ProWirelessConfiguration ReadBaseline(
            F87ProWirelessControlService service,
            HidEndpoint endpoint)
        {
            return service.ReadAsync(
                endpoint,
                TimeSpan.FromSeconds(2),
                CancellationToken.None).GetAwaiter().GetResult();
        }

        private static List<byte[]> CreateKnownConfiguration()
        {
            List<byte[]> frames = new List<byte[]>();
            for (int frameIndex = F87ProWirelessControlCodec.ConfigurationFrameCount - 1;
                frameIndex >= 0;
                frameIndex--)
            {
                byte[] frame = new byte[F87ProWirelessControlCodec.ReportLength];
                frame[0] = 0x13;
                frame[1] = 0x44;
                frame[2] = 0x0A;
                frame[3] = (byte)frameIndex;
                for (int payloadIndex = 0; payloadIndex < 15; payloadIndex++)
                {
                    frame[4 + payloadIndex] = (byte)(frameIndex * 15 + payloadIndex + 10);
                }
                frames.Add(frame);
            }

            SetFramePayload(frames, 0, 8, 1);
            SetFramePayload(frames, 0, 14, 0);
            SetFramePayload(frames, 0, 15, 1);
            SetFramePayload(frames, 0, 17, 1);
            SetFramePayload(frames, 1, 15, 20);
            SetFramePayload(frames, 4, 7, 2);
            SetFramePayload(frames, 4, 8, 0x27);
            for (int index = 0; index < frames.Count; index++)
            {
                SetChecksum(frames[index]);
            }
            return frames;
        }

        private static void SetFramePayload(
            IList<byte[]> frames,
            int sequence,
            int reportIndex,
            byte value)
        {
            for (int index = 0; index < frames.Count; index++)
            {
                if (frames[index][3] == sequence)
                {
                    frames[index][reportIndex] = value;
                    SetChecksum(frames[index]);
                    return;
                }
            }
            throw new InvalidOperationException("Missing configuration sequence " + sequence + ".");
        }

        private static void SetChecksum(byte[] frame)
        {
            int sum = 0;
            for (int index = 0; index < frame.Length - 1; index++)
            {
                sum += frame[index];
            }
            frame[frame.Length - 1] = unchecked((byte)sum);
        }

        private static HidEndpoint CreateEndpoint()
        {
            return new HidEndpoint(
                @"\\?\hid#f87-profile-tests-" + Guid.NewGuid().ToString("N"),
                0x3554,
                0xFA09,
                0xFF02,
                0x0002,
                20,
                20,
                0, new byte[] { 0x13 }, new byte[] { 0x13 }, new byte[0]);
        }

        private static string CreateTemporaryDirectory()
        {
            string path = Path.Combine(
                Path.GetTempPath(),
                "PulseDrive-F87Profile-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(path);
            return path;
        }

        private static void DeleteTemporaryDirectory(string path)
        {
            if (Directory.Exists(path))
            {
                Directory.Delete(path, true);
            }
        }

        private static void Verify(bool condition, string message)
        {
            _assertions++;
            _assert(condition, message);
        }

        private static void Equal<T>(T expected, T actual, string message)
        {
            Verify(
                Object.Equals(expected, actual),
                message + " (expected " + expected + ", actual " + actual + ")");
        }

        private static TException Throws<TException>(Action action, string message)
            where TException : Exception
        {
            _assertions++;
            try
            {
                action();
            }
            catch (TException error)
            {
                _assert(true, message);
                return error;
            }
            catch (Exception error)
            {
                _assert(false, message + "; unexpected " + error.GetType().Name);
                throw;
            }

            _assert(false, message + "; no exception was thrown");
            throw new InvalidOperationException("Expected " + typeof(TException).Name + ".");
        }

        private sealed class FakeF87Transport : IHidTransport
        {
            private readonly string _backupDirectory;
            private readonly byte[][] _configuration =
                new byte[F87ProWirelessControlCodec.ConfigurationFrameCount][];
            private bool _configurationFailureUsed;

            public FakeF87Transport(IList<byte[]> configuration, string backupDirectory)
            {
                _backupDirectory = backupDirectory;
                for (int index = 0; index < configuration.Count; index++)
                {
                    _configuration[configuration[index][3]] = (byte[])configuration[index].Clone();
                }
            }

            public int ConfigurationWriteCount { get; private set; }
            public int PaletteWriteCount { get; private set; }
            public int SnapshotReadCount { get; private set; }
            public int StatusReadCount { get; private set; }
            public int IdentityReadCount { get; private set; }
            public byte ReceiverStatus = 1;
            public readonly List<byte> Commands = new List<byte>();
            public int IdentityFault { get; set; }
            public int TimeoutReads { get; set; }
            public int SaveCount { get; private set; }
            public int? FailConfigurationWriteNumberOnce { get; set; }
            public int? FailPaletteSequenceOnce { get; set; }
            public int? CancelOnConfigurationWriteNumber { get; set; }
            public CancellationTokenSource CancellationSource { get; set; }
            public bool BackupExistedBeforeFirstWrite { get; private set; }
            public bool SawRequestedColor { get; private set; }

            public Task<IList<HidEndpoint>> EnumerateAsync(CancellationToken cancellationToken)
            {
                throw new NotSupportedException();
            }

            public Task<byte[]> ExchangeAsync(
                HidEndpoint endpoint,
                byte[] request,
                TimeSpan timeout,
                CancellationToken cancellationToken)
            {
                if (cancellationToken.IsCancellationRequested)
                {
                    return Task.FromCanceled<byte[]>(cancellationToken);
                }
                if (request == null ||
                    request.Length != F87ProWirelessControlCodec.ReportLength ||
                    !HasValidChecksum(request))
                {
                    return Task.FromException<byte[]>(new InvalidDataException("Invalid F87 control frame."));
                }

                Commands.Add(request[1]);
                if (request[1] == 0x07)
                {
                    StatusReadCount++;
                    byte[] status = { 0x13, 7, 1, 0, 1, ReceiverStatus,
                        0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 };
                    SetChecksum(status);
                    return Task.FromResult(status);
                }
                if (request[1] == 0x05)
                {
                    IdentityReadCount++;
                    if (IdentityFault == 3)
                        return Task.FromException<byte[]>(new TimeoutException("Identity timeout."));
                    byte[] identity = { 0x13, 5, 1, 0, 6, 3, 0, 0, 0, 1, 0x0B,
                        0, 0, 0, 0, 0, 0, 0, 0, 0x2E };
                    if (IdentityFault == 1) { identity[5] = 4; SetChecksum(identity); }
                    if (IdentityFault == 2) Array.Resize(ref identity, 19);
                    return Task.FromResult(identity);
                }
                if (request[1] == 0x04 && request[2] == 0x0A)
                {
                    if (ConfigurationWriteCount == 0 && PaletteWriteCount == 0)
                    {
                        BackupExistedBeforeFirstWrite =
                            Directory.Exists(_backupDirectory) &&
                            Directory.GetFiles(_backupDirectory, "*.pdbak").Length > 0;
                    }
                    ConfigurationWriteCount++;
                    byte[] stored = (byte[])request.Clone();
                    stored[1] = 0x44;
                    SetChecksum(stored);
                    _configuration[stored[3]] = stored;

                    if (CancelOnConfigurationWriteNumber == ConfigurationWriteCount &&
                        CancellationSource != null)
                    {
                        CancellationSource.Cancel();
                    }

                    if (FailConfigurationWriteNumberOnce == ConfigurationWriteCount &&
                        !_configurationFailureUsed)
                    {
                        _configurationFailureUsed = true;
                        return Task.FromException<byte[]>(
                            new IOException("Simulated ambiguous F87 configuration write failure."));
                    }
                }
                else if (request[1] == 0x09)
                {
                    PaletteWriteCount++;
                    if (request[3] == 1 &&
                        request[12] == 12 &&
                        request[13] == 34 &&
                        request[14] == 56)
                    {
                        SawRequestedColor = true;
                    }
                    if (FailPaletteSequenceOnce == request[3])
                    {
                        FailPaletteSequenceOnce = null;
                        return Task.FromException<byte[]>(
                            new IOException("Simulated partial write-only palette failure."));
                    }
                }

                return Task.FromResult((byte[])request.Clone());
            }

            public Task SendAsync(
                HidEndpoint endpoint,
                byte[] request,
                TimeSpan timeout,
                CancellationToken cancellationToken)
            {
                if (cancellationToken.IsCancellationRequested)
                {
                    return Task.FromCanceled(cancellationToken);
                }
                if (request == null ||
                    request.Length != F87ProWirelessControlCodec.ReportLength ||
                    request[1] != 0x0A ||
                    !HasValidChecksum(request))
                {
                    return Task.FromException(new InvalidDataException("Invalid F87 save frame."));
                }

                SaveCount++;
                Commands.Add(request[1]);
                return Task.FromResult(0);
            }

            public Task<IList<byte[]>> ExchangeManyAsync(
                HidEndpoint endpoint,
                byte[] request,
                int responseCount,
                TimeSpan timeout,
                CancellationToken cancellationToken)
            {
                if (cancellationToken.IsCancellationRequested)
                {
                    return Task.FromCanceled<IList<byte[]>>(cancellationToken);
                }
                if (request == null ||
                    request.Length != F87ProWirelessControlCodec.ReportLength ||
                    request[1] != 0x44 ||
                    responseCount != _configuration.Length)
                {
                    return Task.FromException<IList<byte[]>>(
                        new InvalidDataException("Invalid F87 snapshot request."));
                }

                SnapshotReadCount++;
                Commands.Add(request[1]);
                if (TimeoutReads > 0)
                {
                    TimeoutReads--;
                    throw new TimeoutException();
                }
                List<byte[]> frames = new List<byte[]>(_configuration.Length);
                for (int index = 0; index < _configuration.Length; index++)
                {
                    frames.Add((byte[])_configuration[index].Clone());
                }
                return Task.FromResult<IList<byte[]>>(frames);
            }

            public void ChangeConfigurationByte(int sequence, int reportIndex, byte value)
            {
                _configuration[sequence][reportIndex] = value;
                SetChecksum(_configuration[sequence]);
            }

            private static bool HasValidChecksum(byte[] report)
            {
                int sum = 0;
                for (int index = 0; index < report.Length - 1; index++)
                {
                    sum += report[index];
                }
                return report[report.Length - 1] == unchecked((byte)sum);
            }
        }
    }
}
