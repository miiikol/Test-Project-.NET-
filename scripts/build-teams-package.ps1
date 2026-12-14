# Validate the Teams manifest structure and build a sideload package (manifest.json + icons).
$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent $PSScriptRoot
$manifestDir = Join-Path $root 'teams-app\manifest'
$manifestPath = Join-Path $manifestDir 'manifest.json'
$packageDir = Join-Path $root 'teams-app\package'
$packagePath = Join-Path $packageDir 'maintenance-tab.zip'

if (-not (Test-Path $manifestPath)) {
    throw "manifest not found: $manifestPath"
}

# Windows PowerShell 5 reads files as ANSI by default; force UTF-8 for the manifest.
$manifest = Get-Content -Raw -Encoding UTF8 -Path $manifestPath | ConvertFrom-Json

$required = @('manifestVersion', 'version', 'id', 'packageName', 'developer', 'name', 'description', 'icons', 'accentColor', 'staticTabs')
foreach ($key in $required) {
    if (-not $manifest.PSObject.Properties.Name.Contains($key)) {
        throw "manifest is missing required field: $key"
    }
}

if ($manifest.manifestVersion -ne '1.17') {
    throw "manifestVersion must be 1.17, got $($manifest.manifestVersion)"
}

foreach ($icon in @($manifest.icons.color, $manifest.icons.outline)) {
    $iconPath = Join-Path $manifestDir $icon
    if (-not (Test-Path $iconPath)) {
        throw "missing icon: $iconPath (run scripts/generate-teams-icons.ps1 first)"
    }
}

New-Item -ItemType Directory -Force -Path $packageDir | Out-Null

Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem

# Build entries manually so zip paths use forward slashes (required by Teams packaging).
# FileMode.Create truncates an existing package, so repeated runs stay clean.
$stream = [System.IO.File]::Open($packagePath, [System.IO.FileMode]::Create)
$zip = New-Object System.IO.Compression.ZipArchive($stream, [System.IO.Compression.ZipArchiveMode]::Create)
try {
    [System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile(
        $zip, $manifestPath, 'manifest.json', [System.IO.Compression.CompressionLevel]::Optimal) | Out-Null

    foreach ($icon in @('icons/color.png', 'icons/outline.png')) {
        $iconPath = Join-Path $manifestDir $icon
        [System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile(
            $zip, $iconPath, $icon, [System.IO.Compression.CompressionLevel]::Optimal) | Out-Null
    }
}
finally {
    $zip.Dispose()
    $stream.Dispose()
}

$entries = [System.IO.Compression.ZipFile]::OpenRead($packagePath).Entries | ForEach-Object { $_.FullName }

Write-Host "Package created: $packagePath"
Write-Host "Entries:"
$entries | ForEach-Object { Write-Host "  $_" }
