param([string]$Target='dev')
. "$PSScriptRoot/db-common.ps1"
Initialize-Target $Target
Assert-Deployment
if(!$publishing){Assert-FreePort}
if(!$running){Invoke-Engine start $record.Container | Out-Null}
Wait-Database $record.Container
if(!$publishing){
    Invoke-Engine start $record.Publisher | Out-Null
    try {
        Assert-Publisher $record.Publisher
        $binding=Invoke-Engine port $record.Publisher 5432/tcp
        if($binding -notmatch '^127\.0\.0\.1:(\d+)$'){throw 'Unexpected binding'}
        if($Target -ne 'dev'){
            $port=[int]$Matches[1]
            if($port -eq 55432 -or $port -lt 1024){throw 'Invalid dynamic port'}
            $record.Port=$port
            $record | ConvertTo-Json | Set-Content "$dir/target.json"
        }
        Assert-Deployment
    } catch {
        Invoke-Engine stop $record.Publisher | Out-Null
        throw
    }
}
"Verified $Target service running"
