# Mutation, microbenchmark and HTTP load evidence — 2026-11-03

[Commands and pinned tooling](../PERFORMANCE.md). [Permanent raw evidence](measurements-ad4825d/): mutation JSON/logs, BenchmarkDotNet full JSON/CSV/log, k6 summaries, compressed per-request metrics and independent SQL proofs. No private JWT fixture is published.

## Mutation findings and fixes

| Domain mutation result | Before | After |
| --- | ---: | ---: |
| Mutation score | 65.04% | 79.65% |
| Killed | 147 | 180 |
| Survived | 72 | 45 |
| No coverage | 7 | 1 |
| Compile errors / built-in ignored | 2 / 35 | 2 / 35 |
| Timeouts / runtime errors | 0 / 0 | 0 / 0 |
| Unit test cases | 39 | 58 |

Both runs created 263 mutants with identical mutation scope and two test sessions. The score denominator includes killed, surviving and uncovered mutations; ignored/non-compiling mutations are excluded by Stryker. Baseline production code was unchanged from `9b5ebad`; the harness was published in `2d1254d`. Tests were improved in `8a62a60`.

The added cases check a successful owner release and rejection after consume/release, independently invalid seat/event fields, inclusive length/amount/reference boundaries, publication at the exact start time, rejection of an empty order ID, and failed Result value access. These close gaps rather than changing behavior to satisfy tests.

The remaining 45 survivors comprise 43 string mutations and two condition mutations. Some strings are private-constructor defaults overwritten by factories; others are error wording or codes still lacking assertions. The two conditions are equivalent for valid current states: supported currencies never have zero decimal places, and the hold's own expiry check already rejects the same sale deadline. These are scoped observations, not a blanket equivalence claim for corrupt persisted state. The uncovered mutation is on the invalid persisted-order-state exception message. None were suppressed to improve the score. The final 75% gate remains below the measured score; 100% is not claimed.

## Measured cache improvement

Native environment: Windows 10 22H2 build 19045.6456, Intel i7-7700 3.60 GHz, four physical/eight logical cores, SDK 10.0.403, .NET 10.0.14 x64. Ordinary workstation, not a dedicated performance host. API/worker were stopped during this microbenchmark; no other measurement ran concurrently.

| Seats | Previous UTF-16 mean | Direct UTF-8 mean | Previous allocation | Direct UTF-8 allocation |
| --- | ---: | ---: | ---: | ---: |
| 500 | 685.2 µs | 573.8 µs | 404.69 KiB | 223.77 KiB |
| 5,000 | 6,498.6 µs | 5,773.5 µs | 4,084.47 KiB | 2,277.46 KiB |

The implemented change (`ad4825d`) removes the intermediate UTF-16 string at both cache-hit decode sites. Managed allocation falls **44.7% / 44.2%**, which justifies this small change. The observed means are lower, but their broad 99.9% confidence intervals overlap; a statistically firm latency improvement is not claimed. The raw report contains every sample, variance and GC measurement. Real-Redis regression cases confirm compatibility with legacy string-written JSON, Arabic/Unicode content and cached null values. The cache wire format and write path remain unchanged.

Linux CI independently measured 587.4 → 416.4 µs for 500 seats and 5,096.3 → 4,325.7 µs for 5,000 seats, with the same allocation reduction. Its separate full benchmark report is retained as `ci-benchmark.json`; these are within-run comparisons, not comparisons with Windows hardware.

## k6 results, including unfavorable tails

Each run uses a fresh 500-seat event, 500 distinct customers, 25 VUs, 500 total iterations and 100 contested seats with five customers each. It performs 1,100 actual HTTP requests: 500 map reads, 500 holds, 100 payments. Setup/signup is excluded; cold-start work is not removed from the workload. SQL, Redis, RabbitMQ and the worker are real. Payment is simulated. Native before/after runs use the same Windows services and database configuration; before uses the old decoder and after uses `ad4825d`.

| Measure | Native before | Native after | Linux Compose after |
| --- | ---: | ---: | ---: |
| Paid / expected conflicts | 100 / 400 | 100 / 400 | 100 / 400 |
| Unexpected responses / duplicate sales | 0 / 0 | 0 / 0 | 0 / 0 |
| Hold median | 26.19 ms | 22.74 ms | 99.31 ms |
| Hold p95 | 261.39 ms | 689.31 ms | 944.76 ms |
| Slowest hold | 11,914.37 ms | 17,704.33 ms | 3,790.90 ms |
| Complete iteration p95 | 1,987.85 ms | 1,407.00 ms | 2,032.70 ms |
| Slowest iteration | 45,267 ms | 23,480 ms | 6,556 ms |

All configured thresholds and direct SQL invariants passed. **Native hold p95 and maximum got worse**, so these single before/after load runs do not establish an overall latency improvement. The cache allocation result is the supported optimization claim. Long native outliers remain unresolved; the permissive p95 gate does not hide their existence or certify a production SLA. The whole-iteration distribution mixes rejected competitors with successful payment journeys and must not be described as payment latency. This bounded shared-iterations test is not a sustained arrival-rate or saturation test.

Linux runs on a two-vCPU Ubuntu 26.04.1 GitHub runner, with the actual proxy/two-API/SQL/Redis 8/RabbitMQ/worker stack. Host CPU/OS and SQL proof are retained separately. The native and Linux numbers are not directly comparable. The earlier 5,000-customer TestServer experiment remains separate; this k6 experiment does not claim 5,000 concurrent users.

## CI verification

- [Verify 41588132618](https://github.com/khaled-abusalameh/TicketFlow/actions/runs/41588132618), code **ad4825d**: **117 backend checks** (58 unit, 2 architecture, 57 integration), one additional SQL browser race, 19 Angular unit checks, 68 browser UI checks, format/build/lint, PDF validation and npm audit passed.
- [API contract 41588132619](https://github.com/khaled-abusalameh/TicketFlow/actions/runs/41588132619) and [Compose 41588132663](https://github.com/khaled-abusalameh/TicketFlow/actions/runs/41588132663) passed, including both live worker/race journeys and actual PDFs.
- The **benchmark and k6 jobs** passed in [measurement run 41588235244](https://github.com/khaled-abusalameh/TicketFlow/actions/runs/41588235244) on **ad4825d**. Four real microbenchmarks and all k6 thresholds/SQL invariants completed; their report artifacts were downloaded and retained here. That run's overall status is failure solely because its mutation job rejected configuration.
- [Mutation rerun 41588594282](https://github.com/khaled-abusalameh/TicketFlow/actions/runs/41588594282), configuration **5d9fc08**, passed **79.65%**, 180 killed / 45 surviving / one uncovered. Benchmark/k6 were intentionally skipped in that isolated rerun; application and test code were unchanged.
The first mutation CI attempt rejected an incorrectly ordered low/break threshold configuration before testing. The configuration was corrected to high 80 / low 75 / break 75 without lowering the required score; this is distinct from a mutation-test failure.
