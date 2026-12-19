using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using PulseDrive.Core.Devices.Aula;
using PulseDrive.Core.Protocols.Aula;
using PulseDrive.Core.Transport;

namespace PulseDrive.Core.Tests
{
    internal static class F87ProConnectionClassifierTests
    {
        public static void Run(Action<bool, string> assert)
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
            HidEndpoint wired = new HidEndpoint(
                "wired",
                0x258A,
                0x010C,
                0x0001,
                0x0001,
                64,
                64,
                520);
            HidEndpoint unrelated = new HidEndpoint(
                "other",
                0x258A,
                0x010D,
                0x0001,
                0x0001,
                64,
                64,
                520);

            assert(
                F87ProConnectionClassifier.IsWirelessReceiverEndpoint(wireless),
                "F87 classifier accepts the observed 2.4G receiver descriptor.");
            assert(
                !F87ProConnectionClassifier.IsWirelessReceiverEndpoint(wired),
                "F87 classifier does not route wired evidence into the wireless protocol.");
            assert(
                F87ProConnectionClassifier.IsWiredKeyboardEvidenceEndpoint(wired),
                "F87 classifier recognizes the documented wired product identity.");
            assert(
                !F87ProConnectionClassifier.IsWiredKeyboardEvidenceEndpoint(unrelated),
                "F87 classifier rejects the community-only wireless product identity.");
            byte[] ids = { 0x13 };
            HidEndpoint confirmed = Receiver(ids, ids);
            ids[0] = 0x15;
            assert(F87ProConnectionClassifier.HasConfirmedWirelessReportIds(confirmed),
                "report ID collections are copied instead of borrowing mutable arrays");
            assert(!F87ProConnectionClassifier.HasConfirmedWirelessReportIds(wireless),
                "legacy endpoints retain unknown report IDs without acquiring write authority");
            assert(!F87ProConnectionClassifier.IsWirelessReceiverEndpoint(Receiver(ids, ids)),
                "known Report ID 15 is not routed to the Report ID 13 protocol");
            assert(!F87ProConnectionClassifier.IsWirelessReceiverEndpoint(
                Receiver(new byte[0], new byte[] { 0x13 })),
                "known empty input capability set is not treated as unknown");
            bool immutable = false;
            try { confirmed.InputReportIds[0] = 0x15; }
            catch (NotSupportedException) { immutable = true; }
            assert(immutable, "report ID capabilities are read-only");
            OfficialIdentityUsesLiteralFixtures(assert, confirmed);
            OfficialConnectionWaitsForNotification(assert, confirmed);
        }

        private static HidEndpoint Receiver(byte[] input, byte[] output)
        {
            return new HidEndpoint("receiver-test", 0x3554, 0xFA09,
                0xFF02, 2, 20, 20, 0, input, output, new byte[0]);
        }

        private static byte[] Hex(string text)
        {
            string[] words = text.Split(' ');
            byte[] bytes = new byte[words.Length];
            for (int i = 0; i < words.Length; i++) bytes[i] = Convert.ToByte(words[i], 16);
            return bytes;
        }

        private static void OfficialIdentityUsesLiteralFixtures(Action<bool, string> assert, HidEndpoint endpoint)
        {
            // OemDrv SHA256 91710C95...; 40BCDC/40BDA1 -> 486FE0.
            byte[] expected = Hex("13 05 01 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 19");
            assert(BitConverter.ToString(expected) ==
                BitConverter.ToString(F87ProWirelessCodec.CreateIdentityQuery()),
                "official identity request matches the fixed 20-byte fixture");
            assert(BitConverter.ToString(F87ProWirelessCodec.CreateReceiverStatusQuery()) ==
                "13-07-01-00-00-00-00-00-00-00-00-00-00-00-00-00-00-00-00-1B",
                "official status request matches its literal fixture");
            byte[] reply = Hex("13 05 01 00 06 03 00 00 00 01 0B 00 00 00 00 00 00 00 00 2E");
            byte[] identity;
            assert(F87ProWirelessCodec.TryParseIdentityReply(reply, out identity) &&
                F87ProWiredFeatureCodec.IsF87ProFingerprint(identity),
                "identity payload is separated from receiver packet metadata");
            assert(F87ProWirelessCodec.TryParseIdentityReply(
                Hex("13 05 01 00 0A 03 00 00 00 01 0B 12 34 56 78 00 00 00 00 46"),
                out identity) && identity.Length == 6 &&
                F87ProWiredFeatureCodec.IsF87ProFingerprint(identity),
                "official bounded prefix copy accepts a longer reply without treating its tail as Psd");
            foreach (byte payloadLength in new byte[] { 0, 5, 15 })
            {
                byte[] invalid = (byte[])reply.Clone();
                invalid[4] = payloadLength;
                Rechecksum(invalid);
                assert(!F87ProWirelessCodec.TryParseIdentityReply(invalid, out identity),
                    "incomplete Psd or a declared payload exceeding the physical frame is rejected");
            }
            foreach (int offset in new int[] { 0, 1, 2, 3, 4, 19 })
            {
                byte[] invalid = (byte[])reply.Clone();
                invalid[offset] ^= 0x80;
                // Counts permit a high flag bit, so use a different packet count.
                if (offset == 2) invalid[2] = 2;
                if (offset != 19) Rechecksum(invalid);
                if (offset == 4) invalid[4] = 5;
                assert(!F87ProWirelessCodec.TryParseIdentityReply(invalid, out identity),
                    "wrong ID, negative command, packet count/index/length/checksum is rejected");
            }
            assert(!F87ProWirelessCodec.TryParseIdentityReply(new byte[19], out identity),
                "truncated receiver frame is rejected");
            FakeTransport fake = new FakeTransport { Reply = reply };
            byte[] result = new F87ProWirelessIdentityReader(fake).ReadAsync(endpoint,
                TimeSpan.FromSeconds(1), CancellationToken.None).GetAwaiter().GetResult();
            assert(result[5] == 0x0B && fake.Calls == 2,
                "identity read first checks receiver status and queries identity once");
            fake.Reply = (byte[])reply.Clone();
            fake.Reply[5] = 4;
            Rechecksum(fake.Reply);
            bool rejected = false;
            try { new F87ProWirelessIdentityReader(fake).ReadAsync(endpoint,
                TimeSpan.FromSeconds(1), CancellationToken.None).GetAwaiter().GetResult(); }
            catch (InvalidDataException) { rejected = true; }
            assert(rejected, "well-formed but incorrect model identity is rejected");
            fake.Timeout = true;
            int calls = fake.Calls;
            rejected = false;
            try { new F87ProWirelessIdentityReader(fake).ReadAsync(endpoint,
                TimeSpan.FromMilliseconds(50), CancellationToken.None).GetAwaiter().GetResult(); }
            catch (TimeoutException) { rejected = true; }
            assert(rejected && fake.Calls == calls + 1, "timeouts do not cause hidden retries");
            byte status;
            assert(F87ProWirelessCodec.TryParseReceiverStatusReply(
                Hex("13 07 01 00 01 01 00 00 00 00 00 00 00 00 00 00 00 00 00 1D"), out status) &&
                status == 1, "status remains a raw byte without inventing physical state");
        }

        private static void OfficialConnectionWaitsForNotification(
            Action<bool, string> assert, HidEndpoint endpoint)
        {
            // These fixtures are derived from 40BCF9..40BDB1, not device captures.
            byte[] zeroStatus = Hex("13 07 01 00 01 00 00 00 00 00 00 00 00 00 00 00 00 00 00 1C");
            byte[] connected = Hex("13 0A 01 00 02 00 01 00 00 00 00 00 00 00 00 00 00 00 00 21");
            byte state;
            assert(F87ProWirelessCodec.TryParseConnectionNotification(connected, out state) &&
                state == 1, "notification state is byte6, as tested by the official watcher");
            byte[] bad = (byte[])connected.Clone();
            bad[1] = 0x8A;
            Rechecksum(bad);
            assert(!F87ProWirelessCodec.TryParseConnectionNotification(bad, out state),
                "negative notification commands are not accepted");
            bad = (byte[])connected.Clone();
            bad[19]++;
            assert(!F87ProWirelessCodec.TryParseConnectionNotification(bad, out state),
                "notification checksum is checked");

            ConnectionTransport waiting = new ConnectionTransport();
            byte[] disconnected = (byte[])connected.Clone();
            disconnected[6] = 0;
            Rechecksum(disconnected);
            waiting.Reports.Enqueue(disconnected);
            waiting.Reports.Enqueue(zeroStatus);
            waiting.Reports.Enqueue(disconnected);
            waiting.Reports.Enqueue(connected);
            F87ProWirelessConnectionObservation observation =
                new F87ProWirelessIdentityReader(waiting).ConnectAsync(
                    endpoint, TimeSpan.FromSeconds(1), CancellationToken.None)
                    .GetAwaiter().GetResult();
            assert(observation.ReceiverStatus == 0 && observation.ConnectionNotificationObserved,
                "zero status requires a later connection notification");
            assert(waiting.StatusQueries == 1 && waiting.IdentityQueries == 1 &&
                waiting.Reports.Count == 0,
                "unrelated notifications are consumed without repeated output");
            assert(waiting.IdentityTimeout < waiting.StatusTimeout &&
                waiting.IdentityTimeout < TimeSpan.FromMilliseconds(800),
                "status, notification and official settling interval share one deadline");
            assert(waiting.GateHeldDuringIdentity,
                "the entire connection observation keeps one device transaction lease");
            byte[] fingerprint = observation.Fingerprint;
            fingerprint[0] = 0;
            assert(observation.Fingerprint[0] == 3, "connection identity is immutable");

            foreach (byte readyStatus in new byte[] { 1, 2, 0xFF })
            {
                ConnectionTransport ready = new ConnectionTransport();
                byte[] reply = (byte[])zeroStatus.Clone();
                reply[5] = readyStatus;
                Rechecksum(reply);
                ready.Reports.Enqueue(reply);
                observation = new F87ProWirelessIdentityReader(ready).ConnectAsync(
                    endpoint, TimeSpan.FromSeconds(1), CancellationToken.None)
                    .GetAwaiter().GetResult();
                assert(observation.ReceiverStatus == readyStatus &&
                    !observation.ConnectionNotificationObserved && ready.IdentityQueries == 1,
                    "official nonzero branch proceeds without inventing a physical status name");
            }

            ConnectionTransport absent = new ConnectionTransport();
            absent.Reports.Enqueue(zeroStatus);
            bool rejected = false;
            try
            {
                new F87ProWirelessIdentityReader(absent).ConnectAsync(
                    endpoint, TimeSpan.FromSeconds(1), CancellationToken.None).GetAwaiter().GetResult();
            }
            catch (F87ProWirelessConnectionTimeoutException error)
            {
                rejected = error.Stage == F87ProWirelessConnectionStage.ConnectionNotification &&
                    error.ReceiverStatus == 0;
            }
            assert(rejected && absent.StatusQueries == 1 && absent.IdentityQueries == 0,
                "missing notification reports the blocked stage and never queries identity");

            ConnectionTransport malformed = new ConnectionTransport();
            bad = (byte[])zeroStatus.Clone();
            bad[19]++;
            malformed.Reports.Enqueue(bad);
            rejected = false;
            try
            {
                new F87ProWirelessIdentityReader(malformed).ConnectAsync(
                    endpoint, TimeSpan.FromSeconds(1), CancellationToken.None).GetAwaiter().GetResult();
            }
            catch (InvalidDataException) { rejected = true; }
            assert(rejected && malformed.IdentityQueries == 0,
                "malformed status cannot grant connection readiness");

            ConnectionTransport shortDeadline = new ConnectionTransport();
            shortDeadline.Reports.Enqueue(zeroStatus);
            shortDeadline.Reports.Enqueue(connected);
            rejected = false;
            try
            {
                new F87ProWirelessIdentityReader(shortDeadline).ConnectAsync(
                    endpoint, TimeSpan.FromMilliseconds(100), CancellationToken.None).GetAwaiter().GetResult();
            }
            catch (F87ProWirelessConnectionTimeoutException error)
            {
                rejected = error.Stage == F87ProWirelessConnectionStage.ConnectionSettling;
            }
            assert(rejected && shortDeadline.IdentityQueries == 0,
                "a deadline that cannot fit settling never starts identity I/O");

            using (CancellationTokenSource source = new CancellationTokenSource())
            {
                ConnectionTransport canceled = new ConnectionTransport { CancelAfterStatus = source };
                canceled.Reports.Enqueue(zeroStatus);
                rejected = false;
                try
                {
                    new F87ProWirelessIdentityReader(canceled).ConnectAsync(
                        endpoint, TimeSpan.FromSeconds(1), source.Token).GetAwaiter().GetResult();
                }
                catch (OperationCanceledException) { rejected = true; }
                assert(rejected && canceled.IdentityQueries == 0,
                    "cancellation while awaiting the notification stops without another output");
            }
            using (CancellationTokenSource source = new CancellationTokenSource())
            {
                source.Cancel();
                ConnectionTransport canceled = new ConnectionTransport();
                rejected = false;
                try
                {
                    new F87ProWirelessIdentityReader(canceled).ConnectAsync(
                        endpoint, TimeSpan.FromSeconds(1), source.Token).GetAwaiter().GetResult();
                }
                catch (OperationCanceledException) { rejected = true; }
                assert(rejected && canceled.StatusQueries == 0 && canceled.IdentityQueries == 0,
                    "pre-canceled connection sends nothing");
            }
            FakeTransport legacy = new FakeTransport { StatusReply = zeroStatus };
            rejected = false;
            try
            {
                new F87ProWirelessIdentityReader(legacy).ConnectAsync(
                    endpoint, TimeSpan.FromSeconds(1), CancellationToken.None).GetAwaiter().GetResult();
            }
            catch (NotSupportedException) { rejected = true; }
            assert(rejected && legacy.Calls == 1,
                "a transport without continuous input cannot bypass the notification stage");
            IdentityFiltersUnrelatedReports(assert, endpoint, connected);
        }

        private static void IdentityFiltersUnrelatedReports(
            Action<bool, string> assert, HidEndpoint endpoint, byte[] notification)
        {
            byte[] status = Hex("13 07 01 00 01 01 00 00 00 00 00 00 00 00 00 00 00 00 00 1D");
            byte[] identity = Hex("13 05 01 00 06 03 00 00 00 01 0B 00 00 00 00 00 00 00 00 2E");
            ConnectionTransport interleaved = new ConnectionTransport();
            interleaved.Reports.Enqueue(status);
            interleaved.IdentityReports.Enqueue(notification);
            interleaved.IdentityReports.Enqueue(status);
            interleaved.IdentityReports.Enqueue(identity);
            F87ProWirelessConnectionObservation observation =
                new F87ProWirelessIdentityReader(interleaved).ConnectAsync(
                    endpoint, TimeSpan.FromSeconds(1), CancellationToken.None)
                    .GetAwaiter().GetResult();
            assert(observation.Fingerprint[5] == 0x0B &&
                interleaved.IdentityQueries == 1 && interleaved.IdentityReports.Count == 0,
                "identity ignores other commands on one input stream without resending the query");

            foreach (int offset in new int[] { 1, 4, 19 })
            {
                ConnectionTransport invalid = new ConnectionTransport();
                invalid.Reports.Enqueue(status);
                byte[] bad = (byte[])identity.Clone();
                if (offset == 1) bad[1] = 0x85;
                else if (offset == 4) bad[4] = 5;
                else bad[offset]++;
                if (offset != 19) Rechecksum(bad);
                invalid.IdentityReports.Enqueue(bad);
                invalid.IdentityReports.Enqueue(identity);
                bool rejected = false;
                try
                {
                    new F87ProWirelessIdentityReader(invalid).ConnectAsync(
                        endpoint, TimeSpan.FromSeconds(1), CancellationToken.None)
                        .GetAwaiter().GetResult();
                }
                catch (InvalidDataException error)
                {
                    rejected = error.Message.Contains("status=0x01") &&
                        error.Message.Contains("header=13-");
                }
                assert(rejected && invalid.IdentityQueries == 1 &&
                    invalid.IdentityReports.Count == 1,
                    "matching negative or malformed identity stops before any later valid identity");
            }

            ConnectionTransport absent = new ConnectionTransport();
            absent.Reports.Enqueue(status);
            absent.IdentityReports.Enqueue(notification);
            bool timedOut = false;
            try
            {
                new F87ProWirelessIdentityReader(absent).ConnectAsync(
                    endpoint, TimeSpan.FromSeconds(1), CancellationToken.None)
                    .GetAwaiter().GetResult();
            }
            catch (F87ProWirelessConnectionTimeoutException error)
            {
                timedOut = error.Stage == F87ProWirelessConnectionStage.Identity &&
                    error.ReceiverStatus == 1;
            }
            assert(timedOut && absent.StatusQueries == 1 && absent.IdentityQueries == 1,
                "unrelated notifications cannot complete identity or trigger query retries");
        }

        private static void Rechecksum(byte[] frame)
        {
            int sum = 0;
            for (int i = 0; i < 19; i++) sum += frame[i];
            frame[19] = (byte)sum;
        }

        private sealed class FakeTransport : IHidTransport
        {
            public byte[] Reply;
            public byte[] StatusReply =
                Hex("13 07 01 00 01 01 00 00 00 00 00 00 00 00 00 00 00 00 00 1D");
            public int Calls;
            public bool Timeout;
            public Task<byte[]> ExchangeAsync(HidEndpoint endpoint, byte[] request,
                TimeSpan timeout, CancellationToken token)
            {
                Calls++;
                return Timeout ? Task.FromException<byte[]>(new TimeoutException()) :
                    Task.FromResult((byte[])(request[1] == 7 ? StatusReply : Reply).Clone());
            }
            public Task<IList<HidEndpoint>> EnumerateAsync(CancellationToken token) { throw new NotSupportedException(); }
            public Task SendAsync(HidEndpoint endpoint, byte[] request, TimeSpan timeout,
                CancellationToken token) { throw new NotSupportedException(); }
            public Task<IList<byte[]>> ExchangeManyAsync(HidEndpoint endpoint, byte[] request,
                int count, TimeSpan timeout, CancellationToken token) { throw new NotSupportedException(); }
        }

        private sealed class ConnectionTransport : IHidTransport, IFilteredHidTransport
        {
            internal readonly Queue<byte[]> Reports = new Queue<byte[]>();
            internal readonly Queue<byte[]> IdentityReports = new Queue<byte[]>();
            internal int StatusQueries;
            internal int IdentityQueries;
            internal TimeSpan StatusTimeout;
            internal TimeSpan IdentityTimeout;
            internal bool GateHeldDuringIdentity;
            internal CancellationTokenSource CancelAfterStatus;

            public Task<byte[]> ExchangeUntilAsync(HidEndpoint endpoint, byte[] request,
                Func<byte[], bool> acceptReport, TimeSpan timeout, CancellationToken token)
            {
                if (request[1] == 5)
                {
                    byte[] identity = ExchangeAsync(endpoint, request, timeout, token)
                        .GetAwaiter().GetResult();
                    if (IdentityReports.Count > 0)
                    {
                        while (IdentityReports.Count > 0)
                        {
                            token.ThrowIfCancellationRequested();
                            byte[] report = IdentityReports.Dequeue();
                            if (acceptReport(report)) return Task.FromResult(report);
                        }
                        return Task.FromException<byte[]>(new TimeoutException("No identity."));
                    }
                    if (!acceptReport(identity)) throw new InvalidDataException("Identity not accepted.");
                    return Task.FromResult(identity);
                }
                if (request[1] != 7) throw new InvalidDataException("Expected one status query.");
                StatusQueries++;
                StatusTimeout = timeout;
                while (Reports.Count > 0)
                {
                    token.ThrowIfCancellationRequested();
                    byte[] report = Reports.Dequeue();
                    if (acceptReport(report)) return Task.FromResult(report);
                    if (CancelAfterStatus != null) CancelAfterStatus.Cancel();
                }
                token.ThrowIfCancellationRequested();
                return Task.FromException<byte[]>(new TimeoutException("No notification."));
            }

            public Task<byte[]> ExchangeAsync(HidEndpoint endpoint, byte[] request,
                TimeSpan timeout, CancellationToken token)
            {
                token.ThrowIfCancellationRequested();
                if (request[1] != 5) throw new InvalidDataException("Unexpected output.");
                IdentityQueries++;
                IdentityTimeout = timeout;
                try
                {
                    using (DeviceTransactionGate.AcquireAsync(endpoint,
                        TimeSpan.FromMilliseconds(5), token).GetAwaiter().GetResult()) { }
                }
                catch (TimeoutException) { GateHeldDuringIdentity = true; }
                return Task.FromResult(Hex("13 05 01 00 06 03 00 00 00 01 0B 00 00 00 00 00 00 00 00 2E"));
            }

            public Task<IList<HidEndpoint>> EnumerateAsync(CancellationToken token) { throw new NotSupportedException(); }
            public Task SendAsync(HidEndpoint endpoint, byte[] request, TimeSpan timeout,
                CancellationToken token) { throw new NotSupportedException(); }
            public Task<IList<byte[]>> ExchangeManyAsync(HidEndpoint endpoint, byte[] request,
                int count, TimeSpan timeout, CancellationToken token) { throw new NotSupportedException(); }
        }
    }
}
