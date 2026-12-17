@echo off
setlocal
pushd "%~dp0"

set "FRAMEWORK=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319"
set "CSC=%FRAMEWORK%\csc.exe"
set "OUT=artifacts\tests\Release"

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

if not exist "%OUT%" mkdir "%OUT%"
if errorlevel 1 (
  popd
  exit /b 2
)

"%CSC%" /nologo /target:library /out:"%OUT%\PulseDrive.Core.dll" /reference:System.Core.dll src\PulseDrive.Core\Devices\DeviceFamily.cs src\PulseDrive.Core\Devices\ConnectionMode.cs src\PulseDrive.Core\Devices\BatteryObservation.cs src\PulseDrive.Core\Devices\Aula\F87ProWirelessBatteryReader.cs src\PulseDrive.Core\Transport\HidEndpoint.cs src\PulseDrive.Core\Transport\IHidTransport.cs src\PulseDrive.Core\Protocols\Aula\F87ProWirelessCodec.cs
if errorlevel 1 (
  popd
  exit /b 1
)

"%CSC%" /nologo /target:library /out:"%OUT%\PulseDrive.Windows.dll" /reference:System.Core.dll /reference:"%OUT%\PulseDrive.Core.dll" src\PulseDrive.Windows\WindowsHidEnumerator.cs src\PulseDrive.Windows\WindowsHidTransport.cs
if errorlevel 1 (
  popd
  exit /b 1
)

"%CSC%" /nologo /target:exe /out:"%OUT%\PulseDrive.Core.Tests.exe" /reference:System.Core.dll /reference:"%OUT%\PulseDrive.Core.dll" /reference:"%OUT%\PulseDrive.Windows.dll" tests\PulseDrive.Core.Tests\Program.cs
if errorlevel 1 (
  popd
  exit /b 1
)

"%CSC%" /nologo /target:winexe /out:"%OUT%\PulseDrive.exe" /reference:System.dll /reference:System.Core.dll /reference:"%WPF%\PresentationFramework.dll" /reference:"%WPF%\PresentationCore.dll" /reference:"%WPF%\WindowsBase.dll" /reference:"%FRAMEWORK%\System.Xaml.dll" /reference:"%OUT%\PulseDrive.Core.dll" /reference:"%OUT%\PulseDrive.Windows.dll" app\PulseDrive.App\Program.cs app\PulseDrive.App\MainWindow.cs
if errorlevel 1 (
  popd
  exit /b 1
)

"%OUT%\PulseDrive.Core.Tests.exe"
set "TEST_RESULT=%errorlevel%"
popd
exit /b %TEST_RESULT%

