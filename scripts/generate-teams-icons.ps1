# Generate Teams app icons: color.png (192x192) and outline.png (32x32).
# Uses System.Drawing; run once on Windows. Output is committed to the repo.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

$outputDir = Join-Path $PSScriptRoot '..\teams-app\manifest\icons'
New-Item -ItemType Directory -Force -Path $outputDir | Out-Null

function New-Icon {
    param(
        [int]$Size,
        [string]$Path,
        [bool]$Transparent
    )

    $bitmap = New-Object System.Drawing.Bitmap $Size, $Size
    $graphics = [System.Drawing.Graphics]::FromImage($bitmap)
    $graphics.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias

    if ($Transparent) {
        $graphics.Clear([System.Drawing.Color]::Transparent)
    }
    else {
        $graphics.Clear([System.Drawing.Color]::FromArgb(15, 108, 189))
    }

    $brush = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::White)
    $scale = $Size / 192.0

    # Wrench head: outer ring
    $headSize = [float](86 * $scale)
    $headX = [float](28 * $scale)
    $headY = [float](24 * $scale)
    $graphics.FillEllipse($brush, $headX, $headY, $headSize, $headSize)

    if ($Transparent) {
        $cutout = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::Transparent)
    }
    else {
        $cutout = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(15, 108, 189))
    }
    $graphics.FillEllipse($cutout, $headX + 20 * $scale, $headY + 20 * $scale, $headSize - 40 * $scale, $headSize - 40 * $scale)

    # Wrench handle: rotated rectangle
    $state = $graphics.Save()
    $graphics.TranslateTransform([float](96 * $scale), [float](96 * $scale))
    $graphics.RotateTransform(-45)
    $graphics.FillRectangle($brush, [float](-18 * $scale), [float](0), [float](36 * $scale), [float](96 * $scale))
    $graphics.Restore($state)

    $bitmap.Save($Path, [System.Drawing.Imaging.ImageFormat]::Png)
    $graphics.Dispose()
    $bitmap.Dispose()
}

New-Icon -Size 192 -Path (Join-Path $outputDir 'color.png') -Transparent $false
New-Icon -Size 32 -Path (Join-Path $outputDir 'outline.png') -Transparent $true

Write-Host "Icons generated: $outputDir"
