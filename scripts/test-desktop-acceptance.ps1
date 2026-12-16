param([ValidateSet('all','security','monitors','ai')][string]$RunPhase = 'all',[Parameter(Mandatory)][ValidatePattern('^test[a-f0-9]{12}$')][string]$Target)
$ErrorActionPreference = 'Stop'
$projectRoot = Split-Path $PSScriptRoot -Parent
if (Get-Process Sage.Desktop -ErrorAction SilentlyContinue) { throw 'Exit the owner desktop before this isolated probe.' }
if (Get-NetTCPConnection -LocalPort 7243 -State Listen -ErrorAction SilentlyContinue) { throw 'Stop the owner API before this isolated probe.' }
$probe = Join-Path $projectRoot 'tests\Sage.DesktopAcceptance\bin\Debug\net10.0-windows\Sage.DesktopAcceptance.dll'
$api = Join-Path $projectRoot 'src\Sage.Api\bin\Debug\net10.0\Sage.Api.dll'
if (!(Test-Path $probe) -or !(Test-Path $api)) { throw 'Build the acceptance project, API and frontend first.' }
$runDirectory = Join-Path $projectRoot ('.local\Sage-Acceptance-' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $runDirectory | Out-Null
. "$PSScriptRoot/db-common.ps1"
Initialize-Target $Target
Assert-Deployment
if(!$running -or !$publishing){throw 'Start the disposable deployment first'}
$apiProcess = $null
try {
    $apiProcess = Start-Process (Get-Command dotnet).Source -ArgumentList ('"' + $api + '" --fixture ' + $Target) -WorkingDirectory (Join-Path $projectRoot 'src\Sage.Api') -WindowStyle Hidden -PassThru -RedirectStandardOutput (Join-Path $runDirectory 'api.log') -RedirectStandardError (Join-Path $runDirectory 'api.error.log')
    $env:Sage__OwnerPassword=Read-Login synthetic
    $ready = $false
    for ($attempt=0; $attempt -lt 30; $attempt++) {
        try { if ((Invoke-WebRequest 'https://localhost:7243/api/health' -TimeoutSec 2).StatusCode -eq 200) { $ready=$true; break } }
        catch { Start-Sleep -Milliseconds 500 }
    }
    if (!$ready) { throw 'Isolated API failed readiness; TLS validation was not bypassed.' }
    $phases = if ($RunPhase -ne 'all') { @($RunPhase) } else { @('save','restore','corrupt','offscreen','monitors','security') }
    foreach ($phase in $phases) {
        if ($phase -eq 'corrupt') { Set-Content -LiteralPath (Join-Path $runDirectory 'windows.json') -Value '{"Windows":null}' }
        if ($phase -eq 'offscreen') { Set-Content -LiteralPath (Join-Path $runDirectory 'windows.json') -Value '{"Windows":{"Widget":{"X":-99999,"Y":99999,"Width":56,"Height":56}}}' }
        & dotnet $probe $runDirectory $phase
        if ($LASTEXITCODE -ne 0) { throw "Acceptance phase failed: $phase. Evidence: $runDirectory" }
    }
    Write-Host "Acceptance evidence: $runDirectory"
} finally {
    if ($apiProcess -and !$apiProcess.HasExited) { Stop-Process -Id $apiProcess.Id }
    Remove-Item Env:Sage__OwnerPassword -ErrorAction SilentlyContinue
}
