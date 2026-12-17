using System;
using System.Collections.Concurrent;
using System.Threading;
using System.Threading.Tasks;

namespace PulseDrive.Core.Transport
{
    public static class DeviceTransactionGate
    {
        private static readonly ConcurrentDictionary<string, SemaphoreSlim> Gates =
            new ConcurrentDictionary<string, SemaphoreSlim>(StringComparer.OrdinalIgnoreCase);

        public static async Task<IDisposable> AcquireAsync(
            HidEndpoint endpoint,
            TimeSpan timeout,
            CancellationToken cancellationToken)
        {
            if (endpoint == null)
            {
                throw new ArgumentNullException("endpoint");
            }
            if (timeout <= TimeSpan.Zero)
            {
                throw new ArgumentOutOfRangeException("timeout");
            }

            SemaphoreSlim gate = Gates.GetOrAdd(
                endpoint.DevicePath,
                delegate { return new SemaphoreSlim(1, 1); });
            bool acquired = await gate.WaitAsync(timeout, cancellationToken).ConfigureAwait(false);
            if (!acquired)
            {
                throw new TimeoutException(String.Format(
                    "Waiting for the HID transaction on interface {0} timed out.",
                    endpoint.DescriptorIdentity));
            }

            return new Lease(gate);
        }

        private sealed class Lease : IDisposable
        {
            private SemaphoreSlim _gate;

            public Lease(SemaphoreSlim gate)
            {
                _gate = gate;
            }

            public void Dispose()
            {
                SemaphoreSlim gate = Interlocked.Exchange(ref _gate, null);
                if (gate != null)
                {
                    gate.Release();
                }
            }
        }
    }
}
