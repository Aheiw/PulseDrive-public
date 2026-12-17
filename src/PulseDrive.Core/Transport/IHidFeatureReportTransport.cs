using System;
using System.Threading;
using System.Threading.Tasks;

namespace PulseDrive.Core.Transport
{
    /// <summary>
    /// Transfers complete HID feature reports. Callers must assume that timeout or
    /// cancellation may stop waiting without aborting an already-started native call.
    /// </summary>
    public interface IHidFeatureReportTransport
    {
        Task<byte[]> GetFeatureReportAsync(
            HidEndpoint endpoint,
            byte reportId,
            TimeSpan timeout,
            CancellationToken cancellationToken);

        Task SetFeatureReportAsync(
            HidEndpoint endpoint,
            byte[] report,
            TimeSpan timeout,
            CancellationToken cancellationToken);
    }
}
