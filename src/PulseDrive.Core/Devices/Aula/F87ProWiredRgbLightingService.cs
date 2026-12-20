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
    public sealed class F87ProWiredRgbLightingResult
    {
        private readonly byte[] _rgb;

        internal F87ProWiredRgbLightingResult(
            byte[] rgb,
            string backupPath,
            bool changed,
            bool readbackVerified,
            bool rollbackComplete)
        {
            _rgb = (byte[])rgb.Clone();
            BackupPath = backupPath;
            Changed = changed;
            ReadbackVerified = readbackVerified;
            RollbackComplete = rollbackComplete;
        }

        public byte[] Rgb { get { return (byte[])_rgb.Clone(); } }
        public string BackupPath { get; private set; }
        public bool Changed { get; private set; }
        public bool ReadbackVerified { get; private set; }
        public bool RollbackComplete { get; private set; }
    }

    public sealed class F87ProWiredRgbLightingException : IOException
    {
        internal F87ProWiredRgbLightingException(
            Exception operationError,
            bool rollbackComplete,
            string backupPath)
            : base(
                rollbackComplete
                    ? "The F87 wired RGB change failed; the readable RGB block was restored."
                    : "The F87 wired RGB change may be partially applied. Use the local RGB backup to recover the original block.",
                operationError)
        {
            RollbackComplete = rollbackComplete;
            BackupPath = backupPath;
        }

        public bool RollbackComplete { get; private set; }
        public string BackupPath { get; private set; }
    }

    /// <summary>
    /// Applies one observed wired RGB slot inside the community-described
    /// F87 Feature Report candidate. The command and slot layout still require
    /// validation against a real 258A:010C keyboard.
    /// </summary>
    public sealed class F87ProWiredRgbLightingService
    {
        public const int RgbDataOffset = 0x15;
        public const int RgbSlotLength = 3;
        public const int RgbSlotCount =
            ((0x15 * 14) - RgbDataOffset) / RgbSlotLength;

        private static readonly TimeSpan RollbackTimeout =
            TimeSpan.FromSeconds(3);

        private readonly IHidFeatureReportTransport _transport;
        private readonly string _backupDirectory;

        public F87ProWiredRgbLightingService(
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
                    "A local RGB backup directory is required.",
                    "backupDirectory");
            }

            _transport = transport;
            _backupDirectory = backupDirectory;
        }

        public static byte[] CreateCandidate(
            byte[] currentRgb,
            int slotIndex,
            F87RgbColor color)
        {
            if (!F87ProWiredFeatureCodec.HasRgbSignature(currentRgb))
            {
                throw new ArgumentException(
                    "The current F87 wired RGB block is missing its validated signature.",
                    "currentRgb");
            }
            if (slotIndex < 0 || slotIndex >= RgbSlotCount)
            {
                throw new ArgumentOutOfRangeException("slotIndex");
            }
            if (color == null)
            {
                throw new ArgumentNullException("color");
            }

            int offset = RgbDataOffset + slotIndex * RgbSlotLength;
            byte[] next = (byte[])currentRgb.Clone();
            next[offset] = color.Red;
            next[offset + 1] = color.Green;
            next[offset + 2] = color.Blue;

            if (!F87ProWiredFeatureCodec.IsSafeRgbUpdate(
                currentRgb,
                next))
            {
                throw new ArgumentException(
                    "The F87 wired RGB candidate changed an unvalidated field.",
                    "currentRgb");
            }
            return next;
        }

        public async Task<F87ProWiredRgbLightingResult> ApplyAsync(
            HidEndpoint endpoint,
            byte[] expectedCurrentRgb,
            byte[] candidateRgb,
            TimeSpan timeout,
            CancellationToken cancellationToken)
        {
            F87ProWiredReadService.ValidateEndpoint(endpoint);
            if (timeout <= TimeSpan.Zero)
            {
                throw new ArgumentOutOfRangeException("timeout");
            }
            if (!F87ProWiredFeatureCodec.HasRgbSignature(
                expectedCurrentRgb))
            {
                throw new ArgumentException(
                    "The expected F87 wired RGB block is invalid.",
                    "expectedCurrentRgb");
            }
            if (!F87ProWiredFeatureCodec.HasRgbSignature(candidateRgb) ||
                !F87ProWiredFeatureCodec.IsSafeRgbUpdate(
                    expectedCurrentRgb,
                    candidateRgb))
            {
                throw new ArgumentException(
                    "The F87 wired RGB candidate failed signature or writable-region validation.",
                    "candidateRgb");
            }

            Stopwatch elapsed = Stopwatch.StartNew();
            using (await DeviceTransactionGate.AcquireAsync(
                endpoint,
                timeout,
                cancellationToken).ConfigureAwait(false))
            {
                F87ProWiredReadService reader =
                    new F87ProWiredReadService(_transport);
                DeviceWriteRecovery.AssertNoPending(endpoint);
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
                    F87ProWiredFeatureCommand.GetRgb,
                    0,
                    F87ProWiredFeatureCodec.RgbLength,
                    0,
                    timeout,
                    elapsed,
                    cancellationToken).ConfigureAwait(false);
                if (!F87ProWiredFeatureCodec.HasRgbSignature(current))
                {
                    throw new InvalidDataException(
                        "The F87 Pro wired RGB block signature is invalid.");
                }
                if (!BytesEqual(current, expectedCurrentRgb))
                {
                    throw new InvalidOperationException(
                        "The F87 wired RGB block changed after it was read. Read it again before applying.");
                }
                if (BytesEqual(current, candidateRgb))
                {
                    return new F87ProWiredRgbLightingResult(
                        current,
                        null,
                        false,
                        true,
                        true);
                }

                string backupPath = SaveBackup(endpoint, current);
                string journal = backupPath + ".recovery";
                bool writeAttempted = false;
                F87ProWiredRgbLightingResult result = null;
                Exception operationError = null;
                try
                {
                    System.Collections.Generic.IList<byte[]> frames =
                        F87ProWiredFeatureCodec.CreateWriteFrames(
                            F87ProWiredFeatureCommand.SetRgb,
                            0,
                            current,
                            candidateRgb);
                    foreach (byte[] frame in frames)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        if (Remaining(timeout, elapsed) <= TimeSpan.Zero)
                            throw new TimeoutException("RGB deadline expired before dispatch.");
                        if (!writeAttempted)
                        {
                            SaveDurably(journal, Encoding.UTF8.GetBytes(
                                "PulseDrive F87 palette recovery\r\n" + endpoint.DescriptorIdentity +
                                "\r\n" + backupPath + "\r\n" + Hash(current)));
                            DeviceWriteRecovery.Begin(endpoint, journal);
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
                        F87ProWiredFeatureCommand.GetRgb,
                        0,
                        F87ProWiredFeatureCodec.RgbLength,
                        0,
                        timeout,
                        elapsed,
                        cancellationToken).ConfigureAwait(false);
                    if (!BytesEqual(observed, candidateRgb))
                    {
                        throw new InvalidDataException(
                            "The F87 wired RGB block did not match after write.");
                    }

                    DeviceWriteRecovery.Complete(endpoint, journal);
                    File.Delete(journal);
                    result = new F87ProWiredRgbLightingResult(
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
                    if (rollbackComplete)
                    {
                        DeviceWriteRecovery.Complete(endpoint, journal);
                        File.Delete(journal);
                    }
                    if (rollbackComplete &&
                        operationError is OperationCanceledException)
                    {
                        ExceptionDispatchInfo.Capture(operationError).Throw();
                        return null;
                    }

                    throw new F87ProWiredRgbLightingException(
                        operationError,
                        rollbackComplete,
                        backupPath);
                }

                return result;
            }
        }

        public async Task RecoverInterruptedApplyAsync(HidEndpoint endpoint, string recoveryPath,
            TimeSpan timeout, CancellationToken cancellationToken)
        {
            F87ProWiredReadService.ValidateEndpoint(endpoint);
            if (timeout <= TimeSpan.Zero) throw new ArgumentOutOfRangeException("timeout");
            Stopwatch elapsed = Stopwatch.StartNew();
            using (await DeviceTransactionGate.AcquireAsync(endpoint, timeout, cancellationToken).ConfigureAwait(false))
            {
                string directory = Path.GetFullPath(_backupDirectory).TrimEnd(
                    Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
                string journal = Path.GetFullPath(recoveryPath);
                DeviceWriteRecovery.AssertRecoveryOwner(endpoint, journal);
                if (!journal.StartsWith(directory, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("Palette recovery is outside the backup directory.");
                string[] fields = File.ReadAllLines(journal, Encoding.UTF8);
                if (fields.Length != 4 || fields[0] != "PulseDrive F87 palette recovery" ||
                    fields[1] != endpoint.DescriptorIdentity)
                    throw new InvalidDataException("Palette recovery identity mismatch.");
                string backup = Path.GetFullPath(fields[2]);
                if (!backup.StartsWith(directory, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("Palette backup is outside the backup directory.");
                byte[] original = File.ReadAllBytes(backup);
                if (!F87ProWiredFeatureCodec.HasRgbSignature(original) || Hash(original) != fields[3])
                    throw new InvalidDataException("Palette backup failed validation.");
                F87ProWiredReadService reader = new F87ProWiredReadService(_transport);
                byte[] identity = await reader.ReadPayloadAsync(endpoint,
                    F87ProWiredFeatureCommand.GetFingerprint, 1, F87ProWiredFeatureCodec.FingerprintLength,
                    0, timeout, elapsed, cancellationToken).ConfigureAwait(false);
                if (!F87ProWiredFeatureCodec.IsF87ProFingerprint(identity))
                    throw new InvalidDataException("Palette recovery requires matching F87 identity.");
                foreach (byte[] frame in F87ProWiredFeatureCodec.CreateWriteFrames(
                    F87ProWiredFeatureCommand.SetRgb, 0, original, original))
                    await SetFeatureFrameAsync(endpoint, F87ProWiredFeatureCodec.ToWindowsFeatureReport(frame),
                        timeout, elapsed, cancellationToken).ConfigureAwait(false);
                byte[] observed = await reader.ReadPayloadAsync(endpoint,
                    F87ProWiredFeatureCommand.GetRgb, 0, F87ProWiredFeatureCodec.RgbLength,
                    0, timeout, elapsed, cancellationToken).ConfigureAwait(false);
                if (!BytesEqual(original, observed)) throw new InvalidDataException("Palette recovery readback mismatch.");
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
                    "The F87 wired RGB write deadline expired.");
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
                        F87ProWiredFeatureCommand.SetRgb,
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
                    F87ProWiredFeatureCommand.GetRgb,
                    0,
                    F87ProWiredFeatureCodec.RgbLength,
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

        private string SaveBackup(HidEndpoint endpoint, byte[] rgb)
        {
            Directory.CreateDirectory(_backupDirectory);
            string path = Path.Combine(
                _backupDirectory,
                String.Format(
                    System.Globalization.CultureInfo.InvariantCulture,
                    "aula-f87pro-wired-rgb-{0:yyyyMMdd-HHmmssfff}-{1}.pdbak",
                    DateTime.Now,
                    Guid.NewGuid().ToString("N").Substring(0, 8)));
            SaveDurably(path, rgb);
            return path;
        }

        private static void SaveDurably(string path, byte[] data)
        {
            using (FileStream stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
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
