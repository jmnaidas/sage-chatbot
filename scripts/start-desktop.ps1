$ErrorActionPreference = 'Stop'
$projectRoot = Split-Path $PSScriptRoot -Parent
$desktopExe = Join-Path $projectRoot 'src\Sage.Desktop\bin\Debug\net10.0-windows\Sage.Desktop.exe'
if (!(Test-Path $desktopExe)) { throw 'Build Sage.Desktop first. See docs/setup.md.' }
$health = Invoke-RestMethod 'https://localhost:7243/api/health' -TimeoutSec 5
if ($health.service -ne 'sage-m1a' -or !$health.assetsReady) { throw 'The expected Sage API and exported assets are not ready.' }
$ownedDesktop = Start-Process -FilePath $desktopExe -PassThru
Write-Host "Launched Sage PID $($ownedDesktop.Id). A second launch restores the existing instance. Use tray Exit to stop Sage; the API is managed separately."
