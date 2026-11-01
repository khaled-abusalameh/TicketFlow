param([string]$Root='E:\TicketFlow',[switch]$AcceptSqlDeveloperEula)
$ErrorActionPreference='Stop'
if(!$AcceptSqlDeveloperEula){throw 'Review SQL Server Developer terms, then explicitly pass -AcceptSqlDeveloperEula.'}
if($IsWindows -and [IO.Path]::GetPathRoot([IO.Path]::GetFullPath($Root)) -ne 'E:\'){throw 'All local project assets must be on E:.'}
$secrets=Join-Path $Root 'work/compose-secrets'
$data=Join-Path $Root 'data/compose'
New-Item -ItemType Directory -Force $secrets,$data | Out-Null
if($IsWindows){
  $principal=[Security.Principal.WindowsIdentity]::GetCurrent().Name
  & icacls.exe $secrets /inheritance:r /grant:r ($principal+':(OI)(CI)F') | Out-Null
  if($LASTEXITCODE -ne 0){throw 'Cannot protect local secrets'}
} else { & chmod 700 $secrets }
function Secret([string]$Name,[string]$Value){
  $path=Join-Path $secrets $Name
  if(!(Test-Path -LiteralPath $path)){[IO.File]::WriteAllText($path,$Value)}
  return [IO.File]::ReadAllText($path)
}
function RandomHex { [Convert]::ToHexString([Security.Cryptography.RandomNumberGenerator]::GetBytes(32)) }
$sql=Secret 'sql-password' ('Tf9!'+(RandomHex))
$redis=Secret 'redis-password' (RandomHex)
$rabbit=Secret 'rabbit-password' (RandomHex)
Secret 'sql-connection' "Server=sql;Database=TicketFlow_Compose;User Id=sa;Password=$sql;Encrypt=true;TrustServerCertificate=true" | Out-Null
Secret 'redis-connection' "redis:6379,password=$redis,abortConnect=false" | Out-Null
Secret 'rabbit-connection' "amqp://ticketflow:$rabbit@rabbitmq:5672/ticketflow" | Out-Null
Secret 'jwt-key' ([Convert]::ToBase64String([Security.Cryptography.RandomNumberGenerator]::GetBytes(64))) | Out-Null
Secret 'redis-config' "bind 0.0.0.0`nprotected-mode yes`nrequirepass $redis`nsave `"`"`nappendonly no`n" | Out-Null
# Secrets are read-only mounts. Parent directory is owner-only on the host;
# files must remain readable by non-root container users.
if(!$IsWindows){Get-ChildItem -LiteralPath $secrets -File | ForEach-Object { & chmod 644 $_.FullName }}
$envFile=Join-Path $Root 'work/compose.env'
$text="TICKETFLOW_SECRETS_ROOT=$($secrets -replace '\\','/')`nTICKETFLOW_DATA_ROOT=$($data -replace '\\','/')`nTICKETFLOW_ACCEPT_SQL_EULA=Y`n"
[IO.File]::WriteAllText($envFile,$text)
Write-Output "Compose configuration ready: $envFile (existing credentials preserved)"
