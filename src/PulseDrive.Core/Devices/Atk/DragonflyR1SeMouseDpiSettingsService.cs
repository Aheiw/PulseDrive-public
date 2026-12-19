using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using PulseDrive.Core.Protocols.Atk;
using PulseDrive.Core.Transport;

namespace PulseDrive.Core.Devices.Atk
{
    public sealed class DragonflyR1SeMouseDpiConfiguration
    {
        private readonly byte[] _mainBlock;
        private readonly byte[][] _dpiBlocks;
        private readonly IList<int?> _dpiValues;
        private readonly IList<int?> _xDpiValues;
        private readonly IList<int?> _yDpiValues;

        internal DragonflyR1SeMouseDpiConfiguration(
            DragonflyR1SeDeviceIdentity identity,
            byte[] mainBlock,
            byte[][] dpiBlocks)
        {
            if (identity == null)
            {
                throw new ArgumentNullException("identity");
            }
            if (mainBlock == null || mainBlock.Length != DragonflyR1SeMouseSettingsCodec.MainLength)
            {
                throw new ArgumentException("A valid mouse main block is required.", "mainBlock");
            }
            if (dpiBlocks == null || dpiBlocks.Length != 4)
            {
                throw new ArgumentException("Four DPI blocks are required.", "dpiBlocks");
            }

            Identity = identity;
            _mainBlock = (byte[])mainBlock.Clone();
            _dpiBlocks = CloneBlocks(dpiBlocks);

            List<int?> values = new List<int?>(8);
            List<int?> xValues = new List<int?>(8);
            List<int?> yValues = new List<int?>(8);
            for (int stage = 0; stage < 8; stage++)
            {
                byte[] raw = CopyStageBytes(stage, _dpiBlocks);
                int dpi;
                values.Add(DragonflyR1SeMouseDpiCodec.TryDecodeStage(raw, out dpi)
                    ? (int?)dpi
                    : null);
                int xDpi, yDpi;
                bool known = DragonflyR1SeMouseDpiCodec.TryDecodeAxes(raw, out xDpi, out yDpi);
                xValues.Add(known ? (int?)xDpi : null);
                yValues.Add(known ? (int?)yDpi : null);
            }
            _dpiValues = new ReadOnlyCollection<int?>(values);
            _xDpiValues = new ReadOnlyCollection<int?>(xValues);
            _yDpiValues = new ReadOnlyCollection<int?>(yValues);
        }

        public DragonflyR1SeDeviceIdentity Identity { get; private set; }
        public int StageCount { get { return _mainBlock[2]; } }
        public int CurrentStage { get { return _mainBlock[4] + 1; } }
        public IList<int?> DpiValues { get { return _dpiValues; } }
        public IList<int?> XDpiValues { get { return _xDpiValues; } }
        public IList<int?> YDpiValues { get { return _yDpiValues; } }

        public byte[] CopyMainBlock()
        {
            return (byte[])_mainBlock.Clone();
        }

        public byte[][] CopyDpiBlocks()
        {
            return CloneBlocks(_dpiBlocks);
        }

        private static byte[] CopyStageBytes(int stage, byte[][] blocks)
        {
            byte[] raw = new byte[4];
            Buffer.BlockCopy(
                blocks[stage / 2],
                (stage % 2) * 4,
                raw,
                0,
                raw.Length);
            return raw;
        }

        private static byte[][] CloneBlocks(byte[][] blocks)
        {
            byte[][] clone = new byte[blocks.Length][];
            for (int index = 0; index < blocks.Length; index++)
            {
                clone[index] = (byte[])blocks[index].Clone();
            }
            return clone;
        }
    }

    public sealed class DragonflyR1SeMouseDpiApplyResult
    {
        internal DragonflyR1SeMouseDpiApplyResult(
            DragonflyR1SeMouseDpiConfiguration configuration,
            string backupPath,
            bool changed)
        {
            Configuration = configuration;
            BackupPath = backupPath;
            Changed = changed;
        }

        public DragonflyR1SeMouseDpiConfiguration Configuration { get; private set; }
        public string BackupPath { get; private set; }
        public bool Changed { get; private set; }
    }

    public sealed class DragonflyR1SeMouseDpiApplyException : IOException
    {
        internal DragonflyR1SeMouseDpiApplyException(
            Exception operationError,
            bool rollbackComplete,
            string backupPath)
            : base(
                rollbackComplete
                    ? "DPI settings were not fully applied; attempted changes were rolled back."
                    : "DPI settings may be partially applied; the backup is retained.",
                operationError)
        {
            RollbackComplete = rollbackComplete;
            BackupPath = backupPath;
        }

        public bool RollbackComplete { get; private set; }
        public string BackupPath { get; private set; }
    }

    public sealed class DragonflyR1SeMouseDpiSettingsService
    {
        private const ushort VendorId = 0x3554;
        private const ushort WiredProductId = 0xF58F;
        private const ushort Usage = 0x0002;
        private const int ReportLength = 17;
        private static readonly int[] DpiAddresses = { 12, 20, 28, 36 };
        private static readonly TimeSpan RollbackTimeout = TimeSpan.FromSeconds(2);

        private readonly IHidTransport _transport;
        private readonly string _backupDirectory;

        public DragonflyR1SeMouseDpiSettingsService(
            IHidTransport transport,
            string backupDirectory)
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

        public async Task<DragonflyR1SeMouseDpiConfiguration> ReadAsync(
            HidEndpoint endpoint,
            TimeSpan timeout,
            CancellationToken cancellationToken)
        {
            ValidateEndpoint(endpoint);
            ValidateTimeout(timeout);

            Stopwatch elapsed = Stopwatch.StartNew();
            using (await DeviceTransactionGate.AcquireAsync(
                endpoint,
                timeout,
                cancellationToken).ConfigureAwait(false))
            {
                DragonflyR1SeDeviceIdentity identity = await ReadIdentityAsync(
                    endpoint,
                    Remaining(timeout, elapsed),
                    cancellationToken).ConfigureAwait(false);
                EnsureSupportedIdentity(identity);

                byte[] mainBlock = await ReadBlockAsync(
                    endpoint,
                    DragonflyR1SeMouseSettingsCodec.MainAddress,
                    false,
                    Remaining(timeout, elapsed),
                    cancellationToken).ConfigureAwait(false);
                ValidateMainBlock(mainBlock);

                byte[][] dpiBlocks = await ReadDpiBlocksAsync(
                    endpoint,
                    timeout,
                    elapsed,
                    cancellationToken).ConfigureAwait(false);
                for (int stage = 0; stage < mainBlock[2]; stage++)
                {
                    if (!DragonflyR1SeMouseDpiCodec.HasValidStageChecksum(CopyStageBytes(stage, dpiBlocks)))
                        throw new InvalidDataException("An enabled ATK DPI stage has an invalid checksum.");
                }
                cancellationToken.ThrowIfCancellationRequested();
                Remaining(timeout, elapsed);
                return new DragonflyR1SeMouseDpiConfiguration(identity, mainBlock, dpiBlocks);
            }
        }

        public Task<DragonflyR1SeMouseDpiApplyResult> ApplyAsync(
            HidEndpoint endpoint,
            DragonflyR1SeMouseDpiConfiguration baseline,
            int stageCount,
            IList<int> dpiValues,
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
                endpoint, baseline, stageCount, dpiValues, timeout, cancellationToken);
        }

        internal async Task<DragonflyR1SeMouseDpiApplyResult> ApplyCandidateAsync(
            HidEndpoint endpoint,
            DragonflyR1SeMouseDpiConfiguration baseline,
            int stageCount,
            IList<int> dpiValues,
            TimeSpan timeout,
            CancellationToken cancellationToken)
        {
            ValidateEndpoint(endpoint);
            ValidateTimeout(timeout);
            if (baseline == null)
            {
                throw new ArgumentNullException("baseline");
            }
            if (stageCount < 1 || stageCount > 8)
            {
                throw new ArgumentOutOfRangeException("stageCount");
            }
            if (dpiValues == null || dpiValues.Count != stageCount)
            {
                throw new ArgumentException(
                    "A DPI value is required for every enabled stage.",
                    "dpiValues");
            }

            byte[][] originalDpiBlocks = baseline.CopyDpiBlocks();
            byte[][] desiredDpiBlocks = baseline.CopyDpiBlocks();
            for (int stage = 0; stage < stageCount; stage++)
            {
                byte[] encoded;
                if (!DragonflyR1SeMouseDpiCodec.TryEncodeStage(dpiValues[stage], out encoded))
                {
                    throw new ArgumentOutOfRangeException(
                        "dpiValues",
                        String.Format(
                            "DPI stage {0} has a value unsupported by the official R1 SE lookup table.",
                            stage + 1));
                }

                byte[] current = CopyStageBytes(stage, originalDpiBlocks);
                int currentDpi;
                if (DragonflyR1SeMouseDpiCodec.TryDecodeStage(current, out currentDpi) &&
                    currentDpi == dpiValues[stage])
                {
                    continue;
                }

                Buffer.BlockCopy(
                    encoded,
                    0,
                    desiredDpiBlocks[stage / 2],
                    (stage % 2) * 4,
                    encoded.Length);
            }

            ValidateEnabledStages(stageCount, desiredDpiBlocks);

            byte[] originalMainBlock = baseline.CopyMainBlock();
            byte[] desiredMainBlock =
                DragonflyR1SeMouseSettingsCodec.CreateDesiredDpiStageCountBlock(
                    originalMainBlock,
                    stageCount);
            List<PendingWrite> writes = CreatePendingWrites(
                originalMainBlock,
                desiredMainBlock,
                originalDpiBlocks,
                desiredDpiBlocks);
            if (writes.Count == 0)
            {
                return new DragonflyR1SeMouseDpiApplyResult(baseline, null, false);
            }

            Stopwatch elapsed = Stopwatch.StartNew();
            using (await DeviceTransactionGate.AcquireAsync(
                endpoint,
                timeout,
                cancellationToken).ConfigureAwait(false))
            {
                DragonflyR1SeDeviceIdentity identity = await ReadIdentityAsync(
                    endpoint,
                    Remaining(timeout, elapsed),
                    cancellationToken).ConfigureAwait(false);
                EnsureSameIdentity(baseline.Identity, identity);

                byte[] currentMainBlock = await ReadBlockAsync(
                    endpoint,
                    DragonflyR1SeMouseSettingsCodec.MainAddress,
                    false,
                    Remaining(timeout, elapsed),
                    cancellationToken).ConfigureAwait(false);
                byte[][] currentDpiBlocks = await ReadDpiBlocksAsync(
                    endpoint,
                    timeout,
                    elapsed,
                    cancellationToken).ConfigureAwait(false);
                if (!DragonflyR1SeMouseSettingsCodec.BlocksEqual(
                        currentMainBlock,
                        originalMainBlock) ||
                    !BlocksEqual(currentDpiBlocks, originalDpiBlocks))
                {
                    throw new InvalidOperationException(
                        "The device DPI configuration changed after it was read. Read it again before applying.");
                }

                cancellationToken.ThrowIfCancellationRequested();
                Remaining(timeout, elapsed);
                string backupPath = SaveBackup(
                    endpoint,
                    identity,
                    originalMainBlock,
                    originalDpiBlocks);
                List<PendingWrite> attemptedWrites = new List<PendingWrite>(writes.Count);
                Exception operationError = null;
                try
                {
                    foreach (PendingWrite write in writes)
                    {
                        await WriteAndVerifyBlockAsync(
                            endpoint,
                            write,
                            timeout,
                            elapsed,
                            cancellationToken,
                            delegate { attemptedWrites.Add(write); }).ConfigureAwait(false);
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
                        PendingWrite write = attemptedWrites[index];
                        PendingWrite rollback = new PendingWrite(
                            write.Address,
                            write.IsDpi,
                            write.OriginalData);
                        try
                        {
                            await WriteAndVerifyBlockAsync(
                                endpoint,
                                rollback,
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

                    if (rollbackComplete &&
                        operationError is OperationCanceledException)
                    {
                        throw operationError;
                    }

                    throw new DragonflyR1SeMouseDpiApplyException(
                        operationError,
                        rollbackComplete,
                        backupPath);
                }

                DragonflyR1SeMouseDpiConfiguration configuration =
                    new DragonflyR1SeMouseDpiConfiguration(
                        identity,
                        desiredMainBlock,
                        desiredDpiBlocks);
                return new DragonflyR1SeMouseDpiApplyResult(
                    configuration,
                    backupPath,
                    true);
            }
        }

        private async Task<DragonflyR1SeDeviceIdentity> ReadIdentityAsync(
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

        private async Task<byte[][]> ReadDpiBlocksAsync(
            HidEndpoint endpoint,
            TimeSpan timeout,
            Stopwatch elapsed,
            CancellationToken cancellationToken)
        {
            byte[][] blocks = new byte[DpiAddresses.Length][];
            for (int index = 0; index < DpiAddresses.Length; index++)
            {
                blocks[index] = await ReadBlockAsync(
                    endpoint,
                    DpiAddresses[index],
                    true,
                    Remaining(timeout, elapsed),
                    cancellationToken).ConfigureAwait(false);
            }
            return blocks;
        }

        private async Task<byte[]> ReadBlockAsync(
            HidEndpoint endpoint,
            int address,
            bool isDpi,
            TimeSpan timeout,
            CancellationToken cancellationToken)
        {
            if (timeout <= TimeSpan.Zero)
            {
                throw new TimeoutException("The mouse DPI transaction timed out.");
            }

            byte[] response = await _transport.ExchangeAsync(
                endpoint,
                DragonflyR1SeMouseSettingsCodec.CreateReadRequest(
                    address,
                    isDpi ? 8 : DragonflyR1SeMouseSettingsCodec.MainLength),
                timeout,
                cancellationToken).ConfigureAwait(false);
            byte[] data;
            bool valid = isDpi
                ? DragonflyR1SeMouseSettingsCodec.TryParseDpiReadResponse(
                    response,
                    address,
                    out data)
                : DragonflyR1SeMouseSettingsCodec.TryParseReadResponse(
                    response,
                    address,
                    DragonflyR1SeMouseSettingsCodec.MainLength,
                    out data);
            if (!valid)
            {
                throw new InvalidDataException(
                    String.Format("Mouse DPI block at address {0} failed validation.", address));
            }
            return data;
        }

        private async Task WriteAndVerifyBlockAsync(
            HidEndpoint endpoint,
            PendingWrite write,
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
                DragonflyR1SeMouseSettingsCodec.CreateWriteRequest(write.Address, write.Data),
                remaining,
                cancellationToken).ConfigureAwait(false);
            if (!DragonflyR1SeMouseSettingsCodec.IsSuccessfulWriteResponse(
                response,
                write.Address,
                write.Data.Length))
            {
                throw new InvalidDataException("The mouse rejected or corrupted a DPI write response.");
            }

            byte[] readback = await ReadBlockAsync(
                endpoint,
                write.Address,
                write.IsDpi,
                Remaining(timeout, elapsed),
                cancellationToken).ConfigureAwait(false);
            if (!DragonflyR1SeMouseSettingsCodec.BlocksEqual(readback, write.Data))
            {
                throw new IOException("Mouse DPI readback did not match the requested block.");
            }
        }

        private string SaveBackup(
            HidEndpoint endpoint,
            DragonflyR1SeDeviceIdentity identity,
            byte[] mainBlock,
            byte[][] dpiBlocks)
        {
            Directory.CreateDirectory(_backupDirectory);
            string path = Path.Combine(
                _backupDirectory,
                String.Format(
                    "atk-r1se-dpi-{0:yyyyMMdd-HHmmssfff}-{1}.pdbak",
                    DateTime.Now,
                    Guid.NewGuid().ToString("N").Substring(0, 8)));
            StringBuilder contents = new StringBuilder();
            contents.AppendLine("PulseDrive ATK DPI backup v1");
            contents.AppendLine(String.Format(
                "device={0:X4}:{1:X4}:{2:X4}:{3:X4}",
                endpoint.VendorId,
                endpoint.ProductId,
                endpoint.UsagePage,
                endpoint.Usage));
            contents.AppendLine(String.Format(
                "identity={0:X2}:{1:X2}",
                identity.Cid,
                identity.Mid));
            AppendBlock(contents, DragonflyR1SeMouseSettingsCodec.MainAddress, mainBlock);
            for (int index = 0; index < dpiBlocks.Length; index++)
            {
                AppendBlock(contents, DpiAddresses[index], dpiBlocks[index]);
            }
            File.WriteAllText(path, contents.ToString(), Encoding.ASCII);
            return path;
        }

        private static void AppendBlock(StringBuilder contents, int address, byte[] data)
        {
            contents.AppendLine(String.Format(
                "{0}:{1}",
                address,
                BitConverter.ToString(data).Replace("-", String.Empty)));
        }

        private static List<PendingWrite> CreatePendingWrites(
            byte[] originalMain,
            byte[] desiredMain,
            byte[][] originalDpiBlocks,
            byte[][] desiredDpiBlocks)
        {
            List<PendingWrite> writes = new List<PendingWrite>();
            for (int index = 0; index < DpiAddresses.Length; index++)
            {
                if (!DragonflyR1SeMouseSettingsCodec.BlocksEqual(
                        originalDpiBlocks[index],
                        desiredDpiBlocks[index]))
                {
                    writes.Add(new PendingWrite(
                        DpiAddresses[index],
                        true,
                        originalDpiBlocks[index],
                        desiredDpiBlocks[index]));
                }
            }
            if (!DragonflyR1SeMouseSettingsCodec.BlocksEqual(originalMain, desiredMain))
            {
                writes.Add(new PendingWrite(
                    DragonflyR1SeMouseSettingsCodec.MainAddress,
                    false,
                    originalMain,
                    desiredMain));
            }
            return writes;
        }

        private static byte[] CopyStageBytes(int stage, byte[][] blocks)
        {
            byte[] raw = new byte[4];
            Buffer.BlockCopy(
                blocks[stage / 2],
                (stage % 2) * 4,
                raw,
                0,
                raw.Length);
            return raw;
        }

        private static bool BlocksEqual(byte[][] left, byte[][] right)
        {
            if (left == null || right == null || left.Length != right.Length)
            {
                return false;
            }
            for (int index = 0; index < left.Length; index++)
            {
                if (!DragonflyR1SeMouseSettingsCodec.BlocksEqual(left[index], right[index]))
                {
                    return false;
                }
            }
            return true;
        }

        private static void ValidateEnabledStages(int stageCount, byte[][] dpiBlocks)
        {
            for (int stage = 0; stage < stageCount; stage++)
            {
                int dpi;
                if (!DragonflyR1SeMouseDpiCodec.TryDecodeStage(
                    CopyStageBytes(stage, dpiBlocks),
                    out dpi))
                {
                    throw new InvalidDataException(
                        String.Format(
                            "Enabled DPI stage {0} is not a valid official EEPROM value.",
                            stage + 1));
                }
            }
        }

        private static void ValidateMainBlock(byte[] mainBlock)
        {
            if (mainBlock[2] < 1 ||
                mainBlock[2] > 8 ||
                mainBlock[4] >= mainBlock[2])
            {
                throw new InvalidDataException(
                    "The mouse DPI stage count or current stage is outside the supported range.");
            }
        }

        private static void EnsureSupportedIdentity(DragonflyR1SeDeviceIdentity identity)
        {
            if (!DragonflyR1SeIdentityCodec.IsSupportedSettingsIdentity(identity))
            {
                throw new InvalidOperationException(
                    String.Format(
                        "DPI settings require an official R1 SE or R1 SE+ identity; received CID {0:X2}, MID {1:X2}.",
                        identity.Cid,
                        identity.Mid));
            }
        }

        private static void EnsureSameIdentity(
            DragonflyR1SeDeviceIdentity expected,
            DragonflyR1SeDeviceIdentity actual)
        {
            EnsureSupportedIdentity(actual);
            if (expected.Cid != actual.Cid || expected.Mid != actual.Mid)
            {
                throw new InvalidOperationException(
                    "The mouse identity changed after the DPI configuration was read.");
            }
        }

        private static void ValidateTimeout(TimeSpan timeout)
        {
            if (timeout <= TimeSpan.Zero)
            {
                throw new ArgumentOutOfRangeException("timeout");
            }
        }

        private static TimeSpan Remaining(TimeSpan timeout, Stopwatch elapsed)
        {
            TimeSpan remaining = timeout - elapsed.Elapsed;
            if (remaining <= TimeSpan.Zero)
            {
                throw new TimeoutException("The mouse DPI transaction timed out.");
            }
            return remaining;
        }

        private static void ValidateEndpoint(HidEndpoint endpoint)
        {
            if (endpoint == null)
            {
                throw new ArgumentNullException("endpoint");
            }
            // The F58E receiver mapping has no verified DPI EEPROM evidence.
            // Keep this boundary in the service, not only in the WPF caller.
            if (endpoint.VendorId != VendorId ||
                endpoint.ProductId != WiredProductId ||
                endpoint.UsagePage != 0xFF02 ||
                endpoint.Usage != Usage ||
                endpoint.InputReportLength != ReportLength ||
                endpoint.OutputReportLength != ReportLength ||
                endpoint.FeatureReportLength != 0)
            {
                throw new ArgumentException(
                    "The selected interface does not match the validated ATK R1 SE wired DPI settings endpoint.",
                    "endpoint");
            }
        }

        private sealed class PendingWrite
        {
            public PendingWrite(int address, bool isDpi, byte[] originalData)
            {
                Address = address;
                IsDpi = isDpi;
                OriginalData = (byte[])originalData.Clone();
                Data = (byte[])originalData.Clone();
            }

            public PendingWrite(
                int address,
                bool isDpi,
                byte[] originalData,
                byte[] data)
            {
                Address = address;
                IsDpi = isDpi;
                OriginalData = (byte[])originalData.Clone();
                Data = (byte[])data.Clone();
            }

            public int Address { get; private set; }
            public bool IsDpi { get; private set; }
            public byte[] OriginalData { get; private set; }
            public byte[] Data { get; private set; }
        }
    }
}
