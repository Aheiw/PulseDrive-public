using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace PulseDrive.Core.Devices.Aula
{
    public sealed class F87ProOfficialFeature
    {
        internal F87ProOfficialFeature(
            int index,
            string group,
            string name,
            string connection,
            string status,
            string evidence)
        {
            Index = index;
            Group = group;
            Name = name;
            Connection = connection;
            Status = status;
            Evidence = evidence;
        }

        public int Index { get; private set; }
        public string Group { get; private set; }
        public string Name { get; private set; }
        public string Connection { get; private set; }
        public string Status { get; private set; }
        public string Evidence { get; private set; }
    }

    public static class F87ProOfficialFeatureCatalog
    {
        private static readonly IList<F87ProOfficialFeature> Features =
            CreateFeatures();

        public static IList<F87ProOfficialFeature> All
        {
            get { return Features; }
        }

        private static IList<F87ProOfficialFeature> CreateFeatures()
        {
            F87ProOfficialFeature[] features =
            {
                Feature(1, "键位层", "默认层 / FN1 离线布局查看",
                    "本机离线", "主机只读已实现",
                    "KB.ini 含 87 条 KEY 与 37 条 FN1；不读取设备当前映射"),
                Feature(2, "键位层", "FN2 / Tap 入口证据页",
                    "本机离线", "只读证据已实现",
                    "官方 UI 有入口，但 F87PRO KB.ini 没有对应映射；不生成、不写入"),
                Feature(3, "灯效", "20 条官方 LedOpt 目录",
                    "本机离线", "主机只读已实现",
                    "来自官方 text.xml 与 KB.ini；目录列不等于已验证无线字段"),
                Feature(4, "灯效", "预设灯效、亮度、速度、频谱/单色",
                    "2.4G 候选", "候选写入待真机",
                    "社区逆向候选已实现基线、备份、回读与回滚；目标键盘未验证"),
                Feature(5, "灯效", "逐键 RGB 与 126 LED 索引",
                    "2.4G 候选", "候选写入待真机",
                    "主机编辑器已实现；颜色不可读回，物理映射与报文未验证"),
                Feature(6, "灯效", "音频响应灯效",
                    "有线 / 2.4G", "待协议",
                    "官方 UI 有入口，但没有目标设备报文或恢复路径"),
                Feature(7, "宏", "本机宏库、时间轴、预览与录制",
                    "本机离线", "主机功能已实现",
                    "PulseDrive 私有 .pdm；不执行、不上传、不写键盘"),
                Feature(8, "宏", "宏移动/等待语义与设备绑定",
                    "有线 / 2.4G", "待协议",
                    "官方 UI 有标签，但单位、编码、绑定命令均未证实"),
                Feature(9, "配置", "本机配置档导入、导出、复制、改名、删除",
                    "本机离线", "主机功能已实现",
                    "PulseDrive 私有 .pdprofile，不声称兼容官方档案"),
                Feature(10, "配置", "配置档应用、休眠与按键去抖",
                    "2.4G 候选", "候选写入待真机",
                    "写前基线、备份、写后读取和失败回滚已实现"),
                Feature(11, "系统", "系统键锁",
                    "有线 / 2.4G", "待协议",
                    "官方 INI/UI 有入口，没有目标设备命令证据"),
                Feature(12, "系统", "恢复默认 / 出厂",
                    "有线 / 2.4G", "高风险待协议",
                    "影响范围和恢复路径未知，不开放按钮"),
                Feature(13, "无线", "配对与连接状态",
                    "2.4G", "待协议",
                    "官方包有提示，但没有可复核的目标报文"),
                Feature(14, "固件", "固件信息与升级",
                    "USB / Boot", "高风险待协议",
                    "官方 UI 要求 USB 重插；升级前置条件和回滚尚未证实"),
                Feature(15, "连接", "蓝牙模式驱动能力",
                    "蓝牙", "待核对",
                    "当前官方资料没有证明目标型号的驱动行为"),
                Feature(16, "键位指派", "官方指派类别与素材目录",
                    "本机离线", "只读证据已实现",
                    "Text.xml 确认指派类别，skins 清单保留原始素材名；不执行映射"),
                Feature(17, "有线候选读取", "指纹、灯效、RGB 与四层键位快照",
                    "USB 有线 258A:010C", "候选读取待真机",
                    "社区逆向候选；通过 SetFeatureReport 发送 Get 请求，回包与目标设备尚未验证；配置/固件写入未开放"),
                Feature(18, "无线候选读取", "电量与充电状态",
                    "2.4G 3554:FA09", "候选读取待真机",
                    "官方 UI 有电量入口；读取字段和 20 字节报文来自社区逆向候选，本机目标设备尚无有效回包；不自动重试"),
                Feature(19, "无线候选读取", "配置快照与已知参数展示",
                    "2.4G 3554:FA09", "候选读取待真机",
                    "官方 UI 有配置入口；10 帧快照和字段解码来自社区逆向候选，本机目标设备尚无有效回包；相关候选写入见第 10 项")
            };

            Validate(features);
            return new ReadOnlyCollection<F87ProOfficialFeature>(features);
        }

        private static F87ProOfficialFeature Feature(
            int index,
            string group,
            string name,
            string connection,
            string status,
            string evidence)
        {
            return new F87ProOfficialFeature(
                index,
                group,
                name,
                connection,
                status,
                evidence);
        }

        private static void Validate(
            IList<F87ProOfficialFeature> features)
        {
            if (features == null || features.Count != 19)
            {
                throw new FormatException(
                    "The F87 official feature catalog must contain 19 entries.");
            }

            for (int index = 0; index < features.Count; index++)
            {
                F87ProOfficialFeature feature = features[index];
                if (feature == null ||
                    feature.Index != index + 1 ||
                    String.IsNullOrWhiteSpace(feature.Group) ||
                    String.IsNullOrWhiteSpace(feature.Name) ||
                    String.IsNullOrWhiteSpace(feature.Connection) ||
                    String.IsNullOrWhiteSpace(feature.Status) ||
                    String.IsNullOrWhiteSpace(feature.Evidence))
                {
                    throw new FormatException(
                        "The F87 official feature catalog has an invalid entry.");
                }
            }
        }
    }
}
