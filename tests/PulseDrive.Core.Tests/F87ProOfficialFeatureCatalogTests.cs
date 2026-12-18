using System;
using System.Collections.Generic;
using PulseDrive.Core.Devices.Aula;

namespace PulseDrive.Core.Tests
{
    internal static class F87ProOfficialFeatureCatalogTests
    {
        public static void Run(Action<bool, string> assert)
        {
            IList<F87ProOfficialFeature> features =
                F87ProOfficialFeatureCatalog.All;
            assert(features.Count == 19,
                "F87 official feature catalog contains the documented entries.");
            assert(features[0].Name == "默认层 / FN1 离线布局查看" &&
                features[0].Status == "主机只读已实现",
                "F87 feature catalog records the implemented offline layout viewer.");
            assert(features[1].Name == "FN2 / Tap 入口证据页" &&
                features[1].Status == "只读证据已实现",
                "F87 feature catalog keeps FN2/Tap as evidence-only.");
            assert(features[13].Name == "固件信息与升级" &&
                features[13].Status == "高风险待协议",
                "F87 feature catalog keeps firmware work behind a risk gate.");
            assert(features[15].Name == "官方指派类别与素材目录" &&
                features[15].Status == "只读证据已实现",
                "F87 feature catalog records the read-only assignment catalog.");
            assert(features[16].Name == "指纹、灯效、RGB 与四层键位快照" &&
                features[16].Status == "候选读取待真机" &&
                features[16].Evidence.IndexOf(
                    "SetFeatureReport",
                    StringComparison.Ordinal) >= 0,
                "F87 feature catalog exposes wired candidate reads without claiming device validation.");
            assert(features[17].Name == "电量与充电状态" &&
                features[17].Status == "候选读取待真机" &&
                features[17].Evidence.IndexOf(
                    "社区逆向候选",
                    StringComparison.Ordinal) >= 0,
                "F87 feature catalog records wireless battery reads as unverified candidates.");
            assert(features[18].Name == "配置快照与已知参数展示" &&
                features[18].Status == "候选读取待真机" &&
                features[18].Evidence.IndexOf(
                    "10 帧快照",
                    StringComparison.Ordinal) >= 0,
                "F87 feature catalog records wireless settings reads as unverified candidates.");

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
                "F87 official feature catalog cannot be mutated by callers.");
        }
    }
}
