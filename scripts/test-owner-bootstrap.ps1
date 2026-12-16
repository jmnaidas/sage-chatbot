param([Parameter(Mandatory)][ValidatePattern('^test[a-f0-9]{12}$')][string]$Target)
. "$PSScriptRoot/db-common.ps1"
Initialize-Target $Target
Assert-Deployment
if(!$running -or !$publishing -or $record.Port -eq 55432){throw 'Disposable deployment required'}
if(!(Test-Path "$dir/synthetic.bin")){Save-Login synthetic ("Aa!2"+(New-LoginSecret))}
$tool=(Resolve-Path "$PSScriptRoot/../tools/Sage.Migrate/bin/Debug/net10.0/Sage.Migrate.dll").Path
function Start-Setup {
    $info=[Diagnostics.ProcessStartInfo]::new('dotnet')
    $info.UseShellExecute=$false
    $info.CreateNoWindow=$true
    $info.RedirectStandardInput=$true
    foreach($arg in $tool,$Target,'--provision',$id){$info.ArgumentList.Add($arg)}
    $proc=[Diagnostics.Process]::Start($info)
    $proc.StandardInput.WriteLine((Read-Login migrator))
    $proc.StandardInput.WriteLine((Read-Login synthetic))
    $proc.StandardInput.Close()
    $proc
}
$first=Start-Setup
$second=Start-Setup
$first.WaitForExit()
$second.WaitForExit()
$codes=($first.ExitCode,$second.ExitCode | Sort-Object) -join ','
if($codes -ne '0,3'){throw "Expected one winner and one refusal. Actual $codes"}
$counts=Invoke-Engine exec -u postgres $record.Container psql -XAt -d $db -c 'SELECT (SELECT count(*) FROM sage."AspNetUsers"),(SELECT count(*) FROM sage.workspace),(SELECT count(*) FROM sage.membership)'
if($counts -ne '1|1|1'){throw 'Owner invariant failed'}
'One provisioning winner, one refusal, one owner, workspace and membership.'
