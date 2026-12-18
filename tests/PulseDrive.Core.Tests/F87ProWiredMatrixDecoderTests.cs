using System;
using System.Collections.Generic;
using System.IO;
using PulseDrive.Core.Devices.Aula;
using PulseDrive.Core.Protocols.Aula;

namespace PulseDrive.Core.Tests
{
    internal static class F87ProWiredMatrixDecoderTests
    {
        public static void Run(Action<bool, string> assert)
        {
            DecodesDocumentedCategories(assert);
            PreservesUnknownsWithoutInterpretingThem(assert);
            HandlesLayerEmptyValuesConservatively(assert);
            ValidatesInputAndKeepsResultsReadOnly(assert);
        }

        private static void DecodesDocumentedCategories(
            Action<bool, string> assert)
        {
            byte[] matrix = CreateMatrix();
            Set(matrix, 0, 0x00, 0x01, 0x00, 0x06);
            Set(matrix, 1, 0x00, 0x02, 0x00, 0x00);
            Set(matrix, 2, 0x01, 0x01, 0x01, 0x00);
            Set(matrix, 3, 0x02, 0x00, 0x00, 0xCD);
            Set(matrix, 4, 0x07, 0x00, 0x00, 0x01);
            Set(matrix, 5, 0x08, 0x03, 0x01, 0x00);
            Set(matrix, 6, 0x0D, 0x00, 0x00, 0x00);
            Set(matrix, 8, 0x01, 0x08, 0x00, 0x00);
            Set(matrix, 12, 0x0D, 0x01, 0x00, 0x00);
            Set(matrix, 13, 0x00, 0x00, 0x00, 0x68);
            Set(matrix, 14, 0x00, 0x00, 0x00, 0x69);
            Set(matrix, 15, 0x00, 0x00, 0x00, 0x73);
            Set(matrix, 16, 0x00, 0x00, 0x00, 0x67);
            for (int usage = 0xE0; usage <= 0xE7; usage++)
            {
                Set(matrix, 17 + usage - 0xE0, 0x00, 0x00, 0x00, (byte)usage);
            }

            IList<F87ProWiredMatrixSlot> slots =
                F87ProWiredMatrixDecoder.DecodeLayer(0, matrix);

            assert(slots.Count == 127,
                "matrix decoder returns all assignment slots but not the signature slot.");
            assert(slots[0].KeyLabel == "Esc" &&
                slots[0].Kind == F87ProWiredMatrixValueKind.Keyboard &&
                slots[0].Description == "键盘：LCtrl + C" &&
                slots[0].IsFullyDecoded,
                "keyboard combination is decoded with its physical key label.");
            assert(slots[1].Kind == F87ProWiredMatrixValueKind.Keyboard &&
                slots[1].Description == "键盘：LShift" &&
                slots[1].IsFullyDecoded,
                "a standalone modifier is decoded.");
            assert(slots[2].Kind == F87ProWiredMatrixValueKind.Mouse &&
                slots[2].Description == "鼠标左键（连击 1 次，间隔原始值 0）" &&
                slots[2].IsFullyDecoded,
                "documented mouse-button and raw repeat fields are shown.");
            assert(slots[3].Kind == F87ProWiredMatrixValueKind.Multimedia &&
                slots[3].Description == "多媒体：播放/暂停" &&
                slots[3].IsFullyDecoded,
                "documented consumer usages are decoded.");
            assert(slots[4].Kind == F87ProWiredMatrixValueKind.BuiltIn &&
                slots[4].Description == "键盘内置功能：锁 Win 键" &&
                slots[4].IsFullyDecoded,
                "documented built-in key functions are decoded.");
            assert(slots[5].Kind == F87ProWiredMatrixValueKind.Lighting &&
                slots[5].Description == "灯光控制：键盘背光亮度（增加）" &&
                slots[5].IsFullyDecoded,
                "documented light-control fields are decoded.");
            assert(slots[6].Kind == F87ProWiredMatrixValueKind.Fn &&
                slots[6].Description == "Fn 键：FN1" &&
                slots[6].IsFullyDecoded,
                "documented Fn selectors are decoded.");
            assert(slots[12].Kind == F87ProWiredMatrixValueKind.Fn &&
                slots[12].Description == "Fn 键：FN2" &&
                slots[12].IsFullyDecoded,
                "the FN2 selector is decoded.");
            assert(slots[13].Kind == F87ProWiredMatrixValueKind.Keyboard &&
                slots[13].Description == "键盘：F13" &&
                slots[13].IsFullyDecoded,
                "F13 usage is decoded.");
            assert(slots[14].Kind == F87ProWiredMatrixValueKind.Keyboard &&
                slots[14].Description == "键盘：F14" &&
                slots[14].IsFullyDecoded,
                "F14 usage is decoded.");
            assert(slots[15].Kind == F87ProWiredMatrixValueKind.Keyboard &&
                slots[15].Description == "键盘：F24" &&
                slots[15].IsFullyDecoded,
                "F24 usage is decoded.");
            assert(slots[16].Kind == F87ProWiredMatrixValueKind.Keyboard &&
                slots[16].Description == "键盘：Num =" &&
                slots[16].IsFullyDecoded,
                "keypad equal usage is decoded.");
            string[] modifierNames =
            {
                "LCtrl", "LShift", "LAlt", "LWin",
                "RCtrl", "RShift", "RAlt", "RWin"
            };
            for (int index = 0; index < modifierNames.Length; index++)
            {
                assert(slots[17 + index].Kind ==
                        F87ProWiredMatrixValueKind.Keyboard &&
                    slots[17 + index].Description ==
                        "键盘：" + modifierNames[index] &&
                    slots[17 + index].IsFullyDecoded,
                    modifierNames[index] + " is decoded as a standalone key.");
            }
            assert(slots[8].Kind == F87ProWiredMatrixValueKind.Mouse &&
                slots[8].Description == "鼠标滚轮上" &&
                slots[8].IsFullyDecoded,
                "documented wheel directions are decoded.");
            assert(slots[23].KeyLabel == null && slots[23].Slot == 23,
                "reserved matrix slots remain visible without invented key labels.");
        }

        private static void PreservesUnknownsWithoutInterpretingThem(
            Action<bool, string> assert)
        {
            byte[] matrix = CreateMatrix();
            Set(matrix, 0, 0x00, 0x00, 0x00, 0xA5);
            Set(matrix, 1, 0x02, 0x00, 0x7F, 0x01);
            Set(matrix, 2, 0x03, 0x04, 0x09, 0x22);
            Set(matrix, 3, 0x07, 0x00, 0x00, 0x0A);
            Set(matrix, 4, 0x08, 0x09, 0x01, 0x00);
            Set(matrix, 5, 0x0D, 0x02, 0x00, 0x00);
            Set(matrix, 6, 0xFE, 0x11, 0x22, 0x33);

            IList<F87ProWiredMatrixSlot> slots =
                F87ProWiredMatrixDecoder.DecodeLayer(0, matrix);

            assert(slots[0].Kind == F87ProWiredMatrixValueKind.Keyboard &&
                !slots[0].IsFullyDecoded &&
                slots[0].Description.IndexOf(
                    "未知 HID",
                    StringComparison.Ordinal) >= 0,
                "unknown keyboard usages remain labeled unknown.");
            assert(slots[1].Kind == F87ProWiredMatrixValueKind.Multimedia &&
                !slots[1].IsFullyDecoded &&
                slots[1].Description.IndexOf(
                    "0x7F01",
                    StringComparison.Ordinal) >= 0,
                "unknown multimedia usages keep their numeric usage code.");
            assert(slots[2].Kind == F87ProWiredMatrixValueKind.Macro &&
                !slots[2].IsFullyDecoded &&
                slots[2].Description.IndexOf(
                    "未解析",
                    StringComparison.Ordinal) >= 0 &&
                slots[2].RawHex == "03 04 09 22",
                "macro data stays uninterpreted and byte-exact.");
            assert(slots[3].Kind == F87ProWiredMatrixValueKind.BuiltIn &&
                !slots[3].IsFullyDecoded &&
                slots[3].Description.IndexOf(
                    "含义未确认",
                    StringComparison.Ordinal) >= 0,
                "Fn+G remains explicitly unverified.");
            assert(slots[4].Kind == F87ProWiredMatrixValueKind.Lighting &&
                !slots[4].IsFullyDecoded &&
                slots[4].RawHex == "08 09 01 00",
                "unknown light-control fields remain raw.");
            assert(slots[5].Kind == F87ProWiredMatrixValueKind.Unknown &&
                slots[5].RawHex == "0D 02 00 00",
                "unrecognized Fn combinations remain raw and unknown.");
            assert(slots[6].Kind == F87ProWiredMatrixValueKind.Unknown &&
                slots[6].RawHex == "FE 11 22 33",
                "unrecognized value types remain raw and unknown.");
            assert(slots[6].RawBytes[0] == 0xFE &&
                slots[6].RawBytes[3] == 0x33,
                "raw byte access preserves the complete source value.");
        }

        private static void HandlesLayerEmptyValuesConservatively(
            Action<bool, string> assert)
        {
            byte[] matrix = CreateMatrix();
            F87ProWiredMatrixSlot defaultSlot =
                F87ProWiredMatrixDecoder.DecodeLayer(0, matrix)[0];
            F87ProWiredMatrixSlot fn1Slot =
                F87ProWiredMatrixDecoder.DecodeLayer(1, matrix)[0];
            F87ProWiredMatrixSlot fn2Slot =
                F87ProWiredMatrixDecoder.DecodeLayer(2, matrix)[0];
            F87ProWiredMatrixSlot tapSlot =
                F87ProWiredMatrixDecoder.DecodeLayer(3, matrix)[0];

            assert(defaultSlot.Kind == F87ProWiredMatrixValueKind.Empty &&
                defaultSlot.EmptyMeaning ==
                    F87ProWiredMatrixEmptyMeaning.NoFunction &&
                defaultSlot.IsFullyDecoded,
                "default-layer zero remains a no-function mapping.");
            assert(fn1Slot.EmptyMeaning ==
                    F87ProWiredMatrixEmptyMeaning.InheritDefault &&
                fn1Slot.Description == "沿用默认层映射",
                "FN1 zero is explicitly decoded as inherit-default.");
            assert(fn2Slot.EmptyMeaning ==
                    F87ProWiredMatrixEmptyMeaning.Unverified &&
                !fn2Slot.IsFullyDecoded &&
                fn2Slot.Description.IndexOf(
                    "未验证",
                    StringComparison.Ordinal) >= 0,
                "FN2 zero semantics are not guessed.");
            assert(tapSlot.EmptyMeaning ==
                    F87ProWiredMatrixEmptyMeaning.Unverified &&
                !tapSlot.IsFullyDecoded,
                "Tap zero semantics remain unverified.");
        }

        private static void ValidatesInputAndKeepsResultsReadOnly(
            Action<bool, string> assert)
        {
            byte[] matrix = CreateMatrix();
            IList<F87ProWiredMatrixSlot> slots =
                F87ProWiredMatrixDecoder.DecodeLayer(0, matrix);

            byte[] exposed = slots[0].RawBytes;
            exposed[0] = 0xFF;
            assert(slots[0].RawBytes[0] == 0,
                "decoded raw bytes are copied on access.");

            bool listReadOnly = false;
            try
            {
                slots[0] = slots[1];
            }
            catch (NotSupportedException)
            {
                listReadOnly = true;
            }
            assert(listReadOnly,
                "the decoded slot collection cannot be modified by callers.");

            Throws<InvalidDataException>(
                delegate
                {
                    F87ProWiredMatrixDecoder.DecodeLayer(
                        0,
                        new byte[F87ProWiredFeatureCodec.MatrixLength - 1]);
                },
                assert,
                "a matrix with the wrong length is rejected.");

            matrix[0x1FE] = 0;
            Throws<InvalidDataException>(
                delegate
                {
                    F87ProWiredMatrixDecoder.DecodeLayer(0, matrix);
                },
                assert,
                "a matrix with the wrong signature is rejected.");

            Throws<ArgumentOutOfRangeException>(
                delegate
                {
                    F87ProWiredMatrixDecoder.DecodeLayer(4, CreateMatrix());
                },
                assert,
                "a layer outside the documented 0-3 range is rejected.");
        }

        private static byte[] CreateMatrix()
        {
            byte[] matrix = new byte[F87ProWiredFeatureCodec.MatrixLength];
            matrix[0x1FC] = 0;
            matrix[0x1FD] = 0;
            matrix[0x1FE] = 0x5A;
            matrix[0x1FF] = 0xA5;
            return matrix;
        }

        private static void Set(
            byte[] matrix,
            int slot,
            byte first,
            byte second,
            byte third,
            byte fourth)
        {
            int offset = slot * 4;
            matrix[offset] = first;
            matrix[offset + 1] = second;
            matrix[offset + 2] = third;
            matrix[offset + 3] = fourth;
        }

        private static void Throws<TException>(
            Action action,
            Action<bool, string> assert,
            string message)
            where TException : Exception
        {
            bool thrown = false;
            try
            {
                action();
            }
            catch (TException)
            {
                thrown = true;
            }
            assert(thrown, message);
        }
    }
}
