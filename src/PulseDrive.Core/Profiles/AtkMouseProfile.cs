using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using PulseDrive.Core.Devices.Atk;
using PulseDrive.Core.Protocols.Atk;

namespace PulseDrive.Core.Profiles
{
    // A profile stores editing intentions only. It cannot be used as a backup.
    [DataContract]
    public sealed class AtkMouseProfile
    {
        [DataMember] public int Version = 1;
        [DataMember] public int? Rate, Count, Current, Debounce, Sleep;
        [DataMember] public bool? MotionSync, Linear, Ripple;
        [DataMember] public int? LiftOff, IndicatorEffect, Brightness, Speed;
        [DataMember] public bool? Indicator;
        [DataMember] public bool? FarDistance;
        [DataMember] public int?[] Colors = new int?[8];
        [DataMember] public int?[] X = new int?[8], Y = new int?[8];
        [DataMember] public int[] Buttons = new int[6];
        [DataMember] public int[] Repeats = new int[6];
        [DataMember] public int[] FireInterval = new int[6], FireTimes = new int[6];
        private static readonly int[] Media = { 0x6F, 0x70, 0x183, 0xB7, 0xCD, 0xB6, 0xB5, 0xE2, 0xE9, 0xEA,
            0x18A, 0x223, 0x221, 0x227, 0x22A, 0x226, 0x225, 0x224, 0x192, 0x194 };
        [DataMember] public int[][] Shortcuts = new int[6][];
        [DataMember] public List<AtkMouseStep>[] Macros = new List<AtkMouseStep>[7];

        public static AtkMouseProfile Load(string path)
        {
            using (FileStream file = File.OpenRead(path))
            {
                if (file.Length > 131072) throw new InvalidDataException("ATK profile exceeds 128 KiB.");
                AtkMouseProfile profile = new DataContractJsonSerializer(typeof(AtkMouseProfile))
                    .ReadObject(file) as AtkMouseProfile;
                if (profile == null) throw new InvalidDataException("Invalid ATK profile.");
                if (profile.Colors == null) profile.Colors = new int?[8];
                if (profile.FireInterval == null) profile.FireInterval = new int[6];
                if (profile.FireTimes == null) profile.FireTimes = new int[6];
                profile.Validate();
                return profile;
            }
        }

        public void Save(string path)
        {
            Validate();
            using (MemoryStream stream = new MemoryStream())
            {
                new DataContractJsonSerializer(typeof(AtkMouseProfile)).WriteObject(stream, this);
                DragonflyR1SeRawBackupFile.AtomicWrite(path, stream.ToArray(), true);
            }
        }

        public static bool SupportedKey(int code)
        {
            return (code >= 4 && code <= 0x52) || (code >= 0xE0 && code <= 0xE7) ||
                (code >= 0x1000 && Media.Contains(code - 0x1000)) ||
                (code >= 0x2000 && new[] { 1, 2, 4, 8, 16 }.Contains(code - 0x2000));
        }

        public void Validate()
        {
            if (Colors == null || Colors.Length != 8 || Colors.Any(c => c < 0 || c > 0xFFFFFF) ||
                LiftOff < 1 || LiftOff > 2 || IndicatorEffect < 1 || IndicatorEffect > 2 ||
                (Brightness.HasValue && Brightness != 16 && Brightness != 128 && Brightness != 255) ||
                (Speed.HasValue && Speed != 1 && Speed != 3 && Speed != 5))
                throw new InvalidDataException("请检查抬起高度与 DPI 灯光参数。");
            if (Version != 1 || X == null || X.Length != 8 || Y == null || Y.Length != 8 ||
                Buttons == null || Buttons.Length != 6 || Repeats == null || Repeats.Length != 6 ||
                FireInterval == null || FireInterval.Length != 6 || FireTimes == null || FireTimes.Length != 6 ||
                Shortcuts == null || Shortcuts.Length != 6 || Macros == null || Macros.Length != 7)
                throw new InvalidDataException("ATK 配置版本或槽位数量不正确。");
            if ((Rate.HasValue && Array.IndexOf(new[] { 125, 250, 500, 1000 }, Rate.Value) < 0) ||
                (Debounce.HasValue && Array.IndexOf(new[] { 0, 1, 2, 4, 8, 15, 20 }, Debounce.Value) < 0) ||
                (Sleep.HasValue && Array.IndexOf(new[] { 10, 30, 50, 60, 120, 900, 1800 }, Sleep.Value) < 0) ||
                Count < 1 || Count > 8 || Current < 1 || Current > 8 || Current > Count)
                throw new InvalidDataException("请核对鼠标参数及当前 DPI 档位。");
            for (int i = 0; i < 8; i++)
            {
                byte[] stage;
                if (X[i].HasValue != Y[i].HasValue || (X[i].HasValue &&
                    !DragonflyR1SeMouseDpiCodec.TryEncodeAxes(X[i].Value, Y[i].Value, out stage)))
                    throw new InvalidDataException("第 " + (i + 1) + " 档需要有效的 X 和 Y DPI。");
            }
            for (int i = 0; i < 6; i++)
            {
                int button = Buttons[i];
                if (button < 0 || button > 28 || (button >= 14 && button <= 20 && (Repeats[i] < 1 || Repeats[i] > 255)) ||
                    (button == 23 && (FireInterval[i] < 3 || FireInterval[i] > 255 || FireTimes[i] < 0 || FireTimes[i] > 3)))
                    throw new InvalidDataException("按键动作或宏重复方式无效。");
                if (button == 13)
                {
                    int[] keys = Shortcuts[i];
                    if (keys == null || keys.Length == 0 || keys.Length > 3)
                        throw new InvalidDataException("快捷键需选择一至三个键。");
                    HashSet<int> used = new HashSet<int>();
                    foreach (int key in keys)
                        if (!SupportedKey(key) || !used.Add(key)) throw new InvalidDataException("快捷键重复或不受支持。");
                }
            }
            foreach (List<AtkMouseStep> steps in Macros)
            {
                if (steps == null) continue;
                if (steps.Count > DragonflyR1SeMouseMacroCodec.MaximumEditableActionCount)
                    throw new InvalidDataException("单槽宏最多可编辑 69 个事件。");
                HashSet<int> down = new HashSet<int>();
                foreach (AtkMouseStep step in steps)
                    if (step == null || !SupportedKey(step.Key) || step.Delay < 1 || step.Delay > 65535 ||
                        !(step.Down ? down.Add(step.Key) : down.Remove(step.Key)))
                        throw new InvalidDataException("请检查宏的按下、释放顺序及每一步的延迟。");
                if (down.Count != 0) throw new InvalidDataException("宏中仍有按键未释放。");
            }
        }

        public DragonflyR1SeConfigurationDraft CreateDraft(DragonflyR1SeRawBackup baseline)
        {
            Validate();
            DragonflyR1SeConfigurationDraft result = new DragonflyR1SeConfigurationDraft(baseline);
            if (LiftOff.HasValue) result.SetLiftOff(LiftOff.Value);
            if (FarDistance.HasValue && FarDistance != baseline.FarDistance) result.SetFarDistance(FarDistance.Value);
            result.SetIndicator(IndicatorEffect, Brightness, Speed, Indicator);
            for (int i = 0; i < 8; i++)
                if (Colors[i].HasValue) result.SetStageColor(i + 1, Colors[i].Value);
            if (Count.HasValue) result.SetStageCount(Count.Value);
            if (Current.HasValue) result.SetCurrentStage(Current.Value);
            if (Rate.HasValue) result.SetReportRate(Rate.Value);
            if (Debounce.HasValue) result.SetDebounce(Debounce.Value);
            if (Sleep.HasValue) result.SetSleepSeconds(Sleep.Value);
            if (MotionSync.HasValue) result.SetMotionSync(MotionSync.Value);
            if (Linear.HasValue) result.SetLinearCorrection(Linear.Value);
            if (Ripple.HasValue) result.SetRippleControl(Ripple.Value);
            for (int i = 0; i < 8; i++)
                if (X[i].HasValue) result.SetDpi(i + 1, X[i].Value, Y[i].Value);
            for (int i = 0; i < 7; i++)
            {
                if (Macros[i] == null) continue;
                List<DragonflyR1SeMouseMacroAction> actions = new List<DragonflyR1SeMouseMacroAction>();
                foreach (AtkMouseStep step in Macros[i])
                    actions.Add(DragonflyR1SeMouseMacroCodec.CreateAction(KeyType(step.Key), step.Down,
                        KeyValue(step.Key), HighValue(step.Key), (ushort)step.Delay));
                result.SetMacro(i, actions);
            }
            for (int i = 0; i < 6; i++)
            {
                int action = Buttons[i];
                if (action == 0) continue;
                if (action == 13)
                {
                    List<DragonflyR1SeMouseShortcutAction> chord = new List<DragonflyR1SeMouseShortcutAction>();
                    foreach (bool down in new[] { true, false })
                        foreach (int key in Shortcuts[i])
                            chord.Add(DragonflyR1SeMouseShortcutCodec.CreateAction(KeyType(key), down, KeyValue(key), HighValue(key)));
                    result.SetShortcut(i, chord);
                }
                else result.SetButton(i, action <= 5 ? DragonflyR1SeMouseButtonCodec.CreateMouseButton((byte)(1 << (action - 1))) :
                    action <= 8 ? DragonflyR1SeMouseButtonCodec.CreateDpiAction((byte)(action - 5)) :
                    action <= 10 ? DragonflyR1SeMouseButtonCodec.CreateWheelAction((byte)(action - 8)) :
                    action == 11 ? DragonflyR1SeMouseButtonCodec.CreateReportRateCycle() :
                    action == 12 ? DragonflyR1SeMouseButtonCodec.CreateDisabled() :
                    action == 21 || action == 22 ? DragonflyR1SeMouseButtonCodec.CreateHorizontalWheel(action == 22) :
                    action == 23 ? DragonflyR1SeMouseButtonCodec.CreateFirepower((byte)FireInterval[i], (byte)FireTimes[i]) :
                    action == 28 ? DragonflyR1SeMouseButtonCodec.CreateMouseButton(0) :
                    action >= 24 ? DragonflyR1SeMouseButtonCodec.CreateProfileKey(action - 24) :
                    DragonflyR1SeMouseButtonCodec.CreateMacroReference((byte)(action - 14), (byte)Repeats[i]));
            }
            result.ValidateBindings();
            return result;
        }

        private static int? Pair(byte[] data, int offset, params int[] choices)
        {
            int value = data[offset];
            return ((value + data[offset + 1]) & 255) == 0x55 && choices.Contains(value) ? (int?)value : null;
        }

        private static bool? Flag(byte[] data, int offset)
        {
            int? value = Pair(data, offset, 0, 1);
            return value.HasValue ? (bool?)(value == 1) : null;
        }

        private static int DecodeKey(byte[] raw)
        {
            if (raw[0] == 0x82 || raw[0] == 0x42 || raw[0] == 0x84 || raw[0] == 0x44)
            {
                int code = (raw[0] & 7) == 2 ? 0x1000 + raw[1] + (raw[2] << 8) : raw[2] == 0 ? 0x2000 + raw[1] : 0;
                return SupportedKey(code) ? code : 0;
            }
            if (raw[2] != 0) return 0;
            for (int code = 4; code <= 231; code++)
                if (SupportedKey(code) && raw[0] == (KeyType(code) | (raw[0] >= 128 ? 128 : 64)) &&
                    raw[1] == KeyValue(code)) return code;
            return 0;
        }

        public static AtkMouseProfile FromBackup(DragonflyR1SeRawBackup backup)
        {
            if (backup == null) throw new ArgumentNullException("backup");
            byte[] main = backup.CopyRegion(0), perf = backup.CopyRegion(0xA9), light = backup.CopyRegion(0x4C);
            AtkMouseProfile p = new AtkMouseProfile
            {
                Rate = 1000 / Pair(main, 0, 1, 2, 4, 8),
                Count = Pair(main, 2, 1, 2, 3, 4, 5, 6, 7, 8),
                Current = Pair(main, 4, 0, 1, 2, 3, 4, 5, 6, 7) + 1,
                LiftOff = Pair(backup.CopyRegion(10), 0, 1, 2),
                FarDistance = backup.FarDistance,
                Debounce = Pair(perf, 0, 0, 1, 2, 4, 8, 15, 20),
                MotionSync = Flag(perf, 2), Sleep = 10 * Pair(perf, 4, 1, 3, 5, 6, 12, 90, 180),
                Linear = Flag(perf, 6), Ripple = Flag(perf, 8),
                IndicatorEffect = Pair(light, 0, 1, 2), Brightness = Pair(light, 2, 16, 128, 255),
                Speed = Pair(light, 4, 1, 3, 5), Indicator = Flag(light, 6)
            };
            for (int i = 0; i < 8; i++)
            {
                int offset = i % 2 * 4, x, y;
                byte[] dpi = backup.CopyRegion(12 + i / 2 * 8).Skip(offset).Take(4).ToArray();
                if (DragonflyR1SeMouseDpiCodec.TryDecodeAxes(dpi, out x, out y))
                {
                    p.X[i] = x;
                    p.Y[i] = y;
                }
                byte[] rgb = backup.CopyRegion(44 + i / 2 * 8).Skip(offset).Take(4).ToArray();
                if (DragonflyR1SeRawLayout.ValidChecksum(rgb))
                    p.Colors[i] = rgb[0] << 16 | rgb[1] << 8 | rgb[2];
            }
            for (int i = 0; i < 7; i++)
            {
                DragonflyR1SeMouseMacro macro;
                if (!DragonflyR1SeMouseMacroCodec.TryParseSlotData(i, backup.CopyRegion(0x300 + i * 384), out macro) ||
                    macro.ActionCount == 0 || macro.ActionCount > DragonflyR1SeMouseMacroCodec.MaximumEditableActionCount) continue;
                p.Macros[i] = macro.Actions.Select(a => new AtkMouseStep
                    { Key = DecodeKey(a.CopyRawBytes()), Down = a.IsDown, Delay = a.Delay }).ToList();
                try { p.Validate(); }
                catch (InvalidDataException) { p.Macros[i] = null; }
            }
            for (int i = 0; i < 6; i++)
            {
                IList<DragonflyR1SeMouseButtonRecord> buttons;
                if (!DragonflyR1SeMouseButtonCodec.TryParseBlock(backup.CopyRegion(96 + i / 2 * 8), out buttons)) continue;
                DragonflyR1SeMouseButtonRecord r = buttons[i % 2];
                int value = r.Value1;
                if (r.KeyClass == 4 && value >= 3 && r.Value2 <= 3)
                {
                    p.Buttons[i] = 23;
                    p.FireInterval[i] = value;
                    p.FireTimes[i] = r.Value2;
                }
                if (r.KeyClass == 6 && value < 7 && r.Value2 > 0 && p.Macros[value] != null)
                {
                    p.Buttons[i] = 14 + value;
                    p.Repeats[i] = r.Value2;
                }
                if (r.Value2 != 0) continue;
                if (r.KeyClass == 1) p.Buttons[i] = Array.IndexOf(new[] { 1, 2, 4, 8, 16 }, value) + 1;
                if (r.KeyClass == 1 && value == 0) p.Buttons[i] = 28;
                if (r.KeyClass == 3 && value >= 1 && value <= 2) p.Buttons[i] = 20 + value;
                if (r.KeyClass == 9 && (backup.FirmwareMajor << 8 | backup.FirmwareMinor) >= 0x0211 &&
                    (value == 255 || (value >= 161 && value <= 163)))
                    p.Buttons[i] = value == 255 ? 27 : 24 + value - 161;
                if (r.KeyClass == 2 && value >= 1 && value <= 3) p.Buttons[i] = 5 + value;
                if (r.KeyClass == 11 && value >= 1 && value <= 2) p.Buttons[i] = 8 + value;
                if (value != 0) continue;
                if (r.KeyClass == 7) p.Buttons[i] = 11;
                if (r.KeyClass == 0) p.Buttons[i] = 12;
                DragonflyR1SeMouseShortcutData shortcut;
                if (r.KeyClass != 5 || !DragonflyR1SeMouseShortcutCodec.TryParseData(
                    backup.CopyRegion(256 + 32 * i), out shortcut)) continue;
                int n = shortcut.Actions.Count / 2;
                int[] keys = shortcut.Actions.Take(n).Select(a => DecodeKey(a.CopyRawBytes())).ToArray();
                if (n > 0 && n * 2 == shortcut.Actions.Count && !keys.Contains(0) && keys.Distinct().Count() == n &&
                    Enumerable.Range(0, n).All(k => shortcut.Actions[k].IsDown && !shortcut.Actions[n + k].IsDown &&
                        DecodeKey(shortcut.Actions[n + k].CopyRawBytes()) == keys[k]))
                {
                    p.Buttons[i] = 13;
                    p.Shortcuts[i] = keys;
                }
            }
            p.Validate();
            if (p.CreateDraft(backup).ChangedBlockCount != 0)
                throw new InvalidDataException("无法无损导入此鼠标配置，原始备份仍可使用。");
            return p;
        }

        private static byte KeyType(int key) { return (byte)(key >= 8192 ? 4 : key >= 4096 ? 2 : key >= 224 ? 0 : 1); }
        private static byte KeyValue(int key) { return (byte)(KeyType(key) == 0 ? 1 << (key - 224) : key); }
        private static byte HighValue(int key) { return (byte)(KeyType(key) == 2 ? (key - 4096) >> 8 : 0); }
    }

    [DataContract]
    public sealed class AtkMouseStep
    {
        [DataMember] public int Key { get; set; }
        [DataMember] public bool Down { get; set; }
        [DataMember] public int Delay { get; set; }
    }
}
