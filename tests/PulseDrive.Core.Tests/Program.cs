using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using PulseDrive.Core.Devices.Aula;
using PulseDrive.Core.Devices;
using PulseDrive.Core.Protocols.Aula;
using PulseDrive.Core.Transport;
using PulseDrive.Windows;

namespace PulseDrive.Core.Tests
{
    internal static class Program
    {
        private static int _assertions;

        private static int Main()
        {
            try
            {
                if (Environment.CommandLine.IndexOf("--enumerate-hid", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    EnumerateTargetHardware();
                    return 0;
                }
                if (Environment.CommandLine.IndexOf("--read-f87-battery", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return ReadF87BatteryOnce();
                }

                FreshBatteryValuesAreBounded();
                UnknownBatteryDoesNotInventAValue();
                StaleBatteryKeepsTheOriginalTimestamp();
                HidEndpointRejectsInvalidLengths();
                HidEndpointFormatsDescriptorIdentity();
                WindowsEnumeratorHonorsPreCanceledToken();
                WindowsHidTransportRejectsInvalidExchangesBeforeOpeningHandles();
                F87BatteryReplyIsValidatedWithoutGuessingStatus();
                F87SettingsSnapshotRequiresTenConsistentFrames();
                F87BatteryReaderUsesOnlyTheObservedWirelessEndpoint();

                Console.WriteLine("PASS: {0} assertions", _assertions);
                return 0;
            }
            catch (Exception error)
            {
                Console.Error.WriteLine(error);
                return 1;
            }
        }

        private static void EnumerateTargetHardware()
        {
            WindowsHidEnumerator enumerator = new WindowsHidEnumerator();
            var endpoints = enumerator.EnumerateAsync(
                CancellationToken.None,
                delegate(string message) { Console.Error.WriteLine(message); })
                .GetAwaiter()
                .GetResult();
            int matches = 0;

            foreach (HidEndpoint endpoint in endpoints)
            {
                if (endpoint.VendorId != 0x3554 && endpoint.VendorId != 0x258A)
                {
                    continue;
                }

                matches++;
                Console.WriteLine(
                    "{0} page={1:X4} usage={2:X4} in={3} out={4} feature={5}",
                    endpoint.DescriptorIdentity,
                    endpoint.UsagePage,
                    endpoint.Usage,
                    endpoint.InputReportLength,
                    endpoint.OutputReportLength,
                    endpoint.FeatureReportLength);
            }

            Console.WriteLine("Target-vendor endpoints: {0}", matches);
        }

        private static int ReadF87BatteryOnce()
        {
            WindowsHidTransport transport = new WindowsHidTransport();
            var endpoints = transport.EnumerateAsync(CancellationToken.None)
                .GetAwaiter()
                .GetResult();
            List<HidEndpoint> candidates = new List<HidEndpoint>();
            foreach (HidEndpoint endpoint in endpoints)
            {
                if (endpoint.VendorId == 0x3554 &&
                    endpoint.ProductId == 0xFA09 &&
                    endpoint.UsagePage == 0xFF02 &&
                    endpoint.Usage == 0x0002 &&
                    endpoint.InputReportLength == 20 &&
                    endpoint.OutputReportLength == 20)
                {
                    candidates.Add(endpoint);
                }
            }

            if (candidates.Count != 1)
            {
                Console.Error.WriteLine(
                    "Read skipped: expected exactly one F87-compatible candidate interface, found {0}.",
                    candidates.Count);
                return 2;
            }

            BatteryObservation observation = new F87ProWirelessBatteryReader(transport)
                .ReadAsync(
                    candidates[0],
                    TimeSpan.FromMilliseconds(1800),
                    CancellationToken.None)
                .GetAwaiter()
                .GetResult();

            if (observation.Freshness != BatteryFreshness.Fresh)
            {
                Console.Error.WriteLine("Read completed without a valid battery value: {0}", observation.Detail);
                return 3;
            }

            Console.WriteLine(
                "Fresh battery: {0}%, charging={1}, observed={2:O}, detail={3}",
                observation.Percent.Value,
                observation.IsCharging.HasValue ? observation.IsCharging.Value.ToString() : "unknown",
                observation.ObservedAtUtc,
                observation.Detail);
            return 0;
        }

        private static void FreshBatteryValuesAreBounded()
        {
            DateTimeOffset now = new DateTimeOffset(2026, 12, 17, 0, 0, 0, TimeSpan.Zero);
            BatteryObservation zero = BatteryObservation.Fresh(DeviceFamily.DragonflyR1Se, 0, false, now);
            BatteryObservation full = BatteryObservation.Fresh(DeviceFamily.AulaF87Pro, 100, true, now);

            Equal(0, zero.Percent.Value, "zero percent is valid");
            Equal(100, full.Percent.Value, "one hundred percent is valid");
            True(full.IsCharging.Value, "charging state is retained");
            Throws<ArgumentOutOfRangeException>(
                delegate { BatteryObservation.Fresh(DeviceFamily.DragonflyR1Se, 101, null, now); },
                "out-of-range battery values are rejected");
        }

        private static void UnknownBatteryDoesNotInventAValue()
        {
            BatteryObservation unknown = BatteryObservation.Unknown(
                DeviceFamily.AulaF87Pro,
                DateTimeOffset.UtcNow,
                "No valid response");

            True(!unknown.Percent.HasValue, "unknown is distinct from zero");
            Equal(BatteryFreshness.Unknown, unknown.Freshness, "unknown freshness is explicit");
        }

        private static void StaleBatteryKeepsTheOriginalTimestamp()
        {
            DateTimeOffset measured = new DateTimeOffset(2026, 12, 16, 12, 30, 0, TimeSpan.Zero);
            BatteryObservation stale = BatteryObservation.Stale(
                DeviceFamily.DragonflyR1Se,
                42,
                null,
                measured,
                "Timed out");

            Equal(42, stale.Percent.Value, "last known percentage is retained");
            Equal(measured, stale.ObservedAtUtc, "a stale read does not look newly measured");
            Equal(BatteryFreshness.Stale, stale.Freshness, "staleness is explicit");
        }

        private static void HidEndpointRejectsInvalidLengths()
        {
            Throws<ArgumentOutOfRangeException>(
                delegate
                {
                    new HidEndpoint(@"\\?\hid#test", 1, 2, 3, 4, -1, 1, 0);
                },
                "negative report lengths are rejected");
        }

        private static void HidEndpointFormatsDescriptorIdentity()
        {
            HidEndpoint endpoint = new HidEndpoint(
                @"\\?\hid#sample",
                0x3554,
                0xFA09,
                0xFF02,
                0x0002,
                20,
                20,
                0);

            Equal(
                "3554:FA09:FF02:0002",
                endpoint.DescriptorIdentity,
                "descriptor identity is deterministic");
        }

        private static void WindowsEnumeratorHonorsPreCanceledToken()
        {
            CancellationTokenSource source = new CancellationTokenSource();
            source.Cancel();

            Throws<OperationCanceledException>(
                delegate
                {
                    new WindowsHidEnumerator()
                        .EnumerateAsync(source.Token)
                        .GetAwaiter()
                        .GetResult();
                },
                "pre-canceled enumeration does not start");
            source.Dispose();
        }

        private static void WindowsHidTransportRejectsInvalidExchangesBeforeOpeningHandles()
        {
            WindowsHidTransport transport = new WindowsHidTransport();
            HidEndpoint endpoint = new HidEndpoint(
                @"\\?\hid#test",
                0x3554,
                0xFA09,
                0xFF02,
                0x0002,
                20,
                20,
                0);

            Throws<ArgumentException>(
                delegate
                {
                    transport.ExchangeAsync(
                        endpoint,
                        new byte[19],
                        TimeSpan.FromSeconds(1),
                        CancellationToken.None);
                },
                "wrong output report length is rejected before opening the device");

            Throws<ArgumentOutOfRangeException>(
                delegate
                {
                    transport.ExchangeAsync(
                        endpoint,
                        new byte[20],
                        TimeSpan.Zero,
                        CancellationToken.None);
                },
                "non-positive HID exchange timeout is rejected");

            CancellationTokenSource canceled = new CancellationTokenSource();
            canceled.Cancel();
            Throws<OperationCanceledException>(
                delegate
                {
                    transport.ExchangeAsync(
                            endpoint,
                            new byte[20],
                            TimeSpan.FromSeconds(1),
                            canceled.Token)
                        .GetAwaiter()
                        .GetResult();
                },
                "canceled exchange does not open the device");
            canceled.Dispose();
        }

        private static void F87BatteryReplyIsValidatedWithoutGuessingStatus()
        {
            byte[] query = F87ProWirelessCodec.CreateBatteryQuery();
            Equal(20, query.Length, "keyboard query uses a twenty-byte report");
            Equal((byte)0x13, query[0], "keyboard query prefix byte zero");
            Equal((byte)0x4A, query[1], "keyboard battery query command");
            Equal((byte)0x5D, query[19], "keyboard query checksum");

            byte[] response = new byte[20];
            response[0] = 0x13;
            response[1] = 0x4A;
            response[2] = 0x01;
            response[5] = 100;
            response[6] = 0x11;
            SetKeyboardChecksum(response);

            BatteryReply reply;
            True(
                F87ProWirelessCodec.TryParseBatteryReply(response, out reply),
                "valid keyboard battery reply is accepted");
            Equal(100, reply.Percent, "keyboard battery percentage is parsed");
            Equal((byte)0x11, reply.RawStatusCode, "unverified status code is preserved");
            True(!reply.IsCharging.HasValue, "unverified status does not imply charging");
            True(!reply.ResponseFlag, "response header flag is retained as raw metadata");

            response[1] |= 0x80;
            SetKeyboardChecksum(response);
            True(
                F87ProWirelessCodec.TryParseBatteryReply(response, out reply),
                "reply with the observed header flag remains valid");
            True(reply.ResponseFlag, "header flag is exposed without assigning meaning");

            response[5] = 101;
            SetKeyboardChecksum(response);
            True(
                !F87ProWirelessCodec.TryParseBatteryReply(response, out reply),
                "out-of-range keyboard battery values are rejected");

            response[5] = 50;
            response[6] = 0x12;
            SetKeyboardChecksum(response);
            True(
                F87ProWirelessCodec.TryParseBatteryReply(response, out reply),
                "uninterpreted keyboard status codes do not invalidate the battery reading");
            Equal((byte)0x12, reply.RawStatusCode, "uninterpreted keyboard status is preserved");

            response[6] = 0x10;
            SetKeyboardChecksum(response);
            True(
                F87ProWirelessCodec.TryParseBatteryReply(response, out reply),
                "observed charging reply is accepted");
            True(reply.IsCharging == true, "observed 0x10 status is identified as charging");

            response[6] = 0x10;
            SetKeyboardChecksum(response);
            response[19] ^= 0x01;
            True(
                !F87ProWirelessCodec.TryParseBatteryReply(response, out reply),
                "corrupted keyboard checksum is rejected");
            True(
                !F87ProWirelessCodec.TryParseBatteryReply(new byte[3], out reply),
                "truncated keyboard response is rejected");
        }

        private static void F87SettingsSnapshotRequiresTenConsistentFrames()
        {
            byte[] query = F87ProWirelessCodec.CreateSettingsSnapshotQuery();
            Equal(20, query.Length, "settings snapshot query is twenty bytes");
            Equal((byte)0x01, query[2], "settings snapshot query command field");
            Equal((byte)0x58, query[19], "settings snapshot query checksum");

            List<byte[]> frames = CreateSettingsFrames();
            byte[] snapshot;
            True(
                F87ProWirelessCodec.TryAssembleSettingsSnapshot(frames, out snapshot),
                "ten valid settings frames assemble");
            Equal(150, snapshot.Length, "snapshot contains ten fifteen-byte payloads");
            Equal((byte)0, snapshot[0], "snapshot starts with frame zero payload");
            Equal((byte)149, snapshot[149], "snapshot ends with frame nine payload");

            List<byte[]> withDuplicate = CreateSettingsFrames();
            withDuplicate.Add((byte[])withDuplicate[0].Clone());
            True(
                F87ProWirelessCodec.TryAssembleSettingsSnapshot(withDuplicate, out snapshot),
                "identical duplicate settings frame is ignored");

            List<byte[]> missing = CreateSettingsFrames();
            missing.RemoveAt(4);
            True(
                !F87ProWirelessCodec.TryAssembleSettingsSnapshot(missing, out snapshot),
                "incomplete settings snapshot is rejected");
            True(snapshot == null, "failed assembly returns no partial snapshot");

            List<byte[]> badChecksum = CreateSettingsFrames();
            badChecksum[2][19] ^= 0x01;
            True(
                !F87ProWirelessCodec.TryAssembleSettingsSnapshot(badChecksum, out snapshot),
                "invalid settings frame checksum is rejected");

            List<byte[]> invalidIndex = CreateSettingsFrames();
            invalidIndex[0][3] = 10;
            SetKeyboardChecksum(invalidIndex[0]);
            True(
                !F87ProWirelessCodec.TryAssembleSettingsSnapshot(invalidIndex, out snapshot),
                "out-of-range settings frame index is rejected");

            List<byte[]> conflictingDuplicate = CreateSettingsFrames();
            byte[] conflict = (byte[])conflictingDuplicate[0].Clone();
            conflict[4] ^= 0x01;
            SetKeyboardChecksum(conflict);
            conflictingDuplicate.Add(conflict);
            True(
                !F87ProWirelessCodec.TryAssembleSettingsSnapshot(conflictingDuplicate, out snapshot),
                "conflicting duplicate settings frame is rejected");

            List<byte[]> truncated = CreateSettingsFrames();
            truncated[1] = new byte[4];
            True(
                !F87ProWirelessCodec.TryAssembleSettingsSnapshot(truncated, out snapshot),
                "truncated settings frame is rejected");
        }

        private static void F87BatteryReaderUsesOnlyTheObservedWirelessEndpoint()
        {
            FakeHidTransport transport = new FakeHidTransport();
            transport.Response = new byte[20];
            transport.Response[0] = 0x13;
            transport.Response[1] = 0x4A;
            transport.Response[2] = 0x01;
            transport.Response[5] = 73;
            transport.Response[6] = 0x12;
            SetKeyboardChecksum(transport.Response);

            HidEndpoint candidate = new HidEndpoint(
                @"\\?\hid#candidate",
                0x3554,
                0xFA09,
                0xFF02,
                0x0002,
                20,
                20,
                0);
            F87ProWirelessBatteryReader reader = new F87ProWirelessBatteryReader(transport);
            BatteryObservation observation = reader.ReadAsync(
                candidate,
                TimeSpan.FromSeconds(1),
                CancellationToken.None).GetAwaiter().GetResult();

            Equal(BatteryFreshness.Fresh, observation.Freshness, "valid wireless reply becomes fresh observation");
            Equal(73, observation.Percent.Value, "wireless battery percentage reaches the domain model");
            True(!observation.IsCharging.HasValue, "unverified status is not mapped to charging");
            True(observation.Detail.IndexOf("0x12", StringComparison.Ordinal) >= 0, "raw status is retained for diagnosis");
            Equal(1, transport.ExchangeCount, "candidate endpoint is queried once");
            True(
                transport.LastRequest.Length == 20 &&
                transport.LastRequest[0] == 0x13 &&
                transport.LastRequest[1] == 0x4A,
                "reader sends only the observed battery query");

            transport.Response[6] = 0x10;
            SetKeyboardChecksum(transport.Response);
            BatteryObservation charging = reader.ReadAsync(
                candidate,
                TimeSpan.FromSeconds(1),
                CancellationToken.None).GetAwaiter().GetResult();
            True(charging.IsCharging == true, "observed charging status reaches the domain model");

            HidEndpoint wrongCollection = new HidEndpoint(
                @"\\?\hid#other",
                0x3554,
                0xFA09,
                0xFF04,
                0x0002,
                0,
                0,
                8);
            BatteryObservation rejected = reader.ReadAsync(
                wrongCollection,
                TimeSpan.FromSeconds(1),
                CancellationToken.None).GetAwaiter().GetResult();
            Equal(BatteryFreshness.Unknown, rejected.Freshness, "unverified collection is rejected");
            Equal(2, transport.ExchangeCount, "rejected collection sends no request");

            transport.Exception = new TimeoutException("simulated timeout");
            BatteryObservation timedOut = reader.ReadAsync(
                candidate,
                TimeSpan.FromMilliseconds(1),
                CancellationToken.None).GetAwaiter().GetResult();
            Equal(BatteryFreshness.Unknown, timedOut.Freshness, "timeout remains an unknown reading");

            transport.Exception = new Win32Exception(5, "access denied");
            BatteryObservation denied = reader.ReadAsync(
                candidate,
                TimeSpan.FromMilliseconds(1),
                CancellationToken.None).GetAwaiter().GetResult();
            Equal(BatteryFreshness.Unknown, denied.Freshness, "Windows access errors remain unknown readings");
            True(
                denied.Detail.IndexOf("access denied", StringComparison.OrdinalIgnoreCase) >= 0,
                "Windows access error detail is retained");

            transport.Exception = new OperationCanceledException("simulated cancellation");
            Throws<OperationCanceledException>(
                delegate
                {
                    reader.ReadAsync(
                        candidate,
                        TimeSpan.FromMilliseconds(1),
                        CancellationToken.None).GetAwaiter().GetResult();
                },
                "caller cancellation is not converted into an unknown reading");
            transport.Exception = null;
            CancellationTokenSource canceledSource = new CancellationTokenSource();
            canceledSource.Cancel();
            Throws<OperationCanceledException>(
                delegate
                {
                    reader.ReadAsync(candidate, TimeSpan.FromSeconds(1), canceledSource.Token)
                        .GetAwaiter()
                        .GetResult();
                },
                "pre-canceled requests do not reach the transport");
            canceledSource.Dispose();
            Throws<ArgumentOutOfRangeException>(
                delegate
                {
                    reader.ReadAsync(candidate, TimeSpan.Zero, CancellationToken.None)
                        .GetAwaiter()
                        .GetResult();
                },
                "non-positive query timeouts are rejected");
        }

        private sealed class FakeHidTransport : IHidTransport
        {
            public byte[] Response;
            public Exception Exception;
            public byte[] LastRequest;
            public int ExchangeCount;

            public Task<IList<HidEndpoint>> EnumerateAsync(CancellationToken cancellationToken)
            {
                throw new NotSupportedException();
            }

            public Task<byte[]> ExchangeAsync(
                HidEndpoint endpoint,
                byte[] request,
                TimeSpan timeout,
                CancellationToken cancellationToken)
            {
                ExchangeCount++;
                LastRequest = (byte[])request.Clone();
                if (Exception != null)
                {
                    return Task.FromException<byte[]>(Exception);
                }

                return Task.FromResult((byte[])Response.Clone());
            }
        }

        private static List<byte[]> CreateSettingsFrames()
        {
            List<byte[]> frames = new List<byte[]>();
            for (int frameIndex = 9; frameIndex >= 0; frameIndex--)
            {
                byte[] frame = new byte[20];
                frame[0] = 0x13;
                frame[1] = 0x44;
                frame[2] = 0x0A;
                frame[3] = (byte)frameIndex;
                for (int payloadIndex = 0; payloadIndex < 15; payloadIndex++)
                {
                    frame[4 + payloadIndex] = (byte)(frameIndex * 15 + payloadIndex);
                }
                SetKeyboardChecksum(frame);
                frames.Add(frame);
            }
            return frames;
        }

        private static void SetKeyboardChecksum(byte[] report)
        {
            int sum = 0;
            for (int index = 0; index < 19; index++)
            {
                sum += report[index];
            }
            report[19] = (byte)sum;
        }

        private static void True(bool condition, string message)
        {
            _assertions++;
            if (!condition)
            {
                throw new InvalidOperationException("Assertion failed: " + message);
            }
        }

        private static void Equal<T>(T expected, T actual, string message)
        {
            _assertions++;
            if (!Object.Equals(expected, actual))
            {
                throw new InvalidOperationException(
                    "Assertion failed: " + message + "; expected " + expected + ", actual " + actual);
            }
        }

        private static void Throws<TException>(Action action, string message)
            where TException : Exception
        {
            _assertions++;
            try
            {
                action();
            }
            catch (TException)
            {
                return;
            }
            throw new InvalidOperationException("Assertion failed: " + message);
        }
    }
}

