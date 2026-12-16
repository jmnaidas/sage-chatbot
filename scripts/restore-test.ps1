#requires -Version 7.4
param([Parameter(Mandatory)][ValidatePattern('^test[a-f0-9]{12}$')][string]$Source,
      [Parameter(Mandatory)][ValidatePattern('^test[a-f0-9]{12}$')][string]$Destination,
      [Parameter(Mandatory)][ValidatePattern('^[a-f0-9]{32}$')][string]$Backup)
if($Source -eq $Destination){throw 'Distinct targets required'}
. "$PSScriptRoot/db-common.ps1"
function Unseal($path){
    [Security.Cryptography.ProtectedData]::Unprotect([IO.File]::ReadAllBytes($path),$null,'CurrentUser')
}
$Target=$Source
Initialize-Target $Target
Assert-Deployment
$sourceDir=$dir
$sourceId=$id
$prefix="$dir/backups/$Backup"
$meta=[Text.Encoding]::UTF8.GetString([byte[]](Unseal "$prefix.manifest")) | ConvertFrom-Json
if($meta.Source -ne $id -or $meta.Target -ne $Target -or $meta.Schema -ne '20261216150000_LibraryV5' -or
   $meta.Sha256 -ne (Get-FileHash "$prefix.sage").Hash){throw 'Backup verification failed'}
$Target=$Destination
Initialize-Target $Target
Assert-Deployment
if(!$running -or !$publishing -or $id -eq $sourceId -or $record.Port -eq 55432 -or (Get-Item "$dir/deletions.jsonl").Length){throw 'Fresh test target required'}
$tool="$PSScriptRoot/../tools/Sage.Migrate/bin/Debug/net10.0/Sage.Migrate.dll"
dotnet $tool $Target --probe
if($LASTEXITCODE){throw 'Target not ready'}
$empty=Invoke-Engine exec -u postgres $record.Container psql -XAt -d $db -c 'SELECT NOT EXISTS(SELECT FROM sage."AspNetUsers") AND NOT EXISTS(SELECT FROM sage.deletion)'
if($empty -ne 't'){throw 'Target has existing data'}
$journal=[IO.File]::Open("$sourceDir/deletions.jsonl",'Open','Read','Read')
try{
    if($journal.Length -lt $meta.Length){throw 'Truncated journal'}
    $bytes=[byte[]]::new($meta.Length)
    $journal.ReadExactly($bytes,0,$bytes.Length)
    if([Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($bytes)) -ne $meta.Prefix){throw 'Journal continuity failed'}
    $journal.Position=0
    $out=[IO.File]::Open("$dir/deletions.jsonl",'Open','Write','None')
    try{$journal.CopyTo($out);$out.Flush($true)}finally{$out.Dispose()}
    $info=[Diagnostics.ProcessStartInfo]::new('docker')
    $info.RedirectStandardInput=$true
    $info.RedirectStandardError=$true
    $info.UseShellExecute=$false
    $info.CreateNoWindow=$true
    foreach($arg in @('--context','desktop-linux','exec','-i','-u','postgres',$record.Container,'pg_restore','-a','--single-transaction','--no-owner','-d',$db)){$info.ArgumentList.Add($arg)}
    $process=[Diagnostics.Process]::Start($info)
    $errors=$process.StandardError.ReadToEndAsync()
    $payload=[byte[]](Unseal "$prefix.sage")
    $process.StandardInput.BaseStream.Write($payload)
    $process.StandardInput.Close()
    $process.WaitForExit()
    if($process.ExitCode){throw 'Restore failed. Quarantine the target.'}
    dotnet $tool $Target --probe
    if($LASTEXITCODE){throw 'Restored state failed verification'}
    'Restored isolated copy. API must reconcile the current journal before reads.'
} finally {$journal.Dispose()}
