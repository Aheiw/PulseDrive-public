using System;
using PulseDrive.Core.Protocols.Aula;

namespace PulseDrive.Core.Profiles
{
    public sealed class F87ProfileSettings
    {
        public F87ProfileSettings(
            int effectId,
            int brightness,
            int speed,
            bool spectrumMode,
            decimal sleepMinutes,
            int debounceMilliseconds,
            F87RgbColor color)
        {
            if (!F87ProWirelessControlCodec.IsSupportedEffect(effectId))
            {
                throw new ArgumentOutOfRangeException("effectId", "配置档不支持此灯效。");
            }
            if (brightness < 0 || brightness > 4)
            {
                throw new ArgumentOutOfRangeException("brightness", "亮度必须在 0 至 4 之间。");
            }
            if (speed < 0 || speed > 4)
            {
                throw new ArgumentOutOfRangeException("speed", "速度必须在 0 至 4 之间。");
            }
            if (!F87ProWirelessControlCodec.IsSupportedSleep(sleepMinutes))
            {
                throw new ArgumentOutOfRangeException("sleepMinutes", "休眠时间必须在 0 至 60 分钟之间。");
            }
            if (debounceMilliseconds < 1 || debounceMilliseconds > 5)
            {
                throw new ArgumentOutOfRangeException(
                    "debounceMilliseconds",
                    "防抖时间必须在 1 至 5 毫秒之间。");
            }
            bool requiresColor = effectId != 0 && !spectrumMode;
            if (requiresColor && color == null)
            {
                throw new ArgumentException("单色配置档必须明确指定颜色。", "color");
            }
            if (!requiresColor && color != null)
            {
                throw new ArgumentException("关闭灯效或光谱模式不能包含单色颜色。", "color");
            }

            EffectId = effectId;
            Brightness = brightness;
            Speed = speed;
            SpectrumMode = spectrumMode;
            SleepMinutes = sleepMinutes;
            DebounceMilliseconds = debounceMilliseconds;
            Color = color;
        }

        public int EffectId { get; private set; }
        public int Brightness { get; private set; }
        public int Speed { get; private set; }
        public bool SpectrumMode { get; private set; }
        public decimal SleepMinutes { get; private set; }
        public int DebounceMilliseconds { get; private set; }
        public F87RgbColor Color { get; private set; }
    }

    public sealed class F87Profile
    {
        public const int MaximumNameLength = 64;

        public F87Profile(string name, F87ProfileSettings settings)
        {
            if (String.IsNullOrWhiteSpace(name) || name.Length > MaximumNameLength)
            {
                throw new ArgumentException("配置档名称必须为 1 至 64 个字符。", "name");
            }
            if (!String.Equals(name, name.Trim(), StringComparison.Ordinal))
            {
                throw new ArgumentException("配置档名称不能以空白字符开头或结尾。", "name");
            }
            for (int index = 0; index < name.Length; index++)
            {
                if (Char.IsControl(name[index]) ||
                    (Char.IsSurrogate(name[index]) &&
                    (!Char.IsHighSurrogate(name[index]) ||
                        index + 1 >= name.Length ||
                        !Char.IsLowSurrogate(name[index + 1]))))
                {
                    throw new ArgumentException("配置档名称包含无效字符。", "name");
                }
                if (Char.IsHighSurrogate(name[index]))
                {
                    index++;
                }
            }
            if (settings == null)
            {
                throw new ArgumentNullException("settings");
            }

            Name = name;
            Settings = settings;
        }

        public string Name { get; private set; }
        public F87ProfileSettings Settings { get; private set; }

        public F87Profile Rename(string name)
        {
            return new F87Profile(name, Settings);
        }

        public F87Profile Copy(string name)
        {
            return new F87Profile(name, Settings);
        }
    }
}
