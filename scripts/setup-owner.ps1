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
    @((Read-Login migrator),$value) | dotnet "$PSScriptRoot/../tools/Sage.Migrate/bin/Debug/net10.0/Sage.Migrate.dll" $Target --provision $id
    switch($LASTEXITCODE){
        0 {'Owner and Sage Personal created.'}
        2 {throw 'Password did not satisfy Identity policy.'}
        3 {throw 'Already provisioned. Existing credentials were preserved.'}
        default {throw 'Owner setup failed. Check database and migration status.'}
    }
} finally {$value=$null;$first.Dispose();$second.Dispose()}
