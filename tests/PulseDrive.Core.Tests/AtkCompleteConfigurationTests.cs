using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using PulseDrive.Core.Devices.Atk;
using PulseDrive.Core.Profiles;
using PulseDrive.Core.Protocols.Atk;
using PulseDrive.Core.Transport;

namespace PulseDrive.Core.Tests
{
    internal static class AtkCompleteConfigurationTests
    {
        internal static void Run(Action<bool, string> check)
        {
            string directory = Path.Combine(Path.GetTempPath(), "PulseDrive-atk-complete-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            try
            {
                BackupRoundtripAndDrafts(directory, check);
                AlignedMacroTransactions(Path.Combine(directory, "aligned-macros"), check);
                LegacyMacroRecovery(Path.Combine(directory, "legacy-macro-recovery"), check);
                ProfileWorkflow(Path.Combine(directory, "profiles"), check);
                ApplyAndFailures(directory, check);
                PersistentRecovery(directory, check);
                ReadBoundaries(directory, check);
                CrossProcessCrashRecovery(directory, check);
            }
            finally { Directory.Delete(directory, true); }
        }

        private static void AlignedMacroTransactions(string directory, Action<bool, string> check)
        {
            Fake device = new Fake { RequireAlignedMacros = true };
            device.Endpoint = new HidEndpoint("atk-aligned-fixture", 0x3554, 0xF58F, 0xFF02, 2,
                17, 17, 0, new byte[] { 8 }, new byte[] { 8 }, null);
            DragonflyR1SeRawBackup baseline = Read(device, directory);
            List<DragonflyR1SeMouseMacroAction> actions = new List<DragonflyR1SeMouseMacroAction>();
            for (int i = 0; i < 69; i++)
                actions.Add(DragonflyR1SeMouseMacroCodec.CreateAction(1, i % 2 == 0, 4, 0, (ushort)(i + 1)));
            foreach (int count in Enumerable.Range(0, 70))
            {
                DragonflyR1SeConfigurationDraft draft = new DragonflyR1SeConfigurationDraft(baseline);
                draft.SetMacro(0, actions.Take(count).ToArray());
                IList<DragonflyR1SeRawWrite> writes = draft.CreateWrites();
                check(writes.All(w => DragonflyR1SeRawLayout.Chunks().Any(
                    c => c.Address == w.Address && c.Length == w.Original.Length)),
                    "macro upload uses count and action boundaries at length " + count);
                foreach (DragonflyR1SeRawWrite write in writes)
                    DragonflyR1SeConfigurationDraft.ValidateWrite(baseline, write);
            }
            DragonflyR1SeConfigurationDraft longest = new DragonflyR1SeConfigurationDraft(baseline);
            longest.SetMacro(0, actions);
            DragonflyR1SeConfigurationService service = Service(device, directory);
            service.ApplyAsync(device.Endpoint, longest, TimeSpan.FromSeconds(10), CancellationToken.None)
                .GetAwaiter().GetResult();
            DragonflyR1SeRawBackup changed = Read(device, directory);
            DragonflyR1SeMouseMacro parsed;
            check(DragonflyR1SeMouseMacroCodec.TryParseSlotData(0, changed.CopyRegion(0x300), out parsed) &&
                parsed.ActionCount == 69 && parsed.Actions.Last().Delay == 69,
                "long macro upload and readback work with an alignment-enforcing device");
            DragonflyR1SeRawBackup legacy = CreateLegacyBackup(baseline);
            service.ApplyAsync(device.Endpoint, DragonflyR1SeConfigurationDraft.Restore(changed, legacy),
                TimeSpan.FromSeconds(10), CancellationToken.None).GetAwaiter().GetResult();
            check(baseline.SameDeviceState(Read(device, directory)),
                "RAW1 backup restores through aligned writes and readback");
            device.Writes = 0;
            device.Fault = "ack";
            Expect<DragonflyR1SeConfigurationException>(() => service.ApplyAsync(device.Endpoint, longest,
                TimeSpan.FromSeconds(10), CancellationToken.None).GetAwaiter().GetResult(),
                check, "aligned macro ACK failure rolls back");
            check(baseline.SameDeviceState(Read(device, directory)) && !service.GetRecoveryStatus().IsWriteBlocked,
                "aligned macro rollback restores full original state");
        }

        private static void LegacyMacroRecovery(string directory, Action<bool, string> check)
        {
            for (int scenario = 0; scenario < 4; scenario++)
            {
                string root = Path.Combine(directory, scenario.ToString());
                Fake device = new Fake { RequireAlignedMacros = true };
                DragonflyR1SeRawBackup baseline = CreateLegacyBackup(Read(device, root));
                DragonflyR1SeConfigurationDraft draft = new DragonflyR1SeConfigurationDraft(baseline);
                draft.SetMacro(0, new[]
                {
                    DragonflyR1SeMouseMacroCodec.CreateAction(1, true, 4, 0, 10),
                    DragonflyR1SeMouseMacroCodec.CreateAction(1, false, 4, 0, 20)
                });
                byte[] target = baseline.CopyRegion(0x300);
                foreach (DragonflyR1SeRawWrite write in draft.CreateWrites())
                    Buffer.BlockCopy(write.Desired, 0, target, write.Address - 0x300, write.Desired.Length);
                List<DragonflyR1SeRawWrite> legacyWrites = new List<DragonflyR1SeRawWrite>();
                foreach (DragonflyR1SeRawRegion chunk in DragonflyR1SeRawLayout.LegacyChunks()
                    .Where(c => c.Address >= 0x300 && c.Address < 0x480))
                {
                    int offset = chunk.Address - 0x300;
                    byte[] original = baseline.CopyRegion(0x300).Skip(offset).Take(chunk.Length).ToArray();
                    byte[] desired = target.Skip(offset).Take(chunk.Length).ToArray();
                    if (!original.SequenceEqual(desired))
                        legacyWrites.Add(new DragonflyR1SeRawWrite(chunk.Address, original, desired));
                }
                int attempted = scenario == 2 ? 1 : legacyWrites.Count;
                if (scenario != 0)
                    foreach (DragonflyR1SeRawWrite write in legacyWrites.Take(attempted))
                        Buffer.BlockCopy(write.Desired, 0, device.Memory, write.Address, write.Desired.Length);
                DragonflyR1SeRecoveryStore store = new DragonflyR1SeRecoveryStore(Path.Combine(root, "recovery"));
                using (store.AcquireAsync(TimeSpan.FromSeconds(1), CancellationToken.None).GetAwaiter().GetResult())
                    store.Save(new DragonflyR1SeRecoveryRecord
                    {
                        Backup = baseline, Writes = legacyWrites, Attempted = attempted
                    }, false);
                DragonflyR1SeConfigurationService service = Service(device, root);
                if (scenario == 3)
                {
                    byte[] journal = File.ReadAllBytes(store.JournalPath);
                    device.Memory[0x54] ^= 1;
                    Expect<InvalidDataException>(() => service.RecoverCandidateAsync(device.Endpoint,
                        TimeSpan.FromSeconds(10), CancellationToken.None).GetAwaiter().GetResult(),
                        check, "legacy recovery refuses unrelated bytes before migration");
                    check(device.Writes == 0 && journal.SequenceEqual(File.ReadAllBytes(store.JournalPath)),
                        "refused legacy migration preserves journal and device");
                    device.Memory[0x54] ^= 1;
                    int attempts = 0;
                    device.BeforeWrite = delegate
                    {
                        if (++attempts == 2) throw new IOException("Interrupted aligned rollback.");
                    };
                    Expect<IOException>(() => service.RecoverCandidateAsync(device.Endpoint,
                        TimeSpan.FromSeconds(10), CancellationToken.None).GetAwaiter().GetResult(),
                        check, "legacy recovery may stop after one aligned rollback");
                    DragonflyR1SeRecoveryRecord migrated = store.Load();
                    check(device.Writes == 1 && migrated.Writes.All(w => DragonflyR1SeRawLayout.Chunks().Any(
                        c => c.Address == w.Address && c.Length == w.Original.Length)),
                        "canonical recovery journal is durable before first rollback");
                    device.BeforeWrite = null;
                }
                Service(device, root).RecoverCandidateAsync(device.Endpoint, TimeSpan.FromSeconds(10),
                    CancellationToken.None).GetAwaiter().GetResult();
                check(baseline.SameDeviceState(Read(device, root)) && !service.GetRecoveryStatus().IsWriteBlocked,
                    "RAW1 legacy macro journal restores through canonical reads and writes " + scenario);
                if (scenario == 0) check(device.Writes == 0, "already restored legacy journal needs no output");
            }
        }

        private static void ProfileWorkflow(string directory, Action<bool, string> check)
        {
            Fake wired = new Fake();
            wired.Endpoint = new HidEndpoint("atk-profile-fixture", 0x3554, 0xF58F, 0xFF02, 2,
                17, 17, 0, new byte[] { 8 }, new byte[] { 8 }, null);
            AtkMouseProfile profile = new AtkMouseProfile { Rate = 500, Count = 5, Current = 2,
                Debounce = 8, Sleep = 900, MotionSync = true, Ripple = false, Linear = true };
            profile.X[0] = 800;
            profile.LiftOff = 2;
            profile.FarDistance = true;
            profile.Indicator = true;
            profile.IndicatorEffect = 2;
            profile.Speed = 5;
            profile.Brightness = 128;
            profile.Colors[7] = 0xAC38EB;
            wired.Memory[10] = 1;
            wired.Memory[11] = 0x54;
            for (int address = 0x2C; address < 0x4C; address += 4) wired.Memory[address + 3] = 0x55;
            for (int address = 0x4C; address < 0x54; address += 2) wired.Memory[address + 1] = 0x55;
            profile.Y[0] = 18000;
            profile.Buttons[3] = 13;
            profile.Shortcuts[3] = new[] { 0xE0, 6 };
            profile.Buttons[4] = 20;
            profile.Repeats[4] = 254;
            profile.Macros[6] = new List<AtkMouseStep>
            {
                new AtkMouseStep { Key = 4, Down = true, Delay = 55 },
                new AtkMouseStep { Key = 4, Down = false, Delay = 80 }
            };
            string path = Path.Combine(directory, "profile.pdatk");
            profile.Save(path);
            profile = AtkMouseProfile.Load(path);
            DragonflyR1SeRawBackup backup = Read(wired, directory);
            foreach (int address in new[] { 0x110, 0x472, 0x300, 0x47F })
            {
                wired.Memory[address] ^= 1;
                DragonflyR1SeRawBackup altered = Read(wired, directory);
                Expect<InvalidDataException>(() => DragonflyR1SeConfigurationDraft.Restore(backup, altered),
                    check, "preserve unknown slot bytes " + address);
                wired.Memory[address] ^= 1;
            }
            Expect<InvalidDataException>(() => new DragonflyR1SeConfigurationDraft(backup).SetButton(2,
                DragonflyR1SeMouseButtonCodec.CreateProfileKey(0)), check, "older firmware profile gate");
            wired.Major = 2;
            wired.Minor = 0x11;
            DragonflyR1SeRawBackup newer = Read(wired, directory);
            AtkMouseProfile specials = new AtkMouseProfile();
            specials.Buttons[1] = 21;
            specials.Buttons[2] = 22;
            specials.Buttons[3] = 23;
            specials.FireInterval[3] = 24;
            specials.FireTimes[3] = 3;
            specials.Buttons[4] = 27;
            specials.Buttons[5] = 13;
            specials.Shortcuts[5] = new[] { 0x10CD, 0x2010 };
            DragonflyR1SeConfigurationService specialService = Service(wired, directory);
            specialService.ApplyAsync(wired.Endpoint, specials.CreateDraft(newer), TimeSpan.FromSeconds(10),
                CancellationToken.None).GetAwaiter().GetResult();
            AtkMouseProfile restoredSpecials = AtkMouseProfile.FromBackup(Read(wired, directory));
            check(restoredSpecials.FireInterval[3] == 24 && restoredSpecials.FireTimes[3] == 3 &&
                restoredSpecials.Buttons[1] == 21 && restoredSpecials.Buttons[2] == 22 && restoredSpecials.Buttons[4] == 27 &&
                restoredSpecials.Shortcuts[5][0] == 0x10CD && restoredSpecials.Shortcuts[5][1] == 0x2010,
                "firepower, horizontal scroll, profile key, media and mouse chord");
            specialService.ApplyAsync(wired.Endpoint, DragonflyR1SeConfigurationDraft.Restore(Read(wired, directory), newer),
                TimeSpan.FromSeconds(10), CancellationToken.None).GetAwaiter().GetResult();
            wired.Major = 1;
            wired.Minor = 2;
            wired.Writes = 0;
            DragonflyR1SeConfigurationDraft draft = profile.CreateDraft(backup);
            check(draft.ChangedBlockCount > 0 && profile.Shortcuts[3][0] == 224, "profile survives serialization");
            DragonflyR1SeConfigurationService service = Service(wired, directory);
            DragonflyR1SeConfigurationResult result = service.ApplyAsync(wired.Endpoint, draft,
                TimeSpan.FromSeconds(10), CancellationToken.None).GetAwaiter().GetResult();
            check(result.Changed && File.Exists(result.BackupPath) && wired.Writes == draft.ChangedBlockCount,
                "wired UI path checks all blocks and backs up before writing");
            check(result.Configuration.SameDeviceState(Read(wired, directory)) &&
                result.Configuration.CopyRegion(0xA9)[0] == 8,
                "apply returns the complete verified state for the editor's next baseline");
            DragonflyR1SeConfigurationDraft next = AtkMouseProfile.FromBackup(result.Configuration)
                .CreateDraft(result.Configuration);
            DragonflyR1SeConfigurationResult unchanged = service.ApplyAsync(wired.Endpoint, next,
                TimeSpan.FromSeconds(10), CancellationToken.None).GetAwaiter().GetResult();
            check(!unchanged.Changed && unchanged.BackupPath == null &&
                unchanged.Configuration.SameDeviceState(result.Configuration),
                "no-op application keeps a verified complete baseline");
            wired.Memory[0xA9] = 4;
            wired.Memory[0xAA] = 0x51;
            int beforeStale = wired.Writes;
            Expect<InvalidOperationException>(() => service.ApplyAsync(wired.Endpoint, next,
                TimeSpan.FromSeconds(10), CancellationToken.None).GetAwaiter().GetResult(),
                check, "post-apply baseline refuses later device edits");
            check(wired.Writes == beforeStale, "post-apply stale editor cannot overwrite newer settings");
            wired.Memory[0xA9] = 8;
            wired.Memory[0xAA] = 0x4D;
            check(wired.Memory[0x160] == 4 && wired.Memory[0x161] == 128 && wired.Memory[0x162] == 1 &&
                wired.Memory[0x164] == 129 && wired.Memory[0x165] == 6, "Ctrl+C UI profile matches official order");
            check(wired.Memory[0x70] == 6 && wired.Memory[0x71] == 6 && wired.Memory[0x72] == 254 &&
                wired.Memory[0xC1F] == 2, "last macro slot content and binding");
            int sent = wired.Writes;
            Expect<InvalidOperationException>(delegate
            {
                service.ApplyAsync(wired.Endpoint, draft, TimeSpan.FromSeconds(10), CancellationToken.None).GetAwaiter().GetResult();
            }, check, "stale complete profile rejected");
            check(sent == wired.Writes, "stale UI profile never writes");
            DragonflyR1SeRawBackup modified = Read(wired, directory);
            AtkMouseProfile loaded = AtkMouseProfile.FromBackup(modified);
            check(loaded.LiftOff == 2 && loaded.FarDistance == true && loaded.Indicator == true && loaded.Speed == 5 &&
                loaded.Brightness == 128 && loaded.Colors[7] == 0xAC38EB && wired.Memory[0x48] == 0xAC &&
                wired.Memory[0x49] == 0x38 && wired.Memory[0x4A] == 0xEB, "LOD and indicator bytes decode");
            check(loaded.Macros[6][1].Delay == 80 && loaded.Repeats[4] == 254 && loaded.Shortcuts[3][0] == 224 &&
                loaded.CreateDraft(modified).ChangedBlockCount == 0, "device editor lossless import");
            service.ApplyAsync(wired.Endpoint, DragonflyR1SeConfigurationDraft.Restore(modified,
                DragonflyR1SeRawBackupFile.Load(result.BackupPath)), TimeSpan.FromSeconds(10),
                CancellationToken.None).GetAwaiter().GetResult();
            check(backup.SameDeviceState(Read(wired, directory)), "file restore undoes macro tails, shortcuts and settings");
            service.SwitchProfileAsync(wired.Endpoint, backup, 2, TimeSpan.FromSeconds(8), CancellationToken.None)
                .GetAwaiter().GetResult();
            DragonflyR1SeRawBackup switched = Read(wired, directory);
            check(switched.ProfileIndex == 2, "switch and recheck profile");
            Expect<InvalidDataException>(() => DragonflyR1SeConfigurationDraft.Restore(switched, backup),
                check, "cannot restore into a different slot");
            wired.Fault = "switchack";
            Expect<DragonflyR1SeConfigurationException>(() => service.SwitchProfileAsync(wired.Endpoint, switched,
                0, TimeSpan.FromSeconds(8), CancellationToken.None).GetAwaiter().GetResult(), check, "switch ACK failure");
            check(switched.SameDeviceState(Read(wired, directory)) && !service.GetRecoveryStatus().IsWriteBlocked,
                "failed switch restores verified previous profile");
            service.SwitchProfileAsync(wired.Endpoint, switched, 1, TimeSpan.FromSeconds(8), CancellationToken.None)
                .GetAwaiter().GetResult();
            wired.Memory[0x54] ^= 1;
            DragonflyR1SeRawBackup foreign = Read(wired, directory);
            Expect<InvalidDataException>(delegate { DragonflyR1SeConfigurationDraft.Restore(foreign, backup); },
                check, "reserved setting change cannot drive restore");
            for (int i = 0; i < 6; i++) profile.Buttons[i] = 12;
            Expect<InvalidDataException>(delegate { profile.CreateDraft(backup); }, check, "cannot lose last primary button");
            profile.Macros[6].RemoveAt(1);
            Expect<InvalidDataException>(profile.Validate, check, "held key rejected");
            profile.Macros[6] = null;
            profile.X[0] = null;
            Expect<InvalidDataException>(profile.Validate, check, "incomplete DPI axes rejected");
        }

        private static void BackupRoundtripAndDrafts(string directory, Action<bool, string> check)
        {
            Fake device = new Fake();
            DragonflyR1SeRawBackup backup = Read(device, directory);
            check(backup.Identity.Mid == 0x1F && backup.ProfileIndex == 1, "complete backup binds actual identity and profile");
            check(backup.ObservedFrameCount == DragonflyR1SeRawLayout.Chunks().Count,
                "complete backup contains every canonical read chunk");
            check(DragonflyR1SeRawLayout.ConfigurationRegions.Count == 32 &&
                backup.ObservedFrameCount == 318, "fixed complete layout has 32 regions and 318 aligned read frames");
            check(device.ReadAddresses.Contains(0x474) && !device.ReadAddresses.Contains(0x472),
                "full macro reads align with official action blocks");
            int totalBytes = 0;
            foreach (DragonflyR1SeRawRegion region in DragonflyR1SeRawLayout.ConfigurationRegions)
                totalBytes += region.Length;
            check(totalBytes == 2948, "fixed EEPROM scope contains 2948 exact bytes including seven full slots");
            // Constructed from the fixed official envelope/address table, not a captured hardware response.
            DragonflyR1SeRawRegion lastChunk = DragonflyR1SeRawLayout.Chunks().Last();
            byte[] last = DragonflyR1SeRawLayout.Request(8, lastChunk.Address, lastChunk.Length, null);
            check(lastChunk.Address == 0xD7E && lastChunk.Length == 2 &&
                DragonflyR1SeRawLayout.ValidChecksum(last),
                "last full-slot read ends exactly at 0D80");
            byte[] auxiliary = backup.CopyFarDistanceReport();
            auxiliary[6] ^= 1;
            check(backup.CopyFarDistanceReport()[6] == 0 && backup.CopyDongleLightReport()[1] == 0x19,
                "auxiliary read-only state is preserved immutably");
            for (int slot = 0; slot < 7; slot++)
            {
                byte[] raw = backup.CopyRegion(0x300 + slot * 384);
                check(raw.Length == 384 && raw[0] == 0xA0 + slot && raw[383] == 0x70 + slot,
                    "full macro slot includes nonzero unknown header and last tail byte " + slot);
                raw[383] = 0;
                check(backup.CopyRegion(0x300 + slot * 384)[383] == 0x70 + slot, "raw backup is immutable " + slot);
            }
            byte[] encoded = DragonflyR1SeRawBackupFile.Encode(backup);
            check(encoded.Length == 5575 && Encoding.ASCII.GetString(encoded, 0, 8) == "PDR1RAW2",
                "version two raw backup preserves every aligned response frame");
            DragonflyR1SeRawBackup imported = DragonflyR1SeRawBackupFile.Decode(encoded);
            check(backup.SameDeviceState(imported), "raw binary format roundtrips byte-exact");
            DragonflyR1SeRawBackup legacy = CreateLegacyBackup(backup);
            byte[] legacyBytes = DragonflyR1SeRawBackupFile.Encode(legacy);
            check(legacyBytes.Length == 5337 && Encoding.ASCII.GetString(legacyBytes, 0, 8) == "PDR1RAW1" &&
                DragonflyR1SeRawBackupFile.Decode(legacyBytes).SameDeviceState(backup),
                "version one mouse backups remain readable");
            check(encoded.Length < DragonflyR1SeRawBackupFile.MaximumFileLength,
                "complete backup stays within its fixed parser bound");
            string path = Path.Combine(directory, "roundtrip.pdr1raw");
            DragonflyR1SeRawBackupFile.Save(path, backup);
            check(backup.SameDeviceState(DragonflyR1SeRawBackupFile.Load(path)), "durable backup reloads and validates");
            Expect<IOException>(delegate { DragonflyR1SeRawBackupFile.Save(path, backup); }, check, "backup cannot overwrite existing evidence");
            foreach (int position in new[] { 0, 20, 110, encoded.Length / 2, encoded.Length - 1 })
            {
                byte[] corrupt = (byte[])encoded.Clone();
                corrupt[position] ^= 1;
                Expect<InvalidDataException>(delegate { DragonflyR1SeRawBackupFile.Decode(corrupt); }, check, "corrupt backup rejected " + position);
            }
            Expect<InvalidDataException>(delegate { DragonflyR1SeRawBackupFile.Decode(new byte[20000]); }, check, "backup size bound");
            byte[] truncated = new byte[encoded.Length - 1];
            Buffer.BlockCopy(encoded, 0, truncated, 0, truncated.Length);
            Expect<InvalidDataException>(delegate { DragonflyR1SeRawBackupFile.Decode(truncated); }, check, "truncated backup rejected");
            byte[] body = DragonflyR1SeRawBackupFile.ValidateDigest(encoded, 16384);
            // Header=8+8+32+85+4; duplicate frame has a valid file digest but wrong canonical address.
            Buffer.BlockCopy(body, 137, body, 154, 17);
            Expect<InvalidDataException>(delegate
            {
                DragonflyR1SeRawBackupFile.Decode(DragonflyR1SeRawBackupFile.AppendDigest(body));
            }, check, "duplicate/missing canonical frame rejected despite valid file digest");
            DragonflyR1SeConfigurationDraft draft = new DragonflyR1SeConfigurationDraft(backup);
            draft.SetDpi(1, 10100, 18000);
            draft.SetDebounce(8);
            draft.SetMotionSync(true);
            draft.SetSleepSeconds(120);
            draft.SetReportRate(500);
            draft.SetButton(3, DragonflyR1SeMouseButtonCodec.CreateMacroReference(6, 0xFE));
            draft.SetMacro(6, new[]
            {
                DragonflyR1SeMouseMacroCodec.CreateAction(1, true, 4, 0, 1),
                DragonflyR1SeMouseMacroCodec.CreateAction(1, false, 4, 0, 65535)
            });
            draft.SetShortcut(4, new[]
            {
                DragonflyR1SeMouseShortcutCodec.CreateAction(1, true, 5, 0),
                DragonflyR1SeMouseShortcutCodec.CreateAction(1, false, 5, 0)
            });
            IList<DragonflyR1SeRawWrite> writes = draft.CreateWrites();
            check(writes.Count > 7, "button DPI macro shortcut performance generate bounded draft writes");
            int macroWrites = 0;
            foreach (DragonflyR1SeRawWrite write in writes)
            {
                DragonflyR1SeConfigurationDraft.ValidateWrite(backup, write);
                if (write.Address >= 0xC00)
                {
                    macroWrites++;
                    check(write.Address + write.Desired.Length <= 0xD80, "macro draft stays inside slot six");
                }
                check(write.Address != 0x54 && write.Address != 0xB3 && write.Address != 0xBD,
                    "model-dependent values stay read-only");
            }
            check(macroWrites > 0 && writes[writes.Count - 1].Address == 0x70,
                "macro/shortcut upload precedes button binding");
            Expect<InvalidDataException>(delegate
            {
                DragonflyR1SeConfigurationDraft.ValidateWrite(backup,
                    new DragonflyR1SeRawWrite(0xB3, new byte[2], new byte[] { 1, 0x54 }));
            }, check, "no journal can enable a model-dependent performance setter");
            check(backup.CopyRegion(0xC00)[0] == 0xA6 && backup.CopyRegion(0xC00)[383] == 0x76,
                "draft does not mutate backup");
            Expect<ArgumentOutOfRangeException>(delegate { draft.SetDebounce(7); }, check, "unsupported debounce rejected offline");
            Expect<ArgumentOutOfRangeException>(delegate { draft.SetDpi(1, 199, 800); }, check, "unsupported DPI rejected offline");
            List<DragonflyR1SeMouseMacroAction> oversized = new List<DragonflyR1SeMouseMacroAction>();
            for (int i = 0; i < 70; i++) oversized.Add(DragonflyR1SeMouseMacroCodec.CreateAction(1, true, 4, 0, 1));
            Expect<ArgumentOutOfRangeException>(delegate { draft.SetMacro(0, oversized); }, check,
                "overflowing official seventy-action writer cannot become a candidate transaction");
        }

        private static void ApplyAndFailures(string directory, Action<bool, string> check)
        {
            string root = Path.Combine(directory, "apply");
            Fake device = new Fake();
            DragonflyR1SeRawBackup backup = Read(device, root);
            DragonflyR1SeConfigurationService service = Service(device, root);
            DragonflyR1SeConfigurationDraft draft = new DragonflyR1SeConfigurationDraft(backup);
            draft.SetDebounce(8);
            draft.SetDpi(1, 800, 1600);
            draft.SetButton(3, DragonflyR1SeMouseButtonCodec.CreateWheelAction(2));
            draft.SetMacro(6, new[]
            {
                DragonflyR1SeMouseMacroCodec.CreateAction(1, true, 6, 0, 13),
                DragonflyR1SeMouseMacroCodec.CreateAction(1, false, 6, 0, 42)
            });
            draft.SetShortcut(4, new[]
            {
                DragonflyR1SeMouseShortcutCodec.CreateAction(1, true, 7, 0),
                DragonflyR1SeMouseShortcutCodec.CreateAction(1, false, 7, 0)
            });
            int expectedWrites = draft.CreateWrites().Count;
            device.BeforeWrite = delegate
            {
                check(service.GetRecoveryStatus().IsWriteBlocked, "journal is durable before every possible write");
                check(Directory.GetFiles(root, "*.pdr1raw").Length == 1, "complete backup exists before output");
                check(DragonflyR1SeRawBackupFile.Load(Directory.GetFiles(root, "*.pdr1raw")[0]).SameDeviceState(backup),
                    "backup before write is fully verifiable");
            };
            DragonflyR1SeConfigurationResult result = service.ApplyCandidateAsync(device.Endpoint, draft,
                TimeSpan.FromSeconds(10), CancellationToken.None).GetAwaiter().GetResult();
            check(result.Changed && device.Writes == expectedWrites && !service.GetRecoveryStatus().IsWriteBlocked,
                "candidate success verifies all bytes and clears journal");
            check(device.Memory[0xA9] == 8 && device.Memory[0x6C] == 11 &&
                device.Memory[0x6D] == 2 && device.Memory[0x6B] == backup.CopyRegion(0x68)[3],
                "minimal fields change and neighboring button is preserved");
            byte[] macroRaw = new byte[384];
            Buffer.BlockCopy(device.Memory, 0xC00, macroRaw, 0, 384);
            DragonflyR1SeMouseMacro macro;
            check(DragonflyR1SeMouseMacroCodec.TryParseSlotData(6, macroRaw, out macro) &&
                macro.ActionCount == 2 && macro.Actions[1].DelayMilliseconds == 42 &&
                macroRaw[0] == 0xA6 && macroRaw[383] == 0x76,
                "candidate macro upload preserves complete header/tail and precise delays");
            check(device.Memory[0x180] == 2 && device.Memory[0x193] == 0xCC &&
                device.Memory[0x70] == 5, "candidate shortcut upload preserves unused tail before binding");
            DragonflyR1SeRawBackup desired = Read(device, root);
            check(!backup.SameDeviceState(desired), "desired complete baseline can be read");
            Expect<InvalidDataException>(delegate
            {
                service.ApplyCandidateAsync(device.Endpoint, draft, TimeSpan.FromSeconds(10), CancellationToken.None).GetAwaiter().GetResult();
            }, check, "stale complete baseline fails before output");
            check(device.Writes == expectedWrites, "stale baseline produced no further writes");
            int before = device.Requests;
            CancellationTokenSource preCanceled = new CancellationTokenSource();
            preCanceled.Cancel();
            Expect<OperationCanceledException>(delegate
            {
                service.ApplyCandidateAsync(device.Endpoint, draft, TimeSpan.FromSeconds(10),
                    preCanceled.Token).GetAwaiter().GetResult();
            }, check, "pre-canceled apply rejects before HID");
            preCanceled.Dispose();
            check(device.Requests == before, "pre-canceled apply sends nothing");
            HidEndpoint another = new HidEndpoint("another-interface", 0x3554, 0xF58F, 0xFF02, 2, 17, 17, 0);
            Expect<InvalidDataException>(delegate
            {
                service.ApplyCandidateAsync(another, draft, TimeSpan.FromSeconds(10), CancellationToken.None).GetAwaiter().GetResult();
            }, check, "complete backup is bound to its actual interface");
            check(device.Requests == before, "different interface rejects before HID");
            Expect<InvalidOperationException>(delegate
            {
                service.ApplyAsync(device.Endpoint, draft, TimeSpan.FromSeconds(10), CancellationToken.None);
            }, check, "public apply rejects endpoints without verified report IDs");
            Expect<InvalidOperationException>(delegate
            {
                service.RecoverAsync(device.Endpoint, TimeSpan.FromSeconds(10), CancellationToken.None);
            }, check, "public recovery cannot bypass evidence gate");

            foreach (string fault in new[] { "ack", "readback", "cancel", "timeout", "identity", "firmware", "profile", "auxiliary", "untouched", "rollback" })
            {
                string faultRoot = Path.Combine(directory, fault);
                Fake broken = new Fake();
                DragonflyR1SeRawBackup original = Read(broken, faultRoot);
                DragonflyR1SeConfigurationDraft change = new DragonflyR1SeConfigurationDraft(original);
                change.SetDebounce(8);
                DragonflyR1SeConfigurationService failedService = Service(broken, faultRoot);
                CancellationTokenSource cancel = new CancellationTokenSource();
                broken.Fault = fault;
                broken.Cancel = cancel;
                try
                {
                    failedService.ApplyCandidateAsync(broken.Endpoint, change,
                        fault == "timeout" ? TimeSpan.FromMilliseconds(500) : TimeSpan.FromSeconds(10),
                        cancel.Token).GetAwaiter().GetResult();
                    check(false, "fault must fail " + fault);
                }
                catch (DragonflyR1SeConfigurationException error)
                {
                    bool recoverable = fault != "identity" && fault != "firmware" && fault != "profile" &&
                        fault != "auxiliary" && fault != "untouched" && fault != "rollback";
                    check(error.RollbackComplete == recoverable, "bounded rollback result " + fault);
                    check(failedService.GetRecoveryStatus().IsWriteBlocked != recoverable, "durable blocked state " + fault);
                    check(broken.Writes == (recoverable || fault == "rollback" ? 2 : 1), "no extra writes after unsafe rollback boundary " + fault);
                    if (recoverable) check(original.SameDeviceState(Read(broken, faultRoot)), "complete byte-exact rollback " + fault);
                    if (fault == "rollback")
                    {
                        broken.Fault = null;
                        Service(broken, faultRoot).RecoverCandidateAsync(broken.Endpoint, TimeSpan.FromSeconds(10),
                            CancellationToken.None).GetAwaiter().GetResult();
                        check(original.SameDeviceState(Read(broken, faultRoot)), "failed rollback is recoverable by a recreated service");
                    }
                }
                cancel.Dispose();
            }
        }

        private static void PersistentRecovery(string directory, Action<bool, string> check)
        {
            string root = Path.Combine(directory, "persistent");
            Fake device = new Fake();
            DragonflyR1SeRawBackup backup = Read(device, root);
            DragonflyR1SeConfigurationDraft draft = new DragonflyR1SeConfigurationDraft(backup);
            draft.SetDebounce(8);
            draft.SetButton(3, DragonflyR1SeMouseButtonCodec.CreateDpiAction(2));
            IList<DragonflyR1SeRawWrite> writes = draft.CreateWrites();
            DragonflyR1SeRecoveryStore store = new DragonflyR1SeRecoveryStore(Path.Combine(root, "recovery"));
            using (store.AcquireAsync(TimeSpan.FromSeconds(1), CancellationToken.None).GetAwaiter().GetResult())
            {
                store.Save(new DragonflyR1SeRecoveryRecord { Backup = backup, Writes = writes, Attempted = 1 }, false);
                Expect<TimeoutException>(delegate
                {
                    new DragonflyR1SeRecoveryStore(Path.Combine(root, "recovery"))
                        .AcquireAsync(TimeSpan.FromMilliseconds(40), CancellationToken.None).GetAwaiter().GetResult();
                }, check, "exclusive file lease rejects a second instance");
            }
            Buffer.BlockCopy(writes[0].Desired, 0, device.Memory, writes[0].Address, writes[0].Desired.Length);
            DragonflyR1SeConfigurationService recreated = Service(device, root);
            check(recreated.GetRecoveryStatus().IsWriteBlocked && recreated.GetRecoveryStatus().AttemptedWriteCount == 1,
                "recreated service sees interrupted transaction without static memory");
            int requests = device.Requests;
            Expect<InvalidOperationException>(delegate
            {
                recreated.ApplyCandidateAsync(device.Endpoint, draft, TimeSpan.FromSeconds(2), CancellationToken.None).GetAwaiter().GetResult();
            }, check, "pending transaction blocks a new apply");
            check(requests == device.Requests, "persistent gate rejects before HID");
            using (store.AcquireAsync(TimeSpan.FromSeconds(1), CancellationToken.None).GetAwaiter().GetResult())
            {
                Expect<InvalidDataException>(delegate
                {
                    store.Save(new DragonflyR1SeRecoveryRecord { Backup = backup, Writes = writes, Attempted = writes.Count + 1 }, true);
                }, check, "attempted count cannot exceed the journal plan");
                Expect<InvalidDataException>(delegate
                {
                    store.Save(new DragonflyR1SeRecoveryRecord
                    {
                        Backup = backup, Writes = new[] { writes[0], writes[0] }, Attempted = 1
                    }, true);
                }, check, "duplicate journal ranges rejected");
            }
            // A single changed byte is ambiguous; recovery must not overwrite a partial block.
            device.Memory[writes[0].Address + 1] ^= 1;
            Expect<InvalidDataException>(delegate
            {
                recreated.RecoverCandidateAsync(device.Endpoint, TimeSpan.FromSeconds(10), CancellationToken.None).GetAwaiter().GetResult();
            }, check, "partial block recovery is refused");
            check(device.Writes == 0, "partial block does not trigger speculative rollback");
            device.Memory[writes[0].Address + 1] ^= 1;
            Buffer.BlockCopy(writes[1].Desired, 0, device.Memory, writes[1].Address, writes[1].Desired.Length);
            Expect<InvalidDataException>(delegate
            {
                recreated.RecoverCandidateAsync(device.Endpoint, TimeSpan.FromSeconds(10), CancellationToken.None).GetAwaiter().GetResult();
            }, check, "unattempted desired bytes cannot be silently accepted");
            Buffer.BlockCopy(writes[1].Original, 0, device.Memory, writes[1].Address, writes[1].Original.Length);
            device.Memory[0x4C] ^= 1;
            Expect<InvalidDataException>(delegate
            {
                recreated.RecoverCandidateAsync(device.Endpoint, TimeSpan.FromSeconds(10), CancellationToken.None).GetAwaiter().GetResult();
            }, check, "recovery refuses unrelated changes");
            check(device.Writes == 0 && recreated.GetRecoveryStatus().IsWriteBlocked, "unsafe recovery leaves journal and sends no write");
            device.Memory[0x4C] ^= 1;
            recreated.RecoverCandidateAsync(device.Endpoint, TimeSpan.FromSeconds(10), CancellationToken.None).GetAwaiter().GetResult();
            check(device.Writes == 1 && !recreated.GetRecoveryStatus().IsWriteBlocked &&
                backup.SameDeviceState(Read(device, root)), "bounded recovery restores only attempted range and verifies every byte");

            using (store.AcquireAsync(TimeSpan.FromSeconds(1), CancellationToken.None).GetAwaiter().GetResult())
                store.Save(new DragonflyR1SeRecoveryRecord { Backup = backup, Writes = writes, Attempted = 0 }, false);
            byte[] journal = DragonflyR1SeRawBackupFile.ReadBounded(store.JournalPath, 65536);
            journal[30] ^= 1;
            DragonflyR1SeRawBackupFile.AtomicWrite(store.JournalPath, journal, true);
            DragonflyR1SeRecoveryStatus status = Service(device, root).GetRecoveryStatus();
            check(status.IsWriteBlocked && !status.IsJournalValid, "corrupt journal is blocked across instances");
            requests = device.Requests;
            Expect<InvalidDataException>(delegate
            {
                Service(device, root).RecoverCandidateAsync(device.Endpoint, TimeSpan.FromSeconds(10), CancellationToken.None).GetAwaiter().GetResult();
            }, check, "corrupt journal cannot drive recovery");
            check(requests == device.Requests, "corrupt journal fails before device output");
        }

        private static void ReadBoundaries(string directory, Action<bool, string> check)
        {
            Fake clean = new Fake();
            Read(clean, directory);
            Fake mixed = new Fake { ReadFault = "notification" };
            Fake transient = new Fake { ReadFault = "0474once" };
            check(Read(transient, directory).ObservedFrameCount == 318 && transient.Requests == clean.Requests + 2 &&
                transient.Writes == 0, "transient checksum corruption requires two fresh matching reads");
            DragonflyR1SeRawBackup complete = Read(mixed, directory);
            check(complete.ObservedFrameCount == 318 && mixed.Filtered == 2 &&
                mixed.Requests == clean.Requests && mixed.Writes == 0,
                "0474 notification does not resend the query or substitute another address");
            Fake late = new Fake { ReadFault = "late-address" };
            check(Read(late, directory).ObservedFrameCount == 318 && late.Filtered == 2 &&
                late.Requests == clean.Requests && late.Writes == 0,
                "same-command late EEPROM frame is ignored by address and length");
            foreach (string fault in new[] { "0474address", "0474checksum", "0474status" })
            {
                Fake bad = new Fake { ReadFault = fault };
                try { Read(bad, directory); check(false, "must reject " + fault); }
                catch (InvalidDataException error)
                {
                    check(error.Message.Contains("0474/10") && bad.Writes == 0 &&
                        (fault == "0474address" ? bad.Filtered > 0 : bad.Filtered == 0),
                        "matching bad reply retains its exact failure location " + fault);
                }
                catch (TimeoutException error)
                {
                    check(fault == "0474address" && error.Message.Contains("after 1 unrelated reports") &&
                        bad.Writes == 0, "address-mismatched response is filtered " + fault);
                }
            }
            foreach (string fault in new[] { "unknown", "status", "profile", "cancelread", "timeoutread", "finalcancel", "finaltimeout" })
            {
                Fake device = new Fake { ReadFault = fault };
                CancellationTokenSource cancel = new CancellationTokenSource();
                device.Cancel = cancel;
                try
                {
                    Service(device, Path.Combine(directory, fault)).ReadCompleteAsync(device.Endpoint,
                        fault == "timeoutread" || fault == "finaltimeout" ? TimeSpan.FromMilliseconds(500) : TimeSpan.FromSeconds(10),
                        cancel.Token).GetAwaiter().GetResult();
                    check(false, "invalid complete read must fail " + fault);
                }
                catch (Exception error)
                {
                    check(error is InvalidDataException || error is OperationCanceledException || error is TimeoutException,
                        "complete reader validates deadline/identity/status/profile " + fault);
                    check(device.Writes == 0, "complete reader never writes " + fault);
                    if (fault == "unknown") check(device.Requests == 1, "unknown identity stops before more output");
                }
                cancel.Dispose();
            }
        }

        internal static int RunCrashFixture(string backupPath, string stateDirectory)
        {
            DragonflyR1SeRawBackup backup = DragonflyR1SeRawBackupFile.Load(backupPath);
            DragonflyR1SeConfigurationDraft draft = new DragonflyR1SeConfigurationDraft(backup);
            draft.SetDebounce(8);
            DragonflyR1SeRecoveryStore store = new DragonflyR1SeRecoveryStore(stateDirectory);
            using (store.AcquireAsync(TimeSpan.FromSeconds(1), CancellationToken.None).GetAwaiter().GetResult())
            {
                store.Save(new DragonflyR1SeRecoveryRecord
                {
                    Backup = backup, Writes = draft.CreateWrites(), Attempted = 1
                }, false);
                Environment.Exit(93);
            }
            return 1;
        }

        private static void CrossProcessCrashRecovery(string directory, Action<bool, string> check)
        {
            string root = Path.Combine(directory, "child-crash");
            Fake device = new Fake();
            DragonflyR1SeRawBackup backup = Read(device, root);
            string path = Path.Combine(root, "baseline.pdr1raw");
            DragonflyR1SeRawBackupFile.Save(path, backup);
            ProcessStartInfo start = new ProcessStartInfo(typeof(AtkCompleteConfigurationTests).Assembly.Location,
                "--atk-recovery-crash-fixture \"" + path + "\" \"" + Path.Combine(root, "recovery") + "\"")
            {
                UseShellExecute = false, CreateNoWindow = true
            };
            using (Process child = Process.Start(start))
            {
                if (!child.WaitForExit(10000))
                {
                    child.Kill();
                    child.WaitForExit();
                    check(false, "crash fixture must exit within its bound");
                }
                check(child.ExitCode == 93, "independent process exited without disposing the journal lease");
            }
            device.Memory[0xA9] = 8; device.Memory[0xAA] = 0x4D;
            DragonflyR1SeConfigurationService service = Service(device, root);
            check(service.GetRecoveryStatus().IsWriteBlocked, "parent process observes child's interrupted journal");
            service.RecoverCandidateAsync(device.Endpoint, TimeSpan.FromSeconds(10), CancellationToken.None).GetAwaiter().GetResult();
            check(backup.SameDeviceState(Read(device, root)) && !service.GetRecoveryStatus().IsWriteBlocked,
                "separate process journal supports exact bounded recovery");
        }

        private static DragonflyR1SeRawBackup Read(Fake device, string directory)
        {
            return Service(device, directory).ReadCompleteAsync(device.Endpoint,
                TimeSpan.FromSeconds(10), CancellationToken.None).GetAwaiter().GetResult();
        }

        private static DragonflyR1SeRawBackup CreateLegacyBackup(DragonflyR1SeRawBackup source)
        {
            List<byte[]> frames = new List<byte[]>();
            IList<DragonflyR1SeRawRegion> chunks = DragonflyR1SeRawLayout.LegacyChunks();
            foreach (DragonflyR1SeRawRegion chunk in chunks)
            {
                DragonflyR1SeRawRegion region = DragonflyR1SeRawLayout.ConfigurationRegions
                    .Single(candidate => chunk.Address >= candidate.Address &&
                        chunk.Address + chunk.Length <= candidate.Address + candidate.Length);
                byte[] data = source.CopyRegion(region.Address);
                byte[] frame = DragonflyR1SeRawLayout.Request(8, chunk.Address, chunk.Length, null);
                Buffer.BlockCopy(data, chunk.Address - region.Address, frame, 6, chunk.Length);
                DragonflyR1SeRawLayout.SetChecksum(frame);
                frames.Add(frame);
            }
            return new DragonflyR1SeRawBackup(source.CopyEndpointHash(), source.CapturedUtc.Ticks,
                source.CopyMetadata(), frames, chunks, 1);
        }

        private static DragonflyR1SeConfigurationService Service(Fake device, string directory)
        {
            return new DragonflyR1SeConfigurationService(device, directory, Path.Combine(directory, "recovery"));
        }

        private static void Expect<T>(Action action, Action<bool, string> check, string message) where T : Exception
        {
            try { action(); }
            catch (T) { check(true, message); return; }
            check(false, message);
        }

        private sealed class Fake : IHidTransport, IFilteredHidTransport
        {
            internal HidEndpoint Endpoint = new HidEndpoint("atk-complete-fixture", 0x3554, 0xF58F, 0xFF02, 2, 17, 17, 0);
            internal readonly byte[] Memory = new byte[0xD80];
            internal int Writes, Requests, Filtered;
            internal bool RequireAlignedMacros;
            internal readonly List<int> ReadAddresses = new List<int>();
            internal Action BeforeWrite;
            internal string Fault, ReadFault;
            internal CancellationTokenSource Cancel;
            private byte _mid = 0x1F;
            internal byte Major = 1, Minor = 2;
            private byte _profile = 1;
            private byte _auxiliary;
            private byte _distance;
            private int _reads;

            internal Fake()
            {
                byte[] main = { 1, 0x54, 4, 0x51, 0, 0x55 };
                Buffer.BlockCopy(main, 0, Memory, 0, 6);
                for (int i = 0x0C; i < 0x2C; i += 4)
                {
                    byte[] dpi;
                    DragonflyR1SeMouseDpiCodec.TryEncodeStage(800, out dpi);
                    Buffer.BlockCopy(dpi, 0, Memory, i, 4);
                }
                for (int i = 0x60; i < 0x78; i += 4)
                    Buffer.BlockCopy(DragonflyR1SeMouseButtonCodec.CreateMouseButton(1).CopyRawBytes(), 0, Memory, i, 4);
                for (int i = 0xA9; i < 0xBD; i += 2) { Memory[i] = 0; Memory[i + 1] = 0x55; }
                for (int slot = 0; slot < 6; slot++)
                {
                    Memory[0x100 + slot * 0x20 + 1] = 0x55;
                    Memory[0x100 + slot * 0x20 + 19] = 0xCC;
                }
                for (int slot = 0; slot < 7; slot++)
                {
                    int address = 0x300 + slot * 384;
                    Memory[address] = (byte)(0xA0 + slot);
                    Memory[address + 0x20] = 0x55;
                    Memory[address + 383] = (byte)(0x70 + slot);
                }
            }

            public async Task<byte[]> ExchangeUntilAsync(HidEndpoint endpoint, byte[] request,
                Func<byte[], bool> accept, TimeSpan timeout, CancellationToken token)
            {
                byte[] result = await ExchangeAsync(endpoint, request, timeout, token);
                if (request[1] == 8 && request[3] == 4 && request[4] == 0x74)
                {
                    if (ReadFault == "late-address")
                    {
                        byte[] stale = DragonflyR1SeRawLayout.Request(8, 0x046E, 10, null);
                        Buffer.BlockCopy(Memory, 0x046E, stale, 6, 10);
                        DragonflyR1SeRawLayout.SetChecksum(stale);
                        if (accept(stale)) return stale;
                        Filtered++;
                    }
                    if (ReadFault == "notification")
                    {
                        byte[] notice = new byte[17];
                        notice[0] = 8; notice[1] = 4;
                        DragonflyR1SeRawLayout.SetChecksum(notice);
                        if (accept(notice)) return notice;
                        Filtered++;
                    }
                    if (ReadFault == "0474address") result[4]++;
                    if (ReadFault == "0474status") result[2] = 1;
                    DragonflyR1SeRawLayout.SetChecksum(result);
                    if (ReadFault == "0474checksum") result[16] ^= 1;
                    if (ReadFault == "0474once") { result[16] ^= 1; ReadFault = null; }
                }
                if (!accept(result)) throw new TimeoutException("Response was incorrectly discarded.");
                return result;
            }

            public Task<byte[]> ExchangeAsync(HidEndpoint endpoint, byte[] request, TimeSpan timeout, CancellationToken token)
            {
                token.ThrowIfCancellationRequested();
                Requests++;
                byte[] response = new byte[17];
                response[0] = 8;
                response[1] = request[1];
                if (request[1] == 0x10)
                {
                    response[6] = 2;
                    response[7] = ReadFault == "unknown" ? (byte)0x74 : _mid;
                }
                else if (request[1] == 0x12) { response[6] = Major; response[7] = Minor; }
                else if (request[1] == 0x0E)
                {
                    response[6] = ReadFault == "profile" && _reads > 0 ? (byte)2 : _profile;
                    if (_reads >= DragonflyR1SeRawLayout.Chunks().Count * 2)
                    {
                        if (ReadFault == "finalcancel") Cancel.Cancel();
                        if (ReadFault == "finaltimeout") Thread.Sleep((int)timeout.TotalMilliseconds + 15);
                    }
                }
                else if (request[1] == 0x17) response[6] = _distance;
                else if (request[1] == 0x19) response[6] = _auxiliary;
                else if (request[1] == 0x16 || request[1] == 0x0F)
                {
                    if (!DragonflyR1SeRawLayout.ValidChecksum(request) || request[5] != (request[1] == 15 ? 1 : 10))
                        throw new InvalidDataException("Invalid control envelope.");
                    Writes++;
                    if (request[1] == 15) _profile = request[6]; else _distance = request[6];
                    if (Fault == "switchack") { Fault = null; response[2] = 1; }
                }
                else
                {
                    int address = request[3] * 256 + request[4], length = request[5];
                    if (RequireAlignedMacros && address >= 0x300 &&
                        !DragonflyR1SeRawLayout.Chunks().Any(c => c.Address == address && c.Length == length))
                        throw new InvalidDataException("Unaligned macro access.");
                    response[3] = request[3]; response[4] = request[4]; response[5] = request[5];
                    if (request[1] == 7)
                    {
                        if (BeforeWrite != null) BeforeWrite();
                        Writes++;
                        if (Fault == "rollback" && Writes == 2) throw new IOException("Synthetic rollback output failure.");
                        Buffer.BlockCopy(request, 6, Memory, address, length);
                        if (Writes == 1)
                        {
                            if (Fault == "ack" || Fault == "rollback") response[2] = 1;
                            if (Fault == "identity") _mid = 0x20;
                            if (Fault == "firmware") Minor = 3;
                            if (Fault == "profile") _profile = 2;
                            if (Fault == "auxiliary") _auxiliary = 1;
                            if (Fault == "untouched") Memory[0x54] ^= 1;
                            if (Fault == "cancel") Cancel.Cancel();
                            if (Fault == "timeout") Thread.Sleep((int)timeout.TotalMilliseconds + 15);
                        }
                    }
                    else if (request[1] == 8)
                    {
                        _reads++;
                        ReadAddresses.Add(address);
                        Buffer.BlockCopy(Memory, address, response, 6, length);
                        if (Fault == "readback" && Writes == 1)
                        {
                            response[6] ^= 1;
                            Fault = null;
                        }
                        if (ReadFault == "status") response[2] = 1;
                        if (ReadFault == "cancelread") Cancel.Cancel();
                        if (ReadFault == "timeoutread") Thread.Sleep((int)timeout.TotalMilliseconds + 15);
                    }
                    else throw new InvalidOperationException("Unexpected command in complete mouse transaction.");
                }
                DragonflyR1SeRawLayout.SetChecksum(response);
                return Task.FromResult(response);
            }

            public Task<IList<HidEndpoint>> EnumerateAsync(CancellationToken token)
            {
                return Task.FromResult<IList<HidEndpoint>>(new[] { Endpoint });
            }
            public Task SendAsync(HidEndpoint endpoint, byte[] request, TimeSpan timeout, CancellationToken token)
            {
                throw new InvalidOperationException("No blind send is allowed.");
            }
            public Task<IList<byte[]>> ExchangeManyAsync(HidEndpoint endpoint, byte[] request, int count, TimeSpan timeout, CancellationToken token)
            {
                throw new InvalidOperationException("Every complete-backup response must be validated separately.");
            }
        }
    }
}
