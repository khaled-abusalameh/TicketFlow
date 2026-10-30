# Cache latency evidence

[Run 41123615834](https://github.com/khaled-abusalameh/TicketFlow/actions/runs/41123615834) on commit b8ccd90, 2026-10-30. See raw results.json.

The benchmark creates a published event with 500 seats, warms both paths ten times, then alternates uncached SQL and cached reads for 250 samples per path. Both return identical DTOs. The cached path retains the real two-second TTL, so expiry/refill can occur during the sample. Setup/warm-up are excluded. No latency assertion forces a favorable result.

| Path | Median ms | p95 ms |
| --- | ---: | ---: |
| SQL directly | 3.0321 | 5.3988 |
| Redis cache-aside | 1.0260 | 2.0646 |

Environment: GitHub-hosted Ubuntu 26.04.1, .NET 10.0.14, two logical processors, reported available memory 8,317,026,304 bytes. SQL Server and Redis run as local Testcontainers. This is a sequential single-client read-model micro-workload, not HTTP latency, booking throughput, or a statistically controlled capacity test. The separate outage test initially failed because it disposed the client instead of stopping Redis; it was corrected independently and is not disguised by these latency results.
