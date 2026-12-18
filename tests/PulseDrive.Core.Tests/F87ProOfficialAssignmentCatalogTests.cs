using System;
using System.Collections.Generic;
using PulseDrive.Core.Devices.Aula;

namespace PulseDrive.Core.Tests
{
    internal static class F87ProOfficialAssignmentCatalogTests
    {
        public static void Run(Action<bool, string> assert)
        {
            IList<F87ProOfficialAssignment> entries =
                F87ProOfficialAssignmentCatalog.All;

            assert(entries.Count == 51,
                "F87 official assignment catalog contains categories and assets.");
            assert(entries[0].IsCategory &&
                entries[0].Name == "键盘键" &&
                entries[0].AssetPath == String.Empty,
                "F87 assignment catalog keeps the official keyboard category.");
            assert(entries[5].IsCategory &&
                entries[5].Name == "无功能",
                "F87 assignment catalog keeps the official no-function category.");

            assert(!entries[6].IsCategory &&
                entries[6].Name == "ms_backward" &&
                entries[6].AssetPath ==
                    "skins\\fun55x55\\ms_backward.png",
                "F87 assignment catalog preserves the first mouse asset path.");
            assert(entries[11].Name == "media_play" &&
                entries[11].Group == "多媒体素材",
                "F87 assignment catalog preserves the media asset group.");
            assert(entries[37].Name == "adv_lockall" &&
                entries[37].AssetPath ==
                    "skins\\fun55x55\\adv_lockall.png",
                "F87 assignment catalog preserves the final advanced asset.");
            assert(entries[38].Name == "adv_aswd" &&
                entries[38].AssetPath ==
                    "skins\\fun55x55\\adv_aswd.png" &&
                entries[39].Name == "adv_lockwin" &&
                entries[39].AssetPath ==
                    "skins\\fun55x55\\adv_lockwin.png" &&
                entries[40].Name == "adv_save" &&
                entries[40].AssetPath ==
                    "skins\\fun55x55\\adv_save.png",
                "F87 assignment catalog includes all official advanced assets.");
            assert(entries[41].Name == "macico" &&
                entries[41].Group == "宏编辑素材" &&
                entries[41].AssetPath ==
                    "skins\\other\\macico.png",
                "F87 assignment catalog preserves macro editor assets.");
            assert(entries[50].Name == "stop_ov" &&
                entries[50].Group == "录制控件" &&
                entries[50].AssetPath ==
                    "skins\\other\\stop_ov.png",
                "F87 assignment catalog preserves recording control assets.");

            for (int index = 0; index < entries.Count; index++)
            {
                assert(entries[index].Index == index + 1,
                    "F87 assignment catalog preserves official resource order.");
                assert(entries[index].Evidence.IndexOf(
                    "报文",
                    StringComparison.Ordinal) >= 0,
                    "F87 assignment catalog labels protocol evidence boundaries.");
            }

            bool immutable = false;
            try
            {
                entries[0] = entries[1];
            }
            catch (NotSupportedException)
            {
                immutable = true;
            }

            assert(immutable,
                "F87 official assignment catalog cannot be mutated by callers.");
        }
    }
}
