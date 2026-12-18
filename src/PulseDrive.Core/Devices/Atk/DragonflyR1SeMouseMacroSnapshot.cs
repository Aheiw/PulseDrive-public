using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using PulseDrive.Core.Protocols.Atk;
using PulseDrive.Core.Transport;

namespace PulseDrive.Core.Devices.Atk
{
    [DataContract]
    public sealed class DragonflyR1SeMouseMacroSnapshot
    {
        internal DragonflyR1SeMouseMacroSnapshot(
            string observedAtUtc,
            string endpoint,
            byte? cid,
            byte? mid,
            byte? identityRawStatusCode,
            string model,
            IList<DragonflyR1SeMouseMacroSnapshotSlot> slots)
        {
            Format = "PulseDrive.AtkMacroSnapshot";
            SchemaVersion = 1;
            ObservedAtUtc = observedAtUtc;
            Endpoint = endpoint;
            Cid = cid;
            Mid = mid;
            IdentityRawStatusCode = identityRawStatusCode;
            Model = model;
            Slots = new ReadOnlyCollection<DragonflyR1SeMouseMacroSnapshotSlot>(
                new List<DragonflyR1SeMouseMacroSnapshotSlot>(slots));
        }

        [DataMember(Order = 1)]
        public string Format { get; private set; }

        [DataMember(Order = 2)]
        public int SchemaVersion { get; private set; }

        [DataMember(Order = 3)]
        public string ObservedAtUtc { get; private set; }

        [DataMember(Order = 4)]
        public string Endpoint { get; private set; }

        [DataMember(Order = 5)]
        public byte? Cid { get; private set; }

        [DataMember(Order = 6)]
        public byte? Mid { get; private set; }

        [DataMember(Order = 7)]
        public byte? IdentityRawStatusCode { get; private set; }

        [DataMember(Order = 8)]
        public string Model { get; private set; }

        [DataMember(Order = 9)]
        public IList<DragonflyR1SeMouseMacroSnapshotSlot> Slots { get; private set; }
    }

    [DataContract]
    public sealed class DragonflyR1SeMouseMacroSnapshotSlot
    {
        internal DragonflyR1SeMouseMacroSnapshotSlot(
            int slotIndex,
            int actionCount,
            IList<string> rawActions)
        {
            SlotIndex = slotIndex;
            ActionCount = actionCount;
            RawActions = new ReadOnlyCollection<string>(
                new List<string>(rawActions));
        }

        [DataMember(Order = 1)]
        public int SlotIndex { get; private set; }

        [DataMember(Order = 2)]
        public int ActionCount { get; private set; }

        [DataMember(Order = 3)]
        public IList<string> RawActions { get; private set; }
    }

    public static class DragonflyR1SeMouseMacroSnapshotCodec
    {
        public static DragonflyR1SeMouseMacroSnapshot Create(
            IList<DragonflyR1SeMouseMacro> macros,
            HidEndpoint endpoint,
            DragonflyR1SeDeviceIdentity identity,
            DateTimeOffset observedAtUtc)
        {
            ValidateInput(macros, endpoint, observedAtUtc);

            List<DragonflyR1SeMouseMacroSnapshotSlot> slots =
                new List<DragonflyR1SeMouseMacroSnapshotSlot>(
                    DragonflyR1SeMouseMacroCodec.ReadableSlotCount);
            for (int index = 0; index < macros.Count; index++)
            {
                DragonflyR1SeMouseMacro macro = macros[index];
                List<string> rawActions = new List<string>(macro.Actions.Count);
                foreach (DragonflyR1SeMouseMacroAction action in macro.Actions)
                {
                    rawActions.Add(
                        BitConverter.ToString(action.CopyRawBytes()).Replace("-", ""));
                }

                slots.Add(new DragonflyR1SeMouseMacroSnapshotSlot(
                    macro.SlotIndex,
                    macro.ActionCount,
                    rawActions));
            }

            return new DragonflyR1SeMouseMacroSnapshot(
                observedAtUtc.ToUniversalTime().ToString(
                    "O",
                    CultureInfo.InvariantCulture),
                endpoint.DescriptorIdentity,
                identity == null ? (byte?)null : identity.Cid,
                identity == null ? (byte?)null : identity.Mid,
                identity == null ? (byte?)null : identity.RawStatusCode,
                identity == null ? null : identity.Model.ToString(),
                slots);
        }

        public static string Serialize(
            IList<DragonflyR1SeMouseMacro> macros,
            HidEndpoint endpoint,
            DragonflyR1SeDeviceIdentity identity,
            DateTimeOffset observedAtUtc)
        {
            DragonflyR1SeMouseMacroSnapshot snapshot = Create(
                macros,
                endpoint,
                identity,
                observedAtUtc);
            DataContractJsonSerializer serializer =
                new DataContractJsonSerializer(
                    typeof(DragonflyR1SeMouseMacroSnapshot));
            using (MemoryStream stream = new MemoryStream())
            {
                serializer.WriteObject(stream, snapshot);
                return Encoding.UTF8.GetString(stream.ToArray());
            }
        }

        private static void ValidateInput(
            IList<DragonflyR1SeMouseMacro> macros,
            HidEndpoint endpoint,
            DateTimeOffset observedAtUtc)
        {
            if (macros == null)
            {
                throw new ArgumentNullException("macros");
            }
            if (macros.Count != DragonflyR1SeMouseMacroCodec.ReadableSlotCount)
            {
                throw new ArgumentException(
                    "A snapshot must contain exactly seven readable macro slots.",
                    "macros");
            }
            if (endpoint == null)
            {
                throw new ArgumentNullException("endpoint");
            }
            if (observedAtUtc == default(DateTimeOffset))
            {
                throw new ArgumentException(
                    "A snapshot observation time is required.",
                    "observedAtUtc");
            }

            for (int index = 0; index < macros.Count; index++)
            {
                DragonflyR1SeMouseMacro macro = macros[index];
                if (macro == null ||
                    macro.SlotIndex != index ||
                    macro.ActionCount != macro.Actions.Count)
                {
                    throw new InvalidDataException(
                        "The macro snapshot contains an invalid slot.");
                }

                foreach (DragonflyR1SeMouseMacroAction action in macro.Actions)
                {
                    if (action == null ||
                        action.CopyRawBytes().Length !=
                        DragonflyR1SeMouseMacroCodec.ActionLength)
                    {
                        throw new InvalidDataException(
                            "The macro snapshot contains an invalid action.");
                    }
                }
            }
        }
    }
}
