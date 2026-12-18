using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

namespace PulseDrive.Core.Devices.Aula
{
    public sealed class F87ProKeyboardLayoutKey
    {
        internal F87ProKeyboardLayoutKey(
            int keyNumber,
            string label,
            int left,
            int top,
            int right,
            int bottom,
            string officialCode,
            int ledIndex,
            string fn1RawValue)
        {
            KeyNumber = keyNumber;
            Label = label;
            Left = left;
            Top = top;
            Right = right;
            Bottom = bottom;
            OfficialCode = officialCode;
            LedIndex = ledIndex;
            Fn1RawValue = fn1RawValue;
        }

        public int KeyNumber { get; private set; }
        public string Label { get; private set; }
        public int Left { get; private set; }
        public int Top { get; private set; }
        public int Right { get; private set; }
        public int Bottom { get; private set; }
        public int Width { get { return Right - Left; } }
        public int Height { get { return Bottom - Top; } }
        public string OfficialCode { get; private set; }
        public int LedIndex { get; private set; }
        public string Fn1RawValue { get; private set; }
        public bool HasFn1Mapping { get { return Fn1RawValue != null; } }
    }

    public sealed class F87ProKeyboardLayout
    {
        public const int OfficialKeyCount = 87;
        public const int OfficialFn1MappingCount = 37;
        public const int OfficialMatrixLength = 128;

        private const string OfficialIniSections =
@"[KEY]
;Esc
K1=17,21,41,45, 0x02,0x1B,0x00,0
;F1
K2=82,21,106,45, 0x02,0x70,0x00,12
;F2
K3=115,22,139,46, 0x02,0x71,0x00,18
;F3
K4=147,22,171,46, 0x02,0x72,0x00,24
;F4
K5=180,22,204,46, 0x02,0x73,0x00,30
;F5
K6=228,21,252,45, 0x02,0x74,0x00,36
;F6
K7=260,22,284,46, 0x02,0x75,0x00,42
;F7
K8=294,22,318,46, 0x02,0x76,0x00,48
;F8
K9=325,22,349,46, 0x02,0x77,0x00,54
;F9
K10=374,21,398,45, 0x02,0x78,0x00,60
;F10
K11=407,21,431,45, 0x02,0x79,0x00,66
;F11
K12=439,22,463,46, 0x02,0x7A,0x00,72
;F12
K13=471,22,495,46, 0x02,0x7B,0x00,78
;`
K14=18,59,42,83, 0x02,0xC0,0x00,1
;1
K15=50,60,74,84, 0x02,0x31,0x00,7
;2
K16=82,60,106,84, 0x02,0x32,0x00,13
;3
K17=114,60,138,84, 0x02,0x33,0x00,19
;4
K18=147,60,171,84, 0x02,0x34,0x00,25
;5
K19=179,60,203,84, 0x02,0x35,0x00,31
;6
K20=211,60,235,84, 0x02,0x36,0x00,37
;7
K21=244,60,268,84, 0x02,0x37,0x00,43
;8
K22=276,60,300,84, 0x02,0x38,0x00,49
;9
K23=310,60,334,84, 0x02,0x39,0x00,55
;0
K24=342,60,366,84, 0x02,0x30,0x00,61
;-
K25=374,60,398,84, 0x02,0xBD,0x00,67
;=
K26=408,60,432,84, 0x02,0xBB,0x00,73
;Backspace
K27=440,60,496,84, 0x02,0x8,0x00,79
;PrtSc
K28=508,22,532,46, 0x02,0x2C,0x00,84
;SrcLock
K29=544,21,568,45, 0x02,0x91,0x00,90
;Pause
K30=576,21,600,45, 0x02,0x13,0x00,96
;Tab
K31=19,91,59,115, 0x02,0x9,0x00,2
;Q
K32=68,91,92,115, 0x02,0x51,0x00,8
;W
K33=99,91,123,115, 0x02,0x57,0x00,14
;E
K34=132,91,156,115, 0x02,0x45,0x00,20
;R
K35=164,91,188,115, 0x02,0x52,0x00,26
;T
K36=195,91,219,115, 0x02,0x54,0x00,32
;Y
K37=229,91,253,115, 0x02,0x59,0x00,38
;U
K38=261,91,285,115, 0x02,0x55,0x00,44
;I
K39=295,91,319,115, 0x02,0x49,0x00,50
;O
K40=326,91,350,115, 0x02,0x4F,0x00,56
;P
K41=358,91,382,115, 0x02,0x50,0x00,62
;[
K42=390,91,414,115, 0x02,0xDB,0x00,68
;]
K43=424,91,448,115, 0x02,0xDD,0x00,74
;\
K44=456,91,494,115, 0x02,0xDC,0x00,80
;Delete
K45=509,93,533,117, 0x02,0x2E,0x00,86
;Insert
K46=510,60,534,84, 0x02,0x2D,0x00,85
;Home
K47=545,60,569,84, 0x02,0x24,0x00,91
;PgUp
K48=575,60,599,84, 0x02,0x21,0x00,97
;CapsLock
K49=19,124,65,148, 0x02,0x14,0x00,3
;A
K50=75,124,99,148, 0x02,0x41,0x00,9
;S
K51=108,124,132,148, 0x02,0x53,0x00,15
;D
K52=140,124,164,148, 0x02,0x44,0x00,21
;F
K53=172,124,196,148, 0x02,0x46,0x00,27
;G
K54=204,124,228,148, 0x02,0x47,0x00,33
;H
K55=237,124,261,148, 0x02,0x48,0x00,39
;J
K56=269,124,293,148, 0x02,0x4A,0x00,45
;K
K57=301,124,325,148, 0x02,0x4B,0x00,51
;L
K58=335,124,359,148, 0x02,0x4C,0x00,57
;;
K59=367,124,391,148, 0x02,0xBA,0x00,63
;'
K60=399,124,423,148, 0x02,0xDE,0x00,69
;Enter
K61=431,124,495,148, 0x02,0xD,0x00,81
;End
K62=545,93,569,117, 0x02,0x23,0x00,92
;PgDn
K63=575,93,599,117, 0x02,0x22,0x00,98
;LShift
K64=18,156,82,180, 0x02,0xA0,0x00,4
;Z
K65=91,156,115,180, 0x02,0x5A,0x00,10
;X
K66=123,156,147,180, 0x02,0x58,0x00,16
;C
K67=155,156,179,180, 0x02,0x43,0x00,22
;V
K68=187,156,211,180, 0x02,0x56,0x00,28
;B
K69=221,156,245,180, 0x02,0x42,0x00,34
;N
K70=252,156,276,180, 0x02,0x4E,0x00,40
;M
K71=285,156,309,180, 0x02,0x4D,0x00,46
;,
K72=317,156,341,180, 0x02,0xBC,0x00,52
;.
K73=351,156,375,180, 0x02,0xBE,0x00,58
;/
K74=382,156,406,180, 0x02,0xBF,0x00,64
;RShift
K75=417,157,497,181, 0x02,0xA1,0x00,82
;Up
K76=541,156,565,180, 0x02,0x26,0x00,94
;RCtrl
K77=465,188,497,212, 0x02,0xA3,0x00,83
;LCtrl
K78=19,189,51,213, 0x02,0xA2,0x00,5
;LWin
K79=59,189,91,213, 0x02,0x5B,0x00,11
;LAlt
K80=99,189,131,213, 0x02,0xA4,0x00,17
;Space
K81=140,189,336,213, 0x02,0x20,0x00,35
;RAlt
K82=343,189,375,213, 0x02,0xA5,0x00,53
;FN
K83=384,189,416,213, 0x02,0xFA,0x00,59
;App
K84=425,189,457,213, 0x02,0x5D,0x00,65
;Left
K85=510,190,534,214, 0x02,0x25,0x00,89
;Down
K86=543,189,567,213, 0x02,0x28,0x00,95
;Right
K87=575,190,599,214, 0x02,0x27,0x00,101
[FN1]
K1=0x09,0x01,0x07000004
K2=0x09,0x01,0x02000070
K3=0x09,0x01,0x0200006f
K4=0x09,0x01,0x0004002B
K5=0x09,0x01,0x00040029
K6=0x09,0x01,0x08030200
K7=0x09,0x01,0x08030100
K8=0x09,0x01,0x020000b6
K9=0x09,0x01,0x020000cd
K10=0x09,0x01,0x020000b5
K11=0x09,0x01,0x020000E2
K12=0x09,0x01,0x020000ea
K13=0x09,0x01,0x020000e9
K14=0x09,0x01,0x07000008
K15=0x09,0x01,0x07000005
K16=0x09,0x01,0x07000006
K17=0x09,0x01,0x07000007
K46=0x09,0x01,0x08000000
K45=0x09,0x01,0x08020000
K32=0x09,0x01,0x07000019
K33=0x09,0x01,0x07000018
K34=0x09,0x01,0x0700001A
K35=0x09,0x01,0x0700001B
K54=0x09,0x01,0x0700000a
K64=0x09,0x01,0x08000002
K78=0x09,0x01,0x08040002
K65=0x09,0x01,0x08020002
K79=0x09,0x01,0x07000001
K82=0x09,0x01,0x08030001
K74=0x09,0x01,0x08020001
K75=0x09,0x01,0x08000001
K77=0x09,0x01,0x08040001
K85=0x09,0x01,0x08040200
K86=0x09,0x01,0x08030200
K87=0x09,0x01,0x08040100
K76=0x09,0x01,0x08030100
K69=0x09,0x01,0x0700000c";

        private static readonly F87ProKeyboardLayout OfficialLayout = ParseOfficialIni(OfficialIniSections);
        private readonly IList<F87ProKeyboardLayoutKey> _keys;

        private F87ProKeyboardLayout(List<F87ProKeyboardLayoutKey> keys)
        {
            _keys = keys.AsReadOnly();
        }

        public static F87ProKeyboardLayout Official
        {
            get { return OfficialLayout; }
        }

        public IList<F87ProKeyboardLayoutKey> Keys
        {
            get { return _keys; }
        }

        public int Fn1MappingCount
        {
            get
            {
                int count = 0;
                foreach (F87ProKeyboardLayoutKey key in _keys)
                {
                    if (key.HasFn1Mapping)
                    {
                        count++;
                    }
                }

                return count;
            }
        }

        private static F87ProKeyboardLayout ParseOfficialIni(string ini)
        {
            List<KeyRecord> records = new List<KeyRecord>();
            Dictionary<int, string> fn1 = new Dictionary<int, string>();
            string section = String.Empty;
            string pendingLabel = null;
            bool sawKeys = false;
            bool sawFn1 = false;

            using (StringReader reader = new StringReader(ini))
            {
                string line;
                while ((line = reader.ReadLine()) != null)
                {
                    string trimmed = line.Trim();
                    if (trimmed.Length == 0)
                    {
                        continue;
                    }

                    if (trimmed[0] == '[' && trimmed[trimmed.Length - 1] == ']')
                    {
                        section = trimmed.Substring(1, trimmed.Length - 2);
                        pendingLabel = null;
                        sawKeys |= String.Equals(section, "KEY", StringComparison.Ordinal);
                        sawFn1 |= String.Equals(section, "FN1", StringComparison.Ordinal);
                        continue;
                    }

                    if (trimmed[0] == ';')
                    {
                        if (String.Equals(section, "KEY", StringComparison.Ordinal))
                        {
                            pendingLabel = trimmed.Substring(1).Trim();
                        }

                        continue;
                    }

                    int equals = trimmed.IndexOf('=');
                    if (equals <= 1 || trimmed[0] != 'K')
                    {
                        continue;
                    }

                    int keyNumber;
                    if (!Int32.TryParse(
                        trimmed.Substring(1, equals - 1),
                        NumberStyles.None,
                        CultureInfo.InvariantCulture,
                        out keyNumber))
                    {
                        throw new FormatException("Invalid official F87 key number.");
                    }

                    string value = trimmed.Substring(equals + 1).Trim();
                    if (String.Equals(section, "KEY", StringComparison.Ordinal))
                    {
                        string[] fields = value.Split(',');
                        if (pendingLabel == null || fields.Length != 8)
                        {
                            throw new FormatException("Invalid official F87 KEY record.");
                        }

                        int left = ParseCoordinate(fields[0]);
                        int top = ParseCoordinate(fields[1]);
                        int right = ParseCoordinate(fields[2]);
                        int bottom = ParseCoordinate(fields[3]);
                        int ledIndex = ParseCoordinate(fields[7]);
                        if (right <= left ||
                            bottom <= top ||
                            ledIndex >= OfficialMatrixLength)
                        {
                            throw new FormatException("Invalid official F87 key dimensions.");
                        }

                        records.Add(new KeyRecord(
                            keyNumber,
                            pendingLabel,
                            left,
                            top,
                            right,
                            bottom,
                            String.Join(", ", new string[]
                            {
                                fields[4].Trim(),
                                fields[5].Trim(),
                                fields[6].Trim()
                            }),
                            ledIndex));
                        pendingLabel = null;
                    }
                    else if (String.Equals(section, "FN1", StringComparison.Ordinal))
                    {
                        string[] fields = value.Split(',');
                        if (fields.Length != 3 || fn1.ContainsKey(keyNumber))
                        {
                            throw new FormatException("Invalid official F87 FN1 record.");
                        }

                        fn1.Add(
                            keyNumber,
                            String.Join(", ", new string[]
                            {
                                fields[0].Trim(),
                                fields[1].Trim(),
                                fields[2].Trim()
                            }));
                    }
                }
            }

            if (!sawKeys || !sawFn1 ||
                records.Count != OfficialKeyCount ||
                fn1.Count != OfficialFn1MappingCount)
            {
                throw new FormatException("The embedded official F87 layout is incomplete.");
            }

            Dictionary<int, KeyRecord> byNumber = new Dictionary<int, KeyRecord>();
            HashSet<int> ledIndices = new HashSet<int>();
            foreach (KeyRecord record in records)
            {
                if (record.KeyNumber < 1 ||
                    record.KeyNumber > OfficialKeyCount ||
                    byNumber.ContainsKey(record.KeyNumber) ||
                    !ledIndices.Add(record.LedIndex))
                {
                    throw new FormatException("The embedded official F87 layout has duplicate keys or LED indices.");
                }

                ValidateCodeBytes(record.OfficialCode);
                byNumber.Add(record.KeyNumber, record);
            }

            foreach (KeyValuePair<int, string> mapping in fn1)
            {
                if (!byNumber.ContainsKey(mapping.Key))
                {
                    throw new FormatException("The embedded official F87 FN1 layer references an unknown key.");
                }

                ValidateFn1Value(mapping.Value);
            }

            List<F87ProKeyboardLayoutKey> keys = new List<F87ProKeyboardLayoutKey>(records.Count);
            for (int number = 1; number <= OfficialKeyCount; number++)
            {
                KeyRecord record = byNumber[number];
                string fn1Value;
                fn1.TryGetValue(number, out fn1Value);
                keys.Add(new F87ProKeyboardLayoutKey(
                    record.KeyNumber,
                    record.Label,
                    record.Left,
                    record.Top,
                    record.Right,
                    record.Bottom,
                    record.OfficialCode,
                    record.LedIndex,
                    fn1Value));
            }

            return new F87ProKeyboardLayout(keys);
        }

        private static int ParseCoordinate(string value)
        {
            int parsed;
            if (!Int32.TryParse(value.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out parsed) ||
                parsed < 0)
            {
                throw new FormatException("Invalid official F87 layout coordinate.");
            }

            return parsed;
        }

        private static void ValidateCodeBytes(string value)
        {
            string[] fields = value.Split(',');
            if (fields.Length != 3)
            {
                throw new FormatException("Invalid official F87 key code.");
            }

            foreach (string field in fields)
            {
                ParseHex(field.Trim(), Byte.MaxValue);
            }
        }

        private static void ValidateFn1Value(string value)
        {
            string[] fields = value.Split(',');
            if (fields.Length != 3)
            {
                throw new FormatException("Invalid official F87 FN1 value.");
            }

            ParseHex(fields[0].Trim(), Byte.MaxValue);
            ParseHex(fields[1].Trim(), Byte.MaxValue);
            ParseHex(fields[2].Trim(), UInt32.MaxValue);
        }

        private static uint ParseHex(string value, uint maximum)
        {
            if (!value.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
            {
                throw new FormatException("Expected a hexadecimal value in the official F87 layout.");
            }

            uint parsed;
            if (!UInt32.TryParse(
                value.Substring(2),
                NumberStyles.AllowHexSpecifier,
                CultureInfo.InvariantCulture,
                out parsed) ||
                parsed > maximum)
            {
                throw new FormatException("Invalid hexadecimal value in the official F87 layout.");
            }

            return parsed;
        }

        private sealed class KeyRecord
        {
            public KeyRecord(
                int keyNumber,
                string label,
                int left,
                int top,
                int right,
                int bottom,
                string officialCode,
                int ledIndex)
            {
                KeyNumber = keyNumber;
                Label = label;
                Left = left;
                Top = top;
                Right = right;
                Bottom = bottom;
                OfficialCode = officialCode;
                LedIndex = ledIndex;
            }

            public int KeyNumber { get; private set; }
            public string Label { get; private set; }
            public int Left { get; private set; }
            public int Top { get; private set; }
            public int Right { get; private set; }
            public int Bottom { get; private set; }
            public string OfficialCode { get; private set; }
            public int LedIndex { get; private set; }
        }
    }

    public static class F87ProKeyboardLayoutSelection
    {
        public static IList<F87ProKeyboardLayoutKey> SelectIntersecting(
            F87ProKeyboardLayout layout,
            double startX,
            double startY,
            double endX,
            double endY)
        {
            if (layout == null)
            {
                throw new ArgumentNullException("layout");
            }

            if (Double.IsNaN(startX) || Double.IsInfinity(startX) ||
                Double.IsNaN(startY) || Double.IsInfinity(startY) ||
                Double.IsNaN(endX) || Double.IsInfinity(endX) ||
                Double.IsNaN(endY) || Double.IsInfinity(endY))
            {
                throw new ArgumentOutOfRangeException("startX");
            }

            double left = Math.Min(startX, endX);
            double top = Math.Min(startY, endY);
            double right = Math.Max(startX, endX);
            double bottom = Math.Max(startY, endY);
            List<F87ProKeyboardLayoutKey> selected =
                new List<F87ProKeyboardLayoutKey>();

            if (left >= right || top >= bottom)
            {
                return selected.AsReadOnly();
            }

            foreach (F87ProKeyboardLayoutKey key in layout.Keys)
            {
                if (key.Left < right &&
                    key.Right > left &&
                    key.Top < bottom &&
                    key.Bottom > top)
                {
                    selected.Add(key);
                }
            }

            selected.Sort(delegate(
                F87ProKeyboardLayoutKey first,
                F87ProKeyboardLayoutKey second)
            {
                return first.KeyNumber.CompareTo(second.KeyNumber);
            });

            return selected.AsReadOnly();
        }
    }
}
