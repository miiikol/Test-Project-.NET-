param(
    [string]$CsvPath = (Join-Path (Split-Path -Parent $PSScriptRoot) 'high-priority-open-2026-12-13.csv'),
    [string]$ApiBase = 'http://localhost:18090',
    [string]$DemoUser = 'admin',
    [string]$Expected = '1,5,7'
)

# PAD <-> API reconciliation:
# Reads the PAD Excel output CSV (ticketId column) and compares it with
# API GET /api/tickets?priority=High filtered to status != Closed.
# Expected default: #1, #5, #7. ASCII-only script for Windows PowerShell 5.1.

$ErrorActionPreference = 'Stop'

function Fail([string]$message) {
    Write-Output ("FAIL: " + $message)
    exit 1
}

if (-not (Test-Path -LiteralPath $CsvPath)) {
    Fail ("CSV not found: " + $CsvPath)
}

$csvRows = @(Import-Csv -LiteralPath $CsvPath -Encoding UTF8)
$csvIds = @($csvRows | ForEach-Object { [int]$_.ticketId } | Sort-Object -Unique)
Write-Output ("CSV    : {0}" -f $CsvPath)
Write-Output ("CSV ids: {0}" -f ($csvIds -join ','))

$base = $ApiBase.TrimEnd('/')
try {
    $headers = @{ 'X-Demo-User' = $DemoUser }
    # PowerShell 5: do not wrap Invoke-RestMethod with @(); it returns Object[] as a single pipeline object.
    $tickets = Invoke-RestMethod -Uri ("{0}/api/tickets?priority=High" -f $base) -Headers $headers -Method Get -TimeoutSec 15
}
catch {
    Fail ("API request failed: " + $_.Exception.Message + " | start API first: dotnet run --project src/DataversePrototype --launch-profile http")
}

if ($null -eq $tickets) {
    $tickets = @()
}

$openHigh = @($tickets | Where-Object { $_.status -ne 'Closed' })
$apiIds = @($openHigh | ForEach-Object { [int]$_.ticketNumber } | Sort-Object -Unique)
Write-Output ("API ids: {0}" -f ($apiIds -join ','))

$expectedIds = @($Expected.Split(',') | ForEach-Object { [int]$_.Trim() } | Sort-Object -Unique)

$csvVsApi = @(Compare-Object -ReferenceObject $csvIds -DifferenceObject $apiIds)
if ($csvVsApi.Count -gt 0) {
    Fail ("PAD CSV ids and API High+open ids differ: " + (($csvVsApi | ForEach-Object { "{0}{1}" -f $_.SideIndicator, $_.InputObject }) -join ' '))
}

$apiVsExpected = @(Compare-Object -ReferenceObject $expectedIds -DifferenceObject $apiIds)
if ($apiVsExpected.Count -gt 0) {
    Fail ("API ids do not match expected " + ($expectedIds -join ',') + ": " + (($apiVsExpected | ForEach-Object { "{0}{1}" -f $_.SideIndicator, $_.InputObject }) -join ' '))
}

foreach ($ticket in $openHigh) {
    Write-Output ("  match ticket #{0} device={1} status={2} priority={3}" -f $ticket.ticketNumber, $ticket.device, $ticket.status, $ticket.priority)
}

Write-Output ("PASS: PAD CSV and API High+unclosed match expected {0}" -f ($expectedIds -join ','))
exit 0
