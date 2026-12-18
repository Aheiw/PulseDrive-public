using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using PulseDrive.Core.Devices.Aula;
using PulseDrive.Core.Profiles;
using PulseDrive.Core.Protocols.Aula;
using PulseDrive.Core.Transport;

namespace PulseDrive.Core.Tests
{
    internal static class F87ProWiredReadServiceTests
    {
        private static int _assertions;

        public static int Run()
        {
            _assertions = 0;
            ReadSnapshotUsesOnlyValidatedWiredFeatureCommands();
            ReadRejectsWrongEndpointBeforeTransport();
            ReadRejectsFingerprintMismatchBeforeReadingConfiguration();
            ReadRejectsInvalidBlockSignature();
            ReadRejectsMismatchedReplyHeader();
            ReadSingleBlocksRejectWrongEndpointBeforeTransport();
            ReadDoesNotSendWhenDeadlineCannotFitCommandInterval();
            ReadStopsAfterCancellationRaisedByFirstSet();
            ReadStopsBeforeNextBlockWhenCancellationFollowsFirstGet();
            ReadStopsAfterDeadlineBeforeNextBlock();
            WiredFactoryTemplateMatchesPinnedCapture();
            WiredDraftAssignmentBuildsCompleteLayerReport();
            WiredDraftAssignmentUsesLocalMirrorForSubsequentEdits();
            WiredDraftAssignmentReadsAndVerifiesMatrixBeforeMirrorSave();
            WiredDraftAssignmentRollsBackWhenMatrixReadbackDiffers();
            WiredFn1DraftMatrixPreservesCurrentLayerAndRejectsUnknownValues();
            WiredFn1DeviceWriteIsBlockedBeforeTransport();
            WiredDraftAssignmentRejectsUnsupportedValuesBeforeTransport();
            WiredSingleKeyAssignmentUsesKeyboardUsageForModifiers();
            WiredSingleKeyAssignmentEncodesStandardPunctuationAndKeypad();
            WiredSingleKeyAssignmentEncodesExtendedStandardUsages();
            WiredSingleKeyAssignmentEncodesKeyboardEditingUsages();
            WiredSingleKeyAssignmentEncodesMouseAndMedia();
            WiredSingleKeyAssignmentEncodesObservedChords();
            WiredSingleKeyAssignmentEncodesObservedBuiltins();
            return _assertions;
        }

        private static void ReadSnapshotUsesOnlyValidatedWiredFeatureCommands()
        {
            FakeFeatureTransport transport = new FakeFeatureTransport();
            transport.Add(
                F87ProWiredFeatureCommand.GetFingerprint,
                1,
                CreateFingerprint());
            transport.Add(
                F87ProWiredFeatureCommand.GetLed,
                0,
                CreateSignedBlock(
                    F87ProWiredFeatureCodec.LedLength,
                    0x7E,
                    false));
            transport.Add(
                F87ProWiredFeatureCommand.GetRgb,
                0,
                CreateSignedBlock(
                    F87ProWiredFeatureCodec.RgbLength,
                    0x1FA,
                    false));
            for (byte layer = 0; layer < 4; layer++)
            {
                transport.Add(
                    F87ProWiredFeatureCommand.GetMatrix,
                    layer,
                    CreateSignedBlock(
                        F87ProWiredFeatureCodec.MatrixLength,
                        0x1FC,
                        true,
                        layer));
            }

            F87ProWiredReadSnapshot snapshot = new F87ProWiredReadService(transport)
                .ReadAsync(
                    CreateWiredEndpoint(),
                    TimeSpan.FromSeconds(3),
                    CancellationToken.None)
                .GetAwaiter()
                .GetResult();

            True(snapshot.IsF87Pro, "the snapshot is bound to the validated F87 Pro fingerprint");
            Equal(6, snapshot.Fingerprint.Length, "the snapshot retains the six-byte fingerprint");
            Equal(F87ProWiredFeatureCodec.LedLength, snapshot.Led.Length, "the LED block is complete");
            Equal(F87ProWiredFeatureCodec.RgbLength, snapshot.Rgb.Length, "the RGB block is complete");
            Equal(4, snapshot.MatrixLayers.Count, "all four matrix layers are read");
            Equal(
                4,
                snapshot.DecodedMatrixLayers.Count,
                "all four read layers are decoded for display.");
            for (int layer = 0; layer < 4; layer++)
            {
                Equal(
                    (byte)layer,
                    snapshot.MatrixLayers[layer][0],
                    "matrix layer data is kept in requested layer order");
                Equal(
                    127,
                    snapshot.DecodedMatrixLayers[layer].Count,
                    "decoded layers exclude only the signature slot.");
                Equal(
                    (byte)layer,
                    snapshot.DecodedMatrixLayers[layer][0].Layer,
                    "decoded layer records retain their layer number.");
                Equal(
                    (byte)layer,
                    snapshot.DecodedMatrixLayers[layer][0].RawBytes[0],
                    "decoded snapshot values retain their raw matrix bytes.");
            }

            Equal(7, transport.Requests.Count, "fingerprint and six configuration blocks are requested");
            Equal(14, transport.SetCount + transport.GetCount,
                "each validated command has exactly one send and one response read");
            for (int index = 0; index < transport.Requests.Count; index++)
            {
                byte[] report = transport.Requests[index];
                Equal(
                    F87ProWiredFeatureCodec.FullRequestLength,
                    report.Length,
                    "the request uses the exact Windows Feature Report length");
                Equal(
                    F87ProWiredFeatureCodec.ReportId,
                    report[0],
                    "the request begins with Feature Report ID 0x06");
                F87ProWiredFeatureCommand command =
                    (F87ProWiredFeatureCommand)report[1];
                True(
                    command == F87ProWiredFeatureCommand.GetFingerprint ||
                    command == F87ProWiredFeatureCommand.GetLed ||
                    command == F87ProWiredFeatureCommand.GetRgb ||
                    command == F87ProWiredFeatureCommand.GetMatrix,
                    "the read service never sends a write or unvalidated command");
            }

            byte[] exposed = snapshot.Led;
            exposed[0] ^= 0xFF;
            True(snapshot.Led[0] != exposed[0],
                "snapshot byte arrays are copied when exposed to callers");
        }

        private static void ReadRejectsWrongEndpointBeforeTransport()
        {
            FakeFeatureTransport transport = new FakeFeatureTransport();
            HidEndpoint wrongCollection = new HidEndpoint(
                "wrong-collection",
                0x258A,
                0x010C,
                0x0001,
                0x0006,
                64,
                64,
                520);

            Throws<ArgumentException>(
                delegate
                {
                    new F87ProWiredReadService(transport)
                        .ReadAsync(
                            wrongCollection,
                            TimeSpan.FromSeconds(1),
                            CancellationToken.None)
                        .GetAwaiter()
                        .GetResult();
                },
                "the reader rejects unrelated usage collections");
            Equal(0, transport.SetCount + transport.GetCount,
                "wrong descriptors never reach the feature transport");
        }

        private static void ReadRejectsFingerprintMismatchBeforeReadingConfiguration()
        {
            FakeFeatureTransport transport = new FakeFeatureTransport();
            transport.Add(
                F87ProWiredFeatureCommand.GetFingerprint,
                1,
                new byte[] { 0x03, 0, 0, 0, 1, 0x0C });

            Throws<InvalidDataException>(
                delegate
                {
                    new F87ProWiredReadService(transport)
                        .ReadAsync(
                            CreateWiredEndpoint(),
                            TimeSpan.FromSeconds(1),
                            CancellationToken.None)
                        .GetAwaiter()
                        .GetResult();
                },
                "a different keyboard fingerprint stops the snapshot");
            Equal(1, transport.Requests.Count,
                "fingerprint mismatch does not trigger further device reads");
        }

        private static void ReadRejectsInvalidBlockSignature()
        {
            FakeFeatureTransport transport = new FakeFeatureTransport();
            transport.Add(
                F87ProWiredFeatureCommand.GetFingerprint,
                1,
                CreateFingerprint());
            transport.Add(
                F87ProWiredFeatureCommand.GetLed,
                0,
                CreateSignedBlock(
                    F87ProWiredFeatureCodec.LedLength,
                    0x7E,
                    false,
                    0,
                    false));

            Throws<InvalidDataException>(
                delegate
                {
                    new F87ProWiredReadService(transport)
                        .ReadAsync(
                            CreateWiredEndpoint(),
                            TimeSpan.FromSeconds(1),
                            CancellationToken.None)
                        .GetAwaiter()
                        .GetResult();
                },
                "an invalid LED signature rejects the snapshot");
            Equal(2, transport.Requests.Count,
                "an invalid LED block prevents later RGB and matrix reads");
        }

        private static void ReadRejectsMismatchedReplyHeader()
        {
            FakeFeatureTransport transport = new FakeFeatureTransport();
            transport.Add(
                F87ProWiredFeatureCommand.GetFingerprint,
                1,
                CreateFingerprint());
            transport.CorruptNextReplyCommand = true;
            transport.Add(
                F87ProWiredFeatureCommand.GetLed,
                0,
                CreateSignedBlock(
                    F87ProWiredFeatureCodec.LedLength,
                    0x7E,
                    false));

            Throws<InvalidDataException>(
                delegate
                {
                    new F87ProWiredReadService(transport)
                        .ReadAsync(
                            CreateWiredEndpoint(),
                            TimeSpan.FromSeconds(1),
                            CancellationToken.None)
                        .GetAwaiter()
                        .GetResult();
                },
                "a reply with a different command echo is rejected");
        }

        private static void ReadSingleBlocksRejectWrongEndpointBeforeTransport()
        {
            FakeFeatureTransport transport = new FakeFeatureTransport();
            HidEndpoint wrongEndpoint = new HidEndpoint(
                "wrong-wired-feature-collection",
                0x258A,
                0x010C,
                0xFF02,
                0x0002,
                64,
                64,
                F87ProWiredFeatureCodec.FullRequestLength);
            F87ProWiredReadService service = new F87ProWiredReadService(transport);

            Throws<ArgumentException>(
                delegate
                {
                    service.ReadLedAsync(
                        wrongEndpoint,
                        TimeSpan.FromSeconds(1),
                        CancellationToken.None)
                        .GetAwaiter()
                        .GetResult();
                },
                "a single LED read rejects an unrelated feature collection");
            Throws<ArgumentException>(
                delegate
                {
                    service.ReadRgbAsync(
                        wrongEndpoint,
                        TimeSpan.FromSeconds(1),
                        CancellationToken.None)
                        .GetAwaiter()
                        .GetResult();
                },
                "a single RGB read rejects an unrelated feature collection");
            Throws<ArgumentException>(
                delegate
                {
                    service.ReadMatrixAsync(
                        wrongEndpoint,
                        0,
                        TimeSpan.FromSeconds(1),
                        CancellationToken.None)
                        .GetAwaiter()
                        .GetResult();
                },
                "a single matrix read rejects an unrelated feature collection");
            Equal(0, transport.SetCount + transport.GetCount,
                "single-block endpoint rejection happens before feature transport");
        }

        private static void ReadDoesNotSendWhenDeadlineCannotFitCommandInterval()
        {
            FakeFeatureTransport transport = new FakeFeatureTransport();
            Throws<TimeoutException>(
                delegate
                {
                    new F87ProWiredReadService(transport)
                        .ReadFingerprintAsync(
                            CreateWiredEndpoint(),
                            TimeSpan.FromMilliseconds(10),
                            CancellationToken.None)
                        .GetAwaiter()
                        .GetResult();
                },
                "the reader expires before sending when less than one command interval remains");
            Equal(0, transport.SetCount + transport.GetCount,
                "a command whose interval cannot fit the deadline is not sent");
        }

        private static void ReadStopsAfterCancellationRaisedByFirstSet()
        {
            CancellationTokenSource cancellation = new CancellationTokenSource();
            FakeFeatureTransport transport = new FakeFeatureTransport
            {
                CancelAfterSet = cancellation
            };
            transport.Add(
                F87ProWiredFeatureCommand.GetFingerprint,
                1,
                CreateFingerprint());

            Throws<OperationCanceledException>(
                delegate
                {
                    new F87ProWiredReadService(transport)
                        .ReadAsync(
                            CreateWiredEndpoint(),
                            TimeSpan.FromSeconds(1),
                            cancellation.Token)
                        .GetAwaiter()
                        .GetResult();
                },
                "cancellation after SetFeatureReport stops the response read");
            Equal(1, transport.SetCount,
                "the first command is sent before the cancellation is observed");
            Equal(0, transport.GetCount,
                "a cancelled command is not followed by GetFeatureReport");
            Equal(1, transport.Requests.Count,
                "cancellation prevents the snapshot from issuing later blocks");
        }

        private static void ReadStopsBeforeNextBlockWhenCancellationFollowsFirstGet()
        {
            CancellationTokenSource cancellation = new CancellationTokenSource();
            FakeFeatureTransport transport = new FakeFeatureTransport
            {
                CancelAfterGet = cancellation
            };
            transport.Add(
                F87ProWiredFeatureCommand.GetFingerprint,
                1,
                CreateFingerprint());

            Throws<OperationCanceledException>(
                delegate
                {
                    new F87ProWiredReadService(transport)
                        .ReadAsync(
                            CreateWiredEndpoint(),
                            TimeSpan.FromSeconds(1),
                            cancellation.Token)
                        .GetAwaiter()
                        .GetResult();
                },
                "cancellation after the first response stops the next block");
            Equal(1, transport.SetCount,
                "only the fingerprint command is sent before cancellation");
            Equal(1, transport.GetCount,
                "the first response is read before cancellation");
            Equal(1, transport.Requests.Count,
                "the RGB and matrix blocks are never requested after cancellation");
        }

        private static void ReadStopsAfterDeadlineBeforeNextBlock()
        {
            FakeFeatureTransport transport = new FakeFeatureTransport
            {
                GetDelay = TimeSpan.FromMilliseconds(180)
            };
            transport.Add(
                F87ProWiredFeatureCommand.GetFingerprint,
                1,
                CreateFingerprint());

            Throws<TimeoutException>(
                delegate
                {
                    new F87ProWiredReadService(transport)
                        .ReadAsync(
                            CreateWiredEndpoint(),
                            TimeSpan.FromMilliseconds(120),
                            CancellationToken.None)
                        .GetAwaiter()
                        .GetResult();
                },
                "a deadline that expires during the first response stops the snapshot");
            Equal(1, transport.SetCount,
                "the first fingerprint command is the only command sent");
            Equal(1, transport.GetCount,
                "the delayed first response is read once");
            Equal(1, transport.Requests.Count,
                "an expired deadline prevents the next configuration block");
        }

        private static void WiredDraftAssignmentBuildsCompleteLayerReport()
        {
            string candidateDirectory = Path.Combine(
                Path.GetTempPath(),
                "pulsedrive-f87-wired-test-" + Guid.NewGuid().ToString("N"));
            FakeFeatureTransport transport = new FakeFeatureTransport();
            try
            {
                F87KeyAssignmentDraft draft =
                    F87KeyAssignmentDraft.CreateOfficialBaseline();
                draft.Set(
                    F87KeyAssignmentLayer.Key,
                    50,
                    new F87KeyAssignment(
                        F87KeyAssignmentKind.KeyboardKey,
                        "B"));
                draft.Set(
                    F87KeyAssignmentLayer.Key,
                    51,
                    new F87KeyAssignment(
                        F87KeyAssignmentKind.KeyboardKey,
                        "C"));
                F87ProWiredKeyAssignmentResult result =
                    new F87ProWiredKeyAssignmentService(
                        transport,
                        candidateDirectory)
                    .ApplyDraftAsync(
                        CreateWiredEndpoint(),
                        draft,
                        TimeSpan.FromSeconds(3),
                        CancellationToken.None)
                    .GetAwaiter()
                    .GetResult();

                byte[] report = File.ReadAllBytes(result.CandidateReportPath);
                byte[] template =
                    F87ProWiredKeyAssignmentCodec.CreateFactoryBaseReport();
                int firstSlotOffset = 8 +
                    F87ProWiredKeyAssignmentCodec.GetMatrixSlot(50) * 4;
                int secondSlotOffset = 8 +
                    F87ProWiredKeyAssignmentCodec.GetMatrixSlot(51) * 4;
                Equal(2, result.AppliedKeyCount,
                    "all supported KEY draft assignments are included");
                True(!result.UsedLocalMirror,
                    "the first candidate starts from the factory template");
                Equal(520, report.Length,
                    "the candidate is one complete Windows Feature Report");
                Equal((byte)0x06, report[0],
                    "the complete report starts with Report ID 0x06");
                Equal((byte)0x03, report[1],
                    "the report uses the captured keybind command");
                Equal((byte)0x00, report[2],
                    "the report selects the base KEY layer");
                Equal(template[6], report[6],
                    "template firmware flags are copied unchanged");
                Equal(template[7], report[7],
                    "template firmware flags are copied unchanged");
                Equal((byte)0x05, report[firstSlotOffset + 3],
                    "the first draft key carries the HID usage for B");
                Equal((byte)0x06, report[secondSlotOffset + 3],
                    "the second draft key carries the HID usage for C");
                Equal((byte)0x29, report[8 + 3],
                    "official raw baseline rows retain the factory mapping");
                Equal((byte)0x5A, report[518],
                    "the captured report trailer is preserved");
                Equal((byte)0xA5, report[519],
                    "the captured report trailer is preserved");
                for (int index = 0; index < report.Length; index++)
                {
                    bool isEditedSlot =
                        (index >= firstSlotOffset &&
                            index < firstSlotOffset + 4) ||
                        (index >= secondSlotOffset &&
                            index < secondSlotOffset + 4);
                    if (!isEditedSlot)
                    {
                        Equal(template[index], report[index],
                            "all unedited report bytes remain factory-template bytes");
                    }
                }
                True(File.Exists(result.CandidateReportPath),
                    "the exact candidate report is saved before transport");
                True(ArraysEqual(report, transport.Requests[0]),
                    "the HID transport receives the saved candidate unchanged");
                Equal(1, transport.WriteCount,
                    "one remap emits exactly one complete SET_REPORT");
                Equal(0, transport.GetCount,
                    "the candidate does not claim an unreliable GET as a backup");
            }
            finally
            {
                if (Directory.Exists(candidateDirectory))
                {
                    Directory.Delete(candidateDirectory, true);
                }
            }
        }

        private static void WiredDraftAssignmentUsesLocalMirrorForSubsequentEdits()
        {
            string candidateDirectory = Path.Combine(
                Path.GetTempPath(),
                "pulsedrive-f87-wired-mirror-test-" +
                Guid.NewGuid().ToString("N"));
            FakeFeatureTransport transport = new FakeFeatureTransport();
            try
            {
                F87ProWiredKeyAssignmentService service =
                    new F87ProWiredKeyAssignmentService(
                        transport,
                        candidateDirectory);
                F87KeyAssignmentDraft first =
                    F87KeyAssignmentDraft.CreateOfficialBaseline();
                first.Set(
                    F87KeyAssignmentLayer.Key,
                    50,
                    new F87KeyAssignment(
                        F87KeyAssignmentKind.KeyboardKey,
                        "B"));
                service.ApplyDraftAsync(
                        CreateWiredEndpoint(),
                        first,
                        TimeSpan.FromSeconds(3),
                        CancellationToken.None)
                    .GetAwaiter()
                    .GetResult();

                F87KeyAssignmentDraft second =
                    F87KeyAssignmentDraft.CreateOfficialBaseline();
                second.Set(
                    F87KeyAssignmentLayer.Key,
                    51,
                    new F87KeyAssignment(
                        F87KeyAssignmentKind.KeyboardKey,
                        "C"));
                F87ProWiredKeyAssignmentResult secondResult =
                    service.ApplyDraftAsync(
                            CreateWiredEndpoint(),
                            second,
                            TimeSpan.FromSeconds(3),
                            CancellationToken.None)
                        .GetAwaiter()
                        .GetResult();

                True(secondResult.UsedLocalMirror,
                    "a later candidate starts from the last local report");
                byte[] secondReport = transport.Requests[1];
                Equal((byte)0x05,
                    secondReport[
                        8 + F87ProWiredKeyAssignmentCodec.GetMatrixSlot(50) * 4 + 3],
                    "a later single-key edit retains the prior local mapping");
                Equal((byte)0x06,
                    secondReport[
                        8 + F87ProWiredKeyAssignmentCodec.GetMatrixSlot(51) * 4 + 3],
                    "a later single-key edit applies its new mapping");

                string[] mirrors = Directory.GetFiles(
                    candidateDirectory,
                    "*mirror*.bin");
                Equal(1, mirrors.Length,
                    "the local mirror is isolated to one descriptor identity");
                File.WriteAllBytes(mirrors[0], new byte[] { 0x00 });

                F87KeyAssignmentDraft afterCorruption =
                    F87KeyAssignmentDraft.CreateOfficialBaseline();
                afterCorruption.Set(
                    F87KeyAssignmentLayer.Key,
                    52,
                    new F87KeyAssignment(
                        F87KeyAssignmentKind.KeyboardKey,
                        "D"));
                F87ProWiredKeyAssignmentResult fallbackResult =
                    new F87ProWiredKeyAssignmentService(
                            transport,
                            candidateDirectory)
                        .ApplyDraftAsync(
                            CreateWiredEndpoint(),
                            afterCorruption,
                            TimeSpan.FromSeconds(3),
                            CancellationToken.None)
                        .GetAwaiter()
                        .GetResult();
                True(!fallbackResult.UsedLocalMirror,
                    "a malformed local mirror falls back to the factory template");
                byte[] factory =
                    F87ProWiredKeyAssignmentCodec.CreateFactoryBaseReport();
                byte[] fallbackReport = transport.Requests[2];
                Equal(
                    factory[
                        8 + F87ProWiredKeyAssignmentCodec.GetMatrixSlot(50) * 4 + 3],
                    fallbackReport[
                        8 + F87ProWiredKeyAssignmentCodec.GetMatrixSlot(50) * 4 + 3],
                    "a malformed mirror cannot carry stale mappings forward");
            }
            finally
            {
                if (Directory.Exists(candidateDirectory))
                {
                    Directory.Delete(candidateDirectory, true);
                }
            }
        }

        private static void WiredDraftAssignmentReadsAndVerifiesMatrixBeforeMirrorSave()
        {
            string candidateDirectory = Path.Combine(
                Path.GetTempPath(),
                "pulsedrive-f87-wired-readback-test-" +
                Guid.NewGuid().ToString("N"));
            FakeFeatureTransport transport = new FakeFeatureTransport();
            try
            {
                byte[] factoryReport =
                    F87ProWiredKeyAssignmentCodec.CreateFactoryBaseReport();
                byte[] currentMatrix =
                    new byte[F87ProWiredFeatureCodec.MatrixLength];
                Buffer.BlockCopy(
                    factoryReport,
                    8,
                    currentMatrix,
                    0,
                    currentMatrix.Length);
                transport.MatrixPayload = currentMatrix;
                transport.Add(
                    F87ProWiredFeatureCommand.GetFingerprint,
                    1,
                    CreateFingerprint());

                F87KeyAssignmentDraft draft =
                    F87KeyAssignmentDraft.CreateOfficialBaseline();
                draft.Set(
                    F87KeyAssignmentLayer.Key,
                    50,
                    new F87KeyAssignment(
                        F87KeyAssignmentKind.KeyboardKey,
                        "B"));
                F87ProWiredKeyAssignmentResult result =
                    new F87ProWiredKeyAssignmentService(
                        transport,
                        candidateDirectory)
                    .ApplyDraftWithReadbackAsync(
                        CreateWiredEndpoint(),
                        draft,
                        TimeSpan.FromSeconds(5),
                        CancellationToken.None)
                    .GetAwaiter()
                    .GetResult();

                True(result.ReadbackVerified,
                    "the safe assignment path requires an exact matrix readback");
                True(!result.UsedLocalMirror,
                    "a verified live matrix does not rely on the old local mirror");
                Equal(1, result.AppliedKeyCount,
                    "the safe assignment applies the requested writable key");
                Equal(4, transport.SetCount,
                    "fingerprint, baseline, write, and readback each use one SET");
                Equal(3, transport.GetCount,
                    "the safe assignment reads fingerprint, baseline, and readback");
                Equal(1, transport.WriteCount,
                    "the safe assignment emits one matrix write");
                byte[] mirror = File.ReadAllBytes(
                    Directory.GetFiles(candidateDirectory, "*mirror*.bin")[0]);
                Equal((byte)0x05,
                    mirror[
                        8 + F87ProWiredKeyAssignmentCodec.GetMatrixSlot(50) * 4 + 3],
                    "the verified matrix is the only source used for the saved mirror");
            }
            finally
            {
                if (Directory.Exists(candidateDirectory))
                {
                    Directory.Delete(candidateDirectory, true);
                }
            }
        }

        private static void WiredDraftAssignmentRollsBackWhenMatrixReadbackDiffers()
        {
            string candidateDirectory = Path.Combine(
                Path.GetTempPath(),
                "pulsedrive-f87-wired-rollback-test-" +
                Guid.NewGuid().ToString("N"));
            FakeFeatureTransport transport = new FakeFeatureTransport();
            try
            {
                byte[] factoryReport =
                    F87ProWiredKeyAssignmentCodec.CreateFactoryBaseReport();
                transport.MatrixPayload = new byte[
                    F87ProWiredFeatureCodec.MatrixLength];
                Buffer.BlockCopy(
                    factoryReport,
                    8,
                    transport.MatrixPayload,
                    0,
                    transport.MatrixPayload.Length);
                transport.Add(
                    F87ProWiredFeatureCommand.GetFingerprint,
                    1,
                    CreateFingerprint());
                transport.CorruptNextMatrixReadback = true;

                F87KeyAssignmentDraft draft =
                    F87KeyAssignmentDraft.CreateOfficialBaseline();
                draft.Set(
                    F87KeyAssignmentLayer.Key,
                    50,
                    new F87KeyAssignment(
                        F87KeyAssignmentKind.KeyboardKey,
                        "B"));
                F87ProWiredKeyAssignmentException failure = null;
                try
                {
                    new F87ProWiredKeyAssignmentService(
                        transport,
                        candidateDirectory)
                        .ApplyDraftWithReadbackAsync(
                            CreateWiredEndpoint(),
                            draft,
                            TimeSpan.FromSeconds(5),
                            CancellationToken.None)
                        .GetAwaiter()
                        .GetResult();
                }
                catch (F87ProWiredKeyAssignmentException error)
                {
                    failure = error;
                }

                True(failure != null,
                    "a mismatched matrix readback fails the safe assignment");
                True(failure.RollbackAttempted && failure.RollbackComplete,
                    "a mismatched readback requires a verified restoration");
                True(!failure.DeviceStateUnknown,
                    "a verified restoration reports a known device state");
                Equal(2, transport.WriteCount,
                    "a mismatched readback emits one write and one rollback");
                Equal(6, transport.SetCount,
                    "rollback and its verification stay within the same transaction");
                Equal(4, transport.GetCount,
                    "the failed transaction reads fingerprint, baseline, candidate, and restored matrices");
                True(!File.Exists(
                        Path.Combine(
                            candidateDirectory,
                            "aula-f87pro-wired-key-mirror-" +
                            CreateWiredEndpoint().DescriptorIdentity.Replace(
                                ':',
                                '-') +
                            ".bin")),
                    "an unverified matrix never becomes the local mirror");
                True(failure.CandidateReportPath != null &&
                    File.Exists(failure.CandidateReportPath),
                    "the outgoing candidate remains available for failure review");
            }
            finally
            {
                if (Directory.Exists(candidateDirectory))
                {
                    Directory.Delete(candidateDirectory, true);
                }
            }
        }

        private static void WiredFn1DraftMatrixPreservesCurrentLayerAndRejectsUnknownValues()
        {
            byte[] current = CreateSignedBlock(
                F87ProWiredFeatureCodec.MatrixLength,
                0x1FC,
                true);
            current[40] = 0x7C;
            F87KeyAssignmentDraft draft =
                F87KeyAssignmentDraft.CreateOfficialBaseline();
            draft.Set(
                F87KeyAssignmentLayer.Fn1,
                1,
                new F87KeyAssignment(
                    F87KeyAssignmentKind.KeyboardKey,
                    "B"));

            int appliedKeyCount;
            byte[] next = F87ProWiredKeyAssignmentCodec.CreateDraftMatrix(
                draft,
                F87KeyAssignmentLayer.Fn1,
                current,
                out appliedKeyCount);
            int editedOffset =
                F87ProWiredKeyAssignmentCodec.GetMatrixSlot(1) * 4;
            Equal(1, appliedKeyCount,
                "FN1 matrix construction counts only changed encodable assignments");
            Equal((byte)0x05, next[editedOffset + 3],
                "FN1 matrix construction encodes the requested keyboard usage");
            Equal((byte)0x7C, next[40],
                "FN1 edits preserve unrelated current-layer bytes");
            Equal((byte)0, next[0x1FC],
                "FN1 edits preserve the current matrix signature");
            Equal((byte)0x5A, next[0x1FE],
                "FN1 edits preserve the current matrix signature");

            F87KeyAssignmentDraft unknownRaw =
                F87KeyAssignmentDraft.CreateOfficialBaseline();
            unknownRaw.Set(
                F87KeyAssignmentLayer.Fn1,
                1,
                new F87KeyAssignment(
                    F87KeyAssignmentKind.OfficialRaw,
                    "0xFF"));
            Throws<NotSupportedException>(
                delegate
                {
                    F87ProWiredKeyAssignmentCodec.CreateDraftMatrix(
                        unknownRaw,
                        F87KeyAssignmentLayer.Fn1,
                        current,
                        out appliedKeyCount);
                },
                "FN1 non-baseline raw values are rejected");

            F87KeyAssignmentDraft macro =
                F87KeyAssignmentDraft.CreateOfficialBaseline();
            macro.Set(
                F87KeyAssignmentLayer.Fn1,
                1,
                new F87KeyAssignment(
                    F87KeyAssignmentKind.Macro,
                    "local macro"));
            Throws<NotSupportedException>(
                delegate
                {
                    F87ProWiredKeyAssignmentCodec.CreateDraftMatrix(
                        macro,
                        F87KeyAssignmentLayer.Fn1,
                        current,
                        out appliedKeyCount);
                },
                "FN1 macro references remain blocked before device access");
        }

        private static void WiredFn1DeviceWriteIsBlockedBeforeTransport()
        {
            string candidateDirectory = Path.Combine(
                Path.GetTempPath(),
                "pulsedrive-f87-fn1-blocked-test-" +
                Guid.NewGuid().ToString("N"));
            FakeFeatureTransport transport = new FakeFeatureTransport
            {
                MatrixPayload = CreateSignedBlock(
                    F87ProWiredFeatureCodec.MatrixLength,
                    0x1FC,
                    true)
            };
            F87KeyAssignmentDraft draft =
                F87KeyAssignmentDraft.CreateOfficialBaseline();
            draft.Set(
                F87KeyAssignmentLayer.Fn1,
                1,
                new F87KeyAssignment(
                    F87KeyAssignmentKind.KeyboardKey,
                    "B"));

            Throws<NotSupportedException>(
                delegate
                {
                    new F87ProWiredKeyAssignmentService(
                            transport,
                            candidateDirectory)
                        .ApplyLayerDraftWithReadbackAsync(
                            CreateWiredEndpoint(),
                            draft,
                            F87KeyAssignmentLayer.Fn1,
                            TimeSpan.FromSeconds(5),
                            CancellationToken.None)
                        .GetAwaiter()
                        .GetResult();
                },
                "FN1 hardware writes stay blocked until the layer command is verified");
            Equal(0, transport.Requests.Count,
                "blocked FN1 writes do not send HID reports");
            Equal(0, transport.SetCount,
                "blocked FN1 writes do not open a HID transaction");
            True(!Directory.Exists(candidateDirectory),
                "blocked FN1 writes do not save a candidate payload");
        }

        private static void WiredFactoryTemplateMatchesPinnedCapture()
        {
            byte[] report =
                F87ProWiredKeyAssignmentCodec.CreateFactoryBaseReport();
            byte[] hash;
            using (SHA256 algorithm = SHA256.Create())
            {
                hash = algorithm.ComputeHash(report);
            }
            Equal(
                "A5C1B631C7935CB986FD305F5357AD1AE0407D80D81060AB632007728DC27D55",
                ToHex(hash),
                "the embedded base template matches the pinned captured asset");
        }

        private static void WiredDraftAssignmentRejectsUnsupportedValuesBeforeTransport()
        {
            True(F87ProWiredKeyAssignmentCodec.CanApply(
                    50,
                    new F87KeyAssignment(
                        F87KeyAssignmentKind.KeyboardKey,
                        "B")),
                "a basic keyboard key is supported");
            True(!F87ProWiredKeyAssignmentCodec.CanApply(
                    2,
                    new F87KeyAssignment(
                        F87KeyAssignmentKind.KeyboardKey,
                        "B")),
                "function-row keys remain locked");
            True(!F87ProWiredKeyAssignmentCodec.CanApply(
                    83,
                    new F87KeyAssignment(
                        F87KeyAssignmentKind.KeyboardKey,
                        "B")),
                "the Fn key remains locked");
            True(!F87ProWiredKeyAssignmentCodec.IsValidReport(
                    new byte[520],
                    F87KeyAssignmentLayer.Key),
                "an invalid keybind report is not accepted");
            True(F87ProWiredKeyAssignmentCodec.CanApply(
                    50,
                    new F87KeyAssignment(
                        F87KeyAssignmentKind.Chord,
                        "Ctrl+B")),
                "observed modifier chords are encoded");
            True(!F87ProWiredKeyAssignmentCodec.CanApply(
                    50,
                    new F87KeyAssignment(
                        F87KeyAssignmentKind.Chord,
                        "A+B+C")),
                "chords beyond two ordinary keys remain blocked");

            FakeFeatureTransport transport = new FakeFeatureTransport();
            string backupDirectory = Path.Combine(
                Path.GetTempPath(),
                "pulsedrive-f87-reject-test-" + Guid.NewGuid().ToString("N"));
            try
            {
                F87KeyAssignmentDraft macroDraft =
                    F87KeyAssignmentDraft.CreateOfficialBaseline();
                macroDraft.Set(
                    F87KeyAssignmentLayer.Key,
                    50,
                    new F87KeyAssignment(
                        F87KeyAssignmentKind.Macro,
                        "Office"));
                Throws<NotSupportedException>(
                    delegate
                    {
                        new F87ProWiredKeyAssignmentService(
                            transport,
                            backupDirectory)
                        .ApplyDraftAsync(
                            CreateWiredEndpoint(),
                            macroDraft,
                            TimeSpan.FromSeconds(1),
                            CancellationToken.None)
                        .GetAwaiter()
                        .GetResult();
                    },
                    "macro entries block the whole-layer candidate before device access");

                F87KeyAssignmentDraft rawDraft =
                    F87KeyAssignmentDraft.CreateOfficialBaseline();
                rawDraft.Set(
                    F87KeyAssignmentLayer.Key,
                    50,
                    new F87KeyAssignment(
                        F87KeyAssignmentKind.OfficialRaw,
                        "0x99"));
                Throws<NotSupportedException>(
                    delegate
                    {
                        new F87ProWiredKeyAssignmentService(
                            transport,
                            backupDirectory)
                        .ApplyDraftAsync(
                            CreateWiredEndpoint(),
                            rawDraft,
                            TimeSpan.FromSeconds(1),
                            CancellationToken.None)
                        .GetAwaiter()
                        .GetResult();
                    },
                    "non-baseline raw values block the candidate rather than being dropped");
                Throws<NotSupportedException>(
                    delegate
                    {
                        new F87ProWiredKeyAssignmentService(
                            transport,
                            backupDirectory)
                        .ApplyDraftAsync(
                            CreateWiredEndpoint(),
                            F87KeyAssignmentDraft.CreateOfficialBaseline(),
                            TimeSpan.FromSeconds(1),
                            CancellationToken.None)
                        .GetAwaiter()
                        .GetResult();
                    },
                    "an empty draft cannot send a factory-only layer");
                Equal(0, transport.SetCount + transport.GetCount,
                    "unsupported mappings never reach the HID transport");
            }
            finally
            {
                if (Directory.Exists(backupDirectory))
                {
                    Directory.Delete(backupDirectory, true);
                }
            }
        }

        private static void WiredSingleKeyAssignmentUsesKeyboardUsageForModifiers()
        {
            byte[] template =
                F87ProWiredKeyAssignmentCodec.CreateFactoryBaseReport();
            string[] names =
            {
                "Ctrl", "Shift", "Alt", "LWin",
                "RCtrl", "RShift", "RAlt", "RWin",
                "LCtrl", "LShift", "LAlt"
            };
            byte[] usages =
            {
                0xE0, 0xE1, 0xE2, 0xE3,
                0xE4, 0xE5, 0xE6, 0xE7,
                0xE0, 0xE1, 0xE2
            };

            for (int index = 0; index < names.Length; index++)
            {
                int keyNumber = 50 + index;
                byte[] report = F87ProWiredKeyAssignmentCodec.Apply(
                    template,
                    F87KeyAssignmentLayer.Key,
                    keyNumber,
                    new F87KeyAssignment(
                        F87KeyAssignmentKind.KeyboardKey,
                        names[index]));
                int offset =
                    8 + F87ProWiredKeyAssignmentCodec.GetMatrixSlot(keyNumber) * 4;

                Equal((byte)0x00, report[offset + 1],
                    names[index] + " keeps the modifier mask clear");
                Equal((byte)0x00, report[offset + 2],
                    names[index] + " keeps the secondary usage clear");
                Equal(usages[index], report[offset + 3],
                    names[index] + " maps to its standard keyboard usage");
                True(F87MacroKeyCatalog.IsSupported(names[index]),
                    names[index] + " is accepted by the key catalog");
            }
        }

        private static void WiredSingleKeyAssignmentEncodesStandardPunctuationAndKeypad()
        {
            byte[] template =
                F87ProWiredKeyAssignmentCodec.CreateFactoryBaseReport();
            byte[] punctuation = F87ProWiredKeyAssignmentCodec.Apply(
                template,
                F87KeyAssignmentLayer.Key,
                50,
                new F87KeyAssignment(
                    F87KeyAssignmentKind.KeyboardKey,
                    "Semicolon"));
            byte[] keypad = F87ProWiredKeyAssignmentCodec.Apply(
                template,
                F87KeyAssignmentLayer.Key,
                51,
                new F87KeyAssignment(
                    F87KeyAssignmentKind.KeyboardKey,
                    "Num7"));
            byte[] keypadEqual = F87ProWiredKeyAssignmentCodec.Apply(
                template,
                F87KeyAssignmentLayer.Key,
                52,
                new F87KeyAssignment(
                    F87KeyAssignmentKind.KeyboardKey,
                    "NumEqual"));
            Equal((byte)0x33,
                punctuation[8 +
                    F87ProWiredKeyAssignmentCodec.GetMatrixSlot(50) * 4 + 3],
                "standard punctuation uses the HID semicolon usage");
            Equal((byte)0x5F,
                keypad[8 +
                    F87ProWiredKeyAssignmentCodec.GetMatrixSlot(51) * 4 + 3],
                "keypad seven uses the HID keypad usage");
            Equal((byte)0x67,
                keypadEqual[8 +
                    F87ProWiredKeyAssignmentCodec.GetMatrixSlot(52) * 4 + 3],
                "keypad equal uses the HID keypad equal usage");
            True(F87MacroKeyCatalog.IsSupported("PrintScreen") &&
                F87MacroKeyCatalog.IsSupported("NumDecimal") &&
                F87MacroKeyCatalog.IsSupported("NumEqual") &&
                F87MacroKeyCatalog.IsSupported("BackslashIso"),
                "the editor catalog exposes the newly supported standard keys");
        }

        private static void WiredSingleKeyAssignmentEncodesExtendedStandardUsages()
        {
            byte[] template =
                F87ProWiredKeyAssignmentCodec.CreateFactoryBaseReport();
            byte[] f12 = F87ProWiredKeyAssignmentCodec.Apply(
                template,
                F87KeyAssignmentLayer.Key,
                49,
                new F87KeyAssignment(
                    F87KeyAssignmentKind.KeyboardKey,
                    "F12"));
            byte[] f13 = F87ProWiredKeyAssignmentCodec.Apply(
                template,
                F87KeyAssignmentLayer.Key,
                50,
                new F87KeyAssignment(
                    F87KeyAssignmentKind.KeyboardKey,
                    "F13"));
            byte[] f14 = F87ProWiredKeyAssignmentCodec.Apply(
                template,
                F87KeyAssignmentLayer.Key,
                51,
                new F87KeyAssignment(
                    F87KeyAssignmentKind.KeyboardKey,
                    "F14"));
            byte[] f24 = F87ProWiredKeyAssignmentCodec.Apply(
                template,
                F87KeyAssignmentLayer.Key,
                52,
                new F87KeyAssignment(
                    F87KeyAssignmentKind.KeyboardKey,
                    "F24"));
            byte[] kana = F87ProWiredKeyAssignmentCodec.Apply(
                template,
                F87KeyAssignmentLayer.Key,
                53,
                new F87KeyAssignment(
                    F87KeyAssignmentKind.KeyboardKey,
                    "Kana"));
            byte[] hanja = F87ProWiredKeyAssignmentCodec.Apply(
                template,
                F87KeyAssignmentLayer.Key,
                54,
                new F87KeyAssignment(
                    F87KeyAssignmentKind.KeyboardKey,
                    "Hanja"));
            Equal((byte)0x45,
                f12[8 +
                    F87ProWiredKeyAssignmentCodec.GetMatrixSlot(49) * 4 + 3],
                "F12 keeps its standard HID usage");
            Equal((byte)0x68,
                f13[8 +
                    F87ProWiredKeyAssignmentCodec.GetMatrixSlot(50) * 4 + 3],
                "F13 uses its standard HID usage");
            Equal((byte)0x69,
                f14[8 +
                    F87ProWiredKeyAssignmentCodec.GetMatrixSlot(51) * 4 + 3],
                "F14 uses the next standard HID usage");
            Equal((byte)0x73,
                f24[8 +
                    F87ProWiredKeyAssignmentCodec.GetMatrixSlot(52) * 4 + 3],
                "F24 uses the final standard HID usage");
            Equal((byte)0x88,
                kana[8 +
                    F87ProWiredKeyAssignmentCodec.GetMatrixSlot(53) * 4 + 3],
                "Kana uses the observed HID usage");
            Equal((byte)0x91,
                hanja[8 +
                    F87ProWiredKeyAssignmentCodec.GetMatrixSlot(54) * 4 + 3],
                "Hanja uses the observed HID usage");
            True(F87MacroKeyCatalog.IsSupported("F13") &&
                F87MacroKeyCatalog.IsSupported("F14") &&
                F87MacroKeyCatalog.IsSupported("F24") &&
                F87MacroKeyCatalog.IsSupported("Yen") &&
                F87MacroKeyCatalog.IsSupported("NonConvert") &&
                F87MacroKeyCatalog.IsSupported("Hangul"),
                "the editor catalog exposes extended standard keyboard keys");
        }

        private static void WiredSingleKeyAssignmentEncodesKeyboardEditingUsages()
        {
            byte[] template =
                F87ProWiredKeyAssignmentCodec.CreateFactoryBaseReport();
            string[] names =
            {
                "Execute", "Help", "Menu", "Select", "Stop", "Again",
                "Undo", "Cut", "Copy", "Paste", "Find"
            };
            byte[] usages =
            {
                0x74, 0x75, 0x76, 0x77, 0x78, 0x79,
                0x7A, 0x7B, 0x7C, 0x7D, 0x7E
            };

            for (int index = 0; index < names.Length; index++)
            {
                byte[] report = F87ProWiredKeyAssignmentCodec.Apply(
                    template,
                    F87KeyAssignmentLayer.Key,
                    50 + index,
                    new F87KeyAssignment(
                        F87KeyAssignmentKind.KeyboardKey,
                        names[index]));
                int offset = 8 +
                    F87ProWiredKeyAssignmentCodec.GetMatrixSlot(50 + index) * 4;

                Equal((byte)0x00, report[offset],
                    names[index] + " encodes as a keyboard usage");
                Equal((byte)0x00, report[offset + 1],
                    names[index] + " leaves modifiers clear");
                Equal((byte)0x00, report[offset + 2],
                    names[index] + " leaves the secondary usage clear");
                Equal(usages[index], report[offset + 3],
                    names[index] + " uses the expected HID usage");
                True(F87MacroKeyCatalog.IsSupported(names[index]),
                    names[index] + " is available in the key-name catalog");
            }
        }

        private static void WiredSingleKeyAssignmentEncodesMouseAndMedia()
        {
            byte[] template =
                F87ProWiredKeyAssignmentCodec.CreateFactoryBaseReport();
            byte[] mouse = F87ProWiredKeyAssignmentCodec.Apply(
                template,
                F87KeyAssignmentLayer.Key,
                50,
                new F87KeyAssignment(
                    F87KeyAssignmentKind.MouseButton,
                    "Left"));
            byte[] media = F87ProWiredKeyAssignmentCodec.Apply(
                template,
                F87KeyAssignmentLayer.Key,
                51,
                new F87KeyAssignment(
                    F87KeyAssignmentKind.Media,
                    "PlayPause"));
            int mouseOffset =
                8 + F87ProWiredKeyAssignmentCodec.GetMatrixSlot(50) * 4;
            int mediaOffset =
                8 + F87ProWiredKeyAssignmentCodec.GetMatrixSlot(51) * 4;
            Equal((byte)0x01, mouse[mouseOffset],
                "mouse assignments use the observed mouse value type");
            Equal((byte)0x01, mouse[mouseOffset + 1],
                "left mouse assignments use button one");
            Equal((byte)0x02, media[mediaOffset],
                "media assignments use the observed media value type");
            Equal((byte)0x00, media[mediaOffset + 1],
                "media assignments keep the reserved byte zero");
            Equal((byte)0xCD, media[mediaOffset + 3],
                "play/pause uses the observed consumer usage");
            True(F87ProWiredKeyAssignmentCodec.CanApply(
                    50,
                    new F87KeyAssignment(
                        F87KeyAssignmentKind.MouseButton,
                        "WheelDown")) &&
                F87ProWiredKeyAssignmentCodec.CanApply(
                    51,
                    new F87KeyAssignment(
                        F87KeyAssignmentKind.Media,
                        "BrowserRefresh")) &&
                !F87ProWiredKeyAssignmentCodec.CanApply(
                    52,
                    new F87KeyAssignment(
                        F87KeyAssignmentKind.Media,
                        "UnknownMedia")),
                "only observed mouse and media names are writable");
        }

        private static void WiredSingleKeyAssignmentEncodesObservedChords()
        {
            byte[] template =
                F87ProWiredKeyAssignmentCodec.CreateFactoryBaseReport();
            byte[] modifierChord = F87ProWiredKeyAssignmentCodec.Apply(
                template,
                F87KeyAssignmentLayer.Key,
                50,
                new F87KeyAssignment(
                    F87KeyAssignmentKind.Chord,
                    "Ctrl+Shift+A"));
            byte[] twoKeyChord = F87ProWiredKeyAssignmentCodec.Apply(
                template,
                F87KeyAssignmentLayer.Key,
                51,
                new F87KeyAssignment(
                    F87KeyAssignmentKind.Chord,
                    "Ctrl+A+B"));
            int firstOffset =
                8 + F87ProWiredKeyAssignmentCodec.GetMatrixSlot(50) * 4;
            int secondOffset =
                8 + F87ProWiredKeyAssignmentCodec.GetMatrixSlot(51) * 4;
            Equal((byte)0x00, modifierChord[firstOffset],
                "keyboard chords use the observed keyboard value type");
            Equal((byte)0x03, modifierChord[firstOffset + 1],
                "Ctrl+Shift uses the observed modifier mask");
            Equal((byte)0x00, modifierChord[firstOffset + 2],
                "a one-key chord keeps the second usage empty");
            Equal((byte)0x04, modifierChord[firstOffset + 3],
                "Ctrl+Shift+A carries the A usage");
            Equal((byte)0x01, twoKeyChord[secondOffset + 1],
                "Ctrl+A+B carries the Ctrl modifier");
            Equal((byte)0x05, twoKeyChord[secondOffset + 2],
                "the second ordinary chord key is preserved in the matrix order");
            Equal((byte)0x04, twoKeyChord[secondOffset + 3],
                "the first ordinary chord key is preserved in the matrix order");
            byte[] windowsChord = F87ProWiredKeyAssignmentCodec.Apply(
                template,
                F87KeyAssignmentLayer.Key,
                52,
                new F87KeyAssignment(
                    F87KeyAssignmentKind.Chord,
                    "LWin+RWin+A"));
            int windowsOffset =
                8 + F87ProWiredKeyAssignmentCodec.GetMatrixSlot(52) * 4;
            Equal((byte)0x88, windowsChord[windowsOffset + 1],
                "observed left and right Windows modifiers use their HID mask bits");
            Equal((byte)0x04, windowsChord[windowsOffset + 3],
                "Windows modifier chords preserve the ordinary key usage");
        }

        private static void WiredSingleKeyAssignmentEncodesObservedBuiltins()
        {
            byte[] template =
                F87ProWiredKeyAssignmentCodec.CreateFactoryBaseReport();
            byte[] lockWin = F87ProWiredKeyAssignmentCodec.Apply(
                template,
                F87KeyAssignmentLayer.Key,
                50,
                new F87KeyAssignment(
                    F87KeyAssignmentKind.Builtin,
                    "LockWin"));
            byte[] wireless = F87ProWiredKeyAssignmentCodec.Apply(
                template,
                F87KeyAssignmentLayer.Key,
                51,
                new F87KeyAssignment(
                    F87KeyAssignmentKind.Builtin,
                    "Wireless24G"));
            byte[] windows = F87ProWiredKeyAssignmentCodec.Apply(
                template,
                F87KeyAssignmentLayer.Key,
                52,
                new F87KeyAssignment(
                    F87KeyAssignmentKind.Builtin,
                    "WindowsMode"));
            int lockWinOffset =
                8 + F87ProWiredKeyAssignmentCodec.GetMatrixSlot(50) * 4;
            int wirelessOffset =
                8 + F87ProWiredKeyAssignmentCodec.GetMatrixSlot(51) * 4;
            int windowsOffset =
                8 + F87ProWiredKeyAssignmentCodec.GetMatrixSlot(52) * 4;
            Equal((byte)0x07, lockWin[lockWinOffset],
                "observed built-ins use the matrix built-in type");
            Equal((byte)0x00, lockWin[lockWinOffset + 1],
                "observed built-ins keep the first reserved field zero");
            Equal((byte)0x00, lockWin[lockWinOffset + 2],
                "observed built-ins keep the second reserved field zero");
            Equal((byte)0x01, lockWin[lockWinOffset + 3],
                "LockWin uses the observed feature number");
            Equal((byte)0x08, wireless[wirelessOffset + 3],
                "Wireless24G uses the observed feature number");
            Equal((byte)0x18, windows[windowsOffset + 3],
                "WindowsMode uses the observed feature number");
        }

        private static HidEndpoint CreateWiredEndpoint()
        {
            return new HidEndpoint(
                "f87-wired-feature-test-" + Guid.NewGuid().ToString("N"),
                0x258A,
                0x010C,
                0xFF00,
                0x0001,
                0,
                0,
                F87ProWiredFeatureCodec.FullRequestLength);
        }

        private static byte[] CreateFingerprint()
        {
            return new byte[] { 0x03, 0x00, 0x00, 0x00, 0x01, 0x0B };
        }

        private static byte[] CreateSignedBlock(
            int length,
            int signatureOffset,
            bool matrix,
            byte firstByte = 0,
            bool signed = true)
        {
            byte[] data = new byte[length];
            data[0] = firstByte;
            if (signed)
            {
                if (matrix)
                {
                    data[signatureOffset] = 0;
                    data[signatureOffset + 1] = 0;
                    data[signatureOffset + 2] = 0x5A;
                    data[signatureOffset + 3] = 0xA5;
                }
                else
                {
                    data[signatureOffset] = 0x5A;
                    data[signatureOffset + 1] = 0xA5;
                }
            }
            return data;
        }

        private static void True(bool condition, string message)
        {
            _assertions++;
            if (!condition)
            {
                throw new InvalidOperationException("Assertion failed: " + message);
            }
        }

        private static bool ArraysEqual(byte[] left, byte[] right)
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

        private static string ToHex(byte[] bytes)
        {
            return BitConverter.ToString(bytes).Replace("-", String.Empty);
        }

        private static void Equal<T>(T expected, T actual, string message)
        {
            _assertions++;
            if (!Object.Equals(expected, actual))
            {
                throw new InvalidOperationException(
                    "Assertion failed: " + message +
                    "; expected " + expected + ", actual " + actual);
            }
        }

        private static void Throws<TException>(Action action, string message)
            where TException : Exception
        {
            _assertions++;
            try
            {
                action();
            }
            catch (TException)
            {
                return;
            }
            throw new InvalidOperationException(
                "Assertion failed: " + message +
                "; expected " + typeof(TException).Name);
        }

        private sealed class FakeFeatureTransport : IHidFeatureReportTransport
        {
            private readonly Dictionary<string, byte[]> _replies =
                new Dictionary<string, byte[]>(StringComparer.Ordinal);
            private byte[] _pendingReply;

            public readonly List<byte[]> Requests = new List<byte[]>();
            public bool CorruptNextReplyCommand;
            public CancellationTokenSource CancelAfterSet;
            public CancellationTokenSource CancelAfterGet;
            public TimeSpan GetDelay;
            public byte[] MatrixPayload;
            public bool CorruptNextMatrixReadback;
            private int _matrixReadCount;
            public int SetCount;
            public int GetCount;
            public int WriteCount;

            public void Add(
                F87ProWiredFeatureCommand command,
                byte sub,
                byte[] payload)
            {
                _replies[Key(command, sub)] =
                    CreateReply(command, sub, payload);
            }

            public Task<byte[]> GetFeatureReportAsync(
                HidEndpoint endpoint,
                byte reportId,
                TimeSpan timeout,
                CancellationToken cancellationToken)
            {
                GetCount++;
                if (cancellationToken.IsCancellationRequested)
                {
                    return Task.FromCanceled<byte[]>(cancellationToken);
                }
                if (reportId != F87ProWiredFeatureCodec.ReportId ||
                    _pendingReply == null)
                {
                    return Task.FromException<byte[]>(
                        new InvalidDataException("Unexpected feature read."));
                }

                if (GetDelay > TimeSpan.Zero)
                {
                    if (GetDelay > timeout)
                    {
                        return Task.FromException<byte[]>(
                            new TimeoutException(
                                "The fake feature read exceeded its deadline."));
                    }
                    Task.Delay(GetDelay).GetAwaiter().GetResult();
                }
                byte[] result = (byte[])_pendingReply.Clone();
                _pendingReply = null;
                if (CancelAfterGet != null)
                {
                    CancelAfterGet.Cancel();
                }
                return Task.FromResult(result);
            }

            public Task SetFeatureReportAsync(
                HidEndpoint endpoint,
                byte[] report,
                TimeSpan timeout,
                CancellationToken cancellationToken)
            {
                SetCount++;
                if (cancellationToken.IsCancellationRequested)
                {
                    return Task.FromCanceled(cancellationToken);
                }
                if (report == null ||
                    report.Length != F87ProWiredFeatureCodec.FullRequestLength ||
                    report[0] != F87ProWiredFeatureCodec.ReportId)
                {
                    return Task.FromException(
                        new InvalidDataException("Invalid feature request."));
                }

                byte[] body = new byte[F87ProWiredFeatureCodec.RequestBodyLength];
                Buffer.BlockCopy(report, 1, body, 0, body.Length);
                F87ProWiredFeatureCommand command =
                    (F87ProWiredFeatureCommand)body[0];
                byte sub = body[1];
                if (command == F87ProWiredFeatureCommand.SetMatrix)
                {
                    if (body[2] != 0 ||
                        body[3] != 1 ||
                        body[4] != 0 ||
                        body[5] != 0 ||
                        body[6] != 2 ||
                        sub != 0)
                    {
                        return Task.FromException(new InvalidDataException(
                            "Unexpected AULA keybind SET_REPORT header."));
                    }

                    Requests.Add((byte[])report.Clone());
                    if (MatrixPayload != null)
                    {
                        Buffer.BlockCopy(
                            body,
                            7,
                            MatrixPayload,
                            0,
                            F87ProWiredFeatureCodec.MatrixLength);
                    }
                    WriteCount++;
                    return Task.FromResult(0);
                }

                int totalLength = PayloadLength(command);
                byte[] frame = F87ProWiredFeatureCodec.CreateReadFrame(
                    command,
                    sub,
                    totalLength,
                    0);
                if (!BytesEqual(body, frame))
                {
                    return Task.FromException(
                        new InvalidDataException("Unexpected read frame."));
                }

                Requests.Add((byte[])report.Clone());
                byte[] reply;
                if (command == F87ProWiredFeatureCommand.GetMatrix &&
                    MatrixPayload != null)
                {
                    _matrixReadCount++;
                    reply = CreateReply(command, sub, MatrixPayload);
                    if (CorruptNextMatrixReadback &&
                        _matrixReadCount >= 2)
                    {
                        CorruptNextMatrixReadback = false;
                        reply[8 +
                            F87ProWiredKeyAssignmentCodec.GetMatrixSlot(50) * 4 +
                            3] ^= 0x01;
                    }
                }
                else if (!_replies.TryGetValue(Key(command, sub), out reply))
                {
                    return Task.FromException(
                        new InvalidDataException("No fixture for the requested command."));
                }

                _pendingReply = (byte[])reply.Clone();
                if (CorruptNextReplyCommand)
                {
                    CorruptNextReplyCommand = false;
                    _pendingReply[1] ^= 0x01;
                }
                if (CancelAfterSet != null)
                {
                    CancelAfterSet.Cancel();
                }
                return Task.FromResult(0);
            }

            private static byte[] CreateReply(
                F87ProWiredFeatureCommand command,
                byte sub,
                byte[] payload)
            {
                byte[] frame = new byte[F87ProWiredFeatureCodec.FullRequestLength];
                frame[0] = F87ProWiredFeatureCodec.ReportId;
                frame[1] = (byte)command;
                frame[2] = sub;
                frame[3] = 0;
                frame[4] = 1;
                frame[5] = 0;
                frame[6] = (byte)payload.Length;
                frame[7] = (byte)(payload.Length >> 8);
                Buffer.BlockCopy(payload, 0, frame, 8, payload.Length);
                return frame;
            }

            private static int PayloadLength(F87ProWiredFeatureCommand command)
            {
                switch (command)
                {
                    case F87ProWiredFeatureCommand.GetFingerprint:
                        return F87ProWiredFeatureCodec.FingerprintLength;
                    case F87ProWiredFeatureCommand.GetLed:
                        return F87ProWiredFeatureCodec.LedLength;
                    case F87ProWiredFeatureCommand.GetRgb:
                        return F87ProWiredFeatureCodec.RgbLength;
                    case F87ProWiredFeatureCommand.GetMatrix:
                        return F87ProWiredFeatureCodec.MatrixLength;
                    default:
                        throw new InvalidDataException("Unexpected command.");
                }
            }

            private static string Key(F87ProWiredFeatureCommand command, byte sub)
            {
                return ((byte)command).ToString("X2") + ":" + sub.ToString("X2");
            }

            private static bool BytesEqual(byte[] left, byte[] right)
            {
                if (left.Length != right.Length)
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
}
