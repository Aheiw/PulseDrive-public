using PulseDrive.Core.Transport;

namespace PulseDrive.Core.Devices.Atk
{
    public enum DragonflyR1SeEndpointRole
    {
        Unknown,
        MouseControl,
        DongleControl
    }

    /// <summary>
    /// Classifies only the ATK interfaces whose descriptor and report shape
    /// have been observed for the candidate Compx path. Other collections,
    /// including FF04 feature-only interfaces, remain unknown.
    /// </summary>
    public static class DragonflyR1SeConnectionClassifier
    {
        private const ushort VendorId = 0x3554;
        private const ushort MouseProductId = 0xF58F;
        private const ushort DongleProductId = 0xF58E;
        private const ushort UsagePage = 0xFF02;
        private const ushort Usage = 0x0002;
        private const int ReportLength = 17;

        public static DragonflyR1SeEndpointRole Classify(HidEndpoint endpoint)
        {
            if (IsMouseControlEndpoint(endpoint))
            {
                return DragonflyR1SeEndpointRole.MouseControl;
            }
            if (IsDongleControlEndpoint(endpoint))
            {
                return DragonflyR1SeEndpointRole.DongleControl;
            }
            return DragonflyR1SeEndpointRole.Unknown;
        }

        public static bool IsMouseControlEndpoint(HidEndpoint endpoint)
        {
            return IsCandidateEndpoint(endpoint, MouseProductId);
        }

        public static bool IsDongleControlEndpoint(HidEndpoint endpoint)
        {
            return IsCandidateEndpoint(endpoint, DongleProductId);
        }

        public static bool HasVerifiedSettingsWritePath(HidEndpoint endpoint)
        {
            // FF02 descriptors and matching CID/MID do not establish the official
            // FF04 WebHID collection mapping or a target-tested recovery path.
            return false;
        }

        public static string SettingsWriteBlockReason
        {
            get
            {
                return "ATK settings writes remain blocked until the official report path, " +
                    "target readback, and recoverable backup have been verified.";
            }
        }

        private static bool IsCandidateEndpoint(
            HidEndpoint endpoint,
            ushort productId)
        {
            return endpoint != null &&
                   endpoint.VendorId == VendorId &&
                   endpoint.ProductId == productId &&
                   endpoint.UsagePage == UsagePage &&
                   endpoint.Usage == Usage &&
                   endpoint.InputReportLength == ReportLength &&
                   endpoint.OutputReportLength == ReportLength &&
                   endpoint.FeatureReportLength == 0;
        }
    }
}
