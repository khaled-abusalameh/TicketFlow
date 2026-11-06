# Implemented architecture and trade-offs

TicketFlow is a modular monolith with a separately running background worker, not independently owned microservices. SQL Server is authoritative for bookings. Redis accelerates reads and carries live notifications; RabbitMQ transports replayable work. Payment remains a simulator. The [ADRs](adr/001-modular-monolith.md), [API guide](API.md) and [operations guide](OPERATIONS.md) provide details.

## System and deployment

```mermaid
flowchart LR
    Browser[Angular browser application] --> Proxy[Nginx loopback port 8087]
    Proxy --> SSR[Angular SSR Node process]
    Proxy --> API[Two ASP.NET Core API instances]
    SSR -->|public server reads| API
    API -->|Reads and writes| SQL[(SQL Server)]
    API -->|Cache and live updates| Redis[(Redis)]
    Worker[Background worker] -->|Jobs and projections| SQL
    Worker <-->|Events and acknowledgments| Rabbit[(RabbitMQ quorum queues)]
    Worker -->|Invalidate and broadcast| Redis
    API --> Collector[OpenTelemetry Collector]
    Worker --> Collector
    Collector --> Metrics[Local Prometheus scrape endpoint and console traces]
```

Nginx uses a cookie for API affinity so SignalR negotiation and WebSocket traffic reach the same instance; Redis distributes broadcasts across hosts. SQL/RabbitMQ data are bind-mounted. Redis is disposable; SQL fences still govern sales. API and worker export OTLP to the collector. The collector is development telemetry, not a durable monitoring service. Loopback HTTP, a single SQL node and a single RabbitMQ node are explicit deployment limitations. See [Compose pins and startup](COMPOSE.md).

## Code dependencies

```mermaid
flowchart TD
    Api[API composition root and HTTP endpoints] --> App[Application use cases and interfaces]
    Api --> Infra[Infrastructure adapters]
    Worker[Worker composition root] --> Infra
    Infra --> App
    Infra --> Domain[Domain entities, values and transitions]
    App --> Domain
    Web[Angular pages and state] --> Client[Generated HTTP client]
    Client --> Contract[Versioned OpenAPI contract]
```

Domain has no EF/HTTP/broker dependencies. Application coordinates booking through narrow interfaces. Infrastructure implements SQL, cache, messaging, identity and reporting. API and Worker wire implementations. Architecture tests enforce inward references; the generated client is checked against the committed contract. Tests, benchmarks and the offline load fixture are separate solution projects and do not become API dependencies.

## Hold, payment and asynchronous delivery

```mermaid
sequenceDiagram
    participant Buyer
    participant API
    participant SQL
    participant Pay as Simulated provider
    participant Worker
    participant Rabbit
    Buyer->>API: Hold 1–10 seats with JWT and Idempotency-Key
    API->>SQL: Transaction: request fence, sorted seat arbitration, holds, order lines, outbox
    SQL-->>API: Commit or conflict
    API-->>Buyer: 201 receipt or 409 ProblemDetails
    Buyer->>API: Pay own order with Idempotency-Key
    API->>SQL: Validate owner and current payment intent
    API->>Pay: Charge outside SQL transaction
    Pay-->>API: Simulated reference
    API->>SQL: Transaction: recheck every hold, sell all seats, mark paid, append outbox
    API-->>Buyer: Paid receipt
    Worker->>SQL: Claim pending outbox row
    Worker->>Rabbit: Publish persistent event, await confirmation
    Worker->>SQL: Commit publication marker
    Rabbit-->>Worker: Deliver independently to ticket, notification and analytics consumers
    Worker->>SQL: Transaction: projection plus inbox receipt
    Worker->>Rabbit: Acknowledge after commit
    Buyer->>API: Poll owner-scoped tickets and notifications
    API-->>Buyer: Ready views and rendered signed bilingual PDF
```

Crashes between broker confirmation and SQL commit may republish. Crashes after projection commit and before acknowledgment may redeliver. Inbox keys and projection business keys handle duplicates; this is at-least-once transport, not a general exactly-once guarantee. Ticket and notification projections can complete in either order. Seat notifications follow their own consumer, reload current SQL state and carry rowversion; browsers merge revisions and reload snapshots on reconnect.

If the simulated charge succeeds but finalization fails, the application requests a simulated refund. A production payment adapter needs a durable compensation/reconciliation process before real money is enabled. Neither an in-memory provider nor a synchronous refund call provides that guarantee.

## Pattern / problem / downside matrix

| Implemented choice | Concrete problem and code | Cost or limit |
| --- | --- | --- |
| Modular monolith / inward dependencies | [Domain](../src/TicketFlow.Domain), [Application](../src/TicketFlow.Application), [Infrastructure](../src/TicketFlow.Infrastructure); isolate business rules from transports | Shared database and coordinated deployments; boundaries require tests/review |
| Factory methods + value objects | `Money.Create`, `Seat.Create`, `Hold.Create`, `Event.Schedule`; reject invalid state and keep currency/IDs explicit | Persistence mapping and validation have to preserve the same invariants; no speculative Abstract Factory layer |
| State pattern | [OrderState](../src/TicketFlow.Domain/Orders/OrderState.cs); permit payment, expiry, cancellation and confirmed refund only from valid states | Extra state classes; external refund reliability still belongs to infrastructure/workflow |
| Reservation algorithm selection | [SqlBookingStore](../src/TicketFlow.Infrastructure/Booking/SqlBookingStore.cs) branches on `ReservationMode`: pessimistic, optimistic, Redis TTL | It is an enum-driven choice in one store; contention/retry and Redis outage costs differ. SQL rowversion/sold fences remain mandatory |
| Adapter boundary | `IBookingStore`, `IPaymentGateway`, concrete SQL/simulated adapters | Interfaces protect real I/O seams; an interface does not supply durable real-money compensation |
| Cache decorator | [CachedEventCatalog](../src/TicketFlow.Infrastructure/Catalog/CachedEventCatalog.cs) wraps `IEventCatalog` | Stale snapshots, invalidation and extra Redis hops; TTLs and versioned keys do not replace transactional booking checks |
| Stampede suppression / circuit bypass | [RedisReadCache](../src/TicketFlow.Infrastructure/Caching/RedisReadCache.cs), striped locks, short distributed fill lock, five-second SQL bypass | Head-of-line waiting and extra state; outages transfer load to SQL. UTF-8 decoding saves measured allocation, not a capacity guarantee |
| Transaction + idempotency | Owner/operation/key records and SQL locks in booking store | Records must be retained for the supported retry contract; same-key/different-request rejection is part of correctness |
| Outbox / inbox | [OutboxPump](../src/TicketFlow.Infrastructure/Messaging/OutboxPump.cs), [ProjectionConsumer](../src/TicketFlow.Infrastructure/Messaging/ProjectionConsumer.cs) | At-least-once duplicates, queue lag, record growth and replay policy are operational responsibilities |
| Publish/subscribe | Four RabbitMQ consumers; SignalR with Redis backplane | Browser messages are not durable. Duplicate or out-of-order notifications require revision merging and snapshot recovery |
| Separate read/write models | SQL catalog projections and revenue facts separated from booking commands | Eventual consistency; the implementation shares SQL rather than introducing independent read databases |
| SQL-backed job queue | [ReportPump](../src/TicketFlow.Infrastructure/Reporting/ReportPump.cs), `UPDLOCK/READPAST` claim and atomic result commit | Long transaction while generating CSV, bounded result size; no automatic result retention or cancellation endpoint |
| Rotating session family | Hashed refresh credentials, serialized family rotation and reuse revocation | Five-minute access-token revocation window; consumed credentials must remain until the family expires |
| Resilience pipeline | Bounded provider calls and retry behavior documented in [ADR 011](adr/011-observability-and-payment-budgets.md) | Retrying non-idempotent external effects is unsafe; simulation is not a production provider integration |

EF Core's context/transaction is used directly; there is no generic repository, mediator bus or event-sourced aggregate. Pricing/discount Strategy is still a separate pending product requirement. No implemented-pattern claim is made for it.

## Data relationships and retention boundaries

```mermaid
flowchart LR
    Users --> Families[Refresh families]
    Families --> Credentials[Rotating credential hashes]
    Events --> Seats
    Seats --> Holds
    Holds --> OrderSeats[Order seat and price snapshots]
    Seats --> OrderSeats
    Orders --> OrderSeats
    Keys[Customer + operation + idempotency key] --> Orders
    Orders --> Outbox
    Outbox --> Inbox[Consumer + message ID receipts]
    Orders --> Tickets
    Orders --> Notifications
    Orders --> Revenue[Revenue facts]
    Revenue --> Reports[Organizer report jobs and CSV]
```

These are logical references, not an assertion that every arrow is an enforced foreign key. A seat can have historical holds/orders but at most one current sold-order pointer. Projection rows are keyed by OrderId; inbox is keyed by Consumer/MessageId; idempotency is keyed by CustomerId/Key/Operation. Retention must respect those different identities; see [retention and recovery](RETENTION.md).


## Venue ownership and layout snapshots

```mermaid
flowchart LR
    Admin[Administrator approval] --> Users[Current SQL account permissions]
    Users --> Memberships[Per-venue manager / organizer assignments]
    Venues[Venues] --> Halls[Revisioned hall templates]
    Memberships --> Allocation[Authorized allocation transaction]
    Halls --> Allocation
    Allocation --> Bookings[Hall interval reservations]
    Allocation --> Events[Event and copied seats / prices]
    Allocation --> Audit[Management audit]
```

`IVenueManagement` is the application boundary; its SQL adapter checks current permissions and serializes management mutations with a SQL application lock. The same transaction checks the hall revision and overlapping intervals before copying seats into the event. Later template edits cannot reshape sold or held event inventory. The shared lock deliberately favors correctness at this scale over parallel management throughput; it does not lock the booking hot path. Membership and hall foreign keys are enforced, while the event reference in the hall booking is a logical identifier. See [ADR 013](adr/013-venues-and-scoped-permissions.md) and the [responsibility matrix](VENUE_MANAGEMENT.md).

Group orders retain one payment, expiry and projection identity while inventory ownership stays per seat. `OrderSeats` links all holds to their order; sorted inventory locks and one SQL commit prevent partial allocation/payment/expiry. Legacy primary seat/hold fields remain for client compatibility. [Group behavior and migration](GROUP_BOOKINGS.md).

## One-time admission

```mermaid
sequenceDiagram
    participant Inspector
    participant API
    participant SQL
    Inspector->>API: Preview selected event + signed QR
    API->>SQL: Current venue permission, paid/ready order, admission status
    API-->>Inspector: Seats and Ready / AlreadyUsed
    Inspector->>API: Confirm seat entry + stable request key
    API->>SQL: Transaction: shared permission lock, request lock, order update lock
    API->>SQL: Recheck scope/signature/paid state and unique order/seat ledger
    SQL-->>API: Commit one admission or return prior entry
    API-->>Inspector: Admitted / AlreadyUsed / Replay
```

The new SeatAdmissions ledger has one row per order/seat, with the inspector, UTC timestamp and request key. Legacy Admissions rows remain authoritative for every seat in their order. A preview is not a reservation: simultaneous gates recheck under the same SQL order lock. Shared permission locks allow different tickets to proceed while serializing against management revocations. The PK is a second uniqueness fence; actor/request uniqueness preserves retry intent. Each seat QR consumes only its seat; any admission prevents whole-order cancellation. [Setup, response semantics and recovery](TICKET_ADMISSION.md).

## Cancellation and refund recovery

[Whole-group cancellations](CANCELLATIONS.md) add an order-scoped durable ledger and RefundPending state. Cancellation locks inventory then the order; admission uses the same order lock, so entry and cancellation are mutually exclusive. A separate worker claims refunds, invokes the simulator outside the SQL transaction, and atomically finalizes all seats plus outbox events. Redis cleanup uses original hold ownership tokens and a durable completion flag.

```mermaid
sequenceDiagram
    participant UI as Booking owner / scoped operator
    participant API
    participant SQL
    participant Refund as Refund processor / worker
    participant Gateway as Payment simulator
    UI->>API: Cancel group + reason + stable key
    API->>SQL: Check current scope; seat locks → order lock; reject admission
    SQL-->>API: Durable RefundPending; QR disabled
    API->>Refund: Attempt processing
    Refund->>SQL: Claim due order
    Refund->>Gateway: Refund using stable OrderId
    Gateway-->>Refund: Acknowledge (retry if uncertain)
    Refund->>SQL: Cancel + fenced seat release + ledger + outbox
    Refund-->>UI: Confirmed simulated refund
```

## Individual seat refunds

[Seat cancellation](PARTIAL_CANCELLATIONS.md) uses SeatCancellations with one durable refund identity per order/seat. Request acceptance disables only that QR, then the worker invokes the amount-aware partial-refund operation. Finalization checks admission/ownership, releases only the target seat and commits a seat-change outbox message. The original order charge and immutable prices remain unchanged; views subtract completed seat refunds for dashboard totals. Both cancellation paths share locks and cross-ledger idempotency checks to prevent overlapping full/partial refunds.

## Event cancellation boundary

[Event cancellation](EVENT_CANCELLATIONS.md) adds a SQL event lifecycle applock: booking/payment/admission take Shared, cancellation takes Exclusive. One transaction closes the event and persists the order worklist. RefundProcessor prepares bounded batches and reuses existing full/seat ledgers, creating only missing seat refunds. Current permissions guard acceptance and monitor reads; durable accepted jobs continue after role revocation. Event status also gates catalog, QR and PDF reads.
