using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace PulseDrive.Core.Protocols.Atk
{
    public sealed class DragonflyR1SeMouseMacroReadBlock
    {
        internal DragonflyR1SeMouseMacroReadBlock(int address, int length, bool isCountHeader)
        {
            Address = address;
            Length = length;
            IsCountHeader = isCountHeader;
        }

        public int Address { get; private set; }
        public int Length { get; private set; }
        public bool IsCountHeader { get; private set; }
    }

    public sealed class DragonflyR1SeMouseMacroAction
    {
        private readonly byte[] _rawBytes;

        internal DragonflyR1SeMouseMacroAction(byte[] rawBytes, int offset)
        {
            _rawBytes = new byte[DragonflyR1SeMouseMacroCodec.ActionLength];
            Buffer.BlockCopy(rawBytes, offset, _rawBytes, 0, _rawBytes.Length);
            KeyTypeCode = (byte)(_rawBytes[0] & 0x07);
            StateFlags = (byte)(_rawBytes[0] & 0xC0);
            IsDown = (_rawBytes[0] & 0x80) != 0;
            Value1 = _rawBytes[1];
            Value2 = _rawBytes[2];
            Delay = (ushort)((_rawBytes[3] << 8) | _rawBytes[4]);
        }

        public byte KeyTypeCode { get; private set; }
        public byte StateFlags { get; private set; }
        public bool IsDown { get; private set; }
        public byte Value1 { get; private set; }
        public byte Value2 { get; private set; }
        public ushort Delay { get; private set; }
        public ushort DelayMilliseconds { get { return Delay; } }

        public byte[] CopyRawBytes()
        {
            return (byte[])_rawBytes.Clone();
        }
    }

    public sealed class DragonflyR1SeMouseMacro
    {
        private readonly IList<DragonflyR1SeMouseMacroAction> _actions;

        internal DragonflyR1SeMouseMacro(
            int slotIndex,
            byte actionCount,
            List<DragonflyR1SeMouseMacroAction> actions,
            bool? dataChecksumValid = null)
        {
            SlotIndex = slotIndex;
            ActionCount = actionCount;
            DataChecksumValid = dataChecksumValid;
            _actions = new ReadOnlyCollection<DragonflyR1SeMouseMacroAction>(actions);
        }

        public int SlotIndex { get; private set; }
        public byte ActionCount { get; private set; }
        public bool? DataChecksumValid { get; private set; }
        public IList<DragonflyR1SeMouseMacroAction> Actions { get { return _actions; } }
    }

    public static class DragonflyR1SeMouseMacroCodec
    {
        public const int ReportLength = 17;
        public const byte ReportId = 0x08;
        public const byte GetEepromCommand = 0x08;
        public const int ReadableSlotCount = 7;
        public const int MaximumActionCount = 0x46;
        public const int MaximumEditableActionCount = 69;
        public const int ActionLength = 5;
        public const int ActionBlockLength = 10;
        public const int SlotLength = 0x180;
        public const int CountOffset = 0x1F;
        public const int ActionsOffset = 0x20;

        private const int FirstSlotAddress = 0x0300;

        public static DragonflyR1SeMouseMacroAction CreateAction(
            byte keyTypeCode, bool isDown, byte value1, byte value2, ushort delayMilliseconds)
        {
            if (keyTypeCode > 6) throw new ArgumentOutOfRangeException("keyTypeCode");
            if (delayMilliseconds == 0) throw new ArgumentOutOfRangeException("delayMilliseconds");
            return new DragonflyR1SeMouseMacroAction(new[]
            {
                (byte)(keyTypeCode | (isDown ? 0x80 : 0x40)), value1, value2,
                (byte)(delayMilliseconds >> 8), (byte)delayMilliseconds
            }, 0);
        }

        public static bool TryParseSlotData(int slot, byte[] raw, out DragonflyR1SeMouseMacro macro)
        {
            macro = null;
            if (slot < 0 || slot >= ReadableSlotCount || raw == null || raw.Length != SlotLength ||
                raw[CountOffset] > MaximumActionCount) return false;
            int count = raw[CountOffset];
            int end = ActionsOffset + count * ActionLength;
            int sum = 0;
            for (int index = CountOffset; index <= end; index++) sum += raw[index];
            if ((sum & 0xFF) != 0x55) return false;
            List<DragonflyR1SeMouseMacroAction> actions = new List<DragonflyR1SeMouseMacroAction>(count);
            for (int index = 0; index < count; index++)
                actions.Add(new DragonflyR1SeMouseMacroAction(raw, ActionsOffset + index * ActionLength));
            macro = new DragonflyR1SeMouseMacro(slot, (byte)count, actions, true);
            return true;
        }

        // This edits a complete caller-supplied baseline in memory and creates no device write frame.
        public static byte[] MergeSlotData(int slot, byte[] baseline, IList<DragonflyR1SeMouseMacroAction> actions)
        {
            DragonflyR1SeMouseMacro ignored;
            if (!TryParseSlotData(slot, baseline, out ignored))
                throw new ArgumentException("A complete checksum-valid macro slot is required.", "baseline");
            if (actions == null) throw new ArgumentNullException("actions");
            if (actions.Count > MaximumEditableActionCount)
                throw new ArgumentOutOfRangeException("actions", "Seventy actions require an overflowing final ten-byte write block.");
            byte[] result = (byte[])baseline.Clone();
            result[CountOffset] = (byte)actions.Count;
            int sum = actions.Count;
            for (int index = 0; index < actions.Count; index++)
            {
                if (actions[index] == null) throw new ArgumentException("Null macro action.", "actions");
                byte[] raw = actions[index].CopyRawBytes();
                Buffer.BlockCopy(raw, 0, result, ActionsOffset + index * ActionLength, ActionLength);
                foreach (byte value in raw) sum += value;
            }
            result[ActionsOffset + actions.Count * ActionLength] = unchecked((byte)(0x55 - sum));
            return result;
        }

        public static int GetReadableSlotAddress(int slotIndex)
        {
            if (slotIndex < 0 || slotIndex >= ReadableSlotCount)
            {
                throw new ArgumentOutOfRangeException(
                    "slotIndex",
                    "The official macro getter exposes only slots 0 through 6.");
            }

            return FirstSlotAddress + slotIndex * SlotLength;
        }

        public static IList<DragonflyR1SeMouseMacroReadBlock> CreateReadPlan(
            int slotIndex,
            byte actionCount)
        {
            int slotAddress = GetReadableSlotAddress(slotIndex);
            if (actionCount > MaximumActionCount)
            {
                throw new ArgumentOutOfRangeException("actionCount");
            }

            List<DragonflyR1SeMouseMacroReadBlock> blocks =
                new List<DragonflyR1SeMouseMacroReadBlock>();
            blocks.Add(new DragonflyR1SeMouseMacroReadBlock(
                slotAddress + CountOffset,
                1,
                true));

            int actionBlockCount = (actionCount + 1) / 2;
            for (int index = 0; index < actionBlockCount; index++)
            {
                blocks.Add(new DragonflyR1SeMouseMacroReadBlock(
                    slotAddress + ActionsOffset + index * ActionBlockLength,
                    ActionBlockLength,
                    false));
            }

            return new ReadOnlyCollection<DragonflyR1SeMouseMacroReadBlock>(blocks);
        }

        public static byte[] CreateReadRequest(DragonflyR1SeMouseMacroReadBlock block)
        {
            if (!IsSupportedReadBlock(block))
            {
                throw new ArgumentException(
                    "Only official ATK macro count and action blocks can be read.",
                    "block");
            }

            byte[] report = new byte[ReportLength];
            report[0] = ReportId;
            report[1] = GetEepromCommand;
            report[3] = (byte)(block.Address >> 8);
            report[4] = (byte)block.Address;
            report[5] = (byte)block.Length;
            SetChecksum(report);
            return report;
        }

        public static bool TryParseReadResponse(
            byte[] report,
            DragonflyR1SeMouseMacroReadBlock expectedBlock,
            out byte[] data)
        {
            data = null;
            if (!IsSupportedReadBlock(expectedBlock) ||
                report == null ||
                report.Length != ReportLength ||
                report[0] != ReportId ||
                report[1] != GetEepromCommand ||
                report[3] != (byte)(expectedBlock.Address >> 8) ||
                report[4] != (byte)expectedBlock.Address ||
                report[5] != expectedBlock.Length ||
                !HasValidChecksum(report))
            {
                return false;
            }

            data = new byte[expectedBlock.Length];
            Buffer.BlockCopy(report, 6, data, 0, data.Length);
            return true;
        }

        public static bool TryParseMacro(
            int slotIndex,
            byte actionCount,
            IList<byte[]> actionBlocks,
            out DragonflyR1SeMouseMacro macro)
        {
            macro = null;
            if (slotIndex < 0 ||
                slotIndex >= ReadableSlotCount ||
                actionCount > MaximumActionCount ||
                actionBlocks == null)
            {
                return false;
            }

            int expectedBlockCount = (actionCount + 1) / 2;
            if (actionBlocks.Count != expectedBlockCount)
            {
                return false;
            }

            List<DragonflyR1SeMouseMacroAction> actions =
                new List<DragonflyR1SeMouseMacroAction>(actionCount);
            for (int blockIndex = 0; blockIndex < actionBlocks.Count; blockIndex++)
            {
                byte[] block = actionBlocks[blockIndex];
                if (block == null || block.Length != ActionBlockLength)
                {
                    return false;
                }

                for (int actionInBlock = 0; actionInBlock < 2; actionInBlock++)
                {
                    if (actions.Count == actionCount)
                    {
                        break;
                    }

                    actions.Add(new DragonflyR1SeMouseMacroAction(
                        block,
                        actionInBlock * ActionLength));
                }
            }

            // The official getter fetches the data checksum only when the action count is odd.
            bool? checksumValid = null;
            if ((actionCount & 1) != 0)
            {
                int sum = actionCount;
                foreach (DragonflyR1SeMouseMacroAction action in actions)
                    foreach (byte value in action.CopyRawBytes()) sum += value;
                sum += actionBlocks[actionBlocks.Count - 1][ActionLength];
                checksumValid = (sum & 0xFF) == 0x55;
            }
            macro = new DragonflyR1SeMouseMacro(slotIndex, actionCount, actions, checksumValid);
            return true;
        }

        private static bool IsSupportedReadBlock(DragonflyR1SeMouseMacroReadBlock block)
        {
            if (block == null)
            {
                return false;
            }

            for (int slot = 0; slot < ReadableSlotCount; slot++)
            {
                int baseAddress = GetReadableSlotAddress(slot);
                if (block.IsCountHeader &&
                    block.Address == baseAddress + CountOffset &&
                    block.Length == 1)
                {
                    return true;
                }

                if (block.IsCountHeader || block.Length != ActionBlockLength)
                {
                    continue;
                }

                int offset = block.Address - (baseAddress + ActionsOffset);
                if (offset >= 0 &&
                    offset < ((MaximumActionCount + 1) / 2) * ActionBlockLength &&
                    offset % ActionBlockLength == 0)
                {
                    return true;
                }
            }

            return false;
        }

        private static bool HasValidChecksum(byte[] report)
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
