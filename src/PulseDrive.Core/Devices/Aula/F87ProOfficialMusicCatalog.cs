using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace PulseDrive.Core.Devices.Aula
{
    public sealed class F87ProOfficialMusicMode
    {
        internal F87ProOfficialMusicMode(
            int index,
            string name,
            string style,
            bool isTest)
        {
            Index = index;
            Name = name;
            Style = style;
            IsTest = isTest;
        }

        public int Index { get; private set; }
        public string Name { get; private set; }
        public string Style { get; private set; }
        public bool IsTest { get; private set; }
    }

    public static class F87ProOfficialMusicCatalog
    {
        private static readonly IList<F87ProOfficialMusicMode> Modes =
            CreateModes();

        public static IList<F87ProOfficialMusicMode> All
        {
            get { return Modes; }
        }

        private static IList<F87ProOfficialMusicMode> CreateModes()
        {
            F87ProOfficialMusicMode[] modes =
            {
                Mode(1, "音频轻舞", "轻柔", false),
                Mode(2, "光彩夺目", "摇滚", false),
                Mode(3, "云起雪飞", "常规", false),
                Mode(4, "光场变化", "人声", false),
                Mode(5, "溪水潺潺", "常规", false),
                Mode(6, "百花争艳", "激情", false),
                Mode(7, "珠落玉盘", "摇滚", false),
                Mode(8, "彩云逐月", "激情", false),
                Mode(9, "高山流水", "激情", false),
                Mode(10, "飘雨如丝", "常规", false),
                Mode(11, "跑马测试", "官方测试入口", true)
            };

            Validate(modes);
            return new ReadOnlyCollection<F87ProOfficialMusicMode>(modes);
        }

        private static F87ProOfficialMusicMode Mode(
            int index,
            string name,
            string style,
            bool isTest)
        {
            return new F87ProOfficialMusicMode(index, name, style, isTest);
        }

        private static void Validate(
            IList<F87ProOfficialMusicMode> modes)
        {
            if (modes == null || modes.Count != 11)
            {
                throw new FormatException(
                    "The official F87 music catalog must contain 11 entries.");
            }

            for (int index = 0; index < modes.Count; index++)
            {
                F87ProOfficialMusicMode mode = modes[index];
                if (mode == null ||
                    mode.Index != index + 1 ||
                    String.IsNullOrWhiteSpace(mode.Name) ||
                    String.IsNullOrWhiteSpace(mode.Style))
                {
                    throw new FormatException(
                        "The official F87 music catalog has an invalid entry.");
                }
            }
        }
    }
}
