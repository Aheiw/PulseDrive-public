using System;
using System.Globalization;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using PulseDrive.Core.Devices;
using PulseDrive.Core.Protocols.Atk;
using PulseDrive.Core.Transport;

namespace PulseDrive.Core.Devices.Atk
{
    [DataContract]
    public sealed class DragonflyR1SeMouseCapabilitySnapshot
    {
        internal DragonflyR1SeMouseCapabilitySnapshot(
            string observedAtUtc,
            string endpoint,
            DragonflyR1SeDeviceIdentity identity,
            DragonflyR1SeDeviceInfo deviceInfo,
            BatteryObservation battery,
            DragonflyR1SeMouseSettings settings)
        {
            Format = "PulseDrive.AtkCapabilitySnapshot";
            SchemaVersion = 1;
            ObservedAtUtc = observedAtUtc;
            Endpoint = endpoint;
            Cid = identity == null ? (byte?)null : identity.Cid;
            Mid = identity == null ? (byte?)null : identity.Mid;
            IdentityRawStatusCode = identity == null
                ? (byte?)null
                : identity.RawStatusCode;
            Model = identity == null ? null : identity.Model.ToString();

            if (deviceInfo != null)
            {
                FirmwareMajor = deviceInfo.FirmwareMajor;
                FirmwareMinor = deviceInfo.FirmwareMinor;
                FirmwareRawStatusCode = deviceInfo.FirmwareRawStatusCode;
                FirmwareVersion = deviceInfo.FirmwareVersion;
                CurrentConfigIndex = deviceInfo.CurrentConfigIndex;
                CurrentConfigRawStatusCode = deviceInfo.CurrentConfigRawStatusCode;
            }

            if (battery != null)
            {
                BatteryFreshness = battery.Freshness.ToString();
                BatteryPercent = battery.Percent;
                BatteryIsCharging = battery.IsCharging;
                BatteryObservedAtUtc = battery.ObservedAtUtc.ToUniversalTime().ToString(
                    "O",
                    CultureInfo.InvariantCulture);
                BatteryDetail = battery.Detail;
            }

            if (settings != null)
            {
                ReportRateHertz = settings.ReportRateHertz;
                DpiStageCount = settings.DpiStageCount;
                CurrentDpiStage = settings.CurrentDpiStage;
                DebounceMilliseconds = settings.DebounceMilliseconds;
                MainSettingsBlock = ToHex(settings.CopyMainBlock());
                PerformanceSettingsBlock = ToHex(settings.CopyPerformanceBlock());
                MotionSyncRawCode = settings.MotionSyncRawCode;
                CloseLedTimeRawCode = settings.CloseLedTimeRawCode;
                LinearCorrectionRawCode = settings.LinearCorrectionRawCode;
                RippleControlRawCode = settings.RippleControlRawCode;
                MainSettingsRawStatusCode = settings.MainRawStatusCode;
                PerformanceSettingsRawStatusCode = settings.PerformanceRawStatusCode;
            }
        }

        [DataMember(Order = 1)]
        public string Format { get; private set; }

        [DataMember(Order = 2)]
        public int SchemaVersion { get; private set; }

        [DataMember(Order = 3)]
        public string ObservedAtUtc { get; private set; }

        [DataMember(Order = 4)]
        public string Endpoint { get; private set; }

        [DataMember(Order = 5)]
        public byte? Cid { get; private set; }

        [DataMember(Order = 6)]
        public byte? Mid { get; private set; }

        [DataMember(Order = 7)]
        public byte? IdentityRawStatusCode { get; private set; }

        [DataMember(Order = 8)]
        public string Model { get; private set; }

        [DataMember(Order = 9)]
        public byte? FirmwareMajor { get; private set; }

        [DataMember(Order = 10)]
        public byte? FirmwareMinor { get; private set; }

        [DataMember(Order = 11)]
        public string FirmwareVersion { get; private set; }

        [DataMember(Order = 12)]
        public byte? CurrentConfigIndex { get; private set; }

        [DataMember(Order = 13)]
        public string BatteryFreshness { get; private set; }

        [DataMember(Order = 14)]
        public int? BatteryPercent { get; private set; }

        [DataMember(Order = 15)]
        public bool? BatteryIsCharging { get; private set; }

        [DataMember(Order = 16)]
        public string BatteryObservedAtUtc { get; private set; }

        [DataMember(Order = 17)]
        public string BatteryDetail { get; private set; }

        [DataMember(Order = 18)]
        public int? ReportRateHertz { get; private set; }

        [DataMember(Order = 19)]
        public int? DpiStageCount { get; private set; }

        [DataMember(Order = 20)]
        public int? CurrentDpiStage { get; private set; }

        [DataMember(Order = 21)]
        public int? DebounceMilliseconds { get; private set; }

        [DataMember(Order = 22)]
        public string MainSettingsBlock { get; private set; }

        [DataMember(Order = 23)]
        public string PerformanceSettingsBlock { get; private set; }

        [DataMember(Order = 24)]
        public byte? FirmwareRawStatusCode { get; private set; }

        [DataMember(Order = 25)]
        public byte? CurrentConfigRawStatusCode { get; private set; }

        [DataMember(Order = 26)]
        public byte? MotionSyncRawCode { get; private set; }
        [DataMember(Order = 27)]
        public byte? CloseLedTimeRawCode { get; private set; }
        [DataMember(Order = 28)]
        public byte? LinearCorrectionRawCode { get; private set; }
        [DataMember(Order = 29)]
        public byte? RippleControlRawCode { get; private set; }
        [DataMember(Order = 30)]
        public byte? MainSettingsRawStatusCode { get; private set; }
        [DataMember(Order = 31)]
        public byte? PerformanceSettingsRawStatusCode { get; private set; }

        private static string ToHex(byte[] bytes)
        {
            return bytes == null
                ? null
                : BitConverter.ToString(bytes).Replace("-", String.Empty);
        }
    }

    /// <summary>
    /// Creates a private, read-only diagnostic artifact from values already
    /// validated by the ATK readers. There is intentionally no import path.
    /// </summary>
    public static class DragonflyR1SeMouseCapabilitySnapshotCodec
    {
        public static DragonflyR1SeMouseCapabilitySnapshot Create(
            HidEndpoint endpoint,
            DateTimeOffset observedAtUtc,
            DragonflyR1SeDeviceIdentity identity,
            DragonflyR1SeDeviceInfo deviceInfo,
            BatteryObservation battery,
            DragonflyR1SeMouseSettings settings)
        {
            ValidateInput(
                endpoint,
                observedAtUtc,
                identity,
                deviceInfo,
                battery,
                settings);

            return new DragonflyR1SeMouseCapabilitySnapshot(
                observedAtUtc.ToUniversalTime().ToString(
                    "O",
                    CultureInfo.InvariantCulture),
                endpoint.DescriptorIdentity,
                identity,
                deviceInfo,
                battery,
                settings);
        }

        public static string Serialize(
            HidEndpoint endpoint,
            DateTimeOffset observedAtUtc,
            DragonflyR1SeDeviceIdentity identity,
            DragonflyR1SeDeviceInfo deviceInfo,
            BatteryObservation battery,
            DragonflyR1SeMouseSettings settings)
        {
            DragonflyR1SeMouseCapabilitySnapshot snapshot = Create(
                endpoint,
                observedAtUtc,
                identity,
                deviceInfo,
                battery,
                settings);
            DataContractJsonSerializer serializer =
                new DataContractJsonSerializer(
                    typeof(DragonflyR1SeMouseCapabilitySnapshot));
            using (MemoryStream stream = new MemoryStream())
            {
                serializer.WriteObject(stream, snapshot);
                return Encoding.UTF8.GetString(stream.ToArray());
            }
        }

        private static void ValidateInput(
            HidEndpoint endpoint,
            DateTimeOffset observedAtUtc,
            DragonflyR1SeDeviceIdentity identity,
            DragonflyR1SeDeviceInfo deviceInfo,
            BatteryObservation battery,
            DragonflyR1SeMouseSettings settings)
        {
            if (endpoint == null)
            {
                throw new ArgumentNullException("endpoint");
            }
            if (observedAtUtc == default(DateTimeOffset))
            {
                throw new ArgumentException(
                    "A capability snapshot observation time is required.",
                    "observedAtUtc");
            }
            if (identity == null &&
                deviceInfo == null &&
                battery == null &&
                settings == null)
            {
                throw new ArgumentException(
                    "A capability snapshot must contain at least one validated observation.");
            }
            if (battery != null &&
                battery.Device != DeviceFamily.DragonflyR1Se)
            {
                throw new ArgumentException(
                    "The battery observation belongs to another device family.",
                    "battery");
            }
            if (settings != null &&
                (settings.CopyMainBlock().Length != DragonflyR1SeMouseSettingsCodec.MainLength ||
                 settings.CopyPerformanceBlock().Length !=
                 DragonflyR1SeMouseSettingsCodec.PerformanceLength))
            {
                throw new InvalidDataException(
                    "The ATK settings observation contains an unexpected block length.");
            }
        }
    }
}
