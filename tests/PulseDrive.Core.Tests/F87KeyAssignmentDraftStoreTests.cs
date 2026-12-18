using System;
using System.IO;
using PulseDrive.Core.Profiles;

namespace PulseDrive.Core.Tests
{
    internal static class F87KeyAssignmentDraftStoreTests
    {
        public static void Run(Action<bool, string> assert)
        {
            string root = Path.Combine(
                Path.GetTempPath(),
                "PulseDrive-f87-assignment-store-test-" +
                Guid.NewGuid().ToString("N"));
            string path = Path.Combine(root, "current.pdassign");
            try
            {
                F87KeyAssignmentDraftStore store =
                    new F87KeyAssignmentDraftStore(path);
                assert(!store.Exists,
                    "F87 draft store reports a missing local draft without creating data.");

                F87KeyAssignmentDraft draft =
                    F87KeyAssignmentDraft.CreateOfficialBaseline();
                draft.Set(
                    F87KeyAssignmentLayer.Key,
                    1,
                    new F87KeyAssignment(
                        F87KeyAssignmentKind.KeyboardKey,
                        "Escape"));
                store.Save(draft);
                F87KeyAssignmentDraft restored = store.Load();
                assert(store.Exists &&
                    restored.Get(F87KeyAssignmentLayer.Key, 1).Value == "Escape" &&
                    restored.Get(F87KeyAssignmentLayer.Fn1, 1).Value ==
                        draft.Get(F87KeyAssignmentLayer.Fn1, 1).Value,
                    "F87 draft store saves and restores edited KEY and preserved FN1 data.");

                File.WriteAllText(path, "invalid draft");
                bool corruptRejected = false;
                try
                {
                    store.Load();
                }
                catch (FormatException)
                {
                    corruptRejected = true;
                }
                assert(corruptRejected,
                    "F87 draft store surfaces corrupt local data instead of silently replacing it.");
            }
            finally
            {
                if (Directory.Exists(root))
                {
                    Directory.Delete(root, true);
                }
            }
        }
    }
}
