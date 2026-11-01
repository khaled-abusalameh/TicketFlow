param([Parameter(Mandatory)][ValidateSet('Api','Worker','Rabbit','Redis')][string]$Service,[string]$Root='E:\TicketFlow')
. (Join-Path $PSScriptRoot 'local-env.ps1') -Root $Root
switch($Service){
  'Rabbit' { Set-Location (Join-Path $Root 'data\rabbitmq'); & (Join-Path $Root 'tooling\rabbitmq\rabbitmq_server-4.4.0\sbin\rabbitmq-server.bat') }
  'Redis' { Set-Location (Join-Path $Root 'data\redis'); & (Join-Path $Root 'tooling\redis-local\redis-server.exe') (Join-Path $Root 'data\redis\redis.conf') }
  'Api' { Set-Location (Join-Path $Root 'repo'); & (Join-Path $Root 'tooling\dotnet\dotnet.exe') (Join-Path $Root 'repo\src\TicketFlow.Api\bin\Release\net10.0\TicketFlow.Api.dll') }
  'Worker' { Set-Location (Join-Path $Root 'repo'); & (Join-Path $Root 'tooling\dotnet\dotnet.exe') (Join-Path $Root 'repo\src\TicketFlow.Worker\bin\Release\net10.0\TicketFlow.Worker.dll') }
}
exit $LASTEXITCODE
