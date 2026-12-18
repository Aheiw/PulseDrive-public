using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using PulseDrive.Core.Protocols.Aula;
using PulseDrive.Core.Profiles;
using PulseDrive.Core.Transport;

namespace PulseDrive.Core.Devices.Aula
{
    public sealed class F87ProWiredKeyAssignmentResult
    {
        internal F87ProWiredKeyAssignmentResult(
            int appliedKeyCount,
            string candidateReportPath,
            bool usedLocalMirror,
            bool readbackVerified)
        {
            AppliedKeyCount = appliedKeyCount;
            CandidateReportPath = candidateReportPath;
            UsedLocalMirror = usedLocalMirror;
            ReadbackVerified = readbackVerified;
        }

        public int AppliedKeyCount { get; private set; }
        public string CandidateReportPath { get; private set; }
        public bool UsedLocalMirror { get; private set; }
        public bool ReadbackVerified { get; private set; }
    }

    public sealed class F87ProWiredKeyAssignmentException : IOException
    {
        internal F87ProWiredKeyAssignmentException(
            string candidateReportPath,
            Exception innerException,
            bool rollbackAttempted,
            bool rollbackComplete,
            bool writeMayHaveChangedDevice)
            : base(CreateMessage(
                rollbackAttempted,
                rollbackComplete,
                writeMayHaveChangedDevice),
                innerException)
        {
            CandidateReportPath = candidateReportPath;
            RollbackAttempted = rollbackAttempted;
            RollbackComplete = rollbackComplete;
            DeviceStateUnknown = writeMayHaveChangedDevice &&
                !(rollbackAttempted && rollbackComplete);
        }

        public string CandidateReportPath { get; private set; }
        public bool RollbackAttempted { get; private set; }
        public bool RollbackComplete { get; private set; }
        public bool DeviceStateUnknown { get; private set; }

        private static string CreateMessage(
            bool rollbackAttempted,
            bool rollbackComplete,
            bool writeMayHaveChangedDevice)
        {
            if (rollbackAttempted && rollbackComplete)
            {
                return "The F87 keybind operation failed; the original matrix was restored and verified.";
            }
            if (writeMayHaveChangedDevice)
            {
                return "The F87 keybind operation failed; rollback could not be verified and device state is unknown.";
            }
            return "The F87 keybind operation failed before a device write was attempted.";
        }
    }

    public sealed class F87ProWiredKeyAssignmentService
    {
        private static readonly TimeSpan RollbackTimeout =
            TimeSpan.FromSeconds(3);

        private readonly IHidFeatureReportTransport _transport;
        private readonly string _candidateDirectory;

        public F87ProWiredKeyAssignmentService(
            IHidFeatureReportTransport transport,
            string candidateDirectory)
        {
            if (transport == null)
            {
                throw new ArgumentNullException("transport");
            }
            if (String.IsNullOrWhiteSpace(candidateDirectory))
            {
                throw new ArgumentException(
                    "A local candidate report directory is required.",
                    "candidateDirectory");
            }

            _transport = transport;
            _candidateDirectory = candidateDirectory;
        }

        public async Task<F87ProWiredKeyAssignmentResult> ApplyDraftAsync(
            HidEndpoint endpoint,
            F87KeyAssignmentDraft draft,
            TimeSpan timeout,
            CancellationToken cancellationToken)
        {
            F87ProWiredReadService.ValidateEndpoint(endpoint);
            if (timeout <= TimeSpan.Zero)
            {
                throw new ArgumentOutOfRangeException("timeout");
            }
            int appliedKeyCount;
            byte[] baseReport = LoadLocalMirror(endpoint);
            bool usedLocalMirror = baseReport != null;
            if (baseReport == null)
            {
                baseReport =
                    F87ProWiredKeyAssignmentCodec.CreateFactoryBaseReport();
            }
            byte[] report = F87ProWiredKeyAssignmentCodec.CreateDraftReport(
                draft,
                baseReport,
                out appliedKeyCount);
            string candidatePath = SaveCandidateReport(report);
            try
            {
                using (await DeviceTransactionGate.AcquireAsync(
                    endpoint,
                    timeout,
                    cancellationToken).ConfigureAwait(false))
                {
                    await _transport.SetFeatureReportAsync(
                        endpoint,
                        report,
                        timeout,
                        cancellationToken).ConfigureAwait(false);
                }

                TrySaveLocalMirror(endpoint, report);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception error)
            {
                throw new F87ProWiredKeyAssignmentException(
                    candidatePath,
                    error,
                    false,
                    false,
                    true);
            }

            return new F87ProWiredKeyAssignmentResult(
                appliedKeyCount,
                candidatePath,
                usedLocalMirror,
                false);
        }

        public Task<F87ProWiredKeyAssignmentResult> ApplyDraftWithReadbackAsync(
            HidEndpoint endpoint,
            F87KeyAssignmentDraft draft,
            TimeSpan timeout,
            CancellationToken cancellationToken)
        {
            return ApplyLayerDraftWithReadbackAsync(
                endpoint,
                draft,
                F87KeyAssignmentLayer.Key,
                timeout,
                cancellationToken);
        }

        public static int ValidateDraft(
            F87KeyAssignmentDraft draft,
            F87KeyAssignmentLayer layer)
        {
            if (draft == null)
            {
                throw new ArgumentNullException("draft");
            }
            if (layer != F87KeyAssignmentLayer.Key &&
                layer != F87KeyAssignmentLayer.Fn1)
            {
                throw new ArgumentOutOfRangeException("layer");
            }

            byte[] baseline = new byte[
                F87ProWiredFeatureCodec.MatrixLength];
            baseline[0x1FE] = 0x5A;
            baseline[0x1FF] = 0xA5;
            int appliedKeyCount;
            F87ProWiredKeyAssignmentCodec.CreateDraftMatrix(
                draft,
                layer,
                baseline,
                out appliedKeyCount);
            return appliedKeyCount;
        }

        public async Task<F87ProWiredKeyAssignmentResult> ApplyLayerDraftWithReadbackAsync(
            HidEndpoint endpoint,
            F87KeyAssignmentDraft draft,
            F87KeyAssignmentLayer layer,
            TimeSpan timeout,
            CancellationToken cancellationToken)
        {
            F87ProWiredReadService.ValidateEndpoint(endpoint);
            if (draft == null)
            {
                throw new ArgumentNullException("draft");
            }
            if (timeout <= TimeSpan.Zero)
            {
                throw new ArgumentOutOfRangeException("timeout");
            }
            if (layer != F87KeyAssignmentLayer.Key &&
                layer != F87KeyAssignmentLayer.Fn1)
            {
                throw new ArgumentOutOfRangeException("layer");
            }
            if (layer == F87KeyAssignmentLayer.Fn1)
            {
                throw new NotSupportedException(
                    "FN1 device writes are disabled until the layer command is verified.");
            }

            // Reject unsupported values before opening the device. The live
            // KEY matrix remains the source for every unedited slot.
            ValidateDraft(draft, layer);

            string candidatePath = null;
            Stopwatch elapsed = Stopwatch.StartNew();
            byte[] currentMatrix = null;
            byte[] nextMatrix = null;
            int appliedKeyCount = 0;
            try
            {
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

                    currentMatrix = await reader.ReadPayloadAsync(
                        endpoint,
                        F87ProWiredFeatureCommand.GetMatrix,
                        (byte)layer,
                        F87ProWiredFeatureCodec.MatrixLength,
                        0,
                        timeout,
                        elapsed,
                        cancellationToken).ConfigureAwait(false);
                    if (!F87ProWiredFeatureCodec.HasMatrixSignature(
                        currentMatrix))
                    {
                        throw new InvalidDataException(
                            "The F87 Pro wired key matrix signature is invalid.");
                    }

                    nextMatrix =
                        F87ProWiredKeyAssignmentCodec.CreateDraftMatrix(
                            draft,
                            layer,
                            currentMatrix,
                            out appliedKeyCount);
                    IList<byte[]> frames =
                        F87ProWiredFeatureCodec.CreateWriteFrames(
                            F87ProWiredFeatureCommand.SetMatrix,
                            (byte)layer,
                            currentMatrix,
                            nextMatrix);
                    byte[] candidateData = layer == F87KeyAssignmentLayer.Key
                        ? CreateReportWithMatrix(nextMatrix)
                        : (byte[])nextMatrix.Clone();
                    candidatePath = SaveLayerCandidate(
                        candidateData,
                        layer);
                    bool writeAttempted = false;
                    Exception writeError = null;
                    try
                    {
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
                        if (writeError == null)
                        {
                            byte[] observed = await reader.ReadPayloadAsync(
                                endpoint,
                                F87ProWiredFeatureCommand.GetMatrix,
                                (byte)layer,
                                F87ProWiredFeatureCodec.MatrixLength,
                                0,
                                timeout,
                                elapsed,
                                cancellationToken).ConfigureAwait(false);
                            if (!BytesEqual(observed, nextMatrix))
                            {
                                throw new InvalidDataException(
                                    "The F87 Pro wired key matrix did not match after write.");
                            }
                        }
                    }
                    catch (Exception error)
                    {
                        writeError = error;
                    }

                    if (writeError != null)
                    {
                        if (!writeAttempted)
                        {
                            throw writeError;
                        }
                        bool rollbackComplete = await TryRollbackAsync(
                            endpoint,
                            layer,
                            currentMatrix,
                            reader).ConfigureAwait(false);
                        if (writeError is OperationCanceledException)
                        {
                            if (!rollbackComplete)
                            {
                                throw new F87ProWiredKeyAssignmentException(
                                    candidatePath,
                                    writeError,
                                    true,
                                    false,
                                    true);
                            }
                            throw new OperationCanceledException(
                                writeError.Message,
                                writeError,
                                cancellationToken);
                        }
                        throw new F87ProWiredKeyAssignmentException(
                            candidatePath,
                            writeError,
                            true,
                            rollbackComplete,
                            true);
                    }
                }
            }
            catch (F87ProWiredKeyAssignmentException)
            {
                throw;
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception error)
            {
                throw new F87ProWiredKeyAssignmentException(
                    candidatePath,
                    error,
                    false,
                    false,
                    false);
            }

            if (layer == F87KeyAssignmentLayer.Key)
            {
                TrySaveLocalMirror(endpoint, CreateReportWithMatrix(
                    nextMatrix));
            }
            return new F87ProWiredKeyAssignmentResult(
                appliedKeyCount,
                candidatePath,
                false,
                true);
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
                    "The F87 Pro wired key write deadline expired.");
            }
            await _transport.SetFeatureReportAsync(
                endpoint,
                report,
                remaining,
                cancellationToken).ConfigureAwait(false);
        }

        private async Task<bool> TryRollbackAsync(
            HidEndpoint endpoint,
            F87KeyAssignmentLayer layer,
            byte[] originalMatrix,
            F87ProWiredReadService reader)
        {
            try
            {
                Stopwatch elapsed = Stopwatch.StartNew();
                IList<byte[]> rollbackFrames =
                    F87ProWiredFeatureCodec.CreateWriteFrames(
                        F87ProWiredFeatureCommand.SetMatrix,
                        (byte)layer,
                        originalMatrix,
                        originalMatrix);
                foreach (byte[] frame in rollbackFrames)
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
                    F87ProWiredFeatureCommand.GetMatrix,
                    (byte)layer,
                    F87ProWiredFeatureCodec.MatrixLength,
                    0,
                    RollbackTimeout,
                    elapsed,
                    CancellationToken.None).ConfigureAwait(false);
                return BytesEqual(restored, originalMatrix);
            }
            catch (Exception)
            {
                return false;
            }
        }

        private static byte[] CreateReportWithMatrix(byte[] matrix)
        {
            byte[] report =
                F87ProWiredKeyAssignmentCodec.CreateFactoryBaseReport();
            Buffer.BlockCopy(matrix, 0, report, 8, matrix.Length);
            return report;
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
            if (left == null || right == null || left.Length != right.Length)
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

        private string SaveCandidateReport(byte[] report)
        {
            Directory.CreateDirectory(_candidateDirectory);
            string path = Path.Combine(
                _candidateDirectory,
                String.Format(
                    CultureInfo.InvariantCulture,
                    "aula-f87pro-wired-key-candidate-{0:yyyyMMdd-HHmmssfff}-{1}.bin",
                    DateTime.Now,
                    Guid.NewGuid().ToString("N").Substring(0, 8)));
            File.WriteAllBytes(path, report);
            return path;
        }

        private string SaveLayerCandidate(
            byte[] data,
            F87KeyAssignmentLayer layer)
        {
            Directory.CreateDirectory(_candidateDirectory);
            string layerName = layer == F87KeyAssignmentLayer.Key
                ? "key"
                : "fn1";
            string path = Path.Combine(
                _candidateDirectory,
                String.Format(
                    CultureInfo.InvariantCulture,
                    "aula-f87pro-wired-{0}-candidate-{1:yyyyMMdd-HHmmssfff}-{2}.bin",
                    layerName,
                    DateTime.Now,
                    Guid.NewGuid().ToString("N").Substring(0, 8)));
            File.WriteAllBytes(path, data);
            return path;
        }

        private byte[] LoadLocalMirror(HidEndpoint endpoint)
        {
            string path = GetLocalMirrorPath(endpoint);
            if (!File.Exists(path))
            {
                return null;
            }

            try
            {
                byte[] report = File.ReadAllBytes(path);
                return F87ProWiredKeyAssignmentCodec.IsValidReport(
                    report,
                    F87KeyAssignmentLayer.Key)
                    ? report
                    : null;
            }
            catch (IOException)
            {
                return null;
            }
            catch (UnauthorizedAccessException)
            {
                return null;
            }
        }

        private void TrySaveLocalMirror(
            HidEndpoint endpoint,
            byte[] report)
        {
            string destination = GetLocalMirrorPath(endpoint);
            string temporary = destination + "." +
                Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                Directory.CreateDirectory(_candidateDirectory);
                using (FileStream stream = new FileStream(
                    temporary,
                    FileMode.CreateNew,
                    FileAccess.Write,
                    FileShare.None))
                {
                    stream.Write(report, 0, report.Length);
                    stream.Flush(true);
                }

                if (File.Exists(destination))
                {
                    File.Replace(temporary, destination, null);
                }
                else
                {
                    File.Move(temporary, destination);
                }
            }
            catch (IOException)
            {
                // The candidate report is already preserved; a mirror is
                // only a convenience for the next local edit.
            }
            catch (UnauthorizedAccessException)
            {
                // A failed local mirror must not turn a successful HID call
                // into an ambiguous device result.
            }
            finally
            {
                if (File.Exists(temporary))
                {
                    try
                    {
                        File.Delete(temporary);
                    }
                    catch (IOException)
                    {
                    }
                    catch (UnauthorizedAccessException)
                    {
                    }
                }
            }
        }

        private string GetLocalMirrorPath(HidEndpoint endpoint)
        {
            return Path.Combine(
                _candidateDirectory,
                "aula-f87pro-wired-key-mirror-" +
                endpoint.DescriptorIdentity.Replace(':', '-') +
                ".bin");
        }
    }
}
