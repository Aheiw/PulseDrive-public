using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using PulseDrive.Core.Devices.Atk;
using PulseDrive.Core.Protocols.Atk;
using PulseDrive.Core.Transport;

namespace PulseDrive.Core.Tests
{
    internal static class AtkMouseButtonTests
    {
        // index-BE5kncBT.js SHA256 B52C43DA2A40FB022C3EA39C3B0B71104538CA64668D779D09410213CADC902E:
        // MouseButton at UTF-16 offset 1178037; the first block is Address.key0=0x60.
        private static readonly byte[] ReadFixture =
        {
            0x08, 0x08, 0, 0, 0x60, 8, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0xDD
        };
        private static readonly byte[] ResponseFixture =
        {
            0x08, 0x08, 0, 0, 0x60, 8, 1, 1, 0, 0x53, 1, 2, 0, 0x52, 0, 0, 0x33
        };

        internal static void Run(Action<bool, string> assert)
        {
            assert(Equal(DragonflyR1SeMouseButtonCodec.CreateReadRequest(0x60), ReadFixture),
                "Button read matches the independent official envelope fixture.");
            IList<DragonflyR1SeMouseButtonRecord> records;
            byte rawStatus;
            assert(DragonflyR1SeMouseButtonCodec.TryParseReadResponse(
                    ResponseFixture, 0x60, out records, out rawStatus) &&
                records.Count == 2 && records[0].KeyClass == 1 && records[0].Value1 == 1 &&
                records[1].Value1 == 2 && rawStatus == 0,
                "Fixed official button records decode without a codec-generated response.");

            byte[] unknown = { 1, 1, 0, 0x53, 0xEE, 0x12, 0x34, 0x21 };
            assert(DragonflyR1SeMouseButtonCodec.TryParseBlock(unknown, out records) &&
                !records[1].HasKnownClass && records[1].KeyClass == 0xEE,
                "Unknown button classes remain raw records.");
            byte[] merged = DragonflyR1SeMouseButtonCodec.MergeRecord(
                unknown, 0, DragonflyR1SeMouseButtonCodec.CreateDpiAction(2));
            assert(Equal(merged, new byte[] { 2, 2, 0, 0x51, 0xEE, 0x12, 0x34, 0x21 }) &&
                Equal(unknown, new byte[] { 1, 1, 0, 0x53, 0xEE, 0x12, 0x34, 0x21 }),
                "A single button edit preserves the other record and the immutable baseline.");
            assert(Equal(DragonflyR1SeMouseButtonCodec.CreateMacroReference(2, 0xFD).CopyRawBytes(),
                new byte[] { 6, 2, 0xFD, 0x50 }),
                "Macro binding preserves the official class, slot and raw repeat code.");
            assert(Equal(DragonflyR1SeMouseButtonCodec.CreateWheelAction(2).CopyRawBytes(),
                new byte[] { 0x0B, 2, 0, 0x48 }),
                "Wheel action uses official class 0B and its record checksum.");
            byte[] defensive = records[1].CopyRawBytes();
            defensive[0] = 0;
            assert(records[1].KeyClass == 0xEE, "Button raw records expose defensive copies.");
            Throws<ArgumentOutOfRangeException>(delegate
            {
                DragonflyR1SeMouseButtonCodec.CreateReadRequest(0x64);
            }, assert, "Reads are restricted to the three official getter blocks.");
            Throws<ArgumentOutOfRangeException>(delegate
            {
                DragonflyR1SeMouseButtonCodec.CreateMacroReference(7, 0);
            }, assert, "Offline macro bindings do not infer setter-only slots.");

            foreach (int field in new[] { 0, 1, 3, 4, 5, 9 })
            {
                byte[] invalid = (byte[])ResponseFixture.Clone();
                invalid[field]++;
                Checksum(invalid);
                assert(!DragonflyR1SeMouseButtonCodec.TryParseReadResponse(
                    invalid, 0x60, out records, out rawStatus),
                    "A valid total checksum cannot hide a wrong header or record checksum.");
            }
            byte[] invalidChecksum = (byte[])ResponseFixture.Clone();
            invalidChecksum[16] ^= 1;
            assert(!DragonflyR1SeMouseButtonCodec.TryParseReadResponse(
                invalidChecksum, 0x60, out records, out rawStatus),
                "Button parser rejects a corrupted total checksum.");
            assert(!DragonflyR1SeMouseButtonCodec.TryParseReadResponse(
                new byte[16], 0x60, out records, out rawStatus),
                "Button parser rejects truncated input.");
            byte[] unknownStatus = (byte[])ResponseFixture.Clone();
            unknownStatus[2] = 0x7F;
            Checksum(unknownStatus);
            assert(DragonflyR1SeMouseButtonCodec.TryParseReadResponse(
                unknownStatus, 0x60, out records, out rawStatus) && rawStatus == 0x7F,
                "Button observations retain status codes without declaring ACK success.");

            FakeTransport transport = new FakeTransport();
            DragonflyR1SeMouseButtonSnapshot snapshot = new DragonflyR1SeMouseButtonReader(transport)
                .ReadAsync(Endpoint(0xF58F), TimeSpan.FromSeconds(3), CancellationToken.None)
                .GetAwaiter().GetResult();
            assert(snapshot.Records.Count == 6 && snapshot.RawStatusCodes.Count == 3 &&
                transport.Addresses.Count == 3 && transport.Addresses[0] == 0x60 &&
                transport.Addresses[1] == 0x68 && transport.Addresses[2] == 0x70 &&
                transport.Exchanges == 4,
                "Button reader queries identity then exactly three official blocks.");
            assert(snapshot.Identity.Model == DragonflyR1SeModel.R1Se,
                "Button snapshots retain the matched official identity.");

            transport = new FakeTransport();
            Throws<ArgumentException>(delegate
            {
                new DragonflyR1SeMouseButtonReader(transport).ReadAsync(
                    Endpoint(0xF58E), TimeSpan.FromSeconds(1), CancellationToken.None)
                    .GetAwaiter().GetResult();
            }, assert, "Unconfirmed receiver button reads reject before HID.");
            assert(transport.Exchanges == 0, "A receiver rejection sends no HID request.");
            transport = new FakeTransport { UnknownIdentity = true };
            Throws<InvalidDataException>(delegate
            {
                new DragonflyR1SeMouseButtonReader(transport).ReadAsync(
                    Endpoint(0xF58F), TimeSpan.FromSeconds(1), CancellationToken.None)
                    .GetAwaiter().GetResult();
            }, assert, "Unknown identities stop before reading button configuration.");
            assert(transport.Exchanges == 1, "An unknown identity causes no EEPROM reads.");
            transport = new FakeTransport { CorruptButtonResponse = true };
            Throws<InvalidDataException>(delegate
            {
                new DragonflyR1SeMouseButtonReader(transport).ReadAsync(
                    Endpoint(0xF58F), TimeSpan.FromSeconds(1), CancellationToken.None)
                    .GetAwaiter().GetResult();
            }, assert, "An invalid first button block aborts the transaction.");
            assert(transport.Exchanges == 2, "Button read failure is not retried and reads no later block.");
            transport = new FakeTransport { IdentityTimeout = true };
            Throws<TimeoutException>(delegate
            {
                new DragonflyR1SeMouseButtonReader(transport).ReadAsync(
                    Endpoint(0xF58F), TimeSpan.FromSeconds(1), CancellationToken.None)
                    .GetAwaiter().GetResult();
            }, assert, "An identity timeout stops the button transaction.");
            assert(transport.Exchanges == 1, "Identity timeout sends no EEPROM query.");
            using (CancellationTokenSource cancellation = new CancellationTokenSource())
            {
                transport = new FakeTransport { CancelAfterIdentity = cancellation };
                Throws<OperationCanceledException>(delegate
                {
                    new DragonflyR1SeMouseButtonReader(transport).ReadAsync(
                        Endpoint(0xF58F), TimeSpan.FromSeconds(1), cancellation.Token)
                        .GetAwaiter().GetResult();
                }, assert, "Cancellation between identity and buttons stops the read.");
                assert(transport.Exchanges == 1, "Canceled button reads send no follow-up frame.");
            }
        }

        private static HidEndpoint Endpoint(ushort pid)
        {
            return new HidEndpoint("atk-button-test", 0x3554, pid, 0xFF02, 2, 17, 17, 0);
        }

        private static bool Equal(byte[] left, byte[] right)
        {
            return BitConverter.ToString(left) == BitConverter.ToString(right);
        }

        private static void Checksum(byte[] frame)
        {
            int sum = 0;
            for (int index = 0; index < 16; index++) sum += frame[index];
            frame[16] = unchecked((byte)(0x55 - sum));
        }

        private static void Throws<T>(Action action, Action<bool, string> assert, string message) where T : Exception
        {
            bool rejected = false;
            try { action(); }
            catch (T) { rejected = true; }
            assert(rejected, message);
        }

        private sealed class FakeTransport : IHidTransport
        {
            internal int Exchanges;
            internal bool UnknownIdentity;
            internal bool CorruptButtonResponse;
            internal bool IdentityTimeout;
            internal CancellationTokenSource CancelAfterIdentity;
            internal readonly List<int> Addresses = new List<int>();

            public Task<byte[]> ExchangeAsync(
                HidEndpoint endpoint, byte[] request, TimeSpan timeout, CancellationToken cancellationToken)
            {
                Exchanges++;
                if (request[1] == 0x10)
                {
                    if (IdentityTimeout) throw new TimeoutException("Synthetic identity timeout.");
                    byte[] identity = { 8, 0x10, 0, 0, 0, 0, 2, 0x1D, 0, 0, 0, 0, 0, 0, 0, 0, 0x1E };
                    if (UnknownIdentity)
                    {
                        identity[6] = 0xFF;
                        Checksum(identity);
                    }
                    if (CancelAfterIdentity != null) CancelAfterIdentity.Cancel();
                    return Task.FromResult(identity);
                }
                if (request[1] != 0x08) throw new InvalidDataException("Button reader attempted a write.");
                Addresses.Add(request[4]);
                byte[] response = (byte[])ResponseFixture.Clone();
                response[4] = request[4];
                Checksum(response);
                if (CorruptButtonResponse) response[16] ^= 1;
                return Task.FromResult(response);
            }

            public Task<IList<HidEndpoint>> EnumerateAsync(CancellationToken cancellationToken)
            { throw new NotSupportedException(); }
            public Task SendAsync(HidEndpoint endpoint, byte[] request, TimeSpan timeout, CancellationToken cancellationToken)
            { throw new NotSupportedException(); }
            public Task<IList<byte[]>> ExchangeManyAsync(
                HidEndpoint endpoint, byte[] request, int count, TimeSpan timeout, CancellationToken cancellationToken)
            { throw new NotSupportedException(); }
        }
    }
}
