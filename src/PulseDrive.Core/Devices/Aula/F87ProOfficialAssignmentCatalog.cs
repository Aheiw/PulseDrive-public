using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace PulseDrive.Core.Devices.Aula
{
    public sealed class F87ProOfficialAssignment
    {
        internal F87ProOfficialAssignment(
            int index,
            string group,
            string name,
            string assetPath,
            string evidence)
        {
            Index = index;
            Group = group;
            Name = name;
            AssetPath = assetPath;
            Evidence = evidence;
        }

        public int Index { get; private set; }
        public string Group { get; private set; }
        public string Name { get; private set; }
        public string AssetPath { get; private set; }
        public string Evidence { get; private set; }

        public bool IsCategory
        {
            get { return String.IsNullOrEmpty(AssetPath); }
        }
    }

    public static class F87ProOfficialAssignmentCatalog
    {
        private static readonly IList<F87ProOfficialAssignment> Entries =
            CreateEntries();

        public static IList<F87ProOfficialAssignment> All
        {
            get { return Entries; }
        }

        private static IList<F87ProOfficialAssignment> CreateEntries()
        {
            const string categoryEvidence =
                "官方 Text\\sc\\text.xml 的键位指派类别文案；不含目标设备报文。";
            const string assetEvidence =
                "官方皮肤资源文件名；不推断目标设备报文、执行语义或连接模式。";

            F87ProOfficialAssignment[] entries =
            {
                Category(1, "指派类别", "键盘键", categoryEvidence),
                Category(2, "指派类别", "鼠标按键", categoryEvidence),
                Category(3, "指派类别", "多媒体", categoryEvidence),
                Category(4, "指派类别", "组合键", categoryEvidence),
                Category(5, "指派类别", "宏", categoryEvidence),
                Category(6, "指派类别", "无功能", categoryEvidence),

                Asset(7, "鼠标素材", "ms_backward",
                    "skins\\fun55x55\\ms_backward.png", assetEvidence),
                Asset(8, "鼠标素材", "ms_forward",
                    "skins\\fun55x55\\ms_forward.png", assetEvidence),
                Asset(9, "鼠标素材", "ms_left",
                    "skins\\fun55x55\\ms_left.png", assetEvidence),
                Asset(10, "鼠标素材", "ms_mid",
                    "skins\\fun55x55\\ms_mid.png", assetEvidence),
                Asset(11, "鼠标素材", "ms_right",
                    "skins\\fun55x55\\ms_right.png", assetEvidence),

                Asset(12, "多媒体素材", "media_play",
                    "skins\\fun55x55\\media_play.png", assetEvidence),
                Asset(13, "多媒体素材", "media_bridn",
                    "skins\\fun55x55\\media_bridn.png", assetEvidence),
                Asset(14, "多媒体素材", "media_volinc",
                    "skins\\fun55x55\\media_volinc.png", assetEvidence),
                Asset(15, "多媒体素材", "media_cal",
                    "skins\\fun55x55\\media_cal.png", assetEvidence),
                Asset(16, "多媒体素材", "media_email",
                    "skins\\fun55x55\\media_email.png", assetEvidence),
                Asset(17, "多媒体素材", "media_home",
                    "skins\\fun55x55\\media_home.png", assetEvidence),
                Asset(18, "多媒体素材", "media_favor",
                    "skins\\fun55x55\\media_favor.png", assetEvidence),
                Asset(19, "多媒体素材", "media_mute",
                    "skins\\fun55x55\\media_mute.png", assetEvidence),
                Asset(20, "多媒体素材", "media_next",
                    "skins\\fun55x55\\media_next.png", assetEvidence),
                Asset(21, "多媒体素材", "media_prev",
                    "skins\\fun55x55\\media_prev.png", assetEvidence),
                Asset(22, "多媒体素材", "media_stop",
                    "skins\\fun55x55\\media_stop.png", assetEvidence),
                Asset(23, "多媒体素材", "media_computer",
                    "skins\\fun55x55\\media_computer.png", assetEvidence),
                Asset(24, "多媒体素材", "media_voldec",
                    "skins\\fun55x55\\media_voldec.png", assetEvidence),
                Asset(25, "多媒体素材", "media_briup",
                    "skins\\fun55x55\\media_briup.png", assetEvidence),

                Asset(26, "高级素材", "adv_undo",
                    "skins\\fun55x55\\adv_undo.png", assetEvidence),
                Asset(27, "高级素材", "adv_disable",
                    "skins\\fun55x55\\adv_disable.png", assetEvidence),
                Asset(28, "高级素材", "adv_zoomin",
                    "skins\\fun55x55\\adv_zoomin.png", assetEvidence),
                Asset(29, "高级素材", "adv_zoomout",
                    "skins\\fun55x55\\adv_zoomout.png", assetEvidence),
                Asset(30, "高级素材", "adv_lock",
                    "skins\\fun55x55\\adv_lock.png", assetEvidence),
                Asset(31, "高级素材", "adv_run",
                    "skins\\fun55x55\\adv_run.png", assetEvidence),
                Asset(32, "高级素材", "adv_desktop",
                    "skins\\fun55x55\\adv_desktop.png", assetEvidence),
                Asset(33, "高级素材", "adv_task",
                    "skins\\fun55x55\\adv_task.png", assetEvidence),
                Asset(34, "高级素材", "adv_closewindow",
                    "skins\\fun55x55\\adv_closewindow.png", assetEvidence),
                Asset(35, "高级素材", "adv_reset",
                    "skins\\fun55x55\\adv_reset.png", assetEvidence),
                Asset(36, "高级素材", "adv_sleep",
                    "skins\\fun55x55\\adv_sleep.png", assetEvidence),
                Asset(37, "高级素材", "adv_wakeup",
                    "skins\\fun55x55\\adv_wakeup.png", assetEvidence),
                Asset(38, "高级素材", "adv_lockall",
                    "skins\\fun55x55\\adv_lockall.png", assetEvidence),

                Asset(39, "高级素材", "adv_aswd",
                    "skins\\fun55x55\\adv_aswd.png", assetEvidence),
                Asset(40, "高级素材", "adv_lockwin",
                    "skins\\fun55x55\\adv_lockwin.png", assetEvidence),
                Asset(41, "高级素材", "adv_save",
                    "skins\\fun55x55\\adv_save.png", assetEvidence),

                Asset(42, "宏编辑素材", "macico",
                    "skins\\other\\macico.png", assetEvidence),
                Asset(43, "宏编辑素材", "mac_keyup",
                    "skins\\other\\mac_keyup.png", assetEvidence),
                Asset(44, "宏编辑素材", "mac_keydn",
                    "skins\\other\\mac_keydn.png", assetEvidence),
                Asset(45, "宏编辑素材", "time",
                    "skins\\other\\time.png", assetEvidence),
                Asset(46, "宏编辑素材", "action1",
                    "skins\\other\\action1.png", assetEvidence),
                Asset(47, "宏编辑素材", "action2",
                    "skins\\other\\action2.png", assetEvidence),
                Asset(48, "录制控件", "record_nr",
                    "skins\\other\\record_nr.png", assetEvidence),
                Asset(49, "录制控件", "record_ov",
                    "skins\\other\\record_ov.png", assetEvidence),
                Asset(50, "录制控件", "stop_nr",
                    "skins\\other\\stop_nr.png", assetEvidence),
                Asset(51, "录制控件", "stop_ov",
                    "skins\\other\\stop_ov.png", assetEvidence)
            };

            Validate(entries);
            return new ReadOnlyCollection<F87ProOfficialAssignment>(entries);
        }

        private static F87ProOfficialAssignment Category(
            int index,
            string group,
            string name,
            string evidence)
        {
            return new F87ProOfficialAssignment(
                index,
                group,
                name,
                String.Empty,
                evidence);
        }

        private static F87ProOfficialAssignment Asset(
            int index,
            string group,
            string name,
            string assetPath,
            string evidence)
        {
            return new F87ProOfficialAssignment(
                index,
                group,
                name,
                assetPath,
                evidence);
        }

        private static void Validate(
            IList<F87ProOfficialAssignment> entries)
        {
            if (entries == null || entries.Count != 51)
            {
                throw new FormatException(
                    "The official F87 assignment catalog must contain 51 entries.");
            }

            HashSet<string> assetPaths = new HashSet<string>(
                StringComparer.OrdinalIgnoreCase);
            for (int index = 0; index < entries.Count; index++)
            {
                F87ProOfficialAssignment entry = entries[index];
                if (entry == null ||
                    entry.Index != index + 1 ||
                    String.IsNullOrWhiteSpace(entry.Group) ||
                    String.IsNullOrWhiteSpace(entry.Name) ||
                    String.IsNullOrWhiteSpace(entry.Evidence))
                {
                    throw new FormatException(
                        "The official F87 assignment catalog has an invalid entry.");
                }

                if (entry.IsCategory)
                {
                    continue;
                }

                if (!entry.AssetPath.StartsWith(
                        "skins\\",
                        StringComparison.OrdinalIgnoreCase) ||
                    !assetPaths.Add(entry.AssetPath))
                {
                    throw new FormatException(
                        "The official F87 assignment catalog has a duplicate or invalid asset.");
                }
            }
        }
    }
}
