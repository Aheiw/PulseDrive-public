using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using PulseDrive.Core.Protocols.Atk;
using PulseDrive.Core.Transport;

namespace PulseDrive.Core.Devices.Atk
{
    public sealed class DragonflyR1SeMouseMacroReader
    {
        private const ushort VendorId = 0x3554;
        private const ushort WiredProductId = 0xF58F;
        private const ushort UsagePage = 0xFF02;
        private const ushort Usage = 0x0002;

        private readonly IHidTransport _transport;

        public DragonflyR1SeMouseMacroReader(IHidTransport transport)
        {
            if (transport == null)
            {
                throw new ArgumentNullException("transport");
            }

            _transport = transport;
        }

        public async Task<IList<DragonflyR1SeMouseMacro>> ReadAsync(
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
                byte[] identityResponse = await _transport.ExchangeAsync(
                    endpoint, DragonflyR1SeIdentityCodec.CreateReadRequest(),
                    Remaining(timeout, elapsed), cancellationToken).ConfigureAwait(false);
                DragonflyR1SeDeviceIdentity identity;
                if (!DragonflyR1SeIdentityCodec.TryParseReadResponse(identityResponse, out identity) ||
                    !DragonflyR1SeIdentityCodec.IsSupportedSettingsIdentity(identity))
                {
                    throw new InvalidDataException(
                        "ATK macro reads require an official R1 SE or R1 SE+ identity.");
                }

                List<DragonflyR1SeMouseMacro> macros =
                    new List<DragonflyR1SeMouseMacro>(
                        DragonflyR1SeMouseMacroCodec.ReadableSlotCount);
                for (int slot = 0;
                    slot < DragonflyR1SeMouseMacroCodec.ReadableSlotCount;
                    slot++)
                {
                    IList<DragonflyR1SeMouseMacroReadBlock> headerPlan =
                        DragonflyR1SeMouseMacroCodec.CreateReadPlan(slot, 0);
                    byte[] header = await ReadBlockAsync(
                        endpoint,
                        headerPlan[0],
                        timeout,
                        elapsed,
                        cancellationToken).ConfigureAwait(false);
                    byte actionCount = header[0];
                    if (actionCount > DragonflyR1SeMouseMacroCodec.MaximumActionCount)
                    {
                        throw new InvalidDataException(
                            "The ATK macro slot reported an action count above the supported limit.");
                    }

                    IList<DragonflyR1SeMouseMacroReadBlock> plan =
                        DragonflyR1SeMouseMacroCodec.CreateReadPlan(slot, actionCount);
                    List<byte[]> actionBlocks = new List<byte[]>(plan.Count - 1);
                    for (int index = 1; index < plan.Count; index++)
                    {
                        actionBlocks.Add(await ReadBlockAsync(
                            endpoint,
                            plan[index],
                            timeout,
                            elapsed,
                            cancellationToken).ConfigureAwait(false));
                    }

                    DragonflyR1SeMouseMacro macro;
                    if (!DragonflyR1SeMouseMacroCodec.TryParseMacro(
                        slot,
                        actionCount,
                        actionBlocks,
                        out macro))
                    {
                        throw new InvalidDataException(
                            "The ATK macro slot data did not match its declared action count.");
                    }

                    macros.Add(macro);
                }

                return new ReadOnlyCollection<DragonflyR1SeMouseMacro>(macros);
            }
        }

        private async Task<byte[]> ReadBlockAsync(
            HidEndpoint endpoint,
            DragonflyR1SeMouseMacroReadBlock block,
            TimeSpan timeout,
            Stopwatch elapsed,
            CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            byte[] response = await _transport.ExchangeAsync(
                endpoint,
                DragonflyR1SeMouseMacroCodec.CreateReadRequest(block),
                Remaining(timeout, elapsed),
                cancellationToken).ConfigureAwait(false);

            byte[] data;
            if (!DragonflyR1SeMouseMacroCodec.TryParseReadResponse(
                response,
                block,
                out data))
            {
                throw new InvalidDataException(
                    String.Format(
                        "ATK macro EEPROM response failed validation at address 0x{0:X4}.",
                        block.Address));
            }

            return data;
        }

        private static TimeSpan Remaining(TimeSpan timeout, Stopwatch elapsed)
        {
            TimeSpan remaining = timeout - elapsed.Elapsed;
            if (remaining <= TimeSpan.Zero)
            {
                throw new TimeoutException("The ATK macro read exceeded its transaction deadline.");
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
                endpoint.ProductId != WiredProductId ||
                endpoint.UsagePage != UsagePage ||
                endpoint.Usage != Usage ||
                endpoint.InputReportLength != DragonflyR1SeMouseMacroCodec.ReportLength ||
                endpoint.OutputReportLength != DragonflyR1SeMouseMacroCodec.ReportLength ||
                endpoint.FeatureReportLength != 0)
            {
                throw new InvalidOperationException(
                    "ATK macro reads are limited to the observed 17-byte FF02 input/output candidate.");
            }
        }
    }
}
