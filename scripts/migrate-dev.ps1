param([Parameter(Mandatory)][string]$Target,[switch]$Execute)
if(!$Execute){throw 'Review infra/postgres migration scripts and specify -Execute'}
. "$PSScriptRoot/db-common.ps1"
Initialize-Target $Target
Assert-Deployment
if(!$running -or !$publishing){throw 'Database stopped'}
$state=Read-Login migrator | dotnet "$PSScriptRoot/../tools/Sage.Migrate/bin/Debug/net10.0/Sage.Migrate.dll" $Target --execute $id
if($LASTEXITCODE -or $state -notin 'Applied','Upgraded','Unchanged'){throw 'Migration refused'}
if($state -in 'Applied','Upgraded' -and !(Test-Path "$dir/deletions.jsonl")){New-Item -ItemType File "$dir/deletions.jsonl" | Out-Null}
if($state -eq 'Applied'){
    Assert-Deployment
    Invoke-AdminSql $record.Container (Get-Content "$infra/projection.sql" -Raw)
}
dotnet "$PSScriptRoot/../tools/Sage.Migrate/bin/Debug/net10.0/Sage.Migrate.dll" $Target --probe
if($LASTEXITCODE){throw 'Runtime verification failed. Preserve installation for reconciliation.'}
"Schema $state"
