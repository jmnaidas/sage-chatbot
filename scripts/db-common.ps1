#requires -Version 7.4
$ErrorActionPreference='Stop'
Set-StrictMode -Version Latest
$infra=Join-Path $PSScriptRoot ../infra/postgres
$legacyImage='postgres@sha256:f02121de6f74d30d8a94cd1d9584125e2178d7e6c377d8130112d4e52d867995'
$currentImage='postgres@sha256:af0fdbc877fc571fd90e131fc083cd84b6ab35e2123a34192592c016cffb8428'
function Invoke-SageTool([string]$File,[string[]]$Arguments,[string]$Stage,[int]$Seconds=10,[string[]]$Lines=@()) {
    $info=[Diagnostics.ProcessStartInfo]::new($File)
    $info.UseShellExecute=$false
    $info.CreateNoWindow=$true
    $info.RedirectStandardInput=$info.RedirectStandardOutput=$info.RedirectStandardError=$true
    foreach($arg in $Arguments){$info.ArgumentList.Add($arg)}
    $process=[Diagnostics.Process]::Start($info)
    try {
        $output=$process.StandardOutput.ReadToEndAsync()
        $errors=$process.StandardError.ReadToEndAsync()
        foreach($line in $Lines){$process.StandardInput.WriteLine($line)}
        $process.StandardInput.Close()
        if(!$process.WaitForExit(1000*$Seconds)){
            if(!$process.HasExited){$process.Kill()}
            throw [TimeoutException]::new("$Stage timed out after $Seconds seconds. Check the service and retry.")
        }
        if($process.ExitCode){throw "$Stage failed (exit $($process.ExitCode)). Preserve storage and check the service."}
        if(!$output.Wait(2000)){throw "$Stage output did not close."}
        if($output.Result.Length){$output.Result.TrimEnd([char[]]@(13,10)) -split '\r?\n'}
    } finally { $process.Dispose() }
}
function Invoke-SageCheck([string]$Tool,[string[]]$Options,[string]$Stage,[string[]]$Lines=@()){
    if($Tool.EndsWith('.dll')){Invoke-SageTool dotnet (@($Tool)+$Options) $Stage 15 $Lines}
    else{Invoke-SageTool $Tool $Options $Stage 15 $Lines}
}
function Invoke-Engine {
    $seconds=switch($args[0]){'image'{6} 'start'{30} 'stop'{30} default{12}}
    Invoke-SageTool docker (@('--context','desktop-linux')+$args) "Docker $($args[0])" $seconds
}
function Initialize-Target([string]$Target) {
    if ($Target -cnotmatch '^(dev|test[a-f0-9]{12})$') { throw 'Invalid target' }
    if ((Invoke-Engine context inspect desktop-linux --format '{{.Endpoints.docker.Host}}') -cne 'npipe:////./pipe/dockerDesktopLinuxEngine') {throw 'Local engine required'}
    $marker=Join-Path $env:LOCALAPPDATA "Sage\M1CA\$Target\target.json"
    $script:image=$currentImage
    if(Test-Path $marker){
        $meta=Get-Content $marker -Raw|ConvertFrom-Json
        if(!$meta.psobject.Properties['Image']){$script:image=$legacyImage}
        elseif($meta.Image -cne $currentImage){throw 'Unapproved deployment image'}
    }
    $script:project="sage-m1c-$Target"
    $script:dir=Join-Path $env:LOCALAPPDATA "Sage\M1CA\$Target"
    $script:volume="$project-data"
    $script:network="$project-net"
    $script:db="sage_$Target"
    $script:suffix=if($Target -eq 'dev'){''}else{"_$Target"}
    $script:run="sage_runtime$suffix"
    $script:mig="sage_migrator$suffix"
    $script:owner=[Security.Principal.WindowsIdentity]::GetCurrent().User
    if ((Invoke-Engine image inspect $image --format '{{.Id}}') -ne $image.Split('@')[1]) {throw 'Image mismatch'}
}
function Assert-Private {
    $acl=Get-Acl $dir
    if (!$acl.AreAccessRulesProtected -or $acl.GetOwner([Security.Principal.SecurityIdentifier]) -ne $owner -or
        ($acl.GetAccessRules($true,$true,[Security.Principal.SecurityIdentifier]) | Where-Object IdentityReference -ne $owner) -or
        (Get-Item $dir).Attributes.HasFlag([IO.FileAttributes]::ReparsePoint)){throw 'Private ACL required'}
}
function Assert-FreePort {
    if ($Target -eq 'dev') {
        $listener=[Net.Sockets.TcpListener]::new([Net.IPAddress]::Loopback,55432)
        $listener.ExclusiveAddressUse=$true
        try {$listener.Start()} finally {$listener.Stop()}
    }
}
function Get-Resource($kind,$name) {
    $r=(Invoke-Engine $kind inspect $name | ConvertFrom-Json)[0]
    $labels=if($kind -eq 'container'){$r.Config.Labels}else{$r.Labels}
    if($labels.'sage.installation' -cne $id -or $labels.'com.docker.compose.project' -cne $project){throw 'Foreign resource'}
    $r
}
function Assert-Deployment {
    Assert-Private
    $script:record=Get-Content "$dir/target.json" -Raw | ConvertFrom-Json
    $script:id=([guid]$record.Id).ToString()
    $c=Get-Resource container "$project-postgres-1"
    $n=Get-Resource network $network
    $v=Get-Resource volume $volume
    $pub=Get-Resource container "$project-publisher-1"
    $edge=Get-Resource network "$project-ingress"
    if(($n.Containers.psobject.Properties | ForEach-Object Name | Where-Object {$_ -notin $pub.Id,$c.Id}) -or
        ($edge.Containers.psobject.Properties | ForEach-Object Name | Where-Object {$_ -ne $pub.Id}) -or
        $pub.Id -ne $record.Publisher -or $edge.Id -ne $record.Ingress -or
        $edge.Options.'com.docker.network.bridge.enable_icc' -ne 'false' -or
        $edge.Options.'com.docker.network.bridge.enable_ip_masquerade' -ne 'false' -or
        $pub.Config.Labels.'com.docker.compose.service' -ne 'publisher' -or $pub.Config.Image -ne $image -or
        !$pub.HostConfig.ReadonlyRootfs -or $pub.HostConfig.Privileged -or
        @($pub.NetworkSettings.Networks.psobject.Properties).Count -ne 2 -or
        $pub.NetworkSettings.Networks.psobject.Properties.Name -notcontains $network -or
        $pub.NetworkSettings.Networks.psobject.Properties.Name -notcontains "$project-ingress" -or
        @($c.HostConfig.PortBindings.psobject.Properties).Count -ne 0 -or
        ($pub.Mounts | Where-Object Type -ne 'tmpfs')){throw 'Publisher mismatch'}
    $b=$pub.HostConfig.PortBindings.'5432/tcp'
    if($record.Target -cne $Target -or $c.Id -ne $record.Container -or $n.Id -ne $record.Network -or
        $v.CreatedAt -ne $record.Created -or $v.Driver -ne 'local' -or $v.Options -or
        $c.Config.Labels.'com.docker.compose.service' -ne 'postgres' -or $c.Config.Image -ne $image -or
        !$n.Internal -or $n.Driver -ne 'bridge' -or $c.HostConfig.NetworkMode -ne $network -or
        @($c.NetworkSettings.Networks.psobject.Properties).Count -ne 1 -or
        $c.Mounts.Count -ne 1 -or $c.Mounts[0].Name -ne $volume -or $c.Mounts[0].Destination -ne '/var/lib/postgresql/data' -or
        @($pub.HostConfig.PortBindings.psobject.Properties).Count -ne 1 -or $b.Count -ne 1 -or $b[0].HostIp -ne '127.0.0.1' -or
        ($Target -eq 'dev' -and ($record.Port -ne 55432 -or $b[0].HostPort -ne '55432')) -or
        ($Target -ne 'dev' -and $record.Port -eq 55432)){throw 'Deployment mismatch'}
    $script:running=$c.State.Running
    $script:publishing=$pub.State.Running
    if($publishing){
        Assert-Publisher $pub.Id
        $ports=@(Invoke-Engine port $record.Publisher 5432/tcp)
        if($ports.Count -ne 1 -or $ports[0] -cne "127.0.0.1:$($record.Port)"){throw 'Binding mismatch'}
        $listeners=@([Net.NetworkInformation.IPGlobalProperties]::GetIPGlobalProperties().GetActiveTcpListeners() | Where-Object Port -eq $record.Port)
        if(!$listeners.Count -or ($listeners | Where-Object {$_.Address.ToString() -ne '127.0.0.1'})){throw 'Loopback listener required'}
    }
}
function Wait-Database($cid) {
    $deadline=[datetime]::UtcNow.AddSeconds(30)
    for($i=0;$i -lt 40;$i++){
        try { Invoke-Engine exec -u postgres $cid pg_isready -q -d $db; return }
        catch [TimeoutException] { throw }
        catch { if($i -ge 39 -or [datetime]::UtcNow -ge $deadline){throw} }
        Start-Sleep -Milliseconds 400
    }
    throw 'Database unavailable'
}
function Invoke-AdminSql($cid,$sql) {
    $sql | docker --context desktop-linux exec -i -u postgres $cid psql -X -q -v ON_ERROR_STOP=1 -d $db *> $null
    if($LASTEXITCODE){throw 'Administrative SQL rejected'}
}
function New-LoginSecret { [Convert]::ToBase64String([Security.Cryptography.RandomNumberGenerator]::GetBytes(36)) }
function Save-Login($name,$value){
    $bytes=[Text.Encoding]::UTF8.GetBytes($value)
    [IO.File]::WriteAllBytes("$dir/$name.bin",[Security.Cryptography.ProtectedData]::Protect($bytes,$null,'CurrentUser'))
}
function Read-Login($name){
    [Text.Encoding]::UTF8.GetString([Security.Cryptography.ProtectedData]::Unprotect([IO.File]::ReadAllBytes("$dir/$name.bin"),$null,'CurrentUser'))
}
function Assert-Publisher($cid){
    $result=Invoke-Engine exec -u nobody $cid sh -ec 'ip route; grep -E "^(Uid|CapEff|NoNewPrivs):" /proc/1/status; cat /proc/sys/net/ipv4/ip_forward'
    if(($result -match '^default ') -or !($result -match '^Uid:\s+65534\s') -or !($result -match '^CapEff:\s+0+$') -or !($result -match '^NoNewPrivs:\s+1$') -or $result[-1] -ne '0'){throw 'Publisher isolation failed'}
}
