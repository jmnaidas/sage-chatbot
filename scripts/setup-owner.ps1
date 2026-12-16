param([string]$Target='dev')
. "$PSScriptRoot/db-common.ps1"
Initialize-Target $Target
Assert-Deployment
if(!$running -or !$publishing){throw 'Start the verified database first'}
$first=Read-Host 'Choose a permanent owner password (12–256 characters including upper/lowercase, digit and symbol)' -AsSecureString
$second=Read-Host 'Confirm owner password' -AsSecureString
try {
    $value=[Net.NetworkCredential]::new('',$first).Password
    if($value -cne [Net.NetworkCredential]::new('',$second).Password -or $value -match '[\r\n]'){throw 'Passwords must match and occupy one line.'}
    Write-Host 'Creating the owner and workspace...'
    try {
        Invoke-SageCheck "$PSScriptRoot/../tools/Sage.Migrate/bin/Debug/net10.0/Sage.Migrate.dll" @($Target,'--provision',$id) 'Owner setup' @((Read-Login migrator),$value)
    } catch {
        if($_.Exception.Message -match 'exit 2\)'){throw 'Password did not satisfy Identity policy.'}
        if($_.Exception.Message -match 'exit 3\)'){throw 'Already provisioned. Existing credentials were preserved.'}
        throw
    }
    'Owner and Sage Personal created.'
} finally {$value=$null;$first.Dispose();$second.Dispose()}
