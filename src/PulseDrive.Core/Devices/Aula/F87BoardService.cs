using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using PulseDrive.Core.Transport;
using Command = PulseDrive.Core.Protocols.Aula.F87ProWiredFeatureCommand;
using Codec = PulseDrive.Core.Protocols.Aula.F87ProWiredFeatureCodec;

namespace PulseDrive.Core.Devices.Aula
{
    public sealed partial class F87BoardService
    {
        private static readonly Command[] Reads = { Command.GetMacros, Command.GetMatrix, Command.GetMatrix,
            Command.GetKeyColors, Command.GetRgb, Command.GetLed };
        private readonly IHidFeatureReportTransport _transport;
        private readonly F87ProWiredReadService _reader;
        private readonly string _directory;

        public F87BoardService(IHidFeatureReportTransport transport, string backupDirectory)
        {
            _transport = transport;
            _reader = new F87ProWiredReadService(transport);
            _directory = Path.GetFullPath(backupDirectory);
        }

        private sealed class Operation
        {
            internal readonly HidEndpoint Device;
            internal readonly Stopwatch Timer = Stopwatch.StartNew();
            internal readonly TimeSpan Limit;
            internal readonly CancellationToken Token;
            internal Operation(HidEndpoint device, TimeSpan limit, CancellationToken token)
            {
                F87ProWiredReadService.ValidateEndpoint(device);
                if (limit <= TimeSpan.Zero || limit > TimeSpan.FromMinutes(2))
                    throw new ArgumentOutOfRangeException("limit");
                Device = device;
                Limit = limit;
                Token = token;
            }
            internal TimeSpan Remaining()
            {
                Token.ThrowIfCancellationRequested();
                TimeSpan left = Limit - Timer.Elapsed;
                if (left <= TimeSpan.Zero) throw new TimeoutException("键盘配置操作超时。");
                return left;
            }
        }

        private async Task Identity(Operation op)
        {
            byte[] fingerprint = await _reader.ReadPayloadAsync(op.Device, Command.GetFingerprint, 1, 6, 0,
                op.Limit, op.Timer, op.Token).ConfigureAwait(false);
            if (!Codec.IsF87ProFingerprint(fingerprint)) throw new InvalidDataException("键盘身份不匹配。");
        }

        private async Task<byte[]> ReadBlock(Operation op, int index)
        {
            byte[] block = new byte[F87Board.Sizes[index]];
            for (int pos = 0; pos < block.Length; pos += 512)
            {
                byte[] part = await _reader.ReadPayloadAsync(op.Device, Reads[index], (byte)(index == 2 ? 1 : 0),
                    block.Length, pos / 512, op.Limit, op.Timer, op.Token).ConfigureAwait(false);
                Buffer.BlockCopy(part, 0, block, pos, part.Length);
            }
            return block;
        }

        private async Task<F87Board> Snapshot(Operation op)
        {
            await Identity(op).ConfigureAwait(false);
            byte[][] data = new byte[Reads.Length][];
            for (int i = 0; i < data.Length; i++) data[i] = await ReadBlock(op, i).ConfigureAwait(false);
            await Identity(op).ConfigureAwait(false);
            op.Remaining();
            return new F87Board(op.Device, data);
        }

        public async Task<F87Board> ReadAsync(HidEndpoint device, TimeSpan timeout, CancellationToken token)
        {
            Operation op = new Operation(device, timeout, token);
            using (await DeviceTransactionGate.AcquireAsync(device, op.Remaining(), token).ConfigureAwait(false))
            {
                F87Board state = await Snapshot(op).ConfigureAwait(false);
                if (state.Changes(await Snapshot(op).ConfigureAwait(false)).Length != 0)
                    throw new InvalidDataException("两次键盘读取结果不同，已停止备份。");
                return state;
            }
        }

        private static IList<byte[]> Frames(int index, byte[] before, byte[] after)
        {
            return index == 0 ? Codec.CreateMacroFrames(after) :
                Codec.CreateWriteFrames((Command)((byte)Reads[index] & 127), (byte)(index == 2 ? 1 : 0), before, after);
        }

        private static void CheckChanges(F87Board baseline, F87Board desired)
        {
            baseline.Changes(desired);
            for (int i = 0; i < Reads.Length; i++)
                if (!baseline.Block(i).SequenceEqual(desired.Block(i))) Frames(i, baseline.Block(i), desired.Block(i));
            bool macroChanged = !baseline.Block(0).SequenceEqual(desired.Block(0));
            if (macroChanged || !baseline.Block(1).SequenceEqual(desired.Block(1)) ||
                !baseline.Block(2).SequenceEqual(desired.Block(2)))
            {
                if (macroChanged || Enumerable.Range(1, 2).Any(layer =>
                    Enumerable.Range(0, 127).Any(slot => desired.Block(layer)[slot * 4] == 3)))
                    desired.CheckReferences(F87Board.Records(desired.Block(0)).Count);
            }
        }

        public async Task<string> ApplyAsync(HidEndpoint device, F87Board expected, F87Board desired,
            TimeSpan timeout, CancellationToken token)
        {
            Operation op = new Operation(device, timeout, token);
            expected.CheckBinding(device);
            CheckChanges(expected, desired);
            using (await DeviceTransactionGate.AcquireAsync(device, op.Remaining(), token).ConfigureAwait(false))
            {
                DeviceWriteRecovery.AssertNoPending(device);
                F87Board current = await Snapshot(op).ConfigureAwait(false);
                if (current.Changes(expected).Length > 0) throw new InvalidOperationException("键盘配置已改变，请重新读取。");
                if (current.Changes(desired).Length == 0) return null;
                string backup = Path.Combine(_directory, "F87-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") +
                    "-" + Guid.NewGuid().ToString("N") + ".pdf87raw");
                current.Save(backup);
                string journal = backup + ".recovery";
                F87Board.SaveNew(journal, Encoding.UTF8.GetBytes("PulseDrive F87 board recovery\r\n" +
                    device.DescriptorIdentity + "\r\n" + Convert.ToBase64String(current.Encode()) + "\r\n" +
                    Convert.ToBase64String(desired.Encode())));
                op.Remaining();
                DeviceWriteRecovery.Begin(device, journal);
                DeviceWriteRecovery.AssertRecoveryOwner(device, journal);
                Exception failure = null;
                try
                {
                    for (int i = 0; i < Reads.Length; i++)
                    {
                        byte[] from = current.Block(i), to = desired.Block(i);
                        if (!from.SequenceEqual(to)) await Write(op, i, from, to, journal).ConfigureAwait(false);
                    }
                    if (desired.Changes(await Snapshot(op).ConfigureAwait(false)).Length != 0)
                        throw new InvalidDataException("完整键盘回读与目标不一致。");
                    op.Remaining();
                }
                catch (Exception error) { failure = error; }
                if (failure != null)
                {
                    try
                    {
                        await Restore(new Operation(device, TimeSpan.FromSeconds(25), CancellationToken.None),
                            current, desired, journal).ConfigureAwait(false);
                    }
                    catch (Exception recovery)
                    {
                        throw new IOException("键盘需要恢复，已阻止继续写入。备份 " + backup + "。原因 " +
                            recovery.Message, new AggregateException(failure, recovery));
                    }
                    if (failure is OperationCanceledException)
                        throw new OperationCanceledException("已取消，并恢复键盘配置。", failure, token);
                    throw new IOException("键盘写入失败，已恢复并核对原配置。" + failure.Message, failure);
                }
                Finish(device, journal);
                return backup;
            }
        }

        private async Task Write(Operation op, int index, byte[] from, byte[] to, string journal)
        {
            await Identity(op).ConfigureAwait(false);
            if (!from.SequenceEqual(await ReadBlock(op, index).ConfigureAwait(false)))
                throw new InvalidDataException(F87Board.Names[index] + "基线已变动。");
            int page = 0;
            foreach (byte[] frame in Frames(index, to, to))
            {
                op.Remaining();
                if (journal != null)
                    F87Board.SaveNew(journal + "." + index + "." + page,
                        F87Board.Digest(Codec.ToWindowsFeatureReport(frame)));
                await _transport.SetFeatureReportAsync(op.Device, Codec.ToWindowsFeatureReport(frame),
                    op.Remaining(), op.Token).ConfigureAwait(false);
                page++;
                await Task.Delay(20, op.Token).ConfigureAwait(false);
            }
            if (!to.SequenceEqual(await ReadBlock(op, index).ConfigureAwait(false)))
                throw new InvalidDataException(F87Board.Names[index] + "写后回读不一致。");
        }

        private static void Finish(HidEndpoint device, string journal)
        {
            DeviceWriteRecovery.Complete(device, journal);
            try
            {
                for (int i = 0; i < Reads.Length; i++)
                    for (int j = 0; j * 512 < F87Board.Sizes[i]; j++) File.Delete(journal + "." + i + "." + j);
                File.Delete(journal);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        private async Task Restore(Operation op, F87Board original, F87Board target, string journal)
        {
            DeviceWriteRecovery.AssertRecoveryOwner(op.Device, journal);
            F87Board state = await Snapshot(op).ConfigureAwait(false);
            // A page must be original or a target dispatched by this transaction.
            for (int i = 0; i < Reads.Length; i++)
            {
                IList<byte[]> observed = Frames(i, state.Block(i), state.Block(i));
                IList<byte[]> before = Frames(i, original.Block(i), original.Block(i));
                IList<byte[]> after = Frames(i, target.Block(i), target.Block(i));
                for (int page = 0; page < observed.Count; page++)
                {
                    if (before[page].SequenceEqual(observed[page])) continue;
                    string marker = journal + "." + i + "." + page;
                    if (!after[page].SequenceEqual(observed[page]) || !File.Exists(marker) ||
                        new FileInfo(marker).Length != 32 || !File.ReadAllBytes(marker).SequenceEqual(
                            F87Board.Digest(Codec.ToWindowsFeatureReport(after[page]))))
                        throw new InvalidDataException("检测到事务以外的配置变化，已保留备份。");
                }
            }
            for (int i = Reads.Length - 1; i >= 0; i--)
                if (!original.Block(i).SequenceEqual(state.Block(i)))
                    await Write(op, i, state.Block(i), original.Block(i), null).ConfigureAwait(false);
            if (original.Changes(await Snapshot(op).ConfigureAwait(false)).Length != 0)
                throw new IOException("键盘恢复后回读不一致。");
            op.Remaining();
            Finish(op.Device, journal);
        }

        internal async Task RecoverAsync(HidEndpoint device, string journal, TimeSpan timeout, CancellationToken token)
        {
            Operation op = new Operation(device, timeout, token);
            using (await DeviceTransactionGate.AcquireAsync(device, op.Remaining(), token).ConfigureAwait(false))
            {
                DeviceWriteRecovery.AssertRecoveryOwner(device, journal);
                if (!String.Equals(Path.GetDirectoryName(journal), _directory, StringComparison.OrdinalIgnoreCase) ||
                    new FileInfo(journal).Length > 65536) throw new InvalidDataException("恢复路径无效。");
                string[] fields = File.ReadAllLines(journal);
                if (fields.Length != 4 || fields[0] != "PulseDrive F87 board recovery" || fields[1] != device.DescriptorIdentity)
                    throw new InvalidDataException("键盘恢复记录无效。");
                F87Board original = F87Board.Decode(Convert.FromBase64String(fields[2]));
                F87Board desired = F87Board.Decode(Convert.FromBase64String(fields[3]));
                original.CheckBinding(device);
                CheckChanges(original, desired);
                if (journal.EndsWith(".music.recovery", StringComparison.OrdinalIgnoreCase))
                {
                    if (original.Changes(desired).Length != 0) throw new InvalidDataException("音乐恢复记录异常。");
                    await EndMusic(op, original, journal).ConfigureAwait(false);
                    return;
                }
                await Restore(op, original, desired, journal).ConfigureAwait(false);
            }
        }
    }
}
