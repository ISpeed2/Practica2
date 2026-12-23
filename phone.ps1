param(
    [Parameter(Mandatory)][ipaddress]$PhoneIp,
    [Parameter(Mandatory)][ipaddress]$ComputerIp
)
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
$root = "$env:LOCALAPPDATA\SkladDev"
$env:Path = "$root\sdk;$env:LOCALAPPDATA\Programs\DockerDesktop\resources\bin;$env:Path"
$local = $ComputerIp.ToString()
$phone = $PhoneIp.ToString()
foreach ($ip in @($local,$phone)) {
    if ($ip -notmatch '^(10\.|192\.168\.|172\.(1[6-9]|2[0-9]|3[01])\.)') {throw 'Use private IPv4 addresses'}
}
if ($local -eq $phone) {throw 'Use different addresses'}
$nic = Get-NetIPAddress -IPAddress $local -AddressFamily IPv4
$index = [int]$nic.InterfaceIndex
$rule = 'SkladPhone8081'
$existing = Get-NetFirewallRule -Name $rule -ErrorAction SilentlyContinue
$old = if ($existing) { ($existing | Get-NetFirewallAddressFilter).RemoteAddress }
if ($old -and ($old.Count -ne 1 -or $old -notmatch '^\d+\.\d+\.\d+\.\d+$')) {throw 'Unexpected firewall rule'}
$old = [string]$old
$listener = Get-NetTCPConnection -LocalPort 8081 -State Listen -ErrorAction SilentlyContinue
if ($listener) {
    $process = Get-CimInstance Win32_Process -Filter "ProcessId=$($listener.OwningProcess)"
    if ($process.Name -ne 'dotnet.exe' -or !$process.CommandLine.Replace('/','\').Contains("$root\relay\PhoneRelay.dll")) {
        throw 'Port 8081 is occupied by another application'
    }
}
docker compose -f docker-compose.yml -f compose.phone.yml up -d --wait
if ($LASTEXITCODE) {throw 'Docker startup failed'}
function Read-PhoneRole([ipaddress]$address) {
    $role = docker compose exec -T db psql -U sklad_owner -d sklad -Atc "select role from ip_access where ip='$address'"
    if ($LASTEXITCODE) {throw 'Cannot read IP list'}
    return $role
}
$role = Read-PhoneRole $phone
if ($role -and $role -ne 'client') {throw 'Address is blocked or reserved for an administrator'}
$url = 'http://127.0.0.1:8080/Access'
$page = Invoke-WebRequest $url -UseBasicParsing -SessionVariable session
$token = [regex]::Match($page.Content,'name="__RequestVerificationToken" type="hidden" value="([^"]+)"').Groups[1].Value
if (!$token) {throw 'Cannot open access management'}
function Submit-PhoneRole($operation,$address) {
    $form = @{ip=$address; role='client'; device='Phone'; hours=24; __RequestVerificationToken=$token}
    $null = Invoke-WebRequest "$url/$operation" -UseBasicParsing -WebSession $session -Method Post -Body $form
}
dotnet build tools/PhoneRelay.cs -c Release -o "$root\relay-build"
if ($LASTEXITCODE) {throw 'Relay build failed'}
$firewall = "New-NetFirewallRule -Name $rule -DisplayName $rule -Direction Inbound -Protocol TCP -LocalAddress $local -RemoteAddress $phone -LocalPort 8081 -Action Allow"
if ($existing) {
    $firewall = "Set-NetFirewallRule -Name $rule -LocalAddress $local -RemoteAddress $phone -Profile Any -Enabled True"
}
$result = Start-Process powershell.exe -Verb RunAs -WindowStyle Hidden -Wait -PassThru -ArgumentList "-NoProfile -Command `"$firewall -InterfaceAlias (Get-NetAdapter -InterfaceIndex $index).Name -ErrorAction Stop`""
if ($result.ExitCode) {throw 'Firewall update failed'}
if ($listener) {Stop-Process -Id $process.ProcessId -ErrorAction Stop}
if ($old -and $old -ne $phone -and (Read-PhoneRole $old) -eq 'client') {
    Submit-PhoneRole Revoke $old
    if (Read-PhoneRole $old) {throw 'Old address not revoked'}
}
if ($role -eq 'client') {Submit-PhoneRole Revoke $phone}
Submit-PhoneRole Grant $phone
if ((Read-PhoneRole $phone) -ne 'client') {throw 'Phone access not granted'}
New-Item -ItemType Directory -Force "$root\relay" | Out-Null
Copy-Item "$root\relay-build\*" "$root\relay" -Force
$relay = Start-Process dotnet -ArgumentList "`"$root\relay\PhoneRelay.dll`" $local $phone" -WindowStyle Hidden -PassThru
Start-Sleep -Seconds 1
if ($relay.HasExited) {throw 'Relay failed to start'}
Write-Output "Phone: http://${local}:8081/Catalog (24 hours)"
