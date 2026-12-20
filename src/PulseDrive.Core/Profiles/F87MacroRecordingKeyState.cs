using System;
using System.Collections.Generic;

namespace PulseDrive.Core.Profiles
{
    public sealed class F87MacroKeyTransition
    {
        internal F87MacroKeyTransition(F87MacroAction action, string key)
        {
            Action = action;
            Key = key;
        }

        public F87MacroAction Action { get; private set; }
        public string Key { get; private set; }
    }

    public sealed class F87MacroRecordingKeyState
    {
        private readonly Dictionary<uint, string> _heldPhysicalKeys =
            new Dictionary<uint, string>();
        private readonly Dictionary<string, int> _heldLogicalKeys =
            new Dictionary<string, int>(StringComparer.Ordinal);
        private bool _captureStateKnown;
        private bool _capturing;

        public IList<F87MacroKeyTransition> Process(
            bool capture,
            uint physicalKey,
            F87MacroAction action,
            string logicalKey)
        {
            if (action != F87MacroAction.KeyDown && action != F87MacroAction.KeyUp)
            {
                throw new ArgumentOutOfRangeException("action");
            }

            if (_captureStateKnown && _capturing && !capture)
            {
                _capturing = false;
                return ReleaseAllHeldKeys();
            }

            _captureStateKnown = true;
            _capturing = capture;
            if (!capture || (!F87MacroKeyCatalog.IsSupported(logicalKey) &&
                !F87MacroEvent.MouseButtons.Contains(logicalKey)))
            {
                return EmptyTransitions();
            }

            if (action == F87MacroAction.KeyDown)
            {
                if (_heldPhysicalKeys.ContainsKey(physicalKey))
                {
                    return EmptyTransitions();
                }

                _heldPhysicalKeys.Add(physicalKey, logicalKey);
                int heldCount;
                _heldLogicalKeys.TryGetValue(logicalKey, out heldCount);
                _heldLogicalKeys[logicalKey] = heldCount + 1;
                return heldCount == 0
                    ? OneTransition(F87MacroAction.KeyDown, logicalKey)
                    : EmptyTransitions();
            }

            string pressedLogicalKey;
            if (!_heldPhysicalKeys.TryGetValue(physicalKey, out pressedLogicalKey))
            {
                return EmptyTransitions();
            }

            _heldPhysicalKeys.Remove(physicalKey);
            int remaining = _heldLogicalKeys[pressedLogicalKey] - 1;
            if (remaining == 0)
            {
                _heldLogicalKeys.Remove(pressedLogicalKey);
                return OneTransition(F87MacroAction.KeyUp, pressedLogicalKey);
            }

            _heldLogicalKeys[pressedLogicalKey] = remaining;
            return EmptyTransitions();
        }

        private IList<F87MacroKeyTransition> ReleaseAllHeldKeys()
        {
            List<string> keys = new List<string>(_heldLogicalKeys.Keys);
            keys.Sort(StringComparer.Ordinal);
            List<F87MacroKeyTransition> transitions =
                new List<F87MacroKeyTransition>(keys.Count);
            foreach (string key in keys)
            {
                transitions.Add(new F87MacroKeyTransition(F87MacroAction.KeyUp, key));
            }

            _heldPhysicalKeys.Clear();
            _heldLogicalKeys.Clear();
            return transitions.AsReadOnly();
        }

        private static IList<F87MacroKeyTransition> EmptyTransitions()
        {
            return new List<F87MacroKeyTransition>().AsReadOnly();
        }

        private static IList<F87MacroKeyTransition> OneTransition(
            F87MacroAction action,
            string key)
        {
            return new List<F87MacroKeyTransition>
            {
                new F87MacroKeyTransition(action, key)
            }.AsReadOnly();
        }
    }
}
