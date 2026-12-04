<#
.SYNOPSIS
    Builds and opens the test bench: the app against a pretend game.

.DESCRIPTION
    Starts a sandboxed copy of Quantum Wake on http://127.0.0.1:31338 reading a
    fake install, a stand-in for the game's telemetry stream, and a page on
    http://127.0.0.1:31339 that drives both: hold the gear up, light the
    missile warning, quantum jump to Area18, play a contract story into
    Game.log - and watch the app follow, with Star Citizen closed.

    Nothing of yours is written to. The bench lives in %TEMP%\QuantumwakeBench
    with its own data folder; your installed game is only read, for real ship
    and item names and for your key bindings. The app you normally run on 31337
    is left alone - this script never stops it.

    Ctrl+C in this window stops the bench and its app.

.PARAMETER Fresh
    Start over: a new fake install and an empty data folder.

.PARAMETER MyData
    Copy your data folder (jobs, settings, caches) into the new bench. Needs
    -Fresh unless the bench has never run.

.PARAMETER MyMfd
    Copy your MFD panels, overlay place and voice settings into the bench on
    every start, so the pretend evening shows on your own MFD screens.

.PARAMETER NoBuild
    Skip the build, for a second start of the same code.

.EXAMPLE
    .\bench.ps1
    .\bench.ps1 -Fresh -MyData
    .\bench.ps1 -- --story hauling-run --backups 0
#>
[CmdletBinding()]
param(
    [switch]$Fresh,
    [switch]$MyData,
    [switch]$MyMfd,
    [switch]$NoBuild,
    [int]$BenchPort = 31339,
    [Parameter(ValueFromRemainingArguments)]
    [string[]]$More
)

$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
$page = "http://127.0.0.1:$BenchPort/"

# Already up: open it rather than building over a running copy's files.
try {
    Invoke-RestMethod "$($page)status" -TimeoutSec 1 | Out-Null
    Write-Host "The bench is already running - opening $page" -ForegroundColor Yellow
    Write-Host 'To rebuild, stop it first (Ctrl+C in its window).' -ForegroundColor DarkGray
    Start-Process $page
    return
} catch { }

# A bench closed hard leaves its app running from the build folder, and the
# build then fails on a locked file. Stop that one only - recorded by pid and
# start time in bench.json - never a Quantumwake.Server that is the pilot's.
$state = Join-Path $env:TEMP 'QuantumwakeBench\bench.json'
if (Test-Path $state) {
    $saved = Get-Content $state -Raw | ConvertFrom-Json
    if ($saved.AppPid) {
        $orphan = Get-Process -Id $saved.AppPid -ErrorAction SilentlyContinue
        if ($orphan -and $orphan.ProcessName -eq 'Quantumwake.Server' -and
            [math]::Abs(($orphan.StartTime.ToUniversalTime() - ([datetime]$saved.AppStarted).ToUniversalTime()).TotalSeconds) -lt 2) {
            Write-Host "Stopping the app an earlier bench left running (pid $($saved.AppPid))…" -ForegroundColor Yellow
            $orphan | Stop-Process -Force
            Start-Sleep -Milliseconds 700
        }
    }
}

if (-not $NoBuild) {
    Write-Host 'Building the app and the bench…' -ForegroundColor Cyan
    # The two projects, not the solution: the desktop shell may be running from
    # its own build folder, and building it would fail on its locked files.
    foreach ($project in 'src\Quantumwake.Server', 'src\Quantumwake.LogSim') {
        $build = dotnet build $project -c Release -v q --nologo 2>&1
        if ($LASTEXITCODE -ne 0) {
            $build | Select-String -Pattern 'error|MSB\d' | Select-Object -First 10 |
                ForEach-Object { Write-Host "  $_" -ForegroundColor DarkGray }
            throw "Build failed: $project"
        }
    }
}

$benchArgs = @('--bench', '--bench-port', "$BenchPort")
if ($Fresh)  { $benchArgs += '--fresh' }
if ($MyData) { $benchArgs += '--my-data' }
if ($MyMfd)  { $benchArgs += '--my-mfd' }
if ($More)   { $benchArgs += $More | Where-Object { $_ -ne '--' } }

# Open the page once it answers, from a background job, so this window can
# stay in the foreground running the bench and Ctrl+C stops it.
Start-Job -ArgumentList $page {
    param($url)
    for ($i = 0; $i -lt 120; $i++) {
        try { Invoke-RestMethod "$($url)status" -TimeoutSec 1 | Out-Null; Start-Process $url; return } catch { Start-Sleep -Milliseconds 500 }
    }
} | Out-Null

& 'src\Quantumwake.LogSim\bin\Release\net10.0\Quantumwake.LogSim.exe' @benchArgs
