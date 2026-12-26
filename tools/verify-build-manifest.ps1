param(
    [string]$Root = (Split-Path -Parent $PSScriptRoot)
)

$ErrorActionPreference = "Stop"

$buildPath = Join-Path $Root "build.cmd"
if (-not (Test-Path -LiteralPath $buildPath -PathType Leaf)) {
    throw "Build script not found: $buildPath"
}

$buildText = Get-Content -LiteralPath $buildPath -Raw
$sourceFiles = @(
    Get-ChildItem -LiteralPath (Join-Path $Root "src") -Recurse -File -Filter "*.cs"
    Get-ChildItem -LiteralPath (Join-Path $Root "app") -Recurse -File -Filter "*.cs"
    Get-ChildItem -LiteralPath (Join-Path $Root "tests") -Recurse -File -Filter "*.cs"
)

$missing = @(
    foreach ($file in $sourceFiles) {
        $relative = $file.FullName.Substring($Root.Length + 1).Replace("/", "\")
        if ($buildText.IndexOf($relative, [StringComparison]::OrdinalIgnoreCase) -lt 0) {
            $relative
        }
    }
)

$manifestPaths = @(
    [regex]::Matches(
        $buildText,
        "(?i)(?:src|app|tests)\\[^\s`"]+\.cs") |
        ForEach-Object { $_.Value }
)

$missingFromDisk = @(
    foreach ($relative in ($manifestPaths | Sort-Object -Unique)) {
        if (-not (Test-Path -LiteralPath (Join-Path $Root $relative) -PathType Leaf)) {
            $relative
        }
    }
)

if ($missing.Count -gt 0 -or $missingFromDisk.Count -gt 0) {
    if ($missing.Count -gt 0) {
        Write-Error ("C# files missing from build.cmd:`n" + ($missing -join "`n"))
    }
    if ($missingFromDisk.Count -gt 0) {
        Write-Error ("build.cmd references missing C# files:`n" + ($missingFromDisk -join "`n"))
    }
    exit 1
}

Write-Output ("Build manifest covers {0} C# files; {1} explicit source paths resolve." -f
    $sourceFiles.Count,
    @($manifestPaths | Sort-Object -Unique).Count)

$resourceManifest = Join-Path $Root 'app\PulseDrive.App\Assets\Resources.rsp'
if (-not (Test-Path -LiteralPath $resourceManifest -PathType Leaf) -or
    -not $buildText.Contains('@app\PulseDrive.App\Assets\Resources.rsp')) {
    throw 'Build script is missing the embedded visual-resource response file.'
}
$resources = @(
    foreach ($line in (Get-Content -LiteralPath $resourceManifest)) {
        if ([string]::IsNullOrWhiteSpace($line)) { continue }
        if ($line -notmatch '^/resource:"([^"]+)",([A-Za-z0-9._-]+)$') {
            throw "Invalid embedded resource directive: $line"
        }
        $relative = $Matches[1]
        $name = $Matches[2]
        if (-not (Test-Path -LiteralPath (Join-Path $Root $relative) -PathType Leaf)) {
            throw "Embedded resource is missing: $relative"
        }
        [pscustomobject]@{ Path = $relative; Name = $name }
    }
)
if ($resources.Count -eq 0 -or
    @($resources | Group-Object Name | Where-Object Count -gt 1).Count -gt 0) {
    throw 'Embedded resource manifest is empty or contains duplicate names.'
}
Write-Output ("Visual resource manifest covers {0} explicit embedded assets." -f $resources.Count)
