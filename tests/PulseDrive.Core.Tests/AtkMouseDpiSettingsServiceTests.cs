using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using PulseDrive.Core.Devices.Atk;
using PulseDrive.Core.Protocols.Atk;
using PulseDrive.Core.Transport;

namespace PulseDrive.Core.Tests
{
    internal static class AtkMouseDpiSettingsServiceTests
    {
        internal static void Run(Action<bool, string> assert)
        {
            if (assert == null)
            {
                throw new ArgumentNullException("assert");
            }

            ReadReturnsIdentityAndEightDpiStages(assert);
            ReadPreservesIndependentAxesAndUnknownCodes(assert);
            ReadRejectsFinalCancellationAndDeadline(assert);
            ReadRejectsFeatureEndpoint(assert);
            ReadRejectsUnverifiedWirelessEndpoint(assert);
            ApplyBacksUpWritesAndVerifiesReadback(assert);
            ApplyRejectsStaleBaseline(assert);
            ReadRejectsUnknownIdentity(assert);
            ApplyRejectsChangedIdentity(assert);
            ApplyRollsBackAmbiguousWrites(assert);
            PublicWritesAreBlockedBeforeHid(assert);
            ApplyDoesNotRollbackUnsentWrites(assert);
            ApplyStopsAfterRollbackFailure(assert);
        }

        private static void ReadRejectsFinalCancellationAndDeadline(Action<bool, string> assert)
        {
            foreach (bool cancel in new[] { false, true })
            {
                using (CancellationTokenSource cancellation = new CancellationTokenSource())
                {
                    FakeTransport transport = new FakeTransport(Path.GetTempPath(), 0x1F);
                    transport.AfterFinalRead = cancel
                        ? (Action)delegate { cancellation.Cancel(); }
                        : delegate { Thread.Sleep(150); };
                    bool stopped = false;
                    try
                    {
                        new DragonflyR1SeMouseDpiSettingsService(transport, Path.GetTempPath())
                            .ReadAsync(CreateEndpoint(),
                                cancel ? TimeSpan.FromSeconds(3) : TimeSpan.FromMilliseconds(100),
                                cancellation.Token).GetAwaiter().GetResult();
                    }
                    catch (OperationCanceledException) { stopped = cancel; }
                    catch (TimeoutException) { stopped = !cancel; }
                    assert(stopped && transport.WriteCount == 0,
                        "Canceled or expired final DPI reads cannot publish a successful baseline.");
                }
            }
        }

        private static void ReadPreservesIndependentAxesAndUnknownCodes(Action<bool, string> assert)
        {
            FakeTransport transport = new FakeTransport(Path.GetTempPath(), 0x1F);
            byte[] raw = { 0x12, 0xD3, 0x20, 0x50, 7, 7, 0, 0x47 };
            transport.DpiBlocks[0] = (byte[])raw.Clone();
            DragonflyR1SeMouseDpiSettingsService service =
                new DragonflyR1SeMouseDpiSettingsService(transport, Path.GetTempPath());
            DragonflyR1SeMouseDpiConfiguration result = service.ReadAsync(
                CreateEndpoint(), TimeSpan.FromSeconds(3), CancellationToken.None).GetAwaiter().GetResult();
            assert(result.DpiValues[0] == null && result.XDpiValues[0] == 800 &&
                result.YDpiValues[0] == 18000,
                "DPI observations retain independent axes without presenting a false shared value.");
            assert(result.XDpiValues[1] == null && result.YDpiValues[1] == null &&
                BytesEqual(result.CopyDpiBlocks()[0], raw) && transport.WriteCount == 0,
                "Checksum-valid unknown enabled DPI codes stay raw and trigger no write.");
            byte[][] copy = result.CopyDpiBlocks();
            copy[0][0] = 0;
            assert(result.CopyDpiBlocks()[0][0] == 0x12,
                "Independent-axis raw baselines are immutable.");
            transport.DpiBlocks[0][3] ^= 1;
            Throws<InvalidDataException>(delegate
            {
                service.ReadAsync(CreateEndpoint(), TimeSpan.FromSeconds(3), CancellationToken.None)
                    .GetAwaiter().GetResult();
            }, assert, "DPI observations still reject corrupted enabled-stage checksums.");
        }

        private static void ApplyDoesNotRollbackUnsentWrites(Action<bool, string> assert)
        {
            foreach (bool cancel in new[] { false, true })
            {
                string directory = CreateTemporaryDirectory();
                try
                {
                    using (CancellationTokenSource cancellation = new CancellationTokenSource())
                    {
                        FakeTransport transport = new FakeTransport(directory, 0x1D);
                        DragonflyR1SeMouseDpiSettingsService service =
                            new DragonflyR1SeMouseDpiSettingsService(transport, directory);
                        DragonflyR1SeMouseDpiConfiguration baseline = service.ReadAsync(
                            CreateEndpoint(), TimeSpan.FromSeconds(3), CancellationToken.None)
                            .GetAwaiter().GetResult();
                        transport.AfterFinalRead = cancel
                            ? (Action)delegate { cancellation.Cancel(); }
                            : delegate { Thread.Sleep(150); };
                        bool stopped = false;
                        try
                        {
                            service.ApplyCandidateAsync(CreateEndpoint(), baseline, 3,
                                new[] { 800, 800, 1200 },
                                cancel ? TimeSpan.FromSeconds(3) : TimeSpan.FromMilliseconds(100),
                                cancellation.Token)
                                .GetAwaiter().GetResult();
                        }
                        catch (OperationCanceledException) { stopped = cancel; }
                        catch (TimeoutException) { stopped = !cancel; }
                        assert(stopped && transport.WriteCount == 0,
                            "Canceled or expired DPI validation never rolls back an unsent write.");
                        assert(Directory.GetFiles(directory).Length == 0,
                            "A transaction stopped after validation creates no unnecessary recovery backup.");
                    }
                }
                finally { DeleteTemporaryDirectory(directory); }
            }
        }

        private static void ApplyStopsAfterRollbackFailure(Action<bool, string> assert)
        {
            string directory = CreateTemporaryDirectory();
            try
            {
                FakeTransport transport = new FakeTransport(directory, 0x1D);
                DragonflyR1SeMouseDpiSettingsService service =
                    new DragonflyR1SeMouseDpiSettingsService(transport, directory);
                DragonflyR1SeMouseDpiConfiguration baseline = service.ReadAsync(
                    CreateEndpoint(), TimeSpan.FromSeconds(3), CancellationToken.None)
                    .GetAwaiter().GetResult();
                transport.CorruptWriteAddressOnce = 0;
                transport.CorruptRollback = true;
                DragonflyR1SeMouseDpiApplyException failure = null;
                try
                {
                    service.ApplyCandidateAsync(CreateEndpoint(), baseline, 4,
                        new[] { 1000, 800, 1200, 1600 }, TimeSpan.FromSeconds(3), CancellationToken.None)
                        .GetAwaiter().GetResult();
                }
                catch (DragonflyR1SeMouseDpiApplyException error) { failure = error; }
                assert(failure != null && !failure.RollbackComplete && transport.WriteCount == 4,
                    "A failed DPI rollback stops before attempting earlier blocks.");
                assert(failure != null && File.Exists(failure.BackupPath),
                    "A failed rollback retains its original recovery data.");
            }
            finally { DeleteTemporaryDirectory(directory); }
        }

        private static void PublicWritesAreBlockedBeforeHid(Action<bool, string> assert)
        {
            FakeTransport transport = new FakeTransport(Path.GetTempPath(), 0x1D);
            Throws<InvalidOperationException>(delegate
            {
                new DragonflyR1SeMouseDpiSettingsService(transport, Path.GetTempPath())
                    .ApplyAsync(CreateEndpoint(), null, 1, new[] { 800 },
                        TimeSpan.FromSeconds(3), CancellationToken.None).GetAwaiter().GetResult();
            }, assert, "Public ATK DPI writes reject the unverified hardware path.");
            assert(transport.ExchangeCount == 0,
                "A blocked ATK DPI apply does not query identity, backup, or EEPROM.");
        }

        private static void ReadReturnsIdentityAndEightDpiStages(Action<bool, string> assert)
        {
            string backupDirectory = CreateTemporaryDirectory();
            try
            {
                FakeTransport transport = new FakeTransport(backupDirectory, 0x1F);
                DragonflyR1SeMouseDpiConfiguration configuration =
                    new DragonflyR1SeMouseDpiSettingsService(transport, backupDirectory)
                        .ReadAsync(
                            CreateEndpoint(),
                            TimeSpan.FromSeconds(5),
                            CancellationToken.None)
                        .GetAwaiter()
                        .GetResult();

                assert(configuration.Identity.Model == DragonflyR1SeModel.R1SePlus,
                    "ATK DPI read preserves the verified R1 SE+ identity.");
                assert(configuration.StageCount == 3 && configuration.CurrentStage == 1,
                    "ATK DPI read returns the stage count and one-based current stage.");
                assert(configuration.DpiValues.Count == 8,
                    "ATK DPI read returns all eight EEPROM stages.");
                assert(configuration.DpiValues[0] == 400 &&
                       configuration.DpiValues[1] == 800 &&
                       configuration.DpiValues[2] == 1200 &&
                       configuration.DpiValues[7] == null,
                    "ATK DPI read decodes enabled stages and preserves unknown unused slots.");
                assert(transport.ExchangeCount == 6,
                    "ATK DPI read queries identity, main configuration, and four DPI blocks.");
            }
            finally
            {
                DeleteTemporaryDirectory(backupDirectory);
            }
        }

        private static void ApplyBacksUpWritesAndVerifiesReadback(Action<bool, string> assert)
        {
            string backupDirectory = CreateTemporaryDirectory();
            try
            {
                FakeTransport transport = new FakeTransport(backupDirectory, 0x1D);
                DragonflyR1SeMouseDpiSettingsService service =
                    new DragonflyR1SeMouseDpiSettingsService(transport, backupDirectory);
                HidEndpoint endpoint = CreateEndpoint();
                DragonflyR1SeMouseDpiConfiguration baseline = service.ReadAsync(
                    endpoint,
                    TimeSpan.FromSeconds(5),
                    CancellationToken.None).GetAwaiter().GetResult();

                DragonflyR1SeMouseDpiApplyResult result = service.ApplyCandidateAsync(
                    endpoint,
                    baseline,
                    4,
                    new List<int> { 1000, 800, 1200, 1600 },
                    TimeSpan.FromSeconds(10),
                    CancellationToken.None).GetAwaiter().GetResult();

                assert(result.Changed, "ATK DPI apply reports an actual change.");
                assert(result.Configuration.StageCount == 4 &&
                       result.Configuration.DpiValues[0] == 1000,
                    "ATK DPI apply returns the new stage count and values.");
                assert(result.BackupPath != null && File.Exists(result.BackupPath),
                    "ATK DPI apply retains its local EEPROM backup.");
                assert(transport.BackupExistedBeforeFirstWrite,
                    "ATK DPI backup exists before the first device write.");
                assert(transport.WriteCount == 3,
                    "ATK DPI apply writes only the changed DPI and main blocks.");
                assert(transport.MainBlock[2] == 4,
                    "ATK DPI apply updates the enabled stage count.");
                assert(transport.ReadbackCount == 3,
                    "ATK DPI apply reads back each changed block.");
            }
            finally
            {
                DeleteTemporaryDirectory(backupDirectory);
            }
        }

        private static void ReadRejectsFeatureEndpoint(Action<bool, string> assert)
        {
            string backupDirectory = CreateTemporaryDirectory();
            try
            {
                FakeTransport transport = new FakeTransport(backupDirectory, 0x1D);
                HidEndpoint endpoint = new HidEndpoint(
                    @"\\?\hid#atk-dpi-feature-test",
                    0x3554,
                    0xF58F,
                    0xFF02,
                    0x0002,
                    17,
                    17,
                    8);

                Throws<ArgumentException>(
                    delegate
                    {
                        new DragonflyR1SeMouseDpiSettingsService(transport, backupDirectory)
                            .ReadAsync(
                                endpoint,
                                TimeSpan.FromSeconds(5),
                                CancellationToken.None)
                            .GetAwaiter()
                            .GetResult();
                    },
                    assert,
                    "ATK DPI service rejects an unverified mixed Feature Report endpoint.");
                assert(transport.ExchangeCount == 0,
                    "ATK DPI Feature Report rejection sends no HID requests.");
            }
            finally
            {
                DeleteTemporaryDirectory(backupDirectory);
            }
        }

        private static void ReadRejectsUnverifiedWirelessEndpoint(Action<bool, string> assert)
        {
            string backupDirectory = CreateTemporaryDirectory();
            try
            {
                FakeTransport transport = new FakeTransport(backupDirectory, 0x1D);
                HidEndpoint endpoint = new HidEndpoint(
                    @"\\?\hid#atk-dpi-wireless-test",
                    0x3554,
                    0xF58E,
                    0xFF02,
                    0x0002,
                    17,
                    17,
                    0);

                Throws<ArgumentException>(
                    delegate
                    {
                        new DragonflyR1SeMouseDpiSettingsService(transport, backupDirectory)
                            .ReadAsync(
                                endpoint,
                                TimeSpan.FromSeconds(5),
                                CancellationToken.None)
                            .GetAwaiter()
                            .GetResult();
                    },
                    assert,
                    "ATK DPI service rejects the unverified F58E wireless receiver mapping.");
                assert(transport.ExchangeCount == 0,
                    "ATK DPI wireless endpoint rejection sends no HID requests.");
            }
            finally
            {
                DeleteTemporaryDirectory(backupDirectory);
            }
        }

        private static void ApplyRejectsStaleBaseline(Action<bool, string> assert)
        {
            string backupDirectory = CreateTemporaryDirectory();
            try
            {
                FakeTransport transport = new FakeTransport(backupDirectory, 0x1D);
                DragonflyR1SeMouseDpiSettingsService service =
                    new DragonflyR1SeMouseDpiSettingsService(transport, backupDirectory);
                HidEndpoint endpoint = CreateEndpoint();
                DragonflyR1SeMouseDpiConfiguration baseline = service.ReadAsync(
                    endpoint,
                    TimeSpan.FromSeconds(5),
                    CancellationToken.None).GetAwaiter().GetResult();

                byte[] changedStage;
                DragonflyR1SeMouseDpiCodec.TryEncodeStage(600, out changedStage);
                Buffer.BlockCopy(changedStage, 0, transport.DpiBlocks[0], 0, changedStage.Length);

                Throws<InvalidOperationException>(
                    delegate
                    {
                        service.ApplyCandidateAsync(
                            endpoint,
                            baseline,
                            3,
                            new List<int> { 1000, 800, 1200 },
                            TimeSpan.FromSeconds(10),
                            CancellationToken.None).GetAwaiter().GetResult();
                    },
                    assert,
                    "ATK DPI apply rejects an EEPROM value changed after the baseline read.");

                assert(transport.WriteCount == 0,
                    "ATK DPI stale-baseline rejection sends no writes.");
                assert(Directory.GetFiles(backupDirectory, "*.pdbak").Length == 0,
                    "ATK DPI stale-baseline rejection does not create a misleading backup.");
            }
            finally
            {
                DeleteTemporaryDirectory(backupDirectory);
            }
        }

        private static void ReadRejectsUnknownIdentity(Action<bool, string> assert)
        {
            string backupDirectory = CreateTemporaryDirectory();
            try
            {
                FakeTransport transport = new FakeTransport(backupDirectory, 0x7F);
                Throws<InvalidOperationException>(
                    delegate
                    {
                        new DragonflyR1SeMouseDpiSettingsService(transport, backupDirectory)
                            .ReadAsync(
                                CreateEndpoint(),
                                TimeSpan.FromSeconds(5),
                                CancellationToken.None)
                            .GetAwaiter()
                            .GetResult();
                    },
                    assert,
                    "ATK DPI read rejects an unknown device identity.");

                assert(transport.ExchangeCount == 1,
                    "ATK DPI identity rejection stops before reading configuration EEPROM.");
                assert(transport.WriteCount == 0,
                    "ATK DPI identity rejection never writes to the device.");
            }
            finally
            {
                DeleteTemporaryDirectory(backupDirectory);
            }
        }

        private static void ApplyRejectsChangedIdentity(Action<bool, string> assert)
        {
            string backupDirectory = CreateTemporaryDirectory();
            try
            {
                FakeTransport transport = new FakeTransport(backupDirectory, 0x1D);
                DragonflyR1SeMouseDpiSettingsService service =
                    new DragonflyR1SeMouseDpiSettingsService(transport, backupDirectory);
                HidEndpoint endpoint = CreateEndpoint();
                DragonflyR1SeMouseDpiConfiguration baseline = service.ReadAsync(
                    endpoint,
                    TimeSpan.FromSeconds(5),
                    CancellationToken.None).GetAwaiter().GetResult();
                transport.IdentityMid = 0x1F;

                Throws<InvalidOperationException>(
                    delegate
                    {
                        service.ApplyCandidateAsync(
                            endpoint,
                            baseline,
                            3,
                            new List<int> { 1000, 800, 1200 },
                            TimeSpan.FromSeconds(10),
                            CancellationToken.None).GetAwaiter().GetResult();
                    },
                    assert,
                    "ATK DPI apply rejects a changed model identity after baseline capture.");
                assert(transport.WriteCount == 0,
                    "ATK DPI changed-identity rejection sends no writes.");
                assert(Directory.GetFiles(backupDirectory, "*.pdbak").Length == 0,
                    "ATK DPI changed-identity rejection creates no backup before authorization.");
            }
            finally
            {
                DeleteTemporaryDirectory(backupDirectory);
            }
        }

        private static void ApplyRollsBackAmbiguousWrites(Action<bool, string> assert)
        {
            string backupDirectory = CreateTemporaryDirectory();
            try
            {
                FakeTransport transport = new FakeTransport(backupDirectory, 0x1D);
                DragonflyR1SeMouseDpiSettingsService service =
                    new DragonflyR1SeMouseDpiSettingsService(transport, backupDirectory);
                HidEndpoint endpoint = CreateEndpoint();
                DragonflyR1SeMouseDpiConfiguration baseline = service.ReadAsync(
                    endpoint,
                    TimeSpan.FromSeconds(5),
                    CancellationToken.None).GetAwaiter().GetResult();
                byte[] originalMain = (byte[])transport.MainBlock.Clone();
                byte[][] originalDpi = CloneBlocks(transport.DpiBlocks);
                transport.CorruptWriteAddressOnce = DragonflyR1SeMouseSettingsCodec.MainAddress;

                DragonflyR1SeMouseDpiApplyException failure = null;
                try
                {
                    service.ApplyCandidateAsync(
                        endpoint,
                        baseline,
                        4,
                        new List<int> { 1000, 800, 1200, 1600 },
                        TimeSpan.FromSeconds(10),
                        CancellationToken.None).GetAwaiter().GetResult();
                }
                catch (DragonflyR1SeMouseDpiApplyException error)
                {
                    failure = error;
                }

                assert(failure != null,
                    "ATK DPI ambiguous write failure is surfaced to the caller.");
                assert(failure != null && failure.RollbackComplete,
                    "ATK DPI ambiguous write failure reports completed rollback.");
                assert(failure != null && failure.BackupPath != null &&
                       File.Exists(failure.BackupPath),
                    "ATK DPI failed apply retains its recovery backup.");
                assert(BlocksEqual(originalDpi, transport.DpiBlocks) &&
                       BytesEqual(originalMain, transport.MainBlock),
                    "ATK DPI rollback restores every attempted EEPROM block.");
                assert(transport.WriteCount == 6,
                    "ATK DPI rollback restores the failed block and earlier writes.");
            }
            finally
            {
                DeleteTemporaryDirectory(backupDirectory);
            }
        }

        private static HidEndpoint CreateEndpoint()
        {
            return new HidEndpoint(
                @"\\?\hid#atk-dpi-test",
                0x3554,
                0xF58F,
                0xFF02,
                0x0002,
                17,
                17,
                0);
        }

        private static string CreateTemporaryDirectory()
        {
            string path = Path.Combine(
                Path.GetTempPath(),
                "PulseDrive-ATK-DPI-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(path);
            return path;
        }

        private static void DeleteTemporaryDirectory(string path)
        {
            if (Directory.Exists(path))
            {
                Directory.Delete(path, true);
            }
        }

        private static void Throws<TException>(
            Action action,
            Action<bool, string> assert,
            string message)
            where TException : Exception
        {
            bool thrown = false;
            try
            {
                action();
            }
            catch (TException)
            {
                thrown = true;
            }

            assert(thrown, message);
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

        private static bool BlocksEqual(byte[][] left, byte[][] right)
        {
            if (left == null || right == null || left.Length != right.Length)
            {
                return false;
            }
            for (int index = 0; index < left.Length; index++)
            {
                if (!BytesEqual(left[index], right[index]))
                {
                    return false;
                }
            }
            return true;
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

        private sealed class FakeTransport : IHidTransport
        {
            private readonly string _backupDirectory;
            private bool _corruptWriteUsed;

            public FakeTransport(string backupDirectory, byte identityMid)
            {
                _backupDirectory = backupDirectory;
                IdentityCid = 0x02;
                IdentityMid = identityMid;
                MainBlock = new byte[] { 1, 84, 3, 82, 0, 85 };
                DpiBlocks = CreateDpiBlocks();
            }

            public byte IdentityCid;
            public byte IdentityMid;
            public byte[] MainBlock;
            public byte[][] DpiBlocks;
            public int ExchangeCount;
            public int WriteCount;
            public int ReadbackCount;
            public bool BackupExistedBeforeFirstWrite;
            public int? CorruptWriteAddressOnce;
            internal bool CorruptRollback;
            internal Action AfterFinalRead;

            public Task<IList<HidEndpoint>> EnumerateAsync(CancellationToken cancellationToken)
            {
                throw new NotSupportedException();
            }

            public Task SendAsync(
                HidEndpoint endpoint,
                byte[] request,
                TimeSpan timeout,
                CancellationToken cancellationToken)
            {
                throw new NotSupportedException();
            }

            public Task<IList<byte[]>> ExchangeManyAsync(
                HidEndpoint endpoint,
                byte[] request,
                int responseCount,
                TimeSpan timeout,
                CancellationToken cancellationToken)
            {
                throw new NotSupportedException();
            }

            public Task<byte[]> ExchangeAsync(
                HidEndpoint endpoint,
                byte[] request,
                TimeSpan timeout,
                CancellationToken cancellationToken)
            {
                ExchangeCount++;
                if (endpoint == null ||
                    timeout <= TimeSpan.Zero ||
                    request == null ||
                    request.Length != 17 ||
                    Checksum(request) != 0x55)
                {
                    throw new InvalidDataException("Invalid fake ATK HID request.");
                }
                if (cancellationToken.IsCancellationRequested)
                {
                    throw new OperationCanceledException(cancellationToken);
                }

                int command = request[1];
                int address = (request[3] << 8) | request[4];
                int length = request[5];
                if (command == 0x10)
                {
                    return Task.FromResult(CreateIdentityResponse(IdentityCid, IdentityMid));
                }
                if (command == 0x08)
                {
                    byte[] block = GetBlock(address);
                    if (length != block.Length)
                    {
                        throw new InvalidDataException("Unexpected fake ATK read length.");
                    }
                    if (WriteCount > 0)
                    {
                        ReadbackCount++;
                    }
                    if (address == 36 && AfterFinalRead != null)
                    {
                        Action action = AfterFinalRead;
                        AfterFinalRead = null;
                        action();
                    }
                    return Task.FromResult(CreateResponse(0x08, address, block));
                }
                if (command != 0x07)
                {
                    throw new InvalidDataException("Unexpected fake ATK command.");
                }

                byte[] data = new byte[length];
                Buffer.BlockCopy(request, 6, data, 0, length);
                if (data.Length != GetBlock(address).Length)
                {
                    throw new InvalidDataException("Unexpected fake ATK write length.");
                }
                if (WriteCount == 0)
                {
                    BackupExistedBeforeFirstWrite =
                        Directory.GetFiles(_backupDirectory, "*.pdbak").Length > 0;
                }

                WriteCount++;
                SetBlock(address, data);
                byte[] response = CreateResponse(0x07, address, data);
                if ((_corruptWriteUsed && CorruptRollback) ||
                    (CorruptWriteAddressOnce == address && !_corruptWriteUsed))
                {
                    _corruptWriteUsed = true;
                    response[16] ^= 0x01;
                }
                return Task.FromResult(response);
            }

            private byte[] GetBlock(int address)
            {
                if (address == DragonflyR1SeMouseSettingsCodec.MainAddress)
                {
                    return MainBlock;
                }
                if (address == 12)
                {
                    return DpiBlocks[0];
                }
                if (address == 20)
                {
                    return DpiBlocks[1];
                }
                if (address == 28)
                {
                    return DpiBlocks[2];
                }
                if (address == 36)
                {
                    return DpiBlocks[3];
                }
                throw new InvalidDataException("Unexpected fake ATK EEPROM address.");
            }

            private void SetBlock(int address, byte[] data)
            {
                if (address == DragonflyR1SeMouseSettingsCodec.MainAddress)
                {
                    MainBlock = (byte[])data.Clone();
                }
                else if (address == 12)
                {
                    DpiBlocks[0] = (byte[])data.Clone();
                }
                else if (address == 20)
                {
                    DpiBlocks[1] = (byte[])data.Clone();
                }
                else if (address == 28)
                {
                    DpiBlocks[2] = (byte[])data.Clone();
                }
                else if (address == 36)
                {
                    DpiBlocks[3] = (byte[])data.Clone();
                }
                else
                {
                    throw new InvalidDataException("Unexpected fake ATK EEPROM address.");
                }
            }

            private static byte[][] CreateDpiBlocks()
            {
                int[] values = { 400, 800, 1200, 0, 0, 0, 0, 0 };
                byte[][] blocks = new byte[4][];
                for (int block = 0; block < blocks.Length; block++)
                {
                    blocks[block] = new byte[DragonflyR1SeMouseDpiCodec.BlockLength];
                    for (int stageInBlock = 0; stageInBlock < 2; stageInBlock++)
                    {
                        int stage = block * 2 + stageInBlock;
                        if (values[stage] == 0)
                        {
                            continue;
                        }
                        byte[] encoded;
                        if (!DragonflyR1SeMouseDpiCodec.TryEncodeStage(values[stage], out encoded))
                        {
                            throw new InvalidOperationException("Invalid fake DPI fixture.");
                        }
                        Buffer.BlockCopy(
                            encoded,
                            0,
                            blocks[block],
                            stageInBlock * DragonflyR1SeMouseDpiCodec.StageLength,
                            encoded.Length);
                    }
                }
                return blocks;
            }

            private static byte[] CreateIdentityResponse(byte cid, byte mid)
            {
                byte[] report = new byte[17];
                report[0] = 0x08;
                report[1] = 0x10;
                report[6] = cid;
                report[7] = mid;
                SetChecksum(report);
                return report;
            }

            private static byte[] CreateResponse(byte command, int address, byte[] payload)
            {
                byte[] report = new byte[17];
                report[0] = 0x08;
                report[1] = command;
                report[3] = (byte)(address >> 8);
                report[4] = (byte)address;
                report[5] = (byte)payload.Length;
                Buffer.BlockCopy(payload, 0, report, 6, payload.Length);
                SetChecksum(report);
                return report;
            }

            private static int Checksum(byte[] report)
            {
                int sum = 0;
                for (int index = 0; index < report.Length; index++)
                {
                    sum += report[index];
                }
                return sum & 0xFF;
            }

            private static void SetChecksum(byte[] report)
            {
                int sum = 0;
                for (int index = 0; index < report.Length - 1; index++)
                {
                    sum += report[index];
                }
                report[report.Length - 1] = unchecked((byte)(0x55 - sum));
            }
        }
    }
}
