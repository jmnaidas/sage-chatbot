#requires -Version 7.4
param([string]$Target='dev',[switch]$IfDue)
. "$PSScriptRoot/db-common.ps1"
. "$PSScriptRoot/backup-policy.ps1"
Initialize-Target $Target
Assert-Deployment
if(!$running -or !$publishing -or !(Test-Path "$dir/deletions.jsonl")){throw 'Source is not ready'}
$tool="$PSScriptRoot/../tools/Sage.Migrate/bin/Debug/net10.0/Sage.Migrate.dll"
Invoke-SageCheck $tool @($Target,'--probe') 'Backup database identity and schema'
$folder="$dir/backups"
if(!(Test-Path $folder)){New-Item -ItemType Directory $folder|Out-Null}
if((Get-Item $folder).Attributes.HasFlag([IO.FileAttributes]::ReparsePoint)){throw 'Unexpected storage redirect'}
$prior=Get-ChildItem $folder -Filter '*.manifest'|Sort-Object LastWriteTimeUtc -Descending|Select-Object -First 1
if($IfDue -and $prior){
    $verified=Read-VerifiedCopy $prior $id
    if($verified.Schema -eq '20261216150000_LibraryV5' -and !(Test-BackupDue ([datetime]::UtcNow) $verified.Utc)){return}
}
$disk=[IO.DriveInfo]::new([IO.Path]::GetPathRoot($folder))
Assert-BackupCapacity $disk.AvailableFreeSpace 0
$key=[guid]::NewGuid().ToString('N')
$prefix="$folder/$key"
$journal=Get-Item "$dir/deletions.jsonl"
$meta=@{Managed=$true;Source=$id;Target=$Target;Schema='20261216150000_LibraryV5';Utc=[datetime]::UtcNow;Length=$journal.Length;Prefix=(Get-FileHash $journal).Hash}
# Byte-preserving pipes. Neither dump nor server errors enter the terminal.
$info=[Diagnostics.ProcessStartInfo]::new('docker')
$info.RedirectStandardOutput=$true
$info.RedirectStandardError=$true
$info.UseShellExecute=$false
$info.CreateNoWindow=$true
foreach($arg in @('--context','desktop-linux','exec','-u','postgres',$record.Container,'pg_dump','-Fc','-a','-n','sage','-T','sage.foundation','-T','sage.writer','-T','sage."__EFMigrationsHistory"','-d',$db)){$info.ArgumentList.Add($arg)}
$process=[Diagnostics.Process]::Start($info)
$errors=$process.StandardError.ReadToEndAsync()
$buffer=[IO.MemoryStream]::new()
try{
    $copy=$process.StandardOutput.BaseStream.CopyToAsync($buffer)
    if(!$process.WaitForExit(120000) -or !$copy.Wait(5000)){
        if(!$process.HasExited){$process.Kill()}
        throw 'Backup timed out. Existing copies retained. Check Docker responsiveness and available storage.'
    }
    if($process.ExitCode -or !$buffer.Length){throw 'Backup failed'}
    $protected=[Security.Cryptography.ProtectedData]::Protect($buffer.ToArray(),$null,'CurrentUser')
    Assert-BackupCapacity $disk.AvailableFreeSpace $protected.LongLength
    [IO.File]::WriteAllBytes("$prefix.partial",$protected)
    [IO.File]::Move("$prefix.partial","$prefix.sage")
} finally {$buffer.Dispose();$process.Dispose()}
$meta.Sha256=(Get-FileHash "$prefix.sage").Hash
$bytes=[Text.Encoding]::UTF8.GetBytes(($meta|ConvertTo-Json -Compress))
[IO.File]::WriteAllBytes("$prefix.pending",[Security.Cryptography.ProtectedData]::Protect($bytes,$null,'CurrentUser'))
[IO.File]::Move("$prefix.pending","$prefix.manifest")
$null=Read-VerifiedCopy (Get-Item "$prefix.manifest") $id
"Verified backup $key"
# Only rotate copies created under this managed policy. Historical copies and volumes are untouched.
foreach($entry in (Get-ChildItem $folder -Filter '*.manifest' -File)){
    if($entry.BaseName -eq $key){continue}
    $copy=Read-VerifiedCopy $entry $id
    if($copy.psobject.Properties.Name -contains 'Managed' -and $copy.Managed -eq $true -and
        (Test-ExpiredCopy ([datetime]::UtcNow) $copy.Utc)){
        Remove-Item -LiteralPath (Join-Path $folder ($entry.BaseName+'.sage'))
        Remove-Item -LiteralPath $entry.FullName
    }
}
