# ADR 002: Direct handlers, explicit queries, no generic repository

Status: accepted. Date: 2026-10-30.

Use explicit application operations for workflows. Use CQRS-shaped command/query separation where their models and concurrency needs differ. A small query does not need a mediator pipeline. EF Core already provides unit-of-work and change tracking; wrapping every DbSet in a generic repository obscures transaction and query behavior.

Do not add MediatR. Do not add MassTransit merely to publish three event consumers: the messaging milestone will use RabbitMQ.Client with narrowly scoped outbox/inbox code and failure tests. This makes reliability logic visible but means we own its maintenance. Current licensing was reviewed independently of the architectural choice.
