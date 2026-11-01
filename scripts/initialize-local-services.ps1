param([string]$Root='E:\TicketFlow')
$ErrorActionPreference='Stop'
if(![IO.Path]::IsPathFullyQualified($Root) -or [IO.Path]::GetPathRoot($Root) -ne 'E:\'){throw 'Local project assets must stay on E:.'}
$broker=Join-Path $Root 'data\rabbitmq'
$cache=Join-Path $Root 'data\redis'
New-Item -ItemType Directory -Force $broker,$cache,(Join-Path $broker 'log'),(Join-Path $Root 'work') | Out-Null
function Write-NewFile([string]$Path,[string]$Content){
  if(!(Test-Path -LiteralPath $Path)){[IO.File]::WriteAllText($Path,$Content)}
}
Write-NewFile (Join-Path $broker 'rabbitmq.conf') @'
listeners.tcp.1 = 127.0.0.1:5677
default_vhost = ticketflow-local
loopback_users.guest = true
log.console = true
log.console.level = warning
log.file.level = warning
'@
$cachePath=$cache -replace '\\','/'
Write-NewFile (Join-Path $cache 'redis.conf') @"
bind 127.0.0.1
port 6387
dir "$cachePath"
dbfilename ticketflow.rdb
appendonly no
save ""
logfile "$cachePath/redis.log"
"@
$cookieFile=Join-Path $broker 'erlang.args'
Write-NewFile $cookieFile ('-setcookie '+[Convert]::ToHexString([Security.Cryptography.RandomNumberGenerator]::GetBytes(32)))
$principal=[Security.Principal.WindowsIdentity]::GetCurrent().Name
& icacls.exe $cookieFile /inheritance:r /grant:r ($principal+':F') | Out-Null
if($LASTEXITCODE -ne 0){throw 'Could not restrict the broker cookie to the current Windows user.'}
$keyPath=Join-Path $Root 'work\local-api-key.dpapi'
if(!(Test-Path -LiteralPath $keyPath)){
  $key=[Security.Cryptography.RandomNumberGenerator]::GetBytes(64)
  [IO.File]::WriteAllBytes($keyPath,[Security.Cryptography.ProtectedData]::Protect($key,$null,[Security.Cryptography.DataProtectionScope]::CurrentUser))
}
Write-Output 'Local configuration initialized; existing configuration and keys preserved.'
