# ADR 008: At-least-once delivery with transactional business effects

Status: accepted; real-broker verification passed in run 41125144024 on commit 8fee4dd. Date: 2026-10-30.

SeatChanged and OrderPaid are inserted into SQL Outbox in the same transaction as their inventory/order changes. A worker claims one due row with UPDLOCK/READPAST, publishes a persistent mandatory message with publisher-confirm tracking, then records publication. A crash after broker confirmation and before SQL commit republishes the event. This is deliberately at-least-once, not a claim of exactly-once transport.

Tickets, in-app Notifications and Analytics use separate durable quorum queues. Inbox receipts and projection changes share one SQL transaction, guarded by an order/consumer application lock. Both message identifiers and order business keys prevent unsafe duplicate effects. No email or external notification is sent by this implementation. Ticket PDF generation currently produces a minimal technical receipt; the designed multilingual ticket presentation belongs after design approval.

Retries republish with an incremented attempt header into a delay queue, wait for confirmation, then ACK the original. Three delayed retries precede a durable dead queue; invalid schemas/JSON go directly to quarantine. Retry queues use at-least-once dead-lettering and reject-publish overflow. If publishing the retry fails, the loop faults, closes its channel and allows the unacked original to be redelivered. Initial topology arguments are fixed for this reproducible demo; operators should move mutable dead-letter settings into broker policies.

The recovery test starts the actual worker as a child process, pauses after ticket/inbox commit, kills only that child process, restarts consumption, and waits for the redelivery ACK. It asserts one ticket and one inbox receipt. Other tests cover duplicate business IDs, poison quarantine, delayed retry and a retained failed outbox publication. A single-node quorum queue improves semantics but is not broker high availability; a production quorum deployment requires multiple nodes and backup/retention policy.

Traceparent is carried from the producer to consumer ActivitySource. Payloads contain identifiers and prices, no credentials. Source guidance: [RabbitMQ .NET client](https://www.rabbitmq.com/client-libraries/dotnet-api-guide), [publisher confirms and acknowledgements](https://www.rabbitmq.com/docs/confirms), [dead-letter safety](https://www.rabbitmq.com/docs/dlx).
