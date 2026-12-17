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

            assert(commands.Count == 7,
                "ATK command evidence catalog contains the documented command entries.");
            assert(commands[0].Command == 0x04 &&
                commands[0].Status == "候选读取待真机",
                "ATK command catalog keeps battery as a candidate read.");
            assert(commands[1].Command == 0x06 &&
                commands[1].Status == "只读候选已实现",
                "ATK command catalog records the seven-slot EEPROM getter.");
            assert(commands[4].Command == 0x0F &&
                commands[4].Status == "高风险待协议",
                "ATK command catalog keeps profile switching behind a protocol gate.");
            assert(commands[6].Command == 0xA6 &&
                commands[6].Status == "不适用于目标候选" &&
                commands[6].Frame.IndexOf("64", StringComparison.Ordinal) >= 0,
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
