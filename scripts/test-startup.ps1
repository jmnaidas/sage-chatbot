#requires -Version 7.4
. "$PSScriptRoot/db-common.ps1"
$exe=(Get-Process -Id $PID).Path
$result=Invoke-SageTool $exe @('-NoProfile','-Command','[Console]::ReadLine(); "two"') 'Input' 10 @('one')
if(($result -join ',') -ne 'one,two'){throw 'Pipe handling failed'}
try {
    Invoke-SageTool $exe @('-NoProfile','-Command','Start-Sleep 45') 'Simulated Docker stall' 1
    throw 'Missing timeout'
} catch [TimeoutException] {
    if($_.Exception.Message -notlike 'Simulated Docker stall timed out*'){throw}
}
try {
    Invoke-SageTool $exe @('-NoProfile','-Command','[Console]::Error.WriteLine("private-error");exit 3') 'Rejected' 10
    throw 'Missing exit failure'
} catch {
    if($_.Exception.Message -notlike 'Rejected failed (exit 3).*' -or $_.Exception.Message.Contains('private-error')){throw}
}
$null=Invoke-SageTool $exe @('-NoProfile','-Command','[Console]::Error.Write("x"*200000); "drained"') 'Drain' 10
'4 process checks passed'
