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
            assert(features.Count == 16,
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
