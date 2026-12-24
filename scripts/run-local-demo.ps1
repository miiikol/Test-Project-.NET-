param(
    [int]$Port = 18090,
    [string]$Configuration = 'Release',
    [switch]$KeepRunning,
    [switch]$SkipWebBuild,
    [switch]$RichDemo
)

# One-command local demo (ASCII-only for Windows PowerShell 5.1):
#   1. build the React/Fluent web frontend (apps\opsdesk-web -> src\OpsDesk.Api\wwwroot\app)
#   2. build the API
#   3. start the API on a fresh empty SQLite database (EF Core Migrate + seed)
#      default profile=base (8 tickets); -RichDemo sets profile=rich (adds #9-#24 = 24 tickets, 8 accounts)
#   4. wait for /health, check /demo.html and /app/ (new web UI)
#   5. base: verify PAD CSV <-> API reconciliation (expected 1,5,7)
#      rich: verify multi-role scopes (admin/admin2, 3 engineers, 3 employees) via scripts\verify-rich-demo.ps1
#   6. login (admin JWT) and export live tickets to exports\opsdesk-tickets.csv (10 cols; 8 rows base / 24 rows rich)
#      then print /app/ and /demo.html URLs and PAD next steps; stop the API on exit unless -KeepRunning is passed
# Requires: .NET 10 SDK; Node 24 / npm for the new web UI build (or pass -SkipWebBuild to use /demo.html).
# PAD flows (TicketDailyReport / HighPriorityOpenTickets_Live) are desktop GUI flows and are run
# manually in Power Automate Desktop after this script; then run scripts\verify-pad-live.ps1 (base profile only).

$ErrorActionPreference = 'Stop'

$repoRoot = Split-Path -Parent $PSScriptRoot
$webDir = Join-Path $repoRoot 'apps\opsdesk-web'
$webIndex = Join-Path $repoRoot 'src\OpsDesk.Api\wwwroot\app\index.html'
$project = Join-Path $repoRoot 'src\OpsDesk.Api\OpsDesk.Api.csproj'
$dll = Join-Path $repoRoot ("src\OpsDesk.Api\bin\{0}\net10.0\OpsDesk.Api.dll" -f $Configuration)
$verifyScript = Join-Path $repoRoot 'scripts\verify-pad-high-open.ps1'
$richVerifyScript = Join-Path $repoRoot 'scripts\verify-rich-demo.ps1'
$exportScript = Join-Path $repoRoot 'scripts\export-opsdesk-tickets.ps1'
$exportCsv = Join-Path $repoRoot 'exports\opsdesk-tickets.csv'
$csvPath = Join-Path $repoRoot 'high-priority-open-2026-12-13.csv'
$base = ('http://127.0.0.1:{0}' -f $Port)
$dbPath = Join-Path $env:TEMP ('opsdesk-demo-{0}.db' -f ([Guid]::NewGuid().ToString('N')))
$proc = $null
$exitCode = 0
$oldConn = $env:ConnectionStrings__Default
$oldUrls = $env:ASPNETCORE_URLS
$oldJwtKey = $env:Jwt__SigningKey
$oldSeedDemoUsers = $env:Seed__DemoUsers
$oldSeedDemoProfile = $env:Seed__DemoProfile
$oldLoginRateLimit = $env:Auth__LoginRateLimit__PermitLimit
$oldOpenApiEnabled = $env:OpenApi__Enabled

function Test-PortInUse([int]$p) {
    $client = New-Object System.Net.Sockets.TcpClient
    try {
        $iar = $client.BeginConnect('127.0.0.1', $p, $null, $null)
        if ($iar.AsyncWaitHandle.WaitOne(300)) {
            $client.EndConnect($iar)
            return $true
        }
        return $false
    }
    catch {
        return $false
    }
    finally {
        $client.Close()
    }
}

function Wait-Health([string]$url, [int]$timeoutSeconds) {
    $deadline = (Get-Date).AddSeconds($timeoutSeconds)
    while ((Get-Date) -lt $deadline) {
        if ($script:proc -and $script:proc.HasExited) {
            return $false
        }
        try {
            $health = Invoke-RestMethod -Uri ($url + '/health') -TimeoutSec 2
            if ($health -and $health.status -eq 'Healthy') {
                return $true
            }
        }
        catch {
            Start-Sleep -Milliseconds 500
        }
    }
    return $false
}

try {
    if (Test-PortInUse $Port) {
        throw ("port {0} is already in use; stop the other process or pass -Port <port>" -f $Port)
    }

    if (-not $SkipWebBuild) {
        Write-Output 'STEP 1/6: building new web frontend (apps\opsdesk-web) ...'
        if (-not (Get-Command npm -ErrorAction SilentlyContinue)) {
            throw 'npm not found; install Node.js 24+ to build the new web UI, or pass -SkipWebBuild to use /demo.html'
        }
        Push-Location $webDir
        try {
            if (-not (Test-Path -LiteralPath (Join-Path $webDir 'node_modules'))) {
                & npm ci --no-audit --no-fund --prefer-offline
                if ($LASTEXITCODE -ne 0) {
                    throw ("npm ci failed with exit code {0}" -f $LASTEXITCODE)
                }
            }
            & npm run build
            if ($LASTEXITCODE -ne 0) {
                throw ("npm run build failed with exit code {0}" -f $LASTEXITCODE)
            }
        }
        finally {
            Pop-Location
        }
        if (-not (Test-Path -LiteralPath $webIndex)) {
            throw ("built web entry not found: {0}" -f $webIndex)
        }
    }
    else {
        Write-Output 'STEP 1/6: skipped web frontend build (-SkipWebBuild; /app/ may be unavailable, /demo.html remains available)'
    }

    Write-Output 'STEP 2/6: building OpsDesk.Api ...'
    & dotnet build $project -c $Configuration --nologo -v q
    if ($LASTEXITCODE -ne 0) {
        throw ("dotnet build failed with exit code {0}" -f $LASTEXITCODE)
    }
    if (-not (Test-Path -LiteralPath $dll)) {
        throw ("built dll not found: {0}" -f $dll)
    }

    $seedProfile = 'base'
    if ($RichDemo) { $seedProfile = 'rich' }
    Write-Output ('STEP 3/6: starting API on a fresh empty database (EF Core Migrate + seed, profile={0}) ...' -f $seedProfile)
    $env:ConnectionStrings__Default = ('Data Source=' + $dbPath)
    $env:ASPNETCORE_URLS = $base
    # Local demo only: process runs in Production by default (no launchSettings), so explicitly
    # opt in to demo seed accounts and OpenAPI/Scalar; both stay off by default in Production.
    $env:Seed__DemoUsers = 'true'
    $env:Seed__DemoProfile = $seedProfile
    # Local demo only: allow quick switching between the 8 demo accounts (production default stays 5/min).
    $env:Auth__LoginRateLimit__PermitLimit = '100'
    $env:OpenApi__Enabled = 'true'
    # Dev-only random JWT signing key for this demo process (never stored in repo).
    $env:Jwt__SigningKey = ([Guid]::NewGuid().ToString('N') + [Guid]::NewGuid().ToString('N'))
    # Working directory = project dir so ASP.NET Core content root resolves wwwroot\demo.html.
    $projectDir = Split-Path -Parent $project
    $proc = Start-Process -FilePath 'dotnet' -ArgumentList ('"{0}"' -f $dll) -WorkingDirectory $projectDir -PassThru -WindowStyle Hidden

    if (-not (Wait-Health $base 40)) {
        throw 'API did not become healthy within 40 seconds'
    }
    Write-Output ('HEALTH: {0}/health -> Healthy' -f $base)
    Write-Output ('DB: {0}' -f $dbPath)

    Write-Output 'STEP 4/6: checking /demo.html and /app/ ...'
    $page = Invoke-WebRequest -Uri ($base + '/demo.html') -UseBasicParsing -TimeoutSec 10
    if ($page.StatusCode -ne 200) {
        throw ("/demo.html returned HTTP {0}" -f $page.StatusCode)
    }
    Write-Output ('PAGE: {0}/demo.html -> HTTP 200' -f $base)

    $appOk = $false
    try {
        $appPage = Invoke-WebRequest -Uri ($base + '/app/') -UseBasicParsing -TimeoutSec 10
        if ($appPage.StatusCode -eq 200 -and $appPage.Content -match '<div id="root">') {
            $appOk = $true
            Write-Output ('APP: {0}/app/ -> HTTP 200 (root div)' -f $base)
        }
    }
    catch {
        $appOk = $false
    }
    if (-not $appOk) {
        if ($SkipWebBuild) {
            Write-Output 'APP: /app/ unavailable because -SkipWebBuild was passed; legacy /demo.html is still available'
        }
        else {
            throw '/app/ did not return the built web shell (expected HTTP 200 with <div id="root">)'
        }
    }

    if ($RichDemo) {
        Write-Output 'STEP 5/6: verifying multi-role demo dataset via /api/auth/login JWT (rich profile: 24 tickets / 8 accounts) ...'
        $verifyOutput = & powershell -NoProfile -ExecutionPolicy Bypass -File $richVerifyScript -ApiBase $base 2>&1
        $verifyCode = $LASTEXITCODE
        $verifyText = ($verifyOutput | ForEach-Object { $_.ToString() }) -join [Environment]::NewLine
        Write-Output $verifyText
        if ($verifyCode -ne 0) {
            throw ("rich demo multi-role verification failed (exit {0})" -f $verifyCode)
        }
    }
    else {
        Write-Output 'STEP 5/6: PAD <-> API reconciliation via /api/auth/login JWT (expected 1,5,7) ...'
        $verifyOutput = & powershell -NoProfile -ExecutionPolicy Bypass -File $verifyScript -ApiBase $base -CsvPath $csvPath -Username 'admin' -Password 'Admin#123' -Expected '1,5,7' 2>&1
        $verifyCode = $LASTEXITCODE
        $verifyText = ($verifyOutput | ForEach-Object { $_.ToString() }) -join [Environment]::NewLine
        Write-Output $verifyText
        if ($verifyCode -ne 0) {
            throw ("PAD <-> API reconciliation failed (exit {0})" -f $verifyCode)
        }
        Write-Output 'RECONCILE: PASS'
    }

    Write-Output 'STEP 6/6: exporting live tickets via JWT (/api/exports/tickets.csv) ...'
    if ($RichDemo) {
        $exportOutput = & powershell -NoProfile -ExecutionPolicy Bypass -File $exportScript -ApiBase $base -Username 'admin' -Password 'Admin#123' -OutputCsv $exportCsv -ExpectedRows 24 2>&1
    }
    else {
        $exportOutput = & powershell -NoProfile -ExecutionPolicy Bypass -File $exportScript -ApiBase $base -Username 'admin' -Password 'Admin#123' -OutputCsv $exportCsv -ExpectedRows 8 2>&1
    }
    $exportCode = $LASTEXITCODE
    $exportText = ($exportOutput | ForEach-Object { $_.ToString() }) -join [Environment]::NewLine
    Write-Output $exportText
    if ($exportCode -ne 0) {
        throw ("live export failed (exit {0})" -f $exportCode)
    }
    Write-Output 'EXPORT: PASS'
    if ($RichDemo) {
        Write-Output ('SEED_PROFILE: rich (24 tickets / 8 accounts across Facility / Production / Logistics; export has 24 rows)')
        Write-Output 'NOTE: PAD verify-pad-live.ps1 checks the base 8-ticket dataset; rerun without -RichDemo for the PAD walkthrough. PAD desktop flows are always manual GUI steps.'
    }
    else {
        Write-Output ('PAD_NEXT: run TicketDailyReport and HighPriorityOpenTickets_Live in Power Automate Desktop (they read {0}), then run: powershell -ExecutionPolicy Bypass -File scripts\verify-pad-live.ps1' -f $exportCsv)
        Write-Output 'NOTE: PAD desktop flows are manual GUI steps; this script never triggers PAD. Data is deterministic only on a fresh DB/seed.'
    }

    Write-Output ('WEB_APP: {0}/app/' -f $base)
    Write-Output ('WORKBENCH: {0}/demo.html' -f $base)
}
catch {
    Write-Output ('FAIL: ' + $_.Exception.Message)
    $exitCode = 1
}
finally {
    $keep = $KeepRunning -and ($exitCode -eq 0)
    if ($proc) {
        if ($keep) {
            Write-Output ('KEEP: API still running (PID={0}); stop it with: Stop-Process -Id {0}' -f $proc.Id)
        }
        else {
            if (-not $proc.HasExited) {
                Stop-Process -Id $proc.Id -Force -ErrorAction SilentlyContinue
                try { $proc.WaitForExit(5000) | Out-Null } catch { }
            }
            Write-Output ('CLEANUP: API process stopped (PID={0})' -f $proc.Id)
        }
    }
    $env:ConnectionStrings__Default = $oldConn
    $env:ASPNETCORE_URLS = $oldUrls
    $env:Jwt__SigningKey = $oldJwtKey
    $env:Seed__DemoUsers = $oldSeedDemoUsers
    $env:Seed__DemoProfile = $oldSeedDemoProfile
    $env:Auth__LoginRateLimit__PermitLimit = $oldLoginRateLimit
    $env:OpenApi__Enabled = $oldOpenApiEnabled
}

exit $exitCode
