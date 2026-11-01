param([Parameter(Mandatory)][ValidateSet('Api','Worker','Rabbit','Redis')][string]$Service,[string]$Root='E:\TicketFlow')
$ErrorActionPreference='Stop'
$pidPath=Join-Path $Root ('work\local-services\'+$Service+'.pid')
if(!(Test-Path -LiteralPath $pidPath)){Write-Output "$Service has no recorded process"; exit}
$servicePid=[int]([IO.File]::ReadAllText($pidPath))
$running=Get-CimInstance Win32_Process -Filter ('ProcessId='+$servicePid)
if(!$running){Write-Output "$Service already stopped"; exit}
$runner=Join-Path $PSScriptRoot 'run-local-service.ps1'
if(!$running.CommandLine.Contains($runner,[StringComparison]::OrdinalIgnoreCase) -or $running.CommandLine -notlike ('*-Service '+$Service+'*')){throw 'Recorded PID no longer belongs to this project service.'}
if($Service -eq 'Rabbit'){
  . (Join-Path $PSScriptRoot 'local-env.ps1') -Root $Root
  & (Join-Path $Root 'tooling\rabbitmq\rabbitmq_server-4.4.0\sbin\rabbitmqctl.bat') -q stop
} else {
  # Only the verified project wrapper and its descendants. SQL rolls back any
  # interrupted transaction; durable outbox/report work resumes on restart.
  & taskkill.exe /PID $servicePid /T /F
}
if($LASTEXITCODE -ne 0){throw "Could not stop $Service"}
