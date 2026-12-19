using System;
using PulseDrive.Core.Transport;

namespace PulseDrive.Core.Devices.Aula
{
    /// <summary>
    /// Keeps descriptor classification separate from protocol support. The
    /// wired descriptor is evidence of a supported product, not permission to
    /// send an unverified feature report.
    /// </summary>
    public static class F87ProConnectionClassifier
    {
        private const ushort VendorId = 0x3554;
        private const ushort WirelessProductId = 0xFA09;
        private const ushort WiredVendorId = 0x258A;
        private const ushort WiredProductId = 0x010C;
        private const ushort UsagePage = 0xFF02;
        private const ushort Usage = 0x0002;
        private const int WirelessReportLength = 20;

        public static bool IsWirelessReceiverEndpoint(HidEndpoint endpoint)
        {
            return endpoint != null &&
                   endpoint.VendorId == VendorId &&
                   endpoint.ProductId == WirelessProductId &&
                   endpoint.UsagePage == UsagePage &&
                   endpoint.Usage == Usage &&
                   endpoint.InputReportLength == WirelessReportLength &&
                   endpoint.OutputReportLength == WirelessReportLength &&
                   (endpoint.InputReportIds == null ||
                    endpoint.InputReportIds.Contains(0x13)) &&
                   (endpoint.OutputReportIds == null ||
                    endpoint.OutputReportIds.Contains(0x13));
        }

        public static bool HasConfirmedWirelessReportIds(HidEndpoint endpoint)
        {
            return IsWirelessReceiverEndpoint(endpoint) &&
                endpoint.InputReportIds != null &&
                endpoint.OutputReportIds != null &&
                endpoint.InputReportIds.Contains(0x13) &&
                endpoint.OutputReportIds.Contains(0x13);
        }

        public static bool IsWiredKeyboardEvidenceEndpoint(HidEndpoint endpoint)
        {
            return endpoint != null &&
                   endpoint.VendorId == WiredVendorId &&
                   endpoint.ProductId == WiredProductId;
        }
    }
}
