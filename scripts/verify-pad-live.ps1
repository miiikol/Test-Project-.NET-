param(
    [string]$ExportCsv = '',
    [string]$DailyReport = '',
    [string]$HighPriorityCsv = '',
    [string]$ArchiveCsv = '',
    [string]$ReportDate = '2026-12-13',
    [string]$ExpectedOpenHighIds = '1,5,7'
)

# Week21: verify OpsDesk -> PAD live export end-to-end (ASCII-only for Windows PowerShell 5.1):
#   1. exports\opsdesk-tickets.csv            -> 10 columns header, 8 rows (fresh seed)
#   2. daily-report-<date>.md                 -> 6 / 2-2-2 / 3 / 5 + 6 detail rows
#   3. high-priority-open-<date>.csv          -> 10 columns header, 3 rows, ticketIds 1,5,7
#   4. archive\opsdesk-tickets-<date>.csv     -> exists (source archive by PAD)
# PAD desktop flows are run manually in Power Automate Desktop before this script.

$ErrorActionPreference = 'Stop'

$repoRoot = Split-Path -Parent $PSScriptRoot
if ([string]::IsNullOrWhiteSpace($ExportCsv)) { $ExportCsv = Join-Path $repoRoot 'exports\opsdesk-tickets.csv' }
if ([string]::IsNullOrWhiteSpace($DailyReport)) { $DailyReport = Join-Path $repoRoot ('daily-report-{0}.md' -f $ReportDate) }
if ([string]::IsNullOrWhiteSpace($HighPriorityCsv)) { $HighPriorityCsv = Join-Path $repoRoot ('high-priority-open-{0}.csv' -f $ReportDate) }
if ([string]::IsNullOrWhiteSpace($ArchiveCsv)) { $ArchiveCsv = Join-Path $repoRoot ('archive\opsdesk-tickets-{0}.csv' -f $ReportDate) }

$ExpectedHeader = 'ticketId,title,device,status,priority,createdAt,closedAt,closedBy,department,approvalRequired'
$ExpectedCols = 10

function Fail([string]$message) {
    Write-Output ('FAIL: ' + $message)
    exit 1
}

function Pass([string]$message) {
    Write-Output ('PASS: ' + $message)
}

function Read-Utf8Text([string]$path) {
    if (-not (Test-Path -LiteralPath $path)) {
        Fail ('file not found: ' + $path)
    }
    $text = [System.IO.File]::ReadAllText($path, [System.Text.Encoding]::UTF8)
    if ($text.Length -gt 0 -and $text[0] -eq [char]0xFEFF) {
        $text = $text.Substring(1)
    }
    return $text
}

function Get-CsvLines([string]$path) {
    $text = Read-Utf8Text $path
    return @($text -split "`r?`n" | Where-Object { $_ -ne '' })
}

# Unicode helpers (script stays ASCII-only for Windows PowerShell 5.1)
$colon = [regex]::Unescape('\uFF1A')          # full-width colon
$lblNew = [regex]::Unescape('\u5F53\u65E5\u65B0\u5EFA\u5DE5\u5355')        # today created
$lblStatus = [regex]::Unescape('\u72B6\u6001\u5206\u5E03')                  # status distribution
$lblClosed = [regex]::Unescape('\u5F53\u65E5\u5173\u95ED')                  # today closed
$lblOpen = [regex]::Unescape('\u672A\u95ED\u73AF\uFF08Open + InProgress\uFF09\u7D2F\u8BA1')   # open total
$lblDetail = [regex]::Unescape('\u5F53\u65E5\u65B0\u5EFA\u660E\u7EC6')      # detail section

# 1) export file
if (-not (Test-Path -LiteralPath $ExportCsv)) {
    Fail ('export CSV not found: ' + $ExportCsv + ' (run scripts/run-local-demo.ps1 or scripts/export-opsdesk-tickets.ps1)')
}
$exportLines = Get-CsvLines $ExportCsv
if ($exportLines.Count -eq 0) { Fail 'export CSV is empty' }
if ($exportLines[0].Trim() -ne $ExpectedHeader) {
    Fail ('export CSV header mismatch: ' + $exportLines[0].Trim())
}
$exportCols = @($exportLines[0].Trim().Split(',')).Count
$exportRows = $exportLines.Count - 1
if ($exportCols -ne $ExpectedCols) { Fail ('export CSV column count is ' + $exportCols + ', expected ' + $ExpectedCols) }
if ($exportRows -ne 8) { Fail ('export CSV row count is ' + $exportRows + ', expected 8 (fresh seed)') }
Pass ('export CSV: 10 columns / 8 rows (' + $ExportCsv + ')')

# 2) daily report (PAD TicketDailyReport reading exports\opsdesk-tickets.csv)
$reportText = Read-Utf8Text $DailyReport
if ($reportText -notmatch [regex]::Escape($ReportDate)) {
    Fail ('daily report does not contain report date ' + $ReportDate + ': ' + $DailyReport)
}
$reportLines = @($reportText -split "`r?`n")
function Get-ReportValue([string]$label) {
    $pattern = '^\s*-\s*' + [regex]::Escape($label) + [regex]::Escape($colon) + '\s*(.+?)\s*$'
    $values = @()
    foreach ($line in $reportLines) {
        if ($line -match $pattern) { $values += $Matches[1].Trim() }
    }
    if ($values.Count -ne 1) {
        Fail ('daily report expected exactly one line for label [' + $label + '], found ' + $values.Count)
    }
    return $values[0]
}
$vNew = Get-ReportValue $lblNew
$vStatus = Get-ReportValue $lblStatus
$vClosed = Get-ReportValue $lblClosed
$vOpen = Get-ReportValue $lblOpen
if ($vNew -ne '6') { Fail ('daily report created count is [' + $vNew + '], expected 6') }
$statusNums = @([regex]::Matches($vStatus, '\d+') | ForEach-Object { $_.Value })
if (($statusNums -join ',') -ne '2,2,2') { Fail ('daily report status distribution numbers are [' + ($statusNums -join ',') + '], expected 2,2,2') }
if ($vClosed -ne '3') { Fail ('daily report closed-today count is [' + $vClosed + '], expected 3') }
if ($vOpen -ne '5') { Fail ('daily report open-total count is [' + $vOpen + '], expected 5') }

$detailIndex = -1
for ($i = 0; $i -lt $reportLines.Count; $i++) {
    if ($reportLines[$i].Contains($lblDetail)) { $detailIndex = $i; break }
}
if ($detailIndex -lt 0) { Fail 'daily report detail section not found' }
$detailRows = @()
for ($i = $detailIndex + 1; $i -lt $reportLines.Count; $i++) {
    $line = $reportLines[$i].Trim()
    if ($line -match '^\|\s*\d+\s*\|') {
        $cells = @($line.Trim('|').Split('|') | ForEach-Object { $_.Trim() })
        $detailRows += $cells[0]
    }
}
if ($detailRows.Count -ne 6) {
    Fail ('daily report detail row count is ' + $detailRows.Count + ', expected 6')
}
$expectedDetailIds = @('2', '4', '5', '6', '7', '8')
if (($detailRows -join ',') -ne ($expectedDetailIds -join ',')) {
    Fail ('daily report detail ids are ' + ($detailRows -join ',') + ', expected ' + ($expectedDetailIds -join ','))
}
Pass ('daily report: 6/2/2/2/3/5 + 6 detail rows (2,4,5,6,7,8)')

# 3) high priority open CSV (PAD HighPriorityOpenTickets_Live reading exports\opsdesk-tickets.csv)
$highLines = Get-CsvLines $HighPriorityCsv
if ($highLines.Count -eq 0) { Fail 'high priority CSV is empty' }
if ($highLines[0].Trim() -ne $ExpectedHeader) {
    Fail ('high priority CSV header mismatch: ' + $highLines[0].Trim())
}
$highCols = @($highLines[0].Trim().Split(',')).Count
$highRows = $highLines.Count - 1
if ($highCols -ne $ExpectedCols) { Fail ('high priority CSV column count is ' + $highCols + ', expected ' + $ExpectedCols) }
if ($highRows -ne 3) { Fail ('high priority CSV row count is ' + $highRows + ', expected 3') }
$highIds = @()
foreach ($line in ($highLines | Select-Object -Skip 1)) {
    $highIds += ($line.Split(',')[0].Trim())
}
$expectedIds = @($ExpectedOpenHighIds.Split(',') | ForEach-Object { $_.Trim() } | Sort-Object)
$actualIds = @($highIds | Sort-Object)
if (($actualIds -join ',') -ne ($expectedIds -join ',')) {
    Fail ('high priority ticketIds are ' + ($actualIds -join ',') + ', expected ' + ($expectedIds -join ','))
}
Pass ('high priority CSV: 10 columns / 3 rows / ticketIds 1,5,7')

# 4) archive of live export source
if (-not (Test-Path -LiteralPath $ArchiveCsv)) {
    Fail ('archived source CSV not found: ' + $ArchiveCsv)
}
$archiveLines = Get-CsvLines $ArchiveCsv
if ($archiveLines.Count -ne ($exportRows + 1)) {
    Fail ('archived source CSV line count is ' + $archiveLines.Count + ', expected ' + ($exportRows + 1))
}
if ($archiveLines[0].Trim() -ne $ExpectedHeader) {
    Fail 'archived source CSV header mismatch'
}
Pass ('archive: opsdesk-tickets-' + $ReportDate + '.csv exists (10 columns / 8 rows)')

Write-Output 'PAD_LIVE: PASS'
exit 0
