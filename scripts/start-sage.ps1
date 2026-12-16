#requires -Version 7.4
param([ValidateSet('deterministic','ollama')][string]$Provider='deterministic',
    [ValidatePattern('^(dev|test[a-f0-9]{12})$')][string]$Target='dev',[switch]$BrowserOnly,[int]$CheckSeconds=0)
. "$PSScriptRoot/db-common.ps1"
. "$PSScriptRoot/backup-policy.ps1"
$root=Split-Path $PSScriptRoot -Parent
$journalPath=$null
function Write-Stage([string]$Message){
    $line="[$([DateTime]::Now.ToString('HH:mm:ss'))] $Message"
    Write-Host $line
    if($journalPath){
        try{Add-Content -LiteralPath $journalPath -Value $line -ErrorAction Stop}
        catch{Write-Warning 'Unable to record startup stage.'}
    }
}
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
function Test-ExistingStorage {
    # This path never manages Docker resources. Only a local management timeout is eligible.
    Assert-Private
    $marker=Get-Content "$dir/target.json" -Raw|ConvertFrom-Json
    $listeners=@([Net.NetworkInformation.IPGlobalProperties]::GetIPGlobalProperties().GetActiveTcpListeners() | Where-Object Port -eq 55432)
    if($Target -cne 'dev' -or $marker.Target -cne 'dev' -or $marker.Port -ne 55432 -or
       $marker.Container -cnotmatch '^[a-f0-9]{64}$' -or $marker.Publisher -cnotmatch '^[a-f0-9]{64}$' -or
       $marker.Container -eq $marker.Publisher -or !$listeners.Count -or
       ($listeners | Where-Object {$_.Address.ToString() -ne '127.0.0.1'}) -or
       !(Test-Path "$dir/deletions.jsonl" -PathType Leaf)){
        throw 'Docker management is not responding and the existing local database is unavailable. Check Docker Desktop before retrying.'
    }
    $prior=Get-ChildItem "$dir/backups" -Filter '*.manifest' -File|Sort-Object LastWriteTimeUtc -Descending|Select-Object -First 1
    if(!$prior){throw 'No verified backup available. Restore Docker management before starting Sage.'}
    $copy=Read-VerifiedCopy $prior ([guid]$marker.Id).ToString()
    if($copy.Target -cne 'dev' -or $copy.Schema -ne '20261216150000_LibraryV5' -or
       $copy.Utc -gt [datetime]::UtcNow -or (Test-BackupDue ([datetime]::UtcNow) $copy.Utc)){
        throw 'A new verified backup is required. Restore Docker management and retry. Keep existing data.'
    }
}
function Test-SagePort {
    [Net.NetworkInformation.IPGlobalProperties]::GetIPGlobalProperties().GetActiveTcpListeners().Port -contains 7243
}
$guard=[Threading.Mutex]::new($false,'Local\Sage.Startup.7243')
$owned=$false
$started=$ready=$attached=$false
$api=$worker=$desktop=$null
$migrator="$root/tools/Sage.Migrate/bin/Debug/net10.0/Sage.Migrate.dll"
$workerPath="$root/src/Sage.Worker/bin/Debug/net10.0-windows/Sage.Worker.dll"
$desktopPath="$root/src/Sage.Desktop/bin/Debug/net10.0-windows/Sage.Desktop.exe"
try {
    try{$owned=$guard.WaitOne(0)}catch [Threading.AbandonedMutexException]{$owned=$true}
    if(!$owned){throw 'A Sage launcher is already active. Use the tray or Ctrl+Shift+Space.'}
    Write-Stage 'Checking application files and waiting for previous shutdown...'
    for($i=0;$i -lt 20 -and ((Test-SagePort) -or (Get-Process Sage.Desktop -ErrorAction SilentlyContinue));$i++){Start-Sleep -Milliseconds 400}
    if((Test-SagePort) -or (Get-Process Sage.Desktop -ErrorAction SilentlyContinue)){throw 'Sage Desktop or port 7243 is still active. Close the existing Sage session. No other process was stopped.'}
    foreach($path in $migrator,$workerPath,$desktopPath,"$root/src/Sage.Api/bin/Debug/net10.0/Sage.Api.dll","$root/src/sage-web/out/index.html"){
        if(!(Test-Path $path -PathType Leaf)){throw "Missing $path. Repair the installation or rebuild from source."}
    }
    Write-Stage 'Checking HTTPS trust...'
    Invoke-SageTool dotnet @('dev-certs','https','--check','--trust') 'Local HTTPS certificate (check dotnet dev-certs https --trust)' 12 | Out-Null
    if($Provider -eq 'ollama'){
        Write-Stage 'Checking local Ollama, Gemma and Nomic...'
        $models=(Invoke-RestMethod http://127.0.0.1:11434/api/tags -MaximumRedirection 0 -TimeoutSec 4).models.name
        if($models -notcontains 'gemma3:4b' -or $models -notcontains 'nomic-embed-text:latest'){throw 'Start Ollama with both Gemma 3 4B and nomic-embed-text installed.'}
    }
    Write-Stage 'Checking Docker Desktop context and database image...'
    try {Initialize-Target $Target}
    catch [TimeoutException] {
        if($Target -cne 'dev' -or $_.Exception.Message -notlike 'Docker image timed out*'){throw}
        Test-ExistingStorage
        $attached=$true
        Write-Warning 'Docker image inspection timed out. Using the existing local database only. Container inspection and new backups require Docker management to recover.'
    }
    Assert-Private
    $log="$dir/startup.log"
    if(!(Test-Path $log) -or !((Get-Item $log).Attributes.HasFlag([IO.FileAttributes]::ReparsePoint))){
        $journalPath=$log
        Set-Content -LiteralPath $log -Value "Sage $Target launcher $PID · $([datetime]::Now.ToString('s'))"
    }
    if(!$attached){
        Write-Stage 'Validating Docker resources, database and loopback publisher...'
        Assert-Deployment
        $started=!$running
        & "$PSScriptRoot/start-db.ps1" -Target $Target
        Assert-Deployment
    }else{Write-Stage 'Docker management timed out. Existing loopback endpoint and recent backup verified.'}
    Write-Stage 'Verifying database TLS, role, installation ID, schema and owner count...'
    $owners=Invoke-SageCheck $migrator @($Target,'--owner-count') 'Database verification (check TLS, credentials and V5 schema)'
    Write-Stage 'Checking worker credentials and pgvector...'
    Invoke-SageCheck $workerPath @($Target,'--check') 'Worker readiness (check worker role and pgvector)'
    if($owners -eq '0'){
        if($attached -or $Target -ne 'dev' -or $CheckSeconds){throw 'No owner found. A verified managed deployment is required for provisioning.'}
        & "$PSScriptRoot/setup-owner.ps1" -Target $Target
        if((Invoke-SageCheck $migrator @($Target,'--owner-count') 'Owner verification') -ne '1'){throw 'Could not verify owner creation.'}
    }elseif($owners -ne '1'){throw 'Unexpected owner count. Preserve the database.'}
    Write-Stage 'Owner and workspace verified. Checking backup policy...'
    if(!$attached){& "$PSScriptRoot/backup-dev.ps1" -Target $Target -IfDue}
    $options=@()
    if($Target -ne 'dev'){$options=@('--fixture',$Target)}
    Write-Stage 'Starting worker and HTTPS API...'
    $worker=Start-LocalProcess 'Sage.Worker' 'bin/Debug/net10.0-windows/Sage.Worker.dll' @($Target)
    $api=Start-LocalProcess 'Sage.Api' 'bin/Debug/net10.0/Sage.Api.dll' $options
    $clock=[Diagnostics.Stopwatch]::StartNew()
    while($clock.Elapsed.TotalSeconds -lt 25){
        if($api.HasExited -or $worker.HasExited){throw 'API or worker exited during startup. Check database readiness and port 7243.'}
        try{& "$PSScriptRoot/start-desktop.ps1" -ExpectedProvider $Provider -CheckOnly;$ready=$true;break}
        catch{Start-Sleep -Milliseconds 350}
    }
    if(!$ready){throw 'HTTPS readiness timed out. Check localhost trust, database, web export and selected provider.'}
    Write-Stage 'HTTPS, database, frontend and provider verified.'
    if(!$BrowserOnly -and !$CheckSeconds){
        Write-Stage 'Opening Sage Mini and waiting for WebView2 sign-in...'
        $info=[Diagnostics.ProcessStartInfo]::new($desktopPath)
        $info.UseShellExecute=$false
        $info.WorkingDirectory=Split-Path $desktopPath -Parent
        $info.RedirectStandardInput=$info.RedirectStandardOutput=$true
        $info.Environment['SAGE_LAUNCHER_PIPE']='1'
        $desktop=[Diagnostics.Process]::Start($info)
        $login=$desktop.StandardOutput.ReadLineAsync()
        if(!$login.Wait(30000) -or $login.Result -cne 'SAGE_LOGIN_READY' -or $desktop.HasExited){
            throw 'Desktop sign-in did not appear. Verify WebView2 Evergreen, HTTPS trust and the current user profile.'
        }
        Write-Stage 'WebView2 confirmed the locked sign-in form is visible.'
    }
    Write-Stage "Sage ready at https://localhost:7243 ($Provider). Keep this console open. Use tray Exit to stop."
    $clock.Restart()
    $next=[datetime]::UtcNow.AddMinutes(30)
    while(!$api.HasExited -and !$worker.HasExited -and (!$desktop -or !$desktop.HasExited)){
        if($CheckSeconds -and $clock.Elapsed.TotalSeconds -ge $CheckSeconds){break}
        if(!$CheckSeconds -and ![Console]::IsInputRedirected -and [Console]::KeyAvailable -and [Console]::ReadKey($true).Key -eq 'Q'){
            if(!$desktop -or $desktop.HasExited){break}
            Write-Host 'Use tray Exit to close the desktop safely.'
        }
        if([datetime]::UtcNow -ge $next){
            try{& "$PSScriptRoot/backup-dev.ps1" -Target $Target -IfDue}catch{Write-Warning 'Scheduled backup failed. Check Docker management and storage.'}
            $next=[datetime]::UtcNow.AddMinutes(30)
        }
        Start-Sleep -Milliseconds 500
    }
    if($api.HasExited -or $worker.HasExited){throw 'API or worker stopped unexpectedly. Check database and restart Sage.'}
    if($desktop -and $desktop.HasExited -and $desktop.ExitCode -ne 0){throw 'Sage Desktop exited unexpectedly. Check WebView2 and restart.'}
} catch {
    Write-Stage 'Startup or service check failed. See the console error and the last stage above.'
    throw
} finally {
    try {
        if($desktop -and !$desktop.HasExited){
            $desktop.StandardInput.Close()
            if(!$desktop.WaitForExit(9000)){Write-Warning 'Desktop is still closing. Use tray Exit.'}
        }
        foreach($proc in $api,$worker){
            if($proc -and !$proc.HasExited){try{$proc.StandardInput.Close()}catch [IO.IOException]{}}
        }
        foreach($proc in $api,$worker){
            if($proc -and !$proc.WaitForExit(12000)){
                Write-Warning 'Sage shutdown timed out. Check interrupted turns after reopening.'
                if(!$proc.HasExited){$proc.Kill();$null=$proc.WaitForExit(3000)}
            }elseif($proc -and $proc.ExitCode -ne 0){Write-Warning 'A Sage service stopped with an error.'}
        }
        try{if($ready -and !$attached){& "$PSScriptRoot/backup-dev.ps1" -Target $Target -IfDue}}
        finally{if($started){& "$PSScriptRoot/stop-db.ps1" -Target $Target}}
        if($ready){Write-Stage 'Sage shutdown finished.'}
    }finally{if($owned){$guard.ReleaseMutex()};$guard.Dispose()}
}
