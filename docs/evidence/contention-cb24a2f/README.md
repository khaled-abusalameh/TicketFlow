# 5,000-customer / 500-seat correctness experiment

[Run 41127638403](https://github.com/khaled-abusalameh/TicketFlow/actions/runs/41127638403) on commit cb24a2f passed. See results.json for untouched output.

Five thousand distinct authenticated customer identities submit holds for 500 seats. Adjacent groups of ten target the same seat; at most 256 HTTP requests are in flight. The test then pays each winning order, checks sold inventory and order counts, and asserts 500 distinct winning seats. SQL Server and Redis are real Testcontainers; HTTP uses WebApplicationFactory/TestServer on one API host.

| Measure | Observed |
| --- | ---: |
| Winning holds, subsequently paid | 500 |
| Duplicate sales | 0 |
| Hold phase duration | 30.6885 seconds |
| Hold attempts/second, including rejected contenders | 162.93 |
| Hold median | 1,470.69 ms |
| Hold p95 | 2,380.80 ms |

Environment: .NET 10.0.14, GitHub-hosted Ubuntu 26.04.1, two logical processors. These figures show correctness under this bounded contention workload. They do **not** represent 5,000 simultaneous connections, a network/proxy benchmark, two-node booking throughput, or a production capacity guarantee. The hot single-seat tests independently exercise 256 concurrent contenders for each reservation strategy. The external k6/Compose workload remains a later acceptance item.
