using System;
using PulseDrive.Core.Devices.Aula;
using PulseDrive.Core.Transport;

namespace PulseDrive.Core.Tests
{
    internal static class F87ProConnectionClassifierTests
    {
        public static void Run(Action<bool, string> assert)
        {
            HidEndpoint wireless = new HidEndpoint(
                "wireless",
                0x3554,
                0xFA09,
                0xFF02,
                0x0002,
                20,
                20,
                0);
            HidEndpoint wired = new HidEndpoint(
                "wired",
                0x258A,
                0x010C,
                0x0001,
                0x0001,
                64,
                64,
                520);
            HidEndpoint unrelated = new HidEndpoint(
                "other",
                0x258A,
                0x010D,
                0x0001,
                0x0001,
                64,
                64,
                520);

            assert(
                F87ProConnectionClassifier.IsWirelessReceiverEndpoint(wireless),
                "F87 classifier accepts the observed 2.4G receiver descriptor.");
            assert(
                !F87ProConnectionClassifier.IsWirelessReceiverEndpoint(wired),
                "F87 classifier does not route wired evidence into the wireless protocol.");
            assert(
                F87ProConnectionClassifier.IsWiredKeyboardEvidenceEndpoint(wired),
                "F87 classifier recognizes the documented wired product identity.");
            assert(
                !F87ProConnectionClassifier.IsWiredKeyboardEvidenceEndpoint(unrelated),
                "F87 classifier rejects the community-only wireless product identity.");
        }
    }
}
