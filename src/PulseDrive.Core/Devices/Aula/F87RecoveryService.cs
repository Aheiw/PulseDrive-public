using System;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using PulseDrive.Core.Transport;

namespace PulseDrive.Core.Devices.Aula
{
    public enum F87RecoveryKind { None, Keys, Lighting, Palette, Colors, Wireless, Board }

    public sealed class F87RecoveryService
    {
        private readonly IHidFeatureReportTransport _transport;
        private readonly string _keys;
        private readonly string _backups;

        public F87RecoveryService(IHidFeatureReportTransport transport, string keys, string backups)
        {
            if (transport == null) throw new ArgumentNullException("transport");
            _transport = transport;
            _keys = Path.GetFullPath(keys);
            _backups = Path.GetFullPath(backups);
        }

        public F87RecoveryKind Inspect(HidEndpoint endpoint)
        {
            string path = DeviceWriteRecovery.PendingPath(endpoint);
            if (path == null) return F87RecoveryKind.None;
            bool keys = String.Equals(Path.GetDirectoryName(path), _keys, StringComparison.OrdinalIgnoreCase)
                && path.EndsWith(".recovery-required.txt", StringComparison.OrdinalIgnoreCase);
            if (!keys && (!String.Equals(Path.GetDirectoryName(path), _backups, StringComparison.OrdinalIgnoreCase)
                || !path.EndsWith(".recovery", StringComparison.OrdinalIgnoreCase)))
                throw new InvalidDataException("Recovery file does not belong to this profile.");
            DeviceWriteRecovery.AssertRecoveryOwner(endpoint, path);
            if (new FileInfo(path).Length > 65536) throw new InvalidDataException("Recovery file is too large.");
            string[] fields = File.ReadAllLines(path, Encoding.UTF8);
            if (fields.Length < 2 || fields[1] != (keys ? "Descriptor=" : "") + endpoint.DescriptorIdentity)
                throw new InvalidDataException("Recovery descriptor does not match.");
            if (keys && fields[0] == "PulseDrive F87 recovery required") return F87RecoveryKind.Keys;
            if (!keys)
            {
                switch (fields[0])
                {
                    case "PulseDrive F87 LED recovery": return F87RecoveryKind.Lighting;
                    case "PulseDrive F87 palette recovery": return F87RecoveryKind.Palette;
                    case "PulseDrive F87 colors recovery": return F87RecoveryKind.Colors;
                    case "PulseDrive F87 wireless recovery": return F87RecoveryKind.Wireless;
                    case "PulseDrive F87 board recovery": return F87RecoveryKind.Board;
                }
            }
            throw new InvalidDataException("Unrecognized pending transaction.");
        }

        public async Task RecoverAsync(HidEndpoint endpoint, F87RecoveryKind expected, TimeSpan timeout,
            CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            string path = DeviceWriteRecovery.PendingPath(endpoint);
            if (path == null || Inspect(endpoint) != expected)
                throw new InvalidOperationException("The pending recovery has changed.");
            switch (expected)
            {
                case F87RecoveryKind.Board:
                    await new F87BoardService(_transport, _backups)
                        .RecoverAsync(endpoint, path, timeout, token).ConfigureAwait(false);
                    break;
                case F87RecoveryKind.Wireless:
                    IHidTransport wireless = _transport as IHidTransport;
                    if (wireless == null) throw new NotSupportedException("Wireless transport is unavailable.");
                    await new F87ProWirelessControlService(wireless, _backups)
                        .RecoverAsync(endpoint, timeout, token).ConfigureAwait(false);
                    break;
                case F87RecoveryKind.Keys:
                    await new F87ProWiredKeyAssignmentService(_transport, _keys)
                        .RecoverInterruptedApplyAsync(endpoint, timeout, token).ConfigureAwait(false);
                    break;
                case F87RecoveryKind.Lighting:
                    await new F87ProWiredLightingService(_transport, _backups)
                        .RecoverInterruptedApplyAsync(endpoint, path, timeout, token).ConfigureAwait(false);
                    break;
                case F87RecoveryKind.Palette:
                    await new F87ProWiredRgbLightingService(_transport, _backups)
                        .RecoverInterruptedApplyAsync(endpoint, path, timeout, token).ConfigureAwait(false);
                    break;
                case F87RecoveryKind.Colors:
                    await new F87ProWiredKeyColorService(_transport, _backups)
                        .RecoverAsync(endpoint, path, timeout, token).ConfigureAwait(false);
                    break;
                default: throw new InvalidOperationException("No supported recovery is pending.");
            }
        }
    }
}
