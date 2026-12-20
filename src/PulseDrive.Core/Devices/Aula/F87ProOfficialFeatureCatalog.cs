using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace PulseDrive.Core.Devices.Aula
{
    public enum F87ProVerificationState
    {
        Unverified,
        Partial,
        Confirmed,
        NotApplicable
    }

    public sealed class F87ProOfficialFeature
    {
        internal F87ProOfficialFeature(
            int index,
            string group,
            string name,
            string connection,
            string status,
            string evidence,
            F87ProVerificationState encoding,
            F87ProVerificationState officialProtocol,
            F87ProVerificationState deviceReadback,
            F87ProVerificationState actualEffect)
        {
            Index = index;
            Group = group;
            Name = name;
            Connection = connection;
            Status = status;
            Evidence = evidence;
            Encoding = encoding;
            OfficialProtocol = officialProtocol;
            DeviceReadback = deviceReadback;
            ActualEffect = actualEffect;
        }

        public int Index { get; private set; }
        public string Group { get; private set; }
        public string Name { get; private set; }
        public string Connection { get; private set; }
        public string Status { get; private set; }
        public string Evidence { get; private set; }
        public F87ProVerificationState Encoding { get; private set; }
        public F87ProVerificationState OfficialProtocol { get; private set; }
        public F87ProVerificationState DeviceReadback { get; private set; }
        public F87ProVerificationState ActualEffect { get; private set; }
        public bool HasVerifiedDevicePath
        {
            get
            {
                return OfficialProtocol == F87ProVerificationState.Confirmed &&
                    DeviceReadback == F87ProVerificationState.Confirmed;
            }
        }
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
            const F87ProVerificationState yes = F87ProVerificationState.Confirmed;
            const F87ProVerificationState some = F87ProVerificationState.Partial;
            const F87ProVerificationState unknown = F87ProVerificationState.Unverified;
            const F87ProVerificationState na = F87ProVerificationState.NotApplicable;
            F87ProOfficialFeature[] features =
            {
                Feature(1, "键位层", "KEY / FN1 布局、草稿和当前矩阵",
                    "离线 / USB", "离线实现，KEY 部分验收",
                    "03/83层0/1、普通键、组合键、鼠标、媒体和宏绑定；KEY普通键及左右Shift/Ctrl组合已有事件与恢复证据，FN1效果待真机",
                    yes, yes, some, some),
                Feature(2, "键位层", "FN2 / Tap 入口证据页",
                    "本机离线", "只读证据已实现",
                    "通用UI有入口；本型号未证实，不能由四层循环推断支持", na, unknown, unknown, unknown),
                Feature(3, "灯效", "20 条官方 LedOpt 目录",
                    "本机离线", "主机只读已实现",
                    "当前KB.ini已校正LedOpt15/16的随机色与单色能力", yes, na, na, na),
                Feature(4, "灯效", "预设灯效、亮度、速度、频谱/单色",
                    "USB / 2.4G", "离线实现，待真机",
                    "USB20灯效、亮度/速度/颜色、91调色槽已接完整事务；2.4G使用独立身份与回读路径",
                    yes, yes, unknown, unknown),
                Feature(5, "灯效", "逐键 RGB 与 126 LED 索引",
                    "USB", "离线实现，待真机",
                    "USB06/86、384字节、126通道索引；编辑、上传及完整备份恢复已接通；无线不可回读颜色不写入",
                    yes, yes, unknown, unknown),
                Feature(6, "灯效", "音频响应灯效",
                    "USB", "离线实现，待真机",
                    "WASAPI loopback 23 频段 FFT、对数缩放/环形缓冲平滑、4 份官方区域映射与 11 种官方动画及命令 08 已实现；实际灯效待真机",
                    yes, yes, unknown, unknown),
                Feature(7, "宏", "本机宏库、时间轴、预览与录制",
                    "本机离线", "主机功能已实现",
                    "PulseDrive私有.pdm；与官方设备宏格式独立", yes, na, na, na),
                Feature(8, "宏", "设备宏格式、目录与键位引用",
                    "USB", "离线实现，待真机",
                    "4096字节目录、键盘/五鼠标键/位移/滚轮事件、延迟及循环；KEY/FN1绑定、独占槽替换、共享槽保留与完整恢复已测试",
                    yes, yes, unknown, unknown),
                Feature(9, "配置", "本机配置档导入、导出、复制、改名、删除",
                    "本机离线", "主机功能已实现",
                    "完整板载配置档支持保存/导入/导出/复制/重命名/删除/切换；保留旧灯效配置格式与官方.dct审计",
                    yes, na, na, na),
                Feature(10, "配置", "配置档应用、休眠与按键去抖",
                    "USB / 2.4G", "离线实现，待真机",
                    "USB完整配置档及+03防抖/+18休眠；2.4G独立身份事务、持久备份及外部变更保护",
                    yes, yes, unknown, unknown),
                Feature(11, "系统", "系统键锁",
                    "USB / 2.4G", "Win锁映射可用，+16/+17 只读保护",
                    "LockWin沿用官方FN1动作；+17 为 ShowAutoDetect（F87PRO KB.ini 未启用），+16 为独立设置项 ID 7，均保持只读不盲写",
                    yes, some, unknown, unknown),
                Feature(12, "系统", "恢复默认 / 出厂",
                    "USB / 2.4G", "硬件重置不纳入范围",
                    "11是ResetDevice，不是普通保存；仅提供显式选槽恢复出厂映射，不自动硬件重置",
                    some, na, na, na),
                Feature(13, "无线", "配对与连接状态",
                    "2.4G", "状态回包，身份超时",
                    "ReportID13能力已枚举；13/07返回00，仅为原始状态；13/05身份查询超时；配对未执行",
                    yes, some, some, unknown),
                Feature(14, "固件", "固件信息与升级",
                    "USB / Boot", "升级不纳入范围",
                    "用户明确排除固件升级；Fw=24为协议族，不是设备固件版本", na, na, na, na),
                Feature(15, "连接", "蓝牙模式驱动能力",
                    "蓝牙", "待核对",
                    "没有本型号配置通道证据，不套用USB或接收器协议", unknown, unknown, unknown, unknown),
                Feature(16, "键位指派", "官方指派类别与素材目录",
                    "本机离线", "只读证据已实现",
                    "普通键、组合键、媒体、五鼠标键、双击与显式Disable转换已核对；未指派草稿仍保留原义",
                    yes, na, na, na),
                Feature(17, "有线读取", "指纹与 KEY/FN1 独立读取",
                    "USB 258A:010C", "目标读取已验收",
                    "82/83经SetFeatureReport请求后GetFeature；2026-12-19目标身份、KEY/FN1与LED读取及恢复比较已有有效记录",
                    yes, yes, yes, na),
                Feature(18, "无线候选读取", "电量与充电状态",
                    "2.4G 3554:FA09", "候选读取待真机",
                    "电量字段仍含社区逆向候选；没有目标设备有效电量回包；不循环唤醒",
                    yes, some, unknown, unknown),
                Feature(19, "无线候选读取", "配置快照与已知参数展示",
                    "2.4G 3554:FA09", "候选读取待真机",
                    "10帧快照含社区假设；当前13/44超时，未宣称配置读取成功",
                    yes, some, unknown, unknown)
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
            string evidence,
            F87ProVerificationState encoding,
            F87ProVerificationState protocol,
            F87ProVerificationState readback,
            F87ProVerificationState actualEffect)
        {
            return new F87ProOfficialFeature(
                index,
                group,
                name,
                connection,
                status,
                evidence, encoding, protocol, readback, actualEffect);
        }

        public static string FormatState(F87ProVerificationState state)
        {
            switch (state)
            {
                case F87ProVerificationState.Confirmed: return "已确认";
                case F87ProVerificationState.Partial: return "部分";
                case F87ProVerificationState.NotApplicable: return "不适用";
                default: return "未验证";
            }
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
