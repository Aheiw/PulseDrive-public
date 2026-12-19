using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace PulseDrive.Core.Transport
{
    public interface IFilteredHidTransport
    {
        // Sends once, then keeps the input handle open until a report is
        // accepted. The deadline includes every discarded input report.
        Task<byte[]> ExchangeUntilAsync(
            HidEndpoint endpoint,
            byte[] request,
            Func<byte[], bool> acceptReport,
            TimeSpan timeout,
            CancellationToken cancellationToken);
    }

    public interface IHidTransport
    {
        Task<IList<HidEndpoint>> EnumerateAsync(CancellationToken cancellationToken);

        Task<byte[]> ExchangeAsync(
            HidEndpoint endpoint,
            byte[] request,
            TimeSpan timeout,
            CancellationToken cancellationToken);

        Task SendAsync(
            HidEndpoint endpoint,
            byte[] request,
            TimeSpan timeout,
            CancellationToken cancellationToken);

        Task<IList<byte[]>> ExchangeManyAsync(
            HidEndpoint endpoint,
            byte[] request,
            int responseCount,
            TimeSpan timeout,
            CancellationToken cancellationToken);
    }
}

