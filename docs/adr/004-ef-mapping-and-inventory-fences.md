# ADR 004: Explicit EF mapping and durable inventory fences

Status: accepted. Date: 2026-10-30.

Each entity has an IEntityTypeConfiguration. Domain classes contain no persistence attributes. Strongly typed IDs convert to uniqueidentifier, statuses to tinyint, and Money is a required owned type. Orders copy their price value to a distinct Money instance because EF owned objects cannot be shared by owners. EF complex types would be a natural alternative for value semantics; owned types are used deliberately to demonstrate their ownership requirements.

Shadow rowversion columns protect mutable entities. Event slugs have a unique filtered index for non-deleted rows. A global query filter hides deleted drafts; publication disallows draft deletion. All entity relationships use Restrict, so deletion cannot silently remove inventory or orders.

Seat.ActiveHoldId and Seat.SoldOrderId are durable inventory fences without reverse foreign keys. Holds and Orders reference Seat (including matching EventId); the reverse links would create circular insert dependencies. A booking transaction must save the fence and referenced record atomically. A unique paid-order index is an additional defense, not the primary locking strategy.

SQL Server tests run in an isolated Testcontainers instance, apply actual migrations and test stale writes, rollback, query filters, index conflicts and restricted deletion. A local host without Docker may run the explicitly filtered non-container suite; only the complete Docker-capable CI run qualifies as the data milestone gate.
