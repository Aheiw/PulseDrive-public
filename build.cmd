@echo off
setlocal
pushd "%~dp0"

set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
set "OUT=artifacts\tests\Release"

if not exist "%CSC%" (
  set "CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe"
)

if not exist "%CSC%" (
  echo The .NET Framework C# compiler was not found.
  popd
  exit /b 2
)

if not exist "%OUT%" mkdir "%OUT%"
if errorlevel 1 (
  popd
  exit /b 2
)

"%CSC%" /nologo /target:library /out:"%OUT%\PulseDrive.Core.dll" /reference:System.Core.dll src\PulseDrive.Core\Devices\DeviceFamily.cs src\PulseDrive.Core\Devices\ConnectionMode.cs src\PulseDrive.Core\Devices\BatteryObservation.cs src\PulseDrive.Core\Transport\HidEndpoint.cs src\PulseDrive.Core\Transport\IHidTransport.cs src\PulseDrive.Core\Protocols\Aula\F87ProWirelessCodec.cs
if errorlevel 1 (
  popd
  exit /b 1
)

"%CSC%" /nologo /target:library /out:"%OUT%\PulseDrive.Windows.dll" /reference:System.Core.dll /reference:"%OUT%\PulseDrive.Core.dll" src\PulseDrive.Windows\WindowsHidEnumerator.cs
if errorlevel 1 (
  popd
  exit /b 1
)

"%CSC%" /nologo /target:exe /out:"%OUT%\PulseDrive.Core.Tests.exe" /reference:System.Core.dll /reference:"%OUT%\PulseDrive.Core.dll" /reference:"%OUT%\PulseDrive.Windows.dll" tests\PulseDrive.Core.Tests\Program.cs
if errorlevel 1 (
  popd
  exit /b 1
)

"%OUT%\PulseDrive.Core.Tests.exe"
set "TEST_RESULT=%errorlevel%"
popd
exit /b %TEST_RESULT%

