param(
    [int]$Port = 18092,
    [switch]$SkipWebBuild,
    [switch]$SkipApiBuild,
    [string]$ScreenshotDir = ''
)

# One-command OpsDesk Web E2E (ASCII-only for Windows PowerShell 5.1):
#   1. build the React/Fluent frontend (apps\opsdesk-web -> src\OpsDesk.Api\wwwroot\app)
#   2. build OpsDesk.Api (Release)
#   3. start API on a fresh temp SQLite database (Production + explicit Seed__DemoUsers=true/OpenApi__Enabled=true)
#   4. run Playwright E2E (e2e\opsdesk-web.e2e.mjs) against /app/ using local Edge (msedge)
#   5. stop API even on failure; temp database stays under %TEMP%
# Requires: .NET 10 SDK, Node 24 / npm, Microsoft Edge installed (Playwright uses channel=msedge, channel dir is not bundled).
# CI does not run this script (E2E is local evidence; CI runs build + Docker smoke).

$ErrorActionPreference = 'Stop'

$repoRoot = Split-Path -Parent $PSScriptRoot
$webDir = Join-Path $repoRoot 'apps\opsdesk-web'
$projectDir = Join-Path $repoRoot 'src\OpsDesk.Api'
$project = Join-Path $projectDir 'OpsDesk.Api.csproj'
$dll = Join-Path $projectDir 'bin\Release\net10.0\OpsDesk.Api.dll'
$base = ('http://127.0.0.1:{0}' -f $Port)
$dbPath = Join-Path $env:TEMP ('opsdesk-web-e2e-{0}.db' -f ([Guid]::NewGuid().ToString('N')))
$proc = $null
$exitCode = 0
$oldConn = $env:ConnectionStrings__Default
$oldUrls = $env:ASPNETCORE_URLS
$oldJwtKey = $env:Jwt__SigningKey
$oldSeedDemoUsers = $env:Seed__DemoUsers
$oldOpenApiEnabled = $env:OpenApi__Enabled
$oldWebUrl = $env:OPSDESK_WEB_URL
$oldShotDir = $env:E2E_SCREENSHOT_DIR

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
        Write-Output 'STEP 1/5: building frontend (apps\opsdesk-web) ...'
        Push-Location $webDir
        try {
            if (-not (Test-Path -LiteralPath (Join-Path $webDir 'node_modules'))) {
                & npm ci --no-audit --no-fund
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
    }

    if (-not $SkipApiBuild) {
        Write-Output 'STEP 2/5: building OpsDesk.Api (Release) ...'
        & dotnet build $project -c Release --nologo -v q
        if ($LASTEXITCODE -ne 0) {
            throw ("dotnet build failed with exit code {0}" -f $LASTEXITCODE)
        }
    }

    if (-not (Test-Path -LiteralPath $dll)) {
        throw ("built dll not found: {0}" -f $dll)
    }

    Write-Output 'STEP 3/5: starting API on a fresh database (Production + explicit local demo switches) ...'
    $env:ConnectionStrings__Default = ('Data Source=' + $dbPath)
    $env:ASPNETCORE_URLS = $base
    $env:Seed__DemoUsers = 'true'
    $env:OpenApi__Enabled = 'true'
    $env:Jwt__SigningKey = ([Guid]::NewGuid().ToString('N') + [Guid]::NewGuid().ToString('N'))
    $proc = Start-Process -FilePath 'dotnet' -ArgumentList ('"{0}"' -f $dll) -WorkingDirectory $projectDir -PassThru -WindowStyle Hidden

    if (-not (Wait-Health $base 40)) {
        throw 'API did not become healthy within 40 seconds'
    }
    Write-Output ('HEALTH: {0}/health -> Healthy' -f $base)
    Write-Output ('DB: {0}' -f $dbPath)

    Write-Output 'STEP 4/5: running Playwright E2E against /app/ ...'
    $env:OPSDESK_WEB_URL = ($base + '/app/')
    if ($ScreenshotDir) {
        $env:E2E_SCREENSHOT_DIR = $ScreenshotDir
    }
    else {
        Remove-Item Env:E2E_SCREENSHOT_DIR -ErrorAction SilentlyContinue
    }
    Push-Location $webDir
    try {
        & node 'e2e\opsdesk-web.e2e.mjs'
        if ($LASTEXITCODE -ne 0) {
            throw ("E2E failed with exit code {0}" -f $LASTEXITCODE)
        }
    }
    finally {
        Pop-Location
    }

    Write-Output 'STEP 5/5: done (WEB_E2E: PASS)'
}
catch {
    $exitCode = 1
    Write-Output ('FAIL: ' + $_.Exception.Message)
}
finally {
    if ($proc -and -not $proc.HasExited) {
        try {
            Stop-Process -Id $proc.Id -Force -ErrorAction SilentlyContinue
            Write-Output ('CLEANUP: API process stopped (PID={0})' -f $proc.Id)
        }
        catch {
            Write-Output ('CLEANUP: failed to stop API process: ' + $_.Exception.Message)
        }
    }
    if ($null -eq $oldConn) { Remove-Item Env:ConnectionStrings__Default -ErrorAction SilentlyContinue } else { $env:ConnectionStrings__Default = $oldConn }
    if ($null -eq $oldUrls) { Remove-Item Env:ASPNETCORE_URLS -ErrorAction SilentlyContinue } else { $env:ASPNETCORE_URLS = $oldUrls }
    if ($null -eq $oldJwtKey) { Remove-Item Env:Jwt__SigningKey -ErrorAction SilentlyContinue } else { $env:Jwt__SigningKey = $oldJwtKey }
    if ($null -eq $oldSeedDemoUsers) { Remove-Item Env:Seed__DemoUsers -ErrorAction SilentlyContinue } else { $env:Seed__DemoUsers = $oldSeedDemoUsers }
    if ($null -eq $oldOpenApiEnabled) { Remove-Item Env:OpenApi__Enabled -ErrorAction SilentlyContinue } else { $env:OpenApi__Enabled = $oldOpenApiEnabled }
    if ($null -eq $oldWebUrl) { Remove-Item Env:OPSDESK_WEB_URL -ErrorAction SilentlyContinue } else { $env:OPSDESK_WEB_URL = $oldWebUrl }
    if ($null -eq $oldShotDir) { Remove-Item Env:E2E_SCREENSHOT_DIR -ErrorAction SilentlyContinue } else { $env:E2E_SCREENSHOT_DIR = $oldShotDir }
}

if ($exitCode -ne 0) {
    exit $exitCode
}
Write-Output 'WEB_E2E_SCRIPT: PASS'
