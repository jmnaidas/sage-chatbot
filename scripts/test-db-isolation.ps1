param([Parameter(Mandatory)][string]$First,[Parameter(Mandatory)][string]$Second,[switch]$IncludeDev)
. "$PSScriptRoot/db-common.ps1"
if($First -ceq $Second -or !$First.StartsWith('test') -or !$Second.StartsWith('test')){throw 'Two disposable targets required'}
$targets=@($First,$Second)
if($IncludeDev){$targets+='dev'}
$seen=[Collections.Generic.HashSet[string]]::new()
$addresses=[Net.NetworkInformation.NetworkInterface]::GetAllNetworkInterfaces() | Where-Object OperationalStatus -eq Up |
    ForEach-Object {$_.GetIPProperties().UnicastAddresses.Address} | Where-Object {
        $_.AddressFamily -eq 'InterNetwork' -and ![Net.IPAddress]::IsLoopback($_)
    }
if(!$addresses){throw 'Non-loopback checks unavailable'}
foreach($Target in $targets){
    Initialize-Target $Target
    Assert-Deployment
    if(!$running -or !$publishing){throw 'Inactive deployment'}
    foreach($field in 'Id','Port','Container','Network','Publisher','Ingress'){
        if(!$seen.Add([string]$record.$field)){throw 'Target identity reuse'}
    }
    foreach($name in 'migrator','runtime','admin','worker'){
        $secret=Read-Login $name
        if([Convert]::FromBase64String($secret).Length -lt 32 -or !$seen.Add($secret)){throw 'Credential collision'}
    }
    foreach($address in $addresses){
        $tcp=[Net.Sockets.TcpClient]::new()
        try {
            $pending=$tcp.ConnectAsync($address,[int]$record.Port)
            if(!$pending.Wait(6500)){throw 'Interface test inconclusive'}
            throw 'Non-loopback access succeeded'
        } catch [AggregateException] {
            if($_.Exception.GetBaseException().SocketErrorCode -ne 'ConnectionRefused'){throw 'Interface test inconclusive'}
        } finally {$tcp.Dispose()}
    }
    foreach($cid in $record.Container,$record.Publisher){
        $routes=Invoke-Engine exec -u nobody $cid ip route
        if($routes -match '^default '){throw 'Unexpected default route'}
    }
    $marker=$id
    $id=[guid]::NewGuid().ToString()
    try {$null=Get-Resource container "$project-postgres-1";throw 'Foreign installation accepted'}
    catch {if($_.Exception.Message -ne 'Foreign resource'){throw}}
    finally {$id=$marker}
    "$Target loopback $($record.Port), $(@($addresses).Count) interface refusals, no default routes, foreign UUID denied"
}
'Distinct target IDs, resources, credentials and ports'
