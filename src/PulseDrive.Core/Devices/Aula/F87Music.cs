using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using PulseDrive.Core.Transport;
using Codec = PulseDrive.Core.Protocols.Aula.F87ProWiredFeatureCodec;

namespace PulseDrive.Core.Devices.Aula
{
    // Official 23-band FFT + dB + ring-buffer spectrum processor matching OemDrv.exe (0x004829C0..0x00482F20, 0x00455DC0).
    public sealed class F87OfficialSpectrumProcessor
    {
        public static readonly int[] OfficialBandsHz =
        {
            30, 60, 100, 160, 240, 300, 350, 400, 440, 500, 600, 800,
            1000, 1500, 2000, 2600, 3000, 4000, 6000, 8000, 10000, 14000, 16000
        };

        private const int FftSize = 2048;
        private const double Pcm16ReferenceSquared = 1073676289.0; // 32767^2
        private readonly double _gain;
        private readonly int[][] _ring;
        private int _ringIndex;
        private int _ringCount;

        public F87OfficialSpectrumProcessor(double gain, int windowFrames)
        {
            if (gain < 0 || gain > 8) throw new ArgumentOutOfRangeException("gain");
            int size = Math.Max(1, Math.Min(16, windowFrames));
            _gain = gain;
            _ring = new int[size][];
            for (int i = 0; i < size; i++) _ring[i] = new int[OfficialBandsHz.Length];
        }

        public int[] ProcessPcmFloat(float[] samples, int sampleCount, int channels, int sampleRate)
        {
            int[] raw = new int[OfficialBandsHz.Length];
            if (samples != null && sampleCount > 0 && channels > 0 && sampleRate > 0)
            {
                double[] re = new double[FftSize];
                double[] im = new double[FftSize];
                int frames = Math.Min(FftSize, sampleCount / channels);
                for (int i = 0; i < frames; i++)
                {
                    double sum = 0;
                    for (int ch = 0; ch < channels; ch++) sum += samples[i * channels + ch];
                    // Hann window + float32 -> 16-bit PCM scale (* 32767.0)
                    double w = 0.5 * (1.0 - Math.Cos(2.0 * Math.PI * i / (FftSize - 1)));
                    re[i] = (sum / channels) * 32767.0 * w;
                }
                FftInPlace(re, im);

                for (int b = 0; b < OfficialBandsHz.Length; b++)
                {
                    int bin = (int)Math.Round(OfficialBandsHz[b] * (double)FftSize / sampleRate);
                    if (bin < 1) bin = 1;
                    if (bin >= FftSize / 2) bin = FftSize / 2 - 1;
                    double magSq = re[bin] * re[bin] + im[bin] * im[bin];
                    if (magSq < 1.0) magSq = 1.0;
                    double db = 20.0 * Math.Log10(magSq / Pcm16ReferenceSquared);
                    // Map [-60 dB .. 0 dB] -> [0 .. 100], then scale by gain
                    double scaled = (db + 60.0) * (100.0 / 60.0) * _gain;
                    if (scaled < 0) scaled = 0;
                    if (scaled > 100) scaled = 100;
                    raw[b] = (int)Math.Round(scaled);
                }
            }

            Array.Copy(raw, _ring[_ringIndex], OfficialBandsHz.Length);
            _ringIndex = (_ringIndex + 1) % _ring.Length;
            if (_ringCount < _ring.Length) _ringCount++;

            int[] avg = new int[OfficialBandsHz.Length];
            for (int b = 0; b < OfficialBandsHz.Length; b++)
            {
                int sum = 0;
                for (int f = 0; f < _ringCount; f++) sum += _ring[f][b];
                avg[b] = Math.Max(0, Math.Min(100, sum / _ringCount));
            }
            return avg;
        }

        private static void FftInPlace(double[] re, double[] im)
        {
            int n = re.Length;
            for (int i = 1, j = 0; i < n; i++)
            {
                int bit = n >> 1;
                for (; (j & bit) != 0; bit >>= 1) j ^= bit;
                j ^= bit;
                if (i < j)
                {
                    double tr = re[i]; re[i] = re[j]; re[j] = tr;
                    double ti = im[i]; im[i] = im[j]; im[j] = ti;
                }
            }
            for (int len = 2; len <= n; len <<= 1)
            {
                double ang = -2.0 * Math.PI / len;
                double wLenRe = Math.Cos(ang);
                double wLenIm = Math.Sin(ang);
                for (int i = 0; i < n; i += len)
                {
                    double wRe = 1.0, wIm = 0.0;
                    int half = len >> 1;
                    for (int j = 0; j < half; j++)
                    {
                        double uRe = re[i + j], uIm = im[i + j];
                        double vRe = re[i + j + half] * wRe - im[i + j + half] * wIm;
                        double vIm = re[i + j + half] * wIm + im[i + j + half] * wRe;
                        re[i + j] = uRe + vRe;
                        im[i + j] = uIm + vIm;
                        re[i + j + half] = uRe - vRe;
                        im[i + j + half] = uIm - vIm;
                        double nextRe = wRe * wLenRe - wIm * wLenIm;
                        wIm = wRe * wLenIm + wIm * wLenRe;
                        wRe = nextRe;
                    }
                }
            }
        }
    }

    public sealed class F87Music
    {
        private static readonly int[] OfficialPalette =
        {
            0x0000FF, 0xFF00FF, 0x00FFFF, 0xFFFF00, 0xFF0000, 0x00FF00, 0x0080FF
        };

        private static readonly string[] AudioBarRows =
        {
            "ctrl,win:shift:caps:tab,q:~,1:esc",
            "alt:z,x:a,s:q,w:2,3:f1,f2",
            "c,v:d,f:e,r:4,5:f3,f4",
            "space:b:g,h:t,y:6,7:f5,f6",
            "n,m:j,k:u,i:8,9:f7",
            "ralt:<,>:l:o,p:0:f8",
            "fn:?:;,':p,[:-,=:f9,f10",
            "app,rctrl:rshift:enter:],|:back:f11,f12",
            "left:left:left:del:ins:print",
            "down:up:up:end:home:scroll",
            "right:right:right:pgdn:pgup:pause"
        };

        private static readonly string[] FlowerRings =
        {
            "U",
            "7,8,Y,I,H,J",
            "F6,6,T,G,B,N,M,K,O,9",
            "F5,5,R,F,V,space,<,L,P,0,F7",
            "F4,4,E,D,C,>,;,[,-,F8",
            "F3,3,W,S,X,RAlt,?,',],=,F9",
            "F2,2,Q,A,Z,alt,fn,app,rctrl,rshift,enter,|,back,F10,F11",
            "F1,left,up,end,home,ins,F12,print",
            "1,down,right,pgdn,pgup,scroll,pause"
        };

        private static readonly string[] StreamColumns =
        {
            "esc,~,tab,caps,shift,ctrl,win",
            "1,Q,A,Z,alt",
            "f1,2,W,S,X",
            "f2,3,E,D,C",
            "F3,4,R,F,V",
            "F4,5,T,G,B,space",
            "6,Y,H,N",
            "f5,7,U,J,M",
            "f6,8,I,K,<",
            "f7,9,O,L,>,ralt",
            "f8,0,P,;,?,fn",
            "f9,-,[,',app,f10,=,]",
            "f11,f12,back,|,enter,rshift,rctrl",
            "print,ins,del,left",
            "scroll,home,end,up,down",
            "pause,pgup,pgdn,right"
        };

        private static readonly Dictionary<string, F87ProKeyboardLayoutKey> KeysByToken = BuildTokenMap();
        private static readonly List<List<byte[]>> AudioBarZones = ParseColonZones(AudioBarRows);
        private static readonly List<byte[]> FlowerZones = ParseCommaZones(FlowerRings);
        private static readonly List<byte[]> StreamZones = ParseCommaZones(StreamColumns);

        private readonly int _mode;
        private readonly int? _rgb;
        private readonly double _gain;
        private readonly double _smooth;
        private readonly int[] _rippleHistory = new int[23];
        private readonly int[] _dropPos = new int[20];
        private readonly int[] _dropActive = new int[20];
        private int _tick;
        private int _rainbowPhase;
        private int _rainbowTicks;
        private int _decayLevel;
        private int _prevBand1;
        private int _prevRising1;
        private int _prevBand2;
        private int _prevRising2;
        private int _flashFrames;
        private int _bloomX1, _bloomY1, _bloomX2, _bloomY2;
        private int _bloomColor = 0xFF0000;
        private int _rayAngle = 360;
        private int _marqueeIndex;
        private double _scalarLevel;

        public double Level { get { return _scalarLevel; } }

        public F87Music(int mode, int? rgb, double gain, double smooth)
        {
            if (mode < 1 || mode > 11 || rgb < 0 || rgb > 0xFFFFFF ||
                !(gain >= 0 && gain <= 8 && smooth >= 0 && smooth <= 0.98))
                throw new ArgumentException("音乐律动参数不在范围内。");
            _mode = mode;
            _rgb = rgb;
            _gain = gain;
            _smooth = smooth;
        }

        internal byte[] Render(double peak)
        {
            if (!(peak >= 0 && peak <= 1)) throw new InvalidDataException("系统音量读数异常。");
            _scalarLevel = _smooth * _scalarLevel + (1 - _smooth) * Math.Min(1, peak * _gain);
            int val = Math.Max(0, Math.Min(100, (int)Math.Round(_scalarLevel * 100.0)));
            int[] bands = new int[23];
            for (int i = 0; i < 23; i++)
            {
                // Gentle spectral tilt when only scalar output peak is supplied
                double factor = 1.0 - (i * 0.025);
                bands[i] = Math.Max(0, Math.Min(100, (int)Math.Round(val * factor)));
            }
            return RenderBands(bands);
        }

        internal byte[] RenderBands(int[] bands23)
        {
            if (bands23 == null || bands23.Length < 23) throw new ArgumentException("需要 23 个频段数据。");
            _tick = (_tick + 1) % 86400;
            _rainbowTicks++;
            if (_rainbowTicks >= 5)
            {
                _rainbowTicks = 0;
                _rainbowPhase = (_rainbowPhase + 1) % OfficialPalette.Length;
            }

            Dictionary<byte, int> ledColors = new Dictionary<byte, int>();
            switch (_mode)
            {
                case 1: RenderAudioBar(bands23, ledColors, 0); break;
                case 2: RenderFlower(bands23, ledColors); break;
                case 3: RenderStreamBars(bands23, ledColors); break;
                case 4: RenderWholeField(bands23, ledColors); break;
                case 5: RenderRippleBar(bands23, ledColors); break;
                case 6: RenderBloom(bands23, ledColors); break;
                case 7: RenderAudioBar(bands23, ledColors, 2); break;
                case 8: RenderRainDrops(bands23, ledColors); break;
                case 9: RenderSymmetricWave(bands23, ledColors); break;
                case 10: RenderRadialRay(bands23, ledColors); break;
                default: RenderMarquee(ledColors); break;
            }

            return PackGroups(ledColors);
        }

        private int ResolveColor(int keyIndex, int fallbackSeed)
        {
            if (_rgb.HasValue) return _rgb.Value;
            return OfficialPalette[(keyIndex + _rainbowPhase + fallbackSeed) % OfficialPalette.Length];
        }

        private static int DimColor(int color, double ratio)
        {
            if (ratio <= 0) return 0;
            if (ratio >= 1) return color;
            int r = Math.Max(0, Math.Min(255, (int)Math.Round(((color >> 16) & 0xFF) * ratio)));
            int g = Math.Max(0, Math.Min(255, (int)Math.Round(((color >> 8) & 0xFF) * ratio)));
            int b = Math.Max(0, Math.Min(255, (int)Math.Round((color & 0xFF) * ratio)));
            return (r << 16) | (g << 8) | b;
        }

        private static void PaintZone(Dictionary<byte, int> ledColors, byte[] leds, int color)
        {
            if (color == 0) return;
            for (int i = 0; i < leds.Length; i++) ledColors[leds[i]] = color;
        }

        // Mode 1 & Mode 7: audiobar.txt vertical spectrum columns (0x0047F6CA, 0x0047FA9B)
        private void RenderAudioBar(int[] bands, Dictionary<byte, int> ledColors, int paletteShift)
        {
            for (int col = 0; col < AudioBarZones.Count; col++)
            {
                List<byte[]> steps = AudioBarZones[col];
                int level = Math.Max(0, Math.Min(100, bands[col]));
                if (level == 0 || steps.Count == 0) continue;
                double exact = level * steps.Count / 100.0;
                int lit = Math.Min(steps.Count, (int)Math.Ceiling(exact));
                double topFrac = exact - Math.Floor(exact);
                for (int s = 0; s < lit; s++)
                {
                    int color = ResolveColor(col + s, paletteShift);
                    if (s == lit - 1 && topFrac > 0.01 && topFrac < 0.99) color = DimColor(color, topFrac);
                    PaintZone(ledColors, steps[s], color);
                }
            }
        }

        // Mode 2: flower.txt concentric rings driven by 60 Hz bass (0x0048070B)
        private void RenderFlower(int[] bands, Dictionary<byte, int> ledColors)
        {
            int target = Math.Max(0, Math.Min(100, bands[1]));
            _decayLevel = target < _decayLevel ? Math.Max(0, _decayLevel - Math.Min(5, _decayLevel - target)) : target;
            if (_decayLevel == 0) return;
            double exact = _decayLevel * FlowerZones.Count / 100.0;
            int lit = Math.Min(FlowerZones.Count, (int)Math.Ceiling(exact));
            double topFrac = exact - Math.Floor(exact);
            for (int ring = 0; ring < lit; ring++)
            {
                int color = ResolveColor(ring, 0);
                if (ring == lit - 1 && topFrac > 0.01 && topFrac < 0.99) color = DimColor(color, topFrac);
                PaintZone(ledColors, FlowerZones[ring], color);
            }
        }

        // Mode 3: stream_h.txt horizontal columns driven by bands (0x00480575)
        private void RenderStreamBars(int[] bands, Dictionary<byte, int> ledColors)
        {
            for (int col = 0; col < StreamZones.Count; col++)
            {
                byte[] keys = StreamZones[col];
                int level = Math.Max(0, Math.Min(100, bands[col]));
                if (level == 0 || keys.Length == 0) continue;
                double exact = level * keys.Length / 100.0;
                int lit = Math.Min(keys.Length, (int)Math.Ceiling(exact));
                double topFrac = exact - Math.Floor(exact);
                for (int r = 0; r < lit; r++)
                {
                    int color = ResolveColor(col, r);
                    if (r == lit - 1 && topFrac > 0.01 && topFrac < 0.99) color = DimColor(color, topFrac);
                    if (color != 0) ledColors[keys[r]] = color;
                }
            }
        }

        // Mode 4: Whole-keyboard field intensity + 7-threshold color (0x004803B3)
        private void RenderWholeField(int[] bands, Dictionary<byte, int> ledColors)
        {
            int raw = bands[2] > 0 ? bands[2] : bands[12];
            raw = Math.Max(0, Math.Min(100, raw));
            _decayLevel = raw > 0 && raw >= _decayLevel ? raw : Math.Max(0, _decayLevel - Math.Min(10, Math.Max(0, _decayLevel - raw)));
            if (_decayLevel == 0) return;
            int baseColor;
            if (_rgb.HasValue) baseColor = _rgb.Value;
            else if (_decayLevel <= 40) baseColor = 0xFF0000;
            else if (_decayLevel <= 50) baseColor = 0xFFFF00;
            else if (_decayLevel <= 60) baseColor = 0x00FF00;
            else if (_decayLevel <= 70) baseColor = 0x00FFFF;
            else if (_decayLevel <= 80) baseColor = 0x0080FF;
            else if (_decayLevel <= 90) baseColor = 0xFF00FF;
            else baseColor = 0x0000FF;
            int color = DimColor(baseColor, _decayLevel / 100.0);
            foreach (var key in F87ProKeyboardLayout.Official.Keys) ledColors[(byte)key.LedIndex] = color;
        }

        // Mode 5: audiobar.txt 23-frame history ripple wave (0x0047FCAA)
        private void RenderRippleBar(int[] bands, Dictionary<byte, int> ledColors)
        {
            for (int i = _rippleHistory.Length - 1; i > 0; i--) _rippleHistory[i] = _rippleHistory[i - 1];
            _rippleHistory[0] = Math.Max(0, Math.Min(100, bands[1]));
            RenderAudioBar(_rippleHistory, ledColors, 1);
        }

        // Mode 6: Firework/bloom burst on 60 Hz rising edge >= 50 (0x0047FF09)
        private void RenderBloom(int[] bands, Dictionary<byte, int> ledColors)
        {
            int cur = Math.Max(0, Math.Min(100, bands[1]));
            int rising = cur > _prevBand1 ? 1 : 0;
            bool trigger = rising != _prevRising1 && _prevRising1 == 1 && cur >= 50;
            _prevRising1 = rising;
            _prevBand1 = cur;

            if (trigger)
            {
                _flashFrames = Math.Max(4, cur / 12);
                _bloomX1 = (_tick * 37) % 300;
                _bloomY1 = (_tick * 17) % 120;
                _bloomX2 = _bloomX1 + 160 + cur * 2;
                _bloomY2 = _bloomY1 + 80 + cur;
                _bloomColor = _rgb ?? OfficialPalette[_tick % OfficialPalette.Length];
            }

            if (_flashFrames > 0)
            {
                _flashFrames--;
                foreach (var key in F87ProKeyboardLayout.Official.Keys)
                {
                    if (key.Left >= _bloomX1 && key.Right <= _bloomX2 && key.Top >= _bloomY1 && key.Bottom <= _bloomY2)
                        ledColors[(byte)key.LedIndex] = _bloomColor;
                }
            }
            else if (cur > 5)
            {
                int col = (_tick * 3) % StreamZones.Count;
                byte[] keys = StreamZones[col];
                if (keys.Length > 0) ledColors[keys[_tick % keys.Length]] = ResolveColor(col, 0);
            }
        }

        // Mode 8: stream_h.txt beat flash (>= 60) + falling column droplets (0x004808A8)
        private void RenderRainDrops(int[] bands, Dictionary<byte, int> ledColors)
        {
            int cur = Math.Max(0, Math.Min(100, bands[2]));
            int rising = cur > _prevBand2 ? 1 : 0;
            if (rising != _prevRising2 && _prevRising2 == 1 && cur >= 60 && _flashFrames == 0) _flashFrames = 2;
            _prevRising2 = rising;
            _prevBand2 = cur;

            if (_flashFrames > 0)
            {
                _flashFrames--;
                foreach (var key in F87ProKeyboardLayout.Official.Keys)
                    ledColors[(byte)key.LedIndex] = ResolveColor(key.KeyNumber, 0);
                return;
            }

            for (int col = 0; col < StreamZones.Count; col++)
            {
                byte[] keys = StreamZones[col];
                if (keys.Length == 0) continue;
                if (_dropActive[col] == 0 && bands[col] > 15)
                {
                    _dropActive[col] = 1;
                    _dropPos[col] = 0;
                }
                if (_dropActive[col] != 0)
                {
                    int pos = _dropPos[col];
                    if (pos < keys.Length) ledColors[keys[pos]] = ResolveColor(col, pos);
                    _dropPos[col]++;
                    if (_dropPos[col] >= keys.Length) _dropActive[col] = 0;
                }
            }
        }

        // Mode 9: stream_h.txt symmetric midpoint wave * 1.3 (0x00480C11)
        private void RenderSymmetricWave(int[] bands, Dictionary<byte, int> ledColors)
        {
            for (int col = 0; col < StreamZones.Count; col++)
            {
                byte[] keys = StreamZones[col];
                if (keys.Length == 0) continue;
                int scaled = Math.Min(100, (int)Math.Round(bands[col] * 1.3));
                int half = keys.Length / 2;
                int span = Math.Max(0, Math.Min(half + 1, (int)Math.Ceiling(scaled * Math.Max(1, half) / 100.0)));
                int mid = half;
                for (int d = 0; d < span; d++)
                {
                    int color = ResolveColor(col, d);
                    if (mid - d >= 0 && mid - d < keys.Length) ledColors[keys[mid - d]] = color;
                    if (mid + d < keys.Length) ledColors[keys[mid + d]] = color;
                }
            }
        }

        // Mode 10: Rotating radial ray (0..720 deg, radius from bands[1]) (0x00481025)
        private void RenderRadialRay(int[] bands, Dictionary<byte, int> ledColors)
        {
            int level = Math.Max(0, Math.Min(100, bands[1]));
            if (level <= 0) return;
            double maxRadius = 320.0 * level / 100.0;
            double rad = _rayAngle * (Math.PI / 360.0);
            double cos = Math.Cos(rad), sin = Math.Sin(rad);
            double cx = 310.0, cy = 115.0;
            foreach (var key in F87ProKeyboardLayout.Official.Keys)
            {
                double kx = (key.Left + key.Right) * 0.5 - cx;
                double ky = (key.Top + key.Bottom) * 0.5 - cy;
                double proj = kx * cos + ky * sin;
                double perp = Math.Abs(-kx * sin + ky * cos);
                if (proj >= 0 && proj <= maxRadius && perp < 28.0)
                    ledColors[(byte)key.LedIndex] = ResolveColor(key.KeyNumber, 0);
            }
            _rayAngle -= 20;
            if (_rayAngle < 0) _rayAngle = 720;
        }

        // Mode 11: Official marquee test (0x004811F0)
        private void RenderMarquee(Dictionary<byte, int> ledColors)
        {
            IList<F87ProKeyboardLayoutKey> keys = F87ProKeyboardLayout.Official.Keys;
            F87ProKeyboardLayoutKey current = keys[_marqueeIndex % keys.Count];
            _marqueeIndex = (_marqueeIndex + 1) % keys.Count;
            ledColors[(byte)current.LedIndex] = _rgb ?? 0x00FF00;
        }

        private static byte[] PackGroups(Dictionary<byte, int> ledColors)
        {
            SortedDictionary<int, List<byte>> groups = new SortedDictionary<int, List<byte>>();
            foreach (var pair in ledColors)
            {
                List<byte> list;
                if (!groups.TryGetValue(pair.Value, out list)) groups.Add(pair.Value, list = new List<byte>());
                list.Add(pair.Key);
            }

            List<byte> data = new List<byte>();
            foreach (var group in groups)
            {
                if (data.Count + 4 + group.Value.Count > 200)
                {
                    int room = 200 - data.Count - 4;
                    if (room <= 0) break;
                    data.Add((byte)(group.Key >> 16));
                    data.Add((byte)(group.Key >> 8));
                    data.Add((byte)group.Key);
                    data.Add((byte)room);
                    for (int i = 0; i < room; i++) data.Add(group.Value[i]);
                    break;
                }
                data.Add((byte)(group.Key >> 16));
                data.Add((byte)(group.Key >> 8));
                data.Add((byte)group.Key);
                data.Add((byte)group.Value.Count);
                data.AddRange(group.Value);
            }
            return data.Count == 0 ? new byte[3] : data.ToArray();
        }

        private static Dictionary<string, F87ProKeyboardLayoutKey> BuildTokenMap()
        {
            Dictionary<string, F87ProKeyboardLayoutKey> map =
                new Dictionary<string, F87ProKeyboardLayoutKey>(StringComparer.OrdinalIgnoreCase);
            foreach (var key in F87ProKeyboardLayout.Official.Keys)
            {
                map[key.Label] = key;
            }
            Dictionary<string, string> aliases = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                { "~", "`" }, { "caps", "CapsLock" }, { "shift", "LShift" }, { "ctrl", "LCtrl" },
                { "win", "LWin" }, { "alt", "LAlt" }, { "app", "Menu" }, { "|", "\\" },
                { "back", "Backspace" }, { "print", "PrtSc" }, { "scroll", "SrcLock" },
                { "ins", "Insert" }, { "del", "Delete" }, { "<", "," }, { ">", "." }, { "?", "/" }
            };
            foreach (var pair in aliases)
            {
                F87ProKeyboardLayoutKey target;
                if (map.TryGetValue(pair.Value, out target)) map[pair.Key] = target;
            }
            return map;
        }

        private static List<List<byte[]>> ParseColonZones(string[] rows)
        {
            List<List<byte[]>> cols = new List<List<byte[]>>(rows.Length);
            foreach (string row in rows)
            {
                string[] parts = row.Split(':');
                List<byte[]> col = new List<byte[]>(parts.Length);
                foreach (string part in parts) col.Add(ResolveTokens(part));
                cols.Add(col);
            }
            return cols;
        }

        private static List<byte[]> ParseCommaZones(string[] lines)
        {
            List<byte[]> zones = new List<byte[]>(lines.Length);
            foreach (string line in lines) zones.Add(ResolveTokens(line));
            return zones;
        }

        private static byte[] ResolveTokens(string csv)
        {
            List<byte> leds = new List<byte>();
            foreach (string raw in csv.Split(','))
            {
                string token = raw.Trim();
                F87ProKeyboardLayoutKey key;
                if (token.Length > 0 && KeysByToken.TryGetValue(token, out key))
                    leds.Add((byte)key.LedIndex);
            }
            return leds.ToArray();
        }
    }

    public sealed partial class F87BoardService
    {
        public Task PlayMusicAsync(HidEndpoint device, F87Music music, Func<double> meter, CancellationToken token)
        {
            if (music == null || meter == null) throw new ArgumentNullException();
            return PlayMusicCoreAsync(device, () => music.Render(meter()), token);
        }

        public Task PlayMusicAsync(HidEndpoint device, F87Music music, Func<int[]> spectrumProvider, CancellationToken token)
        {
            if (music == null || spectrumProvider == null) throw new ArgumentNullException();
            return PlayMusicCoreAsync(device, () => music.RenderBands(spectrumProvider()), token);
        }

        private async Task PlayMusicCoreAsync(HidEndpoint device, Func<byte[]> nextPayload, CancellationToken token)
        {
            TimeSpan limit = TimeSpan.FromSeconds(30);
            Operation op = new Operation(device, limit, token);
            using (await DeviceTransactionGate.AcquireAsync(device, op.Remaining(), token).ConfigureAwait(false))
            {
                DeviceWriteRecovery.AssertNoPending(device);
                F87Board state = await Snapshot(op).ConfigureAwait(false);
                if (state.Changes(await Snapshot(op).ConfigureAwait(false)).Length > 0)
                    throw new InvalidDataException("键盘配置发生变化。");
                string path = Path.Combine(_directory, "F87-" + Guid.NewGuid().ToString("N") + ".pdf87raw");
                state.Save(path);
                string journal = path + ".music.recovery";
                string encoded = Convert.ToBase64String(state.Encode());
                F87Board.SaveNew(journal, Encoding.UTF8.GetBytes("PulseDrive F87 board recovery\r\n" +
                    device.DescriptorIdentity + "\r\n" + encoded + "\r\n" + encoded));
                op.Remaining();
                DeviceWriteRecovery.Begin(device, journal);
                Exception failed = null;
                try
                {
                    int frame = 0;
                    while (!token.IsCancellationRequested)
                    {
                        Operation tick = new Operation(device, TimeSpan.FromSeconds(3), token);
                        if (frame++ % 20 == 0)
                        {
                            DeviceWriteRecovery.AssertRecoveryOwner(device, journal);
                            await Identity(tick).ConfigureAwait(false);
                            if (!state.Led.SequenceEqual(await ReadBlock(tick, 5).ConfigureAwait(false)))
                                throw new InvalidDataException("灯效基线已变化。");
                        }
                        byte[] payload = nextPayload();
                        if (payload.Length > 200) throw new InvalidDataException("音乐数据超长。");
                        await _transport.SetFeatureReportAsync(device, Codec.MusicFrame(payload),
                            tick.Remaining(), token).ConfigureAwait(false);
                        await Task.Delay(50, token).ConfigureAwait(false);
                    }
                }
                catch (Exception ex) { failed = ex; }
                await EndMusic(new Operation(device, limit, CancellationToken.None), state, journal).ConfigureAwait(false);
                if (failed != null && !(failed is OperationCanceledException && token.IsCancellationRequested))
                    throw new IOException("律动停止，板载配置已核对。" + failed.Message, failed);
            }
        }

        private async Task EndMusic(Operation op, F87Board state, string journal)
        {
            DeviceWriteRecovery.AssertRecoveryOwner(op.Device, journal);
            await Identity(op).ConfigureAwait(false);
            await _transport.SetFeatureReportAsync(op.Device, Codec.MusicFrame(new byte[3]), op.Remaining(), op.Token)
                .ConfigureAwait(false);
            if (state.Changes(await Snapshot(op).ConfigureAwait(false)).Length > 0)
                throw new InvalidDataException("音乐停止后板载配置有变动，已保留原始备份。");
            Finish(op.Device, journal);
        }
    }
}
