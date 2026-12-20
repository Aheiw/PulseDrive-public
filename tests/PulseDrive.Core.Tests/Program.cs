using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using PulseDrive.Core.Devices.Atk;
using PulseDrive.Core.Devices.Aula;
using PulseDrive.Core.Devices;
using PulseDrive.Core.Protocols.Aula;
using PulseDrive.Core.Protocols.Atk;
using PulseDrive.Core.Transport;
using PulseDrive.Windows;

namespace PulseDrive.Core.Tests
{
    internal static class Program
    {
        private static int _assertions;

        private static int Main()
        {
            try
            {
                string[] arguments = Environment.GetCommandLineArgs();
                if (arguments.Length == 4 && arguments[1] == "--atk-recovery-crash-fixture")
                    return AtkCompleteConfigurationTests.RunCrashFixture(arguments[2], arguments[3]);
                if (Environment.CommandLine.IndexOf("--test-atk", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    RunAtkTests();
                    Console.WriteLine("PASS: {0} ATK offline assertions", _assertions);
                    return 0;
                }
                if (Environment.CommandLine.IndexOf("--backup-atk-complete", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return BackupAtkCompleteOnce();
                }
                if (Environment.CommandLine.IndexOf(
                    "--test-f87-wired-keyboard",
                    StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    F87BoardTests.Run(True);
                    _assertions += F87ProWiredReadServiceTests.Run();
                    _assertions +=
                        F87ProWiredKeyAssignmentServiceTests.Run();
                    F87ProWiredMatrixDecoderTests.Run(True);
                    Console.WriteLine(
                        "PASS: {0} F87 wired keyboard assertions",
                        _assertions);
                    return 0;
                }
                if (Environment.CommandLine.IndexOf(
                    "--test-f87-macro-workflow",
                    StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    F87MacroTests.Run(True);
                    F87MacroRecordingTests.Run(True);
                    F87MacroLibraryTests.Run(True);
                    F87MacroReferencePreviewTests.Run(True);
                    F87KeyAssignmentDraftTests.Run(True);
                    Console.WriteLine(
                        "PASS: {0} F87 macro workflow assertions",
                        _assertions);
                    return 0;
                }
                if (Environment.CommandLine.IndexOf(
                    "--test-f87-keyboard-profiles",
                    StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    F87KeyAssignmentProfileLibraryTests.Run(True);
                    Console.WriteLine(
                        "PASS: {0} F87 keyboard profile assertions",
                        _assertions);
                    return 0;
                }
                if (Environment.CommandLine.IndexOf(
                    "--test-f87-key-assignment",
                    StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    F87ProKeyboardLayoutTests.Run(True);
                    F87KeyAssignmentDraftTests.Run(True);
                    F87KeyAssignmentDraftStoreTests.Run(True);
                    F87KeyAssignmentProfileLibraryTests.Run(True);
                    Console.WriteLine(
                        "PASS: {0} F87 key assignment assertions",
                        _assertions);
                    return 0;
                }
                if (Environment.CommandLine.IndexOf(
                    "--test-f87-macro",
                    StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    F87MacroTests.Run(True);
                    Console.WriteLine(
                        "PASS: {0} F87 macro assertions",
                        _assertions);
                    return 0;
                }
                if (Environment.CommandLine.IndexOf("--enumerate-hid", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    EnumerateTargetHardware();
                    return 0;
                }
                if (Environment.CommandLine.IndexOf("--read-f87-battery", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return ReadF87BatteryOnce();
                }
                if (Environment.CommandLine.IndexOf("--read-atk-battery", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return ReadAtkBatteryOnce();
                }
                if (Environment.CommandLine.IndexOf("--read-atk-settings", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return ReadAtkSettingsOnce();
                }
                if (Environment.CommandLine.IndexOf("--read-atk-identity", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return ReadAtkIdentityOnce();
                }
                if (Environment.CommandLine.IndexOf("--read-atk-device-info", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return ReadAtkDeviceInfoOnce();
                }
                if (Environment.CommandLine.IndexOf("--read-atk-macros", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return ReadAtkMacrosOnce();
                }
                if (Environment.CommandLine.IndexOf("--read-atk-buttons", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return ReadAtkButtonsOnce();
                }
                if (Environment.CommandLine.IndexOf("--read-f87-settings", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return ReadF87SettingsOnce();
                }
                if (Environment.CommandLine.IndexOf("--read-f87-identity", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return ReadF87IdentityOnce();
                }
                FreshBatteryValuesAreBounded();
                UnknownBatteryDoesNotInventAValue();
                StaleBatteryKeepsTheOriginalTimestamp();
                BatteryObservationPolicyTests.Run(True);
                AtkDeviceInfoTests.Run(True);
                AtkConnectionClassifierTests.Run(True);
                AtkCompleteConfigurationTests.Run(True);
                AtkMouseMacroCodecTests.Run(True);
                AtkMouseButtonTests.Run(True);
                AtkMouseMacroReaderTests.Run(True);
                AtkMouseMacroSnapshotTests.Run(True);
                AtkMouseCapabilitySnapshotTests.Run(True);
                AtkMouseDpiCodecTests.Run(True);
                AtkMouseDpiSettingsServiceTests.Run(True);
                AtkMousePerformanceSettingsServiceTests.Run(True);
                AtkOfficialFeatureCatalogTests.Run(True);
                OfficialCatalogCoverageTests.Run(True);
                AtkCommandEvidenceCatalogTests.Run(True);
                F87ProKeyboardLayoutTests.Run(True);
                F87ProConnectionClassifierTests.Run(True);
                F87ProWiredFeatureCodecTests.Run(True);
                F87ProWiredFeatureReaderTests.Run(True);
                _assertions += F87ProWiredReadServiceTests.Run();
                _assertions += F87ProWiredKeyAssignmentServiceTests.Run();
                F87BoardTests.Run(True);
                _assertions += F87ProWiredLightingServiceTests.Run();
                _assertions += F87ProWiredRgbLightingServiceTests.Run();
                F87ProWiredMatrixDecoderTests.Run(True);
                F87ProOfficialLightingCatalogTests.Run(True);
                F87ProOfficialFeatureCatalogTests.Run(True);
                F87ProOfficialMusicCatalogTests.Run(True);
                F87ProOfficialAssignmentCatalogTests.Run(True);
                F87MacroTests.Run(True);
                F87MacroRecordingTests.Run(True);
                F87MacroLibraryTests.Run(True);
                F87KeyAssignmentDraftTests.Run(True);
                F87KeyAssignmentDraftStoreTests.Run(True);
                F87KeyAssignmentProfileLibraryTests.Run(True);
                F87ProfileTests.Run(True);
                F87ProfileLibraryTests.Run(True);
                F87PerKeyColorDraftCodecTests.Run(True);
                F87ProfileApplyTests.Run(True);
                HidEndpointRejectsInvalidLengths();
                HidEndpointFormatsDescriptorIdentity();
                StartupRegistrationQuotesPathAndRemovesOnlyItsOwnValue();
                WindowsEnumeratorHonorsPreCanceledToken();
                WindowsHidTransportRejectsInvalidExchangesBeforeOpeningHandles();
                WindowsHidTransportSupportsOutputOnlySends();
                _assertions += WindowsHidFeatureReportTransportTests.Run();
                DeviceTransactionGateSerializesSameEndpoint();
                F87BatteryReplyIsValidatedWithoutGuessingStatus();
                F87SettingsSnapshotRequiresTenConsistentFrames();
                F87WirelessControlCodecBuildsValidatedWrites();
                F87WirelessControlCodecPreservesConfigurationAndBoundsInputs();
                F87WirelessControlCodecIgnoresOnlyTheFirmwareTrailerOnRollback();
                F87WirelessControlServiceRequiresBaselineAndBacksUpBeforeWrites();
                F87WirelessControlServiceRejectsUnrelatedReadbackChanges();
                F87WirelessControlServiceRollsBackReadableSettingsAfterFailure();
                WirelessRecoverySurvivesRestart();
                F87BatteryReaderUsesOnlyTheObservedWirelessEndpoint();
                F87SettingsReaderUsesValidatedMultiReportExchange();
                AtkMouseSettingsCodecRejectsUnverifiedFrames();
                AtkMouseBatteryReplyIsValidatedAndReadOnce();
                AtkMouseIdentityRequestAndReplyAreValidated();
                AtkMouseIdentityReaderUsesObservedEndpoint();
                AtkMouseSettingsApplyPreservesUneditedBytesAndBacksUpFirst();
                AtkMouseSettingsRejectsUnknownAndAcceptsPlusIdentities();
                AtkMouseSettingsRejectsStaleBaseline();
                AtkMouseSettingsRollsBackAmbiguousWrites();
                AtkMouseSettingsReportsIncompleteRollback();
                AtkMouseSettingsUsesOneTransactionDeadline();
                AtkMouseSettingsDoesNotRollbackAnUnsentWrite();

                Console.WriteLine("PASS: {0} assertions", _assertions);
                return 0;
            }
            catch (Exception error)
            {
                Console.Error.WriteLine(error);
                return 1;
            }
        }

        private static void RunAtkTests()
        {
            AtkDeviceInfoTests.Run(True);
            AtkConnectionClassifierTests.Run(True);
            AtkCompleteConfigurationTests.Run(True);
            AtkMouseMacroCodecTests.Run(True);
            AtkMouseButtonTests.Run(True);
            AtkMouseMacroReaderTests.Run(True);
            AtkMouseMacroSnapshotTests.Run(True);
            AtkMouseCapabilitySnapshotTests.Run(True);
            AtkMouseDpiCodecTests.Run(True);
            AtkMouseDpiSettingsServiceTests.Run(True);
            AtkMousePerformanceSettingsServiceTests.Run(True);
            AtkOfficialFeatureCatalogTests.Run(True);
            AtkCommandEvidenceCatalogTests.Run(True);
            AtkMouseSettingsCodecRejectsUnverifiedFrames();
            AtkMouseBatteryReplyIsValidatedAndReadOnce();
            AtkMouseIdentityRequestAndReplyAreValidated();
            AtkMouseIdentityReaderUsesObservedEndpoint();
            AtkMouseSettingsApplyPreservesUneditedBytesAndBacksUpFirst();
            AtkMouseSettingsRejectsUnknownAndAcceptsPlusIdentities();
            AtkMouseSettingsRejectsStaleBaseline();
            AtkMouseSettingsRollsBackAmbiguousWrites();
            AtkMouseSettingsReportsIncompleteRollback();
            AtkMouseSettingsUsesOneTransactionDeadline();
            AtkMouseSettingsDoesNotRollbackAnUnsentWrite();
        }

        private static void EnumerateTargetHardware()
        {
            WindowsHidEnumerator enumerator = new WindowsHidEnumerator();
            var endpoints = enumerator.EnumerateAsync(
                CancellationToken.None,
                delegate(string message) { Console.Error.WriteLine(message); })
                .GetAwaiter()
                .GetResult();
            int matches = 0;

            foreach (HidEndpoint endpoint in endpoints)
            {
                if (endpoint.VendorId != 0x3554 && endpoint.VendorId != 0x258A)
                {
                    continue;
                }

                matches++;
                Console.WriteLine(
                    "{0} page={1:X4} usage={2:X4} in={3} out={4} feature={5} inputIds={6} outputIds={7} featureIds={8}",
                    endpoint.DescriptorIdentity,
                    endpoint.UsagePage,
                    endpoint.Usage,
                    endpoint.InputReportLength,
                    endpoint.OutputReportLength,
                    endpoint.FeatureReportLength,
                    FormatReportIds(endpoint.InputReportIds),
                    FormatReportIds(endpoint.OutputReportIds),
                    FormatReportIds(endpoint.FeatureReportIds));
            }

            Console.WriteLine("Target-vendor endpoints: {0}", matches);
        }

        private static string FormatReportIds(IList<byte> ids)
        {
            if (ids == null) return "unknown";
            List<string> values = new List<string>();
            foreach (byte id in ids) values.Add(id.ToString("X2"));
            return "[" + String.Join(",", values) + "]";
        }

        private static int ReadF87IdentityOnce()
        {
            WindowsHidTransport transport = new WindowsHidTransport();
            IList<HidEndpoint> endpoints = transport.EnumerateAsync(
                CancellationToken.None).GetAwaiter().GetResult();
            List<HidEndpoint> candidates = new List<HidEndpoint>();
            foreach (HidEndpoint endpoint in endpoints)
                if (F87ProConnectionClassifier.HasConfirmedWirelessReportIds(endpoint))
                    candidates.Add(endpoint);
            if (candidates.Count != 1)
            {
                Console.Error.WriteLine("Identity skipped: expected one Report ID 13 receiver; found {0}.", candidates.Count);
                return 2;
            }
            F87ProWirelessIdentityReader reader = new F87ProWirelessIdentityReader(transport);
            try
            {
                F87ProWirelessConnectionObservation connection = reader.ConnectAsync(candidates[0],
                    TimeSpan.FromSeconds(3), CancellationToken.None).GetAwaiter().GetResult();
                Console.WriteLine("Receiver status=0x{0:X2}; notification observed={1}.",
                    connection.ReceiverStatus, connection.ConnectionNotificationObserved);
                Console.WriteLine("F87 Pro identity matched: {0}",
                    BitConverter.ToString(connection.Fingerprint));
                Console.WriteLine("One status query and one identity query; no configuration or reset commands.");
                return 0;
            }
            catch (F87ProWirelessConnectionTimeoutException error)
            {
                Console.Error.WriteLine("Connection stopped at {0}; raw status={1}.",
                    error.Stage, error.ReceiverStatus.HasValue
                        ? error.ReceiverStatus.Value.ToString("X2") : "unknown");
                Console.Error.WriteLine(error.Message);
            }
            catch (Exception error)
            {
                Console.Error.WriteLine("Connection query failed: {0}: {1}",
                    error.GetType().Name, error.Message);
            }
            Console.WriteLine("No settings/matrix writes, reset, initialization writes, or wake retries.");
            return 1;
        }

        private static int ReadF87BatteryOnce()
        {
            WindowsHidTransport transport = new WindowsHidTransport();
            var endpoints = transport.EnumerateAsync(CancellationToken.None)
                .GetAwaiter()
                .GetResult();
            List<HidEndpoint> candidates = new List<HidEndpoint>();
            foreach (HidEndpoint endpoint in endpoints)
            {
                if (endpoint.VendorId == 0x3554 &&
                    endpoint.ProductId == 0xFA09 &&
                    endpoint.UsagePage == 0xFF02 &&
                    endpoint.Usage == 0x0002 &&
                    endpoint.InputReportLength == 20 &&
                    endpoint.OutputReportLength == 20)
                {
                    candidates.Add(endpoint);
                }
            }

            if (candidates.Count != 1)
            {
                Console.Error.WriteLine(
                    "Read skipped: expected exactly one F87-compatible candidate interface, found {0}.",
                    candidates.Count);
                return 2;
            }

            BatteryObservation observation = new F87ProWirelessBatteryReader(transport)
                .ReadAsync(
                    candidates[0],
                    TimeSpan.FromMilliseconds(1800),
                    CancellationToken.None)
                .GetAwaiter()
                .GetResult();

            if (observation.Freshness != BatteryFreshness.Fresh)
            {
                Console.Error.WriteLine("Read completed without a valid battery value: {0}", observation.Detail);
                return 3;
            }

            Console.WriteLine(
                "Fresh battery: {0}%, charging={1}, observed={2:O}, detail={3}",
                observation.Percent.Value,
                observation.IsCharging.HasValue ? observation.IsCharging.Value.ToString() : "unknown",
                observation.ObservedAtUtc,
                observation.Detail);
            return 0;
        }

        private static int ReadAtkBatteryOnce()
        {
            WindowsHidTransport transport = new WindowsHidTransport();
            IList<HidEndpoint> endpoints = transport.EnumerateAsync(CancellationToken.None)
                .GetAwaiter()
                .GetResult();
            List<HidEndpoint> candidates = new List<HidEndpoint>();
            foreach (HidEndpoint endpoint in endpoints)
            {
                if (endpoint.VendorId == 0x3554 &&
                    (endpoint.ProductId == 0xF58E || endpoint.ProductId == 0xF58F) &&
                    endpoint.UsagePage == 0xFF02 &&
                    endpoint.Usage == 0x0002 &&
                    endpoint.InputReportLength == 17 &&
                    endpoint.OutputReportLength == 17 &&
                    endpoint.FeatureReportLength == 0)
                {
                    candidates.Add(endpoint);
                }
            }

            if (candidates.Count != 1)
            {
                Console.Error.WriteLine(
                    "ATK battery read skipped: expected exactly one 17-byte FF02 candidate interface, found {0}.",
                    candidates.Count);
                return 2;
            }

            BatteryObservation observation = new DragonflyR1SeBatteryReader(transport)
                .ReadAsync(
                    candidates[0],
                    TimeSpan.FromMilliseconds(1500),
                    CancellationToken.None)
                .GetAwaiter()
                .GetResult();

            if (observation.Freshness != BatteryFreshness.Fresh)
            {
                Console.Error.WriteLine(
                    "Read completed without a validated ATK battery value: {0}",
                    observation.Detail);
                return 3;
            }

            Console.WriteLine(
                "Fresh ATK battery: {0}%, charging={1}, observed={2:O}, endpoint={3}",
                observation.Percent.Value,
                observation.IsCharging.HasValue ? observation.IsCharging.Value.ToString() : "unknown",
                observation.ObservedAtUtc,
                candidates[0].DescriptorIdentity);
            return 0;
        }

        private static int ReadAtkSettingsOnce()
        {
            WindowsHidTransport transport = new WindowsHidTransport();
            IList<HidEndpoint> endpoints = transport.EnumerateAsync(CancellationToken.None)
                .GetAwaiter()
                .GetResult();
            List<HidEndpoint> candidates = new List<HidEndpoint>();
            foreach (HidEndpoint endpoint in endpoints)
            {
                if (endpoint.VendorId == 0x3554 &&
                    (endpoint.ProductId == 0xF58E || endpoint.ProductId == 0xF58F) &&
                    endpoint.UsagePage == 0xFF02 &&
                    endpoint.Usage == 0x0002 &&
                    endpoint.InputReportLength == 17 &&
                    endpoint.OutputReportLength == 17 &&
                    endpoint.FeatureReportLength == 0)
                {
                    candidates.Add(endpoint);
                }
            }

            if (candidates.Count != 1)
            {
                Console.Error.WriteLine(
                    "ATK settings read skipped: expected exactly one 17-byte FF02 candidate interface, found {0}.",
                    candidates.Count);
                return 2;
            }

            string backupDirectory = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "PulseDrive",
                "backups");
            DragonflyR1SeMouseSettings settings;
            try
            {
                settings = new DragonflyR1SeMouseSettingsService(transport, backupDirectory)
                    .ReadAsync(
                        candidates[0],
                        TimeSpan.FromSeconds(5),
                        CancellationToken.None)
                    .GetAwaiter()
                    .GetResult();
            }
            catch (Exception error)
            {
                Console.Error.WriteLine(
                    "ATK settings read returned no validated response: {0}: {1}. No retry or write was sent.",
                    error.GetType().Name,
                    error.Message.TrimEnd('.'));
                return 3;
            }

            Console.WriteLine(
                "ATK settings: report-rate={0} Hz, DPI-stages={1}, current-stage={2}, debounce={3} ms, endpoint={4}",
                settings.ReportRateHertz,
                settings.DpiStageCount,
                settings.CurrentDpiStage,
                settings.DebounceMilliseconds,
                candidates[0].DescriptorIdentity);
            return 0;
        }

        private static int ReadAtkIdentityOnce()
        {
            WindowsHidTransport transport = new WindowsHidTransport();
            IList<HidEndpoint> endpoints = transport.EnumerateAsync(CancellationToken.None)
                .GetAwaiter()
                .GetResult();
            List<HidEndpoint> candidates = new List<HidEndpoint>();
            foreach (HidEndpoint endpoint in endpoints)
            {
                if (endpoint.VendorId == 0x3554 &&
                    (endpoint.ProductId == 0xF58E || endpoint.ProductId == 0xF58F) &&
                    endpoint.UsagePage == 0xFF02 &&
                    endpoint.Usage == 0x0002 &&
                    endpoint.InputReportLength == 17 &&
                    endpoint.OutputReportLength == 17)
                {
                    candidates.Add(endpoint);
                }
            }

            if (candidates.Count != 1)
            {
                Console.Error.WriteLine(
                    "Identity read skipped: expected exactly one ATK candidate interface, found {0}.",
                    candidates.Count);
                return 2;
            }

            string backupDirectory = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "PulseDrive",
                "backups");
            DragonflyR1SeDeviceIdentity identity;
            try
            {
                identity = new DragonflyR1SeMouseSettingsService(transport, backupDirectory)
                    .ReadIdentityAsync(
                        candidates[0],
                        TimeSpan.FromMilliseconds(1500),
                        CancellationToken.None)
                    .GetAwaiter()
                    .GetResult();
            }
            catch (Exception error)
            {
                Console.Error.WriteLine(
                    "Identity read returned no validated response: {0}: {1}. No retry was sent.",
                    error.GetType().Name,
                    error.Message.TrimEnd('.'));
                return 3;
            }

            Console.WriteLine(
                "CID={0:X2} MID={1:X2} protocol-model={2} endpoint={3}",
                identity.Cid,
                identity.Mid,
                identity.Model,
                candidates[0].DescriptorIdentity);
            return 0;
        }

        private static int BackupAtkCompleteOnce()
        {
            WindowsHidTransport transport = new WindowsHidTransport();
            IList<HidEndpoint> endpoints = transport.EnumerateAsync(CancellationToken.None).GetAwaiter().GetResult();
            List<HidEndpoint> candidates = new List<HidEndpoint>();
            foreach (HidEndpoint endpoint in endpoints)
                if (DragonflyR1SeConnectionClassifier.IsMouseControlEndpoint(endpoint) ||
                    DragonflyR1SeConnectionClassifier.IsDongleControlEndpoint(endpoint))
                    candidates.Add(endpoint);
            if (candidates.Count != 1)
            {
                Console.Error.WriteLine("Complete ATK backup skipped: candidate count={0}.", candidates.Count);
                return 2;
            }
            string directory = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "atk-device-backups");
            try
            {
                string path = new DragonflyR1SeConfigurationService(transport, directory)
                    .BackupAsync(candidates[0], TimeSpan.FromMinutes(2), CancellationToken.None).GetAwaiter().GetResult();
                DragonflyR1SeRawBackup backup = DragonflyR1SeRawBackupFile.Load(path);
                Console.WriteLine("Complete scoped ATK backup: CID={0:X2} MID={1:X2} firmware={2:X}.{3:X2} profile={4} frames={5}",
                    backup.Identity.Cid, backup.Identity.Mid, backup.FirmwareMajor, backup.FirmwareMinor,
                    backup.ProfileIndex, backup.ObservedFrameCount);
                Console.WriteLine("Verified backup: {0}", path);
                return 0;
            }
            catch (Exception error)
            {
                Console.Error.WriteLine("Complete ATK backup failed: {0}: {1}. No retry or device write.",
                    error.GetType().Name, error.Message);
                return 3;
            }
        }

        private static int ReadAtkDeviceInfoOnce()
        {
            WindowsHidTransport transport = new WindowsHidTransport();
            IList<HidEndpoint> endpoints = transport.EnumerateAsync(CancellationToken.None)
                .GetAwaiter()
                .GetResult();
            List<HidEndpoint> candidates = new List<HidEndpoint>();
            foreach (HidEndpoint endpoint in endpoints)
            {
                if (endpoint.VendorId == 0x3554 &&
                    (endpoint.ProductId == 0xF58E || endpoint.ProductId == 0xF58F) &&
                    endpoint.UsagePage == 0xFF02 &&
                    endpoint.Usage == 0x0002 &&
                    endpoint.InputReportLength == 17 &&
                    endpoint.OutputReportLength == 17)
                {
                    candidates.Add(endpoint);
                }
            }

            if (candidates.Count != 1)
            {
                Console.Error.WriteLine(
                    "Device-info read skipped: expected exactly one ATK candidate interface, found {0}.",
                    candidates.Count);
                return 2;
            }

            try
            {
                DragonflyR1SeDeviceInfo info = new DragonflyR1SeDeviceInfoReader(transport)
                    .ReadAsync(
                        candidates[0],
                        TimeSpan.FromSeconds(4),
                        CancellationToken.None)
                    .GetAwaiter()
                    .GetResult();

                Console.WriteLine(
                    "Read-only ATK info: firmware={0} (status=0x{1:X2}), raw-config-index=0x{2:X2} (status=0x{3:X2}), endpoint={4}",
                    info.FirmwareVersion,
                    info.FirmwareRawStatusCode,
                    info.CurrentConfigIndex,
                    info.CurrentConfigRawStatusCode,
                    candidates[0].DescriptorIdentity);
                return 0;
            }
            catch (Exception error)
            {
                Console.Error.WriteLine(
                    "Device-info read returned no validated response: {0}. No retry or write was sent.",
                    error.GetType().Name);
                return 3;
            }
        }

        private static int ReadAtkMacrosOnce()
        {
            WindowsHidTransport transport = new WindowsHidTransport();
            IList<HidEndpoint> endpoints = transport.EnumerateAsync(CancellationToken.None)
                .GetAwaiter()
                .GetResult();
            List<HidEndpoint> candidates = new List<HidEndpoint>();
            foreach (HidEndpoint endpoint in endpoints)
            {
                if (endpoint.VendorId == 0x3554 &&
                    endpoint.ProductId == 0xF58F &&
                    endpoint.UsagePage == 0xFF02 &&
                    endpoint.Usage == 0x0002 &&
                    endpoint.InputReportLength == 17 &&
                    endpoint.OutputReportLength == 17)
                {
                    candidates.Add(endpoint);
                }
            }

            if (candidates.Count != 1)
            {
                Console.Error.WriteLine(
                    "Macro read skipped: expected exactly one ATK candidate interface, found {0}.",
                    candidates.Count);
                return 2;
            }

            try
            {
                IList<DragonflyR1SeMouseMacro> macros =
                    new DragonflyR1SeMouseMacroReader(transport)
                        .ReadAsync(
                            candidates[0],
                            TimeSpan.FromSeconds(60),
                            CancellationToken.None)
                        .GetAwaiter()
                        .GetResult();

                foreach (DragonflyR1SeMouseMacro macro in macros)
                {
                    Console.WriteLine(
                        "Read-only ATK macro slot {0}: {1} actions",
                        macro.SlotIndex,
                        macro.ActionCount);
                }
                Console.WriteLine(
                    "Macro contents were not saved or printed; endpoint={0}",
                    candidates[0].DescriptorIdentity);
                return 0;
            }
            catch (Exception error)
            {
                Console.Error.WriteLine(
                    "Macro read returned no complete validated snapshot: {0}. No retry or write was sent.",
                    error.GetType().Name);
                return 3;
            }
        }

        private static int ReadAtkButtonsOnce()
        {
            WindowsHidTransport transport = new WindowsHidTransport();
            IList<HidEndpoint> endpoints = transport.EnumerateAsync(CancellationToken.None)
                .GetAwaiter().GetResult();
            List<HidEndpoint> candidates = new List<HidEndpoint>();
            foreach (HidEndpoint endpoint in endpoints)
            {
                if (DragonflyR1SeConnectionClassifier.IsMouseControlEndpoint(endpoint))
                    candidates.Add(endpoint);
            }
            if (candidates.Count != 1)
            {
                Console.Error.WriteLine(
                    "Button read skipped: expected exactly one F58F candidate, found {0}. No HID request sent.",
                    candidates.Count);
                return 2;
            }
            try
            {
                DragonflyR1SeMouseButtonSnapshot snapshot = new DragonflyR1SeMouseButtonReader(transport)
                    .ReadAsync(candidates[0], TimeSpan.FromSeconds(5), CancellationToken.None)
                    .GetAwaiter().GetResult();
                Console.WriteLine(
                    "Read-only ATK button records={0}; CID={1:X2}, MID={2:X2}; endpoint={3}. No write or export.",
                    snapshot.Records.Count, snapshot.Identity.Cid, snapshot.Identity.Mid,
                    candidates[0].DescriptorIdentity);
                for (int index = 0; index < snapshot.RawStatusCodes.Count; index++)
                    Console.WriteLine("Block 0x{0:X2} raw-status=0x{1:X2}",
                        DragonflyR1SeMouseButtonCodec.ReadAddresses[index], snapshot.RawStatusCodes[index]);
                return 0;
            }
            catch (Exception error)
            {
                Console.Error.WriteLine(
                    "Button read returned no validated response: {0}. No retry or write was sent.",
                    error.GetType().Name);
                return 3;
            }
        }

        private static int ReadF87SettingsOnce()
        {
            WindowsHidTransport transport = new WindowsHidTransport();
            IList<HidEndpoint> endpoints = transport.EnumerateAsync(CancellationToken.None)
                .GetAwaiter()
                .GetResult();
            List<HidEndpoint> candidates = new List<HidEndpoint>();
            foreach (HidEndpoint endpoint in endpoints)
            {
                if (endpoint.VendorId == 0x3554 &&
                    endpoint.ProductId == 0xFA09 &&
                    endpoint.UsagePage == 0xFF02 &&
                    endpoint.Usage == 0x0002 &&
                    endpoint.InputReportLength == 20 &&
                    endpoint.OutputReportLength == 20)
                {
                    candidates.Add(endpoint);
                }
            }

            if (candidates.Count != 1)
            {
                Console.Error.WriteLine(
                    "Settings read skipped: expected exactly one F87-compatible candidate interface, found {0}.",
                    candidates.Count);
                return 2;
            }

            try
            {
                F87ProWirelessConfiguration configuration =
                    new F87ProWirelessControlService(
                        transport,
                        Path.Combine(
                            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                            "PulseDrive",
                            "backups"))
                    .ReadAsync(
                        candidates[0],
                        TimeSpan.FromSeconds(8),
                        CancellationToken.None)
                    .GetAwaiter()
                    .GetResult();

                Console.WriteLine(
                    "Read-only F87 candidate settings: effect={0}, brightness={1}, speed={2}, spectrum={3}, sleep-minutes={4}, debounce-ms={5}, endpoint={6}",
                    configuration.EffectId,
                    FormatOptional(configuration.Brightness),
                    FormatOptional(configuration.Speed),
                    FormatOptional(configuration.IsSpectrumMode),
                    FormatOptional(configuration.SleepMinutes),
                    FormatOptional(configuration.DebounceMilliseconds),
                    candidates[0].DescriptorIdentity);
                return 0;
            }
            catch (Exception error)
            {
                Console.Error.WriteLine(
                    "Settings read returned no validated snapshot: {0}. No retry, raw dump, or write was performed.",
                    error.GetType().Name);
                return 3;
            }
        }

        private static string FormatOptional(decimal? value)
        {
            return value.HasValue ? value.Value.ToString() : "unknown";
        }

        private static string FormatOptional(bool? value)
        {
            return value.HasValue ? value.Value.ToString() : "unknown";
        }

        private static void FreshBatteryValuesAreBounded()
        {
            DateTimeOffset now = new DateTimeOffset(2026, 12, 17, 0, 0, 0, TimeSpan.Zero);
            BatteryObservation zero = BatteryObservation.Fresh(DeviceFamily.DragonflyR1Se, 0, false, now);
            BatteryObservation full = BatteryObservation.Fresh(DeviceFamily.AulaF87Pro, 100, true, now);

            Equal(0, zero.Percent.Value, "zero percent is valid");
            Equal(100, full.Percent.Value, "one hundred percent is valid");
            True(full.IsCharging.Value, "charging state is retained");
            Throws<ArgumentOutOfRangeException>(
                delegate { BatteryObservation.Fresh(DeviceFamily.DragonflyR1Se, 101, null, now); },
                "out-of-range battery values are rejected");
        }

        private static void UnknownBatteryDoesNotInventAValue()
        {
            BatteryObservation unknown = BatteryObservation.Unknown(
                DeviceFamily.AulaF87Pro,
                DateTimeOffset.UtcNow,
                "No valid response");

            True(!unknown.Percent.HasValue, "unknown is distinct from zero");
            Equal(BatteryFreshness.Unknown, unknown.Freshness, "unknown freshness is explicit");
        }

        private static void StaleBatteryKeepsTheOriginalTimestamp()
        {
            DateTimeOffset measured = new DateTimeOffset(2026, 12, 16, 12, 30, 0, TimeSpan.Zero);
            BatteryObservation stale = BatteryObservation.Stale(
                DeviceFamily.DragonflyR1Se,
                42,
                null,
                measured,
                "Timed out");

            Equal(42, stale.Percent.Value, "last known percentage is retained");
            Equal(measured, stale.ObservedAtUtc, "a stale read does not look newly measured");
            Equal(BatteryFreshness.Stale, stale.Freshness, "staleness is explicit");
        }

        private static void HidEndpointRejectsInvalidLengths()
        {
            Throws<ArgumentOutOfRangeException>(
                delegate
                {
                    new HidEndpoint(@"\\?\hid#test", 1, 2, 3, 4, -1, 1, 0);
                },
                "negative report lengths are rejected");
        }

        private static void HidEndpointFormatsDescriptorIdentity()
        {
            HidEndpoint endpoint = new HidEndpoint(
                @"\\?\hid#sample",
                0x3554,
                0xFA09,
                0xFF02,
                0x0002,
                20,
                20,
                0);

            Equal(
                "3554:FA09:FF02:0002",
                endpoint.DescriptorIdentity,
                "descriptor identity is deterministic");
        }

        private static void StartupRegistrationQuotesPathAndRemovesOnlyItsOwnValue()
        {
            FakeStartupCommandStore store = new FakeStartupCommandStore();
            store.Values["OtherApplication"] = "\"C:\\Other\\app.exe\"";
            StartupRegistration registration = new StartupRegistration(store);
            string executablePath = @"C:\Program Files\PulseDrive\PulseDrive.exe";

            registration.EnableFor(executablePath);

            Equal(
                "\"C:\\Program Files\\PulseDrive\\PulseDrive.exe\"",
                store.Values["PulseDrive"],
                "startup registration quotes paths containing spaces");
            True(registration.IsEnabled, "startup registration reports its enabled state");
            True(registration.IsEnabledFor(executablePath), "startup registration matches its executable path");
            True(
                !registration.IsEnabledFor(@"C:\Portable\PulseDrive.exe"),
                "startup registration distinguishes another executable path");

            registration.Disable();

            True(!registration.IsEnabled, "startup registration can be disabled");
            True(!store.Values.ContainsKey("PulseDrive"), "disable removes the PulseDrive value");
            Equal(
                "\"C:\\Other\\app.exe\"",
                store.Values["OtherApplication"],
                "disable leaves unrelated startup values unchanged");
            Throws<ArgumentException>(
                delegate { registration.EnableFor(" "); },
                "startup registration rejects an empty executable path");
        }

        private static void WindowsEnumeratorHonorsPreCanceledToken()
        {
            CancellationTokenSource source = new CancellationTokenSource();
            source.Cancel();

            Throws<OperationCanceledException>(
                delegate
                {
                    new WindowsHidEnumerator()
                        .EnumerateAsync(source.Token)
                        .GetAwaiter()
                        .GetResult();
                },
                "pre-canceled enumeration does not start");
            source.Dispose();
        }

        private static void WindowsHidTransportRejectsInvalidExchangesBeforeOpeningHandles()
        {
            WindowsHidTransport transport = new WindowsHidTransport();
            HidEndpoint endpoint = new HidEndpoint(
                @"\\?\hid#test",
                0x3554,
                0xFA09,
                0xFF02,
                0x0002,
                20,
                20,
                0);

            Throws<ArgumentException>(
                delegate
                {
                    transport.ExchangeAsync(
                        endpoint,
                        new byte[19],
                        TimeSpan.FromSeconds(1),
                        CancellationToken.None);
                },
                "wrong output report length is rejected before opening the device");

            Throws<ArgumentOutOfRangeException>(
                delegate
                {
                    transport.ExchangeAsync(
                        endpoint,
                        new byte[20],
                        TimeSpan.Zero,
                        CancellationToken.None);
                },
                "non-positive HID exchange timeout is rejected");

            Throws<ArgumentException>(
                delegate
                {
                    transport.SendAsync(
                        endpoint,
                        new byte[19],
                        TimeSpan.FromSeconds(1),
                        CancellationToken.None);
                },
                "wrong output report length is rejected before a send-only operation opens the device");

            Throws<ArgumentOutOfRangeException>(
                delegate
                {
                    transport.SendAsync(
                        endpoint,
                        new byte[20],
                        TimeSpan.Zero,
                        CancellationToken.None);
                },
                "non-positive send-only timeout is rejected");

            CancellationTokenSource canceled = new CancellationTokenSource();
            canceled.Cancel();
            Throws<OperationCanceledException>(
                delegate
                {
                    transport.ExchangeAsync(
                            endpoint,
                            new byte[20],
                            TimeSpan.FromSeconds(1),
                            canceled.Token)
                        .GetAwaiter()
                        .GetResult();
                },
                "canceled exchange does not open the device");
            Throws<OperationCanceledException>(
                delegate
                {
                    transport.SendAsync(
                            endpoint,
                            new byte[20],
                            TimeSpan.FromSeconds(1),
                            canceled.Token)
                        .GetAwaiter()
                        .GetResult();
                },
                "pre-canceled send-only operation does not open the device");
            canceled.Dispose();
        }

        private static void WindowsHidTransportSupportsOutputOnlySends()
        {
            WindowsHidTransport transport = new WindowsHidTransport();
            string outputPath = Path.Combine(
                Path.GetTempPath(),
                "PulseDrive.OutputOnly." + Guid.NewGuid().ToString("N"));
            HidEndpoint outputOnlyEndpoint = new HidEndpoint(
                outputPath,
                0x3554,
                0xFA09,
                0xFF02,
                0x0002,
                0,
                20,
                0);
            byte[] request = new byte[20];
            for (int index = 0; index < request.Length; index++)
            {
                request[index] = (byte)(index + 1);
            }

            try
            {
                using (FileStream writeOnlyLease = new FileStream(
                    outputPath,
                    FileMode.CreateNew,
                    FileAccess.Write,
                    FileShare.Write))
                {
                    transport.SendAsync(
                            outputOnlyEndpoint,
                            request,
                            TimeSpan.FromSeconds(2),
                            CancellationToken.None)
                        .GetAwaiter()
                        .GetResult();
                    writeOnlyLease.Flush();
                }

                byte[] received = File.ReadAllBytes(outputPath);
                Equal(request.Length, received.Length, "output-only send writes the full report");
                for (int index = 0; index < request.Length; index++)
                {
                    Equal(request[index], received[index], "output-only send preserves request bytes");
                }

                Throws<ArgumentException>(
                    delegate
                    {
                        transport.SendAsync(
                            outputOnlyEndpoint,
                            new byte[19],
                            TimeSpan.FromSeconds(1),
                            CancellationToken.None);
                    },
                    "send-only requests must match the output report length");

                Throws<ArgumentOutOfRangeException>(
                    delegate
                    {
                        transport.SendAsync(
                            outputOnlyEndpoint,
                            request,
                            TimeSpan.Zero,
                            CancellationToken.None);
                    },
                    "send-only requests reject non-positive timeouts");

                CancellationTokenSource canceled = new CancellationTokenSource();
                canceled.Cancel();
                Throws<OperationCanceledException>(
                    delegate
                    {
                        transport.SendAsync(
                                outputOnlyEndpoint,
                                request,
                                TimeSpan.FromSeconds(1),
                                canceled.Token)
                            .GetAwaiter()
                            .GetResult();
                    },
                    "pre-canceled output-only sends do not open the device");
                canceled.Dispose();
            }
            finally
            {
                if (File.Exists(outputPath))
                {
                    File.Delete(outputPath);
                }
            }

            HidEndpoint inputOnlyEndpoint = new HidEndpoint(
                @"\\?\hid#test-input-only",
                0x3554,
                0xFA09,
                0xFF02,
                0x0002,
                20,
                0,
                0);
            Throws<ArgumentException>(
                delegate
                {
                    transport.SendAsync(
                        inputOnlyEndpoint,
                        new byte[0],
                        TimeSpan.FromSeconds(1),
                        CancellationToken.None);
                },
                "send-only requests require a non-empty output report");

            Throws<ArgumentException>(
                delegate
                {
                    transport.ExchangeAsync(
                        outputOnlyEndpoint,
                        new byte[20],
                        TimeSpan.FromSeconds(1),
                        CancellationToken.None);
                },
                "request/response exchange still requires an input report");
        }

        private static void DeviceTransactionGateSerializesSameEndpoint()
        {
            HidEndpoint endpoint = new HidEndpoint(
                @"\\?\hid#transaction-gate-test-" + Guid.NewGuid().ToString("N"),
                0x3554,
                0xF58E,
                0xFF02,
                0x0002,
                17,
                17,
                0);
            IDisposable first = DeviceTransactionGate.AcquireAsync(
                endpoint,
                TimeSpan.FromSeconds(1),
                CancellationToken.None).GetAwaiter().GetResult();
            try
            {
                Throws<TimeoutException>(
                    delegate
                    {
                        DeviceTransactionGate.AcquireAsync(
                            endpoint,
                            TimeSpan.FromMilliseconds(25),
                            CancellationToken.None).GetAwaiter().GetResult();
                    },
                    "same-endpoint HID operations are serialized");
            }
            finally
            {
                first.Dispose();
            }

            using (DeviceTransactionGate.AcquireAsync(
                endpoint,
                TimeSpan.FromSeconds(1),
                CancellationToken.None).GetAwaiter().GetResult())
            {
            }
        }

        private static void F87BatteryReplyIsValidatedWithoutGuessingStatus()
        {
            byte[] query = F87ProWirelessCodec.CreateBatteryQuery();
            Equal(20, query.Length, "keyboard query uses a twenty-byte report");
            Equal((byte)0x13, query[0], "keyboard query prefix byte zero");
            Equal((byte)0x4A, query[1], "keyboard battery query command");
            Equal((byte)0x5D, query[19], "keyboard query checksum");

            byte[] response = new byte[20];
            response[0] = 0x13;
            response[1] = 0x4A;
            response[2] = 0x01;
            response[5] = 100;
            response[6] = 0x11;
            SetKeyboardChecksum(response);

            BatteryReply reply;
            True(
                F87ProWirelessCodec.TryParseBatteryReply(response, out reply),
                "valid keyboard battery reply is accepted");
            Equal(100, reply.Percent, "keyboard battery percentage is parsed");
            Equal((byte)0x11, reply.RawStatusCode, "unverified status code is preserved");
            True(!reply.IsCharging.HasValue, "unverified status does not imply charging");
            True(!reply.ResponseFlag, "response header flag is retained as raw metadata");

            response[1] |= 0x80;
            SetKeyboardChecksum(response);
            True(
                F87ProWirelessCodec.TryParseBatteryReply(response, out reply),
                "reply with the observed header flag remains valid");
            True(reply.ResponseFlag, "header flag is exposed without assigning meaning");

            response[5] = 101;
            SetKeyboardChecksum(response);
            True(
                !F87ProWirelessCodec.TryParseBatteryReply(response, out reply),
                "out-of-range keyboard battery values are rejected");

            response[5] = 50;
            response[6] = 0x12;
            SetKeyboardChecksum(response);
            True(
                F87ProWirelessCodec.TryParseBatteryReply(response, out reply),
                "uninterpreted keyboard status codes do not invalidate the battery reading");
            Equal((byte)0x12, reply.RawStatusCode, "uninterpreted keyboard status is preserved");

            response[6] = 0x10;
            SetKeyboardChecksum(response);
            True(
                F87ProWirelessCodec.TryParseBatteryReply(response, out reply),
                "observed charging reply is accepted");
            True(reply.IsCharging == true, "observed 0x10 status is identified as charging");

            response[6] = 0x10;
            SetKeyboardChecksum(response);
            response[19] ^= 0x01;
            True(
                !F87ProWirelessCodec.TryParseBatteryReply(response, out reply),
                "corrupted keyboard checksum is rejected");
            True(
                !F87ProWirelessCodec.TryParseBatteryReply(new byte[3], out reply),
                "truncated keyboard response is rejected");
        }

        private static void F87SettingsSnapshotRequiresTenConsistentFrames()
        {
            byte[] query = F87ProWirelessCodec.CreateSettingsSnapshotQuery();
            Equal(20, query.Length, "settings snapshot query is twenty bytes");
            Equal((byte)0x01, query[2], "settings snapshot query command field");
            Equal((byte)0x58, query[19], "settings snapshot query checksum");

            List<byte[]> frames = CreateSettingsFrames();
            byte[] snapshot;
            True(
                F87ProWirelessCodec.TryAssembleSettingsSnapshot(frames, out snapshot),
                "ten valid settings frames assemble");
            Equal(150, snapshot.Length, "snapshot contains ten fifteen-byte payloads");
            Equal((byte)0, snapshot[0], "snapshot starts with frame zero payload");
            Equal((byte)149, snapshot[149], "snapshot ends with frame nine payload");

            List<byte[]> withDuplicate = CreateSettingsFrames();
            withDuplicate.Add((byte[])withDuplicate[0].Clone());
            True(
                F87ProWirelessCodec.TryAssembleSettingsSnapshot(withDuplicate, out snapshot),
                "identical duplicate settings frame is ignored");

            List<byte[]> missing = CreateSettingsFrames();
            missing.RemoveAt(4);
            True(
                !F87ProWirelessCodec.TryAssembleSettingsSnapshot(missing, out snapshot),
                "incomplete settings snapshot is rejected");
            True(snapshot == null, "failed assembly returns no partial snapshot");

            List<byte[]> badChecksum = CreateSettingsFrames();
            badChecksum[2][19] ^= 0x01;
            True(
                !F87ProWirelessCodec.TryAssembleSettingsSnapshot(badChecksum, out snapshot),
                "invalid settings frame checksum is rejected");

            List<byte[]> invalidIndex = CreateSettingsFrames();
            invalidIndex[0][3] = 10;
            SetKeyboardChecksum(invalidIndex[0]);
            True(
                !F87ProWirelessCodec.TryAssembleSettingsSnapshot(invalidIndex, out snapshot),
                "out-of-range settings frame index is rejected");

            List<byte[]> conflictingDuplicate = CreateSettingsFrames();
            byte[] conflict = (byte[])conflictingDuplicate[0].Clone();
            conflict[4] ^= 0x01;
            SetKeyboardChecksum(conflict);
            conflictingDuplicate.Add(conflict);
            True(
                !F87ProWirelessCodec.TryAssembleSettingsSnapshot(conflictingDuplicate, out snapshot),
                "conflicting duplicate settings frame is rejected");

            List<byte[]> truncated = CreateSettingsFrames();
            truncated[1] = new byte[4];
            True(
                !F87ProWirelessCodec.TryAssembleSettingsSnapshot(truncated, out snapshot),
                "truncated settings frame is rejected");
        }

        private static void F87WirelessControlCodecBuildsValidatedWrites()
        {
            IList<byte[]> effectFrames = F87ProWirelessControlCodec.CreateEffectWriteFrames(
                CreateSettingsFrames(),
                1,
                3,
                2,
                true);
            Equal(10, effectFrames.Count, "effect update writes ten configuration frames");
            for (int index = 0; index < effectFrames.Count; index++)
            {
                Equal((byte)index, effectFrames[index][3], "configuration frames are sequence ordered");
                Equal((byte)0x04, effectFrames[index][1], "configuration frame uses write command");
                True(IsKeyboardChecksumValid(effectFrames[index]), "configuration frame checksum is recalculated");
            }

            IList<byte[]> paletteFrames = F87ProWirelessControlCodec.CreatePaletteFrames(
                new F87RgbColor(12, 34, 56));
            Equal(37, paletteFrames.Count, "palette update contains all 37 observed frames");
            Equal((byte)0x09, paletteFrames[0][1], "palette frame uses the observed command");
            Equal((byte)0x25, paletteFrames[0][2], "palette frame uses the observed subcommand");
            Equal((byte)12, paletteFrames[1][12], "palette frame carries red channel");
            Equal((byte)34, paletteFrames[1][13], "palette frame carries green channel");
            Equal((byte)56, paletteFrames[1][14], "palette frame carries blue channel");
            Equal((byte)0x5A, paletteFrames[36][7], "palette trailer marker is retained");
            Equal((byte)0xA5, paletteFrames[36][8], "palette trailer marker is retained");

            Dictionary<int, F87RgbColor> keyColors = new Dictionary<int, F87RgbColor>();
            for (int ledIndex = 0;
                ledIndex <= F87ProWirelessControlCodec.MaximumLedIndex;
                ledIndex++)
            {
                keyColors.Add(ledIndex, new F87RgbColor(1, 2, 3));
            }
            keyColors[4] = new F87RgbColor(90, 80, 70);
            IList<byte[]> keyFrames = F87ProWirelessControlCodec.CreatePerKeyFrames(keyColors);
            Equal(28, keyFrames.Count, "per-key RGB update contains 28 observed frames");
            Equal((byte)0x02, keyFrames[0][1], "per-key frame uses the observed command");
            Equal((byte)0x1C, keyFrames[0][2], "per-key frame uses the observed subcommand");
            Equal((byte)90, keyFrames[0][9], "red plane stores the selected key");
            Equal((byte)1, keyFrames[0][10], "red plane preserves the next explicitly supplied LED color");
            Equal((byte)80, keyFrames[9][9], "green plane stores the selected key");
            Equal((byte)70, keyFrames[18][9], "blue plane stores the selected key");
            Equal((byte)0x5A, keyFrames[27][7], "per-key trailer marker is retained");
            Equal((byte)0xA5, keyFrames[27][8], "per-key trailer marker is retained");

            byte[] save = F87ProWirelessControlCodec.CreateSaveFrame();
            Equal((byte)0x0A, save[1], "save frame uses the observed command");
            True(
                F87ProWirelessControlCodec.IsExactEcho(save, (byte[])save.Clone()),
                "exact HID write echoes are recognized");
        }

        private static void F87WirelessControlCodecPreservesConfigurationAndBoundsInputs()
        {
            F87ProWirelessConfiguration baseline;
            True(
                F87ProWirelessControlCodec.TryCreateConfiguration(
                    CreateSettingsFrames(),
                    out baseline),
                "out-of-order settings reports normalize into a configuration");

            IList<byte[]> original = baseline.CopyFrames();
            IList<byte[]> sleepWrites = F87ProWirelessControlCodec.CreateSleepWriteFrames(
                original,
                12);
            for (int frameIndex = 0; frameIndex < original.Count; frameIndex++)
            {
                for (int byteIndex = 2; byteIndex < 19; byteIndex++)
                {
                    if (frameIndex == 1 && byteIndex == 15)
                    {
                        Equal((byte)24, sleepWrites[frameIndex][byteIndex], "sleep timer uses two-minute units");
                    }
                    else
                    {
                        Equal(
                            original[frameIndex][byteIndex],
                            sleepWrites[frameIndex][byteIndex],
                            "sleep update preserves unedited configuration bytes");
                    }
                }
                Equal((byte)0x04, sleepWrites[frameIndex][1], "sleep update writes configuration frames");
                True(
                    IsKeyboardChecksumValid(sleepWrites[frameIndex]),
                    "sleep update recalculates each checksum");
            }
            Equal(
                original[1][15],
                baseline.CopyFrames()[1][15],
                "encoding does not mutate the baseline configuration");

            IList<byte[]> debounceWrites = F87ProWirelessControlCodec.CreateDebounceWriteFrames(
                original,
                5);
            Equal((byte)4, debounceWrites[0][8], "debounce value is encoded in the observed field");
            IList<byte[]> customWrites = F87ProWirelessControlCodec.CreateCustomModeWriteFrames(original);
            Equal((byte)1, customWrites[0][14], "custom lighting mode updates its mode flag");
            Equal((byte)21, customWrites[0][15], "custom lighting mode selects effect 21");

            Throws<ArgumentOutOfRangeException>(
                delegate { F87ProWirelessControlCodec.CreateEffectWriteFrames(original, 6, 1, 1, true); },
                "unsupported lighting effects are rejected");
            Throws<ArgumentOutOfRangeException>(
                delegate { F87ProWirelessControlCodec.CreateEffectWriteFrames(original, 1, 5, 1, true); },
                "brightness above the observed range is rejected");
            Throws<ArgumentOutOfRangeException>(
                delegate { F87ProWirelessControlCodec.CreateSleepWriteFrames(original, 61); },
                "sleep values above the observed range are rejected");
            Throws<ArgumentOutOfRangeException>(
                delegate { F87ProWirelessControlCodec.CreateDebounceWriteFrames(original, 0); },
                "debounce values below the observed range are rejected");
            Throws<ArgumentException>(
                delegate { F87ProWirelessControlCodec.CreatePerKeyFrames(new Dictionary<int, F87RgbColor>()); },
                "empty per-key RGB updates are rejected");

            Dictionary<int, F87RgbColor> incompleteKeyColors =
                new Dictionary<int, F87RgbColor>();
            for (int ledIndex = 0;
                ledIndex < F87ProWirelessControlCodec.MaximumLedIndex;
                ledIndex++)
            {
                incompleteKeyColors.Add(ledIndex, new F87RgbColor(10, 20, 30));
            }
            Throws<ArgumentException>(
                delegate { F87ProWirelessControlCodec.CreatePerKeyFrames(incompleteKeyColors); },
                "incomplete per-key RGB matrices are rejected instead of clearing omitted LEDs");

            Dictionary<int, F87RgbColor> invalidKey = new Dictionary<int, F87RgbColor>();
            invalidKey.Add(126, new F87RgbColor(1, 2, 3));
            Throws<ArgumentOutOfRangeException>(
                delegate { F87ProWirelessControlCodec.CreatePerKeyFrames(invalidKey); },
                "LED indices outside the observed range are rejected");
        }

        private static void F87WirelessControlCodecIgnoresOnlyTheFirmwareTrailerOnRollback()
        {
            List<byte[]> original = CreateSettingsFrames();
            List<byte[]> changedTrailer = CreateSettingsFrames();
            for (int index = 0; index < changedTrailer.Count; index++)
            {
                if (changedTrailer[index][3] == 9)
                {
                    changedTrailer[index][6] ^= 0x01;
                    SetKeyboardChecksum(changedTrailer[index]);
                    break;
                }
            }

            True(
                F87ProWirelessControlCodec.FramesEqual(original, changedTrailer, true),
                "rollback comparison tolerates firmware-managed trailer changes");
            True(
                !F87ProWirelessControlCodec.FramesEqual(original, changedTrailer, false),
                "strict configuration comparison includes the firmware trailer");

            List<byte[]> changedConfiguration = CreateSettingsFrames();
            for (int index = 0; index < changedConfiguration.Count; index++)
            {
                if (changedConfiguration[index][3] == 8)
                {
                    changedConfiguration[index][6] ^= 0x01;
                    SetKeyboardChecksum(changedConfiguration[index]);
                    break;
                }
            }

            True(
                !F87ProWirelessControlCodec.FramesEqual(original, changedConfiguration, true),
                "rollback comparison rejects changes in configuration frames");
        }

        private static void F87WirelessControlServiceRequiresBaselineAndBacksUpBeforeWrites()
        {
            string backupDirectory = CreateTemporaryDirectory();
            try
            {
                HidEndpoint endpoint = CreateF87WirelessEndpoint();
                FakeF87ControlTransport transport = new FakeF87ControlTransport(
                    CreateSettingsFrames(),
                    backupDirectory);
                F87ProWirelessControlService service = new F87ProWirelessControlService(
                    transport,
                    backupDirectory);
                F87ProWirelessConfiguration baseline = service.ReadAsync(
                    endpoint,
                    TimeSpan.FromSeconds(2),
                    CancellationToken.None).GetAwaiter().GetResult();

                F87WirelessApplyResult effectResult = service.ApplyEffectAsync(
                    endpoint,
                    baseline,
                    0,
                    0,
                    0,
                    false,
                    null,
                    TimeSpan.FromSeconds(5),
                    CancellationToken.None).GetAwaiter().GetResult();
                Equal(0, effectResult.Configuration.EffectId, "effect zero is verified without unmapped fields");
                baseline = effectResult.Configuration;

                F87WirelessApplyResult result = service.ApplySleepAsync(
                    endpoint,
                    baseline,
                    10,
                    TimeSpan.FromSeconds(5),
                    CancellationToken.None).GetAwaiter().GetResult();

                Equal(10, result.Configuration.SleepMinutes.Value, "sleep update is confirmed by readback");
                True(File.Exists(result.BackupPath), "settings backup exists before writes");
                True(transport.BackupExistedBeforeFirstWrite, "backup was written before the first device write");
                Equal(20, transport.WriteCount, "all configuration frames were echoed");
                Equal(2, transport.SaveCount, "each configuration transaction is saved after its writes");

                int writesAfterApply = transport.WriteCount;
                Throws<InvalidOperationException>(
                    delegate
                    {
                        service.ApplyDebounceAsync(
                                endpoint,
                                baseline,
                                4,
                                TimeSpan.FromSeconds(2),
                                CancellationToken.None)
                            .GetAwaiter()
                            .GetResult();
                    },
                    "stale baseline is rejected before a second write");
                Equal(writesAfterApply, transport.WriteCount, "stale baseline causes no device writes");

                Throws<ArgumentNullException>(
                    delegate
                    {
                        service.ApplySleepAsync(
                            endpoint,
                            null,
                            10,
                            TimeSpan.FromSeconds(2),
                            CancellationToken.None);
                    },
                    "write operations require a previously read baseline");
            }
            finally
            {
                DeleteTemporaryDirectory(backupDirectory);
            }
        }

        private static void F87WirelessControlServiceRejectsUnrelatedReadbackChanges()
        {
            string backupDirectory = CreateTemporaryDirectory();
            try
            {
                HidEndpoint endpoint = CreateF87WirelessEndpoint();
                FakeF87ControlTransport transport = new FakeF87ControlTransport(
                    CreateSettingsFrames(),
                    backupDirectory);
                F87ProWirelessControlService service = new F87ProWirelessControlService(
                    transport,
                    backupDirectory);
                F87ProWirelessConfiguration baseline = service.ReadAsync(
                    endpoint,
                    TimeSpan.FromSeconds(2),
                    CancellationToken.None).GetAwaiter().GetResult();
                IList<byte[]> original = baseline.CopyFrames();
                transport.CorruptConfigurationFrameBeforeNextSave = 2;

                F87WirelessApplyException failure = null;
                try
                {
                    service.ApplySleepAsync(
                            endpoint,
                            baseline,
                            12,
                            TimeSpan.FromSeconds(5),
                            CancellationToken.None)
                        .GetAwaiter()
                        .GetResult();
                }
                catch (F87WirelessApplyException error)
                {
                    failure = error;
                }

                True(failure != null, "unrelated configuration readback changes fail the transaction");
                True(!failure.RollbackComplete, "external configuration changes stop rollback");
                True(
                    failure.InnerException is InvalidDataException,
                    "unrelated configuration mismatch is surfaced as invalid readback");
                F87ProWirelessConfiguration restored = service.ReadAsync(
                    endpoint,
                    TimeSpan.FromSeconds(2),
                    CancellationToken.None).GetAwaiter().GetResult();
                True(!F87ProWirelessControlCodec.FramesEqual(original, restored.CopyFrames(), false) &&
                    transport.WriteCount == 10 && File.Exists(DeviceWriteRecovery.GetPath(endpoint)),
                    "external changes are preserved with recovery pending");
            }
            finally
            {
                File.Delete(DeviceWriteRecovery.GetPath(CreateF87WirelessEndpoint()));
                DeleteTemporaryDirectory(backupDirectory);
            }
        }

        private static void WirelessRecoverySurvivesRestart()
        {
            string root = CreateTemporaryDirectory();
            HidEndpoint endpoint = CreateF87WirelessEndpoint();
            try
            {
                FakeF87ControlTransport fake = new FakeF87ControlTransport(CreateSettingsFrames(), root);
                TimeSpan timeout = TimeSpan.FromSeconds(6);
                F87ProWirelessControlService service = new F87ProWirelessControlService(fake, root);
                F87ProWirelessConfiguration original = service.ReadAsync(endpoint, timeout, CancellationToken.None)
                    .GetAwaiter().GetResult();
                fake.FailWriteNumberOnce = 3;
                fake.RejectRollback = true;
                try
                {
                    service.ApplyDebounceAsync(endpoint, original, 4, timeout, CancellationToken.None).GetAwaiter().GetResult();
                    True(false, "failed recovery must be reported");
                }
                catch (F87WirelessApplyException error)
                {
                    True(!error.RollbackComplete && File.Exists(DeviceWriteRecovery.GetPath(endpoint)),
                        "wireless journal survives rollback failure");
                }
                fake.RejectRollback = false;
                service = new F87ProWirelessControlService(fake, root);
                int count = fake.WriteCount;
                bool blocked = false;
                try { service.ApplyDebounceAsync(endpoint, original, 4, timeout, CancellationToken.None).GetAwaiter().GetResult(); }
                catch (InvalidOperationException) { blocked = true; }
                True(blocked && count == fake.WriteCount, "wireless transaction is blocked across instances");
                service.RecoverAsync(endpoint, timeout, CancellationToken.None).GetAwaiter().GetResult();
                True(!File.Exists(DeviceWriteRecovery.GetPath(endpoint)), "wireless recovery unblocks only after readback");
                True(F87ProWirelessControlCodec.FramesEqual(original.CopyFrames(),
                    service.ReadAsync(endpoint, timeout, CancellationToken.None).GetAwaiter().GetResult().CopyFrames(),
                    false), "full settings restored");
            }
            finally
            {
                string path = DeviceWriteRecovery.GetPath(endpoint);
                if (File.Exists(path) && File.ReadAllText(path).StartsWith(root, StringComparison.Ordinal))
                    File.Delete(path);
                DeleteTemporaryDirectory(root);
            }
        }

        private static void F87WirelessControlServiceRollsBackReadableSettingsAfterFailure()
        {
            string backupDirectory = CreateTemporaryDirectory();
            try
            {
                HidEndpoint endpoint = CreateF87WirelessEndpoint();
                FakeF87ControlTransport transport = new FakeF87ControlTransport(
                    CreateSettingsFrames(),
                    backupDirectory);
                F87ProWirelessControlService service = new F87ProWirelessControlService(
                    transport,
                    backupDirectory);
                F87ProWirelessConfiguration baseline = service.ReadAsync(
                    endpoint,
                    TimeSpan.FromSeconds(2),
                    CancellationToken.None).GetAwaiter().GetResult();
                IList<byte[]> original = baseline.CopyFrames();
                transport.FailWriteNumberOnce = 3;

                F87WirelessApplyException failure = null;
                try
                {
                    service.ApplyDebounceAsync(
                            endpoint,
                            baseline,
                            4,
                            TimeSpan.FromSeconds(5),
                            CancellationToken.None)
                        .GetAwaiter()
                        .GetResult();
                }
                catch (F87WirelessApplyException error)
                {
                    failure = error;
                }

                True(failure != null, "ambiguous write failure is reported");
                True(failure.RollbackComplete, "readable settings are restored after failure");
                True(!failure.WriteOnlyDataMayHaveChanged, "configuration-only rollback has no write-only warning");
                True(File.Exists(failure.BackupPath), "failed transaction retains its recovery backup");
                Equal(1, transport.SaveCount, "rollback saves the restored configuration");

                F87ProWirelessConfiguration restored = service.ReadAsync(
                    endpoint,
                    TimeSpan.FromSeconds(2),
                    CancellationToken.None).GetAwaiter().GetResult();
                True(
                    F87ProWirelessControlCodec.FramesEqual(
                        original,
                        restored.CopyFrames(),
                        false),
                    "device readback matches the original readable configuration");

                int writes = transport.WriteCount;
                Throws<NotSupportedException>(delegate
                {
                    service.ApplyEffectAsync(
                            endpoint,
                            restored,
                            1,
                            2,
                            2,
                            false,
                            new F87RgbColor(10, 20, 30),
                            TimeSpan.FromSeconds(8),
                            CancellationToken.None)
                        .GetAwaiter()
                        .GetResult();
                }, "unrecoverable color writes are blocked before sending");
                Equal(writes, transport.WriteCount, "blocked colors do not change readable configuration");
            }
            finally
            {
                DeleteTemporaryDirectory(backupDirectory);
            }
        }

        private static void F87BatteryReaderUsesOnlyTheObservedWirelessEndpoint()
        {
            FakeHidTransport transport = new FakeHidTransport();
            transport.Response = new byte[20];
            transport.Response[0] = 0x13;
            transport.Response[1] = 0x4A;
            transport.Response[2] = 0x01;
            transport.Response[5] = 73;
            transport.Response[6] = 0x12;
            SetKeyboardChecksum(transport.Response);

            HidEndpoint candidate = new HidEndpoint(
                @"\\?\hid#candidate",
                0x3554,
                0xFA09,
                0xFF02,
                0x0002,
                20,
                20,
                0);
            F87ProWirelessBatteryReader reader = new F87ProWirelessBatteryReader(transport);
            BatteryObservation observation = reader.ReadAsync(
                candidate,
                TimeSpan.FromSeconds(1),
                CancellationToken.None).GetAwaiter().GetResult();

            Equal(BatteryFreshness.Fresh, observation.Freshness, "valid wireless reply becomes fresh observation");
            Equal(73, observation.Percent.Value, "wireless battery percentage reaches the domain model");
            True(!observation.IsCharging.HasValue, "unverified status is not mapped to charging");
            True(observation.Detail.IndexOf("0x12", StringComparison.Ordinal) >= 0, "raw status is retained for diagnosis");
            Equal(1, transport.ExchangeCount, "candidate endpoint is queried once");
            True(
                transport.LastRequest.Length == 20 &&
                transport.LastRequest[0] == 0x13 &&
                transport.LastRequest[1] == 0x4A,
                "reader sends only the observed battery query");

            transport.Response[6] = 0x10;
            SetKeyboardChecksum(transport.Response);
            BatteryObservation charging = reader.ReadAsync(
                candidate,
                TimeSpan.FromSeconds(1),
                CancellationToken.None).GetAwaiter().GetResult();
            True(charging.IsCharging == true, "observed charging status reaches the domain model");

            HidEndpoint wrongCollection = new HidEndpoint(
                @"\\?\hid#other",
                0x3554,
                0xFA09,
                0xFF04,
                0x0002,
                0,
                0,
                8);
            BatteryObservation rejected = reader.ReadAsync(
                wrongCollection,
                TimeSpan.FromSeconds(1),
                CancellationToken.None).GetAwaiter().GetResult();
            Equal(BatteryFreshness.Unknown, rejected.Freshness, "unverified collection is rejected");
            Equal(2, transport.ExchangeCount, "rejected collection sends no request");

            transport.Exception = new TimeoutException("simulated timeout");
            BatteryObservation timedOut = reader.ReadAsync(
                candidate,
                TimeSpan.FromMilliseconds(1),
                CancellationToken.None).GetAwaiter().GetResult();
            Equal(BatteryFreshness.Unknown, timedOut.Freshness, "timeout remains an unknown reading");

            transport.Exception = new Win32Exception(5, "access denied");
            BatteryObservation denied = reader.ReadAsync(
                candidate,
                TimeSpan.FromMilliseconds(1),
                CancellationToken.None).GetAwaiter().GetResult();
            Equal(BatteryFreshness.Unknown, denied.Freshness, "Windows access errors remain unknown readings");
            True(
                denied.Detail.IndexOf("access denied", StringComparison.OrdinalIgnoreCase) >= 0,
                "Windows access error detail is retained");

            transport.Exception = new OperationCanceledException("simulated cancellation");
            Throws<OperationCanceledException>(
                delegate
                {
                    reader.ReadAsync(
                        candidate,
                        TimeSpan.FromMilliseconds(1),
                        CancellationToken.None).GetAwaiter().GetResult();
                },
                "caller cancellation is not converted into an unknown reading");
            transport.Exception = null;
            CancellationTokenSource canceledSource = new CancellationTokenSource();
            canceledSource.Cancel();
            Throws<OperationCanceledException>(
                delegate
                {
                    reader.ReadAsync(candidate, TimeSpan.FromSeconds(1), canceledSource.Token)
                        .GetAwaiter()
                        .GetResult();
                },
                "pre-canceled requests do not reach the transport");
            canceledSource.Dispose();
            Throws<ArgumentOutOfRangeException>(
                delegate
                {
                    reader.ReadAsync(candidate, TimeSpan.Zero, CancellationToken.None)
                        .GetAwaiter()
                        .GetResult();
                },
                "non-positive query timeouts are rejected");
        }

        private static void F87SettingsReaderUsesValidatedMultiReportExchange()
        {
            FakeHidTransport transport = new FakeHidTransport();
            transport.Responses = CreateSettingsFrames();
            HidEndpoint candidate = new HidEndpoint(
                @"\\?\hid#candidate",
                0x3554,
                0xFA09,
                0xFF02,
                0x0002,
                20,
                20,
                0);

            byte[] snapshot = new F87ProWirelessSettingsReader(transport)
                .ReadAsync(candidate, TimeSpan.FromSeconds(1), CancellationToken.None)
                .GetAwaiter()
                .GetResult();
            Equal(150, snapshot.Length, "settings reader assembles ten validated reports");
            Equal(1, transport.ExchangeCount, "settings reader performs one multi-report exchange");
            True(
                transport.LastRequest[0] == 0x13 &&
                transport.LastRequest[1] == 0x44 &&
                transport.LastRequest[2] == 0x01,
                "settings reader sends only the observed snapshot query");

            HidEndpoint wrongCollection = new HidEndpoint(
                @"\\?\hid#other",
                0x3554,
                0xFA09,
                0xFF04,
                0x0002,
                20,
                20,
                0);
            Throws<ArgumentException>(
                delegate
                {
                    new F87ProWirelessSettingsReader(transport)
                        .ReadAsync(wrongCollection, TimeSpan.FromSeconds(1), CancellationToken.None)
                        .GetAwaiter()
                        .GetResult();
                },
                "settings reader rejects an unverified HID collection");
            Equal(1, transport.ExchangeCount, "unverified settings endpoint sends no request");

            Throws<ArgumentOutOfRangeException>(
                delegate
                {
                    new F87ProWirelessSettingsReader(transport)
                        .ReadAsync(candidate, TimeSpan.Zero, CancellationToken.None)
                        .GetAwaiter()
                        .GetResult();
                },
                "settings reader rejects a non-positive timeout");
            Equal(1, transport.ExchangeCount, "invalid settings timeout sends no request");

            CancellationTokenSource canceled = new CancellationTokenSource();
            canceled.Cancel();
            Throws<OperationCanceledException>(
                delegate
                {
                    new F87ProWirelessSettingsReader(transport)
                        .ReadAsync(candidate, TimeSpan.FromSeconds(1), canceled.Token)
                        .GetAwaiter()
                        .GetResult();
                },
                "settings reader honors cancellation before transport access");
            Equal(1, transport.ExchangeCount, "pre-canceled settings read sends no request");
            canceled.Dispose();

            transport.Responses[4][19] ^= 0x01;
            Throws<InvalidDataException>(
                delegate
                {
                    new F87ProWirelessSettingsReader(transport)
                        .ReadAsync(candidate, TimeSpan.FromSeconds(1), CancellationToken.None)
                        .GetAwaiter()
                        .GetResult();
                },
                "settings reader rejects an invalid snapshot frame");
        }

        private static void AtkMouseSettingsCodecRejectsUnverifiedFrames()
        {
            byte[] read = DragonflyR1SeMouseSettingsCodec.CreateReadRequest(169, 10);
            Equal(17, read.Length, "mouse protocol uses a seventeen-byte HID report");
            Equal((byte)0x08, read[0], "mouse report marker is preserved");
            Equal((byte)0x08, read[1], "mouse read command is encoded");
            Equal((byte)0, read[3], "mouse address high byte is encoded");
            Equal((byte)169, read[4], "mouse address low byte is encoded");
            Equal((byte)10, read[5], "mouse read length is encoded");
            Equal((byte)0x55, SumBytes(read), "mouse request checksum is valid");
            Throws<ArgumentException>(
                delegate { DragonflyR1SeMouseSettingsCodec.CreateReadRequest(1, 6); },
                "unknown mouse EEPROM blocks are not addressable");

            byte[] payload = CreateMousePerformanceBlock();
            byte[] response = CreateMouseResponse(0x08, 169, payload);
            byte[] parsed;
            True(
                DragonflyR1SeMouseSettingsCodec.TryParseReadResponse(
                    response,
                    169,
                    10,
                    out parsed),
                "valid mouse settings response parses");
            True(
                BytesEqual(payload, parsed),
                "mouse settings payload is copied from the response");

            response[16] ^= 0x01;
            True(
                !DragonflyR1SeMouseSettingsCodec.TryParseReadResponse(
                    response,
                    169,
                    10,
                    out parsed),
                "invalid mouse response checksum is rejected");

            response = CreateMouseResponse(0x08, 0, payload);
            True(
                !DragonflyR1SeMouseSettingsCodec.TryParseReadResponse(
                    response,
                    169,
                    10,
                    out parsed),
                "response for another address is rejected");
        }

        private static void AtkMouseBatteryReplyIsValidatedAndReadOnce()
        {
            byte[] query = DragonflyR1SeBatteryCodec.CreateQuery();
            Equal(17, query.Length, "mouse battery query uses a seventeen-byte report");
            Equal((byte)0x08, query[0], "mouse battery query marker");
            Equal((byte)0x04, query[1], "mouse battery query command");
            Equal((byte)0x49, query[16], "mouse battery query checksum");
            Equal((byte)0x55, SumBytes(query), "mouse battery request checksum is valid");

            byte[] response = new byte[17];
            response[0] = 0x08;
            response[1] = 0x04;
            response[6] = 88;
            response[7] = 1;
            SetMouseChecksum(response);
            DragonflyR1SeBatteryReply reply;
            True(
                DragonflyR1SeBatteryCodec.TryParseReply(response, out reply),
                "valid mouse battery reply is accepted");
            Equal(88, reply.Percent, "mouse battery percent is decoded");
            True(reply.IsCharging, "observed charging flag is decoded");

            response[7] = 2;
            SetMouseChecksum(response);
            True(
                !DragonflyR1SeBatteryCodec.TryParseReply(response, out reply),
                "unknown mouse charging flags are rejected");
            response[7] = 0;
            response[6] = 101;
            SetMouseChecksum(response);
            True(
                !DragonflyR1SeBatteryCodec.TryParseReply(response, out reply),
                "out-of-range mouse battery values are rejected");

            FakeHidTransport transport = new FakeHidTransport();
            transport.Response = new byte[17];
            transport.Response[0] = 0x08;
            transport.Response[1] = 0x04;
            transport.Response[6] = 64;
            SetMouseChecksum(transport.Response);
            HidEndpoint candidate = new HidEndpoint(
                @"\\?\hid#atk-battery-candidate",
                0x3554,
                0xF58E,
                0xFF02,
                0x0002,
                17,
                17,
                0);
            BatteryObservation observation = new DragonflyR1SeBatteryReader(transport)
                .ReadAsync(candidate, TimeSpan.FromSeconds(1), CancellationToken.None)
                .GetAwaiter().GetResult();
            Equal(BatteryFreshness.Fresh, observation.Freshness, "valid mouse battery becomes fresh data");
            Equal(64, observation.Percent.Value, "mouse battery reaches the domain model");
            Equal(1, transport.ExchangeCount, "mouse battery reader sends a single query");
            True(
                transport.LastRequest[0] == 0x08 && transport.LastRequest[1] == 0x04,
                "mouse reader sends only the observed battery query");

            HidEndpoint featureOnlyCandidate = new HidEndpoint(
                @"\\?\hid#atk-battery-feature-only",
                0x3554,
                0xF58E,
                0xFF04,
                0x0002,
                0,
                0,
                8);
            BatteryObservation featureOnlyObservation = new DragonflyR1SeBatteryReader(transport)
                .ReadAsync(
                    featureOnlyCandidate,
                    TimeSpan.FromSeconds(1),
                    CancellationToken.None)
                .GetAwaiter().GetResult();
            Equal(
                BatteryFreshness.Unknown,
                featureOnlyObservation.Freshness,
                "feature-only Compx endpoint is not treated as an input/output battery channel");
            Equal(1, transport.ExchangeCount, "feature-only endpoint sends no unsupported HID request");

            HidEndpoint mixedFeatureCandidate = new HidEndpoint(
                @"\\?\hid#atk-battery-mixed-feature",
                0x3554,
                0xF58E,
                0xFF02,
                0x0002,
                17,
                17,
                8);
            BatteryObservation mixedFeatureObservation = new DragonflyR1SeBatteryReader(transport)
                .ReadAsync(
                    mixedFeatureCandidate,
                    TimeSpan.FromSeconds(1),
                    CancellationToken.None)
                .GetAwaiter().GetResult();
            Equal(
                BatteryFreshness.Unknown,
                mixedFeatureObservation.Freshness,
                "mixed FF02 feature endpoint is not treated as an observed battery channel");
            Equal(1, transport.ExchangeCount,
                "mixed FF02 feature endpoint sends no unsupported HID request");

            transport.Response[16] ^= 0x01;
            BatteryObservation invalid = new DragonflyR1SeBatteryReader(transport)
                .ReadAsync(candidate, TimeSpan.FromSeconds(1), CancellationToken.None)
                .GetAwaiter().GetResult();
            Equal(BatteryFreshness.Unknown, invalid.Freshness, "invalid mouse response stays unknown");
        }

        private static void AtkMouseSettingsApplyPreservesUneditedBytesAndBacksUpFirst()
        {
            string backupDirectory = CreateTemporaryDirectory();
            try
            {
                FakeAtkHidTransport transport = new FakeAtkHidTransport(
                    CreateMouseMainBlock(),
                    CreateMousePerformanceBlock(),
                    backupDirectory);
                DragonflyR1SeMouseSettingsService service =
                    new DragonflyR1SeMouseSettingsService(transport, backupDirectory);
                HidEndpoint endpoint = CreateMouseEndpoint();
                DragonflyR1SeMouseSettings baseline = service.ReadAsync(
                    endpoint,
                    TimeSpan.FromSeconds(2),
                    CancellationToken.None).GetAwaiter().GetResult();

                Equal(1000, baseline.ReportRateHertz, "mouse current report rate is decoded");
                Equal(3, baseline.DpiStageCount, "mouse DPI stage count is decoded");
                Equal(1, baseline.CurrentDpiStage, "mouse current DPI stage is one-based");
                Equal(5, baseline.DebounceMilliseconds, "mouse debounce is decoded");

                HidEndpoint wrongCollection = new HidEndpoint(
                    @"\\?\hid#atk-mouse-other-collection",
                    0x3554,
                    0xF58E,
                    0xFF04,
                    0x0002,
                    17,
                    17,
                    0);
                Throws<ArgumentException>(
                    delegate
                    {
                        service.ReadAsync(
                            wrongCollection,
                            TimeSpan.FromSeconds(2),
                            CancellationToken.None).GetAwaiter().GetResult();
                    },
                    "mouse settings reject an unverified HID collection");
                Equal(2, transport.ExchangeCount, "rejected mouse collection sends no command");

                HidEndpoint mixedFeature = new HidEndpoint(
                    @"\\?\hid#atk-mouse-mixed-feature",
                    0x3554,
                    0xF58E,
                    0xFF02,
                    0x0002,
                    17,
                    17,
                    8);
                Throws<ArgumentException>(
                    delegate
                    {
                        service.ReadAsync(
                            mixedFeature,
                            TimeSpan.FromSeconds(2),
                            CancellationToken.None).GetAwaiter().GetResult();
                    },
                    "mouse settings reject an FF02 endpoint with an unobserved feature report");
                Equal(2, transport.ExchangeCount,
                    "rejected mixed-feature endpoint sends no command");

                MouseSettingsApplyResult unchanged = service.ApplyCandidateAsync(
                    endpoint,
                    baseline,
                    baseline.ReportRateHertz,
                    baseline.CurrentDpiStage,
                    baseline.DebounceMilliseconds,
                    TimeSpan.FromSeconds(5),
                    CancellationToken.None).GetAwaiter().GetResult();
                True(!unchanged.Changed, "unchanged mouse settings are reported as a no-op");
                True(unchanged.BackupPath == null, "no-op mouse settings do not claim a backup");
                Equal(0, transport.WriteCount, "no-op mouse settings send no writes");
                Equal(2, transport.ExchangeCount, "no-op mouse settings do not issue extra reads");

                MouseSettingsApplyResult result = service.ApplyCandidateAsync(
                    endpoint,
                    baseline,
                    500,
                    3,
                    8,
                    TimeSpan.FromSeconds(5),
                    CancellationToken.None).GetAwaiter().GetResult();

                True(result.Changed, "mouse settings apply reports a change");
                Equal(500, result.Settings.ReportRateHertz, "new mouse report rate is returned");
                Equal(3, result.Settings.CurrentDpiStage, "new mouse DPI stage is returned");
                Equal(8, result.Settings.DebounceMilliseconds, "new mouse debounce is returned");
                Equal((byte)2, transport.MainBlock[0], "requested report rate code is written");
                Equal((byte)2, transport.MainBlock[4], "DPI stage uses the device's zero-based wire value");
                Equal((byte)8, transport.PerformanceBlock[0], "requested debounce is written");
                Equal((byte)3, transport.MainBlock[2], "unmodified DPI stage count is preserved");
                Equal((byte)82, transport.MainBlock[3], "unmodified main-block data is preserved");
                Equal((byte)10, transport.PerformanceBlock[2], "unmodified performance data is preserved");
                True(transport.BackupExistedBeforeFirstWrite, "local backup exists before the first device write");
                True(File.Exists(result.BackupPath), "local backup remains available after success");
                Equal(2, transport.WriteCount, "only the two changed blocks are written");
            }
            finally
            {
                DeleteTemporaryDirectory(backupDirectory);
            }
        }

        private static void AtkMouseIdentityRequestAndReplyAreValidated()
        {
            byte[] request = DragonflyR1SeIdentityCodec.CreateReadRequest();
            Equal(17, request.Length, "mouse identity request includes report ID and sixteen-byte payload");
            Equal((byte)0x08, request[0], "mouse identity request uses report ID 0x08");
            Equal((byte)0x10, request[1], "mouse identity request uses read-only command 0x10");
            Equal(0x55, SumBytes(request), "mouse identity request checksum includes the report ID");

            byte[] response = CreateMouseIdentityResponse(0x02, 0x1D);
            response[2] = 0x7F;
            SetMouseChecksum(response);

            DragonflyR1SeDeviceIdentity identity;
            True(
                DragonflyR1SeIdentityCodec.TryParseReadResponse(response, out identity),
                "identity response accepts the protocol's uninterpreted status byte");
            Equal((byte)0x02, identity.Cid, "mouse identity CID is parsed");
            Equal((byte)0x1D, identity.Mid, "mouse identity MID is parsed");
            Equal((byte)0x7F, identity.RawStatusCode, "mouse identity status byte is preserved");
            Equal(DragonflyR1SeModel.R1Se, identity.Model, "R1 SE candidate identity is mapped");

            response[1] = 0x11;
            SetMouseChecksum(response);
            True(
                !DragonflyR1SeIdentityCodec.TryParseReadResponse(response, out identity),
                "identity response rejects a mismatched command echo");

            response = CreateMouseIdentityResponse(0x02, 0x1F);
            True(
                DragonflyR1SeIdentityCodec.TryParseReadResponse(response, out identity),
                "known R1 SE+ identity remains parseable");
            Equal(DragonflyR1SeModel.R1SePlus, identity.Model, "R1 SE+ identity is not misclassified as R1 SE");

            response = CreateMouseIdentityResponse(0x02, 0x1D);
            response[0] = 0x09;
            SetMouseChecksum(response);
            True(
                !DragonflyR1SeIdentityCodec.TryParseReadResponse(response, out identity),
                "identity response rejects a mismatched report ID");

            response = CreateMouseIdentityResponse(0x7F, 0x7F);
            True(
                DragonflyR1SeIdentityCodec.TryParseReadResponse(response, out identity),
                "unknown model identity is preserved for diagnostics");
            Equal(DragonflyR1SeModel.Unknown, identity.Model, "unknown IDs are not assigned a model");

            response[16] ^= 0x01;
            True(
                !DragonflyR1SeIdentityCodec.TryParseReadResponse(response, out identity),
                "identity response rejects a bad checksum");
            True(
                !DragonflyR1SeIdentityCodec.TryParseReadResponse(new byte[16], out identity),
                "identity response rejects a truncated report");
        }

        private static void AtkMouseSettingsRejectsUnknownAndAcceptsPlusIdentities()
        {
            AtkMouseSettingsAcceptsPlusIdentity();
            AssertMouseSettingsWriteRejectedForIdentity(
                0x7F,
                0x7F,
                false,
                null,
                "unknown identity is rejected before a mouse settings write");
            AssertMouseSettingsWriteRejectedForIdentity(
                0x02,
                0x1D,
                true,
                null,
                "invalid identity response is rejected before a mouse settings write");
            AssertMouseSettingsWriteRejectedForIdentity(
                0x02,
                0x1D,
                false,
                new TimeoutException("identity query timed out"),
                "identity timeout is rejected before a mouse settings write");
            AssertMouseSettingsWriteRejectedForIdentity(
                0x02,
                0x74,
                false,
                null,
                "community-only MID 74 is rejected before a mouse settings write");
        }

        private static void AtkMouseSettingsAcceptsPlusIdentity()
        {
            string backupDirectory = CreateTemporaryDirectory();
            try
            {
                FakeAtkHidTransport transport = new FakeAtkHidTransport(
                    CreateMouseMainBlock(),
                    CreateMousePerformanceBlock(),
                    backupDirectory);
                DragonflyR1SeMouseSettingsService service =
                    new DragonflyR1SeMouseSettingsService(transport, backupDirectory);
                HidEndpoint endpoint = CreateMouseEndpoint();
                DragonflyR1SeMouseSettings baseline = service.ReadAsync(
                    endpoint,
                    TimeSpan.FromSeconds(2),
                    CancellationToken.None).GetAwaiter().GetResult();
                transport.IdentityMid = 0x1F;

                MouseSettingsApplyResult result = service.ApplyCandidateAsync(
                    endpoint,
                    baseline,
                    500,
                    baseline.CurrentDpiStage,
                    baseline.DebounceMilliseconds,
                    TimeSpan.FromSeconds(5),
                    CancellationToken.None).GetAwaiter().GetResult();

                True(result.Changed, "R1 SE+ identity permits the shared settings write path");
                Equal(500, result.Settings.ReportRateHertz,
                    "R1 SE+ settings write returns the verified new report rate");
                Equal(1, transport.WriteCount,
                    "R1 SE+ settings write updates only the changed main block");
                True(transport.BackupExistedBeforeFirstWrite,
                    "R1 SE+ settings write has a backup before its first write");
            }
            finally
            {
                DeleteTemporaryDirectory(backupDirectory);
            }
        }

        private static void AssertMouseSettingsWriteRejectedForIdentity(
            byte cid,
            byte mid,
            bool corruptIdentityResponse,
            Exception identityError,
            string message)
        {
            string backupDirectory = CreateTemporaryDirectory();
            try
            {
                FakeAtkHidTransport transport = new FakeAtkHidTransport(
                    CreateMouseMainBlock(),
                    CreateMousePerformanceBlock(),
                    backupDirectory);
                DragonflyR1SeMouseSettingsService service =
                    new DragonflyR1SeMouseSettingsService(transport, backupDirectory);
                HidEndpoint endpoint = CreateMouseEndpoint();
                DragonflyR1SeMouseSettings baseline = service.ReadAsync(
                    endpoint,
                    TimeSpan.FromSeconds(2),
                    CancellationToken.None).GetAwaiter().GetResult();
                transport.IdentityCid = cid;
                transport.IdentityMid = mid;
                transport.CorruptIdentityResponse = corruptIdentityResponse;
                transport.IdentityError = identityError;

                if (identityError != null)
                {
                    Throws<TimeoutException>(
                        delegate
                        {
                            service.ApplyCandidateAsync(
                                endpoint,
                                baseline,
                                500,
                                3,
                                8,
                                TimeSpan.FromSeconds(5),
                                CancellationToken.None).GetAwaiter().GetResult();
                        },
                        message);
                }
                else if (corruptIdentityResponse)
                {
                    Throws<InvalidDataException>(
                        delegate
                        {
                            service.ApplyCandidateAsync(
                                endpoint,
                                baseline,
                                500,
                                3,
                                8,
                                TimeSpan.FromSeconds(5),
                                CancellationToken.None).GetAwaiter().GetResult();
                        },
                        message);
                }
                else
                {
                    Throws<InvalidOperationException>(
                        delegate
                        {
                            service.ApplyCandidateAsync(
                                endpoint,
                                baseline,
                                500,
                                3,
                                8,
                                TimeSpan.FromSeconds(5),
                                CancellationToken.None).GetAwaiter().GetResult();
                        },
                        message);
                }

                Equal(0, transport.WriteCount, message + " (zero writes)");
                Equal(0, Directory.GetFiles(backupDirectory, "*.pdbak").Length,
                    message + " (no backup before authorization)");
            }
            finally
            {
                DeleteTemporaryDirectory(backupDirectory);
            }
        }

        private static void AtkMouseIdentityReaderUsesObservedEndpoint()
        {
            string backupDirectory = CreateTemporaryDirectory();
            try
            {
                FakeAtkHidTransport transport = new FakeAtkHidTransport(
                    CreateMouseMainBlock(),
                    CreateMousePerformanceBlock(),
                    backupDirectory);
                DragonflyR1SeMouseSettingsService service =
                    new DragonflyR1SeMouseSettingsService(transport, backupDirectory);
                HidEndpoint endpoint = CreateMouseEndpoint();
                DragonflyR1SeDeviceIdentity identity = service.ReadIdentityAsync(
                    endpoint,
                    TimeSpan.FromSeconds(1),
                    CancellationToken.None).GetAwaiter().GetResult();

                Equal(DragonflyR1SeModel.R1Se, identity.Model, "identity service returns the candidate model");
                Equal((byte)0x1D, identity.Mid, "identity service retains the raw MID");
                Equal((byte)0x00, identity.RawStatusCode, "identity service retains the raw status byte");
                Equal((byte)0x10, transport.LastRequest[1], "identity service sends only the read-only identity command");
                Equal(0, transport.WriteCount, "identity service does not write device configuration");

                HidEndpoint wrongCollection = new HidEndpoint(
                    @"\\?\hid#atk-mouse-identity-other-collection",
                    0x3554,
                    0xF58E,
                    0xFF04,
                    0x0002,
                    17,
                    17,
                    0);
                Throws<ArgumentException>(
                    delegate
                    {
                        service.ReadIdentityAsync(
                            wrongCollection,
                            TimeSpan.FromSeconds(1),
                            CancellationToken.None).GetAwaiter().GetResult();
                    },
                    "mouse identity query rejects an unverified HID collection");
                Equal(1, transport.ExchangeCount, "rejected identity endpoint sends no extra command");
            }
            finally
            {
                DeleteTemporaryDirectory(backupDirectory);
            }
        }

        private static void AtkMouseSettingsRejectsStaleBaseline()
        {
            string backupDirectory = CreateTemporaryDirectory();
            try
            {
                FakeAtkHidTransport transport = new FakeAtkHidTransport(
                    CreateMouseMainBlock(),
                    CreateMousePerformanceBlock(),
                    backupDirectory);
                DragonflyR1SeMouseSettingsService service =
                    new DragonflyR1SeMouseSettingsService(transport, backupDirectory);
                HidEndpoint endpoint = CreateMouseEndpoint();
                DragonflyR1SeMouseSettings baseline = service.ReadAsync(
                    endpoint,
                    TimeSpan.FromSeconds(2),
                    CancellationToken.None).GetAwaiter().GetResult();
                transport.MainBlock[0] = 4;
                transport.MainBlock[1] = 81;

                Throws<InvalidOperationException>(
                    delegate
                    {
                        service.ApplyCandidateAsync(
                            endpoint,
                            baseline,
                            500,
                            2,
                            8,
                            TimeSpan.FromSeconds(5),
                            CancellationToken.None).GetAwaiter().GetResult();
                    },
                    "stale settings baseline is rejected");
                Equal(0, transport.WriteCount, "stale baseline sends no writes");
                Equal(0, Directory.GetFiles(backupDirectory, "*.pdbak").Length,
                    "stale baseline does not create a misleading write backup");
            }
            finally
            {
                DeleteTemporaryDirectory(backupDirectory);
            }
        }

        private static void AtkMouseSettingsRollsBackAmbiguousWrites()
        {
            string backupDirectory = CreateTemporaryDirectory();
            try
            {
                byte[] originalMain = CreateMouseMainBlock();
                byte[] originalPerformance = CreateMousePerformanceBlock();
                FakeAtkHidTransport transport = new FakeAtkHidTransport(
                    originalMain,
                    originalPerformance,
                    backupDirectory);
                transport.FailWriteAddressOnce = DragonflyR1SeMouseSettingsCodec.PerformanceAddress;
                DragonflyR1SeMouseSettingsService service =
                    new DragonflyR1SeMouseSettingsService(transport, backupDirectory);
                HidEndpoint endpoint = CreateMouseEndpoint();
                DragonflyR1SeMouseSettings baseline = service.ReadAsync(
                    endpoint,
                    TimeSpan.FromSeconds(2),
                    CancellationToken.None).GetAwaiter().GetResult();

                MouseSettingsApplyException failure = null;
                try
                {
                    service.ApplyCandidateAsync(
                        endpoint,
                        baseline,
                        500,
                        3,
                        8,
                        TimeSpan.FromSeconds(5),
                        CancellationToken.None).GetAwaiter().GetResult();
                }
                catch (MouseSettingsApplyException error)
                {
                    failure = error;
                }

                True(failure != null, "ambiguous write response becomes an apply failure");
                True(failure.RollbackComplete, "all attempted mouse blocks roll back successfully");
                True(File.Exists(failure.BackupPath), "failed apply retains the recovery backup");
                True(BytesEqual(originalMain, transport.MainBlock), "main block is restored after later failure");
                True(
                    BytesEqual(originalPerformance, transport.PerformanceBlock),
                    "ambiguous performance write is restored");
                Equal(4, transport.WriteCount, "both attempted writes and both restores are observed");
            }
            finally
            {
                DeleteTemporaryDirectory(backupDirectory);
            }
        }

        private static void AtkMouseSettingsReportsIncompleteRollback()
        {
            string backupDirectory = CreateTemporaryDirectory();
            try
            {
                FakeAtkHidTransport transport = new FakeAtkHidTransport(
                    CreateMouseMainBlock(),
                    CreateMousePerformanceBlock(),
                    backupDirectory);
                transport.FailWriteAddressAlways = DragonflyR1SeMouseSettingsCodec.PerformanceAddress;
                DragonflyR1SeMouseSettingsService service =
                    new DragonflyR1SeMouseSettingsService(transport, backupDirectory);
                HidEndpoint endpoint = CreateMouseEndpoint();
                DragonflyR1SeMouseSettings baseline = service.ReadAsync(
                    endpoint,
                    TimeSpan.FromSeconds(2),
                    CancellationToken.None).GetAwaiter().GetResult();

                MouseSettingsApplyException failure = null;
                try
                {
                    service.ApplyCandidateAsync(
                        endpoint,
                        baseline,
                        500,
                        3,
                        8,
                        TimeSpan.FromSeconds(5),
                        CancellationToken.None).GetAwaiter().GetResult();
                }
                catch (MouseSettingsApplyException error)
                {
                    failure = error;
                }

                True(failure != null, "write and rollback failures are surfaced");
                True(!failure.RollbackComplete, "incomplete rollback is explicitly reported");
                True(File.Exists(failure.BackupPath), "backup is retained for manual recovery");
                True(transport.WriteCount >= 3, "rollback was attempted after a write failure");
            }
            finally
            {
                DeleteTemporaryDirectory(backupDirectory);
            }
        }

        private static void AtkMouseSettingsUsesOneTransactionDeadline()
        {
            string backupDirectory = CreateTemporaryDirectory();
            try
            {
                FakeAtkHidTransport transport = new FakeAtkHidTransport(
                    CreateMouseMainBlock(),
                    CreateMousePerformanceBlock(),
                    backupDirectory);
                DragonflyR1SeMouseSettingsService service =
                    new DragonflyR1SeMouseSettingsService(transport, backupDirectory);
                HidEndpoint endpoint = CreateMouseEndpoint();
                DragonflyR1SeMouseSettings baseline = service.ReadAsync(
                    endpoint,
                    TimeSpan.FromSeconds(2),
                    CancellationToken.None).GetAwaiter().GetResult();

                transport.DelayNextWriteResponse = TimeSpan.FromMilliseconds(250);
                transport.DelayNextReadbackResponse = TimeSpan.FromMilliseconds(400);
                transport.EnforceTimeout = true;
                DateTime started = DateTime.UtcNow;
                MouseSettingsApplyException failure = null;
                try
                {
                    service.ApplyCandidateAsync(
                        endpoint,
                        baseline,
                        500,
                        3,
                        baseline.DebounceMilliseconds,
                        TimeSpan.FromMilliseconds(600),
                        CancellationToken.None).GetAwaiter().GetResult();
                }
                catch (MouseSettingsApplyException error)
                {
                    failure = error;
                }

                True(failure != null, "an apply operation cannot reuse the full timeout for write and readback");
                True(failure.RollbackComplete, "deadline failure attempts and confirms a bounded rollback");
                True(
                    (DateTime.UtcNow - started) < TimeSpan.FromMilliseconds(1200),
                    "deadline-bounded operation returns without stacking full timeouts");
                True(
                    transport.WriteTimeout.HasValue &&
                    transport.ReadbackTimeout.HasValue &&
                    transport.ReadbackTimeout.Value < transport.WriteTimeout.Value,
                    String.Format(
                        "readback receives only the remaining transaction time (write={0}, readback={1})",
                        transport.WriteTimeout,
                        transport.ReadbackTimeout));
                True(transport.MainBlock[0] == CreateMouseMainBlock()[0],
                    "timed-out apply restores the original main block");
            }
            finally
            {
                DeleteTemporaryDirectory(backupDirectory);
            }
        }

        private static void AtkMouseSettingsDoesNotRollbackAnUnsentWrite()
        {
            string backupDirectory = CreateTemporaryDirectory();
            try
            {
                FakeAtkHidTransport transport = new FakeAtkHidTransport(
                    CreateMouseMainBlock(),
                    CreateMousePerformanceBlock(),
                    backupDirectory);
                DragonflyR1SeMouseSettingsService service =
                    new DragonflyR1SeMouseSettingsService(transport, backupDirectory);
                HidEndpoint endpoint = CreateMouseEndpoint();
                DragonflyR1SeMouseSettings baseline = service.ReadAsync(
                    endpoint,
                    TimeSpan.FromSeconds(2),
                    CancellationToken.None).GetAwaiter().GetResult();

                transport.DelayNextMainBaselineResponse = TimeSpan.FromMilliseconds(80);
                transport.EnforceTimeout = true;
                MouseSettingsApplyException failure = null;
                TimeoutException timeout = null;
                try
                {
                    service.ApplyCandidateAsync(
                        endpoint,
                        baseline,
                        500,
                        3,
                        baseline.DebounceMilliseconds,
                        TimeSpan.FromMilliseconds(35),
                        CancellationToken.None).GetAwaiter().GetResult();
                }
                catch (MouseSettingsApplyException error)
                {
                    failure = error;
                }
                catch (TimeoutException error)
                {
                    timeout = error;
                }

                True(failure != null || timeout != null,
                    "the transaction deadline can expire before a device write starts");
                Equal(0, transport.WriteCount, "no write starts after the transaction deadline");
                Equal(0, Directory.GetFiles(backupDirectory, "*.pdbak").Length,
                    "no backup is created when no write can begin");
            }
            finally
            {
                DeleteTemporaryDirectory(backupDirectory);
            }
        }

        private static HidEndpoint CreateMouseEndpoint()
        {
            return new HidEndpoint(
                @"\\?\hid#atk-mouse-test",
                0x3554,
                0xF58E,
                0xFF02,
                0x0002,
                17,
                17,
                0);
        }

        private static byte[] CreateMouseMainBlock()
        {
            return new byte[] { 1, 84, 3, 82, 0, 85 };
        }

        private static byte[] CreateMousePerformanceBlock()
        {
            return new byte[] { 5, 80, 10, 75, 11, 74, 12, 73, 13, 72 };
        }

        private static byte[] CreateMouseResponse(byte command, int address, byte[] payload)
        {
            byte[] response = new byte[17];
            response[0] = 0x08;
            response[1] = command;
            response[3] = (byte)(address >> 8);
            response[4] = (byte)address;
            response[5] = (byte)payload.Length;
            if (command == 0x08)
            {
                Buffer.BlockCopy(payload, 0, response, 6, payload.Length);
            }
            SetMouseChecksum(response);
            return response;
        }

        private static void SetMouseChecksum(byte[] report)
        {
            int sum = 0;
            for (int index = 0; index < report.Length - 1; index++)
            {
                sum += report[index];
            }
            report[report.Length - 1] = unchecked((byte)(0x55 - sum));
        }

        private static byte[] CreateMouseIdentityResponse(byte cid, byte mid)
        {
            byte[] response = new byte[17];
            response[0] = 0x08;
            response[1] = 0x10;
            response[6] = cid;
            response[7] = mid;
            SetMouseChecksum(response);
            return response;
        }

        private static int SumBytes(byte[] bytes)
        {
            int sum = 0;
            foreach (byte value in bytes)
            {
                sum += value;
            }
            return sum & 0xFF;
        }

        private static bool BytesEqual(byte[] left, byte[] right)
        {
            if (left == null || right == null || left.Length != right.Length)
            {
                return false;
            }
            for (int index = 0; index < left.Length; index++)
            {
                if (left[index] != right[index])
                {
                    return false;
                }
            }
            return true;
        }

        private static string CreateTemporaryDirectory()
        {
            string path = Path.Combine(Path.GetTempPath(), "PulseDrive-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(path);
            return path;
        }

        private static void DeleteTemporaryDirectory(string path)
        {
            if (Directory.Exists(path))
            {
                Directory.Delete(path, true);
            }
        }

        private static HidEndpoint CreateF87WirelessEndpoint()
        {
            return new HidEndpoint(
                @"\\?\hid#f87-control-test-" + Guid.NewGuid().ToString("N"),
                0x3554,
                0xFA09,
                0xFF02,
                0x0002,
                20,
                20,
                0, new byte[] { 0x13 }, new byte[] { 0x13 }, new byte[0]);
        }

        private static bool IsKeyboardChecksumValid(byte[] report)
        {
            if (report == null || report.Length != 20)
            {
                return false;
            }

            int sum = 0;
            for (int index = 0; index < 19; index++)
            {
                sum += report[index];
            }
            return report[19] == (byte)sum;
        }

        private sealed class FakeHidTransport : IHidTransport
        {
            public byte[] Response;
            public IList<byte[]> Responses;
            public Exception Exception;
            public byte[] LastRequest;
            public int ExchangeCount;

            public Task<IList<HidEndpoint>> EnumerateAsync(CancellationToken cancellationToken)
            {
                throw new NotSupportedException();
            }

            public Task<byte[]> ExchangeAsync(
                HidEndpoint endpoint,
                byte[] request,
                TimeSpan timeout,
                CancellationToken cancellationToken)
            {
                ExchangeCount++;
                LastRequest = (byte[])request.Clone();
                if (Exception != null)
                {
                    return Task.FromException<byte[]>(Exception);
                }

                return Task.FromResult((byte[])Response.Clone());
            }

            public Task SendAsync(
                HidEndpoint endpoint,
                byte[] request,
                TimeSpan timeout,
                CancellationToken cancellationToken)
            {
                ExchangeCount++;
                LastRequest = (byte[])request.Clone();
                if (cancellationToken.IsCancellationRequested)
                {
                    return Task.FromCanceled(cancellationToken);
                }
                return Exception == null
                    ? Task.FromResult(0)
                    : Task.FromException(Exception);
            }

            public Task<IList<byte[]>> ExchangeManyAsync(
                HidEndpoint endpoint,
                byte[] request,
                int responseCount,
                TimeSpan timeout,
                CancellationToken cancellationToken)
            {
                ExchangeCount++;
                LastRequest = (byte[])request.Clone();
                if (Exception != null)
                {
                    return Task.FromException<IList<byte[]>>(Exception);
                }

                if (Responses == null || Responses.Count != responseCount)
                {
                    return Task.FromException<IList<byte[]>>(
                        new InvalidDataException("Unexpected response count."));
                }

                List<byte[]> clone = new List<byte[]>(Responses.Count);
                foreach (byte[] response in Responses)
                {
                    clone.Add((byte[])response.Clone());
                }

                return Task.FromResult<IList<byte[]>>(clone);
            }
        }

        private sealed class FakeStartupCommandStore : IStartupCommandStore
        {
            public readonly Dictionary<string, string> Values =
                new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            public string Read(string valueName)
            {
                string value;
                return Values.TryGetValue(valueName, out value) ? value : null;
            }

            public void Write(string valueName, string command)
            {
                Values[valueName] = command;
            }

            public void Delete(string valueName)
            {
                Values.Remove(valueName);
            }
        }

        private sealed class FakeF87ControlTransport : IHidTransport
        {
            private readonly string _backupDirectory;
            private readonly byte[][] _configuration = new byte[10][];
            private bool _failureUsed;

            public FakeF87ControlTransport(IList<byte[]> configuration, string backupDirectory)
            {
                _backupDirectory = backupDirectory;
                for (int index = 0; index < configuration.Count; index++)
                {
                    _configuration[configuration[index][3]] = (byte[])configuration[index].Clone();
                }
            }

            public int WriteCount;
            public int SaveCount;
            public int? FailWriteNumberOnce;
            public bool RejectRollback;
            public int? FailPaletteSequenceOnce;
            public int? CorruptConfigurationFrameBeforeNextSave;
            public bool BackupExistedBeforeFirstWrite;

            public Task<IList<HidEndpoint>> EnumerateAsync(CancellationToken cancellationToken)
            {
                throw new NotSupportedException();
            }

            public Task<byte[]> ExchangeAsync(
                HidEndpoint endpoint,
                byte[] request,
                TimeSpan timeout,
                CancellationToken cancellationToken)
            {
                if (cancellationToken.IsCancellationRequested)
                {
                    return Task.FromCanceled<byte[]>(cancellationToken);
                }

                if (request == null || request.Length != 20 || !IsKeyboardChecksumValid(request))
                {
                    return Task.FromException<byte[]>(new InvalidDataException("Invalid F87 control frame."));
                }

                if (request[1] == 0x07)
                    return Task.FromResult(new byte[] {
                        0x13, 7, 1, 0, 1, 1, 0, 0, 0, 0,
                        0, 0, 0, 0, 0, 0, 0, 0, 0, 0x1D });
                if (request[1] == 0x05)
                    return Task.FromResult(new byte[] {
                        0x13, 5, 1, 0, 6, 3, 0, 0, 0, 1, 0x0B,
                        0, 0, 0, 0, 0, 0, 0, 0, 0x2E });
                if (request[1] == 0x04 && request[2] == 0x0A)
                {
                    if (_failureUsed && RejectRollback) throw new IOException("Disconnected during recovery");
                    if (WriteCount == 0)
                    {
                        BackupExistedBeforeFirstWrite =
                            Directory.Exists(_backupDirectory) &&
                            Directory.GetFiles(_backupDirectory, "*.pdbak").Length > 0;
                    }

                    WriteCount++;
                    byte[] stored = (byte[])request.Clone();
                    stored[1] = 0x44;
                    SetKeyboardChecksum(stored);
                    _configuration[stored[3]] = stored;

                    if (FailWriteNumberOnce == WriteCount && !_failureUsed)
                    {
                        _failureUsed = true;
                        return Task.FromException<byte[]>(
                            new IOException("Simulated ambiguous F87 write failure."));
                    }
                }
                else if (request[1] == 0x09 &&
                    FailPaletteSequenceOnce == request[3])
                {
                    FailPaletteSequenceOnce = null;
                    return Task.FromException<byte[]>(
                        new IOException("Simulated partial write-only palette failure."));
                }

                return Task.FromResult((byte[])request.Clone());
            }

            public Task SendAsync(
                HidEndpoint endpoint,
                byte[] request,
                TimeSpan timeout,
                CancellationToken cancellationToken)
            {
                if (cancellationToken.IsCancellationRequested)
                {
                    return Task.FromCanceled(cancellationToken);
                }
                if (request == null || request.Length != 20 || request[1] != 0x0A ||
                    !IsKeyboardChecksumValid(request))
                {
                    return Task.FromException(new InvalidDataException("Invalid F87 save frame."));
                }

                SaveCount++;
                if (CorruptConfigurationFrameBeforeNextSave.HasValue)
                {
                    byte[] frame = _configuration[CorruptConfigurationFrameBeforeNextSave.Value];
                    frame[6] ^= 0x01;
                    SetKeyboardChecksum(frame);
                    CorruptConfigurationFrameBeforeNextSave = null;
                }
                return Task.FromResult(0);
            }

            public Task<IList<byte[]>> ExchangeManyAsync(
                HidEndpoint endpoint,
                byte[] request,
                int responseCount,
                TimeSpan timeout,
                CancellationToken cancellationToken)
            {
                if (cancellationToken.IsCancellationRequested)
                {
                    return Task.FromCanceled<IList<byte[]>>(cancellationToken);
                }
                if (responseCount != _configuration.Length)
                {
                    return Task.FromException<IList<byte[]>>(
                        new InvalidDataException("Unexpected F87 settings response count."));
                }

                List<byte[]> frames = new List<byte[]>(_configuration.Length);
                for (int index = 0; index < _configuration.Length; index++)
                {
                    frames.Add((byte[])_configuration[index].Clone());
                }
                return Task.FromResult<IList<byte[]>>(frames);
            }
        }

        private sealed class FakeAtkHidTransport : IHidTransport
        {
            private readonly string _backupDirectory;
            private bool _failedOnce;
            private bool _writeStarted;

            public FakeAtkHidTransport(
                byte[] mainBlock,
                byte[] performanceBlock,
                string backupDirectory)
            {
                MainBlock = (byte[])mainBlock.Clone();
                PerformanceBlock = (byte[])performanceBlock.Clone();
                _backupDirectory = backupDirectory;
            }

            public byte[] MainBlock;
            public byte[] PerformanceBlock;
            public int? FailWriteAddressOnce;
            public int? FailWriteAddressAlways;
            public int WriteCount;
            public int ExchangeCount;
            public bool BackupExistedBeforeFirstWrite;
            public byte[] LastRequest;
            public TimeSpan? DelayNextIdentityResponse;
            public TimeSpan? DelayNextWriteResponse;
            public TimeSpan? DelayNextReadbackResponse;
            public TimeSpan? DelayNextMainBaselineResponse;
            public TimeSpan? WriteTimeout;
            public TimeSpan? ReadbackTimeout;
            public TimeSpan? IdentityTimeout;
            public bool EnforceTimeout;
            public byte IdentityCid = 0x02;
            public byte IdentityMid = 0x1D;
            public bool CorruptIdentityResponse;
            public Exception IdentityError;

            public Task<IList<HidEndpoint>> EnumerateAsync(CancellationToken cancellationToken)
            {
                throw new NotSupportedException();
            }

            public async Task<byte[]> ExchangeAsync(
                HidEndpoint endpoint,
                byte[] request,
                TimeSpan timeout,
                CancellationToken cancellationToken)
            {
                ExchangeCount++;
                LastRequest = request == null ? null : (byte[])request.Clone();
                if (cancellationToken.IsCancellationRequested)
                {
                    throw new OperationCanceledException(cancellationToken);
                }
                if (request == null || request.Length != 17 || SumBytes(request) != 0x55)
                {
                    throw new InvalidDataException("Invalid ATK request.");
                }

                int address = (request[3] << 8) | request[4];
                TimeSpan? delay = null;
                if (request[1] == 0x10)
                {
                    if (DelayNextIdentityResponse.HasValue)
                    {
                        delay = DelayNextIdentityResponse;
                        DelayNextIdentityResponse = null;
                    }
                    if (delay.HasValue)
                    {
                        IdentityTimeout = timeout;
                    }
                }
                else if (request[1] == 0x07 &&
                    address == DragonflyR1SeMouseSettingsCodec.MainAddress &&
                    DelayNextWriteResponse.HasValue)
                {
                    _writeStarted = true;
                    delay = DelayNextWriteResponse;
                    DelayNextWriteResponse = null;
                    WriteTimeout = timeout;
                }
                else if (request[1] == 0x08 &&
                    address == DragonflyR1SeMouseSettingsCodec.MainAddress &&
                    _writeStarted &&
                    DelayNextReadbackResponse.HasValue)
                {
                    delay = DelayNextReadbackResponse;
                    DelayNextReadbackResponse = null;
                    ReadbackTimeout = timeout;
                }
                else if (request[1] == 0x08 &&
                    address == DragonflyR1SeMouseSettingsCodec.MainAddress &&
                    DelayNextMainBaselineResponse.HasValue)
                {
                    delay = DelayNextMainBaselineResponse;
                    DelayNextMainBaselineResponse = null;
                }

                if (delay.HasValue)
                {
                    if (EnforceTimeout && delay.Value >= timeout)
                    {
                        await Task.Delay(timeout, cancellationToken).ConfigureAwait(false);
                        throw new TimeoutException("Simulated ATK response timeout.");
                    }
                    await Task.Delay(delay.Value, cancellationToken).ConfigureAwait(false);
                }

                if (request[1] == 0x10)
                {
                    if (IdentityError != null)
                    {
                        throw IdentityError;
                    }
                    byte[] identityResponse = CreateMouseIdentityResponse(IdentityCid, IdentityMid);
                    if (CorruptIdentityResponse)
                    {
                        identityResponse[16] ^= 0x01;
                    }
                    return identityResponse;
                }

                int length = request[5];
                byte[] block = GetBlock(address);
                if (request[1] == 0x08)
                {
                    if (length != block.Length)
                    {
                        throw new InvalidDataException("Invalid ATK read length.");
                    }
                    return CreateMouseResponse(0x08, address, block);
                }
                if (request[1] != 0x07 || length != block.Length)
                {
                    throw new InvalidDataException("Invalid ATK write request.");
                }

                if (WriteCount == 0)
                {
                    BackupExistedBeforeFirstWrite =
                        Directory.GetFiles(_backupDirectory, "*.pdbak").Length > 0;
                }

                WriteCount++;
                byte[] data = new byte[length];
                Buffer.BlockCopy(request, 6, data, 0, length);
                if (address == DragonflyR1SeMouseSettingsCodec.MainAddress)
                {
                    MainBlock = data;
                }
                else if (address == DragonflyR1SeMouseSettingsCodec.PerformanceAddress)
                {
                    PerformanceBlock = data;
                }
                else
                {
                    throw new InvalidDataException("Unknown ATK address.");
                }

                bool fail = FailWriteAddressAlways == address ||
                    (FailWriteAddressOnce == address && !_failedOnce);
                if (fail)
                {
                    _failedOnce = true;
                }
                byte[] response = CreateMouseResponse(0x07, address, new byte[length]);
                if (fail)
                {
                    response[16] ^= 0x01;
                }
                return response;
            }

            public Task SendAsync(
                HidEndpoint endpoint,
                byte[] request,
                TimeSpan timeout,
                CancellationToken cancellationToken)
            {
                if (cancellationToken.IsCancellationRequested)
                {
                    return Task.FromCanceled(cancellationToken);
                }
                return Task.FromResult(0);
            }

            public Task<IList<byte[]>> ExchangeManyAsync(
                HidEndpoint endpoint,
                byte[] request,
                int responseCount,
                TimeSpan timeout,
                CancellationToken cancellationToken)
            {
                throw new NotSupportedException();
            }

            private byte[] GetBlock(int address)
            {
                if (address == DragonflyR1SeMouseSettingsCodec.MainAddress)
                {
                    return MainBlock;
                }
                if (address == DragonflyR1SeMouseSettingsCodec.PerformanceAddress)
                {
                    return PerformanceBlock;
                }
                throw new InvalidDataException("Unknown ATK address.");
            }
        }

        private static List<byte[]> CreateSettingsFrames()
        {
            List<byte[]> frames = new List<byte[]>();
            for (int frameIndex = 9; frameIndex >= 0; frameIndex--)
            {
                byte[] frame = new byte[20];
                frame[0] = 0x13;
                frame[1] = 0x44;
                frame[2] = 0x0A;
                frame[3] = (byte)frameIndex;
                for (int payloadIndex = 0; payloadIndex < 15; payloadIndex++)
                {
                    frame[4 + payloadIndex] = (byte)(frameIndex * 15 + payloadIndex);
                }
                SetKeyboardChecksum(frame);
                frames.Add(frame);
            }
            return frames;
        }

        private static void SetKeyboardChecksum(byte[] report)
        {
            int sum = 0;
            for (int index = 0; index < 19; index++)
            {
                sum += report[index];
            }
            report[19] = (byte)sum;
        }

        private static void True(bool condition, string message)
        {
            _assertions++;
            if (!condition)
            {
                throw new InvalidOperationException("Assertion failed: " + message);
            }
        }

        private static void Equal<T>(T expected, T actual, string message)
        {
            _assertions++;
            if (!Object.Equals(expected, actual))
            {
                throw new InvalidOperationException(
                    "Assertion failed: " + message + "; expected " + expected + ", actual " + actual);
            }
        }

        private static void Throws<TException>(Action action, string message)
            where TException : Exception
        {
            _assertions++;
            try
            {
                action();
            }
            catch (TException)
            {
                return;
            }
            throw new InvalidOperationException("Assertion failed: " + message);
        }
    }
}

