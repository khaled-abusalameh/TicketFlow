param([Parameter(Mandatory)][ValidatePattern('^[a-z0-9-]+$')][string]$Label, [string]$Root='E:\TicketFlow')
$ErrorActionPreference='Stop'
. (Join-Path $PSScriptRoot 'local-env.ps1') -Root $Root
$repo=Join-Path $Root 'repo'
$directory=Join-Path $Root ('work/measurement/k6-'+$Label)
if(Test-Path -LiteralPath $directory){throw 'Choose a new label: load fixtures and evidence are single-use.'}
New-Item -ItemType Directory -Path $directory | Out-Null
$env:BASE_URL='http://127.0.0.1:5057'
$env:FIXTURE=Join-Path $directory 'private-fixture.json'
$env:SUMMARY=Join-Path $directory 'summary.json'
Invoke-RestMethod ($env:BASE_URL+'/health/ready') | Out-Null
Push-Location $repo
try {
    dotnet run --project tools/TicketFlow.LoadFixture -c Release --no-build -- seed $env:FIXTURE
    if($LASTEXITCODE -ne 0){throw 'Load fixture failed'}
    $k6=Join-Path $Root 'tooling/k6-2.3.0/k6-v2.3.0-windows-amd64/k6.exe'
    & $k6 run --out ('json='+ (Join-Path $directory 'metrics.json')) scripts/load/booking.js *> (Join-Path $directory 'k6.log')
    $loadExit=$LASTEXITCODE
    dotnet run --project tools/TicketFlow.LoadFixture -c Release --no-build -- verify $env:FIXTURE
    if($LASTEXITCODE -ne 0){throw 'SQL load invariant failed'}
    if($loadExit -ne 0){throw "k6 failed with exit $loadExit; inspect the retained evidence"}
    Write-Output "PASS: k6 thresholds and direct SQL assertions. Evidence: $directory"
} finally {
    Pop-Location
    Remove-Item Env:FIXTURE,Env:SUMMARY,Env:Jwt__SigningKey -ErrorAction SilentlyContinue
}
