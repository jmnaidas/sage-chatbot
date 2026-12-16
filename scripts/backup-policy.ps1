function Test-BackupDue([datetime]$Now,[datetime]$Last) {
    $Now-$Last -ge [timespan]::FromHours(23)
}
function Test-ExpiredCopy([datetime]$Now,[datetime]$Created) {
    $Now-$Created -ge [timespan]::FromDays(30)
}
function Read-VerifiedCopy($entry,$installation){
    if($entry.Name -notmatch '^[0-9a-f]{32}\.manifest$' -or $entry.Attributes.HasFlag([IO.FileAttributes]::ReparsePoint)){throw 'Unrecognized backup metadata'}
    $data=[Security.Cryptography.ProtectedData]::Unprotect([IO.File]::ReadAllBytes($entry.FullName),$null,'CurrentUser')
    $meta=[Text.Encoding]::UTF8.GetString($data)|ConvertFrom-Json
    $archive=Get-Item -LiteralPath (Join-Path $entry.DirectoryName ($entry.BaseName+'.sage'))
    if($archive.Attributes.HasFlag([IO.FileAttributes]::ReparsePoint) -or $meta.Source -ne $installation -or
        $meta.Sha256 -ne (Get-FileHash -LiteralPath $archive.FullName).Hash){throw 'Backup checksum failed'}
    $meta
}

function Assert-BackupCapacity([long]$Available,[long]$Required){
    if($Required -lt 0 -or $Available -lt (64MB+$Required)){throw 'Insufficient backup space. Existing copies retained.'}
}
