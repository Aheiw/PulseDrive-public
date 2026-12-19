using System;
using System.Collections.Generic;
using PulseDrive.Core.Protocols.Atk;

namespace PulseDrive.Core.Tests
{
    internal static class AtkMouseMacroCodecTests
    {
        internal static void Run(Action<bool, string> assert)
        {
            if (assert == null)
            {
                throw new ArgumentNullException("assert");
            }

            ReadableSlotAddressesAreBounded(assert);
            ReadPlanMatchesOfficialSlotLayout(assert);
            ReadFramesMatchOfficialEepromEnvelope(assert);
            ParserPreservesActionsAndTrimsOddPadding(assert);
            ParserRejectsMalformedAndOutOfRangeData(assert);
            OfflineSlotEditsPreserveBaselineAndBoundCapacity(assert);
        }

        private static void OfflineSlotEditsPreserveBaselineAndBoundCapacity(Action<bool, string> assert)
        {
            byte[] baseline = new byte[384];
            for (int index = 0; index < baseline.Length; index++) baseline[index] = 0xA7;
            baseline[31] = 0;
            baseline[32] = 0x55;
            DragonflyR1SeMouseMacro macro;
            assert(DragonflyR1SeMouseMacroCodec.TryParseSlotData(0, baseline, out macro) &&
                macro.Actions.Count == 0,
                "A complete empty slot validates its independent count/data checksum.");
            DragonflyR1SeMouseMacroAction action = DragonflyR1SeMouseMacroCodec.CreateAction(
                1, true, 6, 0, 258);
            assert(BytesEqual(action.CopyRawBytes(), new byte[] { 0x81, 6, 0, 1, 2 }) &&
                action.DelayMilliseconds == 258,
                "Official macro UI milliseconds map directly to the big-endian event delay.");
            List<DragonflyR1SeMouseMacroAction> actions = new List<DragonflyR1SeMouseMacroAction>();
            for (int index = 0; index < 69; index++) actions.Add(action);
            byte[] merged = DragonflyR1SeMouseMacroCodec.MergeSlotData(0, baseline, actions);
            assert(DragonflyR1SeMouseMacroCodec.TryParseSlotData(0, merged, out macro) &&
                macro.Actions.Count == 69 && macro.Actions[68].Value1 == 6 &&
                merged[30] == 0xA7 && merged[378] == 0xA7 && merged[383] == 0xA7 &&
                baseline[31] == 0,
                "A 69-action offline edit preserves the slot header and all trailing unknown bytes.");
            actions.Add(action);
            bool rejected = false;
            try { DragonflyR1SeMouseMacroCodec.MergeSlotData(0, baseline, actions); }
            catch (ArgumentOutOfRangeException) { rejected = true; }
            assert(rejected, "Offline edits reject the official setter's 70-action block overflow.");
            byte[] seventy = new byte[384];
            seventy[31] = 70;
            seventy[382] = 0x0F;
            assert(DragonflyR1SeMouseMacroCodec.TryParseSlotData(0, seventy, out macro) &&
                macro.Actions.Count == 70,
                "Complete 70-action observations remain readable even when new edits are bounded to 69.");
            merged[377] ^= 1;
            assert(!DragonflyR1SeMouseMacroCodec.TryParseSlotData(0, merged, out macro),
                "Full slot parsing rejects a corrupt count/data checksum.");
            assert(!DragonflyR1SeMouseMacroCodec.TryParseSlotData(0, new byte[383], out macro),
                "An incomplete macro slot cannot serve as a recoverable baseline.");
        }

        private static bool BytesEqual(byte[] left, byte[] right)
        {
            return BitConverter.ToString(left) == BitConverter.ToString(right);
        }

        private static void ReadableSlotAddressesAreBounded(Action<bool, string> assert)
        {
            int[] expected = { 0x0300, 0x0480, 0x0600, 0x0780, 0x0900, 0x0A80, 0x0C00 };
            for (int slot = 0; slot < expected.Length; slot++)
            {
                assert(
                    DragonflyR1SeMouseMacroCodec.GetReadableSlotAddress(slot) == expected[slot],
                    "ATK macro read slots match the official seven-slot address table.");
            }

            bool rejectedWriteOnlySlot = false;
            try
            {
                DragonflyR1SeMouseMacroCodec.GetReadableSlotAddress(7);
            }
            catch (ArgumentOutOfRangeException)
            {
                rejectedWriteOnlySlot = true;
            }

            assert(rejectedWriteOnlySlot,
                "ATK macro read addressing does not infer the setter's extra slots.");
        }

        private static void ReadPlanMatchesOfficialSlotLayout(Action<bool, string> assert)
        {
            IList<DragonflyR1SeMouseMacroReadBlock> oneAction =
                DragonflyR1SeMouseMacroCodec.CreateReadPlan(2, 1);
            assert(oneAction.Count == 2 && oneAction[0].IsCountHeader &&
                   oneAction[0].Address == 0x061F && oneAction[0].Length == 1,
                "ATK macro plan reads the action count at slot offset 0x1F.");
            assert(!oneAction[1].IsCountHeader &&
                   oneAction[1].Address == 0x0620 &&
                   oneAction[1].Length == 10,
                "ATK macro actions start at slot offset 0x20 in ten-byte blocks.");

            IList<DragonflyR1SeMouseMacroReadBlock> empty =
                DragonflyR1SeMouseMacroCodec.CreateReadPlan(0, 0);
            assert(empty.Count == 1,
                "ATK empty macro slots require only the count-header read.");

            IList<DragonflyR1SeMouseMacroReadBlock> maximum =
                DragonflyR1SeMouseMacroCodec.CreateReadPlan(0, 70);
            assert(maximum.Count == 36 &&
                   maximum[35].Address == 0x0474 &&
                   maximum[35].Length == 10,
                "ATK maximum macro reads exactly 35 action blocks.");
        }

        private static void ReadFramesMatchOfficialEepromEnvelope(Action<bool, string> assert)
        {
            DragonflyR1SeMouseMacroReadBlock block =
                DragonflyR1SeMouseMacroCodec.CreateReadPlan(1, 2)[1];
            byte[] request = DragonflyR1SeMouseMacroCodec.CreateReadRequest(block);
            // Official bundle B52C43DA...CADC902E, lp.GetEEPROM=08 and
            // getMouseMacroList at UTF-16 offsets 1209475..1215656; see the dated evidence report.
            byte[] officialRequest =
            {
                0x08, 0x08, 0, 0x04, 0xA0, 0x0A, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0x97
            };
            assert(BitConverter.ToString(request) == BitConverter.ToString(officialRequest),
                "ATK macro read matches the fixed official 08/GetEEPROM envelope.");
            assert(request[3] == 0x04 && request[4] == 0xA0 && request[5] == 10,
                "ATK macro read frames encode the official address and valid length.");
            assert(HasChecksum(request),
                "ATK macro read request uses the official 55 checksum.");

            byte[] response = CreateResponse(block, 0x11, 0x22, 0x33);
            byte[] data;
            assert(
                DragonflyR1SeMouseMacroCodec.TryParseReadResponse(response, block, out data) &&
                data.Length == 10 &&
                data[0] == 0x11 &&
                data[1] == 0x22 &&
                data[2] == 0x33,
                "ATK macro read parser validates the response and returns only requested bytes.");

            byte[] unknownStatus = (byte[])response.Clone();
            unknownStatus[2] = 0x7F;
            SetChecksum(unknownStatus);
            assert(DragonflyR1SeMouseMacroCodec.TryParseReadResponse(
                unknownStatus,
                block,
                out data),
                "ATK macro read parser preserves unknown status semantics.");

            byte[] wrongCommand = (byte[])response.Clone();
            wrongCommand[1] = 0x07;
            SetChecksum(wrongCommand);
            assert(!DragonflyR1SeMouseMacroCodec.TryParseReadResponse(
                wrongCommand,
                block,
                out data),
                "ATK macro read parser rejects a write-command response.");

            byte[] pairingResponse = (byte[])response.Clone();
            pairingResponse[1] = 0x06;
            SetChecksum(pairingResponse);
            assert(!DragonflyR1SeMouseMacroCodec.TryParseReadResponse(
                pairingResponse,
                block,
                out data),
                "ATK macro read parser rejects command 06 pairing-status responses.");
            byte[] wrongLength = (byte[])response.Clone();
            wrongLength[5]--;
            SetChecksum(wrongLength);
            assert(!DragonflyR1SeMouseMacroCodec.TryParseReadResponse(
                wrongLength,
                block,
                out data),
                "ATK macro read parser rejects a valid-length mismatch.");

            byte[] wrongAddress = (byte[])response.Clone();
            wrongAddress[4]++;
            SetChecksum(wrongAddress);
            assert(!DragonflyR1SeMouseMacroCodec.TryParseReadResponse(
                wrongAddress,
                block,
                out data),
                "ATK macro read parser rejects an address mismatch.");

            byte[] badChecksum = (byte[])response.Clone();
            badChecksum[16] ^= 1;
            assert(!DragonflyR1SeMouseMacroCodec.TryParseReadResponse(
                badChecksum,
                block,
                out data),
                "ATK macro read parser rejects an invalid response checksum.");
        }

        private static void ParserPreservesActionsAndTrimsOddPadding(Action<bool, string> assert)
        {
            byte[] first = { 0x81, 0x12, 0x34, 0x01, 0x02 };
            byte[] padded = { 0x46, 0xAA, 0xBB, 0xCC, 0xDD };
            DragonflyR1SeMouseMacro macro;
            assert(
                DragonflyR1SeMouseMacroCodec.TryParseMacro(
                    0,
                    1,
                    new[] { Join(first, padded) },
                    out macro),
                "ATK macro parser accepts one action in one padded EEPROM block.");
            assert(macro != null && macro.ActionCount == 1 && macro.Actions.Count == 1,
                "ATK macro parser trims the unused second action for odd counts.");

            DragonflyR1SeMouseMacroAction action = macro.Actions[0];
            assert(action.KeyTypeCode == 1 && action.StateFlags == 0x80 && action.IsDown,
                "ATK macro action keeps raw type and down-state bits.");
            assert(action.Value1 == 0x12 && action.Value2 == 0x34 && action.Delay == 0x0102,
                "ATK macro action decodes values and big-endian delay.");
            assert(macro.DataChecksumValid == false,
                "An observed odd-count data checksum mismatch stays explicit instead of becoming success or missing.");
            byte[] raw = action.CopyRawBytes();
            raw[0] = 0;
            assert(action.CopyRawBytes()[0] == 0x81,
                "ATK macro action raw bytes are returned as a defensive copy.");

            byte[] second = { 0x42, 0x56, 0x78, 0xAB, 0xCD };
            assert(
                DragonflyR1SeMouseMacroCodec.TryParseMacro(
                    1,
                    2,
                    new[] { Join(first, second) },
                    out macro) &&
                macro.Actions.Count == 2 &&
                !macro.Actions[1].IsDown &&
                macro.Actions[1].StateFlags == 0x40 &&
                macro.Actions[1].Delay == 0xABCD,
                "ATK macro parser decodes both records in a full action block.");
            assert(macro.DataChecksumValid == null,
                "Even action counts do not claim a data checksum that the official getter never fetched.");
        }

        private static void ParserRejectsMalformedAndOutOfRangeData(Action<bool, string> assert)
        {
            DragonflyR1SeMouseMacro macro;
            assert(
                DragonflyR1SeMouseMacroCodec.TryParseMacro(0, 0, new byte[0][], out macro) &&
                macro.ActionCount == 0 && macro.Actions.Count == 0,
                "ATK macro parser represents an empty slot without action blocks.");
            assert(
                !DragonflyR1SeMouseMacroCodec.TryParseMacro(0, 71, new byte[0][], out macro),
                "ATK macro parser rejects action counts above the official maximum.");
            assert(
                !DragonflyR1SeMouseMacroCodec.TryParseMacro(7, 0, new byte[0][], out macro),
                "ATK macro parser rejects slots outside the official getter range.");
            assert(
                !DragonflyR1SeMouseMacroCodec.TryParseMacro(0, 2, new byte[0][], out macro),
                "ATK macro parser rejects missing action blocks.");
            assert(
                !DragonflyR1SeMouseMacroCodec.TryParseMacro(
                    0,
                    1,
                    new[] { new byte[9] },
                    out macro),
                "ATK macro parser rejects truncated EEPROM action blocks.");

            bool rejectedCount = false;
            try
            {
                DragonflyR1SeMouseMacroCodec.CreateReadPlan(0, 71);
            }
            catch (ArgumentOutOfRangeException)
            {
                rejectedCount = true;
            }
            assert(rejectedCount,
                "ATK macro read planning rejects counts above the official maximum.");
        }

        private static byte[] Join(byte[] first, byte[] second)
        {
            byte[] block = new byte[DragonflyR1SeMouseMacroCodec.ActionBlockLength];
            Buffer.BlockCopy(first, 0, block, 0, first.Length);
            Buffer.BlockCopy(second, 0, block, first.Length, second.Length);
            return block;
        }

        private static byte[] CreateResponse(
            DragonflyR1SeMouseMacroReadBlock block,
            byte first,
            byte second,
            byte third)
        {
            byte[] report = new byte[DragonflyR1SeMouseMacroCodec.ReportLength];
            report[0] = DragonflyR1SeMouseMacroCodec.ReportId;
            report[1] = DragonflyR1SeMouseMacroCodec.GetEepromCommand;
            report[3] = (byte)(block.Address >> 8);
            report[4] = (byte)block.Address;
            report[5] = (byte)block.Length;
            report[6] = first;
            report[7] = second;
            report[8] = third;
            SetChecksum(report);
            return report;
        }

        private static bool HasChecksum(byte[] report)
        {
            int sum = 0;
            for (int index = 0; index < report.Length; index++)
            {
                sum += report[index];
            }

            return (sum & 0xFF) == 0x55;
        }

        private static void SetChecksum(byte[] report)
        {
            int sum = 0;
            for (int index = 0; index < report.Length - 1; index++)
            {
                sum += report[index];
            }

            report[report.Length - 1] = unchecked((byte)(0x55 - sum));
        }
    }
}
