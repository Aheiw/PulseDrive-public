using System;
using System.ComponentModel;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using PulseDrive.Core.Protocols.Aula;
using PulseDrive.Core.Transport;

namespace PulseDrive.Core.Devices.Aula
{
    public sealed class F87ProWirelessBatteryReader
    {
        private const ushort VendorId = 0x3554;
        private const ushort ProductId = 0xFA09;
        private const ushort UsagePage = 0xFF02;
        private const ushort Usage = 0x0002;
        private const int ReportLength = 20;

        private readonly IHidTransport _transport;

        public F87ProWirelessBatteryReader(IHidTransport transport)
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
                    DeviceFamily.AulaF87Pro,
                    observedAt,
                    "The selected interface does not match the observed F87 Pro wireless report descriptor.");
            }

            try
            {
                byte[] response = await _transport.ExchangeAsync(
                    endpoint,
                    F87ProWirelessCodec.CreateBatteryQuery(),
                    timeout,
                    cancellationToken).ConfigureAwait(false);

                BatteryReply reply;
                if (!F87ProWirelessCodec.TryParseBatteryReply(response, out reply))
                {
                    return BatteryObservation.Unknown(
                        DeviceFamily.AulaF87Pro,
                        DateTimeOffset.UtcNow,
                        "The wireless battery response did not match the validated frame structure.");
                }

                return BatteryObservation.Fresh(
                    DeviceFamily.AulaF87Pro,
                    reply.Percent,
                    reply.IsCharging,
                    DateTimeOffset.UtcNow,
                    String.Format(
                        "Raw status=0x{0:X2}, response flag={1}.",
                        reply.RawStatusCode,
                        reply.ResponseFlag));
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (TimeoutException error)
            {
                return BatteryObservation.Unknown(
                    DeviceFamily.AulaF87Pro,
                    DateTimeOffset.UtcNow,
                    "Wireless battery query timed out: " + error.Message);
            }
            catch (IOException error)
            {
                return BatteryObservation.Unknown(
                    DeviceFamily.AulaF87Pro,
                    DateTimeOffset.UtcNow,
                    "Wireless battery query failed: " + error.Message);
            }
            catch (Win32Exception error)
            {
                return BatteryObservation.Unknown(
                    DeviceFamily.AulaF87Pro,
                    DateTimeOffset.UtcNow,
                    "Windows rejected the wireless battery query: " + error.Message);
            }
        }

        private static bool IsCandidateEndpoint(HidEndpoint endpoint)
        {
            return endpoint != null &&
                   endpoint.VendorId == VendorId &&
                   endpoint.ProductId == ProductId &&
                   endpoint.UsagePage == UsagePage &&
                   endpoint.Usage == Usage &&
                   endpoint.InputReportLength == ReportLength &&
                   endpoint.OutputReportLength == ReportLength;
        }
    }
}
