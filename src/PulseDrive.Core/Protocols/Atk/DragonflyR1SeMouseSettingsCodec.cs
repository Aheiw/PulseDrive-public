using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;

namespace PulseDrive.Core.Protocols.Atk
{
    public sealed class DragonflyR1SePerformanceObservation
    {
        private readonly byte[] _before;
        private readonly byte[] _after;

        internal DragonflyR1SePerformanceObservation(
            DragonflyR1SeDeviceIdentity identity, byte[] before, byte[] after,
            byte beforeStatus, byte afterStatus)
        {
            Identity = identity;
            _before = (byte[])before.Clone();
            _after = (byte[])after.Clone();
            BeforeRawStatusCode = beforeStatus;
            AfterRawStatusCode = afterStatus;
        }

        public DragonflyR1SeDeviceIdentity Identity { get; private set; }
        public byte BeforeRawStatusCode { get; private set; }
        public byte AfterRawStatusCode { get; private set; }
        public byte DebounceRawCode { get { return _before[0]; } }
        public byte MotionSyncRawCode { get { return _before[2]; } }
        public byte CloseLedTimeRawCode { get { return _before[4]; } }
        public byte LinearCorrectionRawCode { get { return _before[6]; } }
        public byte RippleControlRawCode { get { return _before[8]; } }
        public bool? MotionSync { get { return DecodeBoolean(_before[2]); } }
        public bool? LinearCorrection { get { return DecodeBoolean(_before[6]); } }
        public bool? RippleControl { get { return DecodeBoolean(_before[8]); } }
        public byte MoveCloseLedRawCode { get { return _after[0]; } }
        public byte SensorSleepEnabledRawCode { get { return _after[2]; } }
        public byte SensorSleepTimeRawCode { get { return _after[4]; } }
        public byte SensorModeRawCode { get { return _after[6]; } }
        public byte RfTxTimeRawCode { get { return _after[8]; } }
        public int? SleepSeconds
        {
            get
            {
                switch (_before[4])
                {
                    case 1: return 10;
                    case 3: return 30;
                    case 5: return 50;
                    case 6: return 60;
                    case 12: return 120;
                    case 90: return 900;
                    case 180: return 1800;
                    default: return null;
                }
            }
        }
        public byte[] CopyBeforeBlock() { return (byte[])_before.Clone(); }
        public byte[] CopyAfterBlock() { return (byte[])_after.Clone(); }

        private static bool? DecodeBoolean(byte raw)
        {
            return raw <= 1 ? (bool?)(raw == 1) : null;
        }
    }

    public sealed class DragonflyR1SeMouseSettings
    {
        private readonly byte[] _mainBlock;
        private readonly byte[] _performanceBlock;

        internal DragonflyR1SeMouseSettings(
            byte[] mainBlock, byte[] performanceBlock,
            byte? mainRawStatusCode = null, byte? performanceRawStatusCode = null)
        {
            _mainBlock = (byte[])mainBlock.Clone();
            _performanceBlock = (byte[])performanceBlock.Clone();
            ReportRateHertz = DecodeReportRate(mainBlock[0]);
            DpiStageCount = mainBlock[2];
            CurrentDpiStage = mainBlock[4] + 1;
            DebounceMilliseconds = performanceBlock[0];
            MainRawStatusCode = mainRawStatusCode;
            PerformanceRawStatusCode = performanceRawStatusCode;
        }

        public int ReportRateHertz { get; private set; }
        public int DpiStageCount { get; private set; }
        public int CurrentDpiStage { get; private set; }
        public int DebounceMilliseconds { get; private set; }
        public byte MotionSyncRawCode { get { return _performanceBlock[2]; } }
        public byte CloseLedTimeRawCode { get { return _performanceBlock[4]; } }
        public byte LinearCorrectionRawCode { get { return _performanceBlock[6]; } }
        public byte RippleControlRawCode { get { return _performanceBlock[8]; } }
        public byte? MainRawStatusCode { get; private set; }
        public byte? PerformanceRawStatusCode { get; private set; }
        public byte[] CopyMainBlock()
        {
            return (byte[])_mainBlock.Clone();
        }

        public byte[] CopyPerformanceBlock()
        {
            return (byte[])_performanceBlock.Clone();
        }

        internal static int DecodeReportRate(byte code)
        {
            switch (code)
            {
                case 8: return 125;
                case 4: return 250;
                case 2: return 500;
                case 1: return 1000;
                default: return 0;
            }
        }
    }

    public static class DragonflyR1SeMouseSettingsCodec
    {
        public const int MainAddress = 0;
        public const int MainLength = 6;
        public const int PerformanceAddress = 169;
        public const int PerformanceLength = 10;
        private const int ReportLength = 17;
        private const byte Marker = 0x08;
        private const byte ReadCommand = 0x08;
        private const byte WriteCommand = 0x07;
        private const int ChecksumTarget = 0x55;
        private static readonly IList<int> DebounceValues =
            new ReadOnlyCollection<int>(new[] { 0, 1, 2, 4, 8, 15, 20 });

        public static IList<int> SupportedDebounceMilliseconds { get { return DebounceValues; } }

        public static byte[] CreateAfterPerformanceReadRequest()
        {
            return CreateRequest(ReadCommand, 0xB3, 10, null);
        }

        public static bool TryParseAfterPerformanceReadResponse(
            byte[] report, out byte[] data, out byte rawStatus)
        {
            data = null;
            rawStatus = 0;
            byte[] payload;
            if (!TryValidateResponse(report, ReadCommand, 0xB3, 10, out payload) ||
                !HasPairChecksums(payload)) return false;
            data = payload;
            rawStatus = report[2];
            return true;
        }

        public static byte[] CreateReadRequest(int address, int length)
        {
            ValidateBlock(address, length);
            return CreateRequest(ReadCommand, address, length, null);
        }

        public static byte[] CreateWriteRequest(int address, byte[] data)
        {
            if (data == null)
            {
                throw new ArgumentNullException("data");
            }
            ValidateBlock(address, data.Length);
            return CreateRequest(WriteCommand, address, data.Length, data);
        }

        public static bool TryParseReadResponse(
            byte[] report,
            int expectedAddress,
            int expectedLength,
            out byte[] data)
        {
            byte ignored;
            return TryParseReadResponse(report, expectedAddress, expectedLength, out data, out ignored);
        }

        public static bool TryParseReadResponse(
            byte[] report, int expectedAddress, int expectedLength,
            out byte[] data, out byte rawStatus)
        {
            data = null;
            rawStatus = 0;
            byte[] payload;
            if (!TryValidateResponse(
                report,
                ReadCommand,
                expectedAddress,
                expectedLength,
                out payload))
            {
                return false;
            }
            if (!HasPairChecksums(payload))
            {
                return false;
            }

            data = payload;
            rawStatus = report[2];
            return true;
        }

        public static bool TryParseDpiReadResponse(
            byte[] report,
            int expectedAddress,
            out byte[] data)
        {
            data = null;
            if (!IsDpiAddress(expectedAddress))
            {
                return false;
            }

            byte[] payload;
            if (!TryValidateResponse(
                report,
                ReadCommand,
                expectedAddress,
                8,
                out payload))
            {
                return false;
            }

            data = payload;
            return true;
        }

        public static bool IsSuccessfulWriteResponse(
            byte[] report,
            int expectedAddress,
            int expectedLength)
        {
            byte[] ignored;
            return report != null && report.Length == ReportLength && report[2] == 0 &&
                TryValidateResponse(
                report,
                WriteCommand,
                expectedAddress,
                expectedLength,
                out ignored);
        }

        public static bool TryCreateSettings(
            byte[] mainBlock,
            byte[] performanceBlock,
            out DragonflyR1SeMouseSettings settings)
        {
            settings = null;
            if (!IsValidBlock(mainBlock, MainLength) ||
                !IsValidBlock(performanceBlock, PerformanceLength) ||
                DragonflyR1SeMouseSettings.DecodeReportRate(mainBlock[0]) == 0 ||
                mainBlock[2] < 1 ||
                mainBlock[2] > 8 ||
                mainBlock[4] >= mainBlock[2])
            {
                return false;
            }

            settings = new DragonflyR1SeMouseSettings(mainBlock, performanceBlock);
            return true;
        }

        internal static byte[] CreateDesiredDpiStageCountBlock(
            byte[] currentMainBlock,
            int dpiStageCount)
        {
            if (!IsValidBlock(currentMainBlock, MainLength))
            {
                throw new ArgumentException(
                    "The mouse main configuration block is invalid.",
                    "currentMainBlock");
            }
            if (dpiStageCount < 1 || dpiStageCount > 8)
            {
                throw new ArgumentOutOfRangeException("dpiStageCount");
            }

            byte[] block = (byte[])currentMainBlock.Clone();
            block[2] = (byte)dpiStageCount;
            block[3] = unchecked((byte)(ChecksumTarget - block[2]));
            if (block[4] >= dpiStageCount)
            {
                block[4] = (byte)(dpiStageCount - 1);
                block[5] = unchecked((byte)(ChecksumTarget - block[4]));
            }
            return block;
        }

        internal static byte[] CreateDesiredMainBlock(
            DragonflyR1SeMouseSettings current,
            int reportRateHertz,
            int dpiStage)
        {
            if (current == null)
            {
                throw new ArgumentNullException("current");
            }
            if (dpiStage < 1 || dpiStage > current.DpiStageCount)
            {
                throw new ArgumentOutOfRangeException("dpiStage");
            }

            byte rateCode = EncodeReportRate(reportRateHertz);
            byte[] block = current.CopyMainBlock();
            block[0] = rateCode;
            block[1] = unchecked((byte)(ChecksumTarget - rateCode));
            block[4] = (byte)(dpiStage - 1);
            block[5] = unchecked((byte)(ChecksumTarget - block[4]));
            return block;
        }

        internal static byte[] CreateDesiredPerformanceBlock(
            DragonflyR1SeMouseSettings current,
            int debounceMilliseconds)
        {
            if (current == null)
            {
                throw new ArgumentNullException("current");
            }
            if (debounceMilliseconds != current.DebounceMilliseconds &&
                !DebounceValues.Contains(debounceMilliseconds))
            {
                throw new ArgumentOutOfRangeException("debounceMilliseconds");
            }

            byte[] block = current.CopyPerformanceBlock();
            block[0] = (byte)debounceMilliseconds;
            block[1] = unchecked((byte)(ChecksumTarget - block[0]));
            return block;
        }

        internal static bool BlocksEqual(byte[] left, byte[] right)
        {
            if (left == null || right == null || left.Length != right.Length)
            {
                return false;
            }

            for (int index = 0; index < left.Length; index++)
            {
                if (left[index] != right[index])
                {
                    return false;
                }
            }

            return true;
        }

        private static byte[] CreateRequest(byte command, int address, int length, byte[] data)
        {
            byte[] report = new byte[ReportLength];
            report[0] = Marker;
            report[1] = command;
            report[3] = (byte)(address >> 8);
            report[4] = (byte)address;
            report[5] = (byte)length;
            if (data != null)
            {
                Buffer.BlockCopy(data, 0, report, 6, data.Length);
            }

            int sum = 0;
            for (int index = 0; index < ReportLength - 1; index++)
            {
                sum += report[index];
            }
            report[ReportLength - 1] = unchecked((byte)(ChecksumTarget - sum));
            return report;
        }

        private static bool TryValidateResponse(
            byte[] report,
            byte command,
            int expectedAddress,
            int expectedLength,
            out byte[] payload)
        {
            payload = null;
            if (expectedAddress < 0 || expectedAddress > UInt16.MaxValue ||
                expectedLength < 1 || expectedLength > 10 ||
                report == null ||
                report.Length != ReportLength ||
                report[0] != Marker ||
                report[1] != command ||
                report[3] != (byte)(expectedAddress >> 8) ||
                report[4] != (byte)expectedAddress ||
                report[5] != expectedLength)
            {
                return false;
            }

            int sum = 0;
            for (int index = 0; index < report.Length; index++)
            {
                sum += report[index];
            }
            if ((sum & 0xFF) != ChecksumTarget)
            {
                return false;
            }

            payload = new byte[expectedLength];
            Buffer.BlockCopy(report, 6, payload, 0, expectedLength);
            return true;
        }

        private static bool HasPairChecksums(byte[] data)
        {
            if (data == null || (data.Length & 1) != 0)
            {
                return false;
            }

            for (int index = 0; index < data.Length; index += 2)
            {
                if (((data[index] + data[index + 1]) & 0xFF) != ChecksumTarget)
                {
                    return false;
                }
            }
            return true;
        }

        private static bool IsValidBlock(byte[] data, int expectedLength)
        {
            return data != null &&
                   data.Length == expectedLength &&
                   HasPairChecksums(data);
        }

        private static byte EncodeReportRate(int hertz)
        {
            switch (hertz)
            {
                case 125: return 8;
                case 250: return 4;
                case 500: return 2;
                case 1000: return 1;
                default:
                    throw new ArgumentOutOfRangeException(
                        "reportRateHertz",
                        "Only validated rates 125, 250, 500, and 1000 Hz are supported.");
            }
        }

        private static void ValidateBlock(int address, int length)
        {
            if ((address != MainAddress || length != MainLength) &&
                (address != PerformanceAddress || length != PerformanceLength) &&
                (!IsDpiAddress(address) || length != 8))
            {
                throw new ArgumentException("The requested mouse configuration block is not validated.");
            }
        }

        private static bool IsDpiAddress(int address)
        {
            return address == 12 || address == 20 || address == 28 || address == 36;
        }
    }
}
