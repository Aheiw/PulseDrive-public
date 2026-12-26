@echo off
setlocal
pushd "%~dp0"

set "FRAMEWORK=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319"
set "CSC=%FRAMEWORK%\csc.exe"
if not defined OUT set "OUT=artifacts\tests\Release"

if not exist "%CSC%" (
  set "FRAMEWORK=%WINDIR%\Microsoft.NET\Framework\v4.0.30319"
  set "CSC=%FRAMEWORK%\csc.exe"
)

if not exist "%CSC%" (
  echo The .NET Framework C# compiler was not found.
  popd
  exit /b 2
)

set "WPF=%FRAMEWORK%\WPF"
set "REBUILD_SCRIPT=%~dp0tools\needs-rebuild.ps1"

if not exist "%OUT%" mkdir "%OUT%"
if errorlevel 1 (
  popd
  exit /b 2
)

call :needs_build "%OUT%\PulseDrive.Core.dll" "src\PulseDrive.Core" "" "build.cmd"
if errorlevel 2 (
  popd
  exit /b 2
)
if errorlevel 1 goto core_ready

"%CSC%" /nologo /optimize+ /warnaserror+ /target:library /out:"%OUT%\PulseDrive.Core.dll" /reference:System.Core.dll /reference:System.Runtime.Serialization.dll ^
src\PulseDrive.Core\Devices\Atk\DragonflyR1SeRawBackup.cs ^
src\PulseDrive.Core\Devices\Atk\DragonflyR1SeConfigurationDraft.cs ^
src\PulseDrive.Core\Devices\Atk\DragonflyR1SeRecoveryStore.cs ^
src\PulseDrive.Core\Devices\Atk\DragonflyR1SeConfigurationService.cs ^
src\PulseDrive.Core\Devices\Aula\F87ProWiredKeyColorService.cs ^
src\PulseDrive.Core\Devices\Aula\F87RecoveryService.cs ^
src\PulseDrive.Core\Devices\Aula\F87Board.cs ^
src\PulseDrive.Core\Devices\Aula\F87BoardLibrary.cs ^
src\PulseDrive.Core\Devices\Aula\F87BoardService.cs ^
src\PulseDrive.Core\Devices\Aula\F87Music.cs ^
src\PulseDrive.Core\Profiles\AtkMouseProfile.cs ^
src\PulseDrive.Core\AssemblyInfo.cs src\PulseDrive.Core\Devices\DeviceFamily.cs src\PulseDrive.Core\Devices\ConnectionMode.cs src\PulseDrive.Core\Devices\BatteryObservation.cs src\PulseDrive.Core\Devices\BatteryObservationPolicy.cs src\PulseDrive.Core\Devices\Aula\F87ProKeyboardLayout.cs src\PulseDrive.Core\Devices\Aula\F87ProConnectionClassifier.cs src\PulseDrive.Core\Devices\Aula\F87ProWiredMatrixDecoder.cs src\PulseDrive.Core\Devices\Aula\F87ProWiredReadService.cs src\PulseDrive.Core\Devices\Aula\F87ProWiredLightingService.cs src\PulseDrive.Core\Devices\Aula\F87ProWiredRgbLightingService.cs src\PulseDrive.Core\Devices\Aula\F87ProWiredKeyAssignmentService.cs src\PulseDrive.Core\Devices\Aula\F87ProWiredFeatureReader.cs src\PulseDrive.Core\Devices\Aula\F87ProPerKeyColorMap.cs src\PulseDrive.Core\Devices\Aula\F87ProOfficialLightingCatalog.cs src\PulseDrive.Core\Devices\Aula\F87ProOfficialFeatureCatalog.cs src\PulseDrive.Core\Devices\Aula\F87ProOfficialMusicCatalog.cs src\PulseDrive.Core\Devices\Aula\F87ProOfficialAssignmentCatalog.cs src\PulseDrive.Core\Devices\Aula\F87ProWirelessBatteryReader.cs src\PulseDrive.Core\Devices\Aula\F87ProWirelessControlService.cs src\PulseDrive.Core\Devices\Atk\DragonflyR1SeConnectionClassifier.cs src\PulseDrive.Core\Devices\Atk\DragonflyR1SeBatteryReader.cs src\PulseDrive.Core\Devices\Atk\DragonflyR1SeDeviceInfoReader.cs src\PulseDrive.Core\Devices\Atk\DragonflyR1SeMouseMacroReader.cs src\PulseDrive.Core\Devices\Atk\DragonflyR1SeMouseButtonReader.cs src\PulseDrive.Core\Devices\Atk\DragonflyR1SeMouseMacroSnapshot.cs src\PulseDrive.Core\Devices\Atk\DragonflyR1SeMouseCapabilitySnapshot.cs src\PulseDrive.Core\Devices\Atk\DragonflyR1SeOfficialFeatureCatalog.cs src\PulseDrive.Core\Devices\Atk\DragonflyR1SeCommandEvidenceCatalog.cs src\PulseDrive.Core\Devices\Atk\DragonflyR1SeMouseSettingsService.cs src\PulseDrive.Core\Devices\Atk\DragonflyR1SeMouseDpiSettingsService.cs src\PulseDrive.Core\Profiles\F87Profile.cs src\PulseDrive.Core\Profiles\F87ProfileCodec.cs src\PulseDrive.Core\Profiles\F87ProfileLibrary.cs src\PulseDrive.Core\Profiles\F87PerKeyColorDraft.cs src\PulseDrive.Core\Profiles\F87KeyAssignmentDraft.cs src\PulseDrive.Core\Profiles\F87KeyAssignmentDraftCodec.cs src\PulseDrive.Core\Profiles\F87KeyAssignmentDraftStore.cs src\PulseDrive.Core\Profiles\F87KeyAssignmentProfileLibrary.cs src\PulseDrive.Core\Profiles\F87ProWiredKeyAssignmentCodec.cs src\PulseDrive.Core\Profiles\F87MacroReferencePreview.cs src\PulseDrive.Core\Profiles\F87Macro.cs src\PulseDrive.Core\Profiles\F87MacroCodec.cs src\PulseDrive.Core\Profiles\F87MacroLibrary.cs src\PulseDrive.Core\Profiles\F87MacroRecordingBuffer.cs src\PulseDrive.Core\Profiles\F87MacroRecordingKeyState.cs src\PulseDrive.Core\Transport\DeviceTransactionGate.cs src\PulseDrive.Core\Transport\HidEndpoint.cs src\PulseDrive.Core\Transport\IHidTransport.cs src\PulseDrive.Core\Transport\IHidFeatureReportTransport.cs src\PulseDrive.Core\Protocols\Aula\F87ProWirelessCodec.cs src\PulseDrive.Core\Protocols\Aula\F87ProWirelessControlCodec.cs src\PulseDrive.Core\Protocols\Aula\F87ProWiredFeatureCodec.cs src\PulseDrive.Core\Protocols\Atk\DragonflyR1SeBatteryCodec.cs src\PulseDrive.Core\Protocols\Atk\DragonflyR1SeDeviceInfoCodec.cs src\PulseDrive.Core\Protocols\Atk\DragonflyR1SeIdentityCodec.cs src\PulseDrive.Core\Protocols\Atk\DragonflyR1SeMouseMacroCodec.cs src\PulseDrive.Core\Protocols\Atk\DragonflyR1SeMouseButtonCodec.cs src\PulseDrive.Core\Protocols\Atk\DragonflyR1SeMouseSettingsCodec.cs src\PulseDrive.Core\Protocols\Atk\DragonflyR1SeMouseDpiCodec.cs
if errorlevel 1 (
  popd
  exit /b 1
)
:core_ready

call :needs_build "%OUT%\PulseDrive.Windows.dll" "src\PulseDrive.Windows" "%OUT%\PulseDrive.Core.dll" "build.cmd"
if errorlevel 2 (
  popd
  exit /b 2
)
if errorlevel 1 goto windows_ready

"%CSC%" /nologo /optimize+ /warnaserror+ /target:library /out:"%OUT%\PulseDrive.Windows.dll" /reference:System.Core.dll /reference:"%OUT%\PulseDrive.Core.dll" src\PulseDrive.Windows\AssemblyInfo.cs src\PulseDrive.Windows\IWindowsHidFeatureReportNative.cs src\PulseDrive.Windows\StartupRegistration.cs src\PulseDrive.Windows\WindowsHidEnumerator.cs src\PulseDrive.Windows\WindowsHidFeatureReportNative.cs src\PulseDrive.Windows\WindowsHidTransport.cs
if errorlevel 1 (
  popd
  exit /b 1
)

:windows_ready

call :needs_build "%OUT%\PulseDrive.Core.Tests.exe" "tests\PulseDrive.Core.Tests" "%OUT%\PulseDrive.Core.dll" "%OUT%\PulseDrive.Windows.dll"
if errorlevel 2 (
  popd
  exit /b 2
)
if errorlevel 1 goto tests_ready

"%CSC%" /nologo /optimize+ /warnaserror+ /target:exe /out:"%OUT%\PulseDrive.Core.Tests.exe" /reference:System.Core.dll /reference:"%OUT%\PulseDrive.Core.dll" /reference:"%OUT%\PulseDrive.Windows.dll" ^
tests\PulseDrive.Core.Tests\AtkCompleteConfigurationTests.cs ^
tests\PulseDrive.Core.Tests\F87BoardTests.cs ^
tests\PulseDrive.Core.Tests\BatteryObservationPolicyTests.cs tests\PulseDrive.Core.Tests\AtkDeviceInfoTests.cs tests\PulseDrive.Core.Tests\AtkConnectionClassifierTests.cs tests\PulseDrive.Core.Tests\AtkMouseMacroCodecTests.cs tests\PulseDrive.Core.Tests\AtkMouseButtonTests.cs tests\PulseDrive.Core.Tests\AtkMouseMacroReaderTests.cs tests\PulseDrive.Core.Tests\AtkMouseMacroSnapshotTests.cs tests\PulseDrive.Core.Tests\AtkMouseCapabilitySnapshotTests.cs tests\PulseDrive.Core.Tests\AtkMouseDpiCodecTests.cs tests\PulseDrive.Core.Tests\AtkMouseDpiSettingsServiceTests.cs tests\PulseDrive.Core.Tests\AtkMousePerformanceSettingsServiceTests.cs tests\PulseDrive.Core.Tests\AtkOfficialFeatureCatalogTests.cs tests\PulseDrive.Core.Tests\AtkCommandEvidenceCatalogTests.cs tests\PulseDrive.Core.Tests\F87MacroTests.cs tests\PulseDrive.Core.Tests\F87MacroRecordingTests.cs tests\PulseDrive.Core.Tests\F87MacroLibraryTests.cs tests\PulseDrive.Core.Tests\F87MacroReferencePreviewTests.cs tests\PulseDrive.Core.Tests\F87ProfileTests.cs tests\PulseDrive.Core.Tests\F87ProfileApplyTests.cs tests\PulseDrive.Core.Tests\F87ProfileLibraryTests.cs tests\PulseDrive.Core.Tests\F87PerKeyColorDraftCodecTests.cs tests\PulseDrive.Core.Tests\F87KeyAssignmentDraftTests.cs tests\PulseDrive.Core.Tests\F87KeyAssignmentDraftStoreTests.cs tests\PulseDrive.Core.Tests\F87KeyAssignmentProfileLibraryTests.cs tests\PulseDrive.Core.Tests\F87ProKeyboardLayoutTests.cs tests\PulseDrive.Core.Tests\F87ProConnectionClassifierTests.cs tests\PulseDrive.Core.Tests\F87ProWiredFeatureCodecTests.cs tests\PulseDrive.Core.Tests\F87ProWiredReadServiceTests.cs tests\PulseDrive.Core.Tests\F87ProWiredKeyAssignmentServiceTests.cs tests\PulseDrive.Core.Tests\F87ProWiredLightingServiceTests.cs tests\PulseDrive.Core.Tests\F87ProWiredRgbLightingServiceTests.cs tests\PulseDrive.Core.Tests\F87ProWiredFeatureReaderTests.cs tests\PulseDrive.Core.Tests\F87ProWiredMatrixDecoderTests.cs tests\PulseDrive.Core.Tests\F87ProOfficialLightingCatalogTests.cs tests\PulseDrive.Core.Tests\F87ProOfficialFeatureCatalogTests.cs tests\PulseDrive.Core.Tests\F87ProOfficialMusicCatalogTests.cs tests\PulseDrive.Core.Tests\F87ProOfficialAssignmentCatalogTests.cs tests\PulseDrive.Core.Tests\WindowsHidFeatureReportTransportTests.cs tests\PulseDrive.Core.Tests\Program.cs
if errorlevel 1 (
  popd
  exit /b 1
)

:tests_ready

call :needs_build "%OUT%\PulseDrive.exe" "app\PulseDrive.App" "%OUT%\PulseDrive.Core.dll" "%OUT%\PulseDrive.Windows.dll" "build.cmd" "app\PulseDrive.App\Assets\Resources.rsp"
if errorlevel 2 (
  popd
  exit /b 2
)
if errorlevel 1 goto app_ready

"%CSC%" /nologo /optimize+ /warnaserror+ /target:winexe /out:"%OUT%\PulseDrive.exe" /reference:System.dll /reference:System.Core.dll /reference:System.Xml.dll /reference:System.Runtime.Serialization.dll /reference:"%WPF%\PresentationFramework.dll" /reference:"%WPF%\PresentationCore.dll" /reference:"%WPF%\WindowsBase.dll" /reference:"%FRAMEWORK%\System.Xaml.dll" /reference:"%OUT%\PulseDrive.Core.dll" /reference:"%OUT%\PulseDrive.Windows.dll" ^
app\PulseDrive.App\ApplicationSettingsWindow.cs ^
app\PulseDrive.App\DpiColorPicker.cs ^
app\PulseDrive.App\DeviceHome.cs ^
app\PulseDrive.App\MouseCallout.cs ^
app\PulseDrive.App\KeyboardLightingPreview.cs ^
app\PulseDrive.App\HubReveal.cs ^
app\PulseDrive.App\KeyboardGlass.cs ^
app\PulseDrive.App\AtkMouseRecoveryWindow.cs ^
app\PulseDrive.App\AtkProfileWindow.cs app\PulseDrive.App\DriverDialog.cs ^
app\PulseDrive.App\F87WiredSettingsWindow.cs ^
app\PulseDrive.App\F87MusicWindow.cs ^
app\PulseDrive.App\F87BoardProfilesWindow.cs ^
app\PulseDrive.App\AtkMouseMacroWindow.cs app\PulseDrive.App\AtkMouseDpiWindow.cs app\PulseDrive.App\AtkOfficialFeatureCatalogWindow.cs app\PulseDrive.App\AtkCommandEvidenceCatalogWindow.cs app\PulseDrive.App\PulseDriveDiagnosticsWindow.cs app\PulseDrive.App\Program.cs app\PulseDrive.App\DesktopShellController.cs app\PulseDrive.App\F87ProKeyboardLayoutWindow.cs app\PulseDrive.App\F87ProAssignmentDraftWindow.cs app\PulseDrive.App\F87ProWiredSnapshotWindow.cs app\PulseDrive.App\F87ProLightingCatalogWindow.cs app\PulseDrive.App\F87ProMusicCatalogWindow.cs app\PulseDrive.App\F87ProOfficialFeatureCatalogWindow.cs app\PulseDrive.App\F87ProAssignmentCatalogWindow.cs app\PulseDrive.App\F87ProPerKeyLightingWindow.cs app\PulseDrive.App\GlobalKeyboardRecorder.cs app\PulseDrive.App\F87ProMacroLibraryWindow.cs app\PulseDrive.App\F87ProMacroWindow.cs app\PulseDrive.App\MainWindow.cs app\PulseDrive.App\DriverTheme.cs ^
@app\PulseDrive.App\Assets\Resources.rsp
if errorlevel 1 (
  popd
  exit /b 1
)

:app_ready

"%OUT%\PulseDrive.Core.Tests.exe" %*
set "TEST_RESULT=%errorlevel%"
popd
exit /b %TEST_RESULT%

:needs_build
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%REBUILD_SCRIPT%" -Output "%~1" -InputPath1 "%~2" -InputPath2 "%~3" -InputPath3 "%~4" -InputPath4 "%~5" -InputPath5 "%~6"
exit /b %errorlevel%

