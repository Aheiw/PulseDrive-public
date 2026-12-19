using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace PulseDrive.Core.Devices.Atk
{
    public sealed class DragonflyR1SeOfficialFeature
    {
        internal DragonflyR1SeOfficialFeature(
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

    /// <summary>
    /// Read-only inventory of capabilities observed in the official ATK HUB
    /// resources and the evidence currently available to PulseDrive.
    /// </summary>
    public static class DragonflyR1SeOfficialFeatureCatalog
    {
        private static readonly IList<DragonflyR1SeOfficialFeature> Features =
            CreateFeatures();

        public static IList<DragonflyR1SeOfficialFeature> All
        {
            get { return Features; }
        }

        private static IList<DragonflyR1SeOfficialFeature> CreateFeatures()
        {
            DragonflyR1SeOfficialFeature[] features =
            {
                Feature(1, "识别", "CID / MID / 型号识别",
                    "USB / 2.4G", "候选读取待真机",
                    "官方型号表确认 R1 SE 的 CID/MID 候选；当前 FF02 映射与目标回包尚未在本机验证"),
                Feature(2, "状态", "电量与充电状态",
                    "USB / 2.4G", "候选读取待真机",
                    "官方 Compx 命令和 17 字节候选编解码已实现；历史查询超时，未收到目标设备有效回包"),
                Feature(3, "版本", "固件版本读取",
                    "USB / 2.4G", "只读候选已实现",
                    "官方命令 0x12 已静态确认；读取器验证长度、命令回显和 0x55 校验，尚待真机"),
                Feature(4, "配置", "当前配置档索引读取",
                    "USB / 2.4G", "只读候选已实现",
                    "官方命令 0x0E 已静态确认；原始索引按字节展示，不猜测编号范围"),
                Feature(5, "性能", "回报率（125/250/500/1000 Hz）",
                    "USB / 2.4G", "候选读取待真机",
                    "官方主块字段已对应；候选事务仅供内部离线测试。目标接口、回读和恢复未确认，公开服务与 UI 均拒绝写入"),
                Feature(6, "性能", "当前 DPI 档位",
                    "USB / 2.4G", "候选读取待真机",
                    "候选主配置块可解码当前档位；公开设备写入已关闭，不能用候选身份代替目标路径验证"),
                Feature(7, "性能", "逐档 DPI 数值",
                    "USB 候选", "候选读取待真机",
                    "桌面官方离散编码与 EEPROM 槽已对应；内部事务保留离线测试，公开写入关闭。F58E 读取在 HID 前拒绝"),
                Feature(8, "性能", "按键防抖（0-30 ms）",
                    "USB / 2.4G", "候选读取待真机",
                    "官方性能块 0xA9 字段已确认；只读观察保留原始响应状态，目标写入路径与恢复仍未确认"),
                Feature(9, "性能", "Motion Sync / 直线修正 / 波纹控制",
                    "USB / 2.4G", "待协议",
                    "通用官方性能块 +2/+6/+8 已对应这三个原始字段；目标型号取值、开关语义与物理效果未确认，保留原值且不写入"),
                Feature(10, "按键", "按键、滚轮、侧键与特殊功能",
                    "USB 候选", "候选读取待真机",
                    "官方 getter 读取 0x60/0x68/0x70 六条四字节记录；只读服务和离线最小合并保留未知记录，物理槽映射与设备写入未开放"),
                Feature(11, "宏", "宏存储与七个可读宏槽",
                    "USB / 2.4G", "只读候选已实现",
                    "官方 getter 使用 GetEEPROM=0x08（0x06 是配对结果查询）；七槽只读候选已修正，仍待目标回包"),
                Feature(12, "绑定", "宏与按键绑定",
                    "USB / 2.4G", "待协议",
                    "官方四字节记录 class=6、value1=macroId、value2=原始重复码已离线对应；目标绑定回读和恢复未确认，不上传"),
                Feature(13, "灯效", "DPI 指示灯、鼠标灯效与亮度",
                    "USB / 2.4G", "待协议",
                    "通用配置类型存在；没有 R1 SE 目标字段或物理效果回读证据"),
                Feature(14, "无线", "休眠、抬起灯、传感器与 RF 参数",
                    "USB / 2.4G", "待协议",
                    "官方界面入口可见，但目标型号字段、连接模式和恢复路径未确认"),
                Feature(15, "无线", "配对、接收器模式与连接状态",
                    "2.4G", "待协议",
                    "通用主进程包含相关入口；没有可复核的目标报文，当前不发送"),
                Feature(16, "配置", "配置档切换与恢复默认",
                    "USB / 2.4G", "高风险待协议",
                    "网页端 0x0F 请求已有离线候选构帧，状态字段保持 0；桌面 2.3.39 显示档位 0..3，但两版 Report ID 不同，新版索引、端点映射、响应状态和恢复语义未确认，界面不开放"),
                Feature(17, "固件", "固件信息与升级",
                    "USB / Boot", "高风险待协议",
                    "官方软件包含 USB 升级入口；升级前置条件、失败恢复和目标固件包协议均未证实"),
                Feature(18, "无线", "2.4G 超远距离模式",
                    "2.4G 接收器", "待型号协议",
                    "官方 firmware.json 的 R1/SE 接收器 V1.10 更新说明出现“增加超远距离模式”；未提供目标鼠标控制字段或可回读状态")
            };

            Validate(features);
            return new ReadOnlyCollection<DragonflyR1SeOfficialFeature>(features);
        }

        private static DragonflyR1SeOfficialFeature Feature(
            int index,
            string group,
            string name,
            string connection,
            string status,
            string evidence)
        {
            return new DragonflyR1SeOfficialFeature(
                index,
                group,
                name,
                connection,
                status,
                evidence);
        }

        private static void Validate(
            IList<DragonflyR1SeOfficialFeature> features)
        {
            if (features == null || features.Count != 18)
            {
                throw new FormatException(
                    "The ATK official feature catalog must contain 18 entries.");
            }

            for (int index = 0; index < features.Count; index++)
            {
                DragonflyR1SeOfficialFeature feature = features[index];
                if (feature == null ||
                    feature.Index != index + 1 ||
                    String.IsNullOrWhiteSpace(feature.Group) ||
                    String.IsNullOrWhiteSpace(feature.Name) ||
                    String.IsNullOrWhiteSpace(feature.Connection) ||
                    String.IsNullOrWhiteSpace(feature.Status) ||
                    String.IsNullOrWhiteSpace(feature.Evidence))
                {
                    throw new FormatException(
                        "The ATK official feature catalog has an invalid entry.");
                }
            }
        }
    }
}
