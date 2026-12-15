param(
    [string]$CsvPath = 'D:\work\dotnet-m365-learning\samples\powerplatform\tickets.csv',
    [string]$ReportDate = '2026-12-13',
    [string]$OutputPath = 'D:\work\dotnet-m365-learning\daily-report-2026-12-13.md'
)

$ErrorActionPreference = 'Stop'

if (-not (Test-Path -LiteralPath $CsvPath)) {
    throw "CSV not found: $CsvPath"
}

$rows = Import-Csv -LiteralPath $CsvPath -Encoding UTF8

$newToday = @($rows | Where-Object { $_.createdAt -like "$ReportDate*" })
$newOpen = @($newToday | Where-Object { $_.status -eq 'Open' })
$newInProgress = @($newToday | Where-Object { $_.status -eq 'InProgress' })
$newClosed = @($newToday | Where-Object { $_.status -eq 'Closed' })
$closedOnDate = @($rows | Where-Object { $_.closedAt -like "$ReportDate*" })
$unclosed = @($rows | Where-Object { $_.status -ne 'Closed' })

$statusLabel = @{ Open = '待处理'; InProgress = '处理中'; Closed = '已关闭'; Pending = '待处理'; InReview = '处理中' }
$priorityLabel = @{ High = '高'; Medium = '中'; Low = '低' }

$lines = New-Object System.Collections.Generic.List[string]
$lines.Add("# 设备维修日报 $ReportDate")
$lines.Add('')
$lines.Add("- 当日新建工单：$($newToday.Count)")
$lines.Add("- 状态分布：待处理 $($newOpen.Count) / 处理中 $($newInProgress.Count) / 已关闭 $($newClosed.Count)")
$lines.Add("- 当日关闭：$($closedOnDate.Count)")
$lines.Add("- 未闭环（Open + InProgress）累计：$($unclosed.Count)")
$lines.Add('')
$lines.Add('## 当日新建明细')
$lines.Add('| # | 标题 | 设备 | 状态 | 优先级 |')
$lines.Add('| --- | --- | --- | --- | --- |')

foreach ($row in $newToday) {
    $s = $statusLabel[$row.status]
    if (-not $s) { $s = $row.status }
    $p = $priorityLabel[$row.priority]
    if (-not $p) { $p = $row.priority }
    $lines.Add("| $($row.ticketId) | $($row.title) | $($row.device) | $s | $p |")
}

$markdown = ($lines -join "`r`n") + "`r`n"
$outDir = Split-Path -Parent $OutputPath
if ($outDir -and -not (Test-Path -LiteralPath $outDir)) {
    New-Item -ItemType Directory -Force -Path $outDir | Out-Null
}
$utf8NoBom = New-Object System.Text.UTF8Encoding($false)
[System.IO.File]::WriteAllText($OutputPath, $markdown, $utf8NoBom)

Write-Output "Report written: $OutputPath"
Write-Output "NewToday=$($newToday.Count) Open=$($newOpen.Count) InProgress=$($newInProgress.Count) Closed=$($newClosed.Count) ClosedOnDate=$($closedOnDate.Count) Unclosed=$($unclosed.Count)"
