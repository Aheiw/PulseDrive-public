using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using PulseDrive.Core.Devices;
using PulseDrive.Core.Protocols.Atk;
using PulseDrive.Core.Transport;

namespace PulseDrive.Core.Devices.Atk
{
    public sealed class DragonflyR1SeBatteryReader
    {
        private const ushort VendorId = 0x3554;
        private const ushort WiredProductId = 0xF58F;
        private const ushort WirelessProductId = 0xF58E;
        private const ushort Usage = 0x0002;
        private const int ReportLength = 17;

        private readonly IHidTransport _transport;

        public DragonflyR1SeBatteryReader(IHidTransport transport)
        {
            if (transport == null)
            {
                throw new ArgumentNullException("transport");
            }
            _transport = transport;
        }

        public async Task<BatteryObservation> ReadAsync(
            HidEndpoint endpoint,
            TimeSpan timeout,
            CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (timeout <= TimeSpan.Zero)
            {
                throw new ArgumentOutOfRangeException("timeout");
            }

            DateTimeOffset observedAt = DateTimeOffset.UtcNow;
            if (!IsCandidateEndpoint(endpoint))
            {
                return BatteryObservation.Unknown(
                    DeviceFamily.DragonflyR1Se,
                    observedAt,
                    "The selected interface does not match the observed ATK R1 battery endpoint.");
            }

            try
            {
                Stopwatch elapsed = Stopwatch.StartNew();
                byte[] response;
                using (await DeviceTransactionGate.AcquireAsync(
                    endpoint,
                    timeout,
                    cancellationToken).ConfigureAwait(false))
                {
                    response = await _transport.ExchangeAsync(
                        endpoint,
                        DragonflyR1SeBatteryCodec.CreateQuery(),
                        Remaining(timeout, elapsed),
                        cancellationToken).ConfigureAwait(false);
                }

                DragonflyR1SeBatteryReply reply;
                if (!DragonflyR1SeBatteryCodec.TryParseReply(response, out reply))
                {
                    return BatteryObservation.Unknown(
                        DeviceFamily.DragonflyR1Se,
                        DateTimeOffset.UtcNow,
                        "The ATK battery response did not match the validated frame structure.");
                }

                return BatteryObservation.Fresh(
                    DeviceFamily.DragonflyR1Se,
                    reply.Percent,
                    reply.IsCharging,
                    DateTimeOffset.UtcNow);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (TimeoutException error)
            {
                return BatteryObservation.Unknown(
                    DeviceFamily.DragonflyR1Se,
                    DateTimeOffset.UtcNow,
                    "ATK battery query timed out: " + error.Message);
            }
            catch (IOException error)
            {
                return BatteryObservation.Unknown(
                    DeviceFamily.DragonflyR1Se,
                    DateTimeOffset.UtcNow,
                    "ATK battery query failed: " + error.Message);
            }
            catch (Win32Exception error)
            {
                return BatteryObservation.Unknown(
                    DeviceFamily.DragonflyR1Se,
                    DateTimeOffset.UtcNow,
                    "Windows rejected the ATK battery query: " + error.Message);
            }
        }

        private static bool IsCandidateEndpoint(HidEndpoint endpoint)
        {
            return endpoint != null &&
                   endpoint.VendorId == VendorId &&
                   (endpoint.ProductId == WiredProductId || endpoint.ProductId == WirelessProductId) &&
                   endpoint.UsagePage == 0xFF02 &&
                   endpoint.Usage == Usage &&
                   endpoint.InputReportLength == ReportLength &&
                   endpoint.OutputReportLength == ReportLength &&
                   endpoint.FeatureReportLength == 0;
        }

        private static TimeSpan Remaining(TimeSpan timeout, Stopwatch elapsed)
        {
            TimeSpan remaining = timeout - elapsed.Elapsed;
            if (remaining <= TimeSpan.Zero)
            {
                throw new TimeoutException("The ATK battery query timed out while waiting for the device.");
            }
            return remaining;
        }
    }
}
