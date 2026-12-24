param(
    [int]$Port = 18090,
    [switch]$Fresh,
    [switch]$SkipWebBuild,
    [switch]$NoBrowser,
    [switch]$RichDemo,
    [string]$DataDir = '',
    [string]$Configuration = 'Release'
)

# One-click OpsDesk launcher:
#   - builds the React/Fluent web UI (unless -SkipWebBuild / npm missing)
#   - builds OpsDesk.Api
#   - starts the API in a separate PowerShell window (visible logs; close it to stop)
#   - waits for /health, opens /app/ (or /demo.html fallback) in the default browser
# Data:
#   default DB = %LOCALAPPDATA%\OpsDesk\opsdesk.db (persistent between starts)
#   -Fresh    = delete that DB first (fresh seed: base profile = 8 accounts + 8 tickets; ideal for demos)
#   -RichDemo = use Seed__DemoProfile=rich (adds #9-#24 = 24 tickets across 3 departments)
# Local-only flags Seed__DemoUsers=true / OpenApi__Enabled=true are set for this process only.
# ASCII-only on purpose: works with Windows PowerShell 5.1.

$ErrorActionPreference = 'Stop'

$repoRoot = Split-Path -Parent $PSScriptRoot
$webDir = Join-Path $repoRoot 'apps\opsdesk-web'
$webIndex = Join-Path $repoRoot 'src\OpsDesk.Api\wwwroot\app\index.html'
$project = Join-Path $repoRoot 'src\OpsDesk.Api\OpsDesk.Api.csproj'
$projectDir = Join-Path $repoRoot 'src\OpsDesk.Api'
$dll = Join-Path $projectDir ("bin\{0}\net10.0\OpsDesk.Api.dll" -f $Configuration)
$base = ('http://127.0.0.1:{0}' -f $Port)

if ([string]::IsNullOrWhiteSpace($DataDir)) {
    $DataDir = Join-Path $env:LOCALAPPDATA 'OpsDesk'
}
$DataDir = [System.IO.Path]::GetFullPath($DataDir)
New-Item -ItemType Directory -Force -Path $DataDir | Out-Null
$dbPath = Join-Path $DataDir 'opsdesk.db'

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

Write-Host '=== OpsDesk one-click launcher ===' -ForegroundColor Cyan
Write-Host ('Repo: {0}' -f $repoRoot)

try {
    if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
        throw '.NET 10 SDK was not found on PATH.'
    }
    if (Test-PortInUse $Port) {
        throw ("Port {0} is already in use. Close the running OpsDesk/API or pass -Port <other>." -f $Port)
    }

    if (-not $SkipWebBuild) {
        $npm = Get-Command npm -ErrorAction SilentlyContinue
        if ($npm) {
            Write-Host 'Building web UI (apps\opsdesk-web) ...'
            Push-Location $webDir
            try {
                if (-not (Test-Path -LiteralPath (Join-Path $webDir 'node_modules'))) {
                    Write-Host 'Installing npm dependencies (first run only) ...'
                    & npm ci
                    if ($LASTEXITCODE -ne 0) { throw ('npm ci failed with exit code {0}' -f $LASTEXITCODE) }
                }
                & npm run build
                if ($LASTEXITCODE -ne 0) { throw ('npm run build failed with exit code {0}' -f $LASTEXITCODE) }
            }
            finally {
                Pop-Location
            }
        }
        else {
            Write-Host 'WARN: npm was not found; the new /app/ UI cannot be built. Falling back to /demo.html.' -ForegroundColor Yellow
        }
    }

    $hasWeb = Test-Path -LiteralPath $webIndex
    $uiPath = if ($hasWeb) { '/app/' } else { '/demo.html' }
    $uiUrl = $base + $uiPath

    if ($Fresh) {
        Remove-Item -LiteralPath $dbPath, ($dbPath + '-shm'), ($dbPath + '-wal') -ErrorAction SilentlyContinue
        Write-Host 'Fresh demo data requested: local OpsDesk DB was reset.'
    }

    Write-Host 'Building OpsDesk.Api ...'
    & dotnet build $project -c $Configuration --nologo -v q
    if ($LASTEXITCODE -ne 0) { throw ('dotnet build failed with exit code {0}' -f $LASTEXITCODE) }
    if (-not (Test-Path -LiteralPath $dll)) { throw ('built API not found: {0}' -f $dll) }

    # Local demo environment (inherited by the new API window).
    $env:ASPNETCORE_ENVIRONMENT = 'Production'
    $env:ASPNETCORE_URLS = $base
    $env:ConnectionStrings__Default = ('Data Source=' + $dbPath)
    $env:Seed__DemoUsers = 'true'
    if ($RichDemo) { $env:Seed__DemoProfile = 'rich' } else { $env:Seed__DemoProfile = 'base' }
    # Local demo only: allow quick switching between the 8 demo accounts (production default stays 5/min).
    $env:Auth__LoginRateLimit__PermitLimit = '100'
    $env:OpenApi__Enabled = 'true'
    if ([string]::IsNullOrWhiteSpace($env:Jwt__SigningKey) -or $env:Jwt__SigningKey.Length -lt 32) {
        # Ephemeral dev key: never written to repo. Restarting invalidates old tokens (login again).
        $env:Jwt__SigningKey = ([Guid]::NewGuid().ToString('N') + [Guid]::NewGuid().ToString('N'))
    }

    $windowTitle = 'OpsDesk API - close this window to stop'
    $apiCommand = "`$Host.UI.RawUI.WindowTitle = '$windowTitle'; & dotnet '$dll'"
    $apiProc = Start-Process -FilePath 'powershell.exe' -ArgumentList @('-NoLogo', '-NoExit', '-Command', $apiCommand) -WorkingDirectory $projectDir -PassThru
    Write-Host ('API window started (PID={0}); waiting for /health ...' -f $apiProc.Id)

    if (-not (Wait-Health $base 60)) {
        throw 'API did not become healthy within 60 seconds. See the "OpsDesk API" window for the startup error.'
    }
    Write-Host ('HEALTH: {0}/health -> Healthy' -f $base)
    Write-Host ('UI: {0}' -f $uiUrl)
    Write-Host ('DATA: {0}' -f $dbPath)
    if ($RichDemo) {
        Write-Host 'DEMO PROFILE: rich (24 tickets: 8 base + 16 across Facility / Production / Logistics)'
    }
    else {
        Write-Host 'DEMO PROFILE: base (8 tickets; add -RichDemo for 24 tickets across 3 departments)'
    }
    Write-Host 'DEMO ACCOUNTS (local demo only, 8 accounts; click to fill on the login page):'
    Write-Host '  admin / Admin#123, admin2 / Admin2#123, engineer / Engineer#123, engineer2 / Engineer2#123,'
    Write-Host '  engineer3 / Engineer3#123, employee / Employee#123, employee2 / Employee2#123, employee3 / Employee3#123'
    Write-Host 'PAD live loop: use scripts\run-local-demo.ps1 (it exports exports\opsdesk-tickets.csv and validates) - PAD flows are manual.'
    if (-not $NoBrowser) {
        Start-Process $uiUrl | Out-Null
        Write-Host 'Browser opened. Keep the "OpsDesk API" window open; close it to stop the server.'
    }
    else {
        Write-Host 'Browser not opened (-NoBrowser). Open the UI URL above manually.'
    }
    Write-Host 'To stop: close the "OpsDesk API" window (or Ctrl+C there).'
    exit 0
}
catch {
    Write-Host ('FAIL: ' + $_.Exception.Message) -ForegroundColor Red
    Write-Host 'If the API window opened, close it. If the port is busy, stop the old process or use -Port <other>.'
    exit 1
}
