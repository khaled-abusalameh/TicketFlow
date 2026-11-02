param([string]$Root='E:\TicketFlow')
$ErrorActionPreference='Stop'
. (Join-Path $Root 'work\env.ps1')
$env:PLAYWRIGHT_BROWSERS_PATH=Join-Path $Root 'tooling\playwright'
$env:ConnectionStrings__Sql='Server=.\SQL2022;Database=TicketFlow_Local;Integrated Security=true;Encrypt=true;TrustServerCertificate=true'
$env:ConnectionStrings__Redis='127.0.0.1:6387,abortConnect=false'
$env:ConnectionStrings__Rabbit='amqp://guest:guest@127.0.0.1:5677/ticketflow-local'
$env:ASPNETCORE_ENVIRONMENT='Development'
$env:DOTNET_ENVIRONMENT='Development'
$env:ASPNETCORE_URLS='http://127.0.0.1:5057'
$env:Payments__FailureProbability='0'
$env:ERLANG_HOME=Join-Path $Root 'tooling\erlang-29.1.2'
$env:ERL_EPMD_ADDRESS='127.0.0.1'
$env:ERL_EPMD_PORT='43699'
# Erlang on Windows appends its own -home argument. Use a project-owned
# arguments file for the cookie so no cookie is read or created on C:.
$env:ERL_FLAGS='-args_file "'+((Join-Path $Root 'data\rabbitmq\erlang.args') -replace '\\','/')+'"'
$env:RABBITMQ_BASE=Join-Path $Root 'data\rabbitmq'
$env:RABBITMQ_CONFIG_FILE=Join-Path $Root 'data\rabbitmq\rabbitmq'
$env:RABBITMQ_LOG_BASE=Join-Path $Root 'data\rabbitmq\log'
$env:RABBITMQ_MNESIA_BASE=Join-Path $Root 'data\rabbitmq\mnesia'
$env:RABBITMQ_NODENAME='ticketflow@localhost'
$env:RABBITMQ_DIST_PORT='25677'
$env:RABBITMQ_SERVER_ADDITIONAL_ERL_ARGS='+S 2:2 -kernel inet_dist_use_interface {127,0,0,1}'
$keyPath=Join-Path $Root 'work\local-api-key.dpapi'
if(!(Test-Path -LiteralPath $keyPath)){throw 'Run scripts/initialize-local-services.ps1 first.'}
$key=[Security.Cryptography.ProtectedData]::Unprotect([IO.File]::ReadAllBytes($keyPath),$null,[Security.Cryptography.DataProtectionScope]::CurrentUser)
$env:Jwt__SigningKey=[Convert]::ToBase64String($key)
