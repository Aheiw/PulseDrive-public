using System;
using PulseDrive.Core.Devices;

namespace PulseDrive.Core.Tests
{
    internal static class BatteryObservationPolicyTests
    {
        public static void Run(Action<bool, string> assert)
        {
            if (assert == null)
            {
                throw new ArgumentNullException("assert");
            }

            SameEndpointFailurePreservesPreviousValue(assert);
            DifferentEndpointFailureDoesNotReusePreviousValue(assert);
            EndpointPathComparisonIsCaseInsensitive(assert);
            UnknownWithoutHistoryRemainsUnknown(assert);
            DifferentDeviceFamilyDoesNotReusePreviousValue(assert);
        }

        private static void SameEndpointFailurePreservesPreviousValue(
            Action<bool, string> assert)
        {
            DateTimeOffset observedAt = new DateTimeOffset(
                2026, 12, 18, 1, 0, 0, TimeSpan.Zero);
            BatteryObservation previous = BatteryObservation.Fresh(
                DeviceFamily.DragonflyR1Se,
                74,
                true,
                observedAt);
            BatteryObservation latest = BatteryObservation.Unknown(
                DeviceFamily.DragonflyR1Se,
                observedAt.AddMinutes(1),
                "TimeoutException");

            BatteryObservation result =
                BatteryObservationPolicy.PreserveLastKnownForEndpoint(
                    previous,
                    @"\\?\hid#atk-r1se",
                    @"\\?\hid#atk-r1se",
                    latest);

            assert(result.Freshness == BatteryFreshness.Stale &&
                   result.Percent == 74 &&
                   result.IsCharging == true &&
                   result.ObservedAtUtc == observedAt &&
                   result.Detail == latest.Detail,
                "same-endpoint failures retain the last value as stale");
        }

        private static void DifferentEndpointFailureDoesNotReusePreviousValue(
            Action<bool, string> assert)
        {
            DateTimeOffset observedAt = new DateTimeOffset(
                2026, 12, 18, 1, 0, 0, TimeSpan.Zero);
            BatteryObservation previous = BatteryObservation.Stale(
                DeviceFamily.DragonflyR1Se,
                74,
                true,
                observedAt,
                "previous endpoint disappeared");
            BatteryObservation latest = BatteryObservation.Unknown(
                DeviceFamily.DragonflyR1Se,
                observedAt.AddMinutes(1),
                "TimeoutException");

            BatteryObservation result =
                BatteryObservationPolicy.PreserveLastKnownForEndpoint(
                    previous,
                    @"\\?\hid#atk-endpoint-a",
                    @"\\?\hid#atk-endpoint-b",
                    latest);

            assert(result.Freshness == BatteryFreshness.Unknown &&
                   !result.Percent.HasValue &&
                   !result.IsCharging.HasValue &&
                   result.ObservedAtUtc == latest.ObservedAtUtc &&
                   result.Detail == latest.Detail,
                "different-endpoint failures do not inherit battery values");
        }

        private static void EndpointPathComparisonIsCaseInsensitive(
            Action<bool, string> assert)
        {
            DateTimeOffset observedAt = new DateTimeOffset(
                2026, 12, 18, 1, 0, 0, TimeSpan.Zero);
            BatteryObservation previous = BatteryObservation.Fresh(
                DeviceFamily.AulaF87Pro,
                63,
                false,
                observedAt);
            BatteryObservation latest = BatteryObservation.Unknown(
                DeviceFamily.AulaF87Pro,
                observedAt.AddMinutes(1),
                "TimeoutException");

            BatteryObservation result =
                BatteryObservationPolicy.PreserveLastKnownForEndpoint(
                    previous,
                    @"\\?\HID#VID_3554&PID_FA09",
                    @"\\?\hid#vid_3554&pid_fa09",
                    latest);

            assert(result.Freshness == BatteryFreshness.Stale &&
                   result.Percent == 63 &&
                   result.IsCharging == false,
                "endpoint paths compare case-insensitively");
        }

        private static void UnknownWithoutHistoryRemainsUnknown(
            Action<bool, string> assert)
        {
            BatteryObservation latest = BatteryObservation.Unknown(
                DeviceFamily.DragonflyR1Se,
                new DateTimeOffset(2026, 12, 18, 1, 1, 0, TimeSpan.Zero),
                "TimeoutException");

            BatteryObservation result =
                BatteryObservationPolicy.PreserveLastKnownForEndpoint(
                    null,
                    null,
                    @"\\?\hid#atk-r1se",
                    latest);

            assert(Object.ReferenceEquals(result, latest) &&
                   result.Freshness == BatteryFreshness.Unknown &&
                   !result.Percent.HasValue,
                "an unknown observation without history stays unknown");
        }

        private static void DifferentDeviceFamilyDoesNotReusePreviousValue(
            Action<bool, string> assert)
        {
            DateTimeOffset observedAt = new DateTimeOffset(
                2026, 12, 18, 1, 0, 0, TimeSpan.Zero);
            BatteryObservation previous = BatteryObservation.Fresh(
                DeviceFamily.DragonflyR1Se,
                74,
                true,
                observedAt);
            BatteryObservation latest = BatteryObservation.Unknown(
                DeviceFamily.AulaF87Pro,
                observedAt.AddMinutes(1),
                "TimeoutException");

            BatteryObservation result =
                BatteryObservationPolicy.PreserveLastKnownForEndpoint(
                    previous,
                    @"\\?\hid#shared-path",
                    @"\\?\hid#shared-path",
                    latest);

            assert(result.Freshness == BatteryFreshness.Unknown &&
                   result.Device == DeviceFamily.AulaF87Pro &&
                   !result.Percent.HasValue,
                "battery values never cross device families");
        }
    }
}
