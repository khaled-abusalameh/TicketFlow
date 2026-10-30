# ADR 011: Observe bounded operations without logging credentials

Status: local checks passed; trace/readiness CI pending. Date: 2026-10-31.

Serilog emits structured JSON with a validated correlation identifier. Request logging excludes bodies/query strings; noisy framework request logs are reduced to warning. OpenTelemetry instruments API/HTTP, booking, payments and messaging. Outbox payload metadata stores the originating traceparent; confirmed publication carries the producer span to the consumer. Hub transport URLs are excluded from request tracing to avoid query-token exposure. Export is opt-in through OTEL_EXPORTER_OTLP_ENDPOINT, with separate API/worker service names.

Liveness has no dependency probes. Readiness requires reachable SQL with all migrations applied. Redis and RabbitMQ outages are observed through cache warnings and outbox/retry lag; they do not make the SQL-backed API unavailable by policy. Hold metrics use bounded outcome tags, not customer/event IDs.

The simulated payment adapter injects 15% transient failures by default; Payments:FailureProbability=1 demonstrates sustained failure and 0 gives deterministic test runs. Polly applies two exponential/jittered retries, a one-second attempt timeout, a three-second total budget and a circuit breaker. Every attempt uses the same OrderId provider idempotency key. Caller cancellation propagates. Tests prove retry identity, circuit short-circuiting, timeout cancellation and caller cancellation.

No real money is processed. Replacing this simulator with a financial provider requires durable compensation/reconciliation; the existing in-process refund callback is not claimed to survive a process crash. Sources: [Polly retry](https://www.pollydocs.org/strategies/retry.html), [OpenTelemetry ASP.NET Core](https://opentelemetry.io/docs/languages/dotnet/traces/getting-started-aspnetcore/), [Serilog ASP.NET Core](https://github.com/serilog/serilog-aspnetcore).
