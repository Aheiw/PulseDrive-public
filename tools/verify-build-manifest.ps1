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
