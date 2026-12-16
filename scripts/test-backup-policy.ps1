$ErrorActionPreference='Stop'
. "$PSScriptRoot/backup-policy.ps1"
$now=[datetime]::UtcNow
if((Test-BackupDue $now $now.AddHours(-22)) -or !(Test-BackupDue $now $now.AddHours(-23)) -or
   (Test-ExpiredCopy $now $now.AddDays(-29)) -or !(Test-ExpiredCopy $now $now.AddDays(-30))){throw 'Retention error'}
'PASS 23-hour refresh, 30-day managed retention'
Assert-BackupCapacity 66MB 2MB
try{Assert-BackupCapacity 64MB 1;throw 'Unexpected space'}catch{if($_.Exception.Message -notlike 'Insufficient*'){throw}}
'PASS reserve boundary'
