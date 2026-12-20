using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using PulseDrive.Core.Devices.Aula;
using PulseDrive.Core.Protocols.Aula;
using PulseDrive.Core.Profiles;
using PulseDrive.Core.Transport;

namespace PulseDrive.Core.Tests
{
    internal static class F87ProWiredKeyAssignmentServiceTests
    {
        private static int _assertions;

        public static int Run()
        {
            _assertions = 0;
            LegacyEntryUsesVerifiedTransaction();
            InvalidIdentityAndBaselineStopBeforeMatrixWrite();
            LiveMatrixBaselinePreservesUneditedSlots();
            SelectedApplyOnlyWritesSelectedKeys();
            SelectedApplyRejectsInvalidTargetsBeforeHid();
            SelectedApplySkipsNoOpAssignments();
            ExpiredDeadlineBeforeWriteDoesNotRollback();
            SuccessfulWriteIsReadBack();
            BackupFailureStopsBeforeWrite();
            ModifierKeysPassThroughVerifiedTransaction();
            UnconfirmedAssignmentsAreRejectedBeforeHid();
            ReadbackFailureRestoresOriginalMatrix();
            AmbiguousWriteFailureRestoresOriginalMatrix();
            FailedRollbackReportsUnknownState();
            CancellationRestoresBeforePropagating();
            Fn1TransactionsPreserveAndRecoverBothLayers();
            return _assertions;
        }

        private static void Fn1TransactionsPreserveAndRecoverBothLayers()
        {
            for (int fault = 0; fault < 4; fault++)
            {
                byte[] key = CreateMatrix();
                key[109] = 0xD3;
                byte[] fn1 = CreateMatrix();
                fn1[113] = 0xE7;
                FakeFeatureTransport transport = new FakeFeatureTransport(key)
                {
                    Fn1Matrix = (byte[])fn1.Clone(),
                    FailMatrixReadAfterWrite = fault == 1 || fault == 2,
                    FailRollbackWrite = fault == 2,
                    MutateKeyOnFn1Write = fault == 3
                };
                string directory = CreateTempDirectory();
                try
                {
                    F87KeyAssignmentDraft draft = F87KeyAssignmentDraft.CreateOfficialBaseline();
                    draft.Set(F87KeyAssignmentLayer.Fn1, 50,
                        new F87KeyAssignment(F87KeyAssignmentKind.KeyboardKey, "B"));
                    Action apply = delegate
                    {
                        CreateService(transport, directory).ApplySelectedDraftWithReadbackAsync(
                            CreateEndpoint(), draft, F87KeyAssignmentLayer.Fn1, new[] { 50 },
                            TimeSpan.FromSeconds(3), CancellationToken.None).GetAwaiter().GetResult();
                    };
                    if (fault == 0)
                    {
                        apply();
                        True(ArraysEqual(key, transport.Matrix), "FN1 success preserves unknown KEY bytes");
                        Equal(5, transport.FeatureReadCount, "FN1 verifies both live layers");
                        True(!ArraysEqual(fn1, transport.Fn1Matrix), "FN1 selected assignment reaches its own layer");
                        Equal(fn1[113], transport.Fn1Matrix[113], "FN1 preserves unselected unknown bytes");
                    }
                    else
                    {
                        F87ProWiredKeyAssignmentException error =
                            Throws<F87ProWiredKeyAssignmentException>(apply, "FN1 fault enters recovery");
                        if (fault == 2)
                        {
                            True(error.DeviceStateUnknown, "failed FN1 rollback retains lockout");
                            int reads = transport.FeatureReadCount;
                            Throws<F87ProWiredKeyAssignmentException>(apply, "another instance respects FN1 lockout");
                            Equal(reads, transport.FeatureReadCount, "FN1 lockout occurs before HID");
                            string preserved = null;
                            foreach (string line in File.ReadAllLines(error.RecoveryRequiredPath))
                                if (line.StartsWith("PreservedMatrix=", StringComparison.Ordinal))
                                    preserved = line.Substring("PreservedMatrix=".Length);
                            True(preserved != null, "FN1 journal includes durable KEY baseline");
                            byte[] saved = File.ReadAllBytes(preserved);
                            byte[] corrupt = (byte[])saved.Clone();
                            corrupt[109] ^= 1;
                            File.WriteAllBytes(preserved, corrupt);
                            Throws<InvalidDataException>(delegate
                            {
                                CreateService(transport, directory).RecoverInterruptedApplyAsync(
                                    CreateEndpoint(), TimeSpan.FromSeconds(3), CancellationToken.None)
                                    .GetAwaiter().GetResult();
                            }, "tampered preservation backup blocks recovery");
                            Equal(reads, transport.FeatureReadCount, "tampered backup fails before HID");
                            File.WriteAllBytes(preserved, saved);
                            transport.FailRollbackWrite = false;
                            F87RecoveryService recovery = new F87RecoveryService(transport, directory, directory);
                            True(recovery.Inspect(CreateEndpoint()) == F87RecoveryKind.Keys, "detect FN1 journal");
                            recovery.RecoverAsync(
                                CreateEndpoint(), F87RecoveryKind.Keys, TimeSpan.FromSeconds(3), CancellationToken.None)
                                .GetAwaiter().GetResult();
                            True(!File.Exists(error.RecoveryRequiredPath), "verified FN1 recovery clears marker");
                        }
                        else True(error.RollbackComplete, "FN1 failure restores both layers");
                        True(ArraysEqual(key, transport.Matrix), "FN1 recovery preserves original KEY");
                        True(ArraysEqual(fn1, transport.Fn1Matrix), "FN1 recovery restores original FN1");
                    }
                }
                finally { DeleteDirectory(directory); }
            }
        }

        private static void LegacyEntryUsesVerifiedTransaction()
        {
            byte[] original = CreateMatrix();
            FakeFeatureTransport transport =
                new FakeFeatureTransport(original);
            string directory = CreateTempDirectory();
            try
            {
                F87ProWiredKeyAssignmentResult result =
                    CreateService(transport, directory)
                        .ApplyDraftAsync(
                            CreateEndpoint(),
                            CreateDraft(),
                            TimeSpan.FromSeconds(3),
                            CancellationToken.None)
                        .GetAwaiter()
                        .GetResult();

                True(result.ReadbackVerified,
                    "the compatibility entry point requires exact matrix readback");
                True(!result.UsedLocalMirror,
                    "the compatibility entry point uses a live matrix baseline");
                Equal(1, transport.MatrixWriteCount,
                    "the compatibility entry point sends one verified matrix write");
                Equal(3, transport.FeatureReadCount,
                    "the compatibility entry point reads identity, baseline, and readback");
                Equal("S82:1,G82,S83:0,G83,S03:0,S83:0,G83",
                    String.Join(",", transport.Operations),
                    "KEY follows identity, baseline, matrix write, readback without reset/commit");
            }
            finally
            {
                DeleteDirectory(directory);
            }
        }

        private static void InvalidIdentityAndBaselineStopBeforeMatrixWrite()
        {
            for (int fault = 0; fault < 3; fault++)
            {
                FakeFeatureTransport transport = new FakeFeatureTransport(CreateMatrix())
                {
                    InvalidIdentity = fault == 0,
                    TruncateBaseline = fault == 1,
                    WrongBaselineLayer = fault == 2
                };
                string directory = CreateTempDirectory();
                try
                {
                    F87ProWiredKeyAssignmentException error =
                        Throws<F87ProWiredKeyAssignmentException>(
                            delegate
                            {
                                CreateService(transport, directory)
                                    .ApplyDraftAsync(CreateEndpoint(), CreateDraft(),
                                        TimeSpan.FromSeconds(3), CancellationToken.None)
                                    .GetAwaiter().GetResult();
                            }, "identity, length, and echoed layer errors stop an apply");
                    Equal(0, transport.MatrixWriteCount,
                        "invalid identity/baseline never sends a matrix write");
                    True(!error.RollbackAttempted && !error.DeviceStateUnknown,
                        "pre-write validation errors do not attempt rollback");
                    Equal(fault == 0 ? 1 : 2, transport.FeatureReadCount,
                        "an invalid reply stops at the failing read");
                }
                finally { DeleteDirectory(directory); }
            }
        }

        private static void LiveMatrixBaselinePreservesUneditedSlots()
        {
            byte[] original = CreateMatrix();
            int untouchedOffset =
                F87ProWiredKeyAssignmentCodec.GetMatrixSlot(49) * 4;
            original[untouchedOffset] = 0x81;
            original[untouchedOffset + 1] = 0x27;
            original[untouchedOffset + 2] = 0x49;
            original[untouchedOffset + 3] = 0x63;
            FakeFeatureTransport transport =
                new FakeFeatureTransport(original);
            string directory = CreateTempDirectory();
            try
            {
                F87ProWiredKeyAssignmentResult result =
                    CreateService(transport, directory)
                        .ApplyDraftWithReadbackAsync(
                            CreateEndpoint(),
                            CreateDraft(),
                            TimeSpan.FromSeconds(3),
                            CancellationToken.None)
                        .GetAwaiter()
                        .GetResult();

                True(result.ReadbackVerified,
                    "the live baseline is read back after the edit");
                for (int index = 0; index < 4; index++)
                {
                    Equal(original[untouchedOffset + index],
                        transport.Matrix[untouchedOffset + index],
                        "unedited live matrix bytes are preserved");
                }
            }
            finally
            {
                DeleteDirectory(directory);
            }
        }

        private static void SelectedApplyOnlyWritesSelectedKeys()
        {
            byte[] original = CreateMatrix();
            int unselectedOffset =
                F87ProWiredKeyAssignmentCodec.GetMatrixSlot(51) * 4;
            int thirdSelectedOffset =
                F87ProWiredKeyAssignmentCodec.GetMatrixSlot(53) * 4;
            original[unselectedOffset] = 0x81;
            original[unselectedOffset + 1] = 0x27;
            original[unselectedOffset + 2] = 0x49;
            original[unselectedOffset + 3] = 0x63;
            original[thirdSelectedOffset] = 0x11;
            original[thirdSelectedOffset + 1] = 0x22;
            original[thirdSelectedOffset + 2] = 0x33;
            original[thirdSelectedOffset + 3] = 0x44;
            FakeFeatureTransport transport =
                new FakeFeatureTransport(original);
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
                    F87KeyAssignmentKind.Macro,
                    "UnselectedMacro"));
            draft.Set(
                F87KeyAssignmentLayer.Key,
                52,
                new F87KeyAssignment(
                    F87KeyAssignmentKind.KeyboardKey,
                    "D"));
            draft.Set(
                F87KeyAssignmentLayer.Key,
                53,
                new F87KeyAssignment(
                    F87KeyAssignmentKind.KeyboardKey,
                    "E"));
            string directory = CreateTempDirectory();
            try
            {
                F87ProWiredKeyAssignmentResult result =
                    CreateService(transport, directory)
                        .ApplySelectedDraftWithReadbackAsync(
                            CreateEndpoint(),
                            draft,
                            F87KeyAssignmentLayer.Key,
                            new int[] { 50, 52, 53 },
                            TimeSpan.FromSeconds(3),
                            CancellationToken.None)
                        .GetAwaiter()
                        .GetResult();

                int firstSelectedOffset =
                    F87ProWiredKeyAssignmentCodec.GetMatrixSlot(50) * 4;
                int secondSelectedOffset =
                    F87ProWiredKeyAssignmentCodec.GetMatrixSlot(52) * 4;
                F87ProWiredKeyAssignmentService.ValidateSelectedDraft(
                    draft,
                    F87KeyAssignmentLayer.Key,
                    new int[] { 53 });
                True(result.ReadbackVerified,
                    "selected-key writes require exact live-matrix readback");
                Equal(3, result.AppliedKeyCount,
                    "only selected, changed assignments are counted");
                Equal((byte)0x05, transport.Matrix[firstSelectedOffset + 3],
                    "the first selected key receives its draft assignment");
                Equal((byte)0x07, transport.Matrix[secondSelectedOffset + 3],
                    "the second selected key receives its draft assignment");
                Equal((byte)0x08, transport.Matrix[thirdSelectedOffset + 3],
                    "the third selected key replaces its unknown live value");
                for (int index = 0; index < 4; index++)
                {
                    Equal(original[unselectedOffset + index],
                        transport.Matrix[unselectedOffset + index],
                        "an unselected live slot is preserved even when its draft mapping is unsupported");
                    if (index < 3)
                        Equal((byte)0, transport.Matrix[thirdSelectedOffset + index],
                            "a selected ordinary key clears the previous type and parameters");
                }
                Equal(1, transport.MatrixWriteCount,
                    "the selected batch uses one candidate matrix write");
            }
            finally
            {
                DeleteDirectory(directory);
            }
        }

        private static void SelectedApplyRejectsInvalidTargetsBeforeHid()
        {
            F87KeyAssignmentDraft draft = CreateDraft();
            string directory = CreateTempDirectory();
            try
            {
                FakeFeatureTransport duplicateTransport =
                    new FakeFeatureTransport(CreateMatrix());
                Throws<ArgumentException>(
                    delegate
                    {
                        CreateService(duplicateTransport, directory)
                            .ApplySelectedDraftWithReadbackAsync(
                                CreateEndpoint(),
                                draft,
                                F87KeyAssignmentLayer.Key,
                                new int[] { 50, 50 },
                                TimeSpan.FromSeconds(3),
                                CancellationToken.None)
                            .GetAwaiter()
                            .GetResult();
                    },
                    "duplicate selected keys are rejected");
                Equal(0, duplicateTransport.FeatureReadCount,
                    "duplicate keys are rejected before HID reads");
                Equal(0, duplicateTransport.MatrixWriteCount,
                    "duplicate keys are rejected before HID writes");

                FakeFeatureTransport lockedKeyTransport =
                    new FakeFeatureTransport(CreateMatrix());
                Throws<NotSupportedException>(
                    delegate
                    {
                        CreateService(lockedKeyTransport, directory)
                            .ApplySelectedDraftWithReadbackAsync(
                                CreateEndpoint(),
                                draft,
                                F87KeyAssignmentLayer.Key,
                                new int[] { 2 },
                                TimeSpan.FromSeconds(3),
                                CancellationToken.None)
                            .GetAwaiter()
                            .GetResult();
                    },
                    "a layout-locked key cannot be sent in a selected batch");
                Equal(0, lockedKeyTransport.FeatureReadCount,
                    "locked keys are rejected before HID reads");
                Equal(0, lockedKeyTransport.MatrixWriteCount,
                    "locked keys are rejected before HID writes");

                F87KeyAssignmentDraft macroDraft =
                    F87KeyAssignmentDraft.CreateOfficialBaseline();
                macroDraft.Set(
                    F87KeyAssignmentLayer.Key,
                    50,
                    new F87KeyAssignment(
                        F87KeyAssignmentKind.Macro,
                        "UnsupportedDeviceMacro"));
                FakeFeatureTransport macroTransport =
                    new FakeFeatureTransport(CreateMatrix());
                Throws<NotSupportedException>(
                    delegate
                    {
                        CreateService(macroTransport, directory)
                            .ApplySelectedDraftWithReadbackAsync(
                                CreateEndpoint(),
                                macroDraft,
                                F87KeyAssignmentLayer.Key,
                                new int[] { 50 },
                                TimeSpan.FromSeconds(3),
                                CancellationToken.None)
                            .GetAwaiter()
                            .GetResult();
                    },
                    "an unsupported selected macro mapping is rejected before HID access");
                Equal(0, macroTransport.FeatureReadCount,
                    "unsupported selected mappings are rejected before HID reads");
                Equal(0, macroTransport.MatrixWriteCount,
                    "unsupported selected mappings are rejected before HID writes");
            }
            finally
            {
                DeleteDirectory(directory);
            }
        }

        private static void SelectedApplySkipsNoOpAssignments()
        {
            byte[] original = CreateMatrix();
            int slotOffset =
                F87ProWiredKeyAssignmentCodec.GetMatrixSlot(50) * 4;
            original[slotOffset] = 0;
            original[slotOffset + 1] = 0;
            original[slotOffset + 2] = 0;
            original[slotOffset + 3] = 0x05;
            FakeFeatureTransport transport =
                new FakeFeatureTransport(original);
            F87KeyAssignmentDraft draft =
                F87KeyAssignmentDraft.CreateOfficialBaseline();
            draft.Set(
                F87KeyAssignmentLayer.Key,
                50,
                new F87KeyAssignment(
                    F87KeyAssignmentKind.KeyboardKey,
                    "B"));
            string directory = CreateTempDirectory();
            try
            {
                F87ProWiredKeyAssignmentException error =
                    Throws<F87ProWiredKeyAssignmentException>(
                        delegate
                        {
                            CreateService(transport, directory)
                                .ApplySelectedDraftWithReadbackAsync(
                                    CreateEndpoint(),
                                    draft,
                                    F87KeyAssignmentLayer.Key,
                                    new int[] { 50 },
                                    TimeSpan.FromSeconds(3),
                                    CancellationToken.None)
                                .GetAwaiter()
                                .GetResult();
                        },
                        "a selected mapping already present in the live matrix is not rewritten");

                True(!error.RollbackAttempted &&
                    !error.DeviceStateUnknown,
                    "a no-op is rejected before any device write");
                Equal(0, transport.MatrixWriteCount,
                    "a no-op selected mapping sends no matrix write");
                True(ArraysEqual(original, transport.Matrix),
                    "a no-op selected mapping leaves the live matrix unchanged");
            }
            finally
            {
                DeleteDirectory(directory);
            }
        }

        private static void ExpiredDeadlineBeforeWriteDoesNotRollback()
        {
            byte[] original = CreateMatrix();
            FakeFeatureTransport transport =
                new FakeFeatureTransport(original)
                {
                    DelayOnInitialMatrixRead =
                        TimeSpan.FromMilliseconds(250)
                };
            string directory = CreateTempDirectory();
            try
            {
                F87ProWiredKeyAssignmentException error =
                    Throws<F87ProWiredKeyAssignmentException>(
                        delegate
                        {
                            Apply(
                                transport,
                                directory,
                                TimeSpan.FromMilliseconds(300),
                                CancellationToken.None);
                        },
                        "an expired write deadline is reported before dispatch");

                True(!error.RollbackAttempted &&
                    !error.DeviceStateUnknown,
                    "an undispatched write does not trigger a rollback");
                Equal(0, transport.MatrixWriteCount,
                    "an expired pre-dispatch deadline sends no SetMatrix frame");
                True(ArraysEqual(original, transport.Matrix),
                    "an expired pre-dispatch deadline leaves the matrix unchanged");
            }
            finally
            {
                DeleteDirectory(directory);
            }
        }

        private static void ModifierKeysPassThroughVerifiedTransaction()
        {
            byte[] original = CreateMatrix();
            FakeFeatureTransport transport =
                new FakeFeatureTransport(original);
            string directory = CreateTempDirectory();
            try
            {
                F87KeyAssignmentDraft draft = CreateDraft();
                draft.Set(
                    F87KeyAssignmentLayer.Key,
                    50,
                    new F87KeyAssignment(
                        F87KeyAssignmentKind.KeyboardKey,
                        "LCtrl"));
                draft.Set(
                    F87KeyAssignmentLayer.Key,
                    51,
                    new F87KeyAssignment(
                        F87KeyAssignmentKind.KeyboardKey,
                        "LShift"));
                draft.Set(
                    F87KeyAssignmentLayer.Key,
                    52,
                    new F87KeyAssignment(
                        F87KeyAssignmentKind.KeyboardKey,
                        "LWin"));
                draft.Set(
                    F87KeyAssignmentLayer.Key,
                    53,
                    new F87KeyAssignment(
                        F87KeyAssignmentKind.KeyboardKey,
                        "RCtrl"));
                draft.Set(
                    F87KeyAssignmentLayer.Key,
                    54,
                    new F87KeyAssignment(
                        F87KeyAssignmentKind.KeyboardKey,
                        "RShift"));
                draft.Set(
                    F87KeyAssignmentLayer.Key,
                    55,
                    new F87KeyAssignment(
                        F87KeyAssignmentKind.KeyboardKey,
                        "RAlt"));
                draft.Set(
                    F87KeyAssignmentLayer.Key,
                    56,
                    new F87KeyAssignment(
                        F87KeyAssignmentKind.KeyboardKey,
                        "RWin"));
                F87ProWiredKeyAssignmentResult result =
                    CreateService(transport, directory)
                        .ApplyDraftWithReadbackAsync(
                            CreateEndpoint(),
                            draft,
                            TimeSpan.FromSeconds(3),
                            CancellationToken.None)
                        .GetAwaiter()
                        .GetResult();
                int offset =
                    F87ProWiredKeyAssignmentCodec.GetMatrixSlot(50) * 4;
                int leftShiftOffset =
                    F87ProWiredKeyAssignmentCodec.GetMatrixSlot(51) * 4;
                int leftWinOffset =
                    F87ProWiredKeyAssignmentCodec.GetMatrixSlot(52) * 4;
                int rightControlOffset =
                    F87ProWiredKeyAssignmentCodec.GetMatrixSlot(53) * 4;
                int rightShiftOffset =
                    F87ProWiredKeyAssignmentCodec.GetMatrixSlot(54) * 4;
                int rightAltOffset =
                    F87ProWiredKeyAssignmentCodec.GetMatrixSlot(55) * 4;
                int rightWinOffset =
                    F87ProWiredKeyAssignmentCodec.GetMatrixSlot(56) * 4;

                True(result.ReadbackVerified,
                    "official modifier assignments use the exact readback transaction");
                Equal((byte)0x01, transport.Matrix[offset + 1],
                    "left Ctrl uses the official modifier mask");
                Equal((byte)0x02, transport.Matrix[leftShiftOffset + 1],
                    "left Shift uses the official modifier mask");
                Equal((byte)0x08, transport.Matrix[leftWinOffset + 1],
                    "left Win uses the official modifier mask");
                Equal((byte)0x10, transport.Matrix[rightControlOffset + 1],
                    "right Ctrl uses the official modifier mask");
                Equal((byte)0x20, transport.Matrix[rightShiftOffset + 1],
                    "right Shift uses the official modifier mask");
                Equal((byte)0x40, transport.Matrix[rightAltOffset + 1],
                    "right Alt uses the official modifier mask");
                Equal((byte)0x80, transport.Matrix[rightWinOffset + 1],
                    "right Win uses the official modifier mask");
                Equal(1, transport.MatrixWriteCount,
                    "keyboard assignments use one candidate KEY write");
            }
            finally
            {
                DeleteDirectory(directory);
            }
        }

        private static void UnconfirmedAssignmentsAreRejectedBeforeHid()
        {
            string[] names =
            {
                "F24", "NumEqual",
                "Execute", "Help", "Menu", "Select", "Stop", "Again",
                "Undo", "Cut", "Copy", "Paste", "Find"
            };
            List<F87KeyAssignment> assignments = new List<F87KeyAssignment>();
            foreach (string name in names)
                assignments.Add(new F87KeyAssignment(F87KeyAssignmentKind.KeyboardKey, name));
            assignments.Add(new F87KeyAssignment(F87KeyAssignmentKind.Unassigned, null));
            assignments.Add(new F87KeyAssignment(F87KeyAssignmentKind.MouseButton, "Back"));
            assignments.Add(new F87KeyAssignment(F87KeyAssignmentKind.MouseButton, "Forward"));
            assignments.Add(new F87KeyAssignment(F87KeyAssignmentKind.Chord, "Ctrl+F24"));
            foreach (F87KeyAssignment assignment in assignments)
            {
                True(F87ProWiredKeyAssignmentCodec.CanApply(50, assignment),
                    "legacy offline encoding remains compatible for " + assignment.Value);
                True(!F87ProWiredKeyAssignmentCodec.CanWriteWithOfficialEvidence(50, assignment),
                    "offline encodability cannot authorize " + assignment.Value);
                string directory = CreateTempDirectory();
                try
                {
                    for (int entry = 0; entry < 2; entry++)
                    {
                        F87KeyAssignmentDraft draft = CreateDraft();
                        draft.Set(F87KeyAssignmentLayer.Key, 50, assignment);
                        FakeFeatureTransport transport = new FakeFeatureTransport(CreateMatrix());
                        Throws<NotSupportedException>(delegate
                        {
                            Task<F87ProWiredKeyAssignmentResult> task = entry == 0
                                ? CreateService(transport, directory).ApplyDraftAsync(
                                    CreateEndpoint(), draft, TimeSpan.FromSeconds(3), CancellationToken.None)
                                : CreateService(transport, directory).ApplySelectedDraftWithReadbackAsync(
                                    CreateEndpoint(), draft, F87KeyAssignmentLayer.Key, new[] { 50 },
                                    TimeSpan.FromSeconds(3), CancellationToken.None);
                            task.GetAwaiter().GetResult();
                        }, "both apply entries reject unconfirmed " + assignment.Value);
                        Equal(0, transport.Operations.Count,
                            "unconfirmed assignments stop before any feature call");
                        Equal(0, Directory.GetFiles(directory).Length,
                            "rejection does not create a candidate or recovery marker");
                    }
                }
                finally
                {
                    DeleteDirectory(directory);
                }
            }
        }

        private static void SuccessfulWriteIsReadBack()
        {
            byte[] original = CreateMatrix();
            FakeFeatureTransport transport =
                new FakeFeatureTransport(original);
            string directory = CreateTempDirectory();
            try
            {
                F87ProWiredKeyAssignmentResult result =
                    CreateService(transport, directory)
                        .ApplyDraftWithReadbackAsync(
                            CreateEndpoint(),
                            CreateDraft(),
                            TimeSpan.FromSeconds(3),
                            CancellationToken.None)
                        .GetAwaiter()
                        .GetResult();

                True(result.ReadbackVerified,
                    "a successful KEY write requires an exact matrix readback");
                Equal(1, transport.MatrixWriteCount,
                    "a verified KEY change sends one matrix write");
                True(!ArraysEqual(original, transport.Matrix),
                    "the fake matrix contains the requested change");
                True(File.Exists(result.OriginalMatrixPath) &&
                    ArraysEqual(original, File.ReadAllBytes(result.OriginalMatrixPath)),
                    "the exact live baseline is durably saved separately from the candidate");
                Equal(0, Directory.GetFiles(directory, "*.recovery-required.txt").Length,
                    "a verified apply clears its in-flight recovery marker");
            }
            finally
            {
                DeleteDirectory(directory);
            }
        }

        private static void BackupFailureStopsBeforeWrite()
        {
            string directory = CreateTempDirectory();
            string occupied = Path.Combine(directory, "occupied");
            File.WriteAllText(occupied, "not a directory");
            FakeFeatureTransport transport = new FakeFeatureTransport(CreateMatrix());
            try
            {
                F87ProWiredKeyAssignmentException error =
                    Throws<F87ProWiredKeyAssignmentException>(delegate
                    {
                        Apply(transport, occupied, CancellationToken.None);
                    }, "an unwritable backup location prevents an apply");
                Equal(0, transport.MatrixWriteCount, "no matrix write without recovery artifacts");
                True(!error.DeviceStateUnknown, "a backup failure leaves the device unchanged");
            }
            finally { DeleteDirectory(directory); }
        }

        private static void ReadbackFailureRestoresOriginalMatrix()
        {
            byte[] original = CreateMatrix();
            FakeFeatureTransport transport =
                new FakeFeatureTransport(original)
                {
                    FailMatrixReadAfterWrite = true,
                    ConsumeTimeoutOnMatrixReadAfterWrite = true
                };
            string directory = CreateTempDirectory();
            try
            {
                F87ProWiredKeyAssignmentException error =
                    Throws<F87ProWiredKeyAssignmentException>(
                        delegate
                        {
                            Apply(
                                transport,
                                directory,
                                TimeSpan.FromSeconds(1),
                                CancellationToken.None);
                        },
                        "a failed post-write readback is reported");

                True(error.RollbackAttempted && error.RollbackComplete,
                    "readback failure is followed by a verified rollback");
                True(!error.DeviceStateUnknown,
                    "verified rollback clears the unknown-device-state warning");
                Equal(2, transport.MatrixWriteCount,
                    "readback failure sends one candidate and one rollback");
                True(ArraysEqual(original, transport.Matrix),
                    "rollback restores the original matrix");
                True(transport.RollbackWriteTimeout > TimeSpan.FromSeconds(2.5),
                    "rollback receives a fresh deadline after the write deadline is exhausted");
            }
            finally
            {
                DeleteDirectory(directory);
            }
        }

        private static void AmbiguousWriteFailureRestoresOriginalMatrix()
        {
            byte[] original = CreateMatrix();
            FakeFeatureTransport transport =
                new FakeFeatureTransport(original)
                {
                    FailFirstWriteAfterApplying = true
                };
            string directory = CreateTempDirectory();
            try
            {
                F87ProWiredKeyAssignmentException error =
                    Throws<F87ProWiredKeyAssignmentException>(
                        delegate
                        {
                            Apply(transport, directory, CancellationToken.None);
                        },
                        "an ambiguous SetMatrix failure is reported");

                True(error.RollbackAttempted && error.RollbackComplete,
                    "an ambiguous write is followed by a verified rollback");
                Equal(2, transport.MatrixWriteCount,
                    "an ambiguous write failure sends a rollback frame");
                True(ArraysEqual(original, transport.Matrix),
                    "the original matrix is restored after an ambiguous write");
            }
            finally
            {
                DeleteDirectory(directory);
            }
        }

        private static void FailedRollbackReportsUnknownState()
        {
            byte[] original = CreateMatrix();
            FakeFeatureTransport transport =
                new FakeFeatureTransport(original)
                {
                    FailMatrixReadAfterWrite = true,
                    FailRollbackWrite = true
                };
            string directory = CreateTempDirectory();
            try
            {
                F87ProWiredKeyAssignmentException error =
                    Throws<F87ProWiredKeyAssignmentException>(
                        delegate
                        {
                            Apply(transport, directory, CancellationToken.None);
                        },
                        "an unverified rollback is reported");

                True(error.RollbackAttempted && !error.RollbackComplete,
                    "the exception records the failed rollback attempt");
                True(error.DeviceStateUnknown,
                    "a failed rollback explicitly marks device state unknown");
                True(!ArraysEqual(original, transport.Matrix),
                    "the fake device retains the candidate after rollback failure");
                True(File.Exists(error.RecoveryRequiredPath) &&
                    ArraysEqual(original, File.ReadAllBytes(error.OriginalMatrixPath)),
                    "failed rollback retains recovery marker and byte-exact original");
                int reads = transport.FeatureReadCount;
                int writes = transport.MatrixWriteCount;
                Throws<F87ProWiredKeyAssignmentException>(delegate
                {
                    Apply(transport, directory, CancellationToken.None);
                }, "a new service instance also refuses further writes after failed rollback");
                Equal(reads, transport.FeatureReadCount, "recovery lockout stops before HID");
                Equal(writes, transport.MatrixWriteCount, "lockout cannot dispatch another write");
                byte[] savedOriginal = File.ReadAllBytes(error.OriginalMatrixPath);
                byte[] corrupt = (byte[])savedOriginal.Clone();
                corrupt[0] ^= 1;
                File.WriteAllBytes(error.OriginalMatrixPath, corrupt);
                Throws<InvalidDataException>(delegate
                {
                    CreateService(transport, directory).RecoverInterruptedApplyAsync(
                        CreateEndpoint(), TimeSpan.FromSeconds(3), CancellationToken.None)
                        .GetAwaiter().GetResult();
                }, "tampered backup cannot be restored");
                Equal(writes, transport.MatrixWriteCount, "corrupt recovery is refused before writing");
                File.WriteAllBytes(error.OriginalMatrixPath, savedOriginal);
                transport.FailRollbackWrite = false;
                CreateService(transport, directory).RecoverInterruptedApplyAsync(
                    CreateEndpoint(), TimeSpan.FromSeconds(3), CancellationToken.None)
                    .GetAwaiter().GetResult();
                True(ArraysEqual(original, transport.Matrix) &&
                    !File.Exists(error.RecoveryRequiredPath),
                    "explicit recovery restores and verifies baseline before releasing lockout");
            }
            finally
            {
                DeleteDirectory(directory);
            }
        }

        private static void CancellationRestoresBeforePropagating()
        {
            byte[] original = CreateMatrix();
            using (CancellationTokenSource cancellation =
                new CancellationTokenSource())
            {
                FakeFeatureTransport transport =
                    new FakeFeatureTransport(original)
                    {
                        CancelAfterFirstWrite = cancellation
                    };
                string directory = CreateTempDirectory();
                try
                {
                    Throws<OperationCanceledException>(
                        delegate
                        {
                            Apply(
                                transport,
                                directory,
                                cancellation.Token);
                        },
                        "cancellation is propagated after a write");

                    Equal(2, transport.MatrixWriteCount,
                        "cancellation after a write still sends rollback");
                    True(ArraysEqual(original, transport.Matrix),
                        "rollback restores the original matrix before cancellation returns");
                    True(transport.RollbackUsedUncanceledToken,
                        "rollback is not stopped by the caller cancellation token");
                }
                finally
                {
                    DeleteDirectory(directory);
                }
            }
        }

        private static F87ProWiredKeyAssignmentResult Apply(
            FakeFeatureTransport transport,
            string directory,
            CancellationToken cancellationToken)
        {
            return Apply(
                transport,
                directory,
                TimeSpan.FromSeconds(3),
                cancellationToken);
        }

        private static F87ProWiredKeyAssignmentResult Apply(
            FakeFeatureTransport transport,
            string directory,
            TimeSpan timeout,
            CancellationToken cancellationToken)
        {
            return CreateService(transport, directory)
                .ApplyDraftWithReadbackAsync(
                    CreateEndpoint(),
                    CreateDraft(),
                    timeout,
                    cancellationToken)
                .GetAwaiter()
                .GetResult();
        }

        private static F87ProWiredKeyAssignmentService CreateService(
            FakeFeatureTransport transport,
            string directory)
        {
            return new F87ProWiredKeyAssignmentService(
                transport,
                directory);
        }

        private static F87KeyAssignmentDraft CreateDraft()
        {
            F87KeyAssignmentDraft draft =
                F87KeyAssignmentDraft.CreateOfficialBaseline();
            draft.Set(
                F87KeyAssignmentLayer.Key,
                50,
                new F87KeyAssignment(
                    F87KeyAssignmentKind.KeyboardKey,
                    "B"));
            return draft;
        }

        private static HidEndpoint CreateEndpoint()
        {
            return new HidEndpoint(
                "f87-wired-key-assignment-test",
                0x258A,
                0x010C,
                0xFF00,
                0x0001,
                0,
                0,
                F87ProWiredFeatureCodec.FullRequestLength);
        }

        private static byte[] CreateMatrix()
        {
            byte[] matrix = new byte[F87ProWiredFeatureCodec.MatrixLength];
            matrix[0x1FE] = 0x5A;
            matrix[0x1FF] = 0xA5;
            return matrix;
        }

        private static byte[] CreateFingerprint()
        {
            return new byte[] { 0x03, 0x00, 0x00, 0x00, 0x01, 0x0B };
        }

        private static string CreateTempDirectory()
        {
            string path = Path.Combine(
                Path.GetTempPath(),
                "pulsedrive-f87-wired-key-" +
                Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(path);
            return path;
        }

        private static void DeleteDirectory(string path)
        {
            try
            {
                if (Directory.Exists(path))
                {
                    Directory.Delete(path, true);
                }
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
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

        private static void True(bool condition, string message)
        {
            _assertions++;
            if (!condition)
            {
                throw new InvalidOperationException(
                    "Assertion failed: " + message);
            }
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

        private static TException Throws<TException>(
            Action action,
            string message)
            where TException : Exception
        {
            _assertions++;
            try
            {
                action();
            }
            catch (TException error)
            {
                return error;
            }
            throw new InvalidOperationException(
                "Assertion failed: " + message +
                "; expected " + typeof(TException).Name);
        }

        private sealed class FakeFeatureTransport :
            IHidFeatureReportTransport
        {
            public FakeFeatureTransport(byte[] matrix)
            {
                Matrix = (byte[])matrix.Clone();
                Fn1Matrix = (byte[])matrix.Clone();
            }

            public byte[] Matrix;
            public byte[] Fn1Matrix;
            public bool MutateKeyOnFn1Write;
            public readonly List<string> Operations = new List<string>();
            public bool InvalidIdentity;
            public bool TruncateBaseline;
            public bool WrongBaselineLayer;
            public bool FailMatrixReadAfterWrite;
            public bool ConsumeTimeoutOnMatrixReadAfterWrite;
            public TimeSpan DelayOnInitialMatrixRead;
            public bool FailFirstWriteAfterApplying;
            public bool FailRollbackWrite;
            public CancellationTokenSource CancelAfterFirstWrite;
            public int MatrixWriteCount;
            public int FeatureReadCount;
            public TimeSpan RollbackWriteTimeout;
            public bool RollbackUsedUncanceledToken;

            private byte[] _pending;
            private F87ProWiredFeatureCommand _pendingCommand;

            public async Task<byte[]> GetFeatureReportAsync(
                HidEndpoint endpoint,
                byte reportId,
                TimeSpan timeout,
                CancellationToken cancellationToken)
            {
                if (cancellationToken.IsCancellationRequested)
                {
                    throw new OperationCanceledException(cancellationToken);
                }
                FeatureReadCount++;
                Operations.Add("G" + ((byte)_pendingCommand).ToString("X2"));
                if (reportId != F87ProWiredFeatureCodec.ReportId ||
                    _pending == null)
                {
                    throw new InvalidDataException("Unexpected feature read.");
                }

                byte[] result = _pending;
                _pending = null;
                if (_pendingCommand == F87ProWiredFeatureCommand.GetFingerprint &&
                    InvalidIdentity)
                    result[8] ^= 0x80;
                if (_pendingCommand == F87ProWiredFeatureCommand.GetMatrix &&
                    MatrixWriteCount == 0)
                {
                    if (TruncateBaseline) Array.Resize(ref result, result.Length - 1);
                    if (WrongBaselineLayer) result[2] = 1;
                }
                if (_pendingCommand == F87ProWiredFeatureCommand.GetMatrix &&
                    MatrixWriteCount == 0 &&
                    DelayOnInitialMatrixRead > TimeSpan.Zero)
                {
                    TimeSpan delay = DelayOnInitialMatrixRead;
                    DelayOnInitialMatrixRead = TimeSpan.Zero;
                    await Task.Delay(delay, cancellationToken)
                        .ConfigureAwait(false);
                }
                if (_pendingCommand == F87ProWiredFeatureCommand.GetMatrix &&
                    FailMatrixReadAfterWrite &&
                    MatrixWriteCount > 0)
                {
                    FailMatrixReadAfterWrite = false;
                    if (ConsumeTimeoutOnMatrixReadAfterWrite)
                    {
                        await Task.Delay(
                            timeout,
                            cancellationToken).ConfigureAwait(false);
                    }
                    throw new TimeoutException(
                        "Simulated matrix readback timeout.");
                }
                return result;
            }

            public Task SetFeatureReportAsync(
                HidEndpoint endpoint,
                byte[] report,
                TimeSpan timeout,
                CancellationToken cancellationToken)
            {
                if (timeout <= TimeSpan.Zero)
                {
                    return Task.FromException(
                        new TimeoutException("A feature call had no time remaining."));
                }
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

                byte[] body = new byte[
                    F87ProWiredFeatureCodec.RequestBodyLength];
                Buffer.BlockCopy(report, 1, body, 0, body.Length);
                F87ProWiredFeatureCommand command =
                    (F87ProWiredFeatureCommand)body[0];
                byte sub = body[1];
                Operations.Add("S" + ((byte)command).ToString("X2") + ":" + sub);
                if (command == F87ProWiredFeatureCommand.SetMatrix)
                {
                    if (sub > 1 ||
                        body[2] != 0 ||
                        body[3] != 1 ||
                        body[4] != 0 ||
                        body[5] != 0 ||
                        body[6] != 2)
                    {
                        return Task.FromException(
                            new InvalidDataException(
                                "Unexpected SetMatrix header."));
                    }

                    MatrixWriteCount++;
                    if (MatrixWriteCount == 2)
                    {
                        RollbackWriteTimeout = timeout;
                        RollbackUsedUncanceledToken =
                            !cancellationToken.CanBeCanceled;
                    }
                    if (FailRollbackWrite && MatrixWriteCount == 2)
                    {
                        return Task.FromException(
                            new IOException("Simulated rollback failure."));
                    }

                    Buffer.BlockCopy(
                        body,
                        F87ProWiredFeatureCodec.HeaderLength,
                        sub == 0 ? Matrix : Fn1Matrix,
                        0,
                        Matrix.Length);
                    if (sub == 1 && MatrixWriteCount == 1 && MutateKeyOnFn1Write)
                        Matrix[109] ^= 1;
                    if (MatrixWriteCount == 1 &&
                        FailFirstWriteAfterApplying)
                    {
                        return Task.FromException(
                            new IOException("Simulated ambiguous SetMatrix failure."));
                    }
                    if (MatrixWriteCount == 1 &&
                        CancelAfterFirstWrite != null)
                    {
                        CancelAfterFirstWrite.Cancel();
                        return Task.FromCanceled(cancellationToken);
                    }
                    return Task.FromResult(0);
                }

                byte[] payload;
                if (command == F87ProWiredFeatureCommand.GetFingerprint &&
                    sub == 1)
                {
                    payload = CreateFingerprint();
                }
                else if (command == F87ProWiredFeatureCommand.GetMatrix &&
                    sub <= 1)
                {
                    payload = sub == 0 ? Matrix : Fn1Matrix;
                }
                else
                {
                    return Task.FromException(
                        new InvalidDataException(
                            "Unexpected wired keyboard command."));
                }

                // Fixed official-derived requests, independent of the codec.
                byte[] expected = new byte[519];
                byte[] header = command == F87ProWiredFeatureCommand.GetFingerprint
                    ? new byte[] { 0x82, 1, 0, 1, 0, 6, 0 }
                    : new byte[] { 0x83, sub, 0, 1, 0, 0, 2 };
                Buffer.BlockCopy(header, 0, expected, 0, header.Length);
                if (!ArraysEqual(body, expected))
                {
                    return Task.FromException(
                        new InvalidDataException(
                            "Unexpected F87 wired read frame."));
                }
                _pendingCommand = command;
                _pending = CreateReply(command, sub, payload);
                return Task.FromResult(0);
            }

            private static byte[] CreateReply(
                F87ProWiredFeatureCommand command,
                byte sub,
                byte[] payload)
            {
                byte[] report = new byte[
                    F87ProWiredFeatureCodec.FullRequestLength];
                report[0] = F87ProWiredFeatureCodec.ReportId;
                report[1] = (byte)command;
                report[2] = sub;
                report[4] = 1;
                report[6] = (byte)payload.Length;
                report[7] = (byte)(payload.Length >> 8);
                Buffer.BlockCopy(payload, 0, report, 8, payload.Length);
                return report;
            }
        }
    }
}
