param([Parameter(Mandatory)][ValidatePattern('^test[a-f0-9]{12}$')][string]$Target)
. "$PSScriptRoot/db-common.ps1"
Initialize-Target $Target
Assert-Deployment
if(!$running -or !$publishing -or $record.Port -eq 55432){throw 'Active disposable target required'}
$tool="$PSScriptRoot/../tools/Sage.Migrate/bin/Debug/net10.0/Sage.Migrate.dll"
function Assert-Healthy {
    dotnet $tool $Target --probe
    if($LASTEXITCODE){throw 'Runtime failed'}
    $result=Read-Login migrator | dotnet $tool $Target --execute $id
    if($LASTEXITCODE -or $result -ne 'Unchanged'){throw 'Migration baseline changed'}
}
function Test-Rejection([string]$label,[string]$inject,[string]$restore){
    Assert-Deployment
    Assert-Healthy
    $before=Invoke-Engine exec -u postgres $record.Container psql -XAt -d $db -c 'SELECT md5(token::text||created_utc::text) FROM sage.foundation'
    Invoke-AdminSql $record.Container $inject
    try {
        dotnet $tool $Target --probe 2>$null
        if($LASTEXITCODE -ne 1){throw 'Unexpected readiness result'}
        $failure=Read-Login migrator | dotnet $tool $Target --execute $id 2>&1
        if($LASTEXITCODE -ne 1 -or "$failure" -notmatch 'Foundation rejected at (identity|inventory|verify)'){throw 'Expected validation failure missing'}
    } finally {
        Invoke-AdminSql $record.Container $restore
    }
    Assert-Healthy
    $after=Invoke-Engine exec -u postgres $record.Container psql -XAt -d $db -c 'SELECT md5(token::text||created_utc::text) FROM sage.foundation'
    if(!$before -or $before -ne $after){throw 'Persistence changed'}
    "$label rejected by runtime and migrator, restored without token change"
}
Test-Rejection 'missing marker' 'ALTER TABLE sage_guard.target RENAME TO held_marker' 'ALTER TABLE sage_guard.held_marker RENAME TO target'
Test-Rejection 'wrong environment' "UPDATE sage_guard.target SET environment='invalid'" "UPDATE sage_guard.target SET environment='test'"
Test-Rejection 'missing sentinel table' 'ALTER TABLE sage.foundation RENAME TO held_foundation' 'ALTER TABLE sage.held_foundation RENAME TO foundation'
foreach($case in '20000101000000_Stale','29990101000000_Newer'){
    $current='20261216150000_LibraryV5'
    $sql='UPDATE sage."__EFMigrationsHistory" SET "MigrationId"=''@new@'' WHERE "MigrationId"=''@old@'''
    Test-Rejection $case ($sql.Replace('@new@',$case).Replace('@old@',$current)) ($sql.Replace('@new@',$current).Replace('@old@',$case))
}
