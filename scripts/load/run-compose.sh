#!/usr/bin/env bash
set -euo pipefail
mkdir -p artifacts/k6 "$RUNNER_TEMP/k6"
release=https://github.com/grafana/k6/releases/download/v2.3.0
curl --fail -L "$release/k6-v2.3.0-linux-amd64.tar.gz" -o "$RUNNER_TEMP/k6/k6-v2.3.0-linux-amd64.tar.gz"
curl --fail -L "$release/k6-v2.3.0-checksums.txt" -o "$RUNNER_TEMP/k6/checksums.txt"
(cd "$RUNNER_TEMP/k6" && grep ' k6-v2.3.0-linux-amd64.tar.gz$' checksums.txt | sha256sum -c -)
tar -xzf "$RUNNER_TEMP/k6/k6-v2.3.0-linux-amd64.tar.gz" -C "$RUNNER_TEMP/k6"
export DOTNET_ENVIRONMENT=Development
export ConnectionStrings__Sql="Server=127.0.0.1,14337;Database=TicketFlow_Compose;User Id=sa;Password=$(cat "$TICKETFLOW_ROOT/work/compose-secrets/sql-password");Encrypt=true;TrustServerCertificate=true"
export Jwt__SigningKey="$(cat "$TICKETFLOW_ROOT/work/compose-secrets/jwt-key")"
export FIXTURE="$RUNNER_TEMP/private-load-fixture.json"
export BASE_URL=http://127.0.0.1:8087
export SUMMARY="$PWD/artifacts/k6/summary.json"
dotnet restore tools/TicketFlow.LoadFixture --locked-mode
dotnet build tools/TicketFlow.LoadFixture -c Release --no-restore
dotnet run --project tools/TicketFlow.LoadFixture -c Release --no-build -- seed "$FIXTURE"
lscpu > artifacts/k6/cpu.txt
uname -a > artifacts/k6/os.txt
set +e
"$RUNNER_TEMP/k6/k6-v2.3.0-linux-amd64/k6" run --out json=artifacts/k6/metrics.json scripts/load/booking.js > artifacts/k6/k6.log 2>&1
load_exit=$?
set -e
dotnet run --project tools/TicketFlow.LoadFixture -c Release --no-build -- verify "$FIXTURE"
cp "$FIXTURE.proof.json" artifacts/k6/sql-proof.json
gzip artifacts/k6/metrics.json
unset Jwt__SigningKey ConnectionStrings__Sql
exit "$load_exit"
