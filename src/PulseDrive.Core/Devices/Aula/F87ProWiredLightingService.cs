using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.ExceptionServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using PulseDrive.Core.Protocols.Aula;
using PulseDrive.Core.Transport;

namespace PulseDrive.Core.Devices.Aula
{
    public sealed class F87ProWiredLightingResult
    {
        private readonly byte[] _led;

        internal F87ProWiredLightingResult(
            byte[] led,
            string backupPath,
            bool changed,
            bool readbackVerified,
            bool rollbackComplete)
        {
            _led = (byte[])led.Clone();
            BackupPath = backupPath;
            Changed = changed;
            ReadbackVerified = readbackVerified;
            RollbackComplete = rollbackComplete;
        }

        public byte[] Led { get { return (byte[])_led.Clone(); } }
        public string BackupPath { get; private set; }
        public bool Changed { get; private set; }
        public bool ReadbackVerified { get; private set; }
        public bool RollbackComplete { get; private set; }
    }

    public sealed class F87ProWiredLightingException : IOException
    {
        internal F87ProWiredLightingException(
            Exception operationError,
            bool rollbackComplete,
            string backupPath)
            : base(
                rollbackComplete
                    ? "The F87 wired lighting change failed; the readable LED block was restored."
                    : "The F87 wired lighting change may be partially applied. Use the local LED backup to recover the original block.",
                operationError)
        {
            RollbackComplete = rollbackComplete;
            BackupPath = backupPath;
        }

        public bool RollbackComplete { get; private set; }
        public string BackupPath { get; private set; }
    }

    /// <summary>
    /// Applies only the observed F87 wired LED-block fields. The protocol is
    /// still a community candidate and requires real-device validation.
    /// </summary>
    public sealed class F87ProWiredLightingService
    {
        private static readonly TimeSpan RollbackTimeout =
            TimeSpan.FromSeconds(3);

        private readonly IHidFeatureReportTransport _transport;
        private readonly string _backupDirectory;

        public F87ProWiredLightingService(
            IHidFeatureReportTransport transport,
            string backupDirectory)
        {
            if (transport == null)
            {
                throw new ArgumentNullException("transport");
            }
            if (String.IsNullOrWhiteSpace(backupDirectory))
            {
                throw new ArgumentException(
                    "A local LED backup directory is required.",
                    "backupDirectory");
            }

            _transport = transport;
            _backupDirectory = backupDirectory;
        }

        public static byte[] CreateCandidate(
            byte[] currentLed,
            int? debounceRawValue,
            int? effectId,
            decimal? sleepMinutes)
        {
            if (!F87ProWiredFeatureCodec.HasLedSignature(currentLed))
            {
                throw new ArgumentException(
                    "The current F87 wired LED block is missing its validated signature.",
                    "currentLed");
            }

            byte[] next = (byte[])currentLed.Clone();
            if (debounceRawValue.HasValue)
            {
                if (debounceRawValue.Value < 0 ||
                    debounceRawValue.Value > 4)
                {
                    throw new ArgumentOutOfRangeException(
                        "debounceRawValue");
                }
                next[0x03] = (byte)debounceRawValue.Value;
            }
            if (effectId.HasValue)
            {
                if (effectId.Value < 1 || effectId.Value > 18)
                {
                    throw new ArgumentOutOfRangeException("effectId");
                }
                next[0x0A] = (byte)effectId.Value;
                next[9] = 0;
            }
            if (sleepMinutes.HasValue)
            {
                if (!F87ProWiredFeatureCodec.IsSupportedSleepMinutes(
                    sleepMinutes.Value))
                {
                    throw new ArgumentOutOfRangeException("sleepMinutes");
                }
                next[0x18] = (byte)(sleepMinutes.Value * 2m);
            }

            if (!F87ProWiredFeatureCodec.IsSafeLedUpdate(
                currentLed,
                next))
            {
                throw new ArgumentException(
                    "The F87 wired LED candidate changed an unvalidated field.",
                    "currentLed");
            }
            return next;
        }

        public static byte[] EditEffect(byte[] baseline, int index, int? speed, int? brightness,
            int? color, bool disableSleep)
        {
            if (!F87ProWiredFeatureCodec.HasLedSignature(baseline))
                throw new InvalidDataException("灯效原始数据校验失败。");
            if (index < 1 || index > F87ProOfficialLightingCatalog.All.Count)
                throw new ArgumentOutOfRangeException("index");
            F87ProOfficialLightingOption option = F87ProOfficialLightingCatalog.All[index - 1];
            if (speed.HasValue && (option.Speed == 0 || speed < 0 || speed > 4))
                throw new ArgumentOutOfRangeException("speed");
            if (brightness.HasValue && (option.Light == 0 || brightness < 0 || brightness > 4))
                throw new ArgumentOutOfRangeException("brightness");
            if (color.HasValue && (option.Color == 0 || color < 0 || color > 7))
                throw new ArgumentOutOfRangeException("color");
            byte[] next = (byte[])baseline.Clone();
            next[9] = (byte)(option.IsCustom ? 1 : 0);
            next[10] = (byte)option.HardwareId;
            if (disableSleep) next[0x18] = 0;
            // OemDrv 48D7E0: LedOpt row order, not the effect identifier.
            int offset = 0x3A + 2 * (index - 1);
            if (speed.HasValue) next[offset] = (byte)speed.Value;
            if (brightness.HasValue) next[offset + 1] = (byte)((brightness.Value << 4) | (next[offset + 1] & 15));
            if (color.HasValue) next[offset + 1] = (byte)((next[offset + 1] & 240) | color.Value);
            if (!F87ProWiredFeatureCodec.IsSafeLedUpdate(baseline, next))
                throw new InvalidDataException("灯效参数超出允许范围。");
            return next;
        }

        public async Task<F87ProWiredLightingResult> ApplyAsync(
            HidEndpoint endpoint,
            byte[] expectedCurrentLed,
            byte[] candidateLed,
            TimeSpan timeout,
            CancellationToken cancellationToken)
        {
            F87ProWiredReadService.ValidateEndpoint(endpoint);
            if (timeout <= TimeSpan.Zero)
            {
                throw new ArgumentOutOfRangeException("timeout");
            }
            if (!F87ProWiredFeatureCodec.HasLedSignature(
                expectedCurrentLed))
            {
                throw new ArgumentException(
                    "The expected F87 wired LED block is invalid.",
                    "expectedCurrentLed");
            }
            if (!F87ProWiredFeatureCodec.HasLedSignature(candidateLed) ||
                !F87ProWiredFeatureCodec.IsSafeLedUpdate(
                    expectedCurrentLed,
                    candidateLed))
            {
                throw new ArgumentException(
                    "The F87 wired LED candidate failed signature or writable-field validation.",
                    "candidateLed");
            }

            expectedCurrentLed = (byte[])expectedCurrentLed.Clone();
            candidateLed = (byte[])candidateLed.Clone();
            Stopwatch elapsed = Stopwatch.StartNew();
            using (await DeviceTransactionGate.AcquireAsync(
                endpoint,
                timeout,
                cancellationToken).ConfigureAwait(false))
            {
                DeviceWriteRecovery.AssertNoPending(endpoint);
                F87ProWiredReadService reader =
                    new F87ProWiredReadService(_transport);
                byte[] fingerprint = await reader.ReadPayloadAsync(
                    endpoint,
                    F87ProWiredFeatureCommand.GetFingerprint,
                    1,
                    F87ProWiredFeatureCodec.FingerprintLength,
                    0,
                    timeout,
                    elapsed,
                    cancellationToken).ConfigureAwait(false);
                if (!F87ProWiredFeatureCodec.IsF87ProFingerprint(
                    fingerprint))
                {
                    throw new InvalidDataException(
                        "The wired feature response is not the validated F87 Pro fingerprint.");
                }

                byte[] current = await reader.ReadPayloadAsync(
                    endpoint,
                    F87ProWiredFeatureCommand.GetLed,
                    0,
                    F87ProWiredFeatureCodec.LedLength,
                    0,
                    timeout,
                    elapsed,
                    cancellationToken).ConfigureAwait(false);
                if (!F87ProWiredFeatureCodec.HasLedSignature(current))
                {
                    throw new InvalidDataException(
                        "The F87 Pro wired lighting block signature is invalid.");
                }
                if (!BytesEqual(current, expectedCurrentLed))
                {
                    throw new InvalidOperationException(
                        "The F87 wired LED block changed after it was read. Read it again before applying.");
                }
                if (BytesEqual(current, candidateLed))
                {
                    return new F87ProWiredLightingResult(
                        current,
                        null,
                        false,
                        true,
                        true);
                }

                string backupPath = SaveBackup(endpoint, current);
                string recoveryPath = backupPath + ".recovery";
                bool writeAttempted = false;
                F87ProWiredLightingResult result = null;
                Exception operationError = null;
                try
                {
                    System.Collections.Generic.IList<byte[]> frames =
                        F87ProWiredFeatureCodec.CreateWriteFrames(
                            F87ProWiredFeatureCommand.SetLed,
                            0,
                            current,
                            candidateLed);
                    foreach (byte[] frame in frames)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        if (Remaining(timeout, elapsed) <= TimeSpan.Zero)
                            throw new TimeoutException("The lighting deadline expired before dispatch.");
                        if (!writeAttempted)
                        {
                            SaveDurably(recoveryPath, Encoding.UTF8.GetBytes(
                                "PulseDrive F87 LED recovery\r\n" + endpoint.DescriptorIdentity +
                                "\r\n" + backupPath + "\r\n" + Hash(current)));
                            DeviceWriteRecovery.Begin(endpoint, recoveryPath);
                        }
                        writeAttempted = true;
                        await SetFeatureFrameAsync(
                            endpoint,
                            F87ProWiredFeatureCodec.ToWindowsFeatureReport(
                                frame),
                            timeout,
                            elapsed,
                            cancellationToken).ConfigureAwait(false);
                    }

                    byte[] observed = await reader.ReadPayloadAsync(
                        endpoint,
                        F87ProWiredFeatureCommand.GetLed,
                        0,
                        F87ProWiredFeatureCodec.LedLength,
                        0,
                        timeout,
                        elapsed,
                        cancellationToken).ConfigureAwait(false);
                    if (!BytesEqual(observed, candidateLed))
                    {
                        throw new InvalidDataException(
                            "The F87 wired LED block did not match after write.");
                    }
                    DeviceWriteRecovery.Complete(endpoint, recoveryPath);
                    File.Delete(recoveryPath);

                    result = new F87ProWiredLightingResult(
                        observed,
                        backupPath,
                        true,
                        true,
                        true);
                }
                catch (Exception error)
                {
                    if (!writeAttempted)
                    {
                        // Keep any partially-created journal conservative: no
                        // other write may assume recovery metadata was committed.
                        throw;
                    }
                    operationError = error;
                }

                if (operationError != null)
                {
                    bool rollbackComplete = await TryRollbackAsync(
                        endpoint,
                        current,
                        reader).ConfigureAwait(false);
                    if (rollbackComplete)
                    {
                        DeviceWriteRecovery.Complete(endpoint, recoveryPath);
                        File.Delete(recoveryPath);
                    }
                    if (rollbackComplete &&
                        operationError is OperationCanceledException)
                    {
                        ExceptionDispatchInfo.Capture(operationError).Throw();
                        return null;
                    }

                    throw new F87ProWiredLightingException(
                        operationError,
                        rollbackComplete,
                        backupPath);
                }

                return result;
            }
        }

        public async Task RecoverInterruptedApplyAsync(
            HidEndpoint endpoint, string recoveryPath, TimeSpan timeout,
            CancellationToken cancellationToken)
        {
            F87ProWiredReadService.ValidateEndpoint(endpoint);
            if (timeout <= TimeSpan.Zero) throw new ArgumentOutOfRangeException("timeout");
            Stopwatch elapsed = Stopwatch.StartNew();
            using (await DeviceTransactionGate.AcquireAsync(
                endpoint, timeout, cancellationToken).ConfigureAwait(false))
            {
                string directory = Path.GetFullPath(_backupDirectory).TrimEnd(
                    Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
                string journal = Path.GetFullPath(recoveryPath);
                DeviceWriteRecovery.AssertRecoveryOwner(endpoint, journal);
                if (!journal.StartsWith(directory, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("LED recovery record is outside the backup directory.");
                string[] fields = File.ReadAllLines(journal, Encoding.UTF8);
                if (fields.Length != 4 || fields[0] != "PulseDrive F87 LED recovery" ||
                    fields[1] != endpoint.DescriptorIdentity)
                    throw new InvalidDataException("LED recovery identity mismatch.");
                string backup = Path.GetFullPath(fields[2]);
                if (!backup.StartsWith(directory, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("LED backup is outside the backup directory.");
                byte[] original = File.ReadAllBytes(backup);
                if (!F87ProWiredFeatureCodec.HasLedSignature(original) || Hash(original) != fields[3])
                    throw new InvalidDataException("LED recovery backup is invalid.");
                F87ProWiredReadService reader = new F87ProWiredReadService(_transport);
                byte[] identity = await reader.ReadPayloadAsync(endpoint,
                    F87ProWiredFeatureCommand.GetFingerprint, 1,
                    F87ProWiredFeatureCodec.FingerprintLength, 0, timeout,
                    elapsed, cancellationToken).ConfigureAwait(false);
                if (!F87ProWiredFeatureCodec.IsF87ProFingerprint(identity))
                    throw new InvalidDataException("LED recovery requires the matching F87 identity.");
                foreach (byte[] frame in F87ProWiredFeatureCodec.CreateWriteFrames(
                    F87ProWiredFeatureCommand.SetLed, 0, original, original))
                    await SetFeatureFrameAsync(endpoint,
                        F87ProWiredFeatureCodec.ToWindowsFeatureReport(frame),
                        timeout, elapsed, cancellationToken).ConfigureAwait(false);
                byte[] observed = await reader.ReadPayloadAsync(endpoint,
                    F87ProWiredFeatureCommand.GetLed, 0, F87ProWiredFeatureCodec.LedLength,
                    0, timeout, elapsed, cancellationToken).ConfigureAwait(false);
                if (!BytesEqual(original, observed))
                    throw new InvalidDataException("LED recovery readback mismatch.");
                DeviceWriteRecovery.Complete(endpoint, journal);
                File.Delete(journal);
            }
        }

        private async Task SetFeatureFrameAsync(
            HidEndpoint endpoint,
            byte[] report,
            TimeSpan timeout,
            Stopwatch elapsed,
            CancellationToken cancellationToken)
        {
            TimeSpan remaining = Remaining(timeout, elapsed);
            if (remaining <= TimeSpan.Zero)
            {
                throw new TimeoutException(
                    "The F87 wired lighting write deadline expired.");
            }
            await _transport.SetFeatureReportAsync(
                endpoint,
                report,
                remaining,
                cancellationToken).ConfigureAwait(false);
        }

        private async Task<bool> TryRollbackAsync(
            HidEndpoint endpoint,
            byte[] original,
            F87ProWiredReadService reader)
        {
            try
            {
                Stopwatch elapsed = Stopwatch.StartNew();
                System.Collections.Generic.IList<byte[]> frames =
                    F87ProWiredFeatureCodec.CreateWriteFrames(
                        F87ProWiredFeatureCommand.SetLed,
                        0,
                        original,
                        original);
                foreach (byte[] frame in frames)
                {
                    TimeSpan remaining = RollbackTimeout - elapsed.Elapsed;
                    if (remaining <= TimeSpan.Zero)
                    {
                        return false;
                    }
                    await _transport.SetFeatureReportAsync(
                        endpoint,
                        F87ProWiredFeatureCodec.ToWindowsFeatureReport(
                            frame),
                        remaining,
                        CancellationToken.None).ConfigureAwait(false);
                }

                byte[] restored = await reader.ReadPayloadAsync(
                    endpoint,
                    F87ProWiredFeatureCommand.GetLed,
                    0,
                    F87ProWiredFeatureCodec.LedLength,
                    0,
                    RollbackTimeout,
                    elapsed,
                    CancellationToken.None).ConfigureAwait(false);
                return BytesEqual(restored, original);
            }
            catch (Exception)
            {
                return false;
            }
        }

        private string SaveBackup(HidEndpoint endpoint, byte[] led)
        {
            Directory.CreateDirectory(_backupDirectory);
            string path = Path.Combine(
                _backupDirectory,
                String.Format(
                    System.Globalization.CultureInfo.InvariantCulture,
                    "aula-f87pro-wired-led-{0:yyyyMMdd-HHmmssfff}-{1}.pdbak",
                    DateTime.Now,
                    Guid.NewGuid().ToString("N").Substring(0, 8)));
            SaveDurably(path, led);
            return path;
        }

        private static void SaveDurably(string path, byte[] data)
        {
            using (FileStream stream = new FileStream(path, FileMode.CreateNew,
                FileAccess.Write, FileShare.None))
            {
                stream.Write(data, 0, data.Length);
                stream.Flush(true);
            }
        }

        private static string Hash(byte[] data)
        {
            using (SHA256 hash = SHA256.Create())
                return BitConverter.ToString(hash.ComputeHash(data)).Replace("-", "");
        }

        private static TimeSpan Remaining(
            TimeSpan timeout,
            Stopwatch elapsed)
        {
            TimeSpan remaining = timeout - elapsed.Elapsed;
            return remaining > TimeSpan.Zero ? remaining : TimeSpan.Zero;
        }

        private static bool BytesEqual(byte[] left, byte[] right)
        {
            if (left == null ||
                right == null ||
                left.Length != right.Length)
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
