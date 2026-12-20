using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using PulseDrive.Core.Devices.Atk;
using PulseDrive.Core.Devices.Aula;

namespace PulseDrive.Core.Devices.Atk
{
    public sealed class DragonflyR1SeCommandEvidence
    {
        internal DragonflyR1SeCommandEvidence(
            int command,
            string name,
            string source,
            string direction,
            string frame,
            string status,
            string evidence)
        {
            Command = command;
            Name = name;
            Source = source;
            Direction = direction;
            Frame = frame;
            Status = status;
            Evidence = evidence;
        }

        public int Command { get; private set; }
        public string Name { get; private set; }
        public string Source { get; private set; }
        public string Direction { get; private set; }
        public string Frame { get; private set; }
        public string Status { get; private set; }
        public string Evidence { get; private set; }
    }

    /// <summary>
    /// Read-only command evidence from official ATK resources and the
    /// separately recorded legacy/community candidates. Listing a command
    /// never authorizes sending it to a device.
    /// </summary>
    public static class DragonflyR1SeCommandEvidenceCatalog
    {
        private static readonly IList<DragonflyR1SeCommandEvidence> Commands =
            CreateCommands();

        public static IList<DragonflyR1SeCommandEvidence> All
        {
            get { return Commands; }
        }

        private static IList<DragonflyR1SeCommandEvidence> CreateCommands()
        {
            DragonflyR1SeCommandEvidence[] commands =
            {
                Command(
                    0x04,
                    "电量与充电状态查询",
                    "旧版 Compx / 候选实现",
                    "读取",
                    "17 字节 FF02 输入/输出，Report ID 0x08",
                    "候选读取待真机",
                    "旧版查询和现有编解码器确认命令与字段边界；历史目标设备查询超时，状态映射仍待真机"),
                Command(
                    0x06,
                    "接收器配对结果查询",
                    "ATK HUB 官方静态代码",
                    "读取",
                    "17 字节 FF02 输入/输出，Report ID 0x08",
                    "待型号协议",
                    "官方 GetWirelessDonglePairResult=0x06；不是 EEPROM getter，当前不发送"),
                Command(
                    0x07,
                    "EEPROM 写入（宏 setter / 设置块候选）",
                    "ATK HUB 官方静态代码",
                    "写入",
                    "17 字节 FF02 输入/输出，Report ID 0x08",
                    "高风险待协议",
                    "官方存在 setter 路径；宏格式与绑定仍待协议。设置块和逐档 DPI 有独立候选编辑器，需目标设备验证"),
                Command(
                    0x08,
                    "EEPROM 读取（配置、DPI、按键与七个宏槽）",
                    "ATK 官方 UX/TX 静态字段 + 旧版设置报文候选",
                    "读取",
                    "17 字节 FF02 输入/输出，Report ID 0x08",
                    "候选读取待真机",
                    "官方 GetEEPROM=0x08；主块、性能块、按键及七个宏 getter 均使用此命令，FF02 映射和目标回包仍待真机"),
                Command(
                    0x0E,
                    "当前配置档索引读取",
                    "ATK HUB 官方静态代码",
                    "读取",
                    "17 字节 FF02 输入/输出，Report ID 0x08",
                    "只读候选已实现",
                    "官方命令已静态确认；PulseDrive 保留原始索引和 commandStatus，不推测档位范围"),
                Command(
                    0x0F,
                    "当前配置档切换",
                    "ATK HUB 官方静态代码",
                    "写入",
                    "网页脚本候选 Report ID 0x08；旧桌面 2.3.39 使用 Report ID 0x0B",
                    "高风险待协议",
                    "网页静态构造器的请求 commandStatus 为零初始化的 0，dataValidLen=1 并携带索引字段，且有离线候选帧测试；旧桌面 UI 显示板载索引 0..2、自定义索引 3，但 Report ID 不同。新版合法索引、FF02 映射、响应状态语义和恢复路径未确认，当前不发送"),
                Command(
                    0x12,
                    "固件版本读取",
                    "ATK HUB 官方静态代码",
                    "读取",
                    "17 字节 FF02 输入/输出，Report ID 0x08",
                    "只读候选已实现",
                    "官方命令已静态确认；PulseDrive 保留两个原始版本字节和 commandStatus，尚待目标真机"),
                Command(
                    0x14,
                    "4K RGB 模式设置",
                    "ATK HUB 官方命令枚举静态证据",
                    "写入",
                    "报文族和目标端点未确认",
                    "待型号协议",
                    "官方脚本命令枚举出现 Set4KRGBMode；没有 R1 SE 长续航版字段、回读或恢复路径证据，当前不发送"),
                Command(
                    0x15,
                    "4K RGB 模式读取",
                    "ATK HUB 官方命令枚举静态证据",
                    "读取",
                    "报文族和目标端点未确认",
                    "待型号协议",
                    "官方脚本命令枚举出现 Get4KRGBMode；没有 R1 SE 长续航版响应格式或连接映射证据，当前不发送"),
                Command(
                    0x16,
                    "4K / 超远距离模式设置",
                    "ATK HUB 官方命令枚举静态证据",
                    "写入",
                    "报文族和目标端点未确认",
                    "待型号协议",
                    "官方脚本命令枚举出现 SetFarDistanceMode；固件说明中的名称不等于目标设备可写字段，当前不发送"),
                Command(
                    0x17,
                    "4K / 超远距离模式读取",
                    "ATK HUB 官方命令枚举静态证据",
                    "读取",
                    "报文族和目标端点未确认",
                    "待型号协议",
                    "官方脚本命令枚举出现 GetFarDistanceMode；没有 R1 SE 长续航版响应格式或连接映射证据，当前不发送"),
                Command(
                    0x18,
                    "接收器灯效模式设置",
                    "ATK HUB 官方命令枚举静态证据",
                    "写入",
                    "报文族和目标端点未确认",
                    "待型号协议",
                    "官方脚本命令枚举出现 SetDongleLightMode；目标接收器型号、字段和恢复流程未确认，当前不发送"),
                Command(
                    0x19,
                    "接收器灯效模式读取",
                    "ATK HUB 官方命令枚举静态证据",
                    "读取",
                    "报文族和目标端点未确认",
                    "待型号协议",
                    "官方脚本命令枚举出现 GetDongleLightMode；目标接收器型号、响应和字段语义未确认，当前不发送"),
                Command(
                    0xA6,
                    "逐档 DPI 数值读取",
                    "ATK HUB 另一套 Holtek 命令族",
                    "读取",
                    "64 字节 Holtek 报文",
                    "不适用于目标候选",
                    "官方脚本中的 GetDpiValue 属于独立 64 字节协议族，没有证据证明 R1 SE 使用它，当前不发送")
            };

            Validate(commands);
            return new ReadOnlyCollection<DragonflyR1SeCommandEvidence>(commands);
        }

        private static DragonflyR1SeCommandEvidence Command(
            int command,
            string name,
            string source,
            string direction,
            string frame,
            string status,
            string evidence)
        {
            return new DragonflyR1SeCommandEvidence(
                command,
                name,
                source,
                direction,
                frame,
                status,
                evidence);
        }

        private static void Validate(
            IList<DragonflyR1SeCommandEvidence> commands)
        {
            if (commands == null || commands.Count != 14)
            {
                throw new FormatException(
                    "The ATK command evidence catalog must contain fourteen entries.");
            }

            for (int index = 0; index < commands.Count; index++)
            {
                DragonflyR1SeCommandEvidence command = commands[index];
                if (command == null ||
                    command.Command < 0 ||
                    command.Command > 0xFF ||
                    String.IsNullOrWhiteSpace(command.Name) ||
                    String.IsNullOrWhiteSpace(command.Source) ||
                    String.IsNullOrWhiteSpace(command.Direction) ||
                    String.IsNullOrWhiteSpace(command.Frame) ||
                    String.IsNullOrWhiteSpace(command.Status) ||
                    String.IsNullOrWhiteSpace(command.Evidence))
                {
                    throw new FormatException(
                        "The ATK command evidence catalog has an invalid entry.");
                }

                for (int previous = 0; previous < index; previous++)
                {
                    if (commands[previous].Command == command.Command)
                    {
                        throw new FormatException(
                            "The ATK command evidence catalog contains a duplicate command.");
                    }
                }
            }
        }
    }
}

namespace PulseDrive.Core.Diagnostics
{
    /// <summary>
    /// A conservative summary of the official capability catalogs. It measures
    /// implementation evidence, not device compatibility.
    /// </summary>
    public sealed class OfficialCatalogCoverage
    {
        internal OfficialCatalogCoverage(
            string family,
            int total,
            int implemented,
            int awaitingHardware,
            int awaitingProtocol,
            int highRisk,
            int awaitingReview)
        {
            Family = family;
            Total = total;
            Implemented = implemented;
            AwaitingHardware = awaitingHardware;
            AwaitingProtocol = awaitingProtocol;
            HighRisk = highRisk;
            AwaitingReview = awaitingReview;
        }

        public string Family { get; private set; }
        public int Total { get; private set; }
        public int Implemented { get; private set; }
        public int AwaitingHardware { get; private set; }
        public int AwaitingProtocol { get; private set; }
        public int HighRisk { get; private set; }
        public int AwaitingReview { get; private set; }

        public decimal ImplementedPercent
        {
            get
            {
                return Total == 0
                    ? 0m
                    : Decimal.Round(
                        (Decimal)Implemented * 100m / Total,
                        1,
                        MidpointRounding.AwayFromZero);
            }
        }
    }

    public static class OfficialCatalogCoverageCatalog
    {
        private static readonly IList<OfficialCatalogCoverage> AllCoverage =
            CreateCoverage();

        public static IList<OfficialCatalogCoverage> All
        {
            get { return AllCoverage; }
        }

        public static OfficialCatalogCoverage Atk
        {
            get { return AllCoverage[0]; }
        }

        public static OfficialCatalogCoverage F87
        {
            get { return AllCoverage[1]; }
        }

        private static IList<OfficialCatalogCoverage> CreateCoverage()
        {
            List<OfficialCatalogCoverage> coverage =
                new List<OfficialCatalogCoverage>
                {
                    Summarize(
                        "ATK R1 SE",
                        DragonflyR1SeOfficialFeatureCatalog.All),
                    Summarize(
                        "AULA F87 Pro",
                        F87ProOfficialFeatureCatalog.All)
                };
            return new ReadOnlyCollection<OfficialCatalogCoverage>(coverage);
        }

        private static OfficialCatalogCoverage Summarize(
            string family,
            IList<DragonflyR1SeOfficialFeature> features)
        {
            return SummarizeStatuses(family, features.Count, GetStatuses(features));
        }

        private static OfficialCatalogCoverage Summarize(
            string family,
            IList<F87ProOfficialFeature> features)
        {
            int implemented = 0, hardware = 0, protocol = 0, highRisk = 0, review = 0;
            foreach (F87ProOfficialFeature feature in features)
            {
                if (feature.Status.IndexOf("离线实现", StringComparison.Ordinal) >= 0 ||
                    feature.Encoding == F87ProVerificationState.Confirmed &&
                    feature.OfficialProtocol == F87ProVerificationState.NotApplicable)
                    implemented++;
                if ((feature.OfficialProtocol == F87ProVerificationState.Confirmed ||
                    feature.OfficialProtocol == F87ProVerificationState.Partial) &&
                    feature.DeviceReadback != F87ProVerificationState.Confirmed)
                    hardware++;
                if (feature.OfficialProtocol == F87ProVerificationState.Partial ||
                    feature.OfficialProtocol == F87ProVerificationState.Unverified)
                    protocol++;
                if (feature.Status.IndexOf("高风险", StringComparison.Ordinal) >= 0) highRisk++;
                if (feature.Connection == "蓝牙") review++;
            }
            return new OfficialCatalogCoverage(family, features.Count,
                implemented, hardware, protocol, highRisk, review);
        }

        private static IList<string> GetStatuses(
            IList<DragonflyR1SeOfficialFeature> features)
        {
            List<string> statuses = new List<string>(features.Count);
            foreach (DragonflyR1SeOfficialFeature feature in features)
            {
                statuses.Add(feature.Status);
            }
            return statuses;
        }

        private static IList<string> GetStatuses(
            IList<F87ProOfficialFeature> features)
        {
            List<string> statuses = new List<string>(features.Count);
            foreach (F87ProOfficialFeature feature in features)
            {
                statuses.Add(feature.Status);
            }
            return statuses;
        }

        private static OfficialCatalogCoverage SummarizeStatuses(
            string family,
            int total,
            IList<string> statuses)
        {
            int implemented = 0;
            int awaitingHardware = 0;
            int awaitingProtocol = 0;
            int highRisk = 0;
            int awaitingReview = 0;
            foreach (string status in statuses)
            {
                if (String.IsNullOrWhiteSpace(status))
                {
                    throw new FormatException(
                        "An official feature status cannot be empty.");
                }

                if (status.IndexOf("高风险", StringComparison.Ordinal) >= 0)
                {
                    highRisk++;
                }
                if (status.IndexOf("待真机", StringComparison.Ordinal) >= 0)
                {
                    awaitingHardware++;
                }
                if (status.IndexOf("待协议", StringComparison.Ordinal) >= 0 ||
                    status.IndexOf("待型号协议", StringComparison.Ordinal) >= 0)
                {
                    awaitingProtocol++;
                }
                if (status.IndexOf("待核对", StringComparison.Ordinal) >= 0)
                {
                    awaitingReview++;
                }
                if (status.IndexOf("已实现", StringComparison.Ordinal) >= 0 ||
                    status.IndexOf("离线实现", StringComparison.Ordinal) >= 0 ||
                    status.IndexOf("主机功能", StringComparison.Ordinal) >= 0)
                {
                    implemented++;
                }
            }

            return new OfficialCatalogCoverage(
                family,
                total,
                implemented,
                awaitingHardware,
                awaitingProtocol,
                highRisk,
                awaitingReview);
        }
    }
}
