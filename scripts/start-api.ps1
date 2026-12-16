$ErrorActionPreference = 'Stop'
$projectRoot = Split-Path $PSScriptRoot -Parent
$apiDirectory = Join-Path $projectRoot 'src\Sage.Api'
$apiDll = Join-Path $apiDirectory 'bin\Debug\net10.0\Sage.Api.dll'
$dotnet = (Get-Command dotnet -ErrorAction Stop).Source
if (!(Test-Path $apiDll) -or !(Test-Path (Join-Path $projectRoot 'src\sage-web\out\index.html'))) { throw 'Build the API and static frontend first. See docs/setup.md.' }
if (Get-NetTCPConnection -LocalPort 7243 -State Listen -ErrorAction SilentlyContinue) { throw 'Port 7243 is already in use. No process was started or stopped. Verify the existing service.' }
& $dotnet dev-certs https --check --trust
if ($LASTEXITCODE -ne 0) { throw 'A trusted localhost certificate is required. This script does not create or trust certificates.' }
& "$PSScriptRoot/start-db.ps1"
& $dotnet "$projectRoot/tools/Sage.Migrate/bin/Debug/net10.0/Sage.Migrate.dll" dev --probe
if($LASTEXITCODE){throw 'Storage is not ready. Review the migration state before starting Sage.'}
Write-Host 'Starting https://localhost:7243. Ctrl+C stops the API.'
Push-Location $apiDirectory
try { & $dotnet $apiDll } finally { Pop-Location }
