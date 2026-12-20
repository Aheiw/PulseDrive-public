using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using PulseDrive.Core.Devices.Aula;
using PulseDrive.Core.Profiles;
using PulseDrive.Core.Protocols.Aula;
using PulseDrive.Core.Transport;

namespace PulseDrive.Core.Tests
{
    internal static class F87BoardTests
    {
        internal static void Run(Action<bool, string> check)
        {
            Fake fake = new Fake();
            string path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
            TimeSpan limit = TimeSpan.FromSeconds(20);
            CancellationToken token = CancellationToken.None;
            F87BoardService service = new F87BoardService(fake, path);
            try
            {
                F87Board state = service.ReadAsync(fake.Device, limit, token).GetAwaiter().GetResult();
                check(fake.Writes == 0 && fake.MacroReads == 16, "two complete backup passes");
                F87OfficialSpectrumProcessor spectrum = new F87OfficialSpectrumProcessor(1.5, 2);
                float[] sine1k = new float[2048 * 2];
                for (int s = 0; s < 2048; s++)
                {
                    float v = (float)Math.Sin(2.0 * Math.PI * 1000.0 * s / 48000.0) * 0.6f;
                    sine1k[s * 2] = v;
                    sine1k[s * 2 + 1] = v;
                }
                int[] bands1k = spectrum.ProcessPcmFloat(sine1k, sine1k.Length, 2, 48000);
                check(bands1k.Length == 23 && bands1k[12] > bands1k[0] && bands1k[12] > bands1k[22] &&
                    bands1k.All(b => b >= 0 && b <= 100), "official 23-band FFT peaks at 1000Hz");
                HashSet<string> patterns = new HashSet<string>();
                for (int mode = 1; mode <= 11; mode++)
                {
                    F87Music music = new F87Music(mode, null, 1, .25);
                    string pattern = "";
                    for (int step = 0; step < 48; step++)
                    {
                        byte[] payload = step % 2 == 0
                            ? music.Render((step % 9) / 8.0)
                            : music.RenderBands(bands1k);
                        pattern += Convert.ToBase64String(payload);
                        HashSet<byte> seen = new HashSet<byte>();
                        int pos = 0;
                        while (pos + 4 <= payload.Length)
                        {
                            int n = payload[pos + 3];
                            pos += 4;
                            for (int i = 0; i < n; i++)
                                if (!seen.Add(payload[pos++])) throw new Exception("duplicate LED");
                        }
                        check(payload.Length <= 200 && (payload.Length == 3 || pos == payload.Length), "bounded RGB groups");
                    }
                    check(patterns.Add(pattern), "distinct music pattern");
                }
                using (CancellationTokenSource stop = new CancellationTokenSource())
                {
                    fake.OnMusic = delegate { stop.Cancel(); };
                    service.PlayMusicAsync(fake.Device, new F87Music(1, 0xF03030, 1, 0), () => bands1k, stop.Token)
                        .GetAwaiter().GetResult();
                    check(fake.MusicCount == 2 && fake.MusicStopped && state.Changes(fake.Snapshot()).Length == 0 &&
                        !File.Exists(DeviceWriteRecovery.GetPath(fake.Device)), "stop restores music without persistent edits");
                }
                fake.OnMusic = delegate
                {
                    fake.Offline = true;
                    throw new IOException("music device disconnected");
                };
                Reject<IOException>(() => service.PlayMusicAsync(fake.Device,
                    new F87Music(2, null, 1, 0), () => .8, token).GetAwaiter().GetResult(),
                    check, "music disconnect preserves interrupted transaction");
                F87RecoveryService musicRecovery = new F87RecoveryService(fake, path, path);
                check(musicRecovery.Inspect(fake.Device) == F87RecoveryKind.Board &&
                    File.Exists(DeviceWriteRecovery.GetPath(fake.Device)),
                    "new recovery service identifies interrupted music");
                fake.Offline = false;
                fake.OnMusic = null;
                fake.Blocks[5][3]++;
                Reject<InvalidDataException>(() => musicRecovery.RecoverAsync(fake.Device,
                    F87RecoveryKind.Board, limit, token).GetAwaiter().GetResult(),
                    check, "music recovery refuses unrelated board edits");
                check(File.Exists(DeviceWriteRecovery.GetPath(fake.Device)) && fake.Writes == 0,
                    "music mismatch retains journal without overwriting configuration");
                fake.Blocks[5][3]--;
                musicRecovery.RecoverAsync(fake.Device, F87RecoveryKind.Board, limit, token).GetAwaiter().GetResult();
                check(musicRecovery.Inspect(fake.Device) == F87RecoveryKind.None && fake.MusicStopped &&
                    state.Changes(fake.Snapshot()).Length == 0 && fake.Writes == 0,
                    "recreated service stops music and verifies original board without persistent edits");
                byte[] encoded = state.Encode();
                check(F87Board.Decode(encoded).Changes(state).Length == 0, "keyboard backup roundtrip");
                F87BoardLibrary profiles = new F87BoardLibrary(Path.Combine(path, "profiles"));
                profiles.Add("One", state);
                profiles.Rename("One", "Two");
                profiles.Add("Copy", profiles.Load("Two"));
                check(profiles.List().Count == 2 && profiles.Load("Copy").Changes(state).Length == 0,
                    "complete profiles save copy and rename");
                Reject<IOException>(() => profiles.Add("Copy", state), check, "profile does not overwrite");
                Reject<ArgumentException>(() => profiles.Add("../escape", state), check, "profile path is bounded");
                profiles.Delete("Copy");
                encoded[48] ^= 1;
                F87Board.SaveNew(Path.Combine(path, "profiles", "Broken.pdf87raw"), encoded);
                check(profiles.List().Count == 2 && profiles.List().Count(e => e.Error != null) == 1,
                    "damaged profile does not block healthy files");
                profiles.Delete("Broken");
                Reject<InvalidDataException>(() => F87Board.Decode(encoded), check, "backup digest");
                byte[] led = state.Led;
                foreach (var mode in F87ProOfficialLightingCatalog.All)
                {
                    byte[] changed = F87ProWiredLightingService.EditEffect(led, mode.Index,
                        mode.Speed != 0 ? (int?)3 : null, mode.Light != 0 ? (int?)4 : null,
                        mode.Color != 0 ? (int?)7 : null, false);
                    check(changed[9] == (mode.IsCustom ? 1 : 0) && changed[10] == mode.HardwareId,
                        "official mode and custom flag " + mode.Index);
                    int field = 58 + 2 * (mode.Index - 1);
                    check(changed.Where((b, i) => i != field && i != field + 1 && i != 9 && i != 10 && b != led[i]).Count() == 0,
                        "mode preserves unrelated fields");
                    if (mode.Speed != 0) check(changed[field] == 3, "speed field");
                    if (mode.Light != 0) check(changed[field + 1] == (mode.Color != 0 ? 71 : 64), "brightness and color");
                }
                Reject<ArgumentOutOfRangeException>(() => F87ProWiredLightingService.EditEffect(
                    led, 1, 2, 1, null, false), check, "static speed rejected");
                F87Macro macro = new F87Macro("test", 130, F87MacroLoopMode.FixedCount, 4,
                    new[] { new F87MacroEvent(0, F87MacroAction.KeyDown, "A"),
                        new F87MacroEvent(100, F87MacroAction.KeyUp, "A") });
                F87KeyAssignmentDraft draft = F87KeyAssignmentDraft.CreateOfficialBaseline();
                draft.Set(F87KeyAssignmentLayer.Fn1, 29, new F87KeyAssignment(F87KeyAssignmentKind.Macro, "test"));
                F87Board next = state.Assign(draft, F87KeyAssignmentLayer.Fn1, new[] { 29 }, new[] { macro });
                check(next.Matrix(true).Skip(360).Take(4).SequenceEqual(new byte[] { 3, 1, 4, 0 }) &&
                    state.Matrix(false).SequenceEqual(next.Matrix(false)), "FN1 binding leaves KEY unchanged");
                check(F87Board.Records(next.Block(0)).Single().Skip(9)
                    .SequenceEqual(new byte[] { 128, 0, 100, 4, 0, 0, 30, 4 }), "macro delay, type, press and release");
                F87Macro edited = new F87Macro("test", 120, F87MacroLoopMode.Once, 1,
                    new[] { new F87MacroEvent(0, F87MacroAction.KeyDown, "鼠标中键"),
                        new F87MacroEvent(15, F87MacroAction.KeyDown, "A"),
                        new F87MacroEvent(45, F87MacroAction.Wheel, -2),
                        new F87MacroEvent(60, F87MacroAction.KeyUp, "A"),
                        new F87MacroEvent(100, F87MacroAction.KeyUp, "鼠标中键") });
                edited = F87MacroCodec.Deserialize(F87MacroCodec.Serialize(edited));
                F87Board replaced = next.Assign(draft, F87KeyAssignmentLayer.Fn1, new[] { 29 }, new[] { edited });
                check(F87Board.Records(replaced.Block(0)).Single().Skip(9).SequenceEqual(new byte[] {
                    0xA0, 0, 15, 4, 128, 0, 30, 4, 0x50, 0, 15, 254, 0, 0, 40, 4, 0x20, 0, 20, 4 }),
                    "replace single-owner macro, independent mouse and keyboard presses");
                draft.Set(F87KeyAssignmentLayer.Key, 29, new F87KeyAssignment(F87KeyAssignmentKind.Macro, "test"));
                F87Board shared = next.Assign(draft, F87KeyAssignmentLayer.Key, new[] { 29 }, new[] { macro });
                F87Board split = shared.Assign(draft, F87KeyAssignmentLayer.Fn1, new[] { 29 }, new[] { edited });
                check(F87Board.Records(split.Block(0)).Count == 2 && split.Matrix(false)[363] == 0 &&
                    split.Matrix(true)[363] == 1 && F87Board.Records(split.Block(0))[0].SequenceEqual(F87Board.EncodeMacro(macro)),
                    "shared macro preserved across layers");
                draft.Set(F87KeyAssignmentLayer.Fn1, 29, new F87KeyAssignment(F87KeyAssignmentKind.Builtin, "Disable"));
                check(split.Assign(draft, F87KeyAssignmentLayer.Fn1, new[] { 29 }, null).Matrix(true).Skip(360).Take(4)
                    .All(b => b == 0), "explicit disable differs from unassigned draft");
                byte[] disabledSource = new byte[16];
                disabledSource[0] = 0xA2;
                disabledSource[3] = 8;
                byte[] disabledMatrix;
                string disabledEvidence;
                check(F87OfficialRecordCodec.TryConvert(disabledSource, out disabledMatrix, out disabledEvidence) &&
                    disabledMatrix.All(b => b == 0), "official disable source conversion");
                foreach (string action in new[] { "Back", "Forward", "DoubleClick" })
                {
                    draft.Set(F87KeyAssignmentLayer.Key, 29, new F87KeyAssignment(F87KeyAssignmentKind.MouseButton, action));
                    byte[] key = state.Assign(draft, F87KeyAssignmentLayer.Key, new[] { 29 }, null).Matrix(false);
                    check(key[360] == 1 && key[361] == (action == "Back" ? 4 : action == "Forward" ? 5 : 1) &&
                        key[362] == (action == "DoubleClick" ? 2 : 1), "mouse action " + action);
                }
                for (int slot = 0; slot < 91; slot++)
                {
                    byte[] palette = F87ProWiredRgbLightingService.CreateCandidate(state.Palette, slot, new F87RgbColor(3, 7, 9));
                    check(state.WithPalette(palette).Palette.Skip(21 + slot * 3).Take(3).SequenceEqual(new byte[] { 3, 7, 9 }) &&
                        palette.Count(b => b != 0) == 5, "single palette slot " + slot);
                }
                next = next.WithColors(new Dictionary<int, F87RgbColor> { { 90, new F87RgbColor(21, 55, 13) } }, true);
                string file = service.ApplyAsync(fake.Device, state, next, limit, token).GetAwaiter().GetResult();
                check(F87Board.Load(file).Changes(state).Length == 0 && next.Changes(fake.Snapshot()).Length == 0,
                    "multi-block apply with complete original on disk");
                int writes = fake.Writes;
                Reject<InvalidOperationException>(() => service.ApplyAsync(fake.Device, state, next, limit, token)
                    .GetAwaiter().GetResult(), check, "stale board");
                check(writes == fake.Writes, "stale did not write");
                service.ApplyAsync(fake.Device, next, F87Board.Load(file), limit, token).GetAwaiter().GetResult();
                check(state.Changes(fake.Snapshot()).Length == 0, "explicit restore");
                fake.Fault = fake.Writes + 1;
                Reject<IOException>(() => service.ApplyAsync(fake.Device, state, next, limit, token)
                    .GetAwaiter().GetResult(), check, "ambiguous macro write");
                check(state.Changes(fake.Snapshot()).Length == 0 && !File.Exists(DeviceWriteRecovery.GetPath(fake.Device)),
                    "automatic rollback");
                fake.Disconnect = true;
                fake.Fault = fake.Writes + 1;
                Reject<IOException>(() => service.ApplyAsync(fake.Device, state, next, limit, token)
                    .GetAwaiter().GetResult(), check, "disconnected rollback");
                F87RecoveryService recovery = new F87RecoveryService(fake, path, path);
                check(recovery.Inspect(fake.Device) == F87RecoveryKind.Board, "interrupted transaction identified");
                fake.Offline = false;
                Reject<InvalidOperationException>(() => service.ApplyAsync(fake.Device, state, next, limit, token)
                    .GetAwaiter().GetResult(), check, "blocked before recovery");
                fake.Blocks[3][1]++;
                Reject<InvalidDataException>(() => recovery.RecoverAsync(fake.Device, F87RecoveryKind.Board, limit, token)
                    .GetAwaiter().GetResult(), check, "external change prevents recovery");
                fake.Blocks[3][1]--;
                recovery.RecoverAsync(fake.Device, F87RecoveryKind.Board, limit, token).GetAwaiter().GetResult();
                check(recovery.Inspect(fake.Device) == F87RecoveryKind.None && state.Changes(fake.Snapshot()).Length == 0,
                    "new service restored all pages");
                fake.Identity[0]++;
                Reject<InvalidDataException>(() => service.ReadAsync(fake.Device, limit, token).GetAwaiter().GetResult(),
                    check, "wrong fingerprint");
                Reject<OperationCanceledException>(() => service.ReadAsync(fake.Device, limit, new CancellationToken(true))
                    .GetAwaiter().GetResult(), check, "cancelled read");
                Reject<TimeoutException>(() => service.ReadAsync(fake.Device, TimeSpan.FromMilliseconds(1), token)
                    .GetAwaiter().GetResult(), check, "bounded read");
            }
            finally
            {
                File.Delete(DeviceWriteRecovery.GetPath(fake.Device));
                if (Directory.Exists(path)) Directory.Delete(path, true);
            }
        }

        private static void Reject<T>(Action action, Action<bool, string> check, string name) where T : Exception
        {
            try { action(); }
            catch (T) { check(true, name); return; }
            check(false, name);
        }

        private sealed class Fake : IHidFeatureReportTransport
        {
            internal readonly HidEndpoint Device = new HidEndpoint("board-" + Guid.NewGuid().ToString("N"),
                0x258A, 0x010C, 0xFF00, 1, 0, 0, 520);
            internal readonly byte[][] Blocks = F87Board.Sizes.Select(n => new byte[n]).ToArray();
            internal readonly byte[] Identity = { 3, 0, 0, 0, 1, 11 };
            internal int Writes, Fault, MacroReads;
            internal int MusicCount;
            internal Action OnMusic;
            internal bool MusicStopped;
            internal bool Disconnect, Offline;
            private byte[] _pending;

            internal Fake()
            {
                foreach (int i in new[] { 1, 2, 4, 5 })
                {
                    int pos = i == 4 ? 506 : Blocks[i].Length - 2;
                    Blocks[i][pos] = 90;
                    Blocks[i][pos + 1] = 165;
                }
                Blocks[5][10] = 1;
                Blocks[5][24] = 10;
            }
            internal F87Board Snapshot() { return new F87Board(Device, Blocks); }
            public Task SetFeatureReportAsync(HidEndpoint ep, byte[] report, TimeSpan timeout, CancellationToken token)
            {
                if (Offline) throw new IOException("disconnected");
                if (report[1] == 8)
                {
                    MusicCount++;
                    MusicStopped = report[6] == 3 && report.Skip(8).Take(3).All(b => b == 0);
                    if (OnMusic != null) OnMusic();
                    return Task.FromResult(0);
                }
                int command = report[1] & 127;
                int block = command == 5 ? 0 : command == 3 ? 1 + report[2] :
                    command == 6 ? 3 : command == 10 ? 4 : command == 4 ? 5 : -1;
                if (report.Length != 520 || report[0] != 6 || (block < 0 && report[1] != 130))
                    throw new InvalidOperationException("unexpected board command");
                byte[] data = block == -1 ? Identity : Blocks[block];
                int length = report[6] + 256 * report[7];
                int offset = report[5] * 512;
                if (report[1] >= 128)
                {
                    if (block == 0) MacroReads++;
                    _pending = (byte[])report.Clone();
                    Buffer.BlockCopy(data, offset, _pending, 8, length);
                }
                else
                {
                    Buffer.BlockCopy(report, 8, data, offset, length);
                    if (++Writes == Fault) { Offline = Disconnect; throw new IOException("fault"); }
                }
                return Task.FromResult(0);
            }
            public Task<byte[]> GetFeatureReportAsync(HidEndpoint device, byte reportId, TimeSpan timeout, CancellationToken token)
            {
                return Task.FromResult(_pending);
            }
        }
    }
}
