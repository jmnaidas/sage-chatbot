#requires -Version 7.4
$ErrorActionPreference='Stop'
$base='postgres@sha256:af0fdbc877fc571fd90e131fc083cd84b6ab35e2123a34192592c016cffb8428'
$commit='f37c13f68b57d2c3472b2214fbcff699d6d34876'
$artifact=Join-Path $PSScriptRoot '../.local/batch3'
New-Item -ItemType Directory "$artifact/extension" -Force|Out-Null
if(!(Test-Path "$artifact/vector.tgz")){Invoke-WebRequest "https://codeload.github.com/pgvector/pgvector/tar.gz/$commit" -OutFile "$artifact/vector.tgz"}
if((Get-FileHash "$artifact/vector.tgz").Hash -ne '83D673C3B287CDDBF3879F86215F043F2C2B56C69D37B2A77504910DB1ED6E56'){throw 'Unexpected pgvector source'}
if((docker --context desktop-linux context inspect desktop-linux --format '{{.Endpoints.docker.Host}}') -cne 'npipe:////./pipe/dockerDesktopLinuxEngine'){throw 'Local engine required'}
if((docker --context desktop-linux image inspect $base --format '{{.Id}}' 2>$null) -ne $base.Split('@')[1]){
    docker --context desktop-linux pull $base
    if($LASTEXITCODE){throw 'PostgreSQL pull failed'}
}
$archive=(Resolve-Path "$artifact/vector.tgz").Path
$out=(Resolve-Path "$artifact/extension").Path
docker --context desktop-linux run --rm --pull never --mount "type=bind,src=$archive,dst=/tmp/source.tgz,readonly" --mount "type=bind,src=$out,dst=/export" --entrypoint sh $base -ec 'apk add --no-cache build-base >/dev/null; apk info -v build-base gcc musl-dev make; mkdir /tmp/v; cd /tmp/v; tar xzf /tmp/source.tgz --strip-components=1; make -s -j2 OPTFLAGS="" with_llvm=no; make -s install DESTDIR=/export with_llvm=no; cp LICENSE /export/pgvector-LICENSE'
if($LASTEXITCODE){throw 'Isolated build failed'}
foreach($file in 'lib/postgresql/vector.so','share/postgresql/extension/vector.control','share/postgresql/extension/vector--0.8.7.sql'){
    "$file $((Get-FileHash "$out/usr/local/$file").Hash)"
}
