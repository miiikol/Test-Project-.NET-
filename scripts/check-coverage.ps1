[CmdletBinding()]
param(
    [string]$ResultsDir = '',
    [double]$Threshold = 70,
    [switch]$SkipTest,
    [string]$Configuration = 'Release'
)

$ErrorActionPreference = 'Stop'

$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$testProject = Join-Path $repoRoot 'tests/Maintenance.Api.Tests/Maintenance.Api.Tests.csproj'

if ([string]::IsNullOrWhiteSpace($ResultsDir)) {
    $ResultsDir = Join-Path $repoRoot 'TestResults'
}

if (-not $SkipTest) {
    Write-Host "==> dotnet test ($Configuration) + XPlat Code Coverage" -ForegroundColor Cyan
    dotnet test $testProject -c $Configuration --collect:"XPlat Code Coverage" --results-directory $ResultsDir
    if ($LASTEXITCODE -ne 0) {
        throw "dotnet test failed; coverage gate aborted."
    }
}

if (-not (Test-Path $ResultsDir)) {
    throw "Test results directory not found: $ResultsDir"
}

$coverageFile = Get-ChildItem -Path $ResultsDir -Recurse -Filter 'coverage.cobertura.xml' |
    Sort-Object LastWriteTime -Descending |
    Select-Object -First 1

if (-not $coverageFile) {
    throw 'coverage.cobertura.xml not found. Run tests with --collect:"XPlat Code Coverage" first.'
}

Write-Host "==> Coverage report: $($coverageFile.FullName)" -ForegroundColor Cyan

[xml]$coverage = Get-Content $coverageFile.FullName
$allClasses = @($coverage.coverage.packages.package.classes.class)
$targetClasses = @($allClasses | Where-Object { $_.name -match '^Maintenance\.Api\.(Services|Security)\.' })

$totalLines = 0
$coveredLines = 0
$rows = foreach ($area in 'Services', 'Security') {
    $lines = foreach ($class in ($targetClasses | Where-Object { $_.name -match "^Maintenance\.Api\.$area\." })) {
        $class.lines.line
    }

    $lines = @($lines)
    $areaTotal = $lines.Count
    $areaCovered = @($lines | Where-Object { [int]$_.hits -gt 0 }).Count

    $totalLines += $areaTotal
    $coveredLines += $areaCovered

    [pscustomobject]@{
        Area    = $area
        Lines   = $areaTotal
        Covered = $areaCovered
        Percent = if ($areaTotal -eq 0) { 0 } else { [math]::Round(100 * $areaCovered / $areaTotal, 2) }
    }
}

$rows | Format-Table -AutoSize | Out-String | Write-Host

$overall = if ($totalLines -eq 0) { 0 } else { [math]::Round(100 * $coveredLines / $totalLines, 2) }
Write-Host ("Services + Security line coverage: {0}% ({1}/{2}), threshold {3}%" -f $overall, $coveredLines, $totalLines, $Threshold) -ForegroundColor Yellow

if ($overall -lt $Threshold) {
    throw "Coverage gate failed: $overall% < $Threshold%"
}

Write-Host "Coverage gate passed." -ForegroundColor Green
