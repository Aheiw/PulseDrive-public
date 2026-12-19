using System;
using System.Collections.Generic;
using PulseDrive.Core.Devices.Atk;

namespace PulseDrive.Core.Tests
{
    internal static class AtkCommandEvidenceCatalogTests
    {
        public static void Run(Action<bool, string> assert)
        {
            IList<DragonflyR1SeCommandEvidence> commands =
                DragonflyR1SeCommandEvidenceCatalog.All;

            assert(commands.Count == 14,
                "ATK command evidence catalog contains the documented command entries.");
            assert(commands[0].Command == 0x04 &&
                commands[0].Status == "候选读取待真机",
                "ATK command catalog keeps battery as a candidate read.");
            assert(commands[1].Command == 0x06 &&
                commands[1].Status == "待型号协议" &&
                commands[1].Evidence.IndexOf("GetWirelessDonglePairResult", StringComparison.Ordinal) >= 0,
                "ATK command catalog identifies 06 as pairing status, not EEPROM.");
            assert(commands[3].Command == 0x08 &&
                commands[3].Status == "候选读取待真机",
                "ATK command catalog records the candidate configuration and DPI EEPROM read.");
            assert(commands[5].Command == 0x0F &&
                commands[5].Status == "高风险待协议",
                "ATK command catalog keeps profile switching behind a protocol gate.");
            assert(commands[8].Command == 0x15 &&
                commands[8].Status == "待型号协议" &&
                commands[8].Evidence.IndexOf("Get4KRGBMode", StringComparison.Ordinal) >= 0,
                "ATK command catalog records the official 4K RGB read evidence without enabling it.");
            assert(commands[10].Command == 0x17 &&
                commands[10].Status == "待型号协议" &&
                commands[10].Evidence.IndexOf("GetFarDistanceMode", StringComparison.Ordinal) >= 0,
                "ATK command catalog records the official far-distance read evidence without enabling it.");
            assert(commands[12].Command == 0x19 &&
                commands[12].Status == "待型号协议" &&
                commands[12].Evidence.IndexOf("GetDongleLightMode", StringComparison.Ordinal) >= 0,
                "ATK command catalog records the official dongle-light read evidence without enabling it.");
            assert(commands[13].Command == 0xA6 &&
                commands[13].Status == "不适用于目标候选" &&
                commands[13].Frame.IndexOf("64", StringComparison.Ordinal) >= 0,
                "ATK command catalog separates the Holtek DPI command family.");

            bool immutable = false;
            try
            {
                commands[0] = commands[1];
            }
            catch (NotSupportedException)
            {
                immutable = true;
            }

            assert(immutable,
                "ATK command evidence catalog cannot be mutated by callers.");
        }
    }
}
