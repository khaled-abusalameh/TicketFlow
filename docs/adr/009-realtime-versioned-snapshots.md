# ADR 009: SignalR notifications carry SQL inventory revisions

Status: accepted; two-host verification passed in run 41126202073 on commit 78cc460. Date: 2026-10-30.

The strongly typed SeatHub requires JWT authentication, checks that an event is published, and permits one event group per connection. Joining precedes loading the snapshot so a client can merge changes received during snapshot retrieval. Each seat carries the fixed-width hexadecimal SQL rowversion; clients must keep the newest revision and resync after reconnect. Expiry is derived from server time as well as durable inventory state.

The outbox consumer reloads current inventory before publishing, invalidates the read-model cache, then broadcasts through a Redis-backed IHubContext shared by worker and API. A duplicate/out-of-order event consequently carries current inventory, not an old command's guessed state. Redis failures cause the broker delivery to retry. SignalR is not durable transport to browsers; reconnect requires a fresh snapshot.

Access tokens are accepted from query strings only on the hub path, never on unrelated API routes. Connections close when authentication expires. The test uses two independent WebApplicationFactory hosts and authenticated long-polling connections against the same Redis backplane. Compose/proxy proof remains a separate acceptance item; load-balanced long polling requires affinity, while WebSockets with skipped negotiation can avoid it.

Sources: [SignalR Redis scale-out](https://learn.microsoft.com/en-us/aspnet/core/signalr/redis-backplane?view=aspnetcore-10.0), [hub authentication and expiry](https://learn.microsoft.com/en-us/aspnet/core/signalr/authn-and-authz?view=aspnetcore-10.0).
