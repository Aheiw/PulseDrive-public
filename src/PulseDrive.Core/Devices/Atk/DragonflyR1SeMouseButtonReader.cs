using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using PulseDrive.Core.Protocols.Atk;
using PulseDrive.Core.Transport;

namespace PulseDrive.Core.Devices.Atk
{
    public sealed class DragonflyR1SeMouseButtonSnapshot
    {
        internal DragonflyR1SeMouseButtonSnapshot(
            DragonflyR1SeDeviceIdentity identity,
            IList<DragonflyR1SeMouseButtonRecord> records, IList<byte> statusCodes,
            IDictionary<int, DragonflyR1SeMouseShortcutObservation> shortcuts)
        {
            Identity = identity;
            Records = new ReadOnlyCollection<DragonflyR1SeMouseButtonRecord>(
                new List<DragonflyR1SeMouseButtonRecord>(records));
            RawStatusCodes = new ReadOnlyCollection<byte>(new List<byte>(statusCodes));
            Shortcuts = new ReadOnlyDictionary<int, DragonflyR1SeMouseShortcutObservation>(
                new Dictionary<int, DragonflyR1SeMouseShortcutObservation>(shortcuts));
        }

        public DragonflyR1SeDeviceIdentity Identity { get; private set; }
        public IList<DragonflyR1SeMouseButtonRecord> Records { get; private set; }
        public IList<byte> RawStatusCodes { get; private set; }
        public IDictionary<int, DragonflyR1SeMouseShortcutObservation> Shortcuts { get; private set; }
    }

    public sealed class DragonflyR1SeMouseShortcutObservation
    {
        internal DragonflyR1SeMouseShortcutObservation(
            DragonflyR1SeMouseShortcutData data, IList<byte> statuses)
        {
            Data = data;
            RawStatusCodes = new ReadOnlyCollection<byte>(new List<byte>(statuses));
        }

        public DragonflyR1SeMouseShortcutData Data { get; private set; }
        public IList<byte> RawStatusCodes { get; private set; }
    }

    public sealed class DragonflyR1SeMouseButtonReader
    {
        private readonly IHidTransport _transport;

        public DragonflyR1SeMouseButtonReader(IHidTransport transport)
        {
            if (transport == null) throw new ArgumentNullException("transport");
            _transport = transport;
        }

        public Task<DragonflyR1SeMouseButtonSnapshot> ReadAsync(
            HidEndpoint endpoint, TimeSpan timeout, CancellationToken cancellationToken)
        {
            return ReadCoreAsync(endpoint, false, timeout, cancellationToken);
        }

        public Task<DragonflyR1SeMouseButtonSnapshot> ReadWithShortcutsAsync(
            HidEndpoint endpoint, TimeSpan timeout, CancellationToken cancellationToken)
        {
            return ReadCoreAsync(endpoint, true, timeout, cancellationToken);
        }

        private async Task<DragonflyR1SeMouseButtonSnapshot> ReadCoreAsync(
            HidEndpoint endpoint, bool includeShortcuts, TimeSpan timeout, CancellationToken cancellationToken)
        {
            if (!DragonflyR1SeConnectionClassifier.IsMouseControlEndpoint(endpoint))
                throw new ArgumentException("Button reads require the F58F FF02 I/O candidate.", "endpoint");
            if (timeout <= TimeSpan.Zero) throw new ArgumentOutOfRangeException("timeout");
            cancellationToken.ThrowIfCancellationRequested();
            Stopwatch elapsed = Stopwatch.StartNew();
            using (await DeviceTransactionGate.AcquireAsync(endpoint, timeout, cancellationToken).ConfigureAwait(false))
            {
                byte[] response = await _transport.ExchangeAsync(endpoint,
                    DragonflyR1SeIdentityCodec.CreateReadRequest(),
                    Remaining(timeout, elapsed), cancellationToken).ConfigureAwait(false);
                DragonflyR1SeDeviceIdentity identity;
                if (!DragonflyR1SeIdentityCodec.TryParseReadResponse(response, out identity) ||
                    !DragonflyR1SeIdentityCodec.IsSupportedSettingsIdentity(identity))
                    throw new InvalidDataException("Button reads require an official R1 SE or R1 SE+ identity.");

                List<DragonflyR1SeMouseButtonRecord> records = new List<DragonflyR1SeMouseButtonRecord>(6);
                List<byte> statuses = new List<byte>(3);
                foreach (int address in DragonflyR1SeMouseButtonCodec.ReadAddresses)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    response = await _transport.ExchangeAsync(endpoint,
                        DragonflyR1SeMouseButtonCodec.CreateReadRequest(address),
                        Remaining(timeout, elapsed), cancellationToken).ConfigureAwait(false);
                    IList<DragonflyR1SeMouseButtonRecord> block;
                    byte rawStatus;
                    if (!DragonflyR1SeMouseButtonCodec.TryParseReadResponse(response, address, out block, out rawStatus))
                        throw new InvalidDataException("Invalid ATK button block response.");
                    records.AddRange(block);
                    statuses.Add(rawStatus);
                }
                Dictionary<int, DragonflyR1SeMouseShortcutObservation> shortcuts =
                    new Dictionary<int, DragonflyR1SeMouseShortcutObservation>();
                for (int slot = 0; includeShortcuts && slot < records.Count; slot++)
                {
                    if (records[slot].KeyClass != 5) continue;
                    byte[] raw = new byte[20];
                    List<byte> shortcutStatuses = new List<byte>(2);
                    for (int block = 0; block < 2; block++)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        response = await _transport.ExchangeAsync(endpoint,
                            DragonflyR1SeMouseShortcutCodec.CreateReadRequest(slot, block),
                            Remaining(timeout, elapsed), cancellationToken).ConfigureAwait(false);
                        byte[] data;
                        byte status;
                        if (!DragonflyR1SeMouseShortcutCodec.TryParseReadResponse(
                            response, slot, block, out data, out status))
                            throw new InvalidDataException("Invalid ATK shortcut response.");
                        Buffer.BlockCopy(data, 0, raw, block * 10, 10);
                        shortcutStatuses.Add(status);
                    }
                    DragonflyR1SeMouseShortcutData shortcut;
                    if (!DragonflyR1SeMouseShortcutCodec.TryParseData(raw, out shortcut))
                        throw new InvalidDataException("Invalid ATK shortcut count or data checksum.");
                    shortcuts.Add(slot, new DragonflyR1SeMouseShortcutObservation(shortcut, shortcutStatuses));
                }
                cancellationToken.ThrowIfCancellationRequested();
                Remaining(timeout, elapsed);
                return new DragonflyR1SeMouseButtonSnapshot(identity, records, statuses, shortcuts);
            }
        }

        private static TimeSpan Remaining(TimeSpan timeout, Stopwatch elapsed)
        {
            TimeSpan remaining = timeout - elapsed.Elapsed;
            if (remaining <= TimeSpan.Zero) throw new TimeoutException("The ATK button read exceeded its deadline.");
            return remaining;
        }
    }
}
