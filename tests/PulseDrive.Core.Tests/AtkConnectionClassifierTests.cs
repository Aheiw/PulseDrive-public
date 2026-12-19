using System;
using PulseDrive.Core.Devices.Atk;
using PulseDrive.Core.Transport;

namespace PulseDrive.Core.Tests
{
    internal static class AtkConnectionClassifierTests
    {
        public static void Run(Action<bool, string> assert)
        {
            HidEndpoint mouse = new HidEndpoint(
                "mouse",
                0x3554,
                0xF58F,
                0xFF02,
                0x0002,
                17,
                17,
                0);
            HidEndpoint dongle = new HidEndpoint(
                "dongle",
                0x3554,
                0xF58E,
                0xFF02,
                0x0002,
                17,
                17,
                0);
            HidEndpoint featureOnly = new HidEndpoint(
                "feature-only",
                0x3554,
                0xF58F,
                0xFF04,
                0x0002,
                0,
                0,
                8);
            HidEndpoint wrongLength = new HidEndpoint(
                "wrong-length",
                0x3554,
                0xF58F,
                0xFF02,
                0x0002,
                17,
                18,
                0);

            assert(
                DragonflyR1SeConnectionClassifier.Classify(mouse) ==
                    DragonflyR1SeEndpointRole.MouseControl,
                "ATK classifier recognizes the observed F58F mouse control endpoint.");
            assert(
                DragonflyR1SeConnectionClassifier.IsMouseControlEndpoint(mouse),
                "ATK classifier accepts the complete mouse descriptor shape.");
            assert(
                DragonflyR1SeConnectionClassifier.Classify(dongle) ==
                    DragonflyR1SeEndpointRole.DongleControl,
                "ATK classifier labels F58E as a dongle, not as the mouse.");
            assert(
                !DragonflyR1SeConnectionClassifier.IsMouseControlEndpoint(dongle),
                "ATK classifier does not route the dongle through the mouse path.");
            assert(
                DragonflyR1SeConnectionClassifier.Classify(featureOnly) ==
                    DragonflyR1SeEndpointRole.Unknown,
                "ATK classifier leaves the FF04 feature-only collection unmapped.");
            assert(
                DragonflyR1SeConnectionClassifier.Classify(wrongLength) ==
                    DragonflyR1SeEndpointRole.Unknown,
                "ATK classifier rejects a candidate with an unobserved report length.");
            assert(
                DragonflyR1SeConnectionClassifier.Classify(null) ==
                    DragonflyR1SeEndpointRole.Unknown,
                "ATK classifier treats a missing endpoint as unknown.");
            assert(!DragonflyR1SeConnectionClassifier.HasVerifiedSettingsWritePath(mouse) &&
                !DragonflyR1SeConnectionClassifier.HasVerifiedSettingsWritePath(dongle) &&
                !DragonflyR1SeConnectionClassifier.HasVerifiedSettingsWritePath(featureOnly),
                "Candidate ATK descriptors never establish a verified settings write path.");
        }
    }
}
