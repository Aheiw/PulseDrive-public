using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using PulseDrive.Core.Protocols.Atk;
using PulseDrive.Core.Transport;

namespace PulseDrive.Core.Devices.Atk
{
    public sealed class DragonflyR1SeRawRegion
    {
        internal DragonflyR1SeRawRegion(int address, int length)
        {
            Address = address;
            Length = length;
        }

        public int Address { get; private set; }
        public int Length { get; private set; }
    }

    // This is an explicit layout, not a whole-EEPROM or firmware image.
    public static class DragonflyR1SeRawLayout
    {
        private static readonly IList<DragonflyR1SeRawRegion> Regions = CreateRegions();
        public static IList<DragonflyR1SeRawRegion> ConfigurationRegions { get { return Regions; } }

        private static IList<DragonflyR1SeRawRegion> CreateRegions()
        {
            List<DragonflyR1SeRawRegion> regions = new List<DragonflyR1SeRawRegion>();
            regions.Add(new DragonflyR1SeRawRegion(0, 6));
            regions.Add(new DragonflyR1SeRawRegion(0x0A, 2));
            for (int address = 0x0C; address <= 0x4C; address += 8)
                regions.Add(new DragonflyR1SeRawRegion(address, 8));
            // Reserved/model-dependent light values are preserved without enabling their setters.
            regions.Add(new DragonflyR1SeRawRegion(0x54, 10));
            regions.Add(new DragonflyR1SeRawRegion(0x5E, 2));
            for (int address = 0x60; address <= 0x70; address += 8)
                regions.Add(new DragonflyR1SeRawRegion(address, 8));
            regions.Add(new DragonflyR1SeRawRegion(0xA9, 10));
            regions.Add(new DragonflyR1SeRawRegion(0xB3, 10));
            regions.Add(new DragonflyR1SeRawRegion(0xBD, 4));
            for (int slot = 0; slot < 6; slot++)
                regions.Add(new DragonflyR1SeRawRegion(0x100 + slot * 0x20, 20));
            for (int slot = 0; slot < 7; slot++)
                regions.Add(new DragonflyR1SeRawRegion(
                    DragonflyR1SeMouseMacroCodec.GetReadableSlotAddress(slot), 384));
            return new ReadOnlyCollection<DragonflyR1SeRawRegion>(regions);
        }

        internal static IList<DragonflyR1SeRawRegion> Chunks()
        {
            List<DragonflyR1SeRawRegion> chunks = new List<DragonflyR1SeRawRegion>();
            foreach (DragonflyR1SeRawRegion region in Regions)
            {
                if (region.Address < 0x300)
                {
                    AddChunks(chunks, region.Address, 0, region.Length);
                    continue;
                }

                AddChunks(chunks, region.Address, 0, DragonflyR1SeMouseMacroCodec.CountOffset);
                chunks.Add(new DragonflyR1SeRawRegion(
                    region.Address + DragonflyR1SeMouseMacroCodec.CountOffset, 1));
                AddChunks(chunks, region.Address, DragonflyR1SeMouseMacroCodec.ActionsOffset,
                    region.Length - DragonflyR1SeMouseMacroCodec.ActionsOffset);
            }
            return chunks;
        }

        internal static IList<DragonflyR1SeRawRegion> LegacyChunks()
        {
            List<DragonflyR1SeRawRegion> chunks = new List<DragonflyR1SeRawRegion>();
            foreach (DragonflyR1SeRawRegion region in Regions)
                AddChunks(chunks, region.Address, 0, region.Length);
            return chunks;
        }

        private static void AddChunks(
            IList<DragonflyR1SeRawRegion> chunks,
            int address,
            int offset,
            int length)
        {
            for (int consumed = 0; consumed < length; consumed += 10)
                chunks.Add(new DragonflyR1SeRawRegion(
                    address + offset + consumed, Math.Min(10, length - consumed)));
        }

        internal static byte[] Request(byte command, int address, int length, byte[] data)
        {
            if ((command != 7 && command != 8) || address < 0 || address > 65535 ||
                length < 1 || length > 10 || address + length > 65536 ||
                (command == 7 && (data == null || data.Length != length)))
                throw new ArgumentException("Invalid bounded EEPROM frame.");
            byte[] frame = new byte[17];
            frame[0] = 8;
            frame[1] = command;
            frame[3] = (byte)(address >> 8);
            frame[4] = (byte)address;
            frame[5] = (byte)length;
            if (data != null) Buffer.BlockCopy(data, 0, frame, 6, length);
            SetChecksum(frame);
            return frame;
        }

        internal static bool ValidFrame(byte[] frame, byte command, int address, int length)
        {
            if (frame == null || frame.Length != 17 || frame[0] != 8 ||
                frame[1] != command || frame[2] != 0 ||
                frame[3] != (byte)(address >> 8) || frame[4] != (byte)address ||
                frame[5] != length) return false;
            return ValidChecksum(frame);
        }

        internal static bool ValidChecksum(byte[] frame)
        {
            int sum = 0;
            foreach (byte value in frame) sum += value;
            return (sum & 255) == 0x55;
        }

        internal static void SetChecksum(byte[] frame)
        {
            int sum = 0;
            for (int i = 0; i < frame.Length - 1; i++) sum += frame[i];
            frame[frame.Length - 1] = unchecked((byte)(0x55 - sum));
        }
    }

    public sealed class DragonflyR1SeRawBackup
    {
        private readonly byte[] _endpointHash;
        private readonly byte[][] _metadata;
        private readonly IList<byte[]> _frames;
        private readonly IList<DragonflyR1SeRawRegion> _chunks;
        private readonly int _formatVersion;

        internal DragonflyR1SeRawBackup(
            byte[] endpointHash, long utcTicks, byte[][] metadata, IList<byte[]> frames)
            : this(endpointHash, utcTicks, metadata, frames, DragonflyR1SeRawLayout.Chunks(), 2)
        {
        }

        internal DragonflyR1SeRawBackup(
            byte[] endpointHash,
            long utcTicks,
            byte[][] metadata,
            IList<byte[]> frames,
            IList<DragonflyR1SeRawRegion> chunks,
            int formatVersion)
        {
            if (endpointHash == null || endpointHash.Length != 32 ||
                utcTicks < DateTime.MinValue.Ticks || utcTicks > DateTime.MaxValue.Ticks ||
                metadata == null || metadata.Length != 5 ||
                (formatVersion != 1 && formatVersion != 2))
                throw new InvalidDataException("Invalid ATK backup metadata.");
            DragonflyR1SeDeviceIdentity identity;
            byte major, minor, profile, status;
            if (!DragonflyR1SeIdentityCodec.TryParseReadResponse(metadata[0], out identity) ||
                identity.RawStatusCode != 0 ||
                !DragonflyR1SeIdentityCodec.IsSupportedSettingsIdentity(identity) ||
                !DragonflyR1SeDeviceInfoCodec.TryParseFirmwareVersionResponse(
                    metadata[1], out major, out minor, out status) || status != 0 ||
                !DragonflyR1SeDeviceInfoCodec.TryParseCurrentConfigIndexResponse(
                    metadata[2], out profile, out status) || status != 0)
                throw new InvalidDataException("ATK backup identity, version, or profile is invalid.");
            for (int i = 3; i < 5; i++)
                if (metadata[i] == null || metadata[i].Length != 17 || metadata[i][0] != 8 ||
                    metadata[i][1] != (i == 3 ? 0x17 : 0x19) ||
                    (metadata[i][2] != 0 && !(i == 4 && metadata[i][2] == 1)) ||
                    !DragonflyR1SeRawLayout.ValidChecksum(metadata[i]))
                    throw new InvalidDataException("ATK backup auxiliary configuration response is invalid.");
            if (frames == null || frames.Count != chunks.Count)
                throw new InvalidDataException("A complete ATK configuration and seven full slots are required.");
            List<byte[]> copies = new List<byte[]>(frames.Count);
            for (int i = 0; i < frames.Count; i++)
            {
                if (!DragonflyR1SeRawLayout.ValidFrame(
                    frames[i], 8, chunks[i].Address, chunks[i].Length))
                    throw new InvalidDataException("Missing, reordered, duplicate, or invalid ATK backup frame.");
                copies.Add((byte[])frames[i].Clone());
            }
            _endpointHash = (byte[])endpointHash.Clone();
            _metadata = CloneMetadata(metadata);
            _frames = new ReadOnlyCollection<byte[]>(copies);
            _chunks = new ReadOnlyCollection<DragonflyR1SeRawRegion>(
                new List<DragonflyR1SeRawRegion>(chunks));
            _formatVersion = formatVersion;
            CapturedUtc = new DateTime(utcTicks, DateTimeKind.Utc);
            Identity = identity;
            FirmwareMajor = major;
            FirmwareMinor = minor;
            ProfileIndex = profile;
        }

        public DateTime CapturedUtc { get; private set; }
        public DragonflyR1SeDeviceIdentity Identity { get; private set; }
        public byte FirmwareMajor { get; private set; }
        public byte FirmwareMinor { get; private set; }
        public byte ProfileIndex { get; private set; }
        public bool? FarDistance { get { return _metadata[3][6] > 1 ? (bool?)null : _metadata[3][6] == 1; } }
        public int ObservedFrameCount { get { return _frames.Count; } }
        public byte[] CopyFarDistanceReport() { return (byte[])_metadata[3].Clone(); }
        public byte[] CopyDongleLightReport() { return (byte[])_metadata[4].Clone(); }

        public byte[] CopyRegion(int address)
        {
            foreach (DragonflyR1SeRawRegion region in DragonflyR1SeRawLayout.ConfigurationRegions)
            {
                if (region.Address == address)
                {
                    byte[] data = new byte[region.Length];
                    for (int frame = 0; frame < _chunks.Count; frame++)
                    {
                        DragonflyR1SeRawRegion chunk = _chunks[frame];
                        int offset = chunk.Address - region.Address;
                        if (offset < 0 || offset + chunk.Length > region.Length) continue;
                        Buffer.BlockCopy(_frames[frame], 6, data, offset, chunk.Length);
                    }
                    return data;
                }
            }
            throw new ArgumentOutOfRangeException("address");
        }

        internal bool MatchesEndpoint(HidEndpoint endpoint)
        {
            return Equal(_endpointHash, EndpointHash(endpoint));
        }

        public bool SameDeviceState(DragonflyR1SeRawBackup other)
        {
            if (!SameDevice(other) || !SameAuxiliary(other)) return false;
            foreach (DragonflyR1SeRawRegion region in DragonflyR1SeRawLayout.ConfigurationRegions)
                if (!Equal(CopyRegion(region.Address), other.CopyRegion(region.Address))) return false;
            return true;
        }

        internal bool SameAuxiliary(DragonflyR1SeRawBackup other, bool exceptFar = false)
        {
            if (other == null) return false;
            for (int frame = 3; frame < 5; frame++)
                for (int offset = exceptFar && frame == 3 ? 7 : 6; offset < 16; offset++)
                    if (_metadata[frame][offset] != other._metadata[frame][offset]) return false;
            return true;
        }

        internal bool SameDevice(DragonflyR1SeRawBackup other, bool exceptProfile = false)
        {
            return other != null && Equal(_endpointHash, other._endpointHash) &&
                Identity.Cid == other.Identity.Cid && Identity.Mid == other.Identity.Mid &&
                FirmwareMajor == other.FirmwareMajor && FirmwareMinor == other.FirmwareMinor &&
                (exceptProfile || ProfileIndex == other.ProfileIndex);
        }

        internal byte[] CopyEndpointHash() { return (byte[])_endpointHash.Clone(); }
        internal int FormatVersion { get { return _formatVersion; } }
        internal byte[][] CopyMetadata() { return CloneMetadata(_metadata); }
        internal IList<byte[]> CopyFrames()
        {
            List<byte[]> copy = new List<byte[]>();
            foreach (byte[] frame in _frames) copy.Add((byte[])frame.Clone());
            return copy;
        }

        internal static byte[] EndpointHash(HidEndpoint endpoint)
        {
            if (endpoint == null) throw new ArgumentNullException("endpoint");
            using (SHA256 hash = SHA256.Create())
                return hash.ComputeHash(Encoding.UTF8.GetBytes(
                    endpoint.DevicePath.ToUpperInvariant() + "|" + endpoint.DescriptorIdentity));
        }

        internal static bool Equal(byte[] left, byte[] right)
        {
            if (left == null || right == null || left.Length != right.Length) return false;
            for (int i = 0; i < left.Length; i++) if (left[i] != right[i]) return false;
            return true;
        }

        private static byte[][] CloneMetadata(byte[][] source)
        {
            byte[][] result = new byte[source.Length][];
            for (int i = 0; i < source.Length; i++) result[i] = (byte[])source[i].Clone();
            return result;
        }
    }

    public static class DragonflyR1SeRawBackupFile
    {
        private static readonly byte[] Magic = Encoding.ASCII.GetBytes("PDR1RAW1");
        private static readonly byte[] CurrentMagic = Encoding.ASCII.GetBytes("PDR1RAW2");
        public const int MaximumFileLength = 16384;

        public static byte[] Encode(DragonflyR1SeRawBackup backup)
        {
            if (backup == null) throw new ArgumentNullException("backup");
            using (MemoryStream stream = new MemoryStream())
            using (BinaryWriter writer = new BinaryWriter(stream))
            {
                writer.Write(backup.FormatVersion == 1 ? Magic : CurrentMagic);
                writer.Write(backup.CapturedUtc.Ticks);
                writer.Write(backup.CopyEndpointHash());
                foreach (byte[] frame in backup.CopyMetadata()) writer.Write(frame);
                writer.Write(backup.ObservedFrameCount);
                foreach (byte[] frame in backup.CopyFrames()) writer.Write(frame);
                writer.Flush();
                return AppendDigest(stream.ToArray());
            }
        }

        public static DragonflyR1SeRawBackup Decode(byte[] bytes)
        {
            byte[] body = ValidateDigest(bytes, MaximumFileLength);
            using (MemoryStream stream = new MemoryStream(body, false))
            using (BinaryReader reader = new BinaryReader(stream))
            {
                byte[] fileMagic = reader.ReadBytes(8);
                int formatVersion = DragonflyR1SeRawBackup.Equal(fileMagic, Magic) ? 1 :
                    DragonflyR1SeRawBackup.Equal(fileMagic, CurrentMagic) ? 2 : 0;
                if (formatVersion == 0)
                    throw new InvalidDataException("Unsupported ATK raw backup format.");
                IList<DragonflyR1SeRawRegion> chunks = formatVersion == 1
                    ? DragonflyR1SeRawLayout.LegacyChunks()
                    : DragonflyR1SeRawLayout.Chunks();
                long ticks = reader.ReadInt64();
                byte[] binding = reader.ReadBytes(32);
                byte[][] metadata = { reader.ReadBytes(17), reader.ReadBytes(17), reader.ReadBytes(17),
                    reader.ReadBytes(17), reader.ReadBytes(17) };
                int count = reader.ReadInt32();
                if (count != chunks.Count ||
                    stream.Length - stream.Position != count * 17)
                    throw new InvalidDataException("Incomplete or oversized ATK raw backup.");
                List<byte[]> frames = new List<byte[]>(count);
                for (int i = 0; i < count; i++) frames.Add(reader.ReadBytes(17));
                return new DragonflyR1SeRawBackup(binding, ticks, metadata, frames, chunks, formatVersion);
            }
        }

        public static DragonflyR1SeRawBackup Load(string path)
        {
            return Decode(ReadBounded(path, MaximumFileLength));
        }

        public static void Save(string path, DragonflyR1SeRawBackup backup)
        {
            byte[] bytes = Encode(backup);
            AtomicWrite(path, bytes, false);
            if (!DragonflyR1SeRawBackup.Equal(bytes, ReadBounded(path, MaximumFileLength)))
                throw new IOException("The durable ATK backup did not match its saved bytes.");
            Load(path);
        }

        internal static byte[] AppendDigest(byte[] body)
        {
            using (SHA256 sha = SHA256.Create())
            {
                byte[] result = new byte[body.Length + 32];
                Buffer.BlockCopy(body, 0, result, 0, body.Length);
                Buffer.BlockCopy(sha.ComputeHash(body), 0, result, body.Length, 32);
                return result;
            }
        }

        internal static byte[] ValidateDigest(byte[] bytes, int limit)
        {
            if (bytes == null || bytes.Length < 40 || bytes.Length > limit)
                throw new InvalidDataException("Invalid ATK file size.");
            byte[] body = new byte[bytes.Length - 32];
            byte[] digest = new byte[32];
            Buffer.BlockCopy(bytes, 0, body, 0, body.Length);
            Buffer.BlockCopy(bytes, body.Length, digest, 0, 32);
            using (SHA256 sha = SHA256.Create())
                if (!DragonflyR1SeRawBackup.Equal(sha.ComputeHash(body), digest))
                    throw new InvalidDataException("ATK file integrity check failed.");
            return body;
        }

        internal static byte[] ReadBounded(string path, int limit)
        {
            using (FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                if (stream.Length < 40 || stream.Length > limit)
                    throw new InvalidDataException("Invalid ATK file size.");
                byte[] bytes = new byte[(int)stream.Length];
                int offset = 0;
                while (offset < bytes.Length)
                {
                    int count = stream.Read(bytes, offset, bytes.Length - offset);
                    if (count == 0) throw new EndOfStreamException();
                    offset += count;
                }
                return bytes;
            }
        }

        internal static void AtomicWrite(string path, byte[] bytes, bool replace)
        {
            string absolute = Path.GetFullPath(path);
            Directory.CreateDirectory(Path.GetDirectoryName(absolute));
            string temporary = absolute + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                using (FileStream stream = new FileStream(temporary, FileMode.CreateNew,
                    FileAccess.Write, FileShare.None, 4096, FileOptions.WriteThrough))
                {
                    stream.Write(bytes, 0, bytes.Length);
                    stream.Flush(true);
                }
                if (replace && File.Exists(absolute)) File.Replace(temporary, absolute, null);
                else File.Move(temporary, absolute);
            }
            finally
            {
                if (File.Exists(temporary)) File.Delete(temporary);
            }
        }
    }
}
