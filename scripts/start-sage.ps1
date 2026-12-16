#requires -Version 7.4
param([ValidateSet('deterministic','ollama')][string]$Provider='deterministic',
    [ValidatePattern('^(dev|test[a-f0-9]{12})$')][string]$Target='dev',[switch]$BrowserOnly,[int]$CheckSeconds=0)
. "$PSScriptRoot/db-common.ps1"
Initialize-Target $Target
$root=Split-Path $PSScriptRoot -Parent
if([Net.NetworkInformation.IPGlobalProperties]::GetIPGlobalProperties().GetActiveTcpListeners().Port -contains 7243 -or
    (Get-Process Sage.Desktop -ErrorAction SilentlyContinue)){throw 'Sage or port 7243 is already active.'}
foreach($path in 'src/Sage.Api/bin/Debug/net10.0/Sage.Api.dll','src/Sage.Worker/bin/Debug/net10.0-windows/Sage.Worker.dll','src/sage-web/out/index.html','tools/Sage.Migrate/bin/Debug/net10.0/Sage.Migrate.dll'){
    if(!(Test-Path "$root/$path")){throw "Missing $path. See docs/setup.md."}
}
dotnet dev-certs https --check --trust *> $null
if($LASTEXITCODE){throw 'Trusted localhost HTTPS development certificate required.'}
if($Provider -eq 'ollama'){
    $models=(Invoke-RestMethod http://127.0.0.1:11434/api/tags -MaximumRedirection 0 -TimeoutSec 4).models.name
    if($models -notcontains 'gemma3:4b' -or $models -notcontains 'nomic-embed-text:latest'){throw 'Start local Ollama with the previously installed Gemma and Nomic candidates. No fallback was used.'}
}
Assert-Deployment
$started=!$running
$api=$worker=$desktop=$null
$ready=$false
function Start-LocalProcess($project,$relative,$arguments){
    $info=[Diagnostics.ProcessStartInfo]::new('dotnet')
    $info.WorkingDirectory="$root/src/$project"
    $info.UseShellExecute=$false
    $info.CreateNoWindow=$true
    $info.RedirectStandardInput=$true
    $info.Environment['SAGE_LAUNCHER_PIPE']='1'
    $info.ArgumentList.Add($relative)
    foreach($arg in $arguments){$info.ArgumentList.Add($arg)}
    $info.Environment.Remove('Sage__OwnerPassword')|Out-Null
    $info.Environment['Sage__Ai__Provider']=$Provider
    $info.Environment['Logging__LogLevel__Default']='Warning'
    if($Provider -eq 'ollama'){
        $info.Environment['Sage__Ai__GenerationModel']='gemma3:4b'
        $info.Environment['Sage__Ai__EmbeddingModel']='nomic-embed-text'
    }
    [Diagnostics.Process]::Start($info)
}
try{
    & "$PSScriptRoot/start-db.ps1" -Target $Target
    Assert-Deployment
    dotnet "$root/tools/Sage.Migrate/bin/Debug/net10.0/Sage.Migrate.dll" $Target --probe
    if($LASTEXITCODE){throw 'Schema or marker mismatch. No migrations were attempted.'}
    Assert-Private
    dotnet "$root/src/Sage.Worker/bin/Debug/net10.0-windows/Sage.Worker.dll" $Target --check
    if($LASTEXITCODE){throw 'Worker storage or pgvector check failed. Verify the Sage worker role and V5 installation.'}
    $owners=Invoke-Engine exec -u postgres $record.Container psql -XAt -d $db -c 'SELECT count(*) FROM sage."AspNetUsers"'
    if($owners -eq '0'){
        if($Target -ne 'dev' -or $CheckSeconds){throw 'Provision the test account separately.'}
        & "$PSScriptRoot/setup-owner.ps1" -Target $Target
    }elseif($owners -ne '1'){throw 'Unexpected account count.'}
    & "$PSScriptRoot/backup-dev.ps1" -Target $Target -IfDue
    $options=@()
    if($Target -ne 'dev'){$options=@('--fixture',$Target)}
    $worker=Start-LocalProcess 'Sage.Worker' 'bin/Debug/net10.0-windows/Sage.Worker.dll' @($Target)
    $api=Start-LocalProcess 'Sage.Api' 'bin/Debug/net10.0/Sage.Api.dll' $options
    for($attempt=0;$attempt -lt 40;$attempt++){
        if($api.HasExited -or $worker.HasExited){throw 'A Sage process could not start.'}
        try{& "$PSScriptRoot/start-desktop.ps1" -ExpectedProvider $Provider -CheckOnly;$ready=$true;break}
        catch{Start-Sleep -Milliseconds 350}
    }
    if(!$ready){throw 'Sage did not reach verified HTTPS readiness.'}
    if(!$BrowserOnly -and !$CheckSeconds){$desktop=Start-Process "$root/src/Sage.Desktop/bin/Debug/net10.0-windows/Sage.Desktop.exe" -PassThru}
    Write-Host "Sage ready at https://localhost:7243 ($Provider). Exit from the tray or press Q here after locking."
    $clock=[Diagnostics.Stopwatch]::StartNew()
    $next=[datetime]::UtcNow.AddMinutes(30)
    while(!$api.HasExited -and !$worker.HasExited -and (!$desktop -or !$desktop.HasExited)){
        if($CheckSeconds -and $clock.Elapsed.TotalSeconds -ge $CheckSeconds){break}
        if(!$CheckSeconds -and ![Console]::IsInputRedirected -and [Console]::KeyAvailable -and [Console]::ReadKey($true).Key -eq 'Q'){
            if(!$desktop -or $desktop.HasExited){break}
            Write-Host 'Use tray Exit to close the desktop safely.'
        }
        if([datetime]::UtcNow -ge $next){
            try{& "$PSScriptRoot/backup-dev.ps1" -Target $Target -IfDue}catch{Write-Warning 'Scheduled backup failed. Check local storage.'}
            $next=[datetime]::UtcNow.AddMinutes(30)
        }
        Start-Sleep -Milliseconds 500
    }
}finally{
    foreach($proc in $api,$worker){
        if($proc -and !$proc.HasExited){
            try{$proc.StandardInput.Close()}catch [IO.IOException]{}
        }
    }
    foreach($proc in $api,$worker){
        if($proc -and !$proc.WaitForExit(12000)){
            Write-Warning 'Sage shutdown timed out. Check interrupted turns after reopening.'
            if(!$proc.HasExited){$proc.Kill();$proc.WaitForExit()}
        }elseif($proc -and $proc.ExitCode -ne 0){Write-Warning 'A Sage service stopped with an error.'}
    }
    try{if($ready){& "$PSScriptRoot/backup-dev.ps1" -Target $Target -IfDue}}
    finally{if($started){& "$PSScriptRoot/stop-db.ps1" -Target $Target}}
}
