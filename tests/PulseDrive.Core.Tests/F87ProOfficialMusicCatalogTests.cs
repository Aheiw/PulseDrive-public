using System;
using System.Collections.Generic;
using PulseDrive.Core.Devices.Aula;

namespace PulseDrive.Core.Tests
{
    internal static class F87ProOfficialMusicCatalogTests
    {
        public static void Run(Action<bool, string> assert)
        {
            IList<F87ProOfficialMusicMode> modes =
                F87ProOfficialMusicCatalog.All;
            assert(modes.Count == 11,
                "F87 official music catalog contains all 11 entries.");

            string[] names =
            {
                "音频轻舞", "光彩夺目", "云起雪飞", "光场变化",
                "溪水潺潺", "百花争艳", "珠落玉盘", "彩云逐月",
                "高山流水", "飘雨如丝", "跑马测试"
            };
            for (int index = 0; index < modes.Count; index++)
            {
                assert(modes[index].Index == index + 1,
                    "F87 music catalog preserves official row order.");
                assert(modes[index].Name == names[index],
                    "F87 music catalog preserves official mode name.");
                assert(!String.IsNullOrWhiteSpace(modes[index].Style),
                    "F87 music catalog retains the official style label.");
            }

            assert(modes[10].IsTest,
                "F87 music catalog marks the official run-test entry.");

            bool immutable = false;
            try
            {
                modes[0] = modes[1];
            }
            catch (NotSupportedException)
            {
                immutable = true;
            }
            assert(immutable,
                "F87 official music catalog cannot be mutated by callers.");
        }
    }
}
