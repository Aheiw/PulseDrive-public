using System;
using System.Threading;
using System.Threading.Tasks;
using PulseDrive.Core.Transport;

namespace PulseDrive.Core.Devices.Aula
{
    /// <summary>
    /// Compatibility facade for the F87 wired candidate read service.
    /// </summary>
    public sealed class F87ProWiredFeatureReader
    {
        private readonly F87ProWiredReadService _service;

        public F87ProWiredFeatureReader(IHidFeatureReportTransport transport)
        {
            if (transport == null)
            {
                throw new ArgumentNullException("transport");
            }

            _service = new F87ProWiredReadService(transport);
        }

        public async Task<byte[]> ReadFingerprintAsync(
            HidEndpoint endpoint,
            TimeSpan timeout,
            CancellationToken cancellationToken)
        {
            return await _service.ReadFingerprintAsync(
                endpoint,
                timeout,
                cancellationToken).ConfigureAwait(false);
        }

        public async Task<byte[]> ReadLedAsync(
            HidEndpoint endpoint,
            TimeSpan timeout,
            CancellationToken cancellationToken)
        {
            return await _service.ReadLedAsync(
                endpoint,
                timeout,
                cancellationToken).ConfigureAwait(false);
        }

        public async Task<byte[]> ReadMatrixAsync(
            HidEndpoint endpoint,
            byte layer,
            TimeSpan timeout,
            CancellationToken cancellationToken)
        {
            return await _service.ReadMatrixAsync(
                endpoint,
                layer,
                timeout,
                cancellationToken).ConfigureAwait(false);
        }

        public async Task<byte[]> ReadRgbAsync(
            HidEndpoint endpoint,
            TimeSpan timeout,
            CancellationToken cancellationToken)
        {
            return await _service.ReadRgbAsync(
                endpoint,
                timeout,
                cancellationToken).ConfigureAwait(false);
        }
    }
}
