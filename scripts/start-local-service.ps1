param([Parameter(Mandatory)][ValidateSet('Api','Worker','Rabbit','Redis')][string]$Service,[string]$Root='E:\TicketFlow')
$ErrorActionPreference='Stop'
$log=Join-Path $Root 'work\local-services'
New-Item -ItemType Directory -Force $log | Out-Null
$pidPath=Join-Path $log ($Service+'.pid')
$runner=Join-Path $PSScriptRoot 'run-local-service.ps1'
if(Test-Path -LiteralPath $pidPath){
  $running=Get-CimInstance Win32_Process -Filter ('ProcessId='+[int]([IO.File]::ReadAllText($pidPath)))
  if($running -and $running.CommandLine.Contains($runner,[StringComparison]::OrdinalIgnoreCase) -and $running.CommandLine -like ('*-Service '+$Service+'*')){ Write-Output "$Service already running"; exit }
}
$arguments='-NoProfile -NonInteractive -File "'+$runner+'" -Service '+$Service+' -Root "'+$Root+'"'
$process=Start-Process -FilePath (Get-Command pwsh).Source -ArgumentList $arguments -WorkingDirectory (Join-Path $Root 'repo') -WindowStyle Hidden -RedirectStandardOutput (Join-Path $log ($Service+'.out.log')) -RedirectStandardError (Join-Path $log ($Service+'.err.log')) -PassThru
[IO.File]::WriteAllText($pidPath,[string]$process.Id)
Write-Output "$Service started (PID $($process.Id)); logs: $log"
