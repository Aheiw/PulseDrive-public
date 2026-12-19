using System;
using System.Collections.Generic;
using PulseDrive.Core.Devices.Atk;
using PulseDrive.Core.Protocols.Atk;
using PulseDrive.Core.Transport;

namespace PulseDrive.Core.Tests
{
    internal static class AtkMouseMacroSnapshotTests
    {
        public static void Run(Action<bool, string> assert)
        {
            IList<DragonflyR1SeMouseMacro> macros = CreateMacros();
            HidEndpoint endpoint = new HidEndpoint(
                "\\\\?\\hid#vid_3554&pid_f58f",
                0x3554,
                0xF58F,
                0xFF02,
                0x0002,
                17,
                17,
                0);
            DragonflyR1SeDeviceIdentity identity;
            True(
                DragonflyR1SeIdentityCodec.TryParseReadResponse(
                    CreateIdentityResponse(0x02, 0x1D),
                    out identity),
                assert,
                "snapshot test identity fixture is valid");

            DateTimeOffset observedAt = new DateTimeOffset(
                2026,
                12,
                18,
                2,
                30,
                0,
                TimeSpan.Zero);
            DragonflyR1SeMouseMacroSnapshot snapshot =
                DragonflyR1SeMouseMacroSnapshotCodec.Create(
                    macros,
                    endpoint,
                    identity,
                    observedAt);

            assert(snapshot.Format == "PulseDrive.AtkMacroSnapshot",
                "snapshot format is explicitly namespaced");
            assert(snapshot.SchemaVersion == 1,
                "snapshot schema version is explicit");
            assert(snapshot.ObservedAtUtc == observedAt.ToString("O"),
                "snapshot keeps the observation timestamp in ISO form");
            assert(snapshot.Endpoint == endpoint.DescriptorIdentity,
                "snapshot keeps the endpoint descriptor identity");
            assert(snapshot.Cid == 0x02 && snapshot.Mid == 0x1D &&
                snapshot.IdentityRawStatusCode == 0x7F &&
                snapshot.Model == "R1Se",
                "snapshot keeps the validated identity candidate");
            assert(snapshot.Slots.Count == 7 &&
                snapshot.Slots[0].ActionCount == 1 &&
                snapshot.Slots[0].RawActions[0] == "8001020304",
                "snapshot keeps slot counts and raw five-byte actions");

            string json = DragonflyR1SeMouseMacroSnapshotCodec.Serialize(
                macros,
                endpoint,
                identity,
                observedAt);
            assert(json.IndexOf("PulseDrive.AtkMacroSnapshot",
                StringComparison.Ordinal) >= 0,
                "snapshot serialization emits the explicit format");
            assert(json.IndexOf("8001020304",
                StringComparison.Ordinal) >= 0,
                "snapshot serialization emits raw action bytes");
            assert(json.IndexOf("IdentityRawStatusCode",
                StringComparison.Ordinal) >= 0,
                "snapshot serialization emits the uninterpreted identity status");
            assert(snapshot.ObservedBlocks == null &&
                json.IndexOf("\"ObservedBlocks\"", StringComparison.Ordinal) < 0 &&
                snapshot.Slots[0].DataChecksumValid == false &&
                snapshot.Slots[1].DataChecksumValid == null,
                "Legacy schema1 callers omit optional frames and retain explicit false versus unavailable checksums.");

            bool rejected = false;
            try
            {
                DragonflyR1SeMouseMacroSnapshotCodec.Create(
                    new List<DragonflyR1SeMouseMacro>(macros).GetRange(0, 6),
                    endpoint,
                    identity,
                    observedAt);
            }
            catch (ArgumentException)
            {
                rejected = true;
            }
            assert(rejected,
                "snapshot creation rejects incomplete seven-slot data");
        }

        private static IList<DragonflyR1SeMouseMacro> CreateMacros()
        {
            List<DragonflyR1SeMouseMacro> macros =
                new List<DragonflyR1SeMouseMacro>();
            for (int slot = 0;
                slot < DragonflyR1SeMouseMacroCodec.ReadableSlotCount;
                slot++)
            {
                byte count = (byte)(slot == 0 ? 1 : 0);
                IList<DragonflyR1SeMouseMacroReadBlock> plan =
                    DragonflyR1SeMouseMacroCodec.CreateReadPlan(slot, count);
                List<byte[]> blocks = new List<byte[]>();
                if (count == 1)
                {
                    blocks.Add(new byte[]
                    {
                        0x80, 0x01, 0x02, 0x03, 0x04,
                        0x00, 0x00, 0x00, 0x00, 0x00
                    });
                }

                DragonflyR1SeMouseMacro macro;
                if (!DragonflyR1SeMouseMacroCodec.TryParseMacro(
                    slot,
                    count,
                    blocks,
                    out macro))
                {
                    throw new InvalidOperationException(
                        "Could not create snapshot macro fixture.");
                }
                macros.Add(macro);
            }
            return macros;
        }

        private static byte[] CreateIdentityResponse(byte cid, byte mid)
        {
            byte[] response = new byte[DragonflyR1SeIdentityCodec.ReportLength];
            response[0] = 0x08;
            response[1] = 0x10;
            response[2] = 0x7F;
            response[6] = cid;
            response[7] = mid;
            int sum = 0;
            for (int index = 0; index < response.Length - 1; index++)
            {
                sum += response[index];
            }
            response[response.Length - 1] =
                unchecked((byte)(0x55 - sum));
            return response;
        }

        private static void True(
            bool condition,
            Action<bool, string> assert,
            string message)
        {
            assert(condition, message);
        }
    }
}
