using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.ExceptionServices;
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

            Stopwatch elapsed = Stopwatch.StartNew();
            using (await DeviceTransactionGate.AcquireAsync(
                endpoint,
                timeout,
                cancellationToken).ConfigureAwait(false))
            {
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
            File.WriteAllBytes(path, led);
            return path;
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
