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
                    "USB / 2.4G", "离线实现，接收器通过，有线待真机",
                    "F58E已返回CID02/MID1F，确认R1 SE+长续航版；F58F有线接口仍需实测"),
                Feature(2, "状态", "电量与充电状态",
                    "USB / 2.4G", "离线实现，待真机",
                    "电量/充电状态读取及托盘自动刷新已接入；既有15%读取只作为单次观测，充电效果待验收"),
                Feature(3, "版本", "固件版本读取",
                    "USB / 2.4G", "离线实现，待真机",
                    "官方命令 0x12 已静态确认；读取器验证长度、命令回显和 0x55 校验，尚待真机"),
                Feature(4, "配置", "当前配置档索引读取",
                    "USB / 2.4G", "离线实现，待真机",
                    "命令0E已接读取及完整事务；当前官方Compx默认三板载档及自定义索引3已对应"),
                Feature(5, "性能", "回报率（125/250/500/1000 Hz）",
                    "USB", "离线实现，待真机",
                    "主块字段及完整配置编辑器已接通；所有修改要求完整备份、基线、ACK和回读恢复"),
                Feature(6, "性能", "当前 DPI 档位",
                    "USB", "离线实现，待真机",
                    "启用1..8档、当前档切换和超界收缩已接完整事务"),
                Feature(7, "性能", "逐档 DPI 数值",
                    "USB", "离线实现，待真机",
                    "200..18000 DPI内277个离散值、独立X/Y及0x22扩展码；旧DPI按钮已统一到完整配置编辑器"),
                Feature(8, "性能", "按键防抖（0/1/2/4/8/15/20 ms）",
                    "USB", "离线实现，待真机",
                    "0xA9防抖字段及七个官方可选值已接界面和完整事务，未知码保留"),
                Feature(9, "性能", "Motion Sync / 直线修正 / 波纹控制",
                    "USB", "离线实现，待真机",
                    "A9+2/+6/+8三个0/1开关已接完整配置界面和事务，B3未知型号字段不写入"),
                Feature(10, "按键", "按键、滚轮、侧键与特殊功能",
                    "USB", "离线实现，待真机",
                    "六槽映射、上下/横向滚动、DPI、回报率、连发、组合键及媒体动作；切档键受0211版本门控，始终保留左键"),
                Feature(11, "宏", "宏存储与七个可读宏槽",
                    "USB", "离线实现，待真机",
                    "七个384字节完整宏槽、窗口内键盘录制、编辑/上传及备份恢复；安全编辑上限69动作，不跨槽写入"),
                Feature(12, "绑定", "宏与按键绑定",
                    "USB", "离线实现，待真机",
                    "先上传宏/快捷键再绑定class6/5；固定循环及FE/FD/FF循环方式已接入和离线验证"),
                Feature(13, "灯效", "DPI 指示灯、鼠标灯效与亮度",
                    "USB", "离线实现，待真机",
                    "八档RGB、指示灯开关/常亮/呼吸、亮度16/128/255及速度1/3/5；不泛化其他型号机身灯"),
                Feature(14, "无线", "休眠与抬起高度（1/2 mm）",
                    "USB", "离线实现，待真机",
                    "七个官方休眠时间与1/2毫米LOD已接入；B3其他传感器/RF字段保留原始值"),
                Feature(15, "无线", "配对、接收器模式与连接状态",
                    "2.4G", "上线读取已实现，待真机",
                    "完整读取先查询03确认上线；配对与接收器重置按用户要求排除"),
                Feature(16, "配置", "配置档切换与恢复默认",
                    "USB", "离线实现，待真机",
                    "当前Compx三板载档和自定义档0..3；0F切换、0E回读及失败恢复已接入。恢复出厂排除"),
                Feature(17, "固件", "固件信息与升级",
                    "USB / Boot", "升级不纳入范围",
                    "用户明确排除固件升级；保留版本读取"),
                Feature(18, "无线", "2.4G 超远距离模式",
                    "USB配置/2.4G效果", "离线实现，待真机",
                    "当前官方Compx16/17读写及10字节参数已对应；完整事务保留未知字节，实际范围效果待验收")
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
