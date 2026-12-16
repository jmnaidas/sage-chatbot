#requires -Version 7.4
param([Parameter(Mandatory)][string]$Target)
. "$PSScriptRoot/db-common.ps1"
Initialize-Target $Target
Assert-Deployment
if(!$running -or !$publishing){throw 'Inactive deployment'}
if((Invoke-Engine exec -u postgres $record.Container psql -XAt -d $db -c 'SELECT installation FROM sage_guard.target WHERE db=current_database()') -ne $id){throw 'Marker'}
if($image -ne $currentImage){throw 'Preserve legacy deployment. Use an isolated new installation for upgrades.'}
$files=@{
 'lib/postgresql/vector.so'='1DD9F7564AA3E2765AE9CFCFC2E845E5655576B23D242EBDD92BEDFC23023642'
 'share/postgresql/extension/vector.control'='9F7D0FCADA5E68AA41ADF9D5B3AB3FD43C83F2EDD462C391A0F715D72A9941EC'
 'share/postgresql/extension/vector--0.8.7.sql'='A4CECA5931CB614B40BEC09CE6994A57058513D9AF612C15B1458A338134609D'
}
foreach($file in $files.Keys){
    $path="$PSScriptRoot/../.local/batch3/extension/usr/local/$file"
    if((Get-FileHash $path).Hash -ne $files[$file]){throw 'Artifact mismatch'}
    $dest="/usr/local/$file"
    docker --context desktop-linux exec $record.Container test -e $dest
    if($LASTEXITCODE -eq 1){Invoke-Engine cp $path "$($record.Container):$dest"|Out-Null}
    if((Invoke-Engine exec $record.Container sha256sum $dest).Split(' ')[0] -ne $files[$file]){throw 'Container mismatch'}
    Invoke-Engine exec $record.Container chmod 644 $dest
}
Invoke-AdminSql $record.Container "BEGIN;CREATE SCHEMA IF NOT EXISTS sage_vector AUTHORIZATION postgres;REVOKE ALL ON SCHEMA sage_vector FROM PUBLIC;CREATE EXTENSION IF NOT EXISTS vector WITH SCHEMA sage_vector VERSION '0.8.7';GRANT USAGE ON SCHEMA sage_vector TO sage_reader,sage_cleanup,$mig;COMMIT;"
Invoke-Engine exec -u postgres $record.Container psql -XAt -d $db -c "SELECT extversion,sage_vector.vector_dims('[1,2]'::sage_vector.vector) FROM pg_extension WHERE extname='vector'"
