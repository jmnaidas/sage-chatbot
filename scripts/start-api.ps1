$ErrorActionPreference = 'Stop'
$projectRoot = Split-Path $PSScriptRoot -Parent
$apiDirectory = Join-Path $projectRoot 'src\Sage.Api'
$apiDll = Join-Path $apiDirectory 'bin\Debug\net10.0\Sage.Api.dll'
$dotnet = (Get-Command dotnet -ErrorAction Stop).Source
if (!(Test-Path $apiDll) -or !(Test-Path (Join-Path $projectRoot 'src\sage-web\out\index.html'))) { throw 'Build the API and static frontend first. See docs/setup.md.' }
if (Get-NetTCPConnection -LocalPort 7243 -State Listen -ErrorAction SilentlyContinue) { throw 'Port 7243 is already in use. No process was started or stopped. Verify the existing service.' }
& $dotnet dev-certs https --check --trust
if ($LASTEXITCODE -ne 0) { throw 'A trusted localhost certificate is required. This script does not create or trust certificates.' }
while ($true) {
    $ownerPassword = Read-Host 'Create owner password (12–256 characters, upper/lowercase, digit, symbol; empty cancels)' -AsSecureString
    if ($ownerPassword.Length -eq 0) { $ownerPassword.Dispose(); Write-Host 'Startup cancelled. Nothing was started.'; return }
    $credential = [System.Net.NetworkCredential]::new('', $ownerPassword)
    $env:Sage__OwnerPassword = $credential.Password
    try {
        # The exact API Identity validator runs before a listener starts. No duplicated policy.
        & $dotnet $apiDll --validate-owner
        if ($LASTEXITCODE -eq 2) { Write-Host 'Please try another password, or leave it empty to cancel.'; continue }
        if ($LASTEXITCODE -ne 0) { throw 'Password validation could not run. Check the build and local prerequisites.' }
        Write-Host 'Starting API ONLY at https://localhost:7243. Keep this terminal open.'
        Write-Host 'NEXT: open a SECOND PowerShell terminal at the project root and run .\scripts\start-desktop.ps1'
        Write-Host 'Ctrl+C stops this API. Desktop Exit is separate.'
        Push-Location $apiDirectory
        try { & $dotnet $apiDll } finally { Pop-Location }
        break
    } finally { Remove-Item Env:Sage__OwnerPassword -ErrorAction SilentlyContinue; $ownerPassword.Dispose(); $credential = $null }
}
