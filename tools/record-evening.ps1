<#
.SYNOPSIS
  Records the game's telemetry for a whole evening, in one-minute pieces,
  for checking the MFD against real flying afterwards (1.2.141).

.DESCRIPTION
  Each piece is the CLI's --telemetry 60 --out, kept as
  <folder>\<yyyyMMdd-HHmmss>.bin, so a game that closes or restarts costs one
  piece rather than the evening - the way the 2026-11-29 evening was kept
  (docs/telemetry.md). A piece in which the game sent nothing is deleted.
  Stop it with Ctrl+C. The pieces carry the aUEC balance: they are for this
  machine and the person checking the MFD, not for a repository.

  Read a piece back with:
    dotnet run --project src\Quantumwake.Cli -c Release -- --telemetry-replay <piece>.bin

.EXAMPLE
  pwsh -File tools\record-evening.ps1
  pwsh -File tools\record-evening.ps1 -Folder D:\recordings\2026-12-13
#>
param(
  [string]$Folder = (Join-Path $env:USERPROFILE ("Documents\Quantum Wake recordings\" + (Get-Date -Format 'yyyy-MM-dd'))),
  [int]$Seconds = 60,
  [string]$Endpoint
)

$ErrorActionPreference = 'Stop'
$repo = Split-Path $PSScriptRoot -Parent
$cli = Join-Path $repo 'src\Quantumwake.Cli\bin\Release\net10.0\Quantumwake.Cli.exe'
if (-not (Test-Path $cli)) {
  Write-Host 'Building the CLI once...'
  dotnet build (Join-Path $repo 'src\Quantumwake.Cli') -c Release | Out-Null
}
New-Item -ItemType Directory -Force $Folder | Out-Null
Write-Host "Recording $Seconds s pieces into $Folder. Ctrl+C to stop."

$kept = 0
while ($true) {
  $piece = Join-Path $Folder ((Get-Date -Format 'yyyyMMdd-HHmmss') + '.bin')
  $arguments = @('--telemetry', $Seconds, '--out', $piece)
  if ($Endpoint) { $arguments += @('--endpoint', $Endpoint) }
  & $cli @arguments *> $null
  if ((Test-Path $piece) -and (Get-Item $piece).Length -gt 0) {
    $kept++
    Write-Host ("{0:HH:mm:ss}  piece {1}: {2:N0} KB" -f (Get-Date), $kept, ((Get-Item $piece).Length / 1KB))
  } else {
    # The game not running, or in the menu: nothing to keep, and a short
    # wait so a closed game is not asked sixty times a minute.
    if (Test-Path $piece) { Remove-Item $piece }
    Start-Sleep -Seconds 5
  }
}
