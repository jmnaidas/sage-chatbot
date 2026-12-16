param([Parameter(Mandatory)][string]$Target)
. "$PSScriptRoot/db-common.ps1"
Initialize-Target $Target
Assert-Deployment
if(!$running -or !$publishing){throw 'Start the target first'}
$worker="sage_worker$suffix"
$check=Invoke-Engine exec -u postgres $record.Container psql -XAt -d $db -c "SELECT installation FROM sage_guard.target WHERE db=current_database()"
if($check -ne $id){throw 'Marker mismatch'}
$present=Invoke-Engine exec -u postgres $record.Container psql -XAt -d $db -c "SELECT count(*) FROM pg_roles WHERE rolname IN ('sage_cleanup','$worker')"
if($present -eq '0' -and !(Test-Path "$dir/worker.bin")){
    Save-Login worker (New-LoginSecret)
    Invoke-AdminSql $record.Container "BEGIN; CREATE ROLE sage_cleanup NOLOGIN; CREATE ROLE $worker LOGIN PASSWORD '$(Read-Login worker)' IN ROLE sage_cleanup; GRANT CONNECT ON DATABASE $db TO $worker; GRANT USAGE ON SCHEMA sage_guard TO sage_cleanup; GRANT SELECT ON sage_guard.target TO sage_cleanup; COMMIT;"
} elseif($present -ne '2' -or !(Test-Path "$dir/worker.bin")){throw 'Worker state requires reconciliation'}
$hba=(Get-Content "$infra/pg_hba.conf" -Raw).Replace('@DB@',$db).Replace('@RUN@',$run).Replace('@MIG@',"$mig,$worker")
$hba | docker --context desktop-linux exec -i -u postgres $record.Container sh -ec 'cd /var/lib/postgresql/data; umask 077; cat > pg_hba.next; mv pg_hba.next pg_hba.conf' *> $null
if($LASTEXITCODE){throw 'Worker HBA failed'}
Invoke-AdminSql $record.Container 'SELECT pg_reload_conf()'
