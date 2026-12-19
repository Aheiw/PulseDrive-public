using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using PulseDrive.Core.Protocols.Atk;
using PulseDrive.Core.Transport;

namespace PulseDrive.Core.Devices.Atk
{
    public sealed class MouseSettingsApplyResult
    {
        internal MouseSettingsApplyResult(
            DragonflyR1SeMouseSettings settings,
            string backupPath,
            bool changed)
        {
            Settings = settings;
            BackupPath = backupPath;
            Changed = changed;
        }

        public DragonflyR1SeMouseSettings Settings { get; private set; }
        public string BackupPath { get; private set; }
        public bool Changed { get; private set; }
    }

    public sealed class MouseSettingsApplyException : IOException
    {
        internal MouseSettingsApplyException(
            Exception operationError,
            bool rollbackComplete,
            string backupPath)
            : base(
                rollbackComplete
                    ? "Mouse settings were not fully applied; attempted changes were rolled back."
                    : "Mouse settings may be partially applied; the backup is retained, but PulseDrive cannot restore it automatically.",
                operationError)
        {
            RollbackComplete = rollbackComplete;
            BackupPath = backupPath;
        }

        public bool RollbackComplete { get; private set; }
        public string BackupPath { get; private set; }
    }

    public sealed class DragonflyR1SeMouseSettingsService
    {
        private const ushort VendorId = 0x3554;
        private const ushort WiredProductId = 0xF58F;
        private const ushort WirelessProductId = 0xF58E;
        private const ushort Usage = 0x0002;
        private const int ReportLength = 17;
        private static readonly TimeSpan RollbackTimeout = TimeSpan.FromSeconds(2);
        private readonly IHidTransport _transport;
        private readonly string _backupDirectory;

        public DragonflyR1SeMouseSettingsService(IHidTransport transport, string backupDirectory)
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

        public async Task<DragonflyR1SeMouseSettings> ReadAsync(
            HidEndpoint endpoint,
            TimeSpan timeout,
            CancellationToken cancellationToken)
        {
            ValidateEndpoint(endpoint);
            if (timeout <= TimeSpan.Zero) throw new ArgumentOutOfRangeException("timeout");
            Stopwatch elapsed = Stopwatch.StartNew();
            using (await DeviceTransactionGate.AcquireAsync(
                endpoint,
                timeout,
                cancellationToken).ConfigureAwait(false))
            {
                SettingsBlockObservation main = await ReadBlockObservationAsync(
                    endpoint,
                    DragonflyR1SeMouseSettingsCodec.MainAddress,
                    DragonflyR1SeMouseSettingsCodec.MainLength,
                    Remaining(timeout, elapsed),
                    cancellationToken).ConfigureAwait(false);
                SettingsBlockObservation performance = await ReadBlockObservationAsync(
                    endpoint,
                    DragonflyR1SeMouseSettingsCodec.PerformanceAddress,
                    DragonflyR1SeMouseSettingsCodec.PerformanceLength,
                    Remaining(timeout, elapsed),
                    cancellationToken).ConfigureAwait(false);

                DragonflyR1SeMouseSettings settings;
                if (!DragonflyR1SeMouseSettingsCodec.TryCreateSettings(
                    main.Data,
                    performance.Data,
                    out settings))
                {
                    throw new InvalidDataException(
                        "The mouse settings blocks contain invalid checksums or unsupported values.");
                }
                return new DragonflyR1SeMouseSettings(
                    main.Data, performance.Data, main.RawStatus, performance.RawStatus);
            }
        }

        public async Task<DragonflyR1SeDeviceIdentity> ReadIdentityAsync(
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
                return await ReadIdentityWithoutLockAsync(
                    endpoint,
                    Remaining(timeout, elapsed),
                    cancellationToken).ConfigureAwait(false);
            }
        }

        public async Task<DragonflyR1SeConnectionObservation> ReadConnectionAsync(
            HidEndpoint endpoint, TimeSpan timeout, CancellationToken cancellationToken)
        {
            ValidateEndpoint(endpoint);
            if (timeout <= TimeSpan.Zero) throw new ArgumentOutOfRangeException("timeout");
            cancellationToken.ThrowIfCancellationRequested();
            Stopwatch elapsed = Stopwatch.StartNew();
            using (await DeviceTransactionGate.AcquireAsync(
                endpoint, timeout, cancellationToken).ConfigureAwait(false))
            {
                byte[] response = await _transport.ExchangeAsync(
                    endpoint, DragonflyR1SeIdentityCodec.CreateOnlineReadRequest(),
                    Remaining(timeout, elapsed), cancellationToken).ConfigureAwait(false);
                DragonflyR1SeOnlineObservation online;
                if (!DragonflyR1SeIdentityCodec.TryParseOnlineReadResponse(response, out online))
                    throw new InvalidDataException("The ATK online observation failed validation.");
                cancellationToken.ThrowIfCancellationRequested();
                Remaining(timeout, elapsed);
                DragonflyR1SeDeviceIdentity identity = null;
                if (online.IsOnline == true)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    identity = await ReadIdentityWithoutLockAsync(
                        endpoint, Remaining(timeout, elapsed), cancellationToken).ConfigureAwait(false);
                }
                cancellationToken.ThrowIfCancellationRequested();
                Remaining(timeout, elapsed);
                return new DragonflyR1SeConnectionObservation(online, identity);
            }
        }

        public async Task<DragonflyR1SePerformanceObservation> ReadExtendedPerformanceAsync(
            HidEndpoint endpoint, TimeSpan timeout, CancellationToken cancellationToken)
        {
            ValidateEndpoint(endpoint);
            if (!DragonflyR1SeConnectionClassifier.IsMouseControlEndpoint(endpoint))
                throw new InvalidOperationException("Extended ATK reads require the F58F candidate.");
            if (timeout <= TimeSpan.Zero) throw new ArgumentOutOfRangeException("timeout");
            cancellationToken.ThrowIfCancellationRequested();
            Stopwatch elapsed = Stopwatch.StartNew();
            using (await DeviceTransactionGate.AcquireAsync(
                endpoint, timeout, cancellationToken).ConfigureAwait(false))
            {
                DragonflyR1SeDeviceIdentity identity = await ReadIdentityWithoutLockAsync(
                    endpoint, Remaining(timeout, elapsed), cancellationToken).ConfigureAwait(false);
                if (!DragonflyR1SeIdentityCodec.IsSupportedSettingsIdentity(identity))
                    throw new InvalidDataException("Extended ATK reads require an official R1 SE identity.");
                cancellationToken.ThrowIfCancellationRequested();
                SettingsBlockObservation before = await ReadBlockObservationAsync(
                    endpoint, DragonflyR1SeMouseSettingsCodec.PerformanceAddress,
                    DragonflyR1SeMouseSettingsCodec.PerformanceLength,
                    Remaining(timeout, elapsed), cancellationToken).ConfigureAwait(false);
                cancellationToken.ThrowIfCancellationRequested();
                byte[] response = await _transport.ExchangeAsync(
                    endpoint, DragonflyR1SeMouseSettingsCodec.CreateAfterPerformanceReadRequest(),
                    Remaining(timeout, elapsed), cancellationToken).ConfigureAwait(false);
                byte[] after;
                byte status;
                if (!DragonflyR1SeMouseSettingsCodec.TryParseAfterPerformanceReadResponse(
                    response, out after, out status))
                    throw new InvalidDataException("The ATK after-performance block failed validation.");
                cancellationToken.ThrowIfCancellationRequested();
                Remaining(timeout, elapsed);
                return new DragonflyR1SePerformanceObservation(
                    identity, before.Data, after, before.RawStatus, status);
            }
        }

        public Task<MouseSettingsApplyResult> ApplyAsync(
            HidEndpoint endpoint,
            DragonflyR1SeMouseSettings baseline,
            int reportRateHertz,
            int dpiStage,
            int debounceMilliseconds,
            TimeSpan timeout,
            CancellationToken cancellationToken)
        {
            ValidateEndpoint(endpoint);
            if (!DragonflyR1SeConnectionClassifier.HasVerifiedSettingsWritePath(endpoint))
            {
                throw new InvalidOperationException(
                    DragonflyR1SeConnectionClassifier.SettingsWriteBlockReason);
            }
            return ApplyCandidateAsync(
                endpoint, baseline, reportRateHertz, dpiStage, debounceMilliseconds,
                timeout, cancellationToken);
        }

        internal async Task<MouseSettingsApplyResult> ApplyCandidateAsync(
            HidEndpoint endpoint,
            DragonflyR1SeMouseSettings baseline,
            int reportRateHertz,
            int dpiStage,
            int debounceMilliseconds,
            TimeSpan timeout,
            CancellationToken cancellationToken)
        {
            ValidateEndpoint(endpoint);
            if (baseline == null)
            {
                throw new ArgumentNullException("baseline");
            }
            if (timeout <= TimeSpan.Zero)
            {
                throw new ArgumentOutOfRangeException("timeout");
            }

            byte[] desiredMain = DragonflyR1SeMouseSettingsCodec.CreateDesiredMainBlock(
                baseline,
                reportRateHertz,
                dpiStage);
            byte[] desiredPerformance = DragonflyR1SeMouseSettingsCodec.CreateDesiredPerformanceBlock(
                baseline,
                debounceMilliseconds);
            return await ApplyBlocksAsync(
                endpoint,
                baseline,
                desiredMain,
                desiredPerformance,
                timeout,
                cancellationToken).ConfigureAwait(false);
        }

        private async Task<MouseSettingsApplyResult> ApplyBlocksAsync(
            HidEndpoint endpoint,
            DragonflyR1SeMouseSettings baseline,
            byte[] desiredMain,
            byte[] desiredPerformance,
            TimeSpan timeout,
            CancellationToken cancellationToken)
        {
            byte[] originalMain = baseline.CopyMainBlock();
            byte[] originalPerformance = baseline.CopyPerformanceBlock();

            List<SettingsWrite> writes = CreatePendingWrites(
                originalMain,
                desiredMain,
                originalPerformance,
                desiredPerformance);
            if (writes.Count == 0)
            {
                return new MouseSettingsApplyResult(baseline, null, false);
            }

            Stopwatch elapsed = Stopwatch.StartNew();
            using (await DeviceTransactionGate.AcquireAsync(
                endpoint,
                timeout,
                cancellationToken).ConfigureAwait(false))
            {
                DragonflyR1SeDeviceIdentity identity =
                    await ReadIdentityWithoutLockAsync(
                        endpoint,
                        Remaining(timeout, elapsed),
                        cancellationToken).ConfigureAwait(false);
                if (!DragonflyR1SeIdentityCodec.IsSupportedSettingsIdentity(identity))
                {
                    throw new InvalidOperationException(
                        String.Format(
                            "Mouse settings writes require an official R1 SE or R1 SE+ identity; received CID {0:X2}, MID {1:X2}.",
                            identity.Cid,
                            identity.Mid));
                }

                byte[] currentMain = await ReadBlockAsync(
                    endpoint,
                    DragonflyR1SeMouseSettingsCodec.MainAddress,
                    DragonflyR1SeMouseSettingsCodec.MainLength,
                    Remaining(timeout, elapsed),
                    cancellationToken).ConfigureAwait(false);
                byte[] currentPerformance = await ReadBlockAsync(
                    endpoint,
                    DragonflyR1SeMouseSettingsCodec.PerformanceAddress,
                    DragonflyR1SeMouseSettingsCodec.PerformanceLength,
                    Remaining(timeout, elapsed),
                    cancellationToken).ConfigureAwait(false);
                if (!DragonflyR1SeMouseSettingsCodec.BlocksEqual(currentMain, originalMain) ||
                    !DragonflyR1SeMouseSettingsCodec.BlocksEqual(
                        currentPerformance,
                        originalPerformance))
                {
                    throw new InvalidOperationException(
                        "The device settings changed after they were read. Read them again before applying.");
                }

                cancellationToken.ThrowIfCancellationRequested();
                Remaining(timeout, elapsed);
                string backupPath = SaveBackup(
                    endpoint,
                    originalMain,
                    originalPerformance);
                List<SettingsWrite> attemptedWrites = new List<SettingsWrite>(writes.Count);
                Exception operationError = null;
                try
                {
                    foreach (SettingsWrite write in writes)
                    {
                        await WriteAndVerifyBlockAsync(
                            endpoint,
                            write.Address,
                            write.Data,
                            timeout,
                            elapsed,
                            cancellationToken,
                            delegate { attemptedWrites.Add(write); })
                            .ConfigureAwait(false);
                    }
                }
                catch (Exception error)
                {
                    operationError = error;
                }

                if (operationError != null)
                {
                    bool rollbackComplete = true;
                    Stopwatch rollbackElapsed = Stopwatch.StartNew();
                    for (int index = attemptedWrites.Count - 1; index >= 0; index--)
                    {
                        SettingsWrite write = attemptedWrites[index];
                        try
                        {
                            await WriteAndVerifyBlockAsync(
                                endpoint,
                                write.Address,
                                write.OriginalData,
                                RollbackTimeout,
                                rollbackElapsed,
                                CancellationToken.None,
                                null).ConfigureAwait(false);
                        }
                        catch
                        {
                            rollbackComplete = false;
                            break;
                        }
                    }

                    throw new MouseSettingsApplyException(
                        operationError,
                        rollbackComplete,
                        backupPath);
                }

                DragonflyR1SeMouseSettings verifiedSettings;
                if (!DragonflyR1SeMouseSettingsCodec.TryCreateSettings(
                    desiredMain,
                    desiredPerformance,
                    out verifiedSettings))
                {
                    throw new InvalidDataException(
                        "The requested mouse settings could not be validated after writing.");
                }

                return new MouseSettingsApplyResult(verifiedSettings, backupPath, true);
            }
        }

        private static List<SettingsWrite> CreatePendingWrites(
            byte[] originalMain,
            byte[] desiredMain,
            byte[] originalPerformance,
            byte[] desiredPerformance)
        {
            List<SettingsWrite> writes = new List<SettingsWrite>(3);
            AddWriteIfChanged(
                writes,
                DragonflyR1SeMouseSettingsCodec.MainAddress,
                originalMain,
                desiredMain);
            AddWriteIfChanged(
                writes,
                DragonflyR1SeMouseSettingsCodec.PerformanceAddress,
                originalPerformance,
                desiredPerformance);
            return writes;
        }

        private static void AddWriteIfChanged(
            IList<SettingsWrite> writes,
            int address,
            byte[] original,
            byte[] desired)
        {
            if (!DragonflyR1SeMouseSettingsCodec.BlocksEqual(original, desired))
            {
                writes.Add(new SettingsWrite(address, original, desired));
            }
        }

        private async Task<DragonflyR1SeDeviceIdentity> ReadIdentityWithoutLockAsync(
            HidEndpoint endpoint,
            TimeSpan timeout,
            CancellationToken cancellationToken)
        {
            if (timeout <= TimeSpan.Zero)
            {
                throw new TimeoutException("The mouse identity query timed out.");
            }

            byte[] response = await _transport.ExchangeAsync(
                endpoint,
                DragonflyR1SeIdentityCodec.CreateReadRequest(),
                timeout,
                cancellationToken).ConfigureAwait(false);
            DragonflyR1SeDeviceIdentity identity;
            if (!DragonflyR1SeIdentityCodec.TryParseReadResponse(response, out identity))
            {
                throw new InvalidDataException(
                    "The mouse identity response failed report ID, command, or checksum validation.");
            }
            return identity;
        }

        private async Task WriteAndVerifyBlockAsync(
            HidEndpoint endpoint,
            int address,
            byte[] data,
            TimeSpan timeout,
            Stopwatch elapsed,
            CancellationToken cancellationToken,
            Action writeStarting)
        {
            TimeSpan remaining = Remaining(timeout, elapsed);
            cancellationToken.ThrowIfCancellationRequested();
            if (writeStarting != null)
            {
                writeStarting();
            }
            byte[] response = await _transport.ExchangeAsync(
                endpoint,
                DragonflyR1SeMouseSettingsCodec.CreateWriteRequest(address, data),
                remaining,
                cancellationToken).ConfigureAwait(false);
            if (!DragonflyR1SeMouseSettingsCodec.IsSuccessfulWriteResponse(
                response,
                address,
                data.Length))
            {
                throw new InvalidDataException("The mouse rejected or corrupted a settings write response.");
            }

            byte[] readback = await ReadBlockAsync(
                endpoint,
                address,
                data.Length,
                Remaining(timeout, elapsed),
                cancellationToken).ConfigureAwait(false);
            if (!DragonflyR1SeMouseSettingsCodec.BlocksEqual(readback, data))
            {
                throw new IOException("Mouse settings readback did not match the requested block.");
            }
        }

        private async Task<byte[]> ReadBlockAsync(
            HidEndpoint endpoint, int address, int length, TimeSpan timeout, CancellationToken cancellationToken)
        {
            SettingsBlockObservation observation = await ReadBlockObservationAsync(
                endpoint, address, length, timeout, cancellationToken).ConfigureAwait(false);
            return observation.Data;
        }

        private async Task<SettingsBlockObservation> ReadBlockObservationAsync(
            HidEndpoint endpoint,
            int address,
            int length,
            TimeSpan timeout,
            CancellationToken cancellationToken)
        {
            if (timeout <= TimeSpan.Zero)
            {
                throw new TimeoutException("The mouse settings transaction timed out.");
            }

            byte[] response = await _transport.ExchangeAsync(
                endpoint,
                DragonflyR1SeMouseSettingsCodec.CreateReadRequest(address, length),
                timeout,
                cancellationToken).ConfigureAwait(false);
            byte[] data;
            byte rawStatus;
            if (!DragonflyR1SeMouseSettingsCodec.TryParseReadResponse(
                response,
                address,
                length,
                out data,
                out rawStatus))
            {
                throw new InvalidDataException(
                    String.Format("Mouse settings block at address {0} failed validation.", address));
            }
            return new SettingsBlockObservation(data, rawStatus);
        }

        private sealed class SettingsBlockObservation
        {
            internal SettingsBlockObservation(byte[] data, byte rawStatus)
            {
                Data = data;
                RawStatus = rawStatus;
            }

            internal readonly byte[] Data;
            internal readonly byte RawStatus;
        }

        private string SaveBackup(
            HidEndpoint endpoint,
            byte[] mainBlock,
            byte[] performanceBlock)
        {
            Directory.CreateDirectory(_backupDirectory);
            string fileName = String.Format(
                "atk-r1se-{0:yyyyMMdd-HHmmssfff}-{1}.pdbak",
                DateTime.Now,
                Guid.NewGuid().ToString("N").Substring(0, 8));
            string path = Path.Combine(_backupDirectory, fileName);
            StringBuilder contents = new StringBuilder();
            contents.AppendLine("PulseDrive mouse settings backup v1");
            contents.AppendLine(String.Format(
                "device={0:X4}:{1:X4}:{2:X4}:{3:X4}",
                endpoint.VendorId,
                endpoint.ProductId,
                endpoint.UsagePage,
                endpoint.Usage));
            contents.AppendLine(String.Format(
                "{0}:{1}",
                DragonflyR1SeMouseSettingsCodec.MainAddress,
                BitConverter.ToString(mainBlock).Replace("-", String.Empty)));
            contents.AppendLine(String.Format(
                "{0}:{1}",
                DragonflyR1SeMouseSettingsCodec.PerformanceAddress,
                BitConverter.ToString(performanceBlock).Replace("-", String.Empty)));
            File.WriteAllText(path, contents.ToString(), Encoding.ASCII);
            return path;
        }

        private sealed class SettingsWrite
        {
            public SettingsWrite(int address, byte[] originalData, byte[] data)
            {
                Address = address;
                OriginalData = (byte[])originalData.Clone();
                Data = (byte[])data.Clone();
            }

            public int Address { get; private set; }
            public byte[] OriginalData { get; private set; }
            public byte[] Data { get; private set; }
        }

        private static TimeSpan Remaining(TimeSpan timeout, Stopwatch elapsed)
        {
            TimeSpan remaining = timeout - elapsed.Elapsed;
            if (remaining <= TimeSpan.Zero)
            {
                throw new TimeoutException("The mouse settings transaction timed out.");
            }
            return remaining;
        }

        private static void ValidateEndpoint(HidEndpoint endpoint)
        {
            if (endpoint == null)
            {
                throw new ArgumentNullException("endpoint");
            }
            if (endpoint.VendorId != VendorId ||
                (endpoint.ProductId != WiredProductId && endpoint.ProductId != WirelessProductId) ||
                endpoint.UsagePage != 0xFF02 ||
                endpoint.Usage != Usage ||
                endpoint.InputReportLength != ReportLength ||
                endpoint.OutputReportLength != ReportLength ||
                endpoint.FeatureReportLength != 0)
            {
                throw new ArgumentException(
                    "The selected interface does not match an observed ATK R1 mouse settings endpoint.",
                    "endpoint");
            }
        }
    }
}
