using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using PulseDrive.Core.Profiles;

namespace PulseDrive.Core.Tests
{
    internal static class F87MacroTests
    {
        public static void Run(Action<bool, string> assert)
        {
            VerifyOfficialDeviceFormat(assert);
            F87Macro macro = CreateMacro(
                F87MacroLoopMode.FixedCount,
                3,
                new List<F87MacroEvent>
                {
                    new F87MacroEvent(0, F87MacroAction.KeyDown, "A"),
                    new F87MacroEvent(120, F87MacroAction.KeyUp, "A")
                });
            string document = F87MacroCodec.Serialize(macro);
            F87Macro restored = F87MacroCodec.Deserialize(document);
            assert(restored.Name == macro.Name, "F87 macro retains its Unicode name.");
            assert(restored.DurationMilliseconds == 250, "F87 macro retains cycle duration.");
            assert(restored.LoopMode == F87MacroLoopMode.FixedCount &&
                restored.ExecutionCount == 3,
                "F87 macro retains its finite loop settings.");
            assert(restored.TriggerKey == null,
                "finite F87 macros do not invent a trigger key.");
            assert(restored.Events.Count == 2 &&
                restored.Events[1].TimeMilliseconds == 120 &&
                restored.Events[1].Action == F87MacroAction.KeyUp &&
                restored.Events[1].Key == "A",
                "F87 macro round trip retains ordered key events.");
            assert(document.StartsWith("PULSEDRIVE-F87-MACRO/2\n", StringComparison.Ordinal),
                "F87 macro export identifies the private v2 format.");

            string legacyDocument = String.Format(
                "PULSEDRIVE-F87-MACRO/1\nname={0}\nduration=250\nloop=count\ncount=3\nevents=2\n0|D|QQ==\n120|U|QQ==\n",
                Encode(macro.Name));
            F87Macro legacyRestored = F87MacroCodec.Deserialize(legacyDocument);
            assert(legacyRestored.Name == macro.Name &&
                legacyRestored.Events.Count == 2 &&
                legacyRestored.Events[1].Key == "A",
                "F87 macro import remains compatible with private v1 keyboard macros.");

            F87Macro localActions = new F87Macro(
                "本机动作草稿",
                100,
                F87MacroLoopMode.Once,
                1,
                new List<F87MacroEvent>
                {
                    new F87MacroEvent(0, F87MacroAction.KeyDown, "A"),
                    new F87MacroEvent(10, F87MacroAction.HorizontalMove, 15),
                    new F87MacroEvent(12, F87MacroAction.VerticalMove, -7),
                    new F87MacroEvent(20, F87MacroAction.Wait, 30),
                    new F87MacroEvent(80, F87MacroAction.KeyUp, "A")
                });
            string localActionsDocument = F87MacroCodec.Serialize(localActions);
            F87Macro restoredLocalActions = F87MacroCodec.Deserialize(localActionsDocument);
            assert(localActionsDocument.Contains("|X|15\n") &&
                localActionsDocument.Contains("|Y|-7\n") &&
                localActionsDocument.Contains("|W|30\n") &&
                restoredLocalActions.Events.Count == 5,
                "Private v2 macro files round trip axis and wait draft actions.");
            assert(restoredLocalActions.Events[1].Action == F87MacroAction.HorizontalMove &&
                restoredLocalActions.Events[1].Value == 15 &&
                restoredLocalActions.Events[2].Action == F87MacroAction.VerticalMove &&
                restoredLocalActions.Events[2].Value == -7 &&
                restoredLocalActions.Events[3].Action == F87MacroAction.Wait &&
                restoredLocalActions.Events[3].Value == 30,
                "Private v2 macro import preserves signed axis values and wait duration.");

            IList<F87MacroKeyInterval> intervals =
                F87MacroTimeline.GetKeyIntervals(
                    new List<F87MacroEvent>
                    {
                        new F87MacroEvent(0, F87MacroAction.KeyDown, "A"),
                        new F87MacroEvent(5, F87MacroAction.KeyDown, "B"),
                        new F87MacroEvent(20, F87MacroAction.KeyUp, "A"),
                        new F87MacroEvent(25, F87MacroAction.KeyUp, "B"),
                        new F87MacroEvent(30, F87MacroAction.KeyUp, "C"),
                        new F87MacroEvent(40, F87MacroAction.KeyDown, "D")
                    });
            assert(intervals.Count == 4 &&
                intervals[0].Key == "A" &&
                intervals[0].StartTimeMilliseconds == 0 &&
                intervals[0].DurationMilliseconds == 20 &&
                intervals[0].EndTimeMilliseconds == 20 &&
                intervals[0].IsComplete,
                "F87 macro timeline derives start, duration, and end for a complete key press.");
            assert(intervals[1].Key == "B" &&
                intervals[1].StartTimeMilliseconds == 5 &&
                intervals[1].DurationMilliseconds == 20 &&
                intervals[1].EndTimeMilliseconds == 25 &&
                intervals[1].IsComplete,
                "F87 macro key intervals remain independent for overlapping keys.");
            assert(intervals[2].Key == "C" &&
                !intervals[2].StartTimeMilliseconds.HasValue &&
                !intervals[2].DurationMilliseconds.HasValue &&
                intervals[2].EndTimeMilliseconds == 30 &&
                !intervals[2].IsComplete,
                "F87 macro interval reports an unmatched release without inventing a start.");
            assert(intervals[3].Key == "D" &&
                intervals[3].StartTimeMilliseconds == 40 &&
                !intervals[3].DurationMilliseconds.HasValue &&
                !intervals[3].EndTimeMilliseconds.HasValue &&
                !intervals[3].IsComplete,
                "F87 macro interval reports a held key without inventing a release.");

            IList<F87MacroKeyInterval> zeroDurationInterval =
                F87MacroTimeline.GetKeyIntervals(
                    new List<F87MacroEvent>
                    {
                        new F87MacroEvent(0, F87MacroAction.KeyDown, "Space"),
                        new F87MacroEvent(0, F87MacroAction.KeyUp, "Space")
                    });
            assert(zeroDurationInterval.Count == 1 &&
                zeroDurationInterval[0].IsComplete &&
                zeroDurationInterval[0].DurationMilliseconds == 0,
                "F87 macro interval preserves simultaneous start and end events.");
            Rejects(assert, delegate
            {
                F87MacroTimeline.GetKeyIntervals(
                    new List<F87MacroEvent>
                    {
                        new F87MacroEvent(20, F87MacroAction.KeyDown, "A"),
                        new F87MacroEvent(10, F87MacroAction.KeyUp, "A")
                    });
            }, "F87 macro interval derivation rejects out-of-order events.");

            List<F87MacroEvent> editableEvents = new List<F87MacroEvent>
            {
                new F87MacroEvent(0, F87MacroAction.KeyDown, "A"),
                new F87MacroEvent(100, F87MacroAction.KeyUp, "A"),
                new F87MacroEvent(150, F87MacroAction.KeyDown, "B")
            };
            int insertedEventIndex = F87MacroEventEditing.InsertSorted(
                editableEvents,
                new F87MacroEvent(100, F87MacroAction.KeyDown, "B"));
            assert(insertedEventIndex == 2 &&
                editableEvents[1].Action == F87MacroAction.KeyUp &&
                editableEvents[2].Action == F87MacroAction.KeyDown,
                "Macro event insertion preserves order and places equal-time events after existing ones.");
            assert(!F87MacroEventEditing.HasUniqueKeyStartTime(
                    editableEvents,
                    -1,
                    new F87MacroEvent(100, F87MacroAction.KeyDown, "C")) &&
                F87MacroEventEditing.HasUniqueKeyStartTime(
                    editableEvents,
                    2,
                    new F87MacroEvent(100, F87MacroAction.KeyDown, "C")),
                "Macro start-time diagnostics detect conflicts and can ignore the edited row.");
            assert(F87MacroEventEditing.HasUniqueKeyStartTime(
                    editableEvents,
                    -1,
                    new F87MacroEvent(100, F87MacroAction.KeyUp, "C")),
                "Macro start-time diagnostics do not treat key releases as key starts.");
            int eventCountBeforeRejectedInsert = editableEvents.Count;
            Rejects(assert, delegate
            {
                F87MacroEventEditing.InsertSorted(
                    editableEvents,
                    new F87MacroEvent(100, F87MacroAction.KeyDown, "C"));
            }, "Macro event insertion rejects a duplicate key start time.");
            assert(editableEvents.Count == eventCountBeforeRejectedInsert &&
                editableEvents[2].TimeMilliseconds == 100 &&
                editableEvents[2].Action == F87MacroAction.KeyDown &&
                editableEvents[2].Key == "B",
                "A rejected duplicate start-time insertion leaves the timeline unchanged.");
            Rejects(assert, delegate
            {
                F87MacroEventEditing.ReplaceSorted(
                    editableEvents,
                    0,
                    new F87MacroEvent(100, F87MacroAction.KeyDown, "C"));
            }, "Macro event replacement rejects a duplicate key start time.");
            assert(editableEvents.Count == eventCountBeforeRejectedInsert &&
                editableEvents[0].TimeMilliseconds == 0 &&
                editableEvents[0].Action == F87MacroAction.KeyDown,
                "A rejected duplicate start-time replacement preserves the original row.");
            int insertedReleaseIndex = F87MacroEventEditing.InsertSorted(
                editableEvents,
                new F87MacroEvent(100, F87MacroAction.KeyUp, "C"));
            assert(insertedReleaseIndex == 3 &&
                editableEvents[1].TimeMilliseconds == 100 &&
                editableEvents[1].Action == F87MacroAction.KeyUp &&
                editableEvents[2].Action == F87MacroAction.KeyDown &&
                editableEvents[3].Action == F87MacroAction.KeyUp,
                "A key release can share a timestamp with a key start.");
            int sameStartReplacementIndex = F87MacroEventEditing.ReplaceSorted(
                editableEvents,
                2,
                new F87MacroEvent(100, F87MacroAction.KeyDown, "C"));
            assert(sameStartReplacementIndex == 3 &&
                editableEvents[3].TimeMilliseconds == 100 &&
                editableEvents[3].Key == "C" &&
                editableEvents.Count == eventCountBeforeRejectedInsert + 1,
                "Editing a key start at its existing timestamp ignores the selected row.");
            int replacedEventIndex = F87MacroEventEditing.ReplaceSorted(
                editableEvents,
                0,
                new F87MacroEvent(125, F87MacroAction.KeyUp, "B"));
            assert(replacedEventIndex == 3 &&
                editableEvents[0].TimeMilliseconds == 100 &&
                editableEvents[1].TimeMilliseconds == 100 &&
                editableEvents[2].TimeMilliseconds == 100 &&
                editableEvents[3].TimeMilliseconds == 125 &&
                editableEvents[4].TimeMilliseconds == 150,
                "Editing a macro event repositions it at its new timestamp.");
            Rejects(assert, delegate
            {
                F87MacroEventEditing.ReplaceSorted(
                    editableEvents,
                    editableEvents.Count,
                    new F87MacroEvent(200, F87MacroAction.KeyDown, "A"));
            }, "Macro event editing rejects a missing selected row.");
            assert(editableEvents.Count == 5 &&
                editableEvents[3].TimeMilliseconds == 125,
                "A rejected macro event edit leaves the timeline unchanged.");

            Rejects(assert, delegate
            {
                F87MacroCodec.Deserialize(localActionsDocument.Replace("|X|15", "|Q|15"));
            }, "Private v2 macro import rejects unknown draft action codes.");
            Rejects(assert, delegate
            {
                new F87Macro(
                    "超出时长",
                    100,
                    F87MacroLoopMode.Once,
                    1,
                    new List<F87MacroEvent>
                    {
                        new F87MacroEvent(90, F87MacroAction.Wait, 20)
                    });
            }, "Private wait draft cannot extend beyond the macro cycle.");

            F87MacroPreview finite = F87MacroTimeline.Expand(restored, 20);
            assert(!finite.IsPartial && finite.Rows.Count == 6,
                "finite macro preview expands every configured iteration.");
            assert(finite.Rows[0].AbsoluteTimeMilliseconds == 0 &&
                finite.Rows[1].AbsoluteTimeMilliseconds == 120 &&
                finite.Rows[2].AbsoluteTimeMilliseconds == 250 &&
                finite.Rows[3].AbsoluteTimeMilliseconds == 370 &&
                finite.Rows[5].AbsoluteTimeMilliseconds == 620,
                "macro preview offsets each iteration by the configured duration.");

            F87Macro looping = CreateMacro(
                F87MacroLoopMode.UntilAnyKeyPressed,
                0,
                null,
                new List<F87MacroEvent>
                {
                    new F87MacroEvent(10, F87MacroAction.KeyDown, "Space")
                });
            F87MacroPreview loopPreview = F87MacroTimeline.Expand(looping, 20);
            assert(loopPreview.IsPartial && loopPreview.Rows.Count == 3,
                "runtime-dependent loops show a bounded three-iteration preview.");
            assert(loopPreview.Rows[2].AbsoluteTimeMilliseconds == 510,
                "loop preview preserves the configured cycle duration.");
            assert(looping.TriggerKey == null,
                "until-any-key loops do not require a trigger binding.");

            F87Macro releaseLoop = CreateMacro(
                F87MacroLoopMode.UntilTriggerKeyReleased,
                0,
                "Space",
                new List<F87MacroEvent>
                {
                    new F87MacroEvent(0, F87MacroAction.KeyDown, "A"),
                    new F87MacroEvent(80, F87MacroAction.KeyUp, "A")
                });
            F87Macro releaseRestored = F87MacroCodec.Deserialize(
                F87MacroCodec.Serialize(releaseLoop));
            F87MacroPreview releasePreview = F87MacroTimeline.Expand(releaseRestored, 20);
            assert(releaseRestored.TriggerKey == "Space" &&
                releasePreview.IsPartial &&
                releasePreview.Rows.Count == 6,
                "release-trigger macros retain their local binding and bounded preview.");

            F87Macro emptyLoop = CreateMacro(
                F87MacroLoopMode.UntilAnyKeyPressed,
                0,
                new List<F87MacroEvent>());
            F87MacroPreview emptyLoopPreview = F87MacroTimeline.Expand(emptyLoop, 20);
            assert(!emptyLoopPreview.IsPartial && emptyLoopPreview.Rows.Count == 0,
                "empty runtime-dependent loops have a complete empty preview.");

            F87MacroPreview capped = F87MacroTimeline.Expand(restored, 1);
            assert(capped.IsPartial && capped.Rows.Count == 1,
                "preview output is bounded by the requested row limit.");

            string crlf = document.Replace("\n", "\r\n");
            assert(F87MacroCodec.Deserialize(crlf).Name == macro.Name,
                "F87 macro import accepts Windows CRLF line endings.");

            Rejects(assert, delegate
            {
                F87MacroCodec.Deserialize(document.Replace("PULSEDRIVE-F87-MACRO/2", "OTHER"));
            }, "F87 macro import rejects unknown formats.");
            Rejects(assert, delegate
            {
                F87MacroCodec.Deserialize(document.Replace("loop=count", "loop=forever"));
            }, "F87 macro import rejects unknown loop modes.");
            Rejects(assert, delegate
            {
                F87MacroCodec.Deserialize(document.Replace("|D|", "|Q|"));
            }, "F87 macro import rejects unknown event actions.");
            Rejects(assert, delegate
            {
                F87MacroCodec.Deserialize(document.Replace("|QQ==", "|bm90LWEtcmVhbC1rZXk="));
            }, "F87 macro import rejects unsupported key names.");
            Rejects(assert, delegate
            {
                F87MacroCodec.Deserialize(document + "0|D|QQ==\n");
            }, "F87 macro import rejects events beyond the declared count.");
            Rejects(assert, delegate
            {
                F87MacroCodec.Deserialize(document.Replace("events=2", "events=1025"));
            }, "F87 macro import rejects excessive event counts.");
            Rejects(assert, delegate
            {
                F87MacroCodec.Deserialize(document.Replace("duration=250", "duration=10"));
            }, "F87 macro import rejects events after the declared duration.");
            Rejects(assert, delegate
            {
                F87MacroCodec.Deserialize(document.Replace("count=3", "count=0"));
            }, "F87 macro import rejects invalid finite repeat counts.");
            Rejects(assert, delegate
            {
                F87MacroCodec.Deserialize(
                    F87MacroCodec.Serialize(new F87Macro(
                        "缺少触发键",
                        250,
                        F87MacroLoopMode.UntilTriggerKeyReleased,
                        0,
                        "Space",
                        new List<F87MacroEvent>())).Replace(
                            "trigger=U3BhY2U=", "trigger=none"));
            }, "F87 macro import rejects trigger loops without a trigger key.");
            Rejects(assert, delegate
            {
                new F87Macro(
                    "松开循环",
                    250,
                    F87MacroLoopMode.UntilTriggerKeyReleased,
                    0,
                    null,
                    new List<F87MacroEvent>());
            }, "F87 release-trigger loops require an explicit local binding key.");
            Rejects(assert, delegate
            {
                F87MacroCodec.Deserialize(document.Replace("\n", "\n\n"));
            }, "F87 macro import rejects blank trailing records.");
            Rejects(assert, delegate
            {
                F87MacroCodec.Deserialize(new string('x', F87MacroCodec.MaximumDocumentBytes + 1));
            }, "F87 macro import bounds document size.");
            Rejects(assert, delegate
            {
                F87MacroCodec.Deserialize(document.Replace("name=" + Encode(macro.Name), "name=%%%"));
            }, "F87 macro import rejects malformed base64 text.");
            Rejects(assert, delegate
            {
                new F87MacroEvent(0, F87MacroAction.KeyDown, "NotAKey");
            }, "F87 macro events reject keys outside the local key catalog.");
            Rejects(assert, delegate
            {
                new F87Macro(
                    "时间倒序",
                    500,
                    F87MacroLoopMode.Once,
                    1,
                    new List<F87MacroEvent>
                    {
                        new F87MacroEvent(100, F87MacroAction.KeyDown, "A"),
                        new F87MacroEvent(50, F87MacroAction.KeyUp, "A")
                    });
            }, "F87 macros reject events ordered before earlier events.");
            Rejects(assert, delegate
            {
                new F87Macro(
                    "重复开始时间",
                    250,
                    F87MacroLoopMode.Once,
                    1,
                    new List<F87MacroEvent>
                    {
                        new F87MacroEvent(100, F87MacroAction.KeyDown, "A"),
                        new F87MacroEvent(100, F87MacroAction.KeyDown, "B")
                    });
            }, "F87 macro validation rejects duplicate key start times.");
            Rejects(assert, delegate
            {
                F87MacroCodec.Deserialize(document.Replace(
                    "120|U|QQ==",
                    "0|D|Qg=="));
            }, "F87 macro import rejects duplicate key start times.");

            VerifyFileRoundTrip(assert, macro, document);
        }

        private static void VerifyOfficialDeviceFormat(Action<bool, string> assert)
        {
            // OemDrv 91710C95..., VA 48CE60..48D0E3 and 48D5ED..48D690.
            // Expected bytes below are literal translations of those instructions.
            byte[] source = { 0x41, 0, 0, 0, 0x45, 0x23, 1, 0, 0, 0, 0, 0 };
            byte[] record = F87OfficialDeviceMacroCodec.CreateOfflineRecord(
                "A", new List<byte[]> { source });
            assert(BitConverter.ToString(record) == "02-41-00-81-23-45-04",
                "Official A event packs the 20-bit raw delay and flag without .pdm conversion.");
            source[2] = 1;
            record = F87OfficialDeviceMacroCodec.CreateOfflineRecord(
                "", new List<byte[]> { source });
            assert(BitConverter.ToString(record) == "00-01-23-45-04",
                "Official nonzero event flag clears the high bit.");
            byte[][] eventSources =
            {
                new byte[] { 0xA3, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 },
                new byte[] { 0xF0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 },
                new byte[] { 0xF5, 0, 0, 0, 0, 0, 0, 0, 3, 0, 0, 0 },
                new byte[] { 0xF6, 0, 0, 0, 0, 0, 0, 0, 3, 0, 0, 0 },
                new byte[] { 0xF8, 0, 0, 0, 0, 0, 0, 0, 0xFE, 0, 0, 0 },
                new byte[] { 0xF9, 0, 0, 0, 0, 0, 0, 0, 7, 0, 0, 0 }
            };
            record = F87OfficialDeviceMacroCodec.CreateOfflineRecord("", eventSources);
            assert(BitConverter.ToString(record) ==
                "00-90-00-00-E4-A0-00-00-01-50-00-00-03-50-00-00-FD-30-00-00-FE-40-00-00-07",
                "Official modifier, button, wheel, and axis branches match independent literal bytes.");

            byte[] unknown = { 2, 0x41, 0, 0xFF, 0xFE, 0xFD, 0xFC };
            F87OfficialDeviceMacroRecord decoded =
                F87OfficialDeviceMacroCodec.DecodeRecord(unknown);
            assert(decoded.Name == "A" && decoded.RawEvents.Count == 1 &&
                BitConverter.ToString(decoded.RawEvents[0]) == "FF-FE-FD-FC",
                "Unknown device macro events survive decoding without invented semantics.");
            unknown[3] = 0;
            byte[] exposed = decoded.RawEvents[0];
            exposed[0] = 0;
            assert(decoded.RawBytes[3] == 0xFF && decoded.RawEvents[0][0] == 0xFF,
                "Raw macro record and event accessors do not expose mutable storage.");

            byte[] image = { 8, 0, 7, 0, 15, 0, 1, 0,
                2, 0x41, 0, 0xFF, 0xFE, 0xFD, 0xFC, 0 };
            IList<F87OfficialDeviceMacroRecord> records =
                F87OfficialDeviceMacroCodec.DecodeImage(image, 2);
            assert(records.Count == 2 && records[0].Name == "A" &&
                records[1].RawEvents.Count == 0,
                "Official offset-length directory reads a literal two-record image.");
            byte[] generated = F87OfficialDeviceMacroCodec.CreateOfflineImage(
                new List<byte[]> { decoded.RawBytes, new byte[] { 0 } }, 16);
            assert(BitConverter.ToString(generated) ==
                "08-00-07-00-0F-00-01-00-02-41-00-FF-FE-FD-FC-00",
                "Official macro directory offsets include the directory itself.");
            Rejects(assert, delegate
            {
                F87OfficialDeviceMacroCodec.DecodeRecord(new byte[] { 1, 0 });
            }, "Official macro names must have an even UTF-16 byte length.");
            Rejects(assert, delegate
            {
                F87OfficialDeviceMacroCodec.DecodeRecord(new byte[] { 0, 1, 2, 3 });
            }, "Official macro event records cannot be truncated.");
            Rejects(assert, delegate
            {
                F87OfficialDeviceMacroCodec.DecodeRecord(new byte[] { 2, 0, 0xD8 });
            }, "Official macro names reject invalid UTF-16.");
            Rejects(assert, delegate
            {
                byte[] overlapping = (byte[])image.Clone();
                overlapping[4] = 8;
                F87OfficialDeviceMacroCodec.DecodeImage(overlapping, 2);
            }, "Official macro directory rejects overlapping records.");
            Rejects(assert, delegate
            {
                byte[] outside = (byte[])image.Clone();
                outside[0] = 7;
                F87OfficialDeviceMacroCodec.DecodeImage(outside, 2);
            }, "Official macro offsets cannot point into the directory.");
            Rejects(assert, delegate
            {
                F87OfficialDeviceMacroCodec.CreateOfflineImage(
                    new List<byte[]> { decoded.RawBytes }, 10);
            }, "Official macro packing enforces caller-supplied capacity.");
            Rejects(assert, delegate
            {
                byte[] dependent = new byte[12];
                dependent[0] = 0xF3;
                F87OfficialDeviceMacroCodec.CreateOfflineRecord("", new[] { dependent });
            }, "Board-dependent macro button events stay blocked.");
            Rejects(assert, delegate
            {
                byte[] excessive = (byte[])source.Clone();
                excessive[6] = 0x10;
                F87OfficialDeviceMacroCodec.CreateOfflineRecord("", new[] { excessive });
            }, "Official macro delays are rejected instead of silently clamped.");
        }

        private static F87Macro CreateMacro(
            F87MacroLoopMode loopMode,
            int count,
            IList<F87MacroEvent> events)
        {
            return CreateMacro(loopMode, count, null, events);
        }

        private static F87Macro CreateMacro(
            F87MacroLoopMode loopMode,
            int count,
            string triggerKey,
            IList<F87MacroEvent> events)
        {
            return new F87Macro("办公宏", 250, loopMode, count, triggerKey, events);
        }

        private static void VerifyFileRoundTrip(
            Action<bool, string> assert,
            F87Macro macro,
            string document)
        {
            string directory = Path.Combine(
                Path.GetTempPath(),
                "PulseDrive-macro-test-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            string path = Path.Combine(directory, "macro.pdm");
            string invalidPath = Path.Combine(directory, "invalid.pdm");
            try
            {
                F87MacroCodec.WriteFile(path, macro);
                assert(F87MacroCodec.ReadFile(path).Name == macro.Name,
                    "F87 macro file round trip succeeds.");
                F87MacroCodec.WriteFile(path, CreateMacro(
                    F87MacroLoopMode.Once,
                    1,
                    new List<F87MacroEvent>()));
                assert(F87MacroCodec.ReadFile(path).Events.Count == 0,
                    "F87 macro file replacement is atomic and accepts an empty draft.");
                File.WriteAllText(invalidPath, document, new UTF8Encoding(true));
                assert(F87MacroCodec.ReadFile(invalidPath).Name == macro.Name,
                    "F87 macro import accepts a UTF-8 BOM.");
                File.WriteAllBytes(invalidPath, new byte[] { 0xFF, 0xFE });
                Rejects(assert, delegate { F87MacroCodec.ReadFile(invalidPath); },
                    "F87 macro import rejects invalid UTF-8.");
                File.WriteAllBytes(invalidPath, new byte[F87MacroCodec.MaximumDocumentBytes + 1]);
                Rejects(assert, delegate { F87MacroCodec.ReadFile(invalidPath); },
                    "F87 macro import bounds files before decoding.");
                assert(Directory.GetFiles(directory, "*.tmp").Length == 0,
                    "F87 macro file writes leave no temporary files.");
            }
            finally
            {
                File.Delete(path);
                File.Delete(invalidPath);
                Directory.Delete(directory);
            }
        }

        private static string Encode(string value)
        {
            return Convert.ToBase64String(Encoding.UTF8.GetBytes(value));
        }

        private static void Rejects(Action<bool, string> assert, Action operation, string message)
        {
            bool rejected = false;
            try
            {
                operation();
            }
            catch (ArgumentException)
            {
                rejected = true;
            }
            catch (FormatException)
            {
                rejected = true;
            }
            catch (NotSupportedException)
            {
                rejected = true;
            }
            assert(rejected, message);
        }
    }
}
