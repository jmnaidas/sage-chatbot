param([Parameter(Mandatory)][string]$Target)
. "$PSScriptRoot/db-common.ps1"
Initialize-Target $Target
Assert-FreePort
if((Test-Path $dir) -or (Invoke-Engine volume ls -q) -contains $volume -or (Invoke-Engine network ls --format '{{.Name}}') -contains $network -or (Invoke-Engine network ls --format '{{.Name}}') -contains "$project-ingress" -or
    (Invoke-Engine ps -a --format '{{.Names}}' | Where-Object {$_ -like "$project-*"} ) -or
    (Invoke-Engine ps -aq --filter "label=com.docker.compose.project=$project")) {throw 'Existing resources. Refusing bootstrap.'}
$id=[guid]::NewGuid().ToString()
$env:SAGE_ID=$id
$env:SAGE_PORT=if($Target -eq 'dev'){'55432'}else{'0'}
$compose=@('compose','-p',$project,'-f',"$infra/compose.yaml")
Invoke-Engine @compose config -q
New-Item -ItemType Directory $dir | Out-Null
$acl=Get-Acl $dir
$acl.SetAccessRuleProtection($true,$false)
$acl.SetOwner($owner)
$acl.AddAccessRule([Security.AccessControl.FileSystemAccessRule]::new($owner,'FullControl','ContainerInherit,ObjectInherit','None','Allow'))
Set-Acl $dir $acl
Assert-Private
$admin=New-LoginSecret
Save-Login admin $admin
Save-Login runtime (New-LoginSecret)
Save-Login migrator (New-LoginSecret)
# Create the stopped service first. Only a fresh labelled volume is eligible.
Invoke-Engine @compose create --pull never
$v=Get-Resource volume $volume
$n=Get-Resource network $network
$c=Get-Resource container "$project-postgres-1"
if($c.State.Status -ne 'created' -or !$n.Internal -or $v.Options -or $v.Driver -ne 'local'){throw 'Unsafe resources'}
$pub=Get-Resource container "$project-publisher-1"
$edge=Get-Resource network "$project-ingress"
if($pub.State.Status -ne 'created' -or $pub.Config.Image -ne $image -or $pub.HostConfig.PortBindings.'5432/tcp'[0].HostIp -ne '127.0.0.1'){throw 'Unsafe publisher'}
$cid=$null
try {
    [IO.File]::WriteAllText("$dir/init",$admin)
    $cid=Invoke-Engine run -d --pull never --name "$project-init" --network none --label "sage.installation=$id" --label "com.docker.compose.project=$project" --mount "type=volume,src=$volume,dst=/var/lib/postgresql/data" --mount "type=bind,src=$dir\init,dst=/run/init,readonly" -e POSTGRES_PASSWORD_FILE=/run/init -e "POSTGRES_DB=$db" -e 'POSTGRES_INITDB_ARGS=--auth-host=scram-sha-256 --auth-local=peer' $image postgres -c log_min_error_statement=panic
    Start-Sleep -Seconds 3
    Wait-Database $cid
    if((Get-Resource container "$project-init").Id -ne $cid){throw 'Wrong initializer'}
    $key=[Security.Cryptography.RSA]::Create(3072)
    $caKey=[Security.Cryptography.RSA]::Create(3072)
    $caReq=[Security.Cryptography.X509Certificates.CertificateRequest]::new("CN=Sage-$id",$caKey,'SHA256',[Security.Cryptography.RSASignaturePadding]::Pkcs1)
    $caReq.CertificateExtensions.Add([Security.Cryptography.X509Certificates.X509BasicConstraintsExtension]::new($true,$true,0,$true))
    $now=[DateTimeOffset]::UtcNow
    $ca=$caReq.CreateSelfSigned($now.AddMinutes(-10),$now.AddYears(2))
    $req=[Security.Cryptography.X509Certificates.CertificateRequest]::new('CN=SageDB',$key,'SHA256',[Security.Cryptography.RSASignaturePadding]::Pkcs1)
    $san=[Security.Cryptography.X509Certificates.SubjectAlternativeNameBuilder]::new()
    $san.AddIpAddress([Net.IPAddress]::Loopback)
    $req.CertificateExtensions.Add($san.Build())
    $cert=$req.Create($ca,$now.AddMinutes(-5),$now.AddYears(1),[guid]::NewGuid().ToByteArray())
    $ca.ExportCertificatePem() | Set-Content "$dir/ca.pem"
    $hba=(Get-Content "$infra/pg_hba.conf" -Raw).Replace('@DB@',$db).Replace('@RUN@',$run).Replace('@MIG@',$mig)
    foreach($file in @{'server.key'=$key.ExportPkcs8PrivateKeyPem();'server.crt'=$cert.ExportCertificatePem();'pg_hba.conf'=$hba}.GetEnumerator()){
        $file.Value | docker --context desktop-linux exec -i -u postgres $cid sh -c "umask 077; cat > /var/lib/postgresql/data/$($file.Key)" *> $null
        if($LASTEXITCODE){throw 'TLS setup failed'}
    }
} finally {
    try {
    if($cid -and (Get-Resource container "$project-init").Id -eq $cid){
        Invoke-Engine stop $cid | Out-Null
        Invoke-Engine rm $cid | Out-Null
    }
    } finally {if(Test-Path "$dir/init"){Remove-Item -LiteralPath "$dir/init"}}
}
Assert-FreePort
Invoke-Engine start $c.Id | Out-Null
Wait-Database $c.Id
Invoke-Engine start $pub.Id | Out-Null
try { $binding=Invoke-Engine port $pub.Id 5432/tcp }
catch {
    if((Get-Resource container "$project-postgres-1").Id -eq $c.Id){ Invoke-Engine stop $c.Id | Out-Null }
    throw 'Missing Docker loopback publication. Preserve the failed fixture for review.'
}
if($binding -notmatch '^127\.0\.0\.1:(\d+)$'){throw 'Unsafe port'}
@{Image=$image;Id=$id;Target=$Target;Port=[int]$Matches[1];Publisher=$pub.Id;Ingress=$edge.Id;Container=$c.Id;Network=$n.Id;Created=$v.CreatedAt} | ConvertTo-Json | Set-Content "$dir/target.json"
Assert-Deployment
"Bootstrapped $Target $binding"
