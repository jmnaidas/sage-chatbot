#requires -Version 7.4
$ErrorActionPreference='Stop'
$exe=Join-Path $PSScriptRoot '../src/Sage.Worker/bin/Debug/net10.0-windows/Sage.Worker.exe'
function Check-Input($kind,[byte[]]$bytes,$expected){
    $info=[Diagnostics.ProcessStartInfo]::new($exe,"--parse $kind")
    $info.UseShellExecute=$false
    $info.CreateNoWindow=$true
    $info.RedirectStandardInput=$true
    $info.RedirectStandardOutput=$true
    $proc=[Diagnostics.Process]::Start($info)
    try{
        $read=$proc.StandardOutput.ReadToEndAsync()
        $proc.StandardInput.BaseStream.Write($bytes)
        $proc.StandardInput.Close()
        if(!$proc.WaitForExit(8000)){throw 'Timeout'}
        if($proc.ExitCode -ne $expected){throw "Unexpected parser exit $($proc.ExitCode) expected $expected"}
        "PASS $kind exit $expected"
    }finally{if(!$proc.HasExited){$proc.Kill($true)};$proc.Dispose()}
}
function Make-Archive($path,$body){
    $stream=[IO.MemoryStream]::new()
    $zip=[IO.Compression.ZipArchive]::new($stream,'Create',$true)
    foreach($entry in @('[Content_Types].xml','word/document.xml',$path)){
        $writer=[IO.StreamWriter]::new($zip.CreateEntry($entry).Open())
        $writer.Write($(if($entry -eq $path){$body}else{'<xml/>'}))
        $writer.Dispose()
    }
    $zip.Dispose()
    return ,$stream.ToArray()
}
Check-Input .txt ([byte[]](255,0)) 4
Check-Input .txt ([Text.Encoding]::UTF8.GetBytes('a'*910000)) 4
Check-Input .pdf ([Text.Encoding]::ASCII.GetBytes('%PDF-1.7 invalid')) 4
Check-Input .docx ([byte[]](80,75,3,4)) 4
Check-Input .docx (Make-Archive '../outside' 'example') 7
Check-Input .docx (Make-Archive 'word/bloat' ('x'*1100000)) 7
Check-Input .docx (Make-Archive '_rels/.rels' '<Relationships><Relationship TargetMode="External" Target="https://invalid.example/"/></Relationships>') 7
Check-Input .docx (Make-Archive 'word/macro.bin' 'inert') 7
Check-Input .txt ([Text.Encoding]::UTF8.GetBytes('Ordinary notes')) 0
