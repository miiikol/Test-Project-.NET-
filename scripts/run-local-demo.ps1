param(
    [int]$Port = 18090,
    [string]$Configuration = 'Release',
    [switch]$KeepRunning
)

# One-command local demo (ASCII-only for Windows PowerShell 5.1):
#   1. build the prototype
#   2. start the API on a fresh empty SQLite database (EF Core Migrate + seed)
#   3. wait for /health
#   4. verify /demo.html and run PAD <-> API reconciliation (expected 1,5,7)
#   5. print workbench URL; stop the API on exit unless -KeepRunning is passed

$ErrorActionPreference = 'Stop'

$repoRoot = Split-Path -Parent $PSScriptRoot
$project = Join-Path $repoRoot 'src\DataversePrototype\DataversePrototype.csproj'
$dll = Join-Path $repoRoot ("src\DataversePrototype\bin\{0}\net10.0\DataversePrototype.dll" -f $Configuration)
$verifyScript = Join-Path $repoRoot 'scripts\verify-pad-high-open.ps1'
$csvPath = Join-Path $repoRoot 'high-priority-open-2026-12-13.csv'
$base = ('http://127.0.0.1:{0}' -f $Port)
$dbPath = Join-Path $env:TEMP ('dataverse-demo-{0}.db' -f ([Guid]::NewGuid().ToString('N')))
$proc = $null
$exitCode = 0
$oldConn = $env:ConnectionStrings__Default
$oldUrls = $env:ASPNETCORE_URLS
$oldJwtKey = $env:Jwt__SigningKey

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

    Write-Output 'STEP 1/4: building DataversePrototype ...'
    & dotnet build $project -c $Configuration --nologo -v q
    if ($LASTEXITCODE -ne 0) {
        throw ("dotnet build failed with exit code {0}" -f $LASTEXITCODE)
    }
    if (-not (Test-Path -LiteralPath $dll)) {
        throw ("built dll not found: {0}" -f $dll)
    }

    Write-Output 'STEP 2/4: starting API on a fresh empty database (EF Core Migrate + seed) ...'
    $env:ConnectionStrings__Default = ('Data Source=' + $dbPath)
    $env:ASPNETCORE_URLS = $base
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

    Write-Output 'STEP 3/4: checking /demo.html ...'
    $page = Invoke-WebRequest -Uri ($base + '/demo.html') -UseBasicParsing -TimeoutSec 10
    if ($page.StatusCode -ne 200) {
        throw ("/demo.html returned HTTP {0}" -f $page.StatusCode)
    }
    Write-Output ('PAGE: {0}/demo.html -> HTTP 200' -f $base)

    Write-Output 'STEP 4/4: PAD <-> API reconciliation via /api/auth/login JWT (expected 1,5,7) ...'
    $verifyOutput = & powershell -NoProfile -ExecutionPolicy Bypass -File $verifyScript -ApiBase $base -CsvPath $csvPath -Username 'admin' -Password 'Admin#123' -Expected '1,5,7' 2>&1
    $verifyCode = $LASTEXITCODE
    $verifyText = ($verifyOutput | ForEach-Object { $_.ToString() }) -join [Environment]::NewLine
    Write-Output $verifyText
    if ($verifyCode -ne 0) {
        throw ("PAD <-> API reconciliation failed (exit {0})" -f $verifyCode)
    }
    Write-Output 'RECONCILE: PASS'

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
}

exit $exitCode
