using System;
using System.Collections.Generic;

namespace PulseDrive.Core.Profiles
{
    public sealed class F87MacroRecordingBuffer
    {
        private static readonly int MaximumInputEventCount =
            F87Macro.MaximumEventCount - F87MacroKeyCatalog.All.Count;

        private readonly List<F87MacroEvent> _events = new List<F87MacroEvent>();
        private readonly HashSet<string> _heldKeys = new HashSet<string>(StringComparer.Ordinal);
        private bool _stopped;
        private int _lastEventTimeMilliseconds;

        public bool IsRecording
        {
            get { return !_stopped; }
        }

        public bool IsEventLimitReached { get; private set; }
        public bool IsDurationLimitReached { get; private set; }
        public int EventCount { get { return _events.Count; } }

        public bool TryRecord(
            int elapsedMilliseconds,
            F87MacroAction action,
            string key)
        {
            if (_stopped)
            {
                return false;
            }
            if (elapsedMilliseconds < 0)
            {
                throw new ArgumentOutOfRangeException("elapsedMilliseconds");
            }
            if (elapsedMilliseconds > F87Macro.MaximumDurationMilliseconds)
            {
                IsDurationLimitReached = true;
                return false;
            }
            if (action != F87MacroAction.KeyDown && action != F87MacroAction.KeyUp)
            {
                throw new ArgumentOutOfRangeException("action");
            }
            if (!F87MacroKeyCatalog.IsSupported(key))
            {
                return true;
            }

            bool held = _heldKeys.Contains(key);
            if ((action == F87MacroAction.KeyDown && held) ||
                (action == F87MacroAction.KeyUp && !held))
            {
                return true;
            }
            if (_events.Count >= MaximumInputEventCount)
            {
                IsEventLimitReached = true;
                return false;
            }

            int eventTime = Math.Max(_lastEventTimeMilliseconds, elapsedMilliseconds);
            _events.Add(new F87MacroEvent(eventTime, action, key));
            if (action == F87MacroAction.KeyDown)
            {
                _heldKeys.Add(key);
            }
            else
            {
                _heldKeys.Remove(key);
            }
            _lastEventTimeMilliseconds = eventTime;
            return true;
        }

        public IList<F87MacroEvent> Stop(int elapsedMilliseconds)
        {
            if (elapsedMilliseconds < 0)
            {
                throw new ArgumentOutOfRangeException("elapsedMilliseconds");
            }

            if (!_stopped)
            {
                int stopTime = Math.Min(
                    F87Macro.MaximumDurationMilliseconds,
                    Math.Max(_lastEventTimeMilliseconds, elapsedMilliseconds));
                List<string> heldKeys = new List<string>(_heldKeys);
                heldKeys.Sort(StringComparer.Ordinal);
                foreach (string key in heldKeys)
                {
                    _events.Add(new F87MacroEvent(stopTime, F87MacroAction.KeyUp, key));
                }
                _heldKeys.Clear();
                _lastEventTimeMilliseconds = stopTime;
                _stopped = true;
            }

            return _events.AsReadOnly();
        }
    }
}
