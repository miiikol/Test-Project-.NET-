[CmdletBinding()]
param(
    [switch]$SkipPlayground,
    [switch]$NoBrowser
)

$ErrorActionPreference = 'Stop'

$scriptDir = $PSScriptRoot
$repo = Split-Path -Parent $scriptDir

if (-not (Test-Path (Join-Path $repo 'src\Maintenance.Api\Maintenance.Api.csproj'))) {
    throw "Place this script at <repo>\scripts\start-demo.ps1. Repo not found at: $repo"
}

function Test-PortListening([int]$port) {
    $client = New-Object System.Net.Sockets.TcpClient
    try {
        $client.Connect('127.0.0.1', $port)
        return $true
    }
    catch {
        return $false
    }
    finally {
        $client.Dispose()
    }
}

function Wait-Http([string]$url, [int]$timeoutSeconds = 90) {
    $deadline = (Get-Date).AddSeconds($timeoutSeconds)
    while ((Get-Date) -lt $deadline) {
        try {
            $response = Invoke-WebRequest -UseBasicParsing -Uri $url -TimeoutSec 3
            if ($response.StatusCode -ge 200 -and $response.StatusCode -lt 500) {
                return $true
            }
        }
        catch {
            Start-Sleep -Seconds 2
        }
    }
    return $false
}

function Start-AppWindow([string]$title, [string]$command) {
    $arguments = @(
        '-NoLogo',
        '-NoExit',
        '-Command',
        "`$Host.UI.RawUI.WindowTitle='$title'; $command"
    )
    Start-Process -FilePath 'powershell.exe' -ArgumentList $arguments -WorkingDirectory $repo -WindowStyle Normal | Out-Null
}

function Start-CmdWindow([string]$title, [string]$command, [string]$workingDirectory) {
    $arguments = @('/k', "title $title && cd /d `"$workingDirectory`" && $command")
    Start-Process -FilePath 'cmd.exe' -ArgumentList $arguments -WorkingDirectory $workingDirectory -WindowStyle Normal | Out-Null
}

Write-Host '=== Maintenance demo launcher ===' -ForegroundColor Cyan
Write-Host "Repo: $repo"

$ports = @(18080, 5173, 3978)
foreach ($port in $ports) {
    if (Test-PortListening $port) {
        Write-Warning "Port $port is already in use. Close the old demo window/process first, or reuse the running instance."
    }
}

$secrets = & dotnet user-secrets list --project (Join-Path $repo 'src\Maintenance.Api\Maintenance.Api.csproj') 2>$null | Out-String
if ($secrets -notmatch 'Jwt:SigningKey') {
    Write-Warning 'Jwt:SigningKey was not found in User Secrets. The API may fail to start.'
    Write-Warning 'Run: dotnet user-secrets set "Jwt:SigningKey" "<random 32+ chars>" --project src\Maintenance.Api'
}

Write-Host '1/4 Starting Maintenance API on http://localhost:18080 ...'
Start-AppWindow 'Maintenance API (18080)' "Set-Location -LiteralPath '$repo'; dotnet run --project src\Maintenance.Api --launch-profile http"

Write-Host '2/4 Starting Teams Tab on http://localhost:5173 ...'
Start-CmdWindow 'Teams Tab (5173)' 'npm run dev' (Join-Path $repo 'teams-app\tab')

Write-Host '3/4 Starting Ticket Bot on http://localhost:3978 ...'
Start-AppWindow 'Ticket Bot (3978)' "Set-Location -LiteralPath '$repo'; dotnet run --project tools\TicketBot --launch-profile http"

if (-not $SkipPlayground) {
    Write-Host '4/4 Starting Microsoft 365 Agents Playground on http://127.0.0.1:56150 ...'
    Start-CmdWindow 'Agents Playground (56150)' 'agentsplayground start -e http://localhost:3978/api/messages -p 56150' $repo
}

Write-Host 'Waiting for API / Bot / Tab to become ready (up to 90s) ...'
$apiReady = Wait-Http 'http://localhost:18080/health' 90
$botReady = Wait-Http 'http://localhost:3978/health' 90
$tabReady = Wait-Http 'http://localhost:5173' 90
$playgroundReady = $SkipPlayground -or (Test-PortListening 56150)

Write-Host ''
Write-Host '=== Demo status ===' -ForegroundColor Cyan
Write-Host ("API       : {0}  http://localhost:18080" -f ($(if ($apiReady) { 'READY' } else { 'NOT READY' })))
Write-Host ("Tab       : {0}  http://localhost:5173" -f ($(if ($tabReady) { 'READY' } else { 'NOT READY' })))
Write-Host ("Bot       : {0}  http://localhost:3978" -f ($(if ($botReady) { 'READY' } else { 'NOT READY' })))
Write-Host ("Playground: {0}  http://127.0.0.1:56150" -f ($(if ($playgroundReady) { 'READY' } else { 'NOT READY' })))
Write-Host ''
Write-Host 'Demo accounts: employee / Employee#123 ; admin / Admin#123'
Write-Host 'Close the four console windows to stop the demo.' -ForegroundColor Yellow

if (-not $NoBrowser) {
    Start-Process 'http://localhost:5173' | Out-Null
    if (-not $SkipPlayground) {
        Start-Sleep -Seconds 2
        Start-Process 'http://127.0.0.1:56150' | Out-Null
    }
}
