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
                features[0].Status == "候选读取待真机",
                "ATK feature catalog records identity as a candidate read.");
            assert(features[10].Name == "宏存储与七个可读宏槽" &&
                features[10].Status == "只读候选已实现",
                "ATK feature catalog records the seven-slot read-only macro path.");
            assert(features[6].Name == "逐档 DPI 数值" &&
                features[6].Status == "候选读取待真机" &&
                features[6].Evidence.IndexOf("写入关闭", StringComparison.Ordinal) >= 0,
                "ATK feature catalog records DPI reads and the closed public write path.");
            assert(features[8].Name == "Motion Sync / 直线修正 / 波纹控制" &&
                features[8].Status == "待协议",
                "ATK feature catalog keeps unmapped performance switches behind a protocol gate.");
            assert(features[15].Name == "配置档切换与恢复默认" &&
                features[15].Status == "高风险待协议",
                "ATK feature catalog keeps profile switching behind a protocol gate.");
            assert(features[16].Name == "固件信息与升级" &&
                features[16].Status == "高风险待协议",
                "ATK feature catalog keeps firmware work behind a risk gate.");
            assert(features[17].Name == "2.4G 超远距离模式" &&
                features[17].Status == "待型号协议",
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
                atk.Implemented == 3 &&
                atk.AwaitingHardware == 7 &&
                atk.AwaitingProtocol == 8 &&
                atk.HighRisk == 2 &&
                atk.AwaitingReview == 0,
                "ATK coverage keeps conservative status counts.");
            assert(
                f87.Total == 19 &&
                f87.Implemented == 3 &&
                f87.AwaitingHardware == 12 &&
                f87.AwaitingProtocol == 14 &&
                f87.HighRisk == 2 &&
                f87.AwaitingReview == 1,
                "F87 coverage keeps conservative status counts.");
            assert(
                atk.ImplementedPercent == 16.7m &&
                f87.ImplementedPercent == 15.8m,
                "coverage percentage is rounded to one decimal place.");
            assert(
                OfficialCatalogCoverageCatalog.All.Count == 2,
                "coverage exposes both official device families.");
        }
    }
}
