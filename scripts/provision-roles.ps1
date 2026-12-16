param([Parameter(Mandatory)][string]$Target)
. "$PSScriptRoot/db-common.ps1"
Initialize-Target $Target
Assert-Deployment
if(!$running -or !$publishing){throw 'Start the verified service first'}
$sql=(Get-Content "$infra/bootstrap.sql" -Raw).Replace('@DB@',$db).Replace('@RUN@',$run).Replace('@MIG@',$mig).Replace('@ID@',$id).Replace('@ENV@',($Target -replace '^test.*','test'))
Invoke-AdminSql $record.Container ($sql.Replace('@RP@',(Read-Login runtime)).Replace('@MP@',(Read-Login migrator)))
'Roles and marker provisioned'
