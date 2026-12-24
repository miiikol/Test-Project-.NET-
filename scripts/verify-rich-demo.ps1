param(
    [string]$ApiBase = 'http://127.0.0.1:18090'
)

# Week24 rich demo profile verification (ASCII-only for Windows PowerShell 5.1):
#   - admin / admin2 see all 24 tickets (10 Open / 6 InProgress / 8 Closed; 12 High / 7 Medium / 5 Low)
#   - departments: Facility 9 / Production 10 / Logistics 5
#   - engineers see own-department open tickets only; employees see own tickets only
#   - approvals: Pending #9/#14/#16, Approved #10/#18/#23, Rejected #20
#   - engineer2 / engineer3 user lists are narrowed to their own department
# Run against a fresh database started with Seed__DemoUsers=true and Seed__DemoProfile=rich.

$ErrorActionPreference = 'Stop'

function Fail([string]$message) {
    Write-Output ('FAIL: ' + $message)
    exit 1
}

function Pass([string]$message) {
    Write-Output ('PASS: ' + $message)
}

$script:TokenCache = @{}
function Login([string]$username, [string]$password) {
    if ($script:TokenCache.ContainsKey($username)) {
        return $script:TokenCache[$username]
    }
    $body = @{ username = $username; password = $password } | ConvertTo-Json
    try {
        $resp = Invoke-RestMethod -Method Post -Uri ($ApiBase + '/api/auth/login') -ContentType 'application/json' -Body $body -TimeoutSec 15
    }
    catch {
        $msg = $_.Exception.Message
        if ($msg -like '*429*') {
            Fail ('login for ' + $username + ' was rate limited (429); run via run-local-demo.ps1 -RichDemo or set Auth__LoginRateLimit__PermitLimit=100')
        }
        Fail ('login failed for ' + $username + ': ' + $msg)
    }
    if (-not $resp.accessToken) {
        Fail ('login response missing accessToken for ' + $username)
    }
    $script:TokenCache[$username] = $resp.accessToken
    return $resp.accessToken
}

function GetJson([string]$token, [string]$path) {
    try {
        return Invoke-RestMethod -Method Get -Uri ($ApiBase + $path) -Headers @{ Authorization = ('Bearer ' + $token) } -TimeoutSec 15
    }
    catch {
        Fail ('GET ' + $path + ' failed: ' + $_.Exception.Message)
    }
}

function AssertNumbers([string]$label, $tickets, [int[]]$expected) {
    $actual = @($tickets | ForEach-Object { [int]$_.ticketNumber } | Sort-Object)
    $exp = @($expected | Sort-Object)
    if (($actual -join ',') -ne ($exp -join ',')) {
        Fail ($label + ' ticket numbers are [' + ($actual -join ',') + '], expected [' + ($exp -join ',') + ']')
    }
    Pass ($label + ': ' + $actual.Count + ' tickets (' + ($actual -join ',') + ')')
}

# 1) admin / admin2: full dataset
$adminToken = Login 'admin' 'Admin#123'
$all = GetJson $adminToken '/api/tickets'
if ($all.Count -ne 24) {
    Fail ('admin sees ' + $all.Count + ' tickets, expected 24 (rich profile; rerun run-local-demo.ps1 -RichDemo)')
}
AssertNumbers 'admin (all)' $all @(1..24)
$admin2Token = Login 'admin2' 'Admin2#123'
$admin2Tickets = GetJson $admin2Token '/api/tickets'
AssertNumbers 'admin2 (all)' $admin2Tickets @(1..24)

# 2) totals: status / priority / department
$open = @($all | Where-Object { $_.status -eq 'Open' }).Count
$inProgress = @($all | Where-Object { $_.status -eq 'InProgress' }).Count
$closed = @($all | Where-Object { $_.status -eq 'Closed' }).Count
if ($open -ne 10 -or $inProgress -ne 6 -or $closed -ne 8) {
    Fail ('status totals are Open=' + $open + ' InProgress=' + $inProgress + ' Closed=' + $closed + ', expected 10/6/8')
}
Pass 'status totals: 10 Open / 6 InProgress / 8 Closed'

$high = @($all | Where-Object { $_.priority -eq 'High' }).Count
$medium = @($all | Where-Object { $_.priority -eq 'Medium' }).Count
$low = @($all | Where-Object { $_.priority -eq 'Low' }).Count
if ($high -ne 12 -or $medium -ne 7 -or $low -ne 5) {
    Fail ('priority totals are High=' + $high + ' Medium=' + $medium + ' Low=' + $low + ', expected 12/7/5')
}
Pass 'priority totals: 12 High / 7 Medium / 5 Low'

$facility = @($all | Where-Object { $_.department -eq 'Facility' }).Count
$production = @($all | Where-Object { $_.department -eq 'Production' }).Count
$logistics = @($all | Where-Object { $_.department -eq 'Logistics' }).Count
if ($facility -ne 9 -or $production -ne 10 -or $logistics -ne 5) {
    Fail ('department totals are Facility=' + $facility + ' Production=' + $production + ' Logistics=' + $logistics + ', expected 9/10/5')
}
Pass 'department totals: 9 Facility / 10 Production / 5 Logistics'

# 3) approval states on key rich tickets
$byNumber = @{}
foreach ($t in $all) { $byNumber[[int]$t.ticketNumber] = $t }
$approvalCases = @(
    @{ Number = 9; Decision = 'Pending' },
    @{ Number = 10; Decision = 'Approved' },
    @{ Number = 14; Decision = 'Pending' },
    @{ Number = 16; Decision = 'Pending' },
    @{ Number = 18; Decision = 'Approved' },
    @{ Number = 20; Decision = 'Rejected' },
    @{ Number = 23; Decision = 'Approved' }
)
foreach ($case in $approvalCases) {
    $ticket = $byNumber[$case.Number]
    if (-not $ticket) { Fail ('ticket #' + $case.Number + ' not found') }
    $approvals = GetJson $adminToken ('/api/tickets/' + $ticket.id + '/approvals')
    $latest = @($approvals | Sort-Object { $_.createdAt } | Select-Object -Last 1)[0]
    if (-not $latest -or $latest.decision -ne $case.Decision) {
        $actual = if ($latest) { $latest.decision } else { '<none>' }
        Fail ('ticket #' + $case.Number + ' latest approval is [' + $actual + '], expected [' + $case.Decision + ']')
    }
    Pass ('approval #' + $case.Number + ' -> ' + $case.Decision)
}

# 4) role scopes: engineer = own department open; employee = own tickets
$roleCases = @(
    @{ User = 'engineer'; Password = 'Engineer#123'; Label = 'engineer (Facility)'; Numbers = @(2, 6, 9, 10, 11) },
    @{ User = 'engineer2'; Password = 'Engineer2#123'; Label = 'engineer2 (Production)'; Numbers = @(1, 5, 7, 14, 15, 16, 17) },
    @{ User = 'engineer3'; Password = 'Engineer3#123'; Label = 'engineer3 (Logistics)'; Numbers = @(20, 21, 22, 24) },
    @{ User = 'employee'; Password = 'Employee#123'; Label = 'employee (Production)'; Numbers = @(1, 3, 5, 7, 14, 15, 16, 17, 18, 19) },
    @{ User = 'employee2'; Password = 'Employee2#123'; Label = 'employee2 (Logistics)'; Numbers = @(20, 21, 22, 23, 24) },
    @{ User = 'employee3'; Password = 'Employee3#123'; Label = 'employee3 (Facility)'; Numbers = @(9, 10, 11, 12, 13) }
)
foreach ($case in $roleCases) {
    $token = Login $case.User $case.Password
    $tickets = GetJson $token '/api/tickets'
    AssertNumbers $case.Label $tickets $case.Numbers
}

# 5) user lists narrowed by department
$engineer2Token = Login 'engineer2' 'Engineer2#123'
$productionUserRows = GetJson $engineer2Token '/api/users'
$productionUsers = @($productionUserRows | ForEach-Object { $_.employeeNo } | Sort-Object)
if (($productionUsers -join ',') -ne 'admin2,employee,engineer2') {
    Fail ('engineer2 users are [' + ($productionUsers -join ',') + '], expected [admin2,employee,engineer2]')
}
Pass 'engineer2 users (Production): admin2, employee, engineer2'

$engineer3Token = Login 'engineer3' 'Engineer3#123'
$logisticsUserRows = GetJson $engineer3Token '/api/users'
$logisticsUsers = @($logisticsUserRows | ForEach-Object { $_.employeeNo } | Sort-Object)
if (($logisticsUsers -join ',') -ne 'employee2,engineer3') {
    Fail ('engineer3 users are [' + ($logisticsUsers -join ',') + '], expected [employee2,engineer3]')
}
Pass 'engineer3 users (Logistics): employee2, engineer3'

Write-Output 'MULTI_ROLE: PASS'
exit 0
