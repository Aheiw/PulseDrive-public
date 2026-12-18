using System;
using System.Collections.Generic;
using PulseDrive.Core.Profiles;

namespace PulseDrive.Core.Tests
{
    internal static class F87MacroRecordingTests
    {
        public static void Run(Action<bool, string> assert)
        {
            F87MacroRecordingBuffer buffer = new F87MacroRecordingBuffer();
            assert(buffer.TryRecord(10, F87MacroAction.KeyDown, "A"),
                "macro recorder accepts a supported key press.");
            assert(buffer.TryRecord(11, F87MacroAction.KeyDown, "A"),
                "macro recorder ignores operating-system key-repeat presses.");
            assert(buffer.TryRecord(25, F87MacroAction.KeyUp, "A"),
                "macro recorder accepts the matching key release.");
            IList<F87MacroEvent> events = buffer.Stop(40);
            assert(events.Count == 2 &&
                events[0].TimeMilliseconds == 10 &&
                events[1].TimeMilliseconds == 25,
                "macro recorder retains key transitions in timestamp order.");
            assert(!buffer.IsRecording &&
                !buffer.TryRecord(50, F87MacroAction.KeyDown, "B"),
                "stopped macro recorder rejects additional events.");

            F87MacroRecordingBuffer unfinished = new F87MacroRecordingBuffer();
            unfinished.TryRecord(100, F87MacroAction.KeyDown, "Shift");
            unfinished.TryRecord(110, F87MacroAction.KeyDown, "A");
            IList<F87MacroEvent> finalized = unfinished.Stop(150);
            assert(finalized.Count == 4 &&
                finalized[2].Action == F87MacroAction.KeyUp &&
                finalized[3].Action == F87MacroAction.KeyUp &&
                finalized[2].TimeMilliseconds == 150 &&
                finalized[3].TimeMilliseconds == 150,
                "stopping a macro closes held keys at the stop time.");

            F87MacroRecordingBuffer bounded = new F87MacroRecordingBuffer();
            int maximumAcceptedInputEvents =
                F87Macro.MaximumEventCount - F87MacroKeyCatalog.All.Count;
            bool acceptedAllInputEvents = true;
            for (int index = 0; index < maximumAcceptedInputEvents; index++)
            {
                F87MacroAction action = index % 2 == 0
                    ? F87MacroAction.KeyDown
                    : F87MacroAction.KeyUp;
                acceptedAllInputEvents = bounded.TryRecord(index, action, "A") &&
                    acceptedAllInputEvents;
            }
            assert(acceptedAllInputEvents,
                "macro recorder accepts events below its reserved finalization limit.");
            F87MacroAction nextAction = maximumAcceptedInputEvents % 2 == 0
                ? F87MacroAction.KeyDown
                : F87MacroAction.KeyUp;
            assert(!bounded.TryRecord(
                    maximumAcceptedInputEvents,
                    nextAction,
                    "A") &&
                bounded.IsEventLimitReached,
                "macro recorder stops accepting input before key-release cleanup would overflow.");
            IList<F87MacroEvent> boundedEvents = bounded.Stop(maximumAcceptedInputEvents);
            assert(boundedEvents.Count <= F87Macro.MaximumEventCount,
                "macro recorder cleanup remains within the file-format event limit.");

            F87MacroRecordingBuffer durationBounded = new F87MacroRecordingBuffer();
            assert(!durationBounded.TryRecord(
                    F87Macro.MaximumDurationMilliseconds + 1,
                    F87MacroAction.KeyDown,
                    "A") &&
                durationBounded.IsDurationLimitReached,
                "macro recorder refuses events beyond the supported duration.");
            IList<F87MacroEvent> empty = durationBounded.Stop(
                F87Macro.MaximumDurationMilliseconds + 1);
            assert(empty.Count == 0,
                "duration-limit cleanup does not create an out-of-range event.");

            F87MacroRecordingBuffer unsupported = new F87MacroRecordingBuffer();
            assert(unsupported.TryRecord(10, F87MacroAction.KeyDown, "NotAKey") &&
                unsupported.EventCount == 0,
                "macro recorder skips keys outside the local event catalog.");

            F87MacroRecordingKeyState keyState = new F87MacroRecordingKeyState();
            IList<F87MacroKeyTransition> transitions = keyState.Process(
                true,
                0xA0,
                F87MacroAction.KeyDown,
                "Shift");
            assert(transitions.Count == 1 &&
                transitions[0].Action == F87MacroAction.KeyDown,
                "macro key state emits the first physical modifier press.");
            transitions = keyState.Process(
                true,
                0xA1,
                F87MacroAction.KeyDown,
                "Shift");
            assert(transitions.Count == 0,
                "left and right modifier presses share one logical held state.");
            transitions = keyState.Process(
                true,
                0xA0,
                F87MacroAction.KeyUp,
                "Shift");
            assert(transitions.Count == 0,
                "releasing one of two equivalent modifiers does not release the logical key.");
            transitions = keyState.Process(
                false,
                0xA1,
                F87MacroAction.KeyUp,
                "Shift");
            assert(transitions.Count == 1 &&
                transitions[0].Action == F87MacroAction.KeyUp &&
                transitions[0].Key == "Shift",
                "leaving the capture target closes the recorded modifier state.");
            transitions = keyState.Process(
                false,
                0x41,
                F87MacroAction.KeyDown,
                "A");
            assert(transitions.Count == 0,
                "keys typed in PulseDrive are not recorded.");
            transitions = keyState.Process(
                true,
                0x41,
                F87MacroAction.KeyDown,
                "A");
            assert(transitions.Count == 1 &&
                transitions[0].Action == F87MacroAction.KeyDown,
                "capture resumes without stale key-repeat state.");
        }
    }
}
