using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using PulseDrive.Core.Protocols.Aula;
using PulseDrive.Core.Transport;

namespace PulseDrive.Core.Devices.Aula
{
    public sealed class F87ProWiredKeyColorException : IOException
    {
        internal F87ProWiredKeyColorException(Exception error, string journal, bool restored)
            : base(restored ? "Color update failed; original colors were verified restored."
                : "Color recovery is required before further writes.", error)
        {
            RecoveryPath = journal;
            RollbackComplete = restored;
        }
        public string RecoveryPath { get; private set; }
        public bool RollbackComplete { get; private set; }
    }

    public sealed class F87ProWiredKeyColorService
    {
        private readonly IHidFeatureReportTransport _transport;
        private readonly string _directory;

        public F87ProWiredKeyColorService(IHidFeatureReportTransport transport, string backupDirectory)
        {
            if (transport == null) throw new ArgumentNullException("transport");
            if (String.IsNullOrWhiteSpace(backupDirectory)) throw new ArgumentException("Backup directory required.");
            _transport = transport;
            _directory = Path.GetFullPath(backupDirectory);
        }

        public async Task<string> ApplyAsync(HidEndpoint endpoint, byte[] expected,
            IDictionary<int, F87RgbColor> changes, TimeSpan timeout, CancellationToken cancellationToken)
        {
            F87ProWiredReadService.ValidateEndpoint(endpoint);
            if (timeout <= TimeSpan.Zero) throw new ArgumentOutOfRangeException("timeout");
            byte[] baseline = expected == null ? null : (byte[])expected.Clone();
            byte[] candidate = F87ProOfficialPerKeyColorCodec.CreateCandidate(baseline, changes);
            Stopwatch elapsed = Stopwatch.StartNew();
            using (await DeviceTransactionGate.AcquireAsync(endpoint, timeout, cancellationToken).ConfigureAwait(false))
            {
                DeviceWriteRecovery.AssertNoPending(endpoint);
                F87ProWiredReadService reader = new F87ProWiredReadService(_transport);
                await ValidateIdentityAsync(reader, endpoint, timeout, elapsed, cancellationToken).ConfigureAwait(false);
                byte[] current = await ReadAsync(reader, endpoint, timeout, elapsed, cancellationToken).ConfigureAwait(false);
                if (!Equal(current, baseline)) throw new InvalidOperationException("Colors changed after the baseline was read.");
                if (Equal(current, candidate)) return null;
                Directory.CreateDirectory(_directory);
                string backup = Path.Combine(_directory, "f87-key-colors-" + Guid.NewGuid().ToString("N") + ".bin");
                Save(backup, current);
                string journal = backup + ".recovery";
                Save(journal, Encoding.UTF8.GetBytes("PulseDrive F87 colors recovery\r\n" +
                    endpoint.DescriptorIdentity + "\r\n" + backup + "\r\n" + Hash(current)));
                DeviceWriteRecovery.Begin(endpoint, journal);
                Exception failure = null;
                try
                {
                    await WriteAsync(endpoint, current, candidate, timeout, elapsed, cancellationToken).ConfigureAwait(false);
                    byte[] observed = await ReadAsync(reader, endpoint, timeout, elapsed, cancellationToken).ConfigureAwait(false);
                    if (!Equal(observed, candidate)) throw new InvalidDataException("Color readback mismatch.");
                }
                catch (Exception error) { failure = error; }
                if (failure != null)
                {
                    bool restored = false;
                    try
                    {
                        Stopwatch rollback = Stopwatch.StartNew();
                        TimeSpan limit = TimeSpan.FromSeconds(3);
                        await WriteAsync(endpoint, current, current, limit, rollback, CancellationToken.None).ConfigureAwait(false);
                        restored = Equal(current, await ReadAsync(reader, endpoint, limit, rollback, CancellationToken.None).ConfigureAwait(false));
                    }
                    catch (Exception) { }
                    if (restored) Finish(endpoint, journal);
                    if (restored && failure is OperationCanceledException)
                        throw new OperationCanceledException("Color operation canceled after verified recovery.", failure, cancellationToken);
                    throw new F87ProWiredKeyColorException(failure, journal, restored);
                }
                Finish(endpoint, journal);
                return backup;
            }
        }

        public async Task RecoverAsync(HidEndpoint endpoint, string recoveryPath,
            TimeSpan timeout, CancellationToken cancellationToken)
        {
            F87ProWiredReadService.ValidateEndpoint(endpoint);
            if (timeout <= TimeSpan.Zero) throw new ArgumentOutOfRangeException("timeout");
            Stopwatch elapsed = Stopwatch.StartNew();
            using (await DeviceTransactionGate.AcquireAsync(endpoint, timeout, cancellationToken).ConfigureAwait(false))
            {
                string journal = ValidatePath(recoveryPath);
                DeviceWriteRecovery.AssertRecoveryOwner(endpoint, journal);
                string[] fields = File.ReadAllLines(journal, Encoding.UTF8);
                if (fields.Length != 4 || fields[0] != "PulseDrive F87 colors recovery" ||
                    fields[1] != endpoint.DescriptorIdentity)
                    throw new InvalidDataException("Color recovery identity mismatch.");
                byte[] original = File.ReadAllBytes(ValidatePath(fields[2]));
                if (original.Length != F87ProOfficialPerKeyColorCodec.PayloadLength || Hash(original) != fields[3])
                    throw new InvalidDataException("Color backup failed validation.");
                F87ProWiredReadService reader = new F87ProWiredReadService(_transport);
                await ValidateIdentityAsync(reader, endpoint, timeout, elapsed, cancellationToken).ConfigureAwait(false);
                await WriteAsync(endpoint, original, original, timeout, elapsed, cancellationToken).ConfigureAwait(false);
                if (!Equal(original, await ReadAsync(reader, endpoint, timeout, elapsed, cancellationToken).ConfigureAwait(false)))
                    throw new InvalidDataException("Color recovery readback mismatch.");
                Finish(endpoint, journal);
            }
        }

        private string ValidatePath(string path)
        {
            string full = Path.GetFullPath(path);
            if (!full.StartsWith(_directory.TrimEnd(Path.DirectorySeparatorChar,
                Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Recovery data must stay in the backup directory.");
            return full;
        }

        private static void Finish(HidEndpoint endpoint, string journal)
        {
            DeviceWriteRecovery.Complete(endpoint, journal);
            File.Delete(journal);
        }

        private static async Task ValidateIdentityAsync(F87ProWiredReadService reader,
            HidEndpoint endpoint, TimeSpan timeout, Stopwatch elapsed, CancellationToken token)
        {
            byte[] identity = await reader.ReadPayloadAsync(endpoint,
                F87ProWiredFeatureCommand.GetFingerprint, 1, F87ProWiredFeatureCodec.FingerprintLength,
                0, timeout, elapsed, token).ConfigureAwait(false);
            if (!F87ProWiredFeatureCodec.IsF87ProFingerprint(identity))
                throw new InvalidDataException("Color writes require the matching F87 identity.");
        }

        private static Task<byte[]> ReadAsync(F87ProWiredReadService reader, HidEndpoint endpoint,
            TimeSpan timeout, Stopwatch elapsed, CancellationToken token)
        {
            return reader.ReadPayloadAsync(endpoint, F87ProWiredFeatureCommand.GetKeyColors, 0,
                F87ProOfficialPerKeyColorCodec.PayloadLength, 0, timeout, elapsed, token);
        }

        private async Task WriteAsync(HidEndpoint endpoint, byte[] current, byte[] next,
            TimeSpan timeout, Stopwatch elapsed, CancellationToken token)
        {
            foreach (byte[] frame in F87ProWiredFeatureCodec.CreateWriteFrames(
                F87ProWiredFeatureCommand.SetKeyColors, 0, current, next))
            {
                token.ThrowIfCancellationRequested();
                TimeSpan remaining = timeout - elapsed.Elapsed;
                if (remaining <= TimeSpan.Zero) throw new TimeoutException("Color write deadline expired.");
                await _transport.SetFeatureReportAsync(endpoint,
                    F87ProWiredFeatureCodec.ToWindowsFeatureReport(frame), remaining, token).ConfigureAwait(false);
            }
        }

        private static bool Equal(byte[] left, byte[] right)
        {
            if (left.Length != right.Length) return false;
            for (int i = 0; i < left.Length; i++) if (left[i] != right[i]) return false;
            return true;
        }
        private static string Hash(byte[] data)
        {
            using (SHA256 hash = SHA256.Create())
                return BitConverter.ToString(hash.ComputeHash(data)).Replace("-", "");
        }
        private static void Save(string path, byte[] data)
        {
            using (FileStream stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                stream.Write(data, 0, data.Length);
                stream.Flush(true);
            }
        }
    }
}
