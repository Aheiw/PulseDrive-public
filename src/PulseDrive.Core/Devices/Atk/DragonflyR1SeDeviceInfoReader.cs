using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using PulseDrive.Core.Protocols.Atk;
using PulseDrive.Core.Transport;

namespace PulseDrive.Core.Devices.Atk
{
    public sealed class DragonflyR1SeDeviceInfoReader
    {
        private const ushort VendorId = 0x3554;
        private const ushort WiredProductId = 0xF58F;
        private const ushort WirelessProductId = 0xF58E;
        private const ushort UsagePage = 0xFF02;
        private const ushort Usage = 0x0002;
        private const int ReportLength = DragonflyR1SeDeviceInfoCodec.ReportLength;

        private readonly IHidTransport _transport;

        public DragonflyR1SeDeviceInfoReader(IHidTransport transport)
        {
            if (transport == null)
            {
                throw new ArgumentNullException("transport");
            }
            _transport = transport;
        }

        public async Task<DragonflyR1SeDeviceInfo> ReadAsync(
            HidEndpoint endpoint,
            TimeSpan timeout,
            CancellationToken cancellationToken)
        {
            ValidateEndpoint(endpoint);
            if (timeout <= TimeSpan.Zero)
            {
                throw new ArgumentOutOfRangeException("timeout");
            }
            cancellationToken.ThrowIfCancellationRequested();

            Stopwatch elapsed = Stopwatch.StartNew();
            using (await DeviceTransactionGate.AcquireAsync(
                endpoint,
                timeout,
                cancellationToken).ConfigureAwait(false))
            {
                byte[] firmwareResponse = await _transport.ExchangeAsync(
                    endpoint,
                    DragonflyR1SeDeviceInfoCodec.CreateFirmwareVersionRequest(),
                    Remaining(timeout, elapsed),
                    cancellationToken).ConfigureAwait(false);

                byte firmwareMajor;
                byte firmwareMinor;
                byte firmwareRawStatusCode;
                if (!DragonflyR1SeDeviceInfoCodec.TryParseFirmwareVersionResponse(
                    firmwareResponse,
                    out firmwareMajor,
                    out firmwareMinor,
                    out firmwareRawStatusCode))
                {
                    throw new InvalidDataException("The ATK firmware-version response failed validation.");
                }

                byte[] configResponse = await _transport.ExchangeAsync(
                    endpoint,
                    DragonflyR1SeDeviceInfoCodec.CreateCurrentConfigIndexRequest(),
                    Remaining(timeout, elapsed),
                    cancellationToken).ConfigureAwait(false);

                byte configIndex;
                byte configRawStatusCode;
                if (!DragonflyR1SeDeviceInfoCodec.TryParseCurrentConfigIndexResponse(
                    configResponse,
                    out configIndex,
                    out configRawStatusCode))
                {
                    throw new InvalidDataException("The ATK current-config response failed validation.");
                }

                return new DragonflyR1SeDeviceInfo(
                    firmwareMajor,
                    firmwareMinor,
                    firmwareRawStatusCode,
                    configIndex,
                    configRawStatusCode);
            }
        }

        private static TimeSpan Remaining(TimeSpan timeout, Stopwatch elapsed)
        {
            TimeSpan remaining = timeout - elapsed.Elapsed;
            if (remaining <= TimeSpan.Zero)
            {
                throw new TimeoutException("The ATK device-info transaction timed out.");
            }
            return remaining;
        }

        private static void ValidateEndpoint(HidEndpoint endpoint)
        {
            if (endpoint == null)
            {
                throw new ArgumentNullException("endpoint");
            }
            if (endpoint.VendorId != VendorId ||
                (endpoint.ProductId != WiredProductId && endpoint.ProductId != WirelessProductId) ||
                endpoint.UsagePage != UsagePage ||
                endpoint.Usage != Usage ||
                endpoint.InputReportLength != ReportLength ||
                endpoint.OutputReportLength != ReportLength ||
                endpoint.FeatureReportLength != 0)
            {
                throw new InvalidOperationException(
                    "ATK device info is limited to the observed 17-byte FF02 input/output interface.");
            }
        }
    }
}
