#requires -Version 7.4
param([ValidatePattern('^(dev|test[a-f0-9]{12})$')][string]$Target='dev')
. "$PSScriptRoot/db-common.ps1"
Initialize-Target $Target
Assert-Deployment
if(!$running -or !$publishing){throw 'Start the verified database first.'}
dotnet "$PSScriptRoot/../tools/Sage.Migrate/bin/Debug/net10.0/Sage.Migrate.dll" $Target --probe
if($LASTEXITCODE){throw 'Cannot verify this installation.'}
# Local administrative summary. No account, content or job identifiers leave the database.
Invoke-Engine exec -u postgres $record.Container psql -X -d $db -c 'SELECT count(*) FILTER(WHERE state=''pending'') AS pending, count(*) FILTER(WHERE state=''leased'') AS leased, count(*) FILTER(WHERE state=''exhausted'') AS exhausted, count(*) FILTER(WHERE state=''completed'') AS completed FROM sage.operation'
