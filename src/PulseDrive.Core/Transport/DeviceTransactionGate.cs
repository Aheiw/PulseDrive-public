using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace PulseDrive.Core.Transport
{
    public static class DeviceWriteRecovery
    {
        public static string GetPath(HidEndpoint endpoint)
        {
            if (endpoint == null) throw new ArgumentNullException("endpoint");
            string key;
            using (SHA256 hash = SHA256.Create())
                key = BitConverter.ToString(hash.ComputeHash(
                    Encoding.UTF8.GetBytes(endpoint.DevicePath.ToUpperInvariant()))).Replace("-", "");
            return Path.Combine(Environment.GetFolderPath(
                Environment.SpecialFolder.LocalApplicationData), "PulseDrive",
                "pending-recovery", key + ".journal");
        }

        public static void AssertNoPending(HidEndpoint endpoint)
        {
            string path = GetPath(endpoint);
            if (File.Exists(path))
                throw new InvalidOperationException(
                    "This device requires verified recovery before any further write: " + path);
        }

        public static void Begin(HidEndpoint endpoint, string recoveryRecord)
        {
            if (String.IsNullOrWhiteSpace(recoveryRecord))
                throw new ArgumentException("A durable recovery record is required.", "recoveryRecord");
            string record = Path.GetFullPath(recoveryRecord);
            if (!File.Exists(record)) throw new FileNotFoundException("Recovery record is missing.", record);
            string path = GetPath(endpoint);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            using (FileStream stream = new FileStream(
                path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                byte[] data = Encoding.UTF8.GetBytes(record + "\n" + RecordDigest(record));
                stream.Write(data, 0, data.Length);
                stream.Flush(true);
            }
        }

        public static void Complete(HidEndpoint endpoint, string recoveryRecord)
        {
            string path = GetPath(endpoint);
            if (!File.Exists(path)) return;
            AssertRecoveryOwner(endpoint, recoveryRecord);
            File.Delete(path);
        }

        private static string RecordDigest(string record)
        {
            FileInfo file = new FileInfo(record);
            if (!file.Exists || file.Length == 0 || file.Length > 65536 ||
                (file.Attributes & FileAttributes.ReparsePoint) != 0)
                throw new InvalidDataException("Missing or invalid recovery record.");
            using (SHA256 hash = SHA256.Create())
                return Convert.ToBase64String(hash.ComputeHash(File.ReadAllBytes(record)));
        }

        internal static string PendingPath(HidEndpoint endpoint)
        {
            FileInfo file = new FileInfo(GetPath(endpoint));
            if (!file.Exists) return null;
            if (file.Length < 1 || file.Length > 65536 ||
                (file.Attributes & FileAttributes.ReparsePoint) != 0)
                throw new InvalidDataException("Invalid pending recovery marker.");
            string[] lines = File.ReadAllLines(file.FullName, Encoding.UTF8);
            if (lines.Length < 1 || lines.Length > 2 || !Path.IsPathRooted(lines[0]))
                throw new InvalidDataException("Invalid pending recovery location.");
            return Path.GetFullPath(lines[0]);
        }

        public static void AssertRecoveryOwner(HidEndpoint endpoint, string recoveryRecord)
        {
            string recorded = PendingPath(endpoint);
            if (!String.Equals(recorded, Path.GetFullPath(recoveryRecord),
                StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Pending recovery belongs to a different transaction.");
            string[] lines = File.ReadAllLines(GetPath(endpoint), Encoding.UTF8);
            // Older journals only stored the path. Their payloads have separate checksums.
            if (lines.Length == 2 && lines[1] != RecordDigest(recorded))
                throw new InvalidDataException("Recovery record changed after the transaction started.");
        }
    }

    public static class DeviceTransactionGate
    {
        private static readonly ConcurrentDictionary<string, SemaphoreSlim> Gates =
            new ConcurrentDictionary<string, SemaphoreSlim>(StringComparer.OrdinalIgnoreCase);

        public static async Task<IDisposable> AcquireAsync(
            HidEndpoint endpoint,
            TimeSpan timeout,
            CancellationToken cancellationToken)
        {
            if (endpoint == null)
            {
                throw new ArgumentNullException("endpoint");
            }
            if (timeout <= TimeSpan.Zero)
            {
                throw new ArgumentOutOfRangeException("timeout");
            }

            Stopwatch elapsed = Stopwatch.StartNew();
            SemaphoreSlim gate = Gates.GetOrAdd(
                endpoint.DevicePath,
                delegate { return new SemaphoreSlim(1, 1); });
            bool acquired = await gate.WaitAsync(timeout, cancellationToken).ConfigureAwait(false);
            if (!acquired)
            {
                throw new TimeoutException(String.Format(
                    "Waiting for the HID transaction on interface {0} timed out.",
                    endpoint.DescriptorIdentity));
            }

            try
            {
                string directory = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "PulseDrive", "transaction-locks");
                Directory.CreateDirectory(directory);
                string key;
                using (SHA256 hash = SHA256.Create())
                    key = BitConverter.ToString(hash.ComputeHash(
                        Encoding.UTF8.GetBytes(endpoint.DevicePath.ToUpperInvariant()))).Replace("-", "");
                string path = Path.Combine(directory, key + ".lock");
                while (true)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    try
                    {
                        return new Lease(gate, new FileStream(
                            path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None));
                    }
                    catch (IOException error)
                    {
                        int code = error.HResult & 0xFFFF;
                        if (code != 32 && code != 33) throw;
                    }
                    TimeSpan remaining = timeout - elapsed.Elapsed;
                    if (remaining <= TimeSpan.Zero)
                        throw new TimeoutException("Another PulseDrive process is using this HID interface.");
                    await Task.Delay(
                        remaining < TimeSpan.FromMilliseconds(25)
                            ? remaining : TimeSpan.FromMilliseconds(25),
                        cancellationToken).ConfigureAwait(false);
                }
            }
            catch
            {
                gate.Release();
                throw;
            }
        }

        private sealed class Lease : IDisposable
        {
            private SemaphoreSlim _gate;
            private FileStream _processLock;

            public Lease(SemaphoreSlim gate, FileStream processLock)
            {
                _gate = gate;
                _processLock = processLock;
            }

            public void Dispose()
            {
                SemaphoreSlim gate = Interlocked.Exchange(ref _gate, null);
                if (gate != null)
                {
                    _processLock.Dispose();
                    _processLock = null;
                    gate.Release();
                }
            }
        }
    }
}
