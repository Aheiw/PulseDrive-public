using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace PulseDrive.Core.Transport
{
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

