param([switch]$Check)
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
$root = "$env:LOCALAPPDATA\SkladDev"
$env:Path = "$root\sdk;$root\pgsql\bin;$env:Path"
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$dataDir = "$root\data"
$key = "$root\local-password"
$env:PGPORT = '55432'
$env:PGHOST = '127.0.0.1'
$env:PGUSER = 'sklad_owner'
if (!(Test-Path $key)) {
    [guid]::NewGuid().ToString('N') | Set-Content $key -Encoding ascii
}
$env:PGPASSWORD = (Get-Content $key -Raw).Trim()
if (!(Test-Path "$dataDir\PG_VERSION")) {
    initdb -D $dataDir -U sklad_owner -A scram-sha-256 --pwfile=$key -E UTF8 --locale=C
    if ($LASTEXITCODE) {throw 'initdb failed'}
}
pg_ctl status -D $dataDir
if ($LASTEXITCODE) {
    pg_ctl start -D $dataDir -l "$root\postgres.log" -o "-h 127.0.0.1 -p 55432" -w
    if ($LASTEXITCODE) {throw 'Postgres startup failed'}
}
$exists = psql -X -d postgres -Atc "select 1 from pg_database where datname='sklad'"
if ($LASTEXITCODE) {throw 'Connection failed'}
if (!$exists) { createdb sklad; if ($LASTEXITCODE) {throw 'createdb failed'} }
psql -X -d sklad -v ON_ERROR_STOP=1 -f Sklad/Data/schema.sql
if ($LASTEXITCODE) {throw 'Schema failed'}
$env:ConnectionStrings__Sklad = "Host=127.0.0.1;Port=55432;Database=sklad;Username=sklad_owner;Password=$env:PGPASSWORD"
dotnet build Sklad
if ($LASTEXITCODE) {throw 'Build failed'}
$url = 'http://127.0.0.1:5180'
if (!$Check) { dotnet run --project Sklad --no-build --no-launch-profile --urls $url; return }
$process = Start-Process dotnet -ArgumentList 'bin/Debug/net10.0/Sklad.dll','--urls',$url -WorkingDirectory "$PSScriptRoot\Sklad" -WindowStyle Hidden -PassThru -RedirectStandardOutput "$root\check.log"
try {
    Start-Sleep -Seconds 3
    if ($process.HasExited) {throw 'App exited'}
    $response = Invoke-WebRequest $url -UseBasicParsing
    if ($response.Content -notmatch 'PostgreSQL') {throw 'Page check failed'}
    $response.StatusCode
    psql -X -d sklad -c '\dt'
} finally { if (!$process.HasExited) {$process.Kill()} }
