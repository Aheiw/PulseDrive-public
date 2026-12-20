param([string]$Out = "$PSScriptRoot\..\artifacts\tests\Release")
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName PresentationFramework
$root = (Resolve-Path -LiteralPath $Out).Path
$null = [Reflection.Assembly]::LoadFrom((Join-Path $root 'PulseDrive.Core.dll'))
$null = [Reflection.Assembly]::LoadFrom((Join-Path $root 'PulseDrive.Windows.dll'))
$app = [Reflection.Assembly]::LoadFrom((Join-Path $root 'PulseDrive.exe'))
$type = $app.GetType('PulseDrive.App.F87MusicWindow', $true).GetNestedType(
    'OutputMeter', [Reflection.BindingFlags]::NonPublic)
# Activate only the render endpoint peak meter. No HID, microphone, PCM or audio output.
$meter = [Activator]::CreateInstance($type, $true)
try {
    foreach ($step in 1..3) {
        $value = [double]$type.GetMethod('Read').Invoke($meter, @())
        if ([Double]::IsNaN($value) -or $value -lt 0 -or $value -gt 1) { throw 'Invalid output amplitude' }
        Start-Sleep -Milliseconds 600
    }
    Write-Host 'PASS default output COM activation, peak read and periodic endpoint refresh'
}
finally { $meter.Dispose() }
