using PulseDrive.Core.Transport;

namespace PulseDrive.Windows
{
    internal interface IWindowsHidFeatureReportNative
    {
        void GetFeatureReport(HidEndpoint endpoint, byte[] report);
        void SetFeatureReport(HidEndpoint endpoint, byte[] report);
    }
}
