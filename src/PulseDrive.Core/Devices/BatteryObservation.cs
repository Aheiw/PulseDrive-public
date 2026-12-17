using System;

namespace PulseDrive.Core.Devices
{
    public enum BatteryFreshness
    {
        Unknown,
        Fresh,
        Stale
    }

    public sealed class BatteryObservation
    {
        private BatteryObservation(
            DeviceFamily device,
            BatteryFreshness freshness,
            int? percent,
            bool? isCharging,
            DateTimeOffset observedAtUtc,
            string detail)
        {
            if (freshness == BatteryFreshness.Fresh &&
                (!percent.HasValue || percent.Value < 0 || percent.Value > 100))
            {
                throw new ArgumentOutOfRangeException("percent", "Fresh battery values must be in [0, 100].");
            }

            if (freshness == BatteryFreshness.Unknown && percent.HasValue)
            {
                throw new ArgumentException("Unknown battery observations cannot contain a percentage.", "percent");
            }

            Device = device;
            Freshness = freshness;
            Percent = percent;
            IsCharging = isCharging;
            ObservedAtUtc = observedAtUtc.ToUniversalTime();
            Detail = detail ?? String.Empty;
        }

        public DeviceFamily Device { get; private set; }
        public BatteryFreshness Freshness { get; private set; }
        public int? Percent { get; private set; }
        public bool? IsCharging { get; private set; }
        public DateTimeOffset ObservedAtUtc { get; private set; }
        public string Detail { get; private set; }

        public static BatteryObservation Fresh(
            DeviceFamily device,
            int percent,
            bool? isCharging,
            DateTimeOffset observedAtUtc)
        {
            return Fresh(device, percent, isCharging, observedAtUtc, String.Empty);
        }

        public static BatteryObservation Fresh(
            DeviceFamily device,
            int percent,
            bool? isCharging,
            DateTimeOffset observedAtUtc,
            string detail)
        {
            return new BatteryObservation(
                device,
                BatteryFreshness.Fresh,
                percent,
                isCharging,
                observedAtUtc,
                detail);
        }

        public static BatteryObservation Stale(
            DeviceFamily device,
            int lastKnownPercent,
            bool? lastKnownCharging,
            DateTimeOffset lastObservedAtUtc,
            string detail)
        {
            if (lastKnownPercent < 0 || lastKnownPercent > 100)
            {
                throw new ArgumentOutOfRangeException("lastKnownPercent");
            }

            return new BatteryObservation(
                device,
                BatteryFreshness.Stale,
                lastKnownPercent,
                lastKnownCharging,
                lastObservedAtUtc,
                detail);
        }

        public static BatteryObservation Unknown(
            DeviceFamily device,
            DateTimeOffset observedAtUtc,
            string detail)
        {
            return new BatteryObservation(
                device,
                BatteryFreshness.Unknown,
                null,
                null,
                observedAtUtc,
                detail);
        }
    }
}

