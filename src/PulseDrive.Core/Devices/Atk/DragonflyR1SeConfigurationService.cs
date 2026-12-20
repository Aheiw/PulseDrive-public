using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using PulseDrive.Core.Protocols.Atk;
using PulseDrive.Core.Transport;

namespace PulseDrive.Core.Devices.Atk
{
    public sealed class DragonflyR1SeConfigurationResult
    {
        internal DragonflyR1SeConfigurationResult(string path, bool changed, DragonflyR1SeRawBackup configuration)
        {
            BackupPath = path;
            Changed = changed;
            Configuration = configuration;
        }
        public string BackupPath { get; private set; }
        public bool Changed { get; private set; }
        public DragonflyR1SeRawBackup Configuration { get; private set; }
    }

    public sealed class DragonflyR1SeConfigurationException : IOException
    {
        internal DragonflyR1SeConfigurationException(Exception error, bool restored, string path)
            : base(restored ? "Mouse transaction failed; the complete baseline was restored." :
                "Mouse transaction interrupted; writes remain blocked pending recovery.", error)
        {
            RollbackComplete = restored;
            BackupPath = path;
        }
        public bool RollbackComplete { get; private set; }
        public string BackupPath { get; private set; }
    }

    public sealed class DragonflyR1SeConfigurationService
    {
        private readonly IHidTransport _transport;
        private readonly string _backupDirectory;
        private readonly DragonflyR1SeRecoveryStore _store;

        public DragonflyR1SeConfigurationService(IHidTransport transport, string backupDirectory)
            : this(transport, backupDirectory, DragonflyR1SeRecoveryStore.DefaultDirectory) { }

        internal DragonflyR1SeConfigurationService(
            IHidTransport transport, string backupDirectory, string recoveryDirectory)
        {
            if (transport == null) throw new ArgumentNullException("transport");
            if (String.IsNullOrWhiteSpace(backupDirectory)) throw new ArgumentException("Missing backup directory.");
            _transport = transport;
            _backupDirectory = Path.GetFullPath(backupDirectory);
            _store = new DragonflyR1SeRecoveryStore(recoveryDirectory);
        }

        public DragonflyR1SeRecoveryStatus GetRecoveryStatus() { return _store.Status(); }

        public async Task<DragonflyR1SeRawBackup> ReadCompleteAsync(
            HidEndpoint endpoint, TimeSpan timeout, CancellationToken token)
        {
            Validate(endpoint, timeout, false);
            Stopwatch elapsed = Stopwatch.StartNew();
            using (await _store.AcquireAsync(Remaining(timeout, elapsed, token), token).ConfigureAwait(false))
            using (await DeviceTransactionGate.AcquireAsync(
                endpoint, Remaining(timeout, elapsed, token), token).ConfigureAwait(false))
            {
                DragonflyR1SeRawBackup first = await ReadWithoutLockAsync(endpoint, timeout, elapsed, token).ConfigureAwait(false);
                DragonflyR1SeRawBackup second = await ReadWithoutLockAsync(endpoint, timeout, elapsed, token).ConfigureAwait(false);
                if (!first.SameDeviceState(second))
                    throw new InvalidDataException("The mouse changed while its complete backup was being read.");
                Remaining(timeout, elapsed, token);
                return second;
            }
        }

        public async Task<string> BackupAsync(HidEndpoint endpoint, TimeSpan timeout, CancellationToken token)
        {
            Stopwatch elapsed = Stopwatch.StartNew();
            DragonflyR1SeRawBackup backup = await ReadCompleteAsync(
                endpoint, Remaining(timeout, elapsed, token), token).ConfigureAwait(false);
            Remaining(timeout, elapsed, token);
            string path = SaveBackup(backup);
            Remaining(timeout, elapsed, token);
            return path;
        }

        public Task<DragonflyR1SeConfigurationResult> ApplyAsync(
            HidEndpoint endpoint, DragonflyR1SeConfigurationDraft draft, TimeSpan timeout, CancellationToken token)
        {
            EnsurePublicWriteGate(endpoint);
            if (draft == null) throw new ArgumentNullException("draft");
            _store.EnsureClear();
            return ApplyVerifiedAsync(endpoint, draft, timeout, token);
        }

        private async Task<DragonflyR1SeConfigurationResult> ApplyVerifiedAsync(
            HidEndpoint endpoint, DragonflyR1SeConfigurationDraft draft, TimeSpan timeout, CancellationToken token)
        {
            draft.ValidateBindings();
            if (!draft.Baseline.MatchesEndpoint(endpoint))
                throw new InvalidDataException("This mouse backup belongs to another endpoint.");
            Stopwatch elapsed = Stopwatch.StartNew();
            DragonflyR1SeRawBackup verified = await ReadCompleteAsync(
                endpoint, Remaining(timeout, elapsed, token), token).ConfigureAwait(false);
            if (!verified.SameDeviceState(draft.Baseline))
                throw new InvalidOperationException("The full mouse configuration has changed.");
            draft.ValidateBindings();
            return await ApplyCandidateAsync(endpoint, draft, Remaining(timeout, elapsed, token), token).ConfigureAwait(false);
        }

        public Task RecoverAsync(HidEndpoint endpoint, TimeSpan timeout, CancellationToken token)
        {
            EnsurePublicWriteGate(endpoint);
            return RecoverCandidateAsync(endpoint, timeout, token);
        }

        public Task<DragonflyR1SeConfigurationResult> SwitchProfileAsync(HidEndpoint endpoint,
            DragonflyR1SeRawBackup expected, byte target, TimeSpan timeout, CancellationToken token)
        {
            EnsurePublicWriteGate(endpoint);
            if (expected == null || expected.ProfileIndex > 3 || target > 3)
                throw new InvalidDataException("板载档案编号超出范围。");
            List<DragonflyR1SeRawWrite> writes = new List<DragonflyR1SeRawWrite>();
            if (target != expected.ProfileIndex)
                writes.Add(new DragonflyR1SeRawWrite(DragonflyR1SeRawWrite.Profile,
                    new[] { expected.ProfileIndex }, new[] { target }));
            return ExecuteAsync(endpoint, expected, writes, timeout, token);
        }

        internal async Task<DragonflyR1SeConfigurationResult> ApplyCandidateAsync(
            HidEndpoint endpoint, DragonflyR1SeConfigurationDraft draft, TimeSpan timeout, CancellationToken token)
        {
            Validate(endpoint, timeout, true);
            if (draft == null) throw new ArgumentNullException("draft");
            if (!draft.Baseline.MatchesEndpoint(endpoint)) throw new InvalidDataException("The backup belongs to another interface.");
            return await ExecuteAsync(endpoint, draft.Baseline, draft.CreateWrites(), timeout, token).ConfigureAwait(false);
        }

        private async Task<DragonflyR1SeConfigurationResult> ExecuteAsync(HidEndpoint endpoint,
            DragonflyR1SeRawBackup baseline, IList<DragonflyR1SeRawWrite> writes, TimeSpan timeout, CancellationToken token)
        {
            Validate(endpoint, timeout, true);
            if (!baseline.MatchesEndpoint(endpoint)) throw new InvalidDataException("请使用原鼠标接口。");
            foreach (var write in writes) DragonflyR1SeConfigurationDraft.ValidateWrite(baseline, write);
            Stopwatch elapsed = Stopwatch.StartNew();
            using (await _store.AcquireAsync(Remaining(timeout, elapsed, token), token).ConfigureAwait(false))
            using (await DeviceTransactionGate.AcquireAsync(
                endpoint, Remaining(timeout, elapsed, token), token).ConfigureAwait(false))
            {
                _store.EnsureClear();
                DragonflyR1SeRawBackup current = await ReadWithoutLockAsync(endpoint, timeout, elapsed, token).ConfigureAwait(false);
                if (!baseline.SameDeviceState(current))
                    throw new InvalidDataException("Identity, firmware, profile, or complete configuration changed.");
                if (writes.Count == 0) return new DragonflyR1SeConfigurationResult(null, false, current);
                Remaining(timeout, elapsed, token);
                string path = SaveBackup(current);
                Remaining(timeout, elapsed, token);
                DragonflyR1SeRecoveryRecord record = new DragonflyR1SeRecoveryRecord
                {
                    Backup = current, Writes = writes, Attempted = 0
                };
                _store.Save(record, false);
                Exception operationError = null;
                try
                {
                    for (int i = 0; i < writes.Count; i++)
                    {
                        await VerifyBindingAsync(endpoint, current, timeout, elapsed, token).ConfigureAwait(false);
                        byte[] justRead = await ReadBytesAsync(endpoint, writes[i].Address,
                            writes[i].Original.Length, timeout, elapsed, token).ConfigureAwait(false);
                        if (!DragonflyR1SeRawBackup.Equal(justRead, writes[i].Original))
                            throw new InvalidDataException("The next ATK write range changed after its baseline was read.");
                        Remaining(timeout, elapsed, token);
                        record.Attempted = i + 1;
                        _store.Save(record, true);
                        Remaining(timeout, elapsed, token);
                        await WriteVerifyAsync(endpoint, writes[i].Address, writes[i].Desired,
                            timeout, elapsed, token).ConfigureAwait(false);
                    }
                    DragonflyR1SeRawBackup final = await ReadWithoutLockAsync(endpoint, timeout, elapsed, token).ConfigureAwait(false);
                    EnsureExpected(record, final, false);
                    if (writes[0].Address == DragonflyR1SeRawWrite.Profile &&
                        !final.SameDeviceState(await ReadWithoutLockAsync(endpoint, timeout, elapsed, token).ConfigureAwait(false)))
                        throw new InvalidDataException("切换后档案读取不一致。");
                    Remaining(timeout, elapsed, token);
                    _store.Clear();
                    return new DragonflyR1SeConfigurationResult(path, true, final);
                }
                catch (Exception error)
                {
                    operationError = error;
                }
                bool restored = false;
                try
                {
                    // Cleanup has one independent bound; failure stops all further output.
                    await RestoreWithoutLockAsync(endpoint, record, TimeSpan.FromSeconds(30),
                        Stopwatch.StartNew(), CancellationToken.None).ConfigureAwait(false);
                    restored = true;
                }
                catch (Exception recoveryError)
                {
                    if (!(recoveryError is IOException) && !(recoveryError is InvalidDataException) &&
                        !(recoveryError is InvalidOperationException) &&
                        !(recoveryError is OperationCanceledException) && !(recoveryError is TimeoutException))
                        throw;
                }
                throw new DragonflyR1SeConfigurationException(operationError, restored, path);
            }
        }

        internal async Task RecoverCandidateAsync(HidEndpoint endpoint, TimeSpan timeout, CancellationToken token)
        {
            Validate(endpoint, timeout, true);
            Stopwatch elapsed = Stopwatch.StartNew();
            using (await _store.AcquireAsync(Remaining(timeout, elapsed, token), token).ConfigureAwait(false))
            using (await DeviceTransactionGate.AcquireAsync(
                endpoint, Remaining(timeout, elapsed, token), token).ConfigureAwait(false))
            {
                if (!_store.HasPending) throw new InvalidOperationException("There is no interrupted ATK transaction.");
                DragonflyR1SeRecoveryRecord record = _store.Load();
                if (!record.Backup.MatchesEndpoint(endpoint))
                    throw new InvalidDataException("The interrupted transaction belongs to another interface.");
                await RestoreWithoutLockAsync(endpoint, record, timeout, elapsed, token).ConfigureAwait(false);
            }
        }

        private async Task RestoreWithoutLockAsync(HidEndpoint endpoint, DragonflyR1SeRecoveryRecord record,
            TimeSpan timeout, Stopwatch elapsed, CancellationToken token)
        {
            DragonflyR1SeRawBackup current = await ReadWithoutLockAsync(endpoint, timeout, elapsed, token).ConfigureAwait(false);
            EnsureExpected(record, current, true);
            if (record.Writes.Any(w => w.Address >= 0x300 && !DragonflyR1SeRawLayout.Chunks().Any(
                c => c.Address == w.Address && c.Length == w.Original.Length)))
            {
                record = AlignLegacyRecovery(record, current);
                // Persist the new atomic boundaries before any rollback output. A second
                // interruption must accept independently restored canonical chunks.
                Remaining(timeout, elapsed, token);
                if (record.Writes.Count > 0) _store.Save(record, true);
            }
            for (int i = record.Attempted - 1; i >= 0; i--)
            {
                DragonflyR1SeRawWrite write = record.Writes[i];
                await VerifyBindingAsync(endpoint, write.Address == DragonflyR1SeRawWrite.Profile ? current : record.Backup,
                    timeout, elapsed, token).ConfigureAwait(false);
                byte[] data = await ReadBytesAsync(endpoint, write.Address, write.Original.Length,
                    timeout, elapsed, token).ConfigureAwait(false);
                if (DragonflyR1SeRawBackup.Equal(data, write.Original)) continue;
                if (!DragonflyR1SeRawBackup.Equal(data, write.Desired))
                    throw new InvalidDataException("Recovery encountered an unrelated or partial block.");
                await WriteVerifyAsync(endpoint, write.Address, write.Original, timeout, elapsed, token).ConfigureAwait(false);
            }
            DragonflyR1SeRawBackup restored = await ReadWithoutLockAsync(endpoint, timeout, elapsed, token).ConfigureAwait(false);
            if (!record.Backup.SameDeviceState(restored))
                throw new InvalidDataException("The complete restored mouse configuration did not match its backup.");
            Remaining(timeout, elapsed, token);
            _store.Clear();
        }

        private static DragonflyR1SeRecoveryRecord AlignLegacyRecovery(
            DragonflyR1SeRecoveryRecord record, DragonflyR1SeRawBackup current)
        {
            List<DragonflyR1SeRawWrite> writes = new List<DragonflyR1SeRawWrite>();
            HashSet<int> included = new HashSet<int>();
            foreach (DragonflyR1SeRawWrite write in record.Writes.Take(record.Attempted))
            {
                if (write.Address < 0x300)
                {
                    writes.Add(write);
                    continue;
                }
                foreach (DragonflyR1SeRawRegion chunk in DragonflyR1SeRawLayout.Chunks())
                {
                    if (chunk.Address >= write.Address + write.Original.Length ||
                        chunk.Address + chunk.Length <= write.Address || !included.Add(chunk.Address)) continue;
                    DragonflyR1SeRawRegion region = DragonflyR1SeRawLayout.ConfigurationRegions.Single(
                        r => chunk.Address >= r.Address && chunk.Address + chunk.Length <= r.Address + r.Length);
                    int offset = chunk.Address - region.Address;
                    byte[] original = record.Backup.CopyRegion(region.Address).Skip(offset).Take(chunk.Length).ToArray();
                    byte[] observed = current.CopyRegion(region.Address).Skip(offset).Take(chunk.Length).ToArray();
                    if (!DragonflyR1SeRawBackup.Equal(original, observed))
                        writes.Add(new DragonflyR1SeRawWrite(chunk.Address, original, observed));
                }
            }
            return new DragonflyR1SeRecoveryRecord
            {
                Backup = record.Backup, Writes = writes, Attempted = writes.Count
            };
        }

        private static void EnsureExpected(DragonflyR1SeRecoveryRecord record, DragonflyR1SeRawBackup actual, bool recovery)
        {
            DragonflyR1SeRawWrite change = record.Writes.FirstOrDefault(w => w.Address < 0);
            if (change != null)
            {
                bool profile = change.Address == DragonflyR1SeRawWrite.Profile;
                byte value = profile ? actual.ProfileIndex : actual.CopyFarDistanceReport()[6];
                if (!record.Backup.SameDevice(actual, profile) || !(recovery && value == change.Original[0] ||
                    record.Writes.IndexOf(change) < record.Attempted && value == change.Desired[0]))
                    throw new InvalidDataException("鼠标档案或远距离模式与事务不一致。");
                if (profile && value == change.Desired[0]) return;
            }
            if (!record.Backup.SameDevice(actual) || !record.Backup.SameAuxiliary(actual,
                change != null && change.Address == DragonflyR1SeRawWrite.Distance))
                throw new InvalidDataException("Mouse identity, firmware, profile, interface, or auxiliary configuration changed.");
            foreach (DragonflyR1SeRawRegion region in DragonflyR1SeRawLayout.ConfigurationRegions)
            {
                byte[] before = record.Backup.CopyRegion(region.Address);
                byte[] after = actual.CopyRegion(region.Address);
                for (int i = 0; i < record.Writes.Count; i++)
                {
                    DragonflyR1SeRawWrite write = record.Writes[i];
                    int offset = write.Address - region.Address;
                    if (offset < 0 || offset + write.Original.Length > region.Length) continue;
                    byte[] observed = new byte[write.Original.Length];
                    Buffer.BlockCopy(after, offset, observed, 0, observed.Length);
                    bool original = DragonflyR1SeRawBackup.Equal(observed, write.Original);
                    bool desired = DragonflyR1SeRawBackup.Equal(observed, write.Desired);
                    if (recovery ? !(original || i < record.Attempted && desired) : !desired)
                        throw new InvalidDataException("An ATK transaction block has unexpected bytes.");
                    Buffer.BlockCopy(write.Original, 0, after, offset, write.Original.Length);
                }
                if (!DragonflyR1SeRawBackup.Equal(before, after))
                    throw new InvalidDataException("An untouched ATK configuration byte changed.");
            }
        }

        private async Task WriteVerifyAsync(HidEndpoint endpoint, int address, byte[] data,
            TimeSpan timeout, Stopwatch elapsed, CancellationToken token)
        {
            if (address < 0)
            {
                bool profile = address == DragonflyR1SeRawWrite.Profile;
                byte[] request = profile ? DragonflyR1SeDeviceInfoCodec.CreateCurrentConfigSwitchCandidateRequest(data[0]) :
                    AuxiliaryRequest(0x16);
                if (!profile)
                {
                    if (address != DragonflyR1SeRawWrite.Distance) throw new InvalidDataException("不支持的鼠标设置。");
                    request[5] = 10;
                    request[6] = data[0];
                    DragonflyR1SeRawLayout.SetChecksum(request);
                }
                byte[] result = await ExchangeMatchedAsync(endpoint, request, Remaining(timeout, elapsed, token), token)
                    .ConfigureAwait(false);
                CheckControl(result, request[1]);
                await Task.Delay(profile ? 150 : 50, token).ConfigureAwait(false);
                byte[] verify = await ReadBytesAsync(endpoint, address, 1, timeout, elapsed, token).ConfigureAwait(false);
                if (verify[0] != data[0]) throw new InvalidDataException("切档或超远距离模式回读不一致。");
                return;
            }
            byte[] ack = await ExchangeMatchedAsync(endpoint,
                DragonflyR1SeRawLayout.Request(7, address, data.Length, data),
                Remaining(timeout, elapsed, token), token).ConfigureAwait(false);
            Remaining(timeout, elapsed, token);
            if (!DragonflyR1SeRawLayout.ValidFrame(ack, 7, address, data.Length))
                throw new InvalidDataException("ATK write ACK failed command, range, status, or checksum validation.");
            byte[] read = await ReadBytesAsync(endpoint, address, data.Length, timeout, elapsed, token).ConfigureAwait(false);
            if (!DragonflyR1SeRawBackup.Equal(read, data))
                throw new InvalidDataException("ATK write readback differed from the requested bytes.");
        }

        private static void CheckControl(byte[] frame, byte command)
        {
            if (frame == null || frame.Length != 17 || frame[0] != 8 || frame[1] != command ||
                frame[2] != 0 || !DragonflyR1SeRawLayout.ValidChecksum(frame))
                throw new InvalidDataException("鼠标控制命令未通过校验。");
        }

        private async Task<byte[]> ReadBytesAsync(HidEndpoint endpoint, int address, int length,
            TimeSpan timeout, Stopwatch elapsed, CancellationToken token)
        {
            if (address == DragonflyR1SeRawWrite.Profile || address == DragonflyR1SeRawWrite.Distance)
            {
                byte[] request = address == DragonflyR1SeRawWrite.Profile ?
                    DragonflyR1SeDeviceInfoCodec.CreateCurrentConfigIndexRequest() : AuxiliaryRequest(0x17);
                byte[] result = await ExchangeMatchedAsync(endpoint, request, Remaining(timeout, elapsed, token), token)
                    .ConfigureAwait(false);
                CheckControl(result, request[1]);
                return new[] { result[6] };
            }
            byte[] frame = await ReadFrameAsync(endpoint, address, length, timeout, elapsed, token).ConfigureAwait(false);
            byte[] bytes = new byte[length];
            Buffer.BlockCopy(frame, 6, bytes, 0, length);
            return bytes;
        }

        private async Task<byte[]> ReadFrameAsync(HidEndpoint endpoint, int address, int length,
            TimeSpan timeout, Stopwatch elapsed, CancellationToken token)
        {
            byte[] frame = await ExchangeMatchedAsync(endpoint,
                DragonflyR1SeRawLayout.Request(8, address, length, null),
                Remaining(timeout, elapsed, token), token).ConfigureAwait(false);
            Remaining(timeout, elapsed, token);
            // Only repeat an unambiguous read with a damaged checksum. Never repeat a write.
            if (frame != null && frame.Length == 17 && frame[0] == 8 && frame[1] == 8 &&
                frame[2] == 0 && frame[3] == (byte)(address >> 8) && frame[4] == (byte)address &&
                frame[5] == length && !DragonflyR1SeRawLayout.ValidChecksum(frame))
            {
                byte[] first = null;
                for (int i = 0; i < 2; i++)
                {
                    await Task.Delay(25, token).ConfigureAwait(false);
                    frame = await ExchangeMatchedAsync(endpoint, DragonflyR1SeRawLayout.Request(8, address, length, null),
                        Remaining(timeout, elapsed, token), token).ConfigureAwait(false);
                    Remaining(timeout, elapsed, token);
                    if (!DragonflyR1SeRawLayout.ValidFrame(frame, 8, address, length)) break;
                    if (first != null && !DragonflyR1SeRawBackup.Equal(first, frame))
                        throw new InvalidDataException(String.Format("鼠标 {0:X4}/{1} 重读结果不一致。", address, length));
                    first = frame;
                }
            }
            if (!DragonflyR1SeRawLayout.ValidFrame(frame, 8, address, length))
                throw new InvalidDataException(String.Format(
                    "Invalid ATK EEPROM response at {0:X4}/{1}: {2}.", address, length,
                    frame == null ? "null report" : frame.Length != 17 ? "report length=" + frame.Length :
                        String.Format("report={0:X2}, command={1:X2}, status={2:X2}, address={3:X2}{4:X2}, length={5}, checksum={6}",
                            frame[0], frame[1], frame[2], frame[3], frame[4], frame[5],
                            DragonflyR1SeRawLayout.ValidChecksum(frame))));
            return frame;
        }

        private async Task<byte[]> ExchangeMatchedAsync(HidEndpoint endpoint, byte[] request,
            TimeSpan timeout, CancellationToken token)
        {
            if (DragonflyR1SeConnectionClassifier.IsDongleControlEndpoint(endpoint))
            {
                TimeSpan pause = TimeSpan.FromMilliseconds(50);
                if (timeout <= pause) throw new TimeoutException("ATK receiver query deadline expired.");
                await Task.Delay(pause, token).ConfigureAwait(false);
                timeout -= pause;
            }
            TimeSpan limit = timeout > TimeSpan.FromSeconds(3) ? TimeSpan.FromSeconds(3) : timeout;
            IFilteredHidTransport filtered = _transport as IFilteredHidTransport;
            int ignored = 0;
            try
            {
                if (filtered == null)
                    return await _transport.ExchangeAsync(endpoint, request, limit, token).ConfigureAwait(false);
                return await filtered.ExchangeUntilAsync(endpoint, request, delegate(byte[] report)
                {
                    if (report == null || report.Length != 17 || report[0] != 8) return true;
                    if (report[1] != request[1])
                    {
                        if (!DragonflyR1SeRawLayout.ValidChecksum(report)) return true;
                        ignored++;
                        return false;
                    }
                    if (request[1] == 8 &&
                        (report[3] != request[3] || report[4] != request[4] || report[5] != request[5]))
                    {
                        ignored++;
                        return false;
                    }
                    return true;
                }, limit, token).ConfigureAwait(false);
            }
            catch (TimeoutException error)
            {
                throw new TimeoutException(String.Format(
                    "ATK command {0:X2} at {1:X2}{2:X2}/{3} timed out after {4} unrelated reports. {5}",
                    request[1], request[3], request[4], request[5], ignored, error.Message), error);
            }
        }

        private async Task<DragonflyR1SeRawBackup> ReadWithoutLockAsync(
            HidEndpoint endpoint, TimeSpan timeout, Stopwatch elapsed, CancellationToken token)
        {
            if (DragonflyR1SeConnectionClassifier.IsDongleControlEndpoint(endpoint))
            {
                byte[] status = await ExchangeMatchedAsync(endpoint,
                    DragonflyR1SeIdentityCodec.CreateOnlineReadRequest(), Remaining(timeout, elapsed, token), token)
                    .ConfigureAwait(false);
                DragonflyR1SeOnlineObservation online;
                if (!DragonflyR1SeIdentityCodec.TryParseOnlineReadResponse(status, out online) ||
                    online.RawStatusCode != 0 || online.IsOnline != true)
                    throw new InvalidDataException("ATK receiver response 03 did not confirm that the mouse is online.");
            }
            byte[][] metadata = await ReadMetadataAsync(endpoint, timeout, elapsed, token, true).ConfigureAwait(false);
            List<byte[]> frames = new List<byte[]>();
            foreach (DragonflyR1SeRawRegion chunk in DragonflyR1SeRawLayout.Chunks())
                frames.Add(await ReadFrameAsync(endpoint, chunk.Address, chunk.Length, timeout, elapsed, token).ConfigureAwait(false));
            DragonflyR1SeRawBackup backup = new DragonflyR1SeRawBackup(
                DragonflyR1SeRawBackup.EndpointHash(endpoint), DateTime.UtcNow.Ticks, metadata, frames);
            await VerifyBindingAsync(endpoint, backup, timeout, elapsed, token, true).ConfigureAwait(false);
            Remaining(timeout, elapsed, token);
            return backup;
        }

        private async Task<byte[][]> ReadMetadataAsync(HidEndpoint endpoint, TimeSpan timeout, Stopwatch elapsed,
            CancellationToken token, bool includeAuxiliary)
        {
            byte[][] requests = { DragonflyR1SeIdentityCodec.CreateReadRequest(),
                DragonflyR1SeDeviceInfoCodec.CreateFirmwareVersionRequest(),
                DragonflyR1SeDeviceInfoCodec.CreateCurrentConfigIndexRequest(),
                AuxiliaryRequest(0x17), AuxiliaryRequest(0x19) };
            byte[][] responses = new byte[includeAuxiliary ? 5 : 3][];
            for (int i = 0; i < responses.Length; i++)
            {
                responses[i] = await ExchangeMatchedAsync(endpoint, requests[i],
                    Remaining(timeout, elapsed, token), token).ConfigureAwait(false);
                Remaining(timeout, elapsed, token);
                // Validate before the next output, including immediately after identity.
                bool validStatus = responses[i] != null && responses[i].Length == 17 &&
                    responses[i][0] == 8 && responses[i][1] == requests[i][1] &&
                    (responses[i][2] == 0 || (i == 4 && responses[i][2] == 1)) &&
                    DragonflyR1SeRawLayout.ValidChecksum(responses[i]);
                if (!validStatus)
                    throw new InvalidDataException(String.Format("ATK metadata command {0:X2} rejected ({1})",
                        requests[i][1], responses[i] == null ? "null" :
                        responses[i].Length != 17 ? "length=" + responses[i].Length :
                        String.Format("report={0:X2}, command={1:X2}, status={2:X2}, checksum={3}",
                            responses[i][0], responses[i][1], responses[i][2],
                            DragonflyR1SeRawLayout.ValidChecksum(responses[i]))));
                if (i == 0)
                {
                    DragonflyR1SeDeviceIdentity identity;
                    if (!DragonflyR1SeIdentityCodec.TryParseReadResponse(responses[0], out identity) ||
                        !DragonflyR1SeIdentityCodec.IsSupportedSettingsIdentity(identity))
                        throw new InvalidDataException("Complete ATK backup requires an official R1 SE identity.");
                }
            }
            return responses;
        }

        private async Task VerifyBindingAsync(HidEndpoint endpoint, DragonflyR1SeRawBackup baseline,
            TimeSpan timeout, Stopwatch elapsed, CancellationToken token)
        {
            await VerifyBindingAsync(endpoint, baseline, timeout, elapsed, token, false).ConfigureAwait(false);
        }

        private async Task VerifyBindingAsync(HidEndpoint endpoint, DragonflyR1SeRawBackup baseline,
            TimeSpan timeout, Stopwatch elapsed, CancellationToken token, bool includeAuxiliary)
        {
            byte[][] metadata = await ReadMetadataAsync(endpoint, timeout, elapsed, token, includeAuxiliary).ConfigureAwait(false);
            byte[][] original = baseline.CopyMetadata();
            if (metadata[0][6] != original[0][6] || metadata[0][7] != original[0][7] ||
                metadata[1][6] != original[1][6] || metadata[1][7] != original[1][7] ||
                metadata[2][6] != original[2][6])
                throw new InvalidDataException("ATK identity, firmware, or current profile changed during the transaction.");
            if (includeAuxiliary)
                for (int i = 3; i < 5; i++)
                {
                    if (metadata[i][2] != original[i][2])
                        throw new InvalidDataException("ATK auxiliary configuration status changed during the complete read.");
                    for (int offset = 6; offset < 16; offset++)
                        if (metadata[i][offset] != original[i][offset])
                            throw new InvalidDataException("ATK auxiliary configuration changed during the complete read.");
                }
        }

        private static byte[] AuxiliaryRequest(byte command)
        {
            byte[] frame = new byte[17];
            frame[0] = 8;
            frame[1] = command;
            DragonflyR1SeRawLayout.SetChecksum(frame);
            return frame;
        }

        private string SaveBackup(DragonflyR1SeRawBackup backup)
        {
            string path = Path.Combine(_backupDirectory, "atk-r1se-" +
                DateTime.UtcNow.ToString("yyyyMMdd-HHmmssfff") + "-" + Guid.NewGuid().ToString("N") + ".pdr1raw");
            DragonflyR1SeRawBackupFile.Save(path, backup);
            if (!backup.SameDeviceState(DragonflyR1SeRawBackupFile.Load(path)))
                throw new IOException("The complete ATK backup failed durable validation.");
            return path;
        }

        public static bool CanUseWiredTransaction(HidEndpoint endpoint)
        {
            return DragonflyR1SeConnectionClassifier.IsMouseControlEndpoint(endpoint) &&
                endpoint.InputReportIds != null && endpoint.InputReportIds.Contains(8) &&
                endpoint.OutputReportIds != null && endpoint.OutputReportIds.Contains(8);
        }

        private static void EnsurePublicWriteGate(HidEndpoint endpoint)
        {
            if (!CanUseWiredTransaction(endpoint))
                throw new InvalidOperationException("ATK 配置事务需要 F58F 有线控制接口及双向 Report 08。");
        }

        private static void Validate(HidEndpoint endpoint, TimeSpan timeout, bool writing)
        {
            if (endpoint == null) throw new ArgumentNullException("endpoint");
            if (!DragonflyR1SeConnectionClassifier.IsMouseControlEndpoint(endpoint) &&
                (writing || !DragonflyR1SeConnectionClassifier.IsDongleControlEndpoint(endpoint)))
                throw new InvalidOperationException("ATK complete reads require an observed control candidate; candidate writes require F58F.");
            if (timeout <= TimeSpan.Zero || timeout > TimeSpan.FromMinutes(2))
                throw new ArgumentOutOfRangeException("timeout");
        }

        private static TimeSpan Remaining(TimeSpan timeout, Stopwatch elapsed, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            TimeSpan remaining = timeout - elapsed.Elapsed;
            if (remaining <= TimeSpan.Zero) throw new TimeoutException("The ATK complete configuration transaction timed out.");
            return remaining;
        }
    }
}
