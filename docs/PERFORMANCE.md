# Reproducing the named measurement tools

These are bounded development experiments. Results, raw files, environment and limitations are in [evidence 010](evidence/010-measurements.md). Run measurements separately; concurrent mutation analysis, builds or another load generator would distort timings.

## Pinned tools

| Tool | Version | Source and license |
| --- | --- | --- |
| Stryker.NET | 5.0.0 | NuGet local-tool manifest; Apache-2.0 license included in package; [configuration](https://stryker-mutator.io/docs/stryker-net/configuration/) |
| BenchmarkDotNet | 0.15.8 | Exact package and lockfile; MIT; [NuGet](https://www.nuget.org/packages/BenchmarkDotNet/0.15.8), [memory diagnoser](https://benchmarkdotnet.org/articles/configs/diagnosers.html) |
| k6 | 2.3.0 | Unmodified standalone CLI, not linked into the product; [release](https://github.com/grafana/k6/releases/tag/v2.3.0), [AGPL-3.0 license](https://github.com/grafana/k6/blob/v2.3.0/LICENSE.md) |

The Windows k6 archive was checked against the release checksum: SHA-256 `112276d495e5741c968e2bc09ea6196099c1275bd6db9ee0875d173c7148ce43`. The Linux archive checksum is `39c3117b6af817592dcd0ce4242105c0a7af10948c2a425306f0be8f7a8a8ab1`; the CI script checks the published checksums before extraction. Tool binaries, package caches, private fixtures and temporary output stay under `E:\TicketFlow` locally. The resolved dependency and deployed-image inventory is now available in [SECURITY_INVENTORY.md](SECURITY_INVENTORY.md).

## Mutation analysis

```powershell
. E:\TicketFlow\work\env.ps1
Set-Location E:\TicketFlow\repo
dotnet tool restore
Set-Location tests\TicketFlow.UnitTests
dotnet stryker --output E:\TicketFlow\work\measurement\mutation-new
```

All handwritten Domain sources are in scope, using the unit test project. There are no project-specific mutation exclusions. The final gate is high 80 / low 75 / break 75; below 75 fails. Scores below 100 do not certify an absence of bugs. Reports include surviving, uncovered, ignored and non-compiling mutations. Stryker's built-in block filter remains enabled in both measurements.

## Cache decode microbenchmark

```powershell
. E:\TicketFlow\work\env.ps1
Set-Location E:\TicketFlow\repo
dotnet restore --locked-mode
dotnet run --project benchmarks/TicketFlow.Benchmarks -c Release --no-restore
```

BenchmarkDotNet uses separate benchmark processes, one launch, three warmup iterations and ten measurement iterations, with MemoryDiagnoser and full JSON export. It compares the previous `RedisValue.ToString()` decode with direct UTF-8 deserialization of the same bytes. Setup checks equivalent results. The fixture has 500 or 5,000 seats with mixed availability. This isolates cache-hit JSON decoding, excluding network, SQL, Redis roundtrips and cache misses. Reports are written under the ignored `BenchmarkDotNet.Artifacts` directory; preserve them before another run. The native measurements stopped API/worker processes during the benchmark and restored them afterward.

## Native k6 booking load

Start the native API, worker, SQL, Redis and RabbitMQ using [the Windows runbook](LOCAL_WINDOWS.md). Put the verified k6 binary at `E:\TicketFlow\tooling\k6-2.3.0\k6-v2.3.0-windows-amd64\k6.exe`, then:

```powershell
. E:\TicketFlow\work\env.ps1
Set-Location E:\TicketFlow\repo
dotnet build tools/TicketFlow.LoadFixture -c Release --no-restore
./scripts/run-k6-local.ps1 -Label new-run
```

Each label is single-use. The script creates a fresh published 500-seat event and 500 distinct synthetic customer principals offline using the existing JWT issuer. Their five-minute signed tokens remain in a private fixture outside Git. It does not measure signup/login or bypass signature validation or booking rate limits. It must start immediately after seeding and is capped at three minutes. The fixture tool requires an explicit Development environment and never adds an HTTP endpoint.

k6 executes 500 shared iterations at 25 VUs: read the real seat map, attempt a hold, and pay if successful. Five customers target each of 100 seats; the other 400 seats remain outside the contention set. The simulated payment provider has failures disabled. Required outcomes are 100 paid winners, 400 expected HTTP 409 conflicts, no unexpected responses, and all checks passing. The hold p95 budget is 5,000 ms, a lab regression threshold rather than an SLA. Direct SQL verification independently checks paid order count, unique sold seats, each customer's assigned seat and order linkage. No test data is deleted automatically.

Outputs are in `E:\TicketFlow\work\measurement\k6-<label>`: full summary, per-sample JSON metrics, console log and SQL proof. **Do not commit `private-fixture.json`**; it contains live tokens. Do not use HTTP debug logging. Public evidence includes summary/proof and compressed metrics only. The JS script accepts loopback development targets; production load is outside this harness's scope.

## GitHub Actions

Dispatch **Named measurement tools** with suite `all` to run the three jobs, or `mutation` to rerun that gate alone. The k6 job starts the complete Linux Compose deployment and targets the proxy at port 8087. Its temporary SQL port is loopback-only for seeding and verification; ordinary Compose configuration remains unchanged. Authentication secrets and the private fixture are excluded from uploaded artifacts. Every job retains its own public report, and the deployment is stopped even on failure.

The native workload is a single API with the archived Windows Redis port; Linux CI uses two APIs and Redis 8. Their timings must not be combined or interpreted as a controlled hardware comparison. Neither run establishes sustained capacity, 5,000 simultaneous users, worker-drain latency, soak behavior or production sizing.
