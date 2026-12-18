using System;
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
            LiveMatrixBaselinePreservesUneditedSlots();
            SelectedApplyOnlyWritesSelectedKeys();
            SelectedApplyRejectsInvalidTargetsBeforeHid();
            SelectedApplySkipsNoOpAssignments();
            ExpiredDeadlineBeforeWriteDoesNotRollback();
            SuccessfulWriteIsReadBack();
            ExtendedKeyboardUsagePassesThroughVerifiedTransaction();
            KeyboardEditingUsageBatchPassesThroughVerifiedTransaction();
            ReadbackFailureRestoresOriginalMatrix();
            AmbiguousWriteFailureRestoresOriginalMatrix();
            FailedRollbackReportsUnknownState();
            CancellationRestoresBeforePropagating();
            return _assertions;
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
            }
            finally
            {
                DeleteDirectory(directory);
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
            int clearOffset =
                F87ProWiredKeyAssignmentCodec.GetMatrixSlot(53) * 4;
            original[unselectedOffset] = 0x81;
            original[unselectedOffset + 1] = 0x27;
            original[unselectedOffset + 2] = 0x49;
            original[unselectedOffset + 3] = 0x63;
            original[clearOffset] = 0x11;
            original[clearOffset + 1] = 0x22;
            original[clearOffset + 2] = 0x33;
            original[clearOffset + 3] = 0x44;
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
                    F87KeyAssignmentKind.Unassigned,
                    null));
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
                for (int index = 0; index < 4; index++)
                {
                    Equal(original[unselectedOffset + index],
                        transport.Matrix[unselectedOffset + index],
                        "an unselected live slot is preserved even when its draft mapping is unsupported");
                    Equal((byte)0, transport.Matrix[clearOffset + index],
                        "a selected unassigned mapping clears its live slot");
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

        private static void ExtendedKeyboardUsagePassesThroughVerifiedTransaction()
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
                        "F24"));
                draft.Set(
                    F87KeyAssignmentLayer.Key,
                    51,
                    new F87KeyAssignment(
                        F87KeyAssignmentKind.KeyboardKey,
                        "NumEqual"));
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
                int keypadEqualOffset =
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
                    "an extended keyboard usage uses the existing exact readback transaction");
                Equal((byte)0x73, transport.Matrix[offset + 3],
                    "F24 reaches the fake KEY matrix as HID usage 0x73");
                Equal((byte)0x67, transport.Matrix[keypadEqualOffset + 3],
                    "keypad equal reaches the fake KEY matrix as HID usage 0x67");
                Equal((byte)0xE3, transport.Matrix[leftWinOffset + 3],
                    "left Win reaches the candidate KEY matrix as HID usage 0xE3");
                Equal((byte)0xE4, transport.Matrix[rightControlOffset + 3],
                    "right Ctrl reaches the candidate KEY matrix as HID usage 0xE4");
                Equal((byte)0xE5, transport.Matrix[rightShiftOffset + 3],
                    "right Shift reaches the candidate KEY matrix as HID usage 0xE5");
                Equal((byte)0xE6, transport.Matrix[rightAltOffset + 3],
                    "right Alt reaches the candidate KEY matrix as HID usage 0xE6");
                Equal((byte)0xE7, transport.Matrix[rightWinOffset + 3],
                    "right Win reaches the candidate KEY matrix as HID usage 0xE7");
                Equal(1, transport.MatrixWriteCount,
                    "keyboard assignments use one candidate KEY write");
            }
            finally
            {
                DeleteDirectory(directory);
            }
        }

        private static void KeyboardEditingUsageBatchPassesThroughVerifiedTransaction()
        {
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
            byte[] original = CreateMatrix();
            FakeFeatureTransport transport =
                new FakeFeatureTransport(original);
            string directory = CreateTempDirectory();
            try
            {
                F87KeyAssignmentDraft draft = CreateDraft();
                for (int index = 0; index < names.Length; index++)
                {
                    draft.Set(
                        F87KeyAssignmentLayer.Key,
                        50 + index,
                        new F87KeyAssignment(
                            F87KeyAssignmentKind.KeyboardKey,
                            names[index]));
                }

                F87ProWiredKeyAssignmentResult result =
                    CreateService(transport, directory)
                        .ApplyDraftWithReadbackAsync(
                            CreateEndpoint(),
                            draft,
                            TimeSpan.FromSeconds(3),
                            CancellationToken.None)
                        .GetAwaiter()
                        .GetResult();

                True(result.ReadbackVerified,
                    "editing-key assignments require exact matrix readback");
                Equal(1, transport.MatrixWriteCount,
                    "the editing-key batch uses one candidate matrix write");
                for (int index = 0; index < names.Length; index++)
                {
                    int slot =
                        F87ProWiredKeyAssignmentCodec.GetMatrixSlot(50 + index);
                    int offset = slot * 4;
                    Equal((byte)0x00, transport.Matrix[offset],
                        names[index] + " is stored as a keyboard assignment");
                    Equal((byte)0x00, transport.Matrix[offset + 1],
                        names[index] + " leaves modifier bits clear");
                    Equal((byte)0x00, transport.Matrix[offset + 2],
                        names[index] + " leaves the second usage clear");
                    Equal(usages[index], transport.Matrix[offset + 3],
                        names[index] + " reaches the fake matrix as the expected usage");

                    F87ProWiredMatrixSlot decoded =
                        F87ProWiredMatrixDecoder.DecodeLayer(
                            0,
                            transport.Matrix)[slot];
                    Equal("键盘：" + names[index], decoded.Description,
                        names[index] + " round-trips through matrix decoding");
                    True(decoded.IsFullyDecoded,
                        names[index] + " is reported as fully decoded");
                }
            }
            finally
            {
                DeleteDirectory(directory);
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
            }
            finally
            {
                DeleteDirectory(directory);
            }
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
            }

            public byte[] Matrix;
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
                if (reportId != F87ProWiredFeatureCodec.ReportId ||
                    _pending == null)
                {
                    throw new InvalidDataException("Unexpected feature read.");
                }

                byte[] result = _pending;
                _pending = null;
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
                if (command == F87ProWiredFeatureCommand.SetMatrix)
                {
                    if (sub != 0 ||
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
                        Matrix,
                        0,
                        Matrix.Length);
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

                int length;
                byte[] payload;
                if (command == F87ProWiredFeatureCommand.GetFingerprint &&
                    sub == 1)
                {
                    length = F87ProWiredFeatureCodec.FingerprintLength;
                    payload = CreateFingerprint();
                }
                else if (command == F87ProWiredFeatureCommand.GetMatrix &&
                    sub == 0)
                {
                    length = F87ProWiredFeatureCodec.MatrixLength;
                    payload = Matrix;
                }
                else
                {
                    return Task.FromException(
                        new InvalidDataException(
                            "Unexpected wired keyboard command."));
                }

                byte[] expected = F87ProWiredFeatureCodec.CreateReadFrame(
                    command,
                    sub,
                    length,
                    0);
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
