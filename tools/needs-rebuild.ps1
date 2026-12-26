param(
    [Parameter(Mandatory = $true)]
    [string]$Output,

    [string]$InputPath1,
    [string]$InputPath2,
    [string]$InputPath3,
    [string]$InputPath4,
    [string]$InputPath5
)

$InputPath = @($InputPath1, $InputPath2, $InputPath3, $InputPath4, $InputPath5)
$outputItem = Get-Item -LiteralPath $Output -ErrorAction SilentlyContinue
if ($null -eq $outputItem) {
    exit 0
}

$inputs = @(
    foreach ($path in $InputPath) {
        if ([string]::IsNullOrWhiteSpace($path)) {
            continue
        }

        $item = Get-Item -LiteralPath $path -ErrorAction SilentlyContinue
        if ($null -eq $item) {
            exit 0
        }

        if ($item.PSIsContainer) {
            Get-ChildItem -LiteralPath $item.FullName -Recurse -File |
                Where-Object { $_.Extension -in @('.cs', '.rsp', '.png', '.svg') }
        }
        else {
            $item
        }
    }
)

$outputTime = $outputItem.LastWriteTimeUtc
if ($inputs | Where-Object { $_.LastWriteTimeUtc -gt $outputTime } | Select-Object -First 1) {
    exit 0
}

exit 1
