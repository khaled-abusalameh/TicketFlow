param([switch]$SkipContainers)
$ErrorActionPreference = 'Stop'
if (-not $env:PLAYWRIGHT_BROWSERS_PATH) {
    $env:PLAYWRIGHT_BROWSERS_PATH = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../tooling/playwright'))
}
$testFilter = 'Category!=Benchmark&Category!=Load&Category!=Browser'
if ($SkipContainers) { $testFilter += '&Category!=Container' }
function Invoke-Check([scriptblock]$Command) { & $Command; if ($LASTEXITCODE -ne 0) { throw "Check failed: $Command" } }
Push-Location (Join-Path $PSScriptRoot '..')
try {
    Invoke-Check { dotnet restore --locked-mode --configfile NuGet.Config }
    Invoke-Check { dotnet build --no-restore -c Release }
    Invoke-Check { pwsh src/TicketFlow.Api/bin/Release/net10.0/playwright.ps1 install chromium --only-shell }
    Invoke-Check { dotnet test --no-build -c Release --filter $testFilter --logger trx }
    Invoke-Check { dotnet format --verify-no-changes --no-restore }
    Push-Location web
    try {
        Invoke-Check { npm ci }
        Invoke-Check { npm run lint }
        Invoke-Check { npm test -- --watch=false }
        Invoke-Check { npm run build }
    } finally { Pop-Location }
} finally { Pop-Location }
