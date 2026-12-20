using System;
using System.Collections.Generic;
using System.Globalization;

namespace PulseDrive.Core.Profiles
{
    public enum F87MacroLoopMode
    {
        Once,
        FixedCount,
        UntilTriggerKeyReleased,
        UntilAnyKeyPressed
    }

    public enum F87MacroAction
    {
        KeyDown,
        KeyUp,
        HorizontalMove,
        VerticalMove,
        Wait,
        Wheel
    }

    public sealed class F87MacroEvent
    {
        public const int MaximumTimeMilliseconds = 600000;
        public static readonly IList<string> MouseButtons = Array.AsReadOnly(
            new[] { "鼠标左键", "鼠标右键", "鼠标中键", "鼠标侧键 1", "鼠标侧键 2" });

        public F87MacroEvent(int timeMilliseconds, F87MacroAction action, string key)
        {
            if (action != F87MacroAction.KeyDown && action != F87MacroAction.KeyUp)
            {
                throw new ArgumentOutOfRangeException("action");
            }
            ValidateTime(timeMilliseconds);
            if (!F87MacroKeyCatalog.IsSupported(key) && !MouseButtons.Contains(key))
            {
                throw new ArgumentException("宏包含不支持的按键名称。", "key");
            }

            TimeMilliseconds = timeMilliseconds;
            Action = action;
            Key = key;
            Value = 0;
        }

        public F87MacroEvent(int timeMilliseconds, F87MacroAction action, int value)
        {
            if (action != F87MacroAction.HorizontalMove &&
                action != F87MacroAction.VerticalMove &&
                action != F87MacroAction.Wheel &&
                action != F87MacroAction.Wait)
            {
                throw new ArgumentOutOfRangeException("action");
            }
            ValidateTime(timeMilliseconds);
            if (action == F87MacroAction.Wheel && (value == 0 || value < -127 || value > 127))
                throw new ArgumentOutOfRangeException("value", "滚轮步数应在 -127 至 127 之间且不能为零。");
            if (action == F87MacroAction.Wait &&
                (value < 1 || value > MaximumTimeMilliseconds))
            {
                throw new ArgumentOutOfRangeException(
                    "value",
                    "本机等待草稿必须为 1 至 600000 毫秒。");
            }

            TimeMilliseconds = timeMilliseconds;
            Action = action;
            Key = null;
            Value = value;
        }

        public int TimeMilliseconds { get; private set; }
        public F87MacroAction Action { get; private set; }
        public string Key { get; private set; }
        public int Value { get; private set; }

        private static void ValidateTime(int timeMilliseconds)
        {
            if (timeMilliseconds < 0 || timeMilliseconds > MaximumTimeMilliseconds)
            {
                throw new ArgumentOutOfRangeException(
                    "timeMilliseconds",
                    "宏事件时间必须在 0 至 600000 毫秒之间。");
            }
        }
    }

    public static class F87MacroEventEditing
    {
        public static int InsertSorted(
            IList<F87MacroEvent> events,
            F87MacroEvent macroEvent)
        {
            if (events == null)
            {
                throw new ArgumentNullException("events");
            }
            if (macroEvent == null)
            {
                throw new ArgumentNullException("macroEvent");
            }
            if (events.Count >= F87Macro.MaximumEventCount)
            {
                throw new ArgumentOutOfRangeException(
                    "events",
                    "宏最多支持 1024 个事件。");
            }
            EnsureUniqueKeyStartTime(events, -1, macroEvent);
            int insertionIndex = FindInsertionIndex(events, macroEvent);
            events.Insert(insertionIndex, macroEvent);
            return insertionIndex;
        }

        public static int ReplaceSorted(
            IList<F87MacroEvent> events,
            int index,
            F87MacroEvent macroEvent)
        {
            if (events == null)
            {
                throw new ArgumentNullException("events");
            }
            if (macroEvent == null)
            {
                throw new ArgumentNullException("macroEvent");
            }
            if (index < 0 || index >= events.Count)
            {
                throw new ArgumentOutOfRangeException("index");
            }
            EnsureUniqueKeyStartTime(events, index, macroEvent);
            events.RemoveAt(index);
            return InsertSorted(events, macroEvent);
        }

        private static void EnsureUniqueKeyStartTime(
            IList<F87MacroEvent> events,
            int ignoredIndex,
            F87MacroEvent macroEvent)
        {
            if (!HasUniqueKeyStartTime(events, ignoredIndex, macroEvent))
            {
                throw new ArgumentException(
                    "按键开始时间必须唯一。",
                    "macroEvent");
            }
        }

        public static bool HasUniqueKeyStartTime(
            IList<F87MacroEvent> events,
            int ignoredIndex,
            F87MacroEvent macroEvent)
        {
            if (events == null)
            {
                throw new ArgumentNullException("events");
            }
            if (macroEvent == null)
            {
                throw new ArgumentNullException("macroEvent");
            }
            if (ignoredIndex < -1 || ignoredIndex >= events.Count)
            {
                throw new ArgumentOutOfRangeException("ignoredIndex");
            }
            if (macroEvent.Action != F87MacroAction.KeyDown)
            {
                return true;
            }

            for (int index = 0; index < events.Count; index++)
            {
                if (index != ignoredIndex &&
                    events[index].Action == F87MacroAction.KeyDown &&
                    events[index].TimeMilliseconds == macroEvent.TimeMilliseconds)
                {
                    return false;
                }
            }

            return true;
        }

        private static int FindInsertionIndex(
            IList<F87MacroEvent> events,
            F87MacroEvent macroEvent)
        {
            int index = events.Count - 1;
            while (index >= 0 &&
                   events[index].TimeMilliseconds > macroEvent.TimeMilliseconds)
            {
                index--;
            }
            return index + 1;
        }
    }

    public static class F87MacroKeyCatalog
    {
        private static readonly HashSet<string> SupportedKeys = CreateSupportedKeys();

        public static IList<string> All
        {
            get
            {
                List<string> keys = new List<string>(SupportedKeys);
                keys.Sort(StringComparer.Ordinal);
                return keys.AsReadOnly();
            }
        }

        public static bool IsSupported(string key)
        {
            return key != null && SupportedKeys.Contains(key);
        }

        private static HashSet<string> CreateSupportedKeys()
        {
            HashSet<string> keys = new HashSet<string>(StringComparer.Ordinal);
            for (char value = 'A'; value <= 'Z'; value++)
            {
                keys.Add(value.ToString());
            }
            for (char value = '0'; value <= '9'; value++)
            {
                keys.Add(value.ToString());
            }
            for (int value = 1; value <= 24; value++)
            {
                keys.Add("F" + value.ToString(CultureInfo.InvariantCulture));
            }

            string[] named = new string[] {
                "Backspace", "CapsLock", "Ctrl", "Delete", "Down", "End", "Enter",
                "Escape", "Home", "Insert", "Left", "Alt", "PageDown", "PageUp",
                "Right", "Shift", "Space", "Tab", "Up",
                "Minus", "Equal", "LeftBracket", "RightBracket", "Backslash",
                "Hash", "Semicolon", "Quote", "Grave", "Comma", "Period", "Slash",
                "PrintScreen", "ScrollLock", "Pause",
                "NumLock", "NumDivide", "NumMultiply", "NumMinus", "NumPlus",
                "NumEnter", "Num1", "Num2", "Num3", "Num4", "Num5", "Num6",
                "Num7", "Num8", "Num9", "Num0", "NumDecimal", "NumEqual",
                "NumComma",
                "BackslashIso", "Application", "Ro", "Kana", "Yen",
                "Convert", "NonConvert", "Hangul", "Hanja", "LWin", "RCtrl",
                "RShift", "RAlt", "RWin", "LCtrl", "LShift", "LAlt",
                "Execute", "Help", "Menu", "Select", "Stop", "Again",
                "Undo", "Cut", "Copy", "Paste", "Find"
            };
            foreach (string key in named)
            {
                keys.Add(key);
            }
            return keys;
        }
    }

    public sealed class F87Macro
    {
        public const int MaximumNameLength = 64;
        public const int MaximumEventCount = 1024;
        public const int MaximumDurationMilliseconds = 600000;
        public const int MaximumExecutionCount = 999;

        private readonly IList<F87MacroEvent> _events;

        public F87Macro(
            string name,
            int durationMilliseconds,
            F87MacroLoopMode loopMode,
            int executionCount,
            IList<F87MacroEvent> events)
            : this(name, durationMilliseconds, loopMode, executionCount, null, events)
        {
        }

        public F87Macro(
            string name,
            int durationMilliseconds,
            F87MacroLoopMode loopMode,
            int executionCount,
            string triggerKey,
            IList<F87MacroEvent> events)
        {
            if (String.IsNullOrWhiteSpace(name) ||
                name.Length > MaximumNameLength ||
                !String.Equals(name, name.Trim(), StringComparison.Ordinal))
            {
                throw new ArgumentException("宏名称必须为 1 至 64 个字符且不能带首尾空格。", "name");
            }
            for (int index = 0; index < name.Length; index++)
            {
                if (Char.IsControl(name[index]) ||
                    (Char.IsSurrogate(name[index]) &&
                    (!Char.IsHighSurrogate(name[index]) ||
                        index + 1 >= name.Length ||
                        !Char.IsLowSurrogate(name[index + 1]))))
                {
                    throw new ArgumentException("宏名称包含无效字符。", "name");
                }
                if (Char.IsHighSurrogate(name[index]))
                {
                    index++;
                }
            }
            if (durationMilliseconds < 1 || durationMilliseconds > MaximumDurationMilliseconds)
            {
                throw new ArgumentOutOfRangeException(
                    "durationMilliseconds",
                    "宏时长必须在 1 至 600000 毫秒之间。");
            }
            if (loopMode < F87MacroLoopMode.Once ||
                loopMode > F87MacroLoopMode.UntilAnyKeyPressed)
            {
                throw new ArgumentOutOfRangeException("loopMode");
            }
            if (loopMode == F87MacroLoopMode.Once)
            {
                if (executionCount != 1)
                {
                    throw new ArgumentOutOfRangeException(
                        "executionCount",
                        "单次宏的执行轮数必须为 1。");
                }
            }
            else if (loopMode == F87MacroLoopMode.FixedCount)
            {
                if (executionCount < 1 || executionCount > MaximumExecutionCount)
                {
                    throw new ArgumentOutOfRangeException(
                        "executionCount",
                        "执行轮数必须在 1 至 999 之间。");
                }
            }
            else if (executionCount != 0)
            {
                throw new ArgumentOutOfRangeException(
                    "executionCount",
                    "按键触发循环不使用固定执行轮数。");
            }
            bool requiresTriggerKey = loopMode == F87MacroLoopMode.UntilTriggerKeyReleased;
            if (requiresTriggerKey)
            {
                if (!F87MacroKeyCatalog.IsSupported(triggerKey))
                {
                    throw new ArgumentException(
                        "按键触发循环必须指定受支持的触发键。",
                        "triggerKey");
                }
            }
            else if (triggerKey != null)
            {
                throw new ArgumentException(
                    "单次或固定轮数宏不能包含触发键。",
                    "triggerKey");
            }
            if (events == null)
            {
                throw new ArgumentNullException("events");
            }
            if (events.Count > MaximumEventCount)
            {
                throw new ArgumentOutOfRangeException(
                    "events",
                    "宏最多支持 1024 个事件。");
            }

            List<F87MacroEvent> copy = new List<F87MacroEvent>(events.Count);
            HashSet<int> keyDownTimes = new HashSet<int>();
            int previousTime = -1;
            foreach (F87MacroEvent macroEvent in events)
            {
                if (macroEvent == null)
                {
                    throw new ArgumentException("宏事件不能为 null。", "events");
                }
                if (macroEvent.TimeMilliseconds < previousTime)
                {
                    throw new ArgumentException("宏事件必须按时间顺序排列。", "events");
                }
                if (macroEvent.TimeMilliseconds > durationMilliseconds)
                {
                    throw new ArgumentException("宏事件时间不能超过宏总时长。", "events");
                }
                if (macroEvent.Action == F87MacroAction.Wait &&
                    (long)macroEvent.TimeMilliseconds + macroEvent.Value > durationMilliseconds)
                {
                    throw new ArgumentException("本机等待草稿不能超出宏总时长。", "events");
                }
                if (macroEvent.Action == F87MacroAction.KeyDown &&
                    !keyDownTimes.Add(macroEvent.TimeMilliseconds))
                {
                    throw new ArgumentException("按键开始时间必须唯一。", "events");
                }
                previousTime = macroEvent.TimeMilliseconds;
                copy.Add(macroEvent);
            }

            Name = name;
            DurationMilliseconds = durationMilliseconds;
            LoopMode = loopMode;
            ExecutionCount = executionCount;
            TriggerKey = triggerKey;
            _events = copy.AsReadOnly();
        }

        public string Name { get; private set; }
        public int DurationMilliseconds { get; private set; }
        public F87MacroLoopMode LoopMode { get; private set; }
        public int ExecutionCount { get; private set; }
        public string TriggerKey { get; private set; }
        public IList<F87MacroEvent> Events
        {
            get { return _events; }
        }
    }

    public sealed class F87MacroPreviewRow
    {
        internal F87MacroPreviewRow(
            int iteration,
            long absoluteTimeMilliseconds,
            F87MacroEvent macroEvent)
        {
            Iteration = iteration;
            AbsoluteTimeMilliseconds = absoluteTimeMilliseconds;
            Event = macroEvent;
        }

        public int Iteration { get; private set; }
        public long AbsoluteTimeMilliseconds { get; private set; }
        public F87MacroEvent Event { get; private set; }
    }

    public sealed class F87MacroPreview
    {
        internal F87MacroPreview(IList<F87MacroPreviewRow> rows, bool isPartial)
        {
            Rows = rows;
            IsPartial = isPartial;
        }

        public IList<F87MacroPreviewRow> Rows { get; private set; }
        public bool IsPartial { get; private set; }
    }

    public sealed class F87MacroKeyInterval
    {
        internal F87MacroKeyInterval(
            string key,
            int? startTimeMilliseconds,
            int? endTimeMilliseconds,
            int? startEventIndex,
            int? endEventIndex)
        {
            Key = key;
            StartTimeMilliseconds = startTimeMilliseconds;
            EndTimeMilliseconds = endTimeMilliseconds;
            StartEventIndex = startEventIndex;
            EndEventIndex = endEventIndex;
        }

        public string Key { get; private set; }
        public int? StartTimeMilliseconds { get; private set; }
        public int? EndTimeMilliseconds { get; private set; }
        public int? StartEventIndex { get; private set; }
        public int? EndEventIndex { get; private set; }

        public bool IsComplete
        {
            get { return StartTimeMilliseconds.HasValue && EndTimeMilliseconds.HasValue; }
        }

        public int? DurationMilliseconds
        {
            get
            {
                return IsComplete
                    ? EndTimeMilliseconds.Value - StartTimeMilliseconds.Value
                    : (int?)null;
            }
        }
    }

    public static class F87MacroTimeline
    {
        public const int MaximumPreviewRows = 10000;
        private const int InfiniteLoopPreviewIterations = 3;

        public static IList<F87MacroKeyInterval> GetKeyIntervals(
            IList<F87MacroEvent> events)
        {
            if (events == null)
            {
                throw new ArgumentNullException("events");
            }

            Dictionary<string, Queue<PendingKeyDown>> pending =
                new Dictionary<string, Queue<PendingKeyDown>>(StringComparer.Ordinal);
            List<F87MacroKeyInterval> intervals =
                new List<F87MacroKeyInterval>();
            int previousTime = -1;
            for (int index = 0; index < events.Count; index++)
            {
                F87MacroEvent macroEvent = events[index];
                if (macroEvent == null)
                {
                    throw new ArgumentException(
                        "宏事件不能为 null。",
                        "events");
                }
                if (macroEvent.TimeMilliseconds < previousTime)
                {
                    throw new ArgumentException(
                        "宏事件必须按时间排序。",
                        "events");
                }
                previousTime = macroEvent.TimeMilliseconds;

                if (macroEvent.Action == F87MacroAction.KeyDown)
                {
                    Queue<PendingKeyDown> starts;
                    if (!pending.TryGetValue(macroEvent.Key, out starts))
                    {
                        starts = new Queue<PendingKeyDown>();
                        pending.Add(macroEvent.Key, starts);
                    }
                    starts.Enqueue(new PendingKeyDown(
                        macroEvent.Key,
                        macroEvent.TimeMilliseconds,
                        index));
                }
                else if (macroEvent.Action == F87MacroAction.KeyUp)
                {
                    Queue<PendingKeyDown> starts;
                    if (pending.TryGetValue(macroEvent.Key, out starts) &&
                        starts.Count > 0)
                    {
                        PendingKeyDown start = starts.Dequeue();
                        intervals.Add(new F87MacroKeyInterval(
                            macroEvent.Key,
                            start.TimeMilliseconds,
                            macroEvent.TimeMilliseconds,
                            start.EventIndex,
                            index));
                    }
                    else
                    {
                        intervals.Add(new F87MacroKeyInterval(
                            macroEvent.Key,
                            null,
                            macroEvent.TimeMilliseconds,
                            null,
                            index));
                    }
                }
            }

            foreach (Queue<PendingKeyDown> starts in pending.Values)
            {
                while (starts.Count > 0)
                {
                    PendingKeyDown start = starts.Dequeue();
                    intervals.Add(new F87MacroKeyInterval(
                        start.Key,
                        start.TimeMilliseconds,
                        null,
                        start.EventIndex,
                        null));
                }
            }

            intervals.Sort(CompareKeyIntervals);
            return intervals.AsReadOnly();
        }

        public static F87MacroPreview Expand(F87Macro macro, int maximumRows)
        {
            if (macro == null)
            {
                throw new ArgumentNullException("macro");
            }
            if (maximumRows < 1 || maximumRows > MaximumPreviewRows)
            {
                throw new ArgumentOutOfRangeException("maximumRows");
            }

            int iterations;
            bool infinite = macro.LoopMode == F87MacroLoopMode.UntilTriggerKeyReleased ||
                macro.LoopMode == F87MacroLoopMode.UntilAnyKeyPressed;
            if (infinite)
            {
                iterations = InfiniteLoopPreviewIterations;
            }
            else if (macro.LoopMode == F87MacroLoopMode.FixedCount)
            {
                iterations = macro.ExecutionCount;
            }
            else
            {
                iterations = 1;
            }

            List<F87MacroPreviewRow> rows = new List<F87MacroPreviewRow>();
            bool partial = infinite && macro.Events.Count > 0;
            for (int iteration = 0; iteration < iterations; iteration++)
            {
                foreach (F87MacroEvent macroEvent in macro.Events)
                {
                    if (rows.Count == maximumRows)
                    {
                        partial = true;
                        return new F87MacroPreview(rows.AsReadOnly(), partial);
                    }
                    long absoluteTime = (long)iteration * macro.DurationMilliseconds +
                        macroEvent.TimeMilliseconds;
                    rows.Add(new F87MacroPreviewRow(iteration + 1, absoluteTime, macroEvent));
                }
            }

            return new F87MacroPreview(rows.AsReadOnly(), partial);
        }

        private static int CompareKeyIntervals(
            F87MacroKeyInterval left,
            F87MacroKeyInterval right)
        {
            int leftIndex = left.StartEventIndex.HasValue
                ? left.StartEventIndex.Value
                : left.EndEventIndex.Value;
            int rightIndex = right.StartEventIndex.HasValue
                ? right.StartEventIndex.Value
                : right.EndEventIndex.Value;
            return leftIndex.CompareTo(rightIndex);
        }

        private sealed class PendingKeyDown
        {
            public PendingKeyDown(string key, int timeMilliseconds, int eventIndex)
            {
                Key = key;
                TimeMilliseconds = timeMilliseconds;
                EventIndex = eventIndex;
            }

            public string Key { get; private set; }
            public int TimeMilliseconds { get; private set; }
            public int EventIndex { get; private set; }
        }
    }
}
