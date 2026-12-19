$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent $PSScriptRoot
$manifestPath = Join-Path $root 'package.json'
$manifest = Get-Content -LiteralPath $manifestPath -Raw | ConvertFrom-Json

if ($manifest.name -ne 'com.tristinwen.tritone') {
    throw "Unexpected package name '$($manifest.name)'."
}
if ($manifest.unity -ne '2022.3') {
    throw "The package must retain Unity 2022.3 compatibility."
}
if ($manifest.version -notmatch '^\d+\.\d+\.\d+(-[0-9A-Za-z.-]+)?$') {
    throw "Package version '$($manifest.version)' is not valid Semantic Versioning."
}

$requiredFiles = @('README.md', 'CHANGELOG.md', 'CHANGELOG.md.meta', 'LICENSE', 'Documentation~/index.md')
foreach ($requiredFile in $requiredFiles) {
    if (-not (Test-Path -LiteralPath (Join-Path $root $requiredFile))) {
        throw "Missing release file: $requiredFile"
    }
}

$changelog = Get-Content -LiteralPath (Join-Path $root 'CHANGELOG.md') -Raw
$escapedVersion = [Regex]::Escape($manifest.version)
if ($changelog -notmatch "(?m)^## \[$escapedVersion\] - \d{4}-\d{2}-\d{2}\r?$") {
    throw "CHANGELOG.md does not contain a dated entry for version '$($manifest.version)'."
}

$assetRoots = @('Runtime', 'Editor', 'Tests')
if ($manifest.samples) {
    foreach ($sample in $manifest.samples) {
        $samplePath = Join-Path $root $sample.path
        if (-not (Test-Path -LiteralPath $samplePath -PathType Container)) {
            throw "Package sample path does not exist: $($sample.path)"
        }
        $assetRoots += $sample.path
    }
}
# Include top-level assets and folder metadata in the same GUID namespace.
# Unity ignores hidden paths and folders ending in "~" until a sample is imported.
$items = @(
    Get-ChildItem -LiteralPath $root | Where-Object { $_.Name -notmatch '^\.|~$' }
    foreach ($assetRoot in $assetRoots) {
        Get-ChildItem -LiteralPath (Join-Path $root $assetRoot) -Recurse -Force
    }
)
$guids = @{}
$guidPattern = [regex]'(?m)^guid: ([0-9a-f]{32})\r?$'
foreach ($item in $items) {
    if ($item.Extension -ne '.meta') {
        if (-not [IO.File]::Exists("$($item.FullName).meta")) {
            throw "Missing meta file: $($item.FullName)"
        }
        continue
    }

    $assetPath = $item.FullName.Substring(0, $item.FullName.Length - 5)
    if (-not ([IO.File]::Exists($assetPath) -or [IO.Directory]::Exists($assetPath))) {
        throw "Orphaned meta file: $($item.FullName)"
    }

    $guidLines = $guidPattern.Matches([IO.File]::ReadAllText($item.FullName))
    if ($guidLines.Count -ne 1) {
        throw "Expected one valid GUID: $($item.FullName)"
    }
    $guid = $guidLines[0].Groups[1].Value
    if ($guids.ContainsKey($guid)) {
        throw "Duplicate GUID '$guid': $($guids[$guid]) and $($item.FullName)"
    }
    $guids.Add($guid, $item.FullName)
}

$runtimeEditorReferences = Get-ChildItem -LiteralPath (Join-Path $root 'Runtime') -Recurse -Filter '*.cs' |
    Select-String -Pattern '^\s*using\s+UnityEditor'
if ($runtimeEditorReferences) {
    throw "Runtime source contains UnityEditor references: $($runtimeEditorReferences.Path -join ', ')"
}

Write-Host "Validated $($guids.Count) Unity assets and package manifest '$($manifest.name)@$($manifest.version)'."
