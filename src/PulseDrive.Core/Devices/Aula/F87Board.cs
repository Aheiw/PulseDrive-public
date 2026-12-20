using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using PulseDrive.Core.Profiles;
using PulseDrive.Core.Protocols.Aula;
using PulseDrive.Core.Transport;

namespace PulseDrive.Core.Devices.Aula
{
    public sealed class F87Board
    {
        internal static readonly int[] Sizes = { 4096, 512, 512, 384, 512, 128 };
        internal static readonly string[] Names = { "设备宏", "KEY", "FN1", "逐键颜色", "调色板", "灯效与设置" };
        private readonly byte[] _binding;
        private readonly byte[][] _data;
        private const string Magic = "PDF87B01";

        internal F87Board(HidEndpoint endpoint, byte[][] data) : this(Bind(endpoint), data) { }

        private F87Board(byte[] binding, byte[][] data)
        {
            if (binding.Length != 32 || data.Length != Sizes.Length ||
                data.Where((v, i) => v == null || v.Length != Sizes[i]).Any() ||
                !F87ProWiredFeatureCodec.HasMatrixSignature(data[1]) ||
                !F87ProWiredFeatureCodec.HasMatrixSignature(data[2]) ||
                !F87ProWiredFeatureCodec.HasRgbSignature(data[4]) ||
                !F87ProWiredFeatureCodec.HasLedSignature(data[5]))
                throw new InvalidDataException("F87 配置不完整或签名有误。");
            _binding = (byte[])binding.Clone();
            _data = data.Select(b => (byte[])b.Clone()).ToArray();
        }

        internal static byte[] Digest(byte[] bytes)
        {
            using (SHA256 hash = SHA256.Create()) return hash.ComputeHash(bytes);
        }

        private static byte[] Bind(HidEndpoint endpoint)
        {
            return Digest(Encoding.UTF8.GetBytes(endpoint.DevicePath.ToUpperInvariant() + "|" + endpoint.DescriptorIdentity));
        }

        internal void CheckBinding(HidEndpoint endpoint)
        {
            if (!_binding.SequenceEqual(Bind(endpoint))) throw new InvalidDataException("请使用原键盘和原 USB 接口。");
        }

        internal byte[] Block(int i) { return (byte[])_data[i].Clone(); }
        public byte[] Led { get { return Block(5); } }
        public byte[] Palette { get { return Block(4); } }
        public byte[] Colors { get { return Block(3); } }
        public byte[] Matrix(bool fn) { return Block(fn ? 2 : 1); }

        public string[] Changes(F87Board other)
        {
            if (other == null || !_binding.SequenceEqual(other._binding))
                throw new InvalidDataException("键盘备份与当前接口不匹配。");
            return Names.Where((name, i) => !_data[i].SequenceEqual(other._data[i])).ToArray();
        }

        public F87Board WithLed(byte[] led)
        {
            if (!F87ProWiredFeatureCodec.IsSafeLedUpdate(_data[5], led))
                throw new InvalidDataException("灯效包含未知修改。");
            F87Board next = new F87Board(_binding, _data);
            next._data[5] = (byte[])led.Clone();
            return next;
        }

        public F87Board WithColors(IDictionary<int, F87RgbColor> colors, bool activate)
        {
            F87Board next = activate ? WithLed(F87ProWiredLightingService.EditEffect(
                Led, 19, null, null, null, false)) : new F87Board(_binding, _data);
            next._data[3] = F87ProOfficialPerKeyColorCodec.CreateCandidate(Colors, colors);
            return next;
        }

        public F87Board WithPalette(byte[] palette)
        {
            if (!F87ProWiredFeatureCodec.IsSafeRgbUpdate(_data[4], palette))
                throw new InvalidDataException("调色板修改超出颜色槽范围。");
            F87Board next = new F87Board(_binding, _data);
            next._data[4] = (byte[])palette.Clone();
            return next;
        }

        public static bool BoardMouseAction(F87KeyAssignment assignment)
        {
            return assignment.Kind == F87KeyAssignmentKind.MouseButton &&
                (assignment.Value == "Back" || assignment.Value == "Forward" || assignment.Value == "DoubleClick");
        }

        public F87Board Assign(F87KeyAssignmentDraft draft, F87KeyAssignmentLayer layer,
            IList<int> selected, IEnumerable<F87Macro> library)
        {
            if (layer != F87KeyAssignmentLayer.Key && layer != F87KeyAssignmentLayer.Fn1)
                throw new ArgumentOutOfRangeException("layer");
            if (selected == null || selected.Count == 0 || selected.Distinct().Count() != selected.Count)
                throw new ArgumentException("请选择不同的键位。");
            F87Board next = new F87Board(_binding, _data);
            int matrix = layer == F87KeyAssignmentLayer.Fn1 ? 2 : 1;
            List<int> ordinary = new List<int>();
            foreach (int key in selected)
            {
                int slot = F87ProWiredKeyAssignmentCodec.GetMatrixSlot(key);
                F87KeyAssignment assignment = draft.Get(layer, key);
                if (assignment.Kind == F87KeyAssignmentKind.Builtin && assignment.Value == "ResetKeyboard")
                    throw new NotSupportedException("不允许配置设备重置动作。");
                if (BoardMouseAction(assignment))
                {
                    // OemDrv 48C7CB..48C7D9, direct mouse actions.
                    next._data[matrix] = F87ProWiredKeyAssignmentCodec.Apply(next._data[matrix], layer, key, assignment);
                    continue;
                }
                if (assignment.Kind != F87KeyAssignmentKind.Macro)
                {
                    ordinary.Add(key);
                    continue;
                }
                F87Macro[] matches = library.Where(m => m.Name == assignment.Value).ToArray();
                if (matches.Length != 1) throw new InvalidDataException("找不到唯一的宏：" + assignment.Value);
                next.BindMacro(matrix, slot, matches[0]);
            }
            if (ordinary.Count != 0)
            {
                F87ProWiredKeyAssignmentService.ValidateSelectedDraft(draft, layer, ordinary);
                int count;
                next._data[matrix] = F87ProWiredKeyAssignmentCodec.CreateDraftMatrix(
                    draft, layer, next._data[matrix], ordinary, out count);
            }
            return next;
        }

        internal static List<byte[]> Records(byte[] image)
        {
            if (image.All(b => b == 0) || image.All(b => b == 255)) return new List<byte[]>();
            int first = BitConverter.ToUInt16(image, 0);
            if (first == 0 || first % 4 != 0 || first > 400)
                throw new InvalidDataException("无法确认设备宏目录，已保留原始内容。");
            List<byte[]> records = F87OfficialDeviceMacroCodec.DecodeImage(image, first / 4)
                .Select(r => r.RawBytes).ToList();
            byte[] canonical = F87OfficialDeviceMacroCodec.CreateOfflineImage(records, image.Length);
            if (!canonical.SequenceEqual(image.Take(canonical.Length)))
                throw new InvalidDataException("无法确认宏槽的排列顺序。");
            return records;
        }

        private void BindMacro(int layer, int slot, F87Macro macro)
        {
            List<byte[]> records = Records(_data[0]);
            CheckReferences(records.Count);
            byte[] record = EncodeMacro(macro);
            int index = records.FindIndex(r => r.SequenceEqual(record));
            if (index < 0)
            {
                // A shared record must keep its old meaning on both layers.
                int previous = _data[layer][slot * 4] == 3 ? _data[layer][slot * 4 + 3] : -1;
                if (previous >= 0 && !ReferencedElsewhere(previous, layer, slot))
                {
                    index = previous;
                    records[index] = record;
                }
                else
                {
                    if (records.Count >= 100) throw new InvalidDataException("设备宏目录已满。");
                    index = records.Count;
                    records.Add(record);
                }
                byte[] image = F87OfficialDeviceMacroCodec.CreateOfflineImage(records, Sizes[0]);
                Buffer.BlockCopy(image, 0, _data[0], 0, image.Length);
            }
            if (macro.ExecutionCount > 255) throw new InvalidDataException("板载循环次数最多为 255。");
            byte mode = (byte)(macro.LoopMode == F87MacroLoopMode.UntilTriggerKeyReleased ? 2 :
                macro.LoopMode == F87MacroLoopMode.UntilAnyKeyPressed ? 4 : 1);
            byte repeat = (byte)(mode == 1 ? Math.Max(1, macro.ExecutionCount) : 1);
            Buffer.BlockCopy(new byte[] { 3, mode, repeat, (byte)index }, 0, _data[layer], slot * 4, 4);
        }

        private bool ReferencedElsewhere(int index, int layer, int slot)
        {
            for (int i = 1; i <= 2; i++)
                for (int j = 0; j < 127; j++)
                    if ((i != layer || j != slot) && _data[i][j * 4] == 3 && _data[i][j * 4 + 3] == index)
                        return true;
            return false;
        }

        internal void CheckReferences(int count)
        {
            for (int layer = 1; layer <= 2; layer++)
                for (int offset = 0; offset < 508; offset += 4)
                    if (_data[layer][offset] == 3 && _data[layer][offset + 3] >= count)
                        throw new InvalidDataException("键位引用了不存在的设备宏。");
        }

        // OemDrv 48CF6D: event type, pressed bit, 20-bit interval, usage.
        internal static byte[] EncodeMacro(F87Macro macro)
        {
            List<byte[]> events = new List<byte[]>();
            HashSet<int> held = new HashSet<int>();
            int last = 0;
            int eventTime = 0;
            foreach (F87MacroEvent item in macro.Events)
            {
                if (item.Action == F87MacroAction.Wait)
                {
                    if (events.Count == 0 || item.TimeMilliseconds < last)
                        throw new InvalidDataException("板载等待必须在事件之后。");
                    last = checked(item.TimeMilliseconds + item.Value);
                    continue;
                }
                if (item.TimeMilliseconds < last) throw new InvalidDataException("宏的等待时间与下一事件冲突。");
                if (events.Count > 0) SetInterval(events.Last(), item.TimeMilliseconds - eventTime);
                eventTime = item.TimeMilliseconds;
                byte kind, code;
                if (item.Action == F87MacroAction.HorizontalMove || item.Action == F87MacroAction.VerticalMove ||
                    item.Action == F87MacroAction.Wheel)
                {
                    if (item.Value == 0 || item.Value < -127 || item.Value > 127)
                        throw new InvalidDataException("单步位移应在 -127 到 127 之间且不能为零。");
                    kind = (byte)(item.Action == F87MacroAction.HorizontalMove ? 0x30 :
                        item.Action == F87MacroAction.VerticalMove ? 0x40 : 0x50);
                    code = unchecked((byte)item.Value);
                }
                else
                {
                    int button = F87MacroEvent.MouseButtons.IndexOf(item.Key);
                    code = button < 0 ? F87ProWiredKeyAssignmentCodec.MacroUsage(item.Key) : (byte)(1 << button);
                    bool down = item.Action == F87MacroAction.KeyDown;
                    int identity = button < 0 ? code : 256 + code;
                    if (!(down ? held.Add(identity) : held.Remove(identity)))
                        throw new InvalidDataException("宏有重复按下或多余释放。");
                    kind = (byte)((button >= 0 ? 32 : code >= 0xE0 ? 16 : 0) | (down ? 128 : 0));
                }
                events.Add(new byte[] { kind, 0, 0, code });
                last = item.TimeMilliseconds;
            }
            if (held.Count != 0 || events.Count == 0) throw new InvalidDataException("请补齐宏的按下和释放事件。");
            if (last > macro.DurationMilliseconds) throw new InvalidDataException("宏末尾等待超过了总时长。");
            SetInterval(events.Last(), macro.DurationMilliseconds - eventTime);
            return F87OfficialDeviceMacroCodec.PackDeviceRecord(macro.Name, events);
        }

        private static void SetInterval(byte[] data, int delay)
        {
            if (delay < 0 || delay > 0xFFFFF) throw new InvalidDataException("宏延迟超出设备范围。");
            data[0] |= (byte)(delay >> 16);
            data[1] = (byte)(delay >> 8);
            data[2] = (byte)delay;
        }

        internal byte[] Encode()
        {
            byte[] body = Encoding.ASCII.GetBytes(Magic).Concat(_binding).Concat(_data.SelectMany(b => b)).ToArray();
            return body.Concat(Digest(body)).ToArray();
        }

        internal static F87Board Decode(byte[] bytes)
        {
            if (bytes == null || bytes.Length != 72 + Sizes.Sum() || Encoding.ASCII.GetString(bytes, 0, 8) != Magic ||
                !Digest(bytes.Take(bytes.Length - 32).ToArray()).SequenceEqual(bytes.Skip(bytes.Length - 32)))
                throw new InvalidDataException("键盘备份损坏或版本不兼容。");
            int start = 40;
            byte[][] blocks = new byte[Sizes.Length][];
            for (int i = 0; i < blocks.Length; i++)
            {
                blocks[i] = new byte[Sizes[i]];
                Buffer.BlockCopy(bytes, start, blocks[i], 0, Sizes[i]);
                start += Sizes[i];
            }
            return new F87Board(bytes.Skip(8).Take(32).ToArray(), blocks);
        }

        public static F87Board Load(string path)
        {
            using (FileStream stream = File.OpenRead(path))
            using (BinaryReader reader = new BinaryReader(stream))
            {
                if (stream.Length != 72 + Sizes.Sum()) throw new InvalidDataException("键盘备份大小不匹配。");
                return Decode(reader.ReadBytes((int)stream.Length));
            }
        }

        public void Save(string path)
        {
            SaveNew(path, Encode());
            if (Changes(Load(path)).Length != 0) throw new IOException("备份落盘校验失败。");
        }

        internal static void SaveNew(string path, byte[] bytes)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)));
            using (FileStream file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None,
                4096, FileOptions.WriteThrough))
            {
                file.Write(bytes, 0, bytes.Length);
                file.Flush(true);
            }
        }
    }
}
