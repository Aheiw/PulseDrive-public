using System;
using PulseDrive.Core.Devices;
using PulseDrive.Core.Transport;
using PulseDrive.Windows;
using System.Threading;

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

                FreshBatteryValuesAreBounded();
                UnknownBatteryDoesNotInventAValue();
                StaleBatteryKeepsTheOriginalTimestamp();
                HidEndpointRejectsInvalidLengths();
                HidEndpointFormatsStableIdentity();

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
            var endpoints = enumerator.EnumerateAsync(CancellationToken.None).GetAwaiter().GetResult();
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
                    endpoint.StableIdentity,
                    endpoint.UsagePage,
                    endpoint.Usage,
                    endpoint.InputReportLength,
                    endpoint.OutputReportLength,
                    endpoint.FeatureReportLength);
            }

            Console.WriteLine("Target-vendor endpoints: {0}", matches);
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

        private static void HidEndpointFormatsStableIdentity()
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

            Equal("3554:FA09:FF02:0002", endpoint.StableIdentity, "endpoint identity is deterministic");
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

