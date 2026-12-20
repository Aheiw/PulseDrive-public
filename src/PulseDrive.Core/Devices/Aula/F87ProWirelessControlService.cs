using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using PulseDrive.Core.Profiles;
using PulseDrive.Core.Protocols.Aula;
using PulseDrive.Core.Transport;

namespace PulseDrive.Core.Devices.Aula
{
    public sealed class F87WirelessApplyResult
    {
        internal F87WirelessApplyResult(
            F87ProWirelessConfiguration configuration,
            string backupPath,
            bool paletteWritten,
            bool keyColorsWritten,
            bool changed)
        {
            Configuration = configuration;
            BackupPath = backupPath;
            PaletteWritten = paletteWritten;
            KeyColorsWritten = keyColorsWritten;
            Changed = changed;
        }

        public F87ProWirelessConfiguration Configuration { get; private set; }
        public string BackupPath { get; private set; }
        public bool PaletteWritten { get; private set; }
        public bool KeyColorsWritten { get; private set; }
        public bool Changed { get; private set; }
    }

    public sealed class F87WirelessApplyException : IOException
    {
        internal F87WirelessApplyException(
            Exception operationError,
            bool rollbackComplete,
            string backupPath,
            bool writeOnlyDataMayHaveChanged)
            : base(
                rollbackComplete
                    ? "The F87 Pro change failed; the readable configuration was restored."
                    : "The F87 Pro change may be partially applied. Use the local configuration backup to recover readable settings.",
                operationError)
        {
            RollbackComplete = rollbackComplete;
            BackupPath = backupPath;
            WriteOnlyDataMayHaveChanged = writeOnlyDataMayHaveChanged;
        }

        public bool RollbackComplete { get; private set; }
        public string BackupPath { get; private set; }
        public bool WriteOnlyDataMayHaveChanged { get; private set; }
    }

    public sealed class F87ProWirelessControlService
    {
        private const ushort VendorId = 0x3554;
        private const ushort ProductId = 0xFA09;
        private const ushort UsagePage = 0xFF02;
        private const ushort Usage = 0x0002;
        private static readonly TimeSpan RollbackTimeout = TimeSpan.FromSeconds(3);

        private readonly IHidTransport _transport;
        private readonly string _backupDirectory;

        public F87ProWirelessControlService(IHidTransport transport, string backupDirectory)
        {
            if (transport == null)
            {
                throw new ArgumentNullException("transport");
            }
            if (String.IsNullOrWhiteSpace(backupDirectory))
            {
                throw new ArgumentException("A local backup directory is required.", "backupDirectory");
            }

            _transport = transport;
            _backupDirectory = backupDirectory;
        }

        public Task<F87ProWirelessConfiguration> ReadWhileWakingAsync(
            HidEndpoint endpoint, CancellationToken cancellationToken)
        {
            return ReadAsync(endpoint, TimeSpan.FromSeconds(3), cancellationToken);
        }

        public async Task<F87ProWirelessConfiguration> ReadAsync(
            HidEndpoint endpoint,
            TimeSpan timeout,
            CancellationToken cancellationToken)
        {
            ValidateEndpoint(endpoint);
            if (timeout <= TimeSpan.Zero)
            {
                throw new ArgumentOutOfRangeException("timeout");
            }
            Stopwatch elapsed = Stopwatch.StartNew();
            using (await DeviceTransactionGate.AcquireAsync(
                endpoint,
                timeout,
                cancellationToken).ConfigureAwait(false))
            {
                await new F87ProWirelessIdentityReader(_transport).ConnectWithinTransactionAsync(
                    endpoint, Remaining(timeout, elapsed), cancellationToken).ConfigureAwait(false);
                return ToConfiguration(await ReadFramesAsync(
                    endpoint,
                    Remaining(timeout, elapsed),
                    cancellationToken).ConfigureAwait(false));
            }
        }

        public Task<F87WirelessApplyResult> ApplyEffectAsync(
            HidEndpoint endpoint,
            F87ProWirelessConfiguration baseline,
            int effectId,
            int brightness,
            int speed,
            bool spectrumMode,
            F87RgbColor customColor,
            TimeSpan timeout,
            CancellationToken cancellationToken)
        {
            if (baseline == null)
            {
                throw new ArgumentNullException("baseline");
            }
            if (effectId != 0 && !spectrumMode && customColor == null)
            {
                throw new ArgumentException(
                    "A custom color is required when spectrum mode is disabled.",
                    "customColor");
            }

            IList<byte[]> writes = F87ProWirelessControlCodec.CreateEffectWriteFrames(
                baseline.CopyFrames(),
                effectId,
                brightness,
                speed,
                spectrumMode);
            IList<byte[]> palette = customColor == null
                ? null
                : F87ProWirelessControlCodec.CreatePaletteFrames(customColor);
            return ApplyAsync(
                endpoint,
                baseline,
                writes,
                palette,
                null,
                effectId,
                effectId == 0 ? (int?)null : brightness,
                effectId == 0 ? (int?)null : speed,
                effectId == 0 ? (bool?)null : spectrumMode,
                null,
                null,
                timeout,
                cancellationToken);
        }

        public Task<F87WirelessApplyResult> ApplySleepAsync(
            HidEndpoint endpoint,
            F87ProWirelessConfiguration baseline,
            decimal sleepMinutes,
            TimeSpan timeout,
            CancellationToken cancellationToken)
        {
            if (baseline == null)
            {
                throw new ArgumentNullException("baseline");
            }
            IList<byte[]> writes = F87ProWirelessControlCodec.CreateSleepWriteFrames(
                baseline.CopyFrames(),
                sleepMinutes);
            return ApplyAsync(
                endpoint,
                baseline,
                writes,
                null,
                null,
                null,
                null,
                null,
                null,
                sleepMinutes,
                null,
                timeout,
                cancellationToken);
        }

        public Task<F87WirelessApplyResult> ApplyDebounceAsync(
            HidEndpoint endpoint,
            F87ProWirelessConfiguration baseline,
            int debounceMilliseconds,
            TimeSpan timeout,
            CancellationToken cancellationToken)
        {
            if (baseline == null)
            {
                throw new ArgumentNullException("baseline");
            }
            IList<byte[]> writes = F87ProWirelessControlCodec.CreateDebounceWriteFrames(
                baseline.CopyFrames(),
                debounceMilliseconds);
            return ApplyAsync(
                endpoint,
                baseline,
                writes,
                null,
                null,
                null,
                null,
                null,
                null,
                null,
                debounceMilliseconds,
                timeout,
                cancellationToken);
        }

        public Task<F87WirelessApplyResult> ApplyPerKeyColorsAsync(
            HidEndpoint endpoint,
            F87ProWirelessConfiguration baseline,
            IDictionary<int, F87RgbColor> colors,
            TimeSpan timeout,
            CancellationToken cancellationToken)
        {
            if (baseline == null)
            {
                throw new ArgumentNullException("baseline");
            }
            IList<byte[]> writes = F87ProWirelessControlCodec.CreateCustomModeWriteFrames(
                baseline.CopyFrames());
            IList<byte[]> keyFrames = F87ProWirelessControlCodec.CreatePerKeyFrames(colors);
            return ApplyAsync(
                endpoint,
                baseline,
                writes,
                null,
                keyFrames,
                F87ProWirelessControlCodec.CustomEffectId,
                null,
                null,
                null,
                null,
                null,
                timeout,
                cancellationToken);
        }

        public Task<F87WirelessApplyResult> ApplyProfileAsync(
            HidEndpoint endpoint,
            F87ProWirelessConfiguration baseline,
            F87ProfileSettings settings,
            TimeSpan timeout,
            CancellationToken cancellationToken)
        {
            if (baseline == null)
            {
                throw new ArgumentNullException("baseline");
            }
            if (settings == null)
            {
                throw new ArgumentNullException("settings");
            }

            IList<byte[]> writes = F87ProWirelessControlCodec.CreateSettingsWriteFrames(
                baseline.CopyFrames(),
                settings.EffectId,
                settings.Brightness,
                settings.Speed,
                settings.SpectrumMode,
                settings.SleepMinutes,
                settings.DebounceMilliseconds);
            IList<byte[]> palette = settings.EffectId != 0 && !settings.SpectrumMode
                ? F87ProWirelessControlCodec.CreatePaletteFrames(settings.Color)
                : null;
            return ApplyAsync(
                endpoint,
                baseline,
                writes,
                palette,
                null,
                settings.EffectId,
                settings.EffectId == 0 ? (int?)null : settings.Brightness,
                settings.EffectId == 0 ? (int?)null : settings.Speed,
                settings.EffectId == 0 ? (bool?)null : settings.SpectrumMode,
                settings.SleepMinutes,
                settings.DebounceMilliseconds,
                timeout,
                cancellationToken);
        }

        private async Task<F87WirelessApplyResult> ApplyAsync(
            HidEndpoint endpoint,
            F87ProWirelessConfiguration baseline,
            IList<byte[]> configurationWrites,
            IList<byte[]> paletteWrites,
            IList<byte[]> keyColorWrites,
            int? expectedEffectId,
            int? expectedBrightness,
            int? expectedSpeed,
            bool? expectedSpectrumMode,
            decimal? expectedSleepMinutes,
            int? expectedDebounceMilliseconds,
            TimeSpan timeout,
            CancellationToken cancellationToken)
        {
            ValidateEndpoint(endpoint);
            if (timeout <= TimeSpan.Zero)
            {
                throw new ArgumentOutOfRangeException("timeout");
            }
            if (paletteWrites != null || keyColorWrites != null)
                throw new NotSupportedException(
                    "Wireless color writes require a verified color backup/readback and recovery path.");
            if (!F87ProConnectionClassifier.HasConfirmedWirelessReportIds(endpoint))
                throw new NotSupportedException(
                    "Wireless writes require confirmed input/output Report ID 13 capabilities.");

            Stopwatch elapsed = Stopwatch.StartNew();
            using (await DeviceTransactionGate.AcquireAsync(
                endpoint,
                timeout,
                cancellationToken).ConfigureAwait(false))
            {
                DeviceWriteRecovery.AssertNoPending(endpoint);
                await new F87ProWirelessIdentityReader(_transport).ConnectWithinTransactionAsync(
                    endpoint, Remaining(timeout, elapsed), cancellationToken).ConfigureAwait(false);
                IList<byte[]> current = await ReadFramesAsync(
                    endpoint,
                    Remaining(timeout, elapsed),
                    cancellationToken).ConfigureAwait(false);
                IList<byte[]> original = baseline.CopyFrames();
                if (!F87ProWirelessControlCodec.FramesEqual(current, original, false))
                {
                    throw new InvalidOperationException(
                        "The keyboard settings changed after they were read. Read them again before applying.");
                }

                if (paletteWrites == null && keyColorWrites == null &&
                    ConfigurationWritesMatchReadback(configurationWrites, current))
                {
                    return new F87WirelessApplyResult(
                        ToConfiguration(current),
                        null,
                        false,
                        false,
                        false);
                }

                string backupPath = SaveBackup(endpoint, original);
                string journal = backupPath + ".recovery";
                string[] lines = new string[4 + configurationWrites.Count];
                lines[0] = "PulseDrive F87 wireless recovery v2";
                lines[1] = endpoint.DescriptorIdentity;
                lines[2] = Path.GetFullPath(backupPath);
                lines[3] = BackupDigest(backupPath);
                for (int i = 0; i < configurationWrites.Count; i++)
                    lines[4 + i] = Convert.ToBase64String(configurationWrites[i]);
                SaveDurably(journal, Encoding.UTF8.GetBytes(String.Join("\r\n", lines)));
                DeviceWriteRecovery.Begin(endpoint, journal);
                bool anyConfigurationWriteAttempted = false;
                bool writeOnlyDataAttempted = false;
                Exception operationError = null;
                try
                {
                    if (configurationWrites != null)
                    {
                        anyConfigurationWriteAttempted = true;
                        await SendEchoedFramesAsync(
                            endpoint,
                            configurationWrites,
                            Remaining(timeout, elapsed),
                            cancellationToken, delegate(int index)
                            {
                                SaveDurably(journal + ".sent-" + index, configurationWrites[index]);
                            }).ConfigureAwait(false);
                    }
                    if (paletteWrites != null)
                    {
                        writeOnlyDataAttempted = true;
                        await SendEchoedFramesAsync(
                            endpoint,
                            paletteWrites,
                            Remaining(timeout, elapsed),
                            cancellationToken).ConfigureAwait(false);
                    }
                    if (keyColorWrites != null)
                    {
                        writeOnlyDataAttempted = true;
                        await SendEchoedFramesAsync(
                            endpoint,
                            keyColorWrites,
                            Remaining(timeout, elapsed),
                            cancellationToken).ConfigureAwait(false);
                    }

                    await _transport.SendAsync(
                        endpoint,
                        F87ProWirelessControlCodec.CreateSaveFrame(),
                        Remaining(timeout, elapsed),
                        cancellationToken).ConfigureAwait(false);
                    await Task.Delay(300, cancellationToken).ConfigureAwait(false);

                    IList<byte[]> verified = await ReadFramesAsync(
                        endpoint,
                        Remaining(timeout, elapsed),
                        cancellationToken).ConfigureAwait(false);
                    if (!ConfigurationWritesMatchReadback(configurationWrites, verified))
                    {
                        throw new InvalidDataException(
                            "The receiver did not retain the expected readable configuration frames.");
                    }
                    ValidateReadback(
                        verified,
                        expectedEffectId,
                        expectedBrightness,
                        expectedSpeed,
                        expectedSpectrumMode,
                        expectedSleepMinutes,
                        expectedDebounceMilliseconds);

                    F87ProWirelessConfiguration result = ToConfiguration(verified);
                    DeviceWriteRecovery.Complete(endpoint, journal);
                    RemoveFinishedJournal(journal);
                    return new F87WirelessApplyResult(
                        result,
                        backupPath,
                        paletteWrites != null,
                        keyColorWrites != null,
                        true);
                }
                catch (Exception error)
                {
                    operationError = error;
                }

                bool rollbackComplete = !anyConfigurationWriteAttempted && !writeOnlyDataAttempted;
                if (anyConfigurationWriteAttempted)
                {
                    try
                    {
                        Stopwatch rollback = Stopwatch.StartNew();
                        await new F87ProWirelessIdentityReader(_transport).ConnectWithinTransactionAsync(
                            endpoint, Remaining(RollbackTimeout, rollback), CancellationToken.None).ConfigureAwait(false);
                        IList<byte[]> interrupted = await ReadFramesAsync(endpoint,
                            Remaining(RollbackTimeout, rollback), CancellationToken.None).ConfigureAwait(false);
                        CheckRollbackState(original, configurationWrites, interrupted, journal, true);
                        IList<byte[]> restoreFrames = CreateRestoreFrames(original);
                        await SendEchoedFramesAsync(
                            endpoint,
                            restoreFrames,
                            Remaining(RollbackTimeout, rollback),
                            CancellationToken.None).ConfigureAwait(false);
                        await _transport.SendAsync(
                            endpoint,
                            F87ProWirelessControlCodec.CreateSaveFrame(),
                            Remaining(RollbackTimeout, rollback),
                            CancellationToken.None).ConfigureAwait(false);
                        await Task.Delay(300).ConfigureAwait(false);
                        IList<byte[]> restored = await ReadFramesAsync(
                            endpoint,
                            Remaining(RollbackTimeout, rollback),
                            CancellationToken.None).ConfigureAwait(false);
                        rollbackComplete = F87ProWirelessControlCodec.FramesEqual(
                            original,
                            restored,
                            true) && !writeOnlyDataAttempted;
                    }
                    catch
                    {
                        rollbackComplete = false;
                    }
                }

                if (rollbackComplete)
                {
                    DeviceWriteRecovery.Complete(endpoint, journal);
                    RemoveFinishedJournal(journal);
                }
                // A cancelled transaction is still a transaction: finish the
                // best-effort restore first, then preserve cancellation when
                // the readable configuration is known to be back in place.
                if (rollbackComplete &&
                    operationError is OperationCanceledException)
                {
                    throw operationError;
                }

                throw new F87WirelessApplyException(
                    operationError,
                    rollbackComplete,
                    backupPath,
                    writeOnlyDataAttempted);
            }
        }

        private async Task<IList<byte[]>> ReadFramesAsync(
            HidEndpoint endpoint,
            TimeSpan timeout,
            CancellationToken cancellationToken)
        {
            if (timeout <= TimeSpan.Zero)
            {
                throw new TimeoutException("The F87 Pro wireless settings transaction timed out.");
            }

            IList<byte[]> frames = await _transport.ExchangeManyAsync(
                endpoint,
                F87ProWirelessCodec.CreateSettingsSnapshotQuery(),
                F87ProWirelessControlCodec.ConfigurationFrameCount,
                timeout,
                cancellationToken).ConfigureAwait(false);

            F87ProWirelessConfiguration configuration;
            if (!F87ProWirelessControlCodec.TryCreateConfiguration(frames, out configuration))
            {
                throw new InvalidDataException(
                    "The receiver did not return ten consistent, checksum-valid configuration frames.");
            }
            return configuration.CopyFrames();
        }

        private async Task SendEchoedFramesAsync(
            HidEndpoint endpoint,
            IList<byte[]> frames,
            TimeSpan timeout,
            CancellationToken cancellationToken,
            Action<int> beforeSend = null)
        {
            Stopwatch elapsed = Stopwatch.StartNew();
            for (int index = 0; index < frames.Count; index++)
            {
                TimeSpan remaining = timeout - elapsed.Elapsed;
                if (remaining <= TimeSpan.Zero)
                {
                    throw new TimeoutException("The F87 Pro wireless write transaction timed out.");
                }

                if (beforeSend != null) beforeSend(index);
                cancellationToken.ThrowIfCancellationRequested();
                byte[] response = await _transport.ExchangeAsync(
                    endpoint,
                    frames[index],
                    remaining,
                    cancellationToken).ConfigureAwait(false);
                if (!F87ProWirelessControlCodec.IsExactEcho(frames[index], response))
                {
                    throw new InvalidDataException(String.Format(
                        "The receiver did not echo control frame {0} of {1}.",
                        index + 1,
                        frames.Count));
                }
            }
        }

        private static void CheckRollbackState(IList<byte[]> original, IList<byte[]> desired,
            IList<byte[]> current, string journal, bool requireMarkers)
        {
            for (int i = 0; i < 9; i++)
            {
                bool same = true, target = true;
                for (int j = 2; j < 19; j++)
                {
                    same &= original[i][j] == current[i][j];
                    target &= desired[i][j] == current[i][j];
                }
                if (same) continue;
                if (!target) throw new InvalidDataException("无线配置出现事务以外的变化，已保留备份并停止恢复。");
                if (!requireMarkers) continue;
                string marker = journal + ".sent-" + i;
                if (!File.Exists(marker) || new FileInfo(marker).Length != 20)
                    throw new InvalidDataException("无线配置缺少写入记录，已停止恢复。");
                byte[] sent = File.ReadAllBytes(marker);
                for (int j = 2; j < 19; j++)
                    if (sent[j] != desired[i][j]) throw new InvalidDataException("无线写入记录损坏。");
            }
        }

        private static IList<byte[]> CreateRestoreFrames(IList<byte[]> configuration)
        {
            List<byte[]> frames = new List<byte[]>(configuration.Count);
            for (int index = 0; index < configuration.Count; index++)
            {
                byte[] frame = (byte[])configuration[index].Clone();
                frame[1] = 0x04;
                int sum = 0;
                for (int byteIndex = 0; byteIndex < frame.Length - 1; byteIndex++)
                {
                    sum += frame[byteIndex];
                }
                frame[19] = unchecked((byte)sum);
                frames.Add(frame);
            }
            return frames.AsReadOnly();
        }

        private static void ValidateReadback(
            IList<byte[]> frames,
            int? expectedEffectId,
            int? expectedBrightness,
            int? expectedSpeed,
            bool? expectedSpectrumMode,
            decimal? expectedSleepMinutes,
            int? expectedDebounceMilliseconds)
        {
            F87ProWirelessConfiguration config = ToConfiguration(frames);
            if (expectedEffectId.HasValue && config.EffectId != expectedEffectId.Value)
            {
                throw new InvalidDataException("The keyboard did not retain the requested lighting effect.");
            }
            if (expectedBrightness.HasValue &&
                config.Brightness != expectedBrightness.Value)
            {
                throw new InvalidDataException("The keyboard did not retain the requested brightness.");
            }
            if (expectedSpeed.HasValue &&
                config.Speed != expectedSpeed.Value)
            {
                throw new InvalidDataException("The keyboard did not retain the requested effect speed.");
            }
            if (expectedSpectrumMode.HasValue &&
                config.IsSpectrumMode != expectedSpectrumMode.Value)
            {
                throw new InvalidDataException("The keyboard did not retain the requested color mode.");
            }
            if (expectedSleepMinutes.HasValue &&
                config.SleepMinutes != expectedSleepMinutes.Value)
            {
                throw new InvalidDataException("The keyboard did not retain the requested sleep timer.");
            }
            if (expectedDebounceMilliseconds.HasValue &&
                config.DebounceMilliseconds != expectedDebounceMilliseconds.Value)
            {
                throw new InvalidDataException("The keyboard did not retain the requested debounce setting.");
            }
        }

        private static bool ConfigurationWritesMatchReadback(
            IList<byte[]> writes,
            IList<byte[]> readback)
        {
            if (writes == null ||
                readback == null ||
                writes.Count != F87ProWirelessControlCodec.ConfigurationFrameCount ||
                readback.Count != F87ProWirelessControlCodec.ConfigurationFrameCount)
            {
                return false;
            }

            for (int frameIndex = 0;
                frameIndex < F87ProWirelessControlCodec.ConfigurationFrameCount - 1;
                frameIndex++)
            {
                byte[] expected = writes[frameIndex];
                byte[] actual = readback[frameIndex];
                for (int byteIndex = 2; byteIndex < F87ProWirelessControlCodec.ReportLength - 1; byteIndex++)
                {
                    if (expected[byteIndex] != actual[byteIndex])
                    {
                        return false;
                    }
                }
            }

            return true;
        }

        private static F87ProWirelessConfiguration ToConfiguration(IList<byte[]> frames)
        {
            F87ProWirelessConfiguration configuration;
            if (!F87ProWirelessControlCodec.TryCreateConfiguration(frames, out configuration))
            {
                throw new InvalidDataException("The F87 Pro wireless configuration is malformed.");
            }
            return configuration;
        }

        private string SaveBackup(HidEndpoint endpoint, IList<byte[]> frames)
        {
            Directory.CreateDirectory(_backupDirectory);
            string path = Path.Combine(
                _backupDirectory,
                String.Format(
                    "aula-f87pro-24g-{0:yyyyMMdd-HHmmssfff}-{1}.pdbak",
                    DateTime.Now,
                    Guid.NewGuid().ToString("N").Substring(0, 8)));
            StringBuilder contents = new StringBuilder();
            contents.AppendLine("PulseDrive AULA F87 Pro wireless backup v1");
            contents.AppendLine(String.Format(
                "device={0:X4}:{1:X4}:{2:X4}:{3:X4}",
                endpoint.VendorId,
                endpoint.ProductId,
                endpoint.UsagePage,
                endpoint.Usage));
            for (int index = 0; index < frames.Count; index++)
            {
                contents.Append(index);
                contents.Append(':');
                contents.AppendLine(BitConverter.ToString(frames[index]).Replace("-", String.Empty));
            }
            SaveDurably(path, Encoding.ASCII.GetBytes(contents.ToString()));
            return path;
        }

        private static void SaveDurably(string path, byte[] data)
        {
            using (FileStream stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                stream.Write(data, 0, data.Length);
                stream.Flush(true);
            }
            if (!String.Equals(Convert.ToBase64String(data), Convert.ToBase64String(File.ReadAllBytes(path)),
                StringComparison.Ordinal)) throw new IOException("Backup verification failed.");
        }

        private static void RemoveFinishedJournal(string path)
        {
            try
            {
                for (int i = 0; i < 10; i++) File.Delete(path + ".sent-" + i);
                File.Delete(path);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        private static string BackupDigest(string path)
        {
            FileInfo info = new FileInfo(path);
            if (info.Length > 4096 || (info.Attributes & FileAttributes.ReparsePoint) != 0)
                throw new InvalidDataException("Unexpected wireless backup size or location.");
            using (SHA256 sha = SHA256.Create())
                return Convert.ToBase64String(sha.ComputeHash(File.ReadAllBytes(path)));
        }

        public async Task RecoverAsync(HidEndpoint endpoint, TimeSpan timeout, CancellationToken token)
        {
            ValidateEndpoint(endpoint);
            if (!F87ProConnectionClassifier.HasConfirmedWirelessReportIds(endpoint))
                throw new InvalidOperationException("The wireless report IDs have not been verified.");
            Stopwatch timer = Stopwatch.StartNew();
            using (await DeviceTransactionGate.AcquireAsync(endpoint, timeout, token).ConfigureAwait(false))
            {
                string journal = DeviceWriteRecovery.PendingPath(endpoint);
                if (journal == null || !String.Equals(Path.GetDirectoryName(journal),
                    Path.GetFullPath(_backupDirectory), StringComparison.OrdinalIgnoreCase) ||
                    !journal.EndsWith(".pdbak.recovery", StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("Missing wireless recovery journal.");
                DeviceWriteRecovery.AssertRecoveryOwner(endpoint, journal);
                string[] fields = File.ReadAllLines(journal, Encoding.UTF8);
                if (fields.Length != 14 ||
                    (fields[0] != "PulseDrive F87 wireless recovery" && fields[0] != "PulseDrive F87 wireless recovery v2") ||
                    fields[1] != endpoint.DescriptorIdentity || fields[2] + ".recovery" != journal ||
                    fields[3] != BackupDigest(fields[2]))
                    throw new InvalidDataException("Wireless recovery backup mismatch.");
                string[] lines = File.ReadAllLines(fields[2], Encoding.ASCII);
                if (lines.Length != 12 || lines[0] != "PulseDrive AULA F87 Pro wireless backup v1" ||
                    lines[1] != String.Format("device={0:X4}:{1:X4}:{2:X4}:{3:X4}",
                        endpoint.VendorId, endpoint.ProductId, endpoint.UsagePage, endpoint.Usage))
                    throw new InvalidDataException("Wrong wireless backup header.");
                List<byte[]> original = new List<byte[]>(), desired = new List<byte[]>();
                for (int i = 0; i < 10; i++)
                {
                    string line = lines[i + 2];
                    if (line.Length != 42 || !line.StartsWith(i + ":", StringComparison.Ordinal))
                        throw new InvalidDataException("Invalid wireless frame record.");
                    byte[] data = new byte[20];
                    for (int j = 0; j < 20; j++) data[j] = Convert.ToByte(line.Substring(2 + j * 2, 2), 16);
                    byte[] target = Convert.FromBase64String(fields[i + 4]);
                    if (target.Length != 20 || target[1] != 4 || target[3] != i || data[3] != i)
                        throw new InvalidDataException("Mismatched wireless frame index.");
                    target[1] = 0x44;
                    target[19] = unchecked((byte)(target[19] + 0x40));
                    original.Add(data);
                    desired.Add(target);
                }
                ToConfiguration(original);
                ToConfiguration(desired);
                await new F87ProWirelessIdentityReader(_transport).ConnectWithinTransactionAsync(
                    endpoint, Remaining(timeout, timer), token).ConfigureAwait(false);
                IList<byte[]> current = await ReadFramesAsync(endpoint, Remaining(timeout, timer), token).ConfigureAwait(false);
                CheckRollbackState(original, desired, current, journal, fields[0].EndsWith(" v2", StringComparison.Ordinal));
                await SendEchoedFramesAsync(endpoint, CreateRestoreFrames(original),
                    Remaining(timeout, timer), token).ConfigureAwait(false);
                await _transport.SendAsync(endpoint, F87ProWirelessControlCodec.CreateSaveFrame(),
                    Remaining(timeout, timer), token).ConfigureAwait(false);
                await Task.Delay(300, token).ConfigureAwait(false);
                IList<byte[]> restored = await ReadFramesAsync(endpoint, Remaining(timeout, timer), token).ConfigureAwait(false);
                if (!F87ProWirelessControlCodec.FramesEqual(original, restored, true))
                    throw new InvalidDataException("Wireless recovery readback mismatch.");
                DeviceWriteRecovery.Complete(endpoint, journal);
                RemoveFinishedJournal(journal);
            }
        }

        private static void ValidateEndpoint(HidEndpoint endpoint)
        {
            if (endpoint == null ||
                endpoint.VendorId != VendorId ||
                endpoint.ProductId != ProductId ||
                endpoint.UsagePage != UsagePage ||
                endpoint.Usage != Usage ||
                endpoint.InputReportLength != F87ProWirelessControlCodec.ReportLength ||
                endpoint.OutputReportLength != F87ProWirelessControlCodec.ReportLength)
            {
                throw new ArgumentException(
                    "Only the observed AULA F87 Pro 2.4 GHz receiver interface is supported.",
                    "endpoint");
            }
        }

        private static TimeSpan Remaining(TimeSpan timeout, Stopwatch elapsed)
        {
            TimeSpan remaining = timeout - elapsed.Elapsed;
            if (remaining <= TimeSpan.Zero)
            {
                throw new TimeoutException("The F87 Pro wireless settings transaction timed out.");
            }
            return remaining;
        }
    }
}
