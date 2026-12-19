param(
    [Parameter(Mandatory = $true)][string]$ProfilePath,
    [Parameter(Mandatory = $true)][string]$OfficialExe,
    [Parameter(Mandatory = $true)][string]$OutputDirectory,
    [string]$CoreAssembly = (Join-Path $PSScriptRoot '..\artifacts\tests\Release\PulseDrive.Core.dll')
)
$ErrorActionPreference = 'Stop'
$profileFile = (Resolve-Path -LiteralPath $ProfilePath).Path
$officialFile = (Resolve-Path -LiteralPath $OfficialExe).Path
$output = [IO.Path]::GetFullPath($OutputDirectory)
foreach ($sourceDirectory in @([IO.Path]::GetDirectoryName($profileFile), [IO.Path]::GetDirectoryName($officialFile))) {
    $prefix = $sourceDirectory.TrimEnd('\') + '\'
    if ($output.Equals($sourceDirectory, [StringComparison]::OrdinalIgnoreCase) -or
        $output.StartsWith($prefix, [StringComparison]::OrdinalIgnoreCase)) {
        throw 'The audit output must be outside the original profile and installation directories.'
    }
}
[void][Reflection.Assembly]::LoadFrom((Resolve-Path -LiteralPath $CoreAssembly).Path)
$officialHash = (Get-FileHash -LiteralPath $officialFile -Algorithm SHA256).Hash
if ($officialHash -ne [PulseDrive.Core.Profiles.F87OfficialRecordCodec]::OfficialSha256) {
    throw 'This official executable has no verified address map.'
}
$data = [IO.File]::ReadAllBytes($profileFile)
$draft = [PulseDrive.Core.Profiles.F87OfficialProfileReader]::Decode($data)
[void][IO.Directory]::CreateDirectory($output)
$rows = @()
$layers = @()
foreach ($layer in 0, 1) {
    $matrix = New-Object byte[] 512
    $matrix[510] = 0x5A
    $matrix[511] = 0xA5
    $missing = 0
    $skipped = 0
    foreach ($key in [PulseDrive.Core.Devices.Aula.F87ProKeyboardLayout]::Official.Keys) {
        $at = 0x3C + $layer * 0x900 + ($key.KeyNumber - 1) * 16
        $record = New-Object byte[] 16
        [Buffer]::BlockCopy($data, $at, $record, 0, 16)
        [byte[]]$wire = $null
        [string]$evidence = ''
        $converted = [PulseDrive.Core.Profiles.F87OfficialRecordCodec]::TryConvert($record, [ref]$wire, [ref]$evidence)
        $tag = [BitConverter]::ToUInt32($record, 0)
        if ($converted) { [Buffer]::BlockCopy($wire, 0, $matrix, $key.LedIndex * 4, 4) }
        elseif ($tag -eq 0) { $skipped++ }
        else { $missing++ }
        $assignment = $draft.Get([PulseDrive.Core.Profiles.F87KeyAssignmentLayer]$layer, $key.KeyNumber)
        $rows += [ordered]@{
            layer = $layer; key = $key.KeyNumber; label = $key.Label; slot = $key.LedIndex
            recordHex = [BitConverter]::ToString($record)
            major = $record[3]; minor = ($tag -band 0xFFFFFF)
            editorKind = $assignment.Kind.ToString(); editorValue = $assignment.Value
            converted = $converted; skippedByOfficialBuilder = ($tag -eq 0)
            matrixHex = $(if ($converted) { [BitConverter]::ToString($wire) } else { $null })
            evidence = $evidence
            protocolEvidence = 'static official code'; deviceReadback = 'not verified'; physicalEffect = 'not verified'
        }
    }
    # The official builder scans 144 records, including unused layout entries.
    $remainingZero = $true
    for ($i = 87 * 16; $i -lt 0x900; $i++) {
        if ($data[0x3C + $layer * 0x900 + $i] -ne 0) { $remainingZero = $false; break }
    }
    $complete = $missing -eq 0 -and $remainingZero
    $matrixPath = $null
    if ($complete) {
        $matrixPath = Join-Path $output ('profile-layer-{0}-offline-matrix.bin' -f $layer)
        [IO.File]::WriteAllBytes($matrixPath, $matrix)
    }
    $layers += [ordered]@{
        layer = $layer; physicalKeys = 87; converted = (87 - $missing - $skipped)
        skipped = $skipped; unsupported = $missing; remainingRecordsZero = $remainingZero
        projectionComplete = $complete; matrixPath = $matrixPath
        note = 'Offline host matrix projection only. Empty records start as zero; firmware behavior and persistence are unverified.'
    }
}
$report = [ordered]@{
    schemaVersion = 1; analyzedAtUtc = [DateTimeOffset]::UtcNow.ToString('o')
    officialSha256 = $officialHash
    profileSha256 = (Get-FileHash -LiteralPath $profileFile -Algorithm SHA256).Hash
    profileBytes = $data.Length; source = 'local official disk profile, not a device read'
    layers = $layers; records = $rows
}
$report | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $output 'profile-audit.json') -Encoding UTF8
$layers | ConvertTo-Json -Depth 4
