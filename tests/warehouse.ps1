# Run with PostgreSQL tools on PATH and PGHOST, PGPORT, PGUSER, PGPASSWORD configured.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Net.Http
$db = 'sklad_test_' + [guid]::NewGuid().ToString('N')
function Invoke-CheckSql([string]$sql) {
    $value = psql -X -At -d $db -v ON_ERROR_STOP=1 -c $sql
    if ($LASTEXITCODE) {throw $sql}
    return $value
}
function Assert-Value($actual, $expected) {
    if ("$actual" -ne "$expected") {throw "Expected $expected; got $actual"}
}
function Send-Operation($route,$body) {
    $content = [System.Net.Http.StringContent]::new("$body&__RequestVerificationToken=$token",[Text.Encoding]::UTF8,'application/x-www-form-urlencoded')
    return $client.PostAsync("$url/$route",$content)
}
function Confirm-Post($route,$body) {
    $reply = (Send-Operation $route $body).GetAwaiter().GetResult()
    Assert-Value ([int]$reply.StatusCode) 302
}
$old = $env:ConnectionStrings__Sklad
$server = $null
createdb $db
if ($LASTEXITCODE) {throw 'Cannot create test database'}
try {
    psql -X -q -d $db -v ON_ERROR_STOP=1 -f Sklad/Data/schema.sql
    if ($LASTEXITCODE) {throw 'Schema failed'}
    Invoke-CheckSql "insert into suppliers(inn,name,rating) values ('123','test',5)"
    $env:ConnectionStrings__Sklad="Host=$env:PGHOST;Port=$env:PGPORT;Database=$db;Username=$env:PGUSER;Password=$env:PGPASSWORD"
    $url='http://127.0.0.1:5187'
    $server=Start-Process dotnet -ArgumentList 'bin/Release/net10.0/Sklad.dll','--urls',$url -WorkingDirectory "$PWD\Sklad" -WindowStyle Hidden -PassThru -RedirectStandardOutput "$env:TEMP\$db.log"
    Start-Sleep -Seconds 3
    if ($server.HasExited) {throw 'Server stopped'}
    $handler=[System.Net.Http.HttpClientHandler]::new()
    $handler.AllowAutoRedirect=$false
    $client=[System.Net.Http.HttpClient]::new($handler)
    $html=$client.GetStringAsync("$url/Products").GetAwaiter().GetResult()
    $token=[regex]::Match($html,'name="__RequestVerificationToken" type="hidden" value="([^"]+)"').Groups[1].Value
    if (!$token) {throw 'Missing token'}
    $fields='sku=ART-1234&category=test&unit=pcs&supplierId=1&lastDelivery=2025-01-01'
    Confirm-Post Products/Create "$fields&name=first&stock=1&price=10.55"
    Assert-Value (Invoke-CheckSql "select stock from products") 1
    Confirm-Post Products/Edit "$fields&id=1&name=second"
    Assert-Value (Invoke-CheckSql "select name from products") second
    Confirm-Post Stock/Receive 'productId=1&quantity=4'
    Assert-Value (Invoke-CheckSql 'select stock from products') 5
    Confirm-Post Stock/WriteOff 'productId=1&quantity=6'
    Assert-Value (Invoke-CheckSql 'select stock from products') 5
    Confirm-Post Stock/WriteOff 'productId=1&quantity=4'
    Confirm-Post Stock/ChangePrice 'productId=1&price=17,25'
    Confirm-Post Stock/ChangePrice 'productId=1&price=0'
    Assert-Value (Invoke-CheckSql 'select price from products') '17.25'
    Assert-Value (Invoke-CheckSql 'select stock from products') 1
    $a=Send-Operation Reservations/Create 'productId=1&quantity=1'
    $b=Send-Operation Reservations/Create 'productId=1&quantity=1'
    foreach ($request in @($a,$b)) {Assert-Value ([int]$request.GetAwaiter().GetResult().StatusCode) 302}
    Assert-Value (Invoke-CheckSql 'select stock from products') 0
    Assert-Value (Invoke-CheckSql 'select count(*) from reservations') 1
    Invoke-CheckSql "do `$`$ begin insert into reservations(product_id,client_ip,quantity) values(1,'127.0.0.1',1); raise exception 'Unexpected reservation'; exception when sqlstate 'P1001' then null; end; `$`$;"
    Confirm-Post Products/Delete 'id=1'
    Assert-Value (Invoke-CheckSql 'select count(*) from products') 1
    Confirm-Post Products/Create "$($fields.Replace('1234','4321'))&name=third&stock=0&price=1"
    Assert-Value (Invoke-CheckSql 'select count(*) from products') 2
    Confirm-Post Products/Delete 'id=2'
    Assert-Value (Invoke-CheckSql 'select count(*) from products') 1
    'PASS: CRUD, stock, price, concurrent reservations, direct zero-stock insert, FK protection'
} finally {
    if ($server -and !$server.HasExited) {$server.Kill(); $server.WaitForExit()}
    $env:ConnectionStrings__Sklad=$old
    dropdb $db
}
