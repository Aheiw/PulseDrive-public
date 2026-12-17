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
                    "EEPROM 读取（七个宏 getter 槽）",
                    "ATK HUB 官方静态代码",
                    "读取",
                    "17 字节 FF02 输入/输出，Report ID 0x08",
                    "只读候选已实现",
                    "官方 getter 只枚举槽位 0 至 6；PulseDrive 只读读取并保留原始动作，不解释、不写回"),
                Command(
                    0x07,
                    "EEPROM 写入（宏 setter）",
                    "ATK HUB 官方静态代码",
                    "写入",
                    "17 字节 FF02 输入/输出，Report ID 0x08",
                    "高风险待协议",
                    "官方存在 setter 路径，但目标宏格式、绑定语义、逐块回读和恢复流程未证实，当前不发送"),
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
                    "17 字节 Compx 候选帧",
                    "高风险待协议",
                    "官方枚举出现 SetCurrentConfig，但索引范围、请求字段、成功响应及保存/恢复语义未确认，当前不发送"),
                Command(
                    0x12,
                    "固件版本读取",
                    "ATK HUB 官方静态代码",
                    "读取",
                    "17 字节 FF02 输入/输出，Report ID 0x08",
                    "只读候选已实现",
                    "官方命令已静态确认；PulseDrive 保留两个原始版本字节和 commandStatus，尚待目标真机"),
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
            if (commands == null || commands.Count != 7)
            {
                throw new FormatException(
                    "The ATK command evidence catalog must contain seven entries.");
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
            return SummarizeStatuses(family, features.Count, GetStatuses(features));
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
