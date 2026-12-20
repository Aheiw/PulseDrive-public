using System;
using System.Collections.Generic;
using PulseDrive.Core.Devices.Atk;
using PulseDrive.Core.Diagnostics;

namespace PulseDrive.Core.Tests
{
    internal static class AtkOfficialFeatureCatalogTests
    {
        public static void Run(Action<bool, string> assert)
        {
            IList<DragonflyR1SeOfficialFeature> features =
                DragonflyR1SeOfficialFeatureCatalog.All;

            assert(features.Count == 18,
                "ATK official feature catalog contains the documented entries.");
            assert(features[0].Name == "CID / MID / 型号识别" &&
                features[0].Status.IndexOf("接收器通过", StringComparison.Ordinal) >= 0,
                "ATK feature catalog preserves the receiver identity evidence.");
            assert(features[10].Name == "宏存储与七个可读宏槽" &&
                features[10].Status == "离线实现，待真机",
                "ATK feature catalog separates offline macro workflow from hardware acceptance.");
            assert(features[6].Name == "逐档 DPI 数值" &&
                features[6].Status == "离线实现，待真机" &&
                features[6].Evidence.IndexOf("完整配置编辑器", StringComparison.Ordinal) >= 0,
                "ATK feature catalog records the full transaction editor.");
            assert(features[8].Name == "Motion Sync / 直线修正 / 波纹控制" &&
                features[8].Status == "离线实现，待真机",
                "ATK performance switches are implemented with target effects pending.");
            assert(features[15].Name == "配置档切换与恢复默认" &&
                features[15].Status == "离线实现，待真机",
                "ATK profile switching still requires hardware acceptance.");
            assert(features[16].Name == "固件信息与升级" &&
                features[16].Status == "升级不纳入范围",
                "ATK feature catalog excludes firmware upgrades.");
            assert(features[17].Name == "2.4G 超远距离模式" &&
                features[17].Status == "离线实现，待真机",
                "ATK feature catalog records receiver long-range mode conservatively.");

            bool immutable = false;
            try
            {
                features[0] = features[1];
            }
            catch (NotSupportedException)
            {
                immutable = true;
            }

            assert(immutable,
                "ATK official feature catalog cannot be mutated by callers.");
        }
    }
}

namespace PulseDrive.Core.Tests
{
    internal static class OfficialCatalogCoverageTests
    {
        internal static void Run(System.Action<bool, string> assert)
        {
            OfficialCatalogCoverage atk = OfficialCatalogCoverageCatalog.Atk;
            OfficialCatalogCoverage f87 = OfficialCatalogCoverageCatalog.F87;

            assert(
                atk.Total == 18 &&
                atk.Implemented == 17 &&
                atk.AwaitingHardware == 17 &&
                atk.AwaitingProtocol == 0 &&
                atk.HighRisk == 0 &&
                atk.AwaitingReview == 0,
                "ATK implementation counts do not remove hardware requirements.");
            assert(
                f87.Total == 19 &&
                f87.Implemented == 10 &&
                f87.AwaitingHardware == 10 &&
                f87.AwaitingProtocol == 6 &&
                f87.HighRisk == 0 &&
                f87.AwaitingReview == 1,
                "F87 coverage keeps conservative status counts.");
            assert(
                atk.ImplementedPercent == 94.4m &&
                f87.ImplementedPercent == 52.6m,
                "coverage percentage is rounded to one decimal place.");
            assert(
                OfficialCatalogCoverageCatalog.All.Count == 2,
                "coverage exposes both official device families.");
        }
    }
}
