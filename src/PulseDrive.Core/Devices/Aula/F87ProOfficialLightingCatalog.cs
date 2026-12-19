using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace PulseDrive.Core.Devices.Aula
{
    public sealed class F87ProOfficialLightingOption
    {
        internal F87ProOfficialLightingOption(
            int index,
            string name,
            int hardwareId,
            int effectId,
            int speed,
            int light,
            int direct,
            int random,
            int color)
        {
            Index = index;
            Name = name;
            HardwareId = hardwareId;
            EffectId = effectId;
            Speed = speed;
            Light = light;
            Direct = direct;
            Random = random;
            Color = color;
        }

        public int Index { get; private set; }
        public string Name { get; private set; }
        public int HardwareId { get; private set; }
        public int EffectId { get; private set; }
        public int Speed { get; private set; }
        public int Light { get; private set; }
        public int Direct { get; private set; }
        public int Random { get; private set; }
        public int Color { get; private set; }

        public bool IsCustom
        {
            get { return Index == 19; }
        }

        public bool IsDisabled
        {
            get { return Index == 20; }
        }
    }

    public static class F87ProOfficialLightingCatalog
    {
        private static readonly IList<F87ProOfficialLightingOption> Options =
            CreateOptions();

        public static IList<F87ProOfficialLightingOption> All
        {
            get { return Options; }
        }

        /// <summary>
        /// Finds official LedOpt rows whose static <c>effect</c> column has
        /// the requested value. This is only a static-resource lookup; it
        /// does not assert that the value is the wireless frame field.
        /// </summary>
        public static IList<F87ProOfficialLightingOption> FindByEffectId(
            int effectId)
        {
            List<F87ProOfficialLightingOption> matches =
                new List<F87ProOfficialLightingOption>();
            for (int index = 0; index < Options.Count; index++)
            {
                if (Options[index].EffectId == effectId)
                {
                    matches.Add(Options[index]);
                }
            }
            return matches.AsReadOnly();
        }

        private static IList<F87ProOfficialLightingOption> CreateOptions()
        {
            F87ProOfficialLightingOption[] options =
            {
                Option(1, "常亮模式", 1, 1, 0, 1, 0, 1, 1),
                Option(2, "呼吸模式", 2, 3, 1, 1, 0, 1, 1),
                Option(3, "梦幻彩虹", 3, 2, 1, 1, 0, 0, 0),
                Option(4, "一触即发", 4, 19, 1, 1, 0, 1, 1),
                Option(5, "雨中漫步", 5, 15, 1, 1, 0, 1, 1),
                Option(6, "彩虹轮盘", 6, 13, 1, 1, 0, 1, 1),
                Option(7, "涟漪扩散", 7, 20, 1, 1, 0, 1, 1),
                Option(8, "繁星点点", 8, 16, 1, 1, 0, 1, 1),
                Option(9, "踏雪无痕", 9, 18, 1, 1, 0, 1, 1),
                Option(10, "川流不息", 10, 5, 1, 1, 0, 1, 1),
                Option(11, "随波逐流", 11, 7, 1, 1, 0, 1, 1),
                Option(12, "如影随形", 12, 17, 1, 1, 0, 1, 1),
                Option(13, "正弦光波", 13, 12, 1, 1, 0, 1, 1),
                Option(14, "左右扫描", 14, 8, 1, 1, 0, 1, 1),
                Option(15, "旋转风车", 15, 28, 1, 1, 0, 0, 0),
                Option(16, "七彩瀑布", 16, 30, 1, 1, 0, 0, 0),
                Option(17, "花开富贵", 17, 14, 1, 1, 0, 0, 0),
                Option(18, "旋转风暴", 18, 29, 1, 1, 0, 1, 1),
                Option(19, "自定义模式", 21, 0, 0, 0, 0, 0, 0),
                Option(20, "关闭", 0, 0, 0, 0, 0, 0, 0)
            };

            Validate(options);
            return new ReadOnlyCollection<F87ProOfficialLightingOption>(options);
        }

        private static F87ProOfficialLightingOption Option(
            int index,
            string name,
            int hardwareId,
            int effectId,
            int speed,
            int light,
            int direct,
            int random,
            int color)
        {
            return new F87ProOfficialLightingOption(
                index,
                name,
                hardwareId,
                effectId,
                speed,
                light,
                direct,
                random,
                color);
        }

        private static void Validate(
            IList<F87ProOfficialLightingOption> options)
        {
            if (options == null || options.Count != 20)
            {
                throw new FormatException(
                    "The official F87 lighting catalog must contain 20 entries.");
            }

            for (int index = 0; index < options.Count; index++)
            {
                F87ProOfficialLightingOption option = options[index];
                if (option == null ||
                    option.Index != index + 1 ||
                    String.IsNullOrWhiteSpace(option.Name))
                {
                    throw new FormatException(
                        "The official F87 lighting catalog has an invalid entry.");
                }
            }
        }
    }
}
