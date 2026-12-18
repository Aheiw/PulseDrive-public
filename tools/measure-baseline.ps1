param(
    [ValidateRange(1, 100)]
    [int]$BuildRuns = 5,
    [ValidateRange(1, 100)]
    [int]$EnumerationRuns = 10,
    [string]$OutputDirectory = "artifacts\tests\Release"
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
$buildPath = Join-Path $root "build.cmd"
$outputPath = if ([IO.Path]::IsPathRooted($OutputDirectory)) {
    $OutputDirectory
} else {
    Join-Path $root $OutputDirectory
}
$testPath = Join-Path $outputPath "PulseDrive.Core.Tests.exe"

function Invoke-CapturedProcess {
    param(
        [string]$FileName,
        [string]$Arguments,
        [string]$WorkingDirectory
    )

    $startInfo = New-Object Diagnostics.ProcessStartInfo
    $startInfo.FileName = $FileName
    $startInfo.Arguments = $Arguments
    $startInfo.WorkingDirectory = $WorkingDirectory
    $startInfo.UseShellExecute = $false
    $startInfo.RedirectStandardOutput = $true
    $startInfo.RedirectStandardError = $true

    $process = New-Object Diagnostics.Process
    $process.StartInfo = $startInfo
    $timer = [Diagnostics.Stopwatch]::StartNew()
    [void]$process.Start()
    $stdoutTask = $process.StandardOutput.ReadToEndAsync()
    $stderrTask = $process.StandardError.ReadToEndAsync()
    $process.WaitForExit()
    $timer.Stop()

    $result = [pscustomobject]@{
        ExitCode = $process.ExitCode
        ElapsedMs = [math]::Round($timer.Elapsed.TotalMilliseconds, 2)
        Stdout = $stdoutTask.Result
        Stderr = $stderrTask.Result
    }
    $process.Dispose()
    return $result
}

function Measure-Series {
    param(
        [string]$Name,
        [int]$Runs,
        [scriptblock]$Action
    )

    $samples = @()
    $assertionCounts = @()
    for ($i = 0; $i -lt $Runs; $i++) {
        $result = & $Action
        if ($result.ExitCode -ne 0) {
            throw "$Name failed (exit $($result.ExitCode)): $($result.Stderr)$($result.Stdout)"
        }
        $samples += $result.ElapsedMs
        $assertionMatch = [regex]::Match(
            $result.Stdout,
            "PASS:\s*(\d+)\s+assertions")
        if ($assertionMatch.Success) {
            $assertionCounts += [int]$assertionMatch.Groups[1].Value
        }
    }

    if ($assertionCounts.Count -gt 0) {
        $distinctAssertionCounts = @($assertionCounts | Sort-Object -Unique)
        if ($distinctAssertionCounts.Count -ne 1) {
            throw "$Name reported inconsistent assertion counts: $($assertionCounts -join ', ')"
        }
    }

    $sorted = @($samples | Sort-Object)
    $p95Index = [math]::Min($sorted.Count - 1, [int][math]::Ceiling($sorted.Count * 0.95) - 1)
    $lowerMiddle = [int][math]::Floor(($sorted.Count - 1) / 2)
    $upperMiddle = [int][math]::Ceiling(($sorted.Count - 1) / 2)
    [pscustomobject]@{
        Name = $Name
        Runs = $Runs
        SamplesMs = $samples -join ", "
        MedianMs = ($sorted[$lowerMiddle] + $sorted[$upperMiddle]) / 2
        P95Ms = $sorted[$p95Index]
        MaxMs = $sorted[-1]
        Assertions = if ($assertionCounts.Count -gt 0) {
            $assertionCounts[0]
        } else {
            $null
        }
    }
}

$previousOutput = $env:OUT
try {
    $env:OUT = $outputPath
    $build = Measure-Series -Name "Build + offline tests" -Runs $BuildRuns -Action {
        Invoke-CapturedProcess -FileName $env:ComSpec -Arguments "/d /c call `"$buildPath`"" -WorkingDirectory $root
    }
} finally {
    if ($null -eq $previousOutput) {
        Remove-Item Env:OUT -ErrorAction SilentlyContinue
    } else {
        $env:OUT = $previousOutput
    }
}

if (-not (Test-Path -LiteralPath $testPath)) {
    throw "Test executable not found after build: $testPath"
}

$enumeration = Measure-Series -Name "Process start + HID enumeration" -Runs $EnumerationRuns -Action {
    Invoke-CapturedProcess -FileName $testPath -Arguments "--enumerate-hid" -WorkingDirectory $root
}

[pscustomobject]@{
    StartedAt = (Get-Date).ToString("yyyy-MM-ddTHH:mm:ssK")
    BuildAndTests = $build
    Enumeration = $enumeration
} | ConvertTo-Json -Depth 4
