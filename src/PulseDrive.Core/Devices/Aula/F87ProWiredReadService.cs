using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using PulseDrive.Core.Protocols.Aula;
using PulseDrive.Core.Transport;

namespace PulseDrive.Core.Devices.Aula
{
    /// <summary>
    /// A read-only service for the externally documented F87 Pro wired
    /// Feature Report 0x06 candidate. The command is sent with SetFeatureReport,
    /// then the fixed-size feature buffer is read back and strictly parsed.
    /// No write commands are exposed here; target-device compatibility remains
    /// unverified until a real endpoint returns a validated snapshot.
    /// </summary>
    public sealed class F87ProWiredReadSnapshot
    {
        private readonly byte[] _fingerprint;
        private readonly byte[] _led;
        private readonly byte[] _rgb;
        private readonly IList<byte[]> _matrixLayers;
        private readonly IList<IList<F87ProWiredMatrixSlot>> _decodedMatrixLayers;

        internal F87ProWiredReadSnapshot(
            byte[] fingerprint,
            byte[] led,
            byte[] rgb,
            IList<byte[]> matrixLayers,
            DateTimeOffset observedAtUtc)
        {
            _fingerprint = Clone(fingerprint);
            _led = Clone(led);
            _rgb = Clone(rgb);

            List<byte[]> layers = new List<byte[]>(matrixLayers.Count);
            foreach (byte[] layer in matrixLayers)
            {
                layers.Add(Clone(layer));
            }
            _matrixLayers = layers.AsReadOnly();

            List<IList<F87ProWiredMatrixSlot>> decodedLayers =
                new List<IList<F87ProWiredMatrixSlot>>(layers.Count);
            for (byte layer = 0; layer < layers.Count; layer++)
            {
                decodedLayers.Add(
                    F87ProWiredMatrixDecoder.DecodeLayer(
                        layer,
                        layers[layer]));
            }
            _decodedMatrixLayers = decodedLayers.AsReadOnly();
            ObservedAtUtc = observedAtUtc;
        }

        public byte[] Fingerprint { get { return Clone(_fingerprint); } }
        public byte[] Led { get { return Clone(_led); } }
        public byte[] Rgb { get { return Clone(_rgb); } }
        public IList<byte[]> MatrixLayers
        {
            get
            {
                List<byte[]> layers = new List<byte[]>(_matrixLayers.Count);
                foreach (byte[] layer in _matrixLayers)
                {
                    layers.Add(Clone(layer));
                }
                return layers.AsReadOnly();
            }
        }
        public IList<IList<F87ProWiredMatrixSlot>> DecodedMatrixLayers
        {
            get { return _decodedMatrixLayers; }
        }
        public DateTimeOffset ObservedAtUtc { get; private set; }

        public bool IsF87Pro
        {
            get { return F87ProWiredFeatureCodec.IsF87ProFingerprint(_fingerprint); }
        }

        private static byte[] Clone(byte[] value)
        {
            return value == null ? null : (byte[])value.Clone();
        }
    }

    public sealed class F87ProWiredReadService
    {
        private const ushort WiredVendorId = 0x258A;
        private const ushort WiredProductId = 0x010C;
        private const ushort WiredUsagePage = 0xFF00;
        private const ushort WiredUsage = 0x0001;
        private const int WiredFeatureLength = F87ProWiredFeatureCodec.FullRequestLength;
        private static readonly TimeSpan FeatureCommandInterval =
            TimeSpan.FromMilliseconds(20);

        private readonly IHidFeatureReportTransport _transport;

        public F87ProWiredReadService(IHidFeatureReportTransport transport)
        {
            if (transport == null)
            {
                throw new ArgumentNullException("transport");
            }

            _transport = transport;
        }

        public async Task<F87ProWiredReadSnapshot> ReadAsync(
            HidEndpoint endpoint,
            TimeSpan timeout,
            CancellationToken cancellationToken)
        {
            ValidateEndpoint(endpoint);
            if (timeout <= TimeSpan.Zero)
            {
                throw new ArgumentOutOfRangeException("timeout");
            }

            Stopwatch elapsed = Stopwatch.StartNew();
            using (await DeviceTransactionGate.AcquireAsync(
                endpoint,
                timeout,
                cancellationToken).ConfigureAwait(false))
            {
                byte[] fingerprint = await ReadPayloadAsync(
                    endpoint,
                    F87ProWiredFeatureCommand.GetFingerprint,
                    1,
                    F87ProWiredFeatureCodec.FingerprintLength,
                    0,
                    timeout,
                    elapsed,
                    cancellationToken).ConfigureAwait(false);
                if (!F87ProWiredFeatureCodec.IsF87ProFingerprint(fingerprint))
                {
                    throw new InvalidDataException(
                        "The wired feature response is not the validated F87 Pro fingerprint.");
                }

                byte[] led = await ReadPayloadAsync(
                    endpoint,
                    F87ProWiredFeatureCommand.GetLed,
                    0,
                    F87ProWiredFeatureCodec.LedLength,
                    0,
                    timeout,
                    elapsed,
                    cancellationToken).ConfigureAwait(false);
                if (!F87ProWiredFeatureCodec.HasLedSignature(led))
                {
                    throw new InvalidDataException(
                        "The F87 Pro wired lighting block signature is invalid.");
                }

                byte[] rgb = await ReadPayloadAsync(
                    endpoint,
                    F87ProWiredFeatureCommand.GetRgb,
                    0,
                    F87ProWiredFeatureCodec.RgbLength,
                    0,
                    timeout,
                    elapsed,
                    cancellationToken).ConfigureAwait(false);
                if (!F87ProWiredFeatureCodec.HasRgbSignature(rgb))
                {
                    throw new InvalidDataException(
                        "The F87 Pro wired RGB block signature is invalid.");
                }

                List<byte[]> matrix = new List<byte[]>(2);
                for (byte layer = 0; layer <= 1; layer++)
                {
                    byte[] bytes = await ReadPayloadAsync(
                        endpoint,
                        F87ProWiredFeatureCommand.GetMatrix,
                        layer,
                        F87ProWiredFeatureCodec.MatrixLength,
                        0,
                        timeout,
                        elapsed,
                        cancellationToken).ConfigureAwait(false);
                    if (!F87ProWiredFeatureCodec.HasMatrixSignature(bytes))
                    {
                        throw new InvalidDataException(
                            "The F87 Pro wired key matrix signature is invalid.");
                    }
                    matrix.Add(bytes);
                }

                return new F87ProWiredReadSnapshot(
                    fingerprint,
                    led,
                    rgb,
                    matrix,
                    DateTimeOffset.UtcNow);
            }
        }

        public async Task<byte[]> ReadFingerprintAsync(
            HidEndpoint endpoint,
            TimeSpan timeout,
            CancellationToken cancellationToken)
        {
            ValidateEndpoint(endpoint);
            return await ReadSingleValidatedAsync(
                endpoint,
                F87ProWiredFeatureCommand.GetFingerprint,
                1,
                F87ProWiredFeatureCodec.FingerprintLength,
                delegate(byte[] bytes)
                {
                    return F87ProWiredFeatureCodec.IsF87ProFingerprint(bytes);
                },
                timeout,
                cancellationToken).ConfigureAwait(false);
        }

        public async Task<F87ProWiredReadSnapshot> ReadKeyLayersAsync(
            HidEndpoint endpoint, TimeSpan timeout, CancellationToken cancellationToken)
        {
            ValidateEndpoint(endpoint);
            if (timeout <= TimeSpan.Zero) throw new ArgumentOutOfRangeException("timeout");
            Stopwatch elapsed = Stopwatch.StartNew();
            using (await DeviceTransactionGate.AcquireAsync(
                endpoint, timeout, cancellationToken).ConfigureAwait(false))
            {
                byte[] fingerprint = await ReadPayloadAsync(endpoint,
                    F87ProWiredFeatureCommand.GetFingerprint, 1,
                    F87ProWiredFeatureCodec.FingerprintLength, 0, timeout,
                    elapsed, cancellationToken).ConfigureAwait(false);
                if (!F87ProWiredFeatureCodec.IsF87ProFingerprint(fingerprint))
                    throw new InvalidDataException("KEY/FN1 reading requires the matching F87 Pro identity.");
                List<byte[]> layers = new List<byte[]>();
                for (byte layer = 0; layer <= 1; layer++)
                {
                    byte[] matrix = await ReadPayloadAsync(endpoint,
                        F87ProWiredFeatureCommand.GetMatrix, layer,
                        F87ProWiredFeatureCodec.MatrixLength, 0, timeout,
                        elapsed, cancellationToken).ConfigureAwait(false);
                    if (!F87ProWiredFeatureCodec.HasMatrixSignature(matrix))
                        throw new InvalidDataException("Invalid current key matrix signature.");
                    layers.Add(matrix);
                }
                return new F87ProWiredReadSnapshot(fingerprint, null, null,
                    layers, DateTimeOffset.UtcNow);
            }
        }

        public Task<byte[]> ReadLedAsync(
            HidEndpoint endpoint,
            TimeSpan timeout,
            CancellationToken cancellationToken)
        {
            return ReadSingleValidatedAsync(
                endpoint,
                F87ProWiredFeatureCommand.GetLed,
                0,
                F87ProWiredFeatureCodec.LedLength,
                F87ProWiredFeatureCodec.HasLedSignature,
                timeout,
                cancellationToken);
        }

        public Task<byte[]> ReadMatrixAsync(
            HidEndpoint endpoint,
            byte layer,
            TimeSpan timeout,
            CancellationToken cancellationToken)
        {
            if (layer > 1)
            {
                throw new ArgumentOutOfRangeException("layer");
            }

            return ReadSingleValidatedAsync(
                endpoint,
                F87ProWiredFeatureCommand.GetMatrix,
                layer,
                F87ProWiredFeatureCodec.MatrixLength,
                F87ProWiredFeatureCodec.HasMatrixSignature,
                timeout,
                cancellationToken);
        }

        public Task<byte[]> ReadRgbAsync(
            HidEndpoint endpoint,
            TimeSpan timeout,
            CancellationToken cancellationToken)
        {
            return ReadSingleValidatedAsync(
                endpoint,
                F87ProWiredFeatureCommand.GetRgb,
                0,
                F87ProWiredFeatureCodec.RgbLength,
                F87ProWiredFeatureCodec.HasRgbSignature,
                timeout,
                cancellationToken);
        }

        public async Task<byte[]> ReadKeyColorsAsync(
            HidEndpoint endpoint, TimeSpan timeout, CancellationToken cancellationToken)
        {
            ValidateEndpoint(endpoint);
            if (timeout <= TimeSpan.Zero) throw new ArgumentOutOfRangeException("timeout");
            Stopwatch elapsed = Stopwatch.StartNew();
            using (await DeviceTransactionGate.AcquireAsync(
                endpoint, timeout, cancellationToken).ConfigureAwait(false))
            {
                byte[] identity = await ReadPayloadAsync(endpoint,
                    F87ProWiredFeatureCommand.GetFingerprint, 1,
                    F87ProWiredFeatureCodec.FingerprintLength, 0,
                    timeout, elapsed, cancellationToken).ConfigureAwait(false);
                if (!F87ProWiredFeatureCodec.IsF87ProFingerprint(identity))
                    throw new InvalidDataException("Color reading requires the matching F87 identity.");
                return await ReadPayloadAsync(endpoint,
                    F87ProWiredFeatureCommand.GetKeyColors, 0,
                    F87ProOfficialPerKeyColorCodec.PayloadLength, 0,
                    timeout, elapsed, cancellationToken).ConfigureAwait(false);
            }
        }

        private async Task<byte[]> ReadSingleValidatedAsync(
            HidEndpoint endpoint,
            F87ProWiredFeatureCommand command,
            byte sub,
            int length,
            Func<byte[], bool> validator,
            TimeSpan timeout,
            CancellationToken cancellationToken)
        {
            ValidateEndpoint(endpoint);
            Stopwatch elapsed = Stopwatch.StartNew();
            using (await DeviceTransactionGate.AcquireAsync(
                endpoint,
                timeout,
                cancellationToken).ConfigureAwait(false))
            {
                byte[] result = await ReadPayloadAsync(
                    endpoint,
                    command,
                    sub,
                    length,
                    0,
                    timeout,
                    elapsed,
                    cancellationToken).ConfigureAwait(false);
                if (!validator(result))
                {
                    throw new InvalidDataException(
                        "The F87 Pro wired feature response failed validation.");
                }
                return result;
            }
        }

        internal async Task<byte[]> ReadPayloadAsync(
            HidEndpoint endpoint,
            F87ProWiredFeatureCommand command,
            byte sub,
            int totalLength,
            int packetIndex,
            TimeSpan timeout,
            Stopwatch elapsed,
            CancellationToken cancellationToken)
        {
            TimeSpan remaining = Remaining(timeout, elapsed);
            if (remaining <= TimeSpan.Zero)
            {
                throw new TimeoutException(
                    "The F87 Pro wired feature read deadline expired.");
            }

            byte[] body = F87ProWiredFeatureCodec.CreateReadFrame(
                command,
                sub,
                totalLength,
                packetIndex);
            byte[] request =
                F87ProWiredFeatureCodec.ToWindowsFeatureReport(body);

            await DelayWithinDeadlineAsync(
                timeout,
                elapsed,
                cancellationToken).ConfigureAwait(false);
            remaining = Remaining(timeout, elapsed);
            if (remaining <= TimeSpan.Zero)
            {
                throw new TimeoutException(
                    "The F87 Pro wired feature read deadline expired before sending the request.");
            }
            await _transport.SetFeatureReportAsync(
                endpoint,
                request,
                remaining,
                cancellationToken).ConfigureAwait(false);

            await DelayWithinDeadlineAsync(
                timeout,
                elapsed,
                cancellationToken).ConfigureAwait(false);
            remaining = Remaining(timeout, elapsed);
            if (remaining <= TimeSpan.Zero)
            {
                throw new TimeoutException(
                    "The F87 Pro wired feature read response deadline expired.");
            }

            byte[] response = await _transport.GetFeatureReportAsync(
                endpoint,
                F87ProWiredFeatureCodec.ReportId,
                remaining,
                cancellationToken).ConfigureAwait(false);
            byte[] payload;
            if (!F87ProWiredFeatureCodec.TryParseReply(
                response,
                command,
                sub,
                totalLength,
                packetIndex,
                out payload))
            {
                throw new InvalidDataException(
                    "The F87 Pro wired feature response header is invalid.");
            }
            return payload;
        }

        private static async Task DelayWithinDeadlineAsync(
            TimeSpan timeout,
            Stopwatch elapsed,
            CancellationToken cancellationToken)
        {
            TimeSpan remaining = Remaining(timeout, elapsed);
            if (remaining <= FeatureCommandInterval)
            {
                throw new TimeoutException(
                    "The F87 Pro wired feature read deadline expired before the command interval.");
            }

            await Task.Delay(
                FeatureCommandInterval,
                cancellationToken).ConfigureAwait(false);
        }

        private static TimeSpan Remaining(TimeSpan timeout, Stopwatch elapsed)
        {
            TimeSpan remaining = timeout - elapsed.Elapsed;
            return remaining > TimeSpan.Zero ? remaining : TimeSpan.Zero;
        }

        internal static void ValidateEndpoint(HidEndpoint endpoint)
        {
            if (endpoint == null)
            {
                throw new ArgumentNullException("endpoint");
            }
            if (endpoint.VendorId != WiredVendorId ||
                endpoint.ProductId != WiredProductId ||
                endpoint.UsagePage != WiredUsagePage ||
                endpoint.Usage != WiredUsage ||
                endpoint.FeatureReportLength != WiredFeatureLength)
            {
                throw new ArgumentException(
                    "Only the validated F87 Pro wired Feature Report endpoint is supported.",
                    "endpoint");
            }
        }
    }
}
