using System;
using System.Collections.Generic;
using PulseDrive.Core.Devices.Aula;

namespace PulseDrive.Core.Tests
{
    internal static class F87ProOfficialLightingCatalogTests
    {
        public static void Run(Action<bool, string> assert)
        {
            IList<F87ProOfficialLightingOption> options =
                F87ProOfficialLightingCatalog.All;
            assert(options.Count == 20,
                "F87 official lighting catalog contains all 20 entries.");

            string[] names =
            {
                "常亮模式", "呼吸模式", "梦幻彩虹", "一触即发",
                "雨中漫步", "彩虹轮盘", "涟漪扩散", "繁星点点",
                "踏雪无痕", "川流不息", "随波逐流", "如影随形",
                "正弦光波", "左右扫描", "旋转风车", "七彩瀑布",
                "花开富贵", "旋转风暴", "自定义模式", "关闭"
            };
            for (int index = 0; index < options.Count; index++)
            {
                assert(options[index].Index == index + 1,
                    "F87 lighting catalog preserves official row order.");
                assert(options[index].Name == names[index],
                    "F87 lighting catalog preserves the official Chinese name.");
            }

            F87ProOfficialLightingOption breathing = options[1];
            assert(options[14].Random == 0 && options[14].Color == 0 &&
                options[15].Random == 0 && options[15].Color == 0,
                "current F87PRO KB.ini LedOpt15/16 do not expose color/random controls.");
            assert(breathing.HardwareId == 2 &&
                breathing.EffectId == 3 &&
                breathing.Speed == 1 &&
                breathing.Light == 1 &&
                breathing.Direct == 0 &&
                breathing.Random == 1 &&
                breathing.Color == 1,
                "F87 lighting catalog preserves LedOpt2 capability columns.");

            IList<F87ProOfficialLightingOption> breathingMatches =
                F87ProOfficialLightingCatalog.FindByEffectId(3);
            assert(breathingMatches.Count == 1 &&
                breathingMatches[0].Name == "呼吸模式",
                "F87 lighting lookup can find a static effect-column match.");

            IList<F87ProOfficialLightingOption> zeroMatches =
                F87ProOfficialLightingCatalog.FindByEffectId(0);
            assert(zeroMatches.Count == 2 &&
                zeroMatches[0].IsCustom &&
                zeroMatches[1].IsDisabled,
                "F87 lighting lookup preserves the ambiguous effect-zero rows.");

            F87ProOfficialLightingOption custom = options[18];
            assert(custom.IsCustom &&
                !custom.IsDisabled &&
                custom.HardwareId == 21 &&
                custom.EffectId == 0,
                "F87 custom lighting row is marked without claiming wire semantics.");

            F87ProOfficialLightingOption disabled = options[19];
            assert(!disabled.IsCustom &&
                disabled.IsDisabled &&
                disabled.HardwareId == 0 &&
                disabled.EffectId == 0,
                "F87 disabled lighting row is preserved as a read-only catalog entry.");

            bool immutable = false;
            try
            {
                options[0] = options[1];
            }
            catch (NotSupportedException)
            {
                immutable = true;
            }
            assert(immutable,
                "F87 official lighting catalog cannot be mutated by callers.");
        }
    }
}
