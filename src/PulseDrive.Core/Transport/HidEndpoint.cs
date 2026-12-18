using System;

namespace PulseDrive.Core.Transport
{
    public sealed class HidEndpoint
    {
        public HidEndpoint(
            string devicePath,
            ushort vendorId,
            ushort productId,
            ushort usagePage,
            ushort usage,
            int inputReportLength,
            int outputReportLength,
            int featureReportLength)
        {
            if (String.IsNullOrWhiteSpace(devicePath))
            {
                throw new ArgumentException("A HID device path is required.", "devicePath");
            }
            if (inputReportLength < 0 || outputReportLength < 0 || featureReportLength < 0)
            {
                throw new ArgumentOutOfRangeException("inputReportLength");
            }

            DevicePath = devicePath;
            VendorId = vendorId;
            ProductId = productId;
            UsagePage = usagePage;
            Usage = usage;
            InputReportLength = inputReportLength;
            OutputReportLength = outputReportLength;
            FeatureReportLength = featureReportLength;
        }

        public string DevicePath { get; private set; }
        public ushort VendorId { get; private set; }
        public ushort ProductId { get; private set; }
        public ushort UsagePage { get; private set; }
        public ushort Usage { get; private set; }
        public int InputReportLength { get; private set; }
        public int OutputReportLength { get; private set; }
        public int FeatureReportLength { get; private set; }

        public string DescriptorIdentity
        {
            get
            {
                return String.Format(
                    "{0:X4}:{1:X4}:{2:X4}:{3:X4}",
                    VendorId,
                    ProductId,
                    UsagePage,
                    Usage);
            }
        }
    }
}

