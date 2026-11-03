param([Parameter(Mandatory)][Guid]$UserId, [switch]$Compose)
$ErrorActionPreference='Stop'
# Test infrastructure only: no HTTP privilege-grant endpoint. Requires local SQL/container operator access.
# Only generated example.test accounts are eligible. Never use this script for real users.
$query="SET NOCOUNT ON; UPDATE dbo.Users SET Role='Organizer', IsAdministrator=1 WHERE Id='$UserId' AND Email LIKE '%@EXAMPLE.TEST'; IF @@ROWCOUNT <> 1 THROW 51000, 'Fixture account not found', 1;"
if ($Compose) {
    if (!$env:COMPOSE_ENV) { throw 'COMPOSE_ENV is required.' }
    docker compose --project-directory (Split-Path $PSScriptRoot) --env-file $env:COMPOSE_ENV exec -T sql bash -c 'SQLCMDPASSWORD="$(cat /run/secrets/sql-password)" /opt/mssql-tools18/bin/sqlcmd -S localhost -U sa -C -d TicketFlow_Compose -b -Q "$1"' fixture $query
} else {
    sqlcmd -S '.\SQL2022' -E -C -d TicketFlow_Local -b -Q $query
}
if ($LASTEXITCODE -ne 0) { throw 'Fixture provisioning failed.' }
