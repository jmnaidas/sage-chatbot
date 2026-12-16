param([ValidateSet('ollama','deterministic')][string]$ExpectedProvider, [switch]$CheckOnly)
$ErrorActionPreference = 'Stop'
$projectRoot = Split-Path $PSScriptRoot -Parent
$desktopExe = Join-Path $projectRoot 'src\Sage.Desktop\bin\Debug\net10.0-windows\Sage.Desktop.exe'
if (!(Test-Path $desktopExe)) { throw 'Build Sage.Desktop first. See docs/setup.md.' }
$response = Invoke-WebRequest -UseBasicParsing 'https://localhost:7243/api/health' -TimeoutSec 5 -MaximumRedirection 0
if ($response.StatusCode -ne 200) { throw 'Unexpected health status.' }
$health = $response.Content | ConvertFrom-Json
if ($health -is [array] -or $health.service -isnot [string] -or $health.databaseReady -isnot [bool] -or !$health.databaseReady -or $health.service -cne 'sage-m1c' -or $health.assetsReady -isnot [bool] -or !$health.assetsReady -or $health.simulated -isnot [bool]) { throw 'The expected M1C Sage API, database, exported assets and provider status are not ready.' }
if ($ExpectedProvider -and $health.simulated -ne ($ExpectedProvider -eq 'deterministic')) { throw 'The running API provider mode does not match ExpectedProvider. Check the API terminal configuration.' }
if ($CheckOnly) { return }
$ownedDesktop = Start-Process -FilePath $desktopExe -PassThru
Write-Host "Launched Sage PID $($ownedDesktop.Id). A second launch restores the existing instance. Use tray Exit to stop Sage; the API is managed separately."
