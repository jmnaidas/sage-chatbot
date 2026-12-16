param([string]$Target='dev')
. "$PSScriptRoot/db-common.ps1"
Initialize-Target $Target
Assert-Deployment
if($publishing){Invoke-Engine stop -t 2 $record.Publisher | Out-Null}
if($running){Invoke-Engine stop $record.Container | Out-Null}
"Verified $Target service stopped"
