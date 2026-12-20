using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace PulseDrive.Core.Devices.Atk
{
    public sealed class DragonflyR1SeRecoveryStatus
    {
        internal DragonflyR1SeRecoveryStatus(bool pending, bool valid, int attempted, string message)
        {
            IsWriteBlocked = pending;
            IsJournalValid = valid;
            AttemptedWriteCount = attempted;
            Message = message;
        }
        public bool IsWriteBlocked { get; private set; }
        public bool IsJournalValid { get; private set; }
        public int AttemptedWriteCount { get; private set; }
        public string Message { get; private set; }
    }

    internal sealed class DragonflyR1SeRecoveryRecord
    {
        internal DragonflyR1SeRawBackup Backup;
        internal IList<DragonflyR1SeRawWrite> Writes;
        internal int Attempted;
    }

    internal sealed class DragonflyR1SeRecoveryStore
    {
        internal static string DefaultDirectory
        {
            get
            {
                return Path.Combine(Environment.GetFolderPath(
                    Environment.SpecialFolder.LocalApplicationData), "PulseDrive", "atk-recovery");
            }
        }
        private readonly string _directory;
        internal DragonflyR1SeRecoveryStore(string directory)
        {
            if (String.IsNullOrWhiteSpace(directory)) throw new ArgumentException("Missing recovery directory.");
            _directory = Path.GetFullPath(directory);
        }
        internal string JournalPath { get { return Path.Combine(_directory, "r1se.pending"); } }
        internal bool HasPending { get { return File.Exists(JournalPath) || Directory.Exists(JournalPath); } }

        internal DragonflyR1SeRecoveryStatus Status()
        {
            try
            {
                if (!HasPending) return new DragonflyR1SeRecoveryStatus(false, true, 0, "No interrupted mouse transaction.");
                DragonflyR1SeRecoveryRecord record = Load();
                return new DragonflyR1SeRecoveryStatus(true, true, record.Attempted,
                    "An interrupted mouse transaction requires verified recovery.");
            }
            catch (Exception error)
            {
                if (!(error is IOException) && !(error is InvalidDataException) && !(error is UnauthorizedAccessException) &&
                    !(error is ArgumentException)) throw;
                return new DragonflyR1SeRecoveryStatus(true, false, 0,
                    "The mouse recovery record cannot be validated. Writes remain blocked.");
            }
        }

        internal async Task<IDisposable> AcquireAsync(TimeSpan timeout, CancellationToken token)
        {
            Stopwatch elapsed = Stopwatch.StartNew();
            Directory.CreateDirectory(_directory);
            while (true)
            {
                token.ThrowIfCancellationRequested();
                if (elapsed.Elapsed >= timeout) throw new TimeoutException("Waiting for the mouse recovery lock timed out.");
                try
                {
                    return new FileStream(Path.Combine(_directory, "r1se.lock"), FileMode.OpenOrCreate,
                        FileAccess.ReadWrite, FileShare.None);
                }
                catch (IOException) { }
                TimeSpan remaining = timeout - elapsed.Elapsed;
                if (remaining <= TimeSpan.Zero) throw new TimeoutException("The mouse recovery store is busy.");
                await Task.Delay(remaining < TimeSpan.FromMilliseconds(25) ?
                    remaining : TimeSpan.FromMilliseconds(25), token).ConfigureAwait(false);
            }
        }

        internal void EnsureClear()
        {
            if (HasPending) throw new InvalidOperationException(
                "An ATK transaction is pending, including in other service instances. Recovery is required.");
        }

        internal void Save(DragonflyR1SeRecoveryRecord record, bool replace)
        {
            Validate(record);
            using (MemoryStream stream = new MemoryStream())
            using (BinaryWriter writer = new BinaryWriter(stream))
            {
                writer.Write(Encoding.ASCII.GetBytes("PDR1TXN1"));
                byte[] backup = DragonflyR1SeRawBackupFile.Encode(record.Backup);
                writer.Write(backup.Length);
                writer.Write(backup);
                writer.Write(record.Writes.Count);
                writer.Write(record.Attempted);
                foreach (DragonflyR1SeRawWrite write in record.Writes)
                {
                    writer.Write(write.Address);
                    writer.Write(write.Original.Length);
                    writer.Write(write.Original);
                    writer.Write(write.Desired);
                }
                writer.Flush();
                byte[] bytes = DragonflyR1SeRawBackupFile.AppendDigest(stream.ToArray());
                DragonflyR1SeRawBackupFile.AtomicWrite(JournalPath, bytes, replace);
                if (!DragonflyR1SeRawBackup.Equal(bytes,
                    DragonflyR1SeRawBackupFile.ReadBounded(JournalPath, 65536)))
                    throw new IOException("The mouse recovery record could not be durably verified.");
                Load();
            }
        }

        internal DragonflyR1SeRecoveryRecord Load()
        {
            byte[] body = DragonflyR1SeRawBackupFile.ValidateDigest(
                DragonflyR1SeRawBackupFile.ReadBounded(JournalPath, 65536), 65536);
            using (MemoryStream stream = new MemoryStream(body, false))
            using (BinaryReader reader = new BinaryReader(stream))
            {
                if (Encoding.ASCII.GetString(reader.ReadBytes(8)) != "PDR1TXN1")
                    throw new InvalidDataException("Unsupported ATK recovery record.");
                int length = reader.ReadInt32();
                if (length < 40 || length > DragonflyR1SeRawBackupFile.MaximumFileLength)
                    throw new InvalidDataException("Invalid embedded backup length.");
                DragonflyR1SeRecoveryRecord record = new DragonflyR1SeRecoveryRecord();
                record.Backup = DragonflyR1SeRawBackupFile.Decode(reader.ReadBytes(length));
                int count = reader.ReadInt32();
                record.Attempted = reader.ReadInt32();
                if (count < 1 || count > 384) throw new InvalidDataException("Invalid ATK write count.");
                List<DragonflyR1SeRawWrite> writes = new List<DragonflyR1SeRawWrite>(count);
                for (int i = 0; i < count; i++)
                {
                    int address = reader.ReadInt32(), size = reader.ReadInt32();
                    if (size < 1 || size > 10) throw new InvalidDataException("Invalid pending block length.");
                    writes.Add(new DragonflyR1SeRawWrite(address, reader.ReadBytes(size), reader.ReadBytes(size)));
                }
                record.Writes = writes;
                if (stream.Position != stream.Length) throw new InvalidDataException("Trailing ATK journal data.");
                Validate(record);
                return record;
            }
        }

        internal void Clear()
        {
            // Only the transaction service calls this, after full exact restoration/readback.
            File.Delete(JournalPath);
            if (HasPending) throw new IOException("The completed recovery record could not be removed.");
        }

        private static void Validate(DragonflyR1SeRecoveryRecord record)
        {
            if (record == null || record.Backup == null || record.Writes == null ||
                record.Writes.Count < 1 || record.Writes.Count > 384 ||
                record.Attempted < 0 || record.Attempted > record.Writes.Count)
                throw new InvalidDataException("Invalid recovery transaction.");
            HashSet<int> touched = new HashSet<int>();
            foreach (DragonflyR1SeRawWrite write in record.Writes)
            {
                DragonflyR1SeConfigurationDraft.ValidateWrite(record.Backup, write);
                if (write.Address == DragonflyR1SeRawWrite.Profile && record.Writes.Count != 1)
                    throw new InvalidDataException("切档不能与档案编辑同时执行。");
                for (int offset = 0; offset < write.Original.Length; offset++)
                    if (!touched.Add(write.Address + offset))
                        throw new InvalidDataException("Overlapping ATK recovery ranges.");
            }
        }
    }
}
