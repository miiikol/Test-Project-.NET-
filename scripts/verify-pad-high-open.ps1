param(
    [string]$CsvPath = (Join-Path (Split-Path -Parent $PSScriptRoot) 'high-priority-open-2026-12-13.csv'),
    [string]$ApiBase = 'http://localhost:18090',
    [string]$Username = 'admin',
    [string]$Password = 'Admin#123',
    [string]$Expected = '1,5,7'
)

# PAD <-> API reconciliation:
# Logs in with POST /api/auth/login (JWT Bearer), then compares the PAD Excel
# output CSV (ticketId column) with API GET /api/tickets?priority=High filtered
# to status != Closed. Expected default: #1, #5, #7. ASCII-only for PS 5.1.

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
    $escapedUser = $Username.Replace('\', '\\').Replace('"', '\"')
    $escapedPassword = $Password.Replace('\', '\\').Replace('"', '\"')
    $loginBody = ('{{"username":"{0}","password":"{1}"}}' -f $escapedUser, $escapedPassword)
    $login = Invoke-RestMethod -Uri ("{0}/api/auth/login" -f $base) -Method Post -ContentType 'application/json' -Body $loginBody -TimeoutSec 15
    if (-not $login.accessToken) {
        Fail 'login did not return an accessToken'
    }
    $headers = @{ 'Authorization' = ('Bearer ' + $login.accessToken) }
    # PowerShell 5: do not wrap Invoke-RestMethod with @(); it returns Object[] as a single pipeline object.
    $tickets = Invoke-RestMethod -Uri ("{0}/api/tickets?priority=High" -f $base) -Headers $headers -Method Get -TimeoutSec 15
}
catch {
    Fail ("API request failed: " + $_.Exception.Message + " | start API first: powershell -ExecutionPolicy Bypass -File scripts/run-local-demo.ps1 -KeepRunning")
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
