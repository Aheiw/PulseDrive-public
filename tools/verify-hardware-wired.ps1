$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$dllDir = Join-Path $root 'artifacts\tests\Release'
$f87BackupDir = Join-Path $root 'artifacts\hardware-backups\f87'
$atkBackupDir = Join-Path $root 'artifacts\hardware-backups\atk'

Add-Type -Path (Join-Path $dllDir 'PulseDrive.Core.dll')
Add-Type -Path (Join-Path $dllDir 'PulseDrive.Windows.dll')

$transport = New-Object PulseDrive.Windows.WindowsHidTransport
$endpoints = $transport.EnumerateAsync([System.Threading.CancellationToken]::None).GetAwaiter().GetResult()
$token = [System.Threading.CancellationToken]::None

Write-Output '=== PulseDrive Wired Hardware Verification & Restore ==='

# 1. AULA F87 Pro Wired
$f87Wired = $endpoints | Where-Object {
    $_.VendorId -eq 0x258A -and $_.ProductId -eq 0x010C -and $_.FeatureReportLength -eq 520
} | Select-Object -First 1

if (-not $f87Wired) {
    Write-Output '[SKIP] AULA F87 Pro wired endpoint (258A:010C) not found. Switch keyboard to USB wired mode.'
} else {
    $f87Svc = New-Object PulseDrive.Core.Devices.Aula.F87BoardService($transport, $f87BackupDir)
    $f87Lib = New-Object PulseDrive.Core.Devices.Aula.F87BoardLibrary($f87BackupDir)
    $f87Timeout = [TimeSpan]::FromSeconds(45)

    $origF87 = $f87Lib.Load('original-f87-wired-baseline')
    $liveF87 = $f87Svc.ReadAsync($f87Wired, $f87Timeout, $token).GetAwaiter().GetResult()
    if ($liveF87.Changes($origF87).Length -ne 0) {
        throw ('F87 live board differs from baseline: ' + ($liveF87.Changes($origF87) -join ','))
    }
    Write-Output '[PASS] F87 wired identity and 6-block baseline read'

    try {
        [PulseDrive.Core.Profiles.F87MacroEvent[]]$events = @(
            (New-Object PulseDrive.Core.Profiles.F87MacroEvent(0, [PulseDrive.Core.Profiles.F87MacroAction]::KeyDown, 'A')),
            (New-Object PulseDrive.Core.Profiles.F87MacroEvent(50, [PulseDrive.Core.Profiles.F87MacroAction]::KeyUp, 'A'))
        )
        $macro = New-Object PulseDrive.Core.Profiles.F87Macro('pd-verify', 130, [PulseDrive.Core.Profiles.F87MacroLoopMode]::FixedCount, 1, $events)
        $draft = [PulseDrive.Core.Profiles.F87KeyAssignmentDraft]::CreateOfficialBaseline()
        $draft.Set([PulseDrive.Core.Profiles.F87KeyAssignmentLayer]::Fn1, 29, (New-Object PulseDrive.Core.Profiles.F87KeyAssignment([PulseDrive.Core.Profiles.F87KeyAssignmentKind]::Macro, 'pd-verify')))
        $withMacro = $origF87.Assign($draft, [PulseDrive.Core.Profiles.F87KeyAssignmentLayer]::Fn1, [int[]]@(29), [PulseDrive.Core.Profiles.F87Macro[]]@($macro))
        $f87Svc.ApplyAsync($f87Wired, $origF87, $withMacro, $f87Timeout, $token).GetAwaiter().GetResult() | Out-Null
        if ($f87Svc.ReadAsync($f87Wired, $f87Timeout, $token).GetAwaiter().GetResult().Changes($withMacro).Length -ne 0) {
            throw 'F87 FN1 + Macro readback mismatch'
        }
        Write-Output '[PASS] F87 FN1 + Device Macro write and readback'
    } finally {
        $cur = $f87Svc.ReadAsync($f87Wired, $f87Timeout, $token).GetAwaiter().GetResult()
        if ($cur.Changes($origF87).Length -ne 0) {
            $f87Svc.ApplyAsync($f87Wired, $cur, $origF87, $f87Timeout, $token).GetAwaiter().GetResult() | Out-Null
        }
    }

    try {
        $colors = New-Object 'System.Collections.Generic.Dictionary[int, PulseDrive.Core.Protocols.Aula.F87RgbColor]'
        $colors.Add(90, (New-Object PulseDrive.Core.Protocols.Aula.F87RgbColor(21, 55, 13)))
        $withColor = $origF87.WithColors($colors, $true)
        $f87Svc.ApplyAsync($f87Wired, $origF87, $withColor, $f87Timeout, $token).GetAwaiter().GetResult() | Out-Null
        if ($f87Svc.ReadAsync($f87Wired, $f87Timeout, $token).GetAwaiter().GetResult().Changes($withColor).Length -ne 0) {
            throw 'F87 Per-Key RGB readback mismatch'
        }
        Write-Output '[PASS] F87 Per-Key RGB + Custom lighting write and readback'
    } finally {
        $cur = $f87Svc.ReadAsync($f87Wired, $f87Timeout, $token).GetAwaiter().GetResult()
        if ($cur.Changes($origF87).Length -ne 0) {
            $f87Svc.ApplyAsync($f87Wired, $cur, $origF87, $f87Timeout, $token).GetAwaiter().GetResult() | Out-Null
        }
    }

    $bands = New-Object int[] 23
    for ($i = 0; $i -lt 23; $i++) { $bands[$i] = ($i * 4) % 100 }
    $music = New-Object PulseDrive.Core.Devices.Aula.F87Music(1, 0xF03030, 1.0, 0.25)
    $cts = New-Object System.Threading.CancellationTokenSource(350)
    try {
        $f87Svc.PlayMusicAsync($f87Wired, $music, [System.Func[int[]]]{ return $bands }, $cts.Token).GetAwaiter().GetResult()
    } catch [System.OperationCanceledException] { }
    Write-Output '[PASS] F87 Official Music Command 08 + 23-band spectrum send & stop restore'

    $finalF87 = $f87Svc.ReadAsync($f87Wired, $f87Timeout, $token).GetAwaiter().GetResult()
    if ($finalF87.Changes($origF87).Length -ne 0) {
        throw ('F87 final restore mismatch: ' + ($finalF87.Changes($origF87) -join ','))
    }
    Write-Output '[PASS] F87 100% restored to original baseline'
}

# 2. ATK / VXE R1 SE+ Wired
$atkWired = $endpoints | Where-Object {
    $_.VendorId -eq 0x3554 -and $_.ProductId -eq 0xF58F -and [PulseDrive.Core.Devices.Atk.DragonflyR1SeConnectionClassifier]::IsMouseControlEndpoint($_)
} | Select-Object -First 1

if (-not $atkWired) {
    Write-Output '[SKIP] ATK R1 SE+ wired endpoint (3554:F58F) not found.'
} else {
    $origAtkFile = (Get-ChildItem $atkBackupDir -Filter 'atk-r1se-*.pdr1raw' | Sort-Object LastWriteTime | Select-Object -First 1).FullName
    $origAtk = [PulseDrive.Core.Devices.Atk.DragonflyR1SeRawBackupFile]::Load($origAtkFile)
    $atkSvc = New-Object PulseDrive.Core.Devices.Atk.DragonflyR1SeConfigurationService($transport, $atkBackupDir)
    $atkTimeout = [TimeSpan]::FromSeconds(60)

    $liveAtk = $atkSvc.ReadCompleteAsync($atkWired, $atkTimeout, $token).GetAwaiter().GetResult()
    if (-not $liveAtk.SameDeviceState($origAtk)) {
        throw 'ATK live device differs from original baseline'
    }
    Write-Output '[PASS] ATK wired 318-frame PDR1RAW2 read and baseline match'

    $bat = (New-Object PulseDrive.Core.Devices.Atk.DragonflyR1SeBatteryReader($transport)).ReadAsync($atkWired, [TimeSpan]::FromSeconds(3), $token).GetAwaiter().GetResult()
    Write-Output ("[PASS] ATK wired battery: {0}% (Charging={1})" -f $bat.Percent, $bat.IsCharging)

    try {
        $draftAtk = New-Object PulseDrive.Core.Devices.Atk.DragonflyR1SeConfigurationDraft($origAtk)
        $draftAtk.SetDpi(1, 1200, 1600)
        $draftAtk.SetStageColor(1, 0x112233)
        $draftAtk.SetSleepSeconds(120)
        $resAtk = $atkSvc.ApplyAsync($atkWired, $draftAtk, $atkTimeout, $token).GetAwaiter().GetResult()
        if (-not $resAtk.Changed) { throw 'ATK DPI/Color/Sleep change did not apply' }
        Write-Output '[PASS] ATK XY DPI + Indicator Color + Sleep write and readback'
    } finally {
        $liveNow = $atkSvc.ReadCompleteAsync($atkWired, $atkTimeout, $token).GetAwaiter().GetResult()
        if (-not $liveNow.SameDeviceState($origAtk)) {
            $restoreDraft = [PulseDrive.Core.Devices.Atk.DragonflyR1SeConfigurationDraft]::Restore($liveNow, $origAtk)
            $atkSvc.ApplyAsync($atkWired, $restoreDraft, $atkTimeout, $token).GetAwaiter().GetResult() | Out-Null
        }
    }

    $origProf = $origAtk.ProfileIndex
    $nextProf = [byte](($origProf + 1) % 4)
    try {
        $resP = $atkSvc.SwitchProfileAsync($atkWired, $origAtk, $nextProf, $atkTimeout, $token).GetAwaiter().GetResult()
        if ($resP.Configuration.ProfileIndex -ne $nextProf) { throw 'ATK profile switch readback mismatch' }
        Write-Output ("[PASS] ATK onboard profile switch ({0} -> {1})" -f $origProf, $nextProf)
    } finally {
        $liveNow = $atkSvc.ReadCompleteAsync($atkWired, $atkTimeout, $token).GetAwaiter().GetResult()
        if ($liveNow.ProfileIndex -ne $origProf) {
            $atkSvc.SwitchProfileAsync($atkWired, $liveNow, $origProf, $atkTimeout, $token).GetAwaiter().GetResult() | Out-Null
        }
    }

    $finalAtk = $atkSvc.ReadCompleteAsync($atkWired, $atkTimeout, $token).GetAwaiter().GetResult()
    if (-not $finalAtk.SameDeviceState($origAtk)) {
        throw 'ATK final restore mismatch'
    }
    Write-Output '[PASS] ATK 100% restored to original baseline'
}

Write-Output '=== Done ==='
