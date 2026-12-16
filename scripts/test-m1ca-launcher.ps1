#requires -Version 7.4
$ErrorActionPreference='Stop'
if ([Net.NetworkInformation.IPGlobalProperties]::GetIPGlobalProperties().GetActiveTcpListeners().Port -contains 7243) {throw 'Port occupied'}
$cert=Get-ChildItem Cert:\CurrentUser\My | Where-Object {
    $_.Subject -eq 'CN=localhost' -and $_.HasPrivateKey -and $_.Extensions.Oid.Value -contains '1.3.6.1.4.1.311.84.1.1'
} | Sort-Object NotAfter -Descending | Select-Object -First 1
if(!$cert){throw 'HTTPS development certificate required'}
Add-Type -Path "$PSScriptRoot/HealthFixture.cs"
$ok='{"service":"sage-m1c","databaseReady":true,"assetsReady":true,"simulated":true}'
function Test-HealthResponse($body,$status='200 OK',$provider='deterministic',$expected=$false,$certificate=$cert) {
    $task=[SageHealthFixture]::Serve($certificate,$status,$body)
    $accepted=$false
    try { & "$PSScriptRoot/start-desktop.ps1" -ExpectedProvider $provider -CheckOnly; $accepted=$true } catch {}
    try {$null=$task.GetAwaiter().GetResult()} catch {if($certificate -eq $cert){throw}}
    if($accepted -ne $expected){throw 'Health assertion failed'}
}
Test-HealthResponse $ok -expected $true
Test-HealthResponse ($ok.Replace('m1c','m1b'))
Test-HealthResponse ($ok.Replace('"databaseReady":true,',''))
Test-HealthResponse ($ok.Replace('true','"true"'))
Test-HealthResponse ($ok.Replace('assetsReady":true','assetsReady":false'))
Test-HealthResponse ($ok.Replace('databaseReady":true','databaseReady":false'))
Test-HealthResponse $ok -provider ollama
Test-HealthResponse $ok -status '302 Found'
Test-HealthResponse $ok -status '503 Unavailable'
$rsa=[Security.Cryptography.RSA]::Create(2048)
$req=[Security.Cryptography.X509Certificates.CertificateRequest]::new('CN=localhost',$rsa,'SHA256',[Security.Cryptography.RSASignaturePadding]::Pkcs1)
$untrusted=$req.CreateSelfSigned([DateTimeOffset]::UtcNow.AddMinutes(-1),[DateTimeOffset]::UtcNow.AddHours(1))
Test-HealthResponse $ok -certificate $untrusted
'10 launcher checks passed'
