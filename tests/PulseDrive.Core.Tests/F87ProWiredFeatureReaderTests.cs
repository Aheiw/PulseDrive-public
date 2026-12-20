using System;
using System.Threading;
using System.Threading.Tasks;
using PulseDrive.Core.Devices.Aula;
using PulseDrive.Core.Protocols.Aula;
using PulseDrive.Core.Transport;

namespace PulseDrive.Core.Tests
{
    internal static class F87ProWiredFeatureReaderTests
    {
        public static void Run(Action<bool, string> assert)
        {
            ReadFingerprintUsesOnlyTheWiredFeatureEndpoint(assert);
            WrongEndpointIsRejectedBeforeTransport(assert);
            WrongUsageAndFeatureLengthAreRejected(assert);
            InvalidLedSignatureIsRejected(assert);
            MatrixLayerOutsideRangeIsRejected(assert);
            DeadlineGuardPreventsSending(assert);
        }

        private static void ReadFingerprintUsesOnlyTheWiredFeatureEndpoint(
            Action<bool, string> assert)
        {
            HidEndpoint endpoint = CreateWiredEndpoint();
            byte[] fingerprint = { 0x03, 0x00, 0x00, 0x00, 0x01, 0x0B };
            FakeFeatureTransport transport = new FakeFeatureTransport
            {
                Response = CreateReply(
                    F87ProWiredFeatureCommand.GetFingerprint,
                    1,
                    fingerprint)
            };

            byte[] actual = new F87ProWiredFeatureReader(transport)
                .ReadFingerprintAsync(
                    endpoint,
                    TimeSpan.FromSeconds(1),
                    CancellationToken.None)
                .GetAwaiter()
                .GetResult();

            assert(
                ByteArraysEqual(fingerprint, actual),
                "wired reader returns the validated fingerprint payload.");
            assert(
                transport.SetCount == 1 &&
                transport.GetCount == 1 &&
                transport.LastSet.Length == 520 &&
                transport.LastSet[0] == F87ProWiredFeatureCodec.ReportId &&
                transport.LastSet[1] ==
                    (byte)F87ProWiredFeatureCommand.GetFingerprint,
                "wired reader sends one 520-byte read request and one feature read.");
        }

        private static void WrongEndpointIsRejectedBeforeTransport(
            Action<bool, string> assert)
        {
            HidEndpoint wireless = new HidEndpoint(
                "wireless",
                0x3554,
                0xFA09,
                0xFF02,
                0x0002,
                20,
                20,
                0);
            FakeFeatureTransport transport = new FakeFeatureTransport();
            bool rejected = false;
            try
            {
                new F87ProWiredFeatureReader(transport)
                    .ReadFingerprintAsync(
                        wireless,
                        TimeSpan.FromSeconds(1),
                        CancellationToken.None)
                    .GetAwaiter()
                    .GetResult();
            }
            catch (ArgumentException)
            {
                rejected = true;
            }

            assert(
                rejected && transport.SetCount == 0 && transport.GetCount == 0,
                "wired reader refuses to route the wireless endpoint into Feature protocol.");
        }

        private static void InvalidLedSignatureIsRejected(
            Action<bool, string> assert)
        {
            HidEndpoint endpoint = CreateWiredEndpoint();
            FakeFeatureTransport transport = new FakeFeatureTransport
            {
                Response = CreateReply(
                    F87ProWiredFeatureCommand.GetLed,
                    0,
                    new byte[F87ProWiredFeatureCodec.LedLength])
            };
            bool rejected = false;
            try
            {
                new F87ProWiredFeatureReader(transport)
                    .ReadLedAsync(
                        endpoint,
                        TimeSpan.FromSeconds(1),
                        CancellationToken.None)
                    .GetAwaiter()
                    .GetResult();
            }
            catch (System.IO.InvalidDataException)
            {
                rejected = true;
            }

            assert(
                rejected,
                "wired reader rejects a payload without the validated LED signature.");
        }

        private static void WrongUsageAndFeatureLengthAreRejected(
            Action<bool, string> assert)
        {
            HidEndpoint wrongUsage = new HidEndpoint(
                "wrong-usage",
                0x258A,
                0x010C,
                0xFF02,
                0x0002,
                64,
                64,
                F87ProWiredFeatureCodec.FullRequestLength);
            HidEndpoint wrongFeatureLength = new HidEndpoint(
                "wrong-feature-length",
                0x258A,
                0x010C,
                0xFF00,
                0x0001,
                64,
                64,
                F87ProWiredFeatureCodec.RequestBodyLength);
            FakeFeatureTransport transport = new FakeFeatureTransport();
            bool usageRejected = false;
            bool lengthRejected = false;
            try
            {
                new F87ProWiredFeatureReader(transport)
                    .ReadFingerprintAsync(
                        wrongUsage,
                        TimeSpan.FromSeconds(1),
                        CancellationToken.None)
                    .GetAwaiter()
                    .GetResult();
            }
            catch (ArgumentException)
            {
                usageRejected = true;
            }

            try
            {
                new F87ProWiredFeatureReader(transport)
                    .ReadFingerprintAsync(
                        wrongFeatureLength,
                        TimeSpan.FromSeconds(1),
                        CancellationToken.None)
                    .GetAwaiter()
                    .GetResult();
            }
            catch (ArgumentException)
            {
                lengthRejected = true;
            }

            assert(
                usageRejected && lengthRejected &&
                transport.SetCount == 0 && transport.GetCount == 0,
                "wrong Usage or 519-byte feature length is rejected before transport.");
        }

        private static void MatrixLayerOutsideRangeIsRejected(
            Action<bool, string> assert)
        {
            FakeFeatureTransport transport = new FakeFeatureTransport();
            bool rejected = false;
            try
            {
                new F87ProWiredFeatureReader(transport)
                    .ReadMatrixAsync(
                        CreateWiredEndpoint(),
                        2,
                        TimeSpan.FromSeconds(1),
                        CancellationToken.None)
                    .GetAwaiter()
                    .GetResult();
            }
            catch (ArgumentOutOfRangeException)
            {
                rejected = true;
            }

            assert(
                rejected && transport.SetCount == 0 && transport.GetCount == 0,
                "the compatibility reader rejects unconfirmed FN2/Tap layers before transport.");
        }

        private static void DeadlineGuardPreventsSending(
            Action<bool, string> assert)
        {
            FakeFeatureTransport transport = new FakeFeatureTransport();
            bool timedOut = false;
            try
            {
                new F87ProWiredFeatureReader(transport)
                    .ReadFingerprintAsync(
                        CreateWiredEndpoint(),
                        TimeSpan.FromMilliseconds(10),
                        CancellationToken.None)
                    .GetAwaiter()
                    .GetResult();
            }
            catch (TimeoutException)
            {
                timedOut = true;
            }

            assert(
                timedOut && transport.SetCount == 0 && transport.GetCount == 0,
                "the compatibility reader uses the service deadline guard before sending.");
        }

        private static HidEndpoint CreateWiredEndpoint()
        {
            return new HidEndpoint(
                "wired-feature-test",
                0x258A,
                0x010C,
                0xFF00,
                0x0001,
                64,
                64,
                F87ProWiredFeatureCodec.FullRequestLength);
        }

        private static byte[] CreateReply(
            F87ProWiredFeatureCommand command,
            byte sub,
            byte[] payload)
        {
            byte[] body = F87ProWiredFeatureCodec.CreateReadFrame(
                command,
                sub,
                payload.Length,
                0);
            Buffer.BlockCopy(
                payload,
                0,
                body,
                F87ProWiredFeatureCodec.HeaderLength,
                payload.Length);
            byte[] report = new byte[body.Length + 1];
            report[0] = F87ProWiredFeatureCodec.ReportId;
            Buffer.BlockCopy(body, 0, report, 1, body.Length);
            return report;
        }

        private static bool ByteArraysEqual(byte[] first, byte[] second)
        {
            if (first == null || second == null || first.Length != second.Length)
            {
                return false;
            }

            for (int index = 0; index < first.Length; index++)
            {
                if (first[index] != second[index])
                {
                    return false;
                }
            }

            return true;
        }

        private sealed class FakeFeatureTransport : IHidFeatureReportTransport
        {
            public byte[] Response;
            public byte[] LastSet;
            public int SetCount;
            public int GetCount;

            public Task<byte[]> GetFeatureReportAsync(
                HidEndpoint endpoint,
                byte reportId,
                TimeSpan timeout,
                CancellationToken cancellationToken)
            {
                GetCount++;
                return Task.FromResult(
                    Response == null ? null : (byte[])Response.Clone());
            }

            public Task SetFeatureReportAsync(
                HidEndpoint endpoint,
                byte[] report,
                TimeSpan timeout,
                CancellationToken cancellationToken)
            {
                SetCount++;
                LastSet = (byte[])report.Clone();
                return Task.FromResult(0);
            }
        }
    }
}
