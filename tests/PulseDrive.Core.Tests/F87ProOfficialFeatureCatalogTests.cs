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
            assert(features[0].Name == "KEY / FN1 布局、草稿和当前矩阵" &&
                features[0].OfficialProtocol == F87ProVerificationState.Confirmed &&
                features[0].DeviceReadback == F87ProVerificationState.Unverified,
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
            assert(features[16].Name == "指纹与 KEY/FN1 独立读取" &&
                features[16].Status == "官方代码确认，待设备" &&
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
                    "10帧快照",
                    StringComparison.Ordinal) >= 0,
                "F87 feature catalog records wireless settings reads as unverified candidates.");
            assert(features[4].Encoding == F87ProVerificationState.Confirmed &&
                features[4].DeviceReadback == F87ProVerificationState.Unverified &&
                !features[4].HasVerifiedDevicePath,
                "Offline RGB encoding cannot authorize a hardware write.");
            assert(features[12].DeviceReadback == F87ProVerificationState.Partial &&
                features[12].ActualEffect == F87ProVerificationState.Unverified,
                "A raw receiver status reply does not verify identity, configuration, or physical effects.");
            foreach (F87ProOfficialFeature feature in features)
                assert(!feature.HasVerifiedDevicePath,
                    "No keyboard capability is marked as accepted without target-device evidence.");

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
