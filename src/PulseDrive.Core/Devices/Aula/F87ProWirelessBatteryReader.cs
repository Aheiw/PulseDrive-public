using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using PulseDrive.Core.Protocols.Aula;
using PulseDrive.Core.Transport;

namespace PulseDrive.Core.Devices.Aula
{
    public enum F87ProWirelessConnectionStage
    {
        ReceiverStatus,
        ConnectionNotification,
        ConnectionSettling,
        Identity
    }

    public sealed class F87ProWirelessConnectionTimeoutException : TimeoutException
    {
        internal F87ProWirelessConnectionTimeoutException(
            F87ProWirelessConnectionStage stage, byte? receiverStatus, Exception inner)
            : base("F87 receiver connection timed out at " + stage +
                "; no configuration command was sent.", inner)
        {
            Stage = stage;
            ReceiverStatus = receiverStatus;
        }

        public F87ProWirelessConnectionStage Stage { get; private set; }
        public byte? ReceiverStatus { get; private set; }
    }

    public sealed class F87ProWirelessConnectionObservation
    {
        private readonly byte[] _fingerprint;

        internal F87ProWirelessConnectionObservation(
            byte receiverStatus, bool notificationObserved, byte[] fingerprint)
        {
            ReceiverStatus = receiverStatus;
            ConnectionNotificationObserved = notificationObserved;
            _fingerprint = (byte[])fingerprint.Clone();
            ObservedAtUtc = DateTimeOffset.UtcNow;
        }

        public byte ReceiverStatus { get; private set; }
        public bool ConnectionNotificationObserved { get; private set; }
        public byte[] Fingerprint { get { return (byte[])_fingerprint.Clone(); } }
        public DateTimeOffset ObservedAtUtc { get; private set; }
    }

    public sealed class F87ProWirelessIdentityReader
    {
        private readonly IHidTransport _transport;

        public F87ProWirelessIdentityReader(IHidTransport transport)
        {
            if (transport == null) throw new ArgumentNullException("transport");
            _transport = transport;
        }

        public async Task<byte[]> ReadAsync(
            HidEndpoint endpoint, TimeSpan timeout, CancellationToken cancellationToken)
        {
            F87ProWirelessConnectionObservation observation =
                await ConnectAsync(endpoint, timeout, cancellationToken).ConfigureAwait(false);
            return observation.Fingerprint;
        }

        public async Task<F87ProWirelessConnectionObservation> ConnectAsync(
            HidEndpoint endpoint, TimeSpan timeout, CancellationToken cancellationToken)
        {
            Validate(endpoint, timeout, cancellationToken);
            Stopwatch elapsed = Stopwatch.StartNew();
            try
            {
                using (await DeviceTransactionGate.AcquireAsync(
                    endpoint, timeout, cancellationToken).ConfigureAwait(false))
                {
                    return await ConnectWithinTransactionAsync(
                        endpoint, Remaining(timeout, elapsed), cancellationToken).ConfigureAwait(false);
                }
            }
            catch (F87ProWirelessConnectionTimeoutException) { throw; }
            catch (TimeoutException error)
            {
                throw new F87ProWirelessConnectionTimeoutException(
                    F87ProWirelessConnectionStage.ReceiverStatus, null, error);
            }
        }

        // The caller owns DeviceTransactionGate through the subsequent configuration operation.
        internal async Task<F87ProWirelessConnectionObservation> ConnectWithinTransactionAsync(
            HidEndpoint endpoint, TimeSpan timeout, CancellationToken cancellationToken)
        {
            Validate(endpoint, timeout, cancellationToken);
            Stopwatch elapsed = Stopwatch.StartNew();
            byte? status = null;
            bool notificationObserved = false;
            F87ProWirelessConnectionStage stage = F87ProWirelessConnectionStage.ReceiverStatus;
            try
            {
                Func<byte[], bool> accept = delegate(byte[] report)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (!status.HasValue)
                    {
                        byte rawStatus;
                        if (!F87ProWirelessCodec.TryParseReceiverStatusReply(report, out rawStatus))
                        {
                            if (report != null && report.Length > 1 &&
                                (report[1] & 0x7F) == 0x07)
                                throw new InvalidDataException("Invalid F87 receiver status reply.");
                            return false;
                        }
                        status = rawStatus;
                        if (rawStatus != 0) return true;
                        stage = F87ProWirelessConnectionStage.ConnectionNotification;
                        return false;
                    }
                    byte state;
                    if (!F87ProWirelessCodec.TryParseConnectionNotification(report, out state) ||
                        state != 1) return false;
                    notificationObserved = true;
                    return true;
                };
                IFilteredHidTransport filtered = _transport as IFilteredHidTransport;
                if (filtered != null)
                {
                    await filtered.ExchangeUntilAsync(endpoint,
                        F87ProWirelessCodec.CreateReceiverStatusQuery(), accept,
                        Remaining(timeout, elapsed), cancellationToken).ConfigureAwait(false);
                }
                else
                {
                    byte[] reply = await _transport.ExchangeAsync(endpoint,
                        F87ProWirelessCodec.CreateReceiverStatusQuery(),
                        Remaining(timeout, elapsed), cancellationToken).ConfigureAwait(false);
                    if (!accept(reply))
                        throw new NotSupportedException(
                            "The receiver has not reached the identity-query stage; " +
                            "continuous filtered input is required to wait for its notification.");
                }
                if (!status.HasValue || (status.Value == 0 && !notificationObserved))
                    throw new InvalidDataException("Receiver readiness was not established.");
                // OemDrv 40BD5A waits 200ms after the notification, then
                // 40BD74 waits 20ms before the first identity query.
                stage = F87ProWirelessConnectionStage.ConnectionSettling;
                int delayMilliseconds = notificationObserved ? 220 : 20;
                if (Remaining(timeout, elapsed).TotalMilliseconds <= delayMilliseconds)
                    throw new TimeoutException("No time remains for the receiver settling interval.");
                await Task.Delay(delayMilliseconds, cancellationToken).ConfigureAwait(false);
                stage = F87ProWirelessConnectionStage.Identity;
                byte[] identityReply = filtered == null
                    ? await _transport.ExchangeAsync(endpoint,
                        F87ProWirelessCodec.CreateIdentityQuery(),
                        Remaining(timeout, elapsed), cancellationToken).ConfigureAwait(false)
                    : await filtered.ExchangeUntilAsync(endpoint,
                        F87ProWirelessCodec.CreateIdentityQuery(),
                        delegate(byte[] report)
                        {
                            cancellationToken.ThrowIfCancellationRequested();
                            return report != null && report.Length > 1 &&
                                (report[1] & 0x7F) == 0x05;
                        }, Remaining(timeout, elapsed), cancellationToken).ConfigureAwait(false);
                byte[] fingerprint;
                if (!F87ProWirelessCodec.TryParseIdentityReply(identityReply, out fingerprint))
                    throw new InvalidDataException(
                        "Invalid F87 receiver identity reply; status=0x" +
                        status.Value.ToString("X2") + ", notification=" + notificationObserved +
                        ", header=" + (identityReply == null ? "null" :
                            BitConverter.ToString(identityReply, 0, Math.Min(identityReply.Length, 5))) + ".");
                if (!F87ProWiredFeatureCodec.IsF87ProFingerprint(fingerprint))
                    throw new InvalidDataException("The receiver identity does not match the F87 Pro Psd.");
                return new F87ProWirelessConnectionObservation(
                    status.Value, notificationObserved, fingerprint);
            }
            catch (TimeoutException error)
            {
                throw new F87ProWirelessConnectionTimeoutException(stage, status, error);
            }
        }

        public async Task<byte> ReadStatusAsync(
            HidEndpoint endpoint, TimeSpan timeout, CancellationToken cancellationToken)
        {
            byte[] reply = await QueryAsync(endpoint,
                F87ProWirelessCodec.CreateReceiverStatusQuery(), timeout, cancellationToken)
                .ConfigureAwait(false);
            byte status;
            if (!F87ProWirelessCodec.TryParseReceiverStatusReply(reply, out status))
                throw new InvalidDataException("Invalid F87 receiver status reply.");
            return status;
        }

        private async Task<byte[]> QueryAsync(
            HidEndpoint endpoint, byte[] query, TimeSpan timeout,
            CancellationToken cancellationToken)
        {
            Validate(endpoint, timeout, cancellationToken);
            Stopwatch elapsed = Stopwatch.StartNew();
            using (await DeviceTransactionGate.AcquireAsync(
                endpoint, timeout, cancellationToken).ConfigureAwait(false))
            {
                TimeSpan remaining = timeout - elapsed.Elapsed;
                if (remaining <= TimeSpan.Zero) throw new TimeoutException("Receiver query deadline expired.");
                return await _transport.ExchangeAsync(endpoint, query,
                    remaining, cancellationToken).ConfigureAwait(false);
            }
        }

        private static void Validate(
            HidEndpoint endpoint, TimeSpan timeout, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (timeout <= TimeSpan.Zero) throw new ArgumentOutOfRangeException("timeout");
            if (!F87ProConnectionClassifier.HasConfirmedWirelessReportIds(endpoint))
                throw new ArgumentException(
                    "Confirmed input and output Report ID 13 capabilities are required.", "endpoint");
        }

        private static TimeSpan Remaining(TimeSpan timeout, Stopwatch elapsed)
        {
            TimeSpan remaining = timeout - elapsed.Elapsed;
            if (remaining <= TimeSpan.Zero) throw new TimeoutException("Receiver connection deadline expired.");
            return remaining;
        }
    }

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
                Stopwatch elapsed = Stopwatch.StartNew();
                byte[] response;
                using (await DeviceTransactionGate.AcquireAsync(
                    endpoint,
                    timeout,
                    cancellationToken).ConfigureAwait(false))
                {
                    TimeSpan remaining = Remaining(timeout, elapsed);
                    TimeSpan directLimit = remaining > TimeSpan.FromMilliseconds(1500)
                        ? TimeSpan.FromMilliseconds(700)
                        : remaining;
                    byte[] directResponse = null;
                    TimeoutException directTimeout = null;
                    try
                    {
                        directResponse = await _transport.ExchangeAsync(
                            endpoint,
                            F87ProWirelessCodec.CreateBatteryQuery(),
                            directLimit,
                            cancellationToken).ConfigureAwait(false);
                    }
                    catch (TimeoutException error)
                    {
                        directTimeout = error;
                    }
                    if (directTimeout == null)
                    {
                        response = directResponse;
                    }
                    else
                    {
                        TimeSpan afterDirect = Remaining(timeout, elapsed);
                        if (afterDirect <= TimeSpan.FromMilliseconds(800))
                        {
                            throw directTimeout;
                        }
                        await new F87ProWirelessIdentityReader(_transport)
                            .ConnectWithinTransactionAsync(endpoint, afterDirect, cancellationToken)
                            .ConfigureAwait(false);
                        response = await _transport.ExchangeAsync(
                            endpoint,
                            F87ProWirelessCodec.CreateBatteryQuery(),
                            Remaining(timeout, elapsed),
                            cancellationToken).ConfigureAwait(false);
                    }
                }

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
            return F87ProConnectionClassifier.IsWirelessReceiverEndpoint(endpoint) &&
                   endpoint.VendorId == VendorId &&
                   endpoint.ProductId == ProductId &&
                   endpoint.UsagePage == UsagePage &&
                   endpoint.Usage == Usage &&
                   endpoint.InputReportLength == ReportLength &&
                   endpoint.OutputReportLength == ReportLength;
        }

        private static TimeSpan Remaining(TimeSpan timeout, Stopwatch elapsed)
        {
            TimeSpan remaining = timeout - elapsed.Elapsed;
            if (remaining <= TimeSpan.Zero)
            {
                throw new TimeoutException("The wireless battery query timed out while waiting for the device.");
            }
            return remaining;
        }
    }

    public sealed class F87ProWirelessSettingsReader
    {
        private const ushort VendorId = 0x3554;
        private const ushort ProductId = 0xFA09;
        private const ushort UsagePage = 0xFF02;
        private const ushort Usage = 0x0002;
        private const int ReportLength = 20;
        private const int ResponseCount = 10;

        private readonly IHidTransport _transport;

        public F87ProWirelessSettingsReader(IHidTransport transport)
        {
            if (transport == null)
            {
                throw new ArgumentNullException("transport");
            }

            _transport = transport;
        }

        public async Task<byte[]> ReadAsync(
            HidEndpoint endpoint,
            TimeSpan timeout,
            CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (timeout <= TimeSpan.Zero)
            {
                throw new ArgumentOutOfRangeException("timeout");
            }
            if (!IsCandidateEndpoint(endpoint))
            {
                throw new ArgumentException(
                    "The selected interface does not match the observed F87 Pro wireless report descriptor.",
                    "endpoint");
            }

            Stopwatch elapsed = Stopwatch.StartNew();
            IList<byte[]> reports;
            using (await DeviceTransactionGate.AcquireAsync(
                endpoint,
                timeout,
                cancellationToken).ConfigureAwait(false))
            {
                reports = await _transport.ExchangeManyAsync(
                    endpoint,
                    F87ProWirelessCodec.CreateSettingsSnapshotQuery(),
                    ResponseCount,
                    Remaining(timeout, elapsed),
                    cancellationToken).ConfigureAwait(false);
            }

            byte[] snapshot;
            if (!F87ProWirelessCodec.TryAssembleSettingsSnapshot(reports, out snapshot))
            {
                throw new InvalidDataException(
                    "The wireless settings response did not contain ten consistent validated frames.");
            }

            return snapshot;
        }

        private static bool IsCandidateEndpoint(HidEndpoint endpoint)
        {
            return F87ProConnectionClassifier.IsWirelessReceiverEndpoint(endpoint) &&
                   endpoint.VendorId == VendorId &&
                   endpoint.ProductId == ProductId &&
                   endpoint.UsagePage == UsagePage &&
                   endpoint.Usage == Usage &&
                   endpoint.InputReportLength == ReportLength &&
                   endpoint.OutputReportLength == ReportLength;
        }

        private static TimeSpan Remaining(TimeSpan timeout, Stopwatch elapsed)
        {
            TimeSpan remaining = timeout - elapsed.Elapsed;
            if (remaining <= TimeSpan.Zero)
            {
                throw new TimeoutException("The wireless settings query timed out while waiting for the device.");
            }
            return remaining;
        }
    }
}
