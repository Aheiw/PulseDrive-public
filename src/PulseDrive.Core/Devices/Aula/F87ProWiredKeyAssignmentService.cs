using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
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
            string originalMatrixPath,
            bool usedLocalMirror,
            bool readbackVerified,
            string preservedLayerMatrixPath = null)
        {
            AppliedKeyCount = appliedKeyCount;
            CandidateReportPath = candidateReportPath;
            OriginalMatrixPath = originalMatrixPath;
            UsedLocalMirror = usedLocalMirror;
            ReadbackVerified = readbackVerified;
            PreservedLayerMatrixPath = preservedLayerMatrixPath;
        }

        public int AppliedKeyCount { get; private set; }
        public string CandidateReportPath { get; private set; }
        public string OriginalMatrixPath { get; private set; }
        public bool UsedLocalMirror { get; private set; }
        public bool ReadbackVerified { get; private set; }
        public string PreservedLayerMatrixPath { get; private set; }
    }

    public sealed class F87ProWiredKeyAssignmentException : IOException
    {
        internal F87ProWiredKeyAssignmentException(
            string candidateReportPath,
            string originalMatrixPath,
            string recoveryRequiredPath,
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
            OriginalMatrixPath = originalMatrixPath;
            RecoveryRequiredPath = recoveryRequiredPath;
            RollbackAttempted = rollbackAttempted;
            RollbackComplete = rollbackComplete;
            DeviceStateUnknown = writeMayHaveChangedDevice &&
                !(rollbackAttempted && rollbackComplete);
        }

        public string CandidateReportPath { get; private set; }
        public string OriginalMatrixPath { get; private set; }
        public string RecoveryRequiredPath { get; private set; }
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

        public Task<F87ProWiredKeyAssignmentResult> ApplyDraftAsync(
            HidEndpoint endpoint,
            F87KeyAssignmentDraft draft,
            TimeSpan timeout,
            CancellationToken cancellationToken)
        {
            return ApplyDraftWithReadbackAsync(
                endpoint,
                draft,
                timeout,
                cancellationToken);
        }

        public Task<F87ProWiredReadSnapshot> ReadCurrentKeyLayersAsync(
            HidEndpoint endpoint, TimeSpan timeout, CancellationToken cancellationToken)
        {
            return new F87ProWiredReadService(_transport).ReadKeyLayersAsync(
                endpoint, timeout, cancellationToken);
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

            ValidateOfficialAssignments(draft, layer, null);
            byte[] baseline = CreateValidationMatrix();
            int appliedKeyCount;
            F87ProWiredKeyAssignmentCodec.CreateDraftMatrix(
                draft,
                layer,
                baseline,
                out appliedKeyCount);
            return appliedKeyCount;
        }

        public static void ValidateSelectedDraft(
            F87KeyAssignmentDraft draft,
            F87KeyAssignmentLayer layer,
            IEnumerable<int> selectedKeyNumbers)
        {
            if (draft == null)
            {
                throw new ArgumentNullException("draft");
            }
            if (selectedKeyNumbers == null)
            {
                throw new ArgumentNullException("selectedKeyNumbers");
            }
            if (layer != F87KeyAssignmentLayer.Key &&
                layer != F87KeyAssignmentLayer.Fn1)
            {
                throw new ArgumentOutOfRangeException("layer");
            }

            List<int> selected = new List<int>(selectedKeyNumbers);
            ValidateOfficialAssignments(draft, layer, selected);
            byte[] baseline = CreateValidationMatrix();
            int eligibleKeyCount;
            F87ProWiredKeyAssignmentCodec.CreateDraftMatrix(
                draft,
                layer,
                baseline,
                selected,
                out eligibleKeyCount);
            if (eligibleKeyCount == 0)
            {
                throw new NotSupportedException(
                    "The selected keys have no encodable assignments.");
            }
        }

        private static void ValidateOfficialAssignments(
            F87KeyAssignmentDraft draft, F87KeyAssignmentLayer layer, IList<int> selected)
        {
            foreach (F87ProKeyboardLayoutKey key in F87ProKeyboardLayout.Official.Keys)
            {
                if (selected != null && !selected.Contains(key.KeyNumber)) continue;
                F87KeyAssignment assignment = draft.Get(layer, key.KeyNumber);
                string factory = layer == F87KeyAssignmentLayer.Key ? key.OfficialCode : key.Fn1RawValue;
                if (assignment.Kind == F87KeyAssignmentKind.OfficialRaw && assignment.Value == factory)
                {
                    byte[] value;
                    if (selected == null ||
                        F87OfficialRecordCodec.TryConvertFactory(key, layer, out value)) continue;
                }
                if (selected == null && layer == F87KeyAssignmentLayer.Fn1 && factory == null &&
                    assignment.Kind == F87KeyAssignmentKind.Unassigned) continue;
                if (!F87ProWiredKeyAssignmentCodec.CanWriteWithOfficialEvidence(key.KeyNumber, assignment))
                    throw new NotSupportedException("K" + key.KeyNumber.ToString(CultureInfo.InvariantCulture) +
                        " has no confirmed official encoding for a device write; preserve the original slot.");
            }
        }

        private static byte[] CreateValidationMatrix()
        {
            byte[] baseline = new byte[
                F87ProWiredFeatureCodec.MatrixLength];
            for (int index = 0; index < baseline.Length; index++)
            {
                baseline[index] = 0xFF;
            }
            baseline[0x1FC] = 0;
            baseline[0x1FD] = 0;
            baseline[0x1FE] = 0x5A;
            baseline[0x1FF] = 0xA5;
            return baseline;
        }

        public Task<F87ProWiredKeyAssignmentResult> ApplyLayerDraftWithReadbackAsync(
            HidEndpoint endpoint,
            F87KeyAssignmentDraft draft,
            F87KeyAssignmentLayer layer,
            TimeSpan timeout,
            CancellationToken cancellationToken)
        {
            return ApplyLayerDraftWithReadbackCoreAsync(
                endpoint,
                draft,
                layer,
                null,
                timeout,
                cancellationToken);
        }

        public Task<F87ProWiredKeyAssignmentResult> ApplySelectedDraftWithReadbackAsync(
            HidEndpoint endpoint,
            F87KeyAssignmentDraft draft,
            F87KeyAssignmentLayer layer,
            IEnumerable<int> selectedKeyNumbers,
            TimeSpan timeout,
            CancellationToken cancellationToken)
        {
            if (selectedKeyNumbers == null)
            {
                throw new ArgumentNullException("selectedKeyNumbers");
            }

            List<int> selected = new List<int>(selectedKeyNumbers);
            return ApplyLayerDraftWithReadbackCoreAsync(
                endpoint,
                draft,
                layer,
                selected,
                timeout,
                cancellationToken);
        }

        private async Task<F87ProWiredKeyAssignmentResult> ApplyLayerDraftWithReadbackCoreAsync(
            HidEndpoint endpoint,
            F87KeyAssignmentDraft draft,
            F87KeyAssignmentLayer layer,
            IList<int> selectedKeyNumbers,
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
            // Reject unsupported values before opening the device. The live
            // KEY matrix remains the source for every unselected slot.
            if (selectedKeyNumbers == null)
            {
                ValidateDraft(draft, layer);
            }
            else
            {
                ValidateSelectedDraft(draft, layer, selectedKeyNumbers);
            }

            string candidatePath = null;
            string originalPath = null;
            string recoveryPath = GetRecoveryRequiredPath(endpoint);
            Stopwatch elapsed = Stopwatch.StartNew();
            byte[] currentMatrix = null;
            byte[] nextMatrix = null;
            byte[] preservedMatrix = null;
            string preservedPath = null;
            int appliedKeyCount = 0;
            try
            {
                using (await DeviceTransactionGate.AcquireAsync(
                    endpoint,
                    timeout,
                    cancellationToken).ConfigureAwait(false))
                {
                    DeviceWriteRecovery.AssertNoPending(endpoint);
                    if (File.Exists(recoveryPath))
                    {
                        throw new InvalidOperationException(
                            "A previous keyboard transaction requires verified recovery. " +
                            "Further writes are blocked; recovery information: " + recoveryPath);
                    }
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

                    if (layer == F87KeyAssignmentLayer.Fn1)
                    {
                        preservedMatrix = await reader.ReadPayloadAsync(endpoint,
                            F87ProWiredFeatureCommand.GetMatrix, 0,
                            F87ProWiredFeatureCodec.MatrixLength, 0, timeout,
                            elapsed, cancellationToken).ConfigureAwait(false);
                        if (!F87ProWiredFeatureCodec.HasMatrixSignature(preservedMatrix))
                            throw new InvalidDataException("The KEY preservation baseline is invalid.");
                    }
                    nextMatrix =
                        F87ProWiredKeyAssignmentCodec.CreateDraftMatrix(
                            draft,
                            layer,
                            currentMatrix,
                            selectedKeyNumbers,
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
                    originalPath = Path.ChangeExtension(
                        candidatePath, "original-matrix.bin");
                    SaveDurably(originalPath, currentMatrix);
                    if (preservedMatrix != null)
                    {
                        preservedPath = Path.ChangeExtension(candidatePath, "preserved-key.bin");
                        SaveDurably(preservedPath, preservedMatrix);
                    }
                    bool writeAttempted = false;
                    Exception writeError = null;
                    try
                    {
                        foreach (byte[] frame in frames)
                        {
                            byte[] report =
                                F87ProWiredFeatureCodec.ToWindowsFeatureReport(
                                    frame);
                            TimeSpan remaining = Remaining(timeout, elapsed);
                            if (remaining <= TimeSpan.Zero)
                            {
                                throw new TimeoutException(
                                    "The F87 Pro wired key write deadline expired before dispatch.");
                            }
                            cancellationToken.ThrowIfCancellationRequested();
                            if (!writeAttempted)
                            {
                                SaveDurably(recoveryPath, Encoding.UTF8.GetBytes(
                                    "PulseDrive F87 recovery required\r\n" +
                                    "Descriptor=" + endpoint.DescriptorIdentity + "\r\n" +
                                    "Layer=" + ((byte)layer).ToString(CultureInfo.InvariantCulture) + "\r\n" +
                                    "OriginalMatrix=" + originalPath + "\r\n" +
                                    "OriginalSha256=" + HashBytes(currentMatrix) + "\r\n" +
                                    "Candidate=" + candidatePath + "\r\n" +
                                    (preservedMatrix == null ? "" :
                                        "PreservedMatrix=" + preservedPath + "\r\n" +
                                        "PreservedSha256=" + HashBytes(preservedMatrix) + "\r\n")));
                                DeviceWriteRecovery.Begin(endpoint, recoveryPath);
                            }
                            remaining = Remaining(timeout, elapsed);
                            if (remaining <= TimeSpan.Zero)
                                throw new TimeoutException("The write deadline expired while saving recovery data.");
                            cancellationToken.ThrowIfCancellationRequested();
                            writeAttempted = true;
                            await _transport.SetFeatureReportAsync(
                                endpoint,
                                report,
                                remaining,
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
                            if (preservedMatrix != null)
                            {
                                byte[] other = await reader.ReadPayloadAsync(endpoint,
                                    F87ProWiredFeatureCommand.GetMatrix, 0,
                                    F87ProWiredFeatureCodec.MatrixLength, 0, timeout,
                                    elapsed, cancellationToken).ConfigureAwait(false);
                                if (!BytesEqual(other, preservedMatrix))
                                    throw new InvalidDataException("KEY changed during the FN1 transaction.");
                            }
                            DeviceWriteRecovery.Complete(endpoint, recoveryPath);
                            File.Delete(recoveryPath);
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
                            DeviceWriteRecovery.Complete(endpoint, recoveryPath);
                            if (File.Exists(recoveryPath)) File.Delete(recoveryPath);
                            throw writeError;
                        }
                        bool rollbackComplete = await TryRollbackAsync(
                            endpoint,
                            layer,
                            currentMatrix,
                            reader,
                            preservedMatrix).ConfigureAwait(false);
                        if (rollbackComplete)
                        {
                            try
                            {
                                DeviceWriteRecovery.Complete(endpoint, recoveryPath);
                                File.Delete(recoveryPath);
                            }
                            catch (IOException) { }
                            catch (UnauthorizedAccessException) { }
                        }
                        if (writeError is OperationCanceledException)
                        {
                            if (!rollbackComplete)
                            {
                                throw new F87ProWiredKeyAssignmentException(
                                    candidatePath,
                                    originalPath,
                                    recoveryPath,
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
                            originalPath,
                            recoveryPath,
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
                    originalPath,
                    recoveryPath,
                    error,
                    false,
                    false,
                    false);
            }

            return new F87ProWiredKeyAssignmentResult(
                appliedKeyCount,
                candidatePath,
                originalPath,
                false,
                true,
                preservedPath);
        }

        public async Task<string> RecoverInterruptedApplyAsync(
            HidEndpoint endpoint, TimeSpan timeout, CancellationToken cancellationToken)
        {
            F87ProWiredReadService.ValidateEndpoint(endpoint);
            if (timeout <= TimeSpan.Zero) throw new ArgumentOutOfRangeException("timeout");
            string marker = GetRecoveryRequiredPath(endpoint);
            Stopwatch elapsed = Stopwatch.StartNew();
            using (await DeviceTransactionGate.AcquireAsync(
                endpoint, timeout, cancellationToken).ConfigureAwait(false))
            {
                Dictionary<string, string> fields = new Dictionary<string, string>(StringComparer.Ordinal);
                DeviceWriteRecovery.AssertRecoveryOwner(endpoint, marker);
                string[] lines = File.ReadAllLines(marker, Encoding.UTF8);
                if (lines.Length == 0 || lines[0] != "PulseDrive F87 recovery required")
                    throw new InvalidDataException("Invalid recovery record.");
                for (int i = 1; i < lines.Length; i++)
                {
                    int equals = lines[i].IndexOf('=');
                    if (equals > 0) fields.Add(lines[i].Substring(0, equals), lines[i].Substring(equals + 1));
                }
                if (fields["Descriptor"] != endpoint.DescriptorIdentity ||
                    (fields["Layer"] != "0" && fields["Layer"] != "1"))
                    throw new InvalidDataException("Recovery record device/layer mismatch.");
                byte layer = fields["Layer"] == "0" ? (byte)0 : (byte)1;
                string originalPath = Path.GetFullPath(fields["OriginalMatrix"]);
                string directory = Path.GetFullPath(_candidateDirectory).TrimEnd(
                    Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
                if (!originalPath.StartsWith(directory, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("Recovery matrix must remain in the backup directory.");
                byte[] original = File.ReadAllBytes(originalPath);
                if (!F87ProWiredFeatureCodec.HasMatrixSignature(original) ||
                    HashBytes(original) != fields["OriginalSha256"])
                    throw new InvalidDataException("Recovery matrix length, signature, or hash mismatch.");
                byte[] preserved = null;
                if (layer == 1)
                {
                    string preservedPath = Path.GetFullPath(fields["PreservedMatrix"]);
                    if (!preservedPath.StartsWith(directory, StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException("Preserved KEY matrix must remain in the backup directory.");
                    preserved = File.ReadAllBytes(preservedPath);
                    if (!F87ProWiredFeatureCodec.HasMatrixSignature(preserved) ||
                        HashBytes(preserved) != fields["PreservedSha256"])
                        throw new InvalidDataException("Preserved KEY matrix signature or hash mismatch.");
                }
                F87ProWiredReadService reader = new F87ProWiredReadService(_transport);
                byte[] identity = await reader.ReadPayloadAsync(endpoint,
                    F87ProWiredFeatureCommand.GetFingerprint, 1,
                    F87ProWiredFeatureCodec.FingerprintLength, 0, timeout, elapsed,
                    cancellationToken).ConfigureAwait(false);
                if (!F87ProWiredFeatureCodec.IsF87ProFingerprint(identity))
                    throw new InvalidDataException("Recovery requires the matching F87 Pro identity.");
                foreach (byte[] frame in F87ProWiredFeatureCodec.CreateWriteFrames(
                    F87ProWiredFeatureCommand.SetMatrix, layer, original, original))
                {
                    TimeSpan remaining = Remaining(timeout, elapsed);
                    if (remaining <= TimeSpan.Zero) throw new TimeoutException("Recovery deadline expired.");
                    await _transport.SetFeatureReportAsync(endpoint,
                        F87ProWiredFeatureCodec.ToWindowsFeatureReport(frame),
                        remaining, cancellationToken).ConfigureAwait(false);
                }
                byte[] observed = await reader.ReadPayloadAsync(endpoint,
                    F87ProWiredFeatureCommand.GetMatrix, layer,
                    F87ProWiredFeatureCodec.MatrixLength, 0, timeout, elapsed,
                    cancellationToken).ConfigureAwait(false);
                if (!BytesEqual(original, observed))
                    throw new InvalidDataException("Recovery readback mismatch; subsequent writes remain blocked.");
                if (preserved != null && !await RestorePreservedKeyAsync(
                    endpoint, preserved, reader, timeout, elapsed, cancellationToken).ConfigureAwait(false))
                    throw new InvalidDataException("KEY preservation recovery failed; further writes remain blocked.");
                if (preserved != null)
                {
                    observed = await reader.ReadPayloadAsync(endpoint,
                        F87ProWiredFeatureCommand.GetMatrix, layer,
                        F87ProWiredFeatureCodec.MatrixLength, 0, timeout, elapsed,
                        cancellationToken).ConfigureAwait(false);
                    if (!BytesEqual(original, observed))
                        throw new InvalidDataException("FN1 changed while recovering KEY.");
                }
                DeviceWriteRecovery.Complete(endpoint, marker);
                File.Delete(marker);
                return originalPath;
            }
        }

        private async Task<bool> TryRollbackAsync(
            HidEndpoint endpoint,
            F87KeyAssignmentLayer layer,
            byte[] originalMatrix,
            F87ProWiredReadService reader,
            byte[] preservedMatrix)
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
                if (!BytesEqual(restored, originalMatrix)) return false;
                if (preservedMatrix == null) return true;
                if (!await RestorePreservedKeyAsync(endpoint, preservedMatrix, reader,
                    RollbackTimeout, elapsed, CancellationToken.None).ConfigureAwait(false)) return false;
                restored = await reader.ReadPayloadAsync(endpoint,
                    F87ProWiredFeatureCommand.GetMatrix, (byte)layer,
                    F87ProWiredFeatureCodec.MatrixLength, 0, RollbackTimeout,
                    elapsed, CancellationToken.None).ConfigureAwait(false);
                return BytesEqual(restored, originalMatrix);
            }
            catch (Exception)
            {
                return false;
            }
        }

        private async Task<bool> RestorePreservedKeyAsync(
            HidEndpoint endpoint, byte[] original, F87ProWiredReadService reader,
            TimeSpan timeout, Stopwatch elapsed, CancellationToken cancellationToken)
        {
            byte[] observed = await reader.ReadPayloadAsync(endpoint,
                F87ProWiredFeatureCommand.GetMatrix, 0,
                F87ProWiredFeatureCodec.MatrixLength, 0, timeout, elapsed,
                cancellationToken).ConfigureAwait(false);
            if (BytesEqual(original, observed)) return true;
            foreach (byte[] frame in F87ProWiredFeatureCodec.CreateWriteFrames(
                F87ProWiredFeatureCommand.SetMatrix, 0, original, original))
            {
                TimeSpan remaining = Remaining(timeout, elapsed);
                if (remaining <= TimeSpan.Zero) throw new TimeoutException("KEY recovery deadline expired.");
                await _transport.SetFeatureReportAsync(endpoint,
                    F87ProWiredFeatureCodec.ToWindowsFeatureReport(frame),
                    remaining, cancellationToken).ConfigureAwait(false);
            }
            observed = await reader.ReadPayloadAsync(endpoint,
                F87ProWiredFeatureCommand.GetMatrix, 0,
                F87ProWiredFeatureCodec.MatrixLength, 0, timeout, elapsed,
                cancellationToken).ConfigureAwait(false);
            return BytesEqual(original, observed);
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
            SaveDurably(path, data);
            return path;
        }

        private string GetRecoveryRequiredPath(HidEndpoint endpoint)
        {
            using (SHA256 hash = SHA256.Create())
            {
                string key = BitConverter.ToString(hash.ComputeHash(
                    Encoding.UTF8.GetBytes(endpoint.DevicePath.ToUpperInvariant())))
                    .Replace("-", "");
                return Path.Combine(_candidateDirectory,
                    "aula-f87pro-" + key + ".recovery-required.txt");
            }
        }

        private static string HashBytes(byte[] bytes)
        {
            using (SHA256 hash = SHA256.Create())
                return BitConverter.ToString(hash.ComputeHash(bytes)).Replace("-", "");
        }

        private static void SaveDurably(string path, byte[] data)
        {
            using (FileStream stream = new FileStream(
                path, FileMode.CreateNew, FileAccess.Write, FileShare.Read))
            {
                stream.Write(data, 0, data.Length);
                stream.Flush(true);
            }
        }

    }
}
