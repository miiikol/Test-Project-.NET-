param(
    [string]$ApiBase = 'http://127.0.0.1:18090',
    [string]$Username = 'admin',
    [string]$Password = 'Admin#123',
    [string]$OutputCsv = '',
    [int]$ExpectedRows = 8,
    [switch]$KeepExisting
)

# Week21: export live OpsDesk tickets for PAD (ASCII-only for Windows PowerShell 5.1):
#   1. POST /api/auth/login -> Bearer JWT (token kept in memory only, never written to disk)
#   2. GET /api/exports/tickets.csv (Admin only) -> exports\opsdesk-tickets.csv (UTF-8 BOM preserved)
#   3. validate header (10 columns) and data rows (base seed = 8; rich demo profile = 24 via -ExpectedRows 24)
# Default output path: <repo>\exports\opsdesk-tickets.csv (exports/ is gitignored).

$ErrorActionPreference = 'Stop'

$repoRoot = Split-Path -Parent $PSScriptRoot
if ([string]::IsNullOrWhiteSpace($OutputCsv)) {
    $OutputCsv = Join-Path $repoRoot 'exports\opsdesk-tickets.csv'
}

$ExpectedHeader = 'ticketId,title,device,status,priority,createdAt,closedAt,closedBy,department,approvalRequired'
$ExpectedCols = 10

function Fail([string]$message) {
    Write-Output ('FAIL: ' + $message)
    exit 1
}

function Test-ExportFile([string]$path, [int]$expectedRows) {
    if (-not (Test-Path -LiteralPath $path)) {
        Fail ('export file not found: ' + $path)
    }
    $bytes = [System.IO.File]::ReadAllBytes($path)
    if ($bytes.Length -lt 3) {
        Fail ('export file is too small: ' + $path)
    }
    $hasBom = ($bytes[0] -eq 0xEF -and $bytes[1] -eq 0xBB -and $bytes[2] -eq 0xBF)
    $text = [System.Text.Encoding]::UTF8.GetString($bytes)
    if ($text.Length -gt 0 -and $text[0] -eq [char]0xFEFF) {
        $text = $text.Substring(1)
    }
    $lines = @($text -split "`r?`n" | Where-Object { $_ -ne '' })
    if ($lines.Count -eq 0) {
        Fail ('export file has no lines: ' + $path)
    }
    $header = $lines[0].Trim()
    if ($header -ne $ExpectedHeader) {
        Fail ('unexpected CSV header: ' + $header)
    }
    $cols = @($header.Split(',')).Count
    if ($cols -ne $ExpectedCols) {
        Fail ('header column count is ' + $cols + ', expected ' + $ExpectedCols)
    }
    $rowCount = $lines.Count - 1
    if ($expectedRows -gt 0 -and $rowCount -ne $expectedRows) {
        Fail ('data row count is ' + $rowCount + ', expected ' + $expectedRows + ' (use a fresh DB / re-run run-local-demo.ps1)')
    }
    Write-Output ('EXPORT: ' + $path + ' (rows=' + $rowCount + ', cols=' + $cols + ', bytes=' + $bytes.Length + ', bom=' + $hasBom.ToString().ToLower() + ')')
    Write-Output ('HEADER: ' + $header)
}

if ($KeepExisting -and (Test-Path -LiteralPath $OutputCsv)) {
    Write-Output 'KEEP_EXISTING: skipping login/export, validating existing file ...'
    Test-ExportFile $OutputCsv $ExpectedRows
    exit 0
}

$base = $ApiBase.TrimEnd('/')

try {
    $escapedUser = $Username.Replace('\', '\\').Replace('"', '\"')
    $escapedPassword = $Password.Replace('\', '\\').Replace('"', '\"')
    $loginBody = ('{{"username":"{0}","password":"{1}"}}' -f $escapedUser, $escapedPassword)
    $login = Invoke-RestMethod -Uri ("{0}/api/auth/login" -f $base) -Method Post -ContentType 'application/json' -Body $loginBody -TimeoutSec 15
}
catch {
    $msg = $_.Exception.Message
    if ($msg -match '401' -or $msg -match 'Unauthorized') {
        Fail ('login failed for ' + $Username + ' (401 invalid credentials)')
    }
    Fail ('login request failed: ' + $msg + ' | start API first: powershell -ExecutionPolicy Bypass -File scripts/run-local-demo.ps1 -KeepRunning')
}

if (-not $login -or -not $login.accessToken) {
    Fail 'login did not return an accessToken'
}
Write-Output ('LOGIN: ' + $Username + ' -> Bearer JWT (expires ' + $login.expiresAt + ')')

$outDir = Split-Path -Parent $OutputCsv
if ($outDir -and -not (Test-Path -LiteralPath $outDir)) {
    New-Item -ItemType Directory -Path $outDir -Force | Out-Null
}

try {
    $headers = @{ 'Authorization' = ('Bearer ' + $login.accessToken) }
    # -PassThru returns the response object in Windows PowerShell 5.1 when -OutFile is used.
    $response = Invoke-WebRequest -Uri ("{0}/api/exports/tickets.csv" -f $base) -Headers $headers -UseBasicParsing -TimeoutSec 20 -OutFile $OutputCsv -PassThru
}
catch {
    $status = ''
    try { $status = [string][int]$_.Exception.Response.StatusCode } catch { }
    Fail ('export request failed' + $(if ($status) { ' (HTTP ' + $status + ')' } else { '' }) + ': ' + $_.Exception.Message)
}

if ($response -and $null -ne $response.StatusCode -and [int]$response.StatusCode -ne 200) {
    Fail ('export returned HTTP ' + $response.StatusCode)
}
if ($response -and $response.Headers['Content-Type']) {
    $contentType = [string]$response.Headers['Content-Type']
    if ($contentType -notmatch 'text/csv') {
        Fail ('unexpected Content-Type: ' + $contentType)
    }
}

Test-ExportFile $OutputCsv $ExpectedRows
Write-Output 'EXPORT_OK'
exit 0
