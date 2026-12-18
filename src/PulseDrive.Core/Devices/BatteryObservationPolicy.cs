using System;

namespace PulseDrive.Core.Devices
{
    public static class BatteryObservationPolicy
    {
        public static BatteryObservation PreserveLastKnownForEndpoint(
            BatteryObservation previous,
            string previousEndpointPath,
            string requestedEndpointPath,
            BatteryObservation latest)
        {
            if (latest == null ||
                latest.Freshness != BatteryFreshness.Unknown ||
                previous == null ||
                !previous.Percent.HasValue ||
                previous.Device != latest.Device ||
                (previous.Freshness != BatteryFreshness.Fresh &&
                 previous.Freshness != BatteryFreshness.Stale) ||
                String.IsNullOrWhiteSpace(previousEndpointPath) ||
                String.IsNullOrWhiteSpace(requestedEndpointPath) ||
                !String.Equals(
                    previousEndpointPath,
                    requestedEndpointPath,
                    StringComparison.OrdinalIgnoreCase))
            {
                return latest;
            }

            return BatteryObservation.Stale(
                previous.Device,
                previous.Percent.Value,
                previous.IsCharging,
                previous.ObservedAtUtc,
                latest.Detail);
        }
    }
}
