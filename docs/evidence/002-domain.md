# Domain verification

Executed on 2026-10-30 with SDK 10.0.403, Windows x64.

`dotnet build -c Release --no-restore -m:1 -p:UseSharedCompilation=false`: passed, zero warnings and errors.

`dotnet test -c Release --no-build -m:1 --logger trx`: 31 domain, 2 architecture and 3 API contract tests passed, zero failures or skips.

Domain tests exercise expiry boundaries, stale releases, duplicate sale attempts on one aggregate, owner checks, refund-gated cancellation and Money equality/hash behavior. **They do not prove cross-process concurrency safety.** That proof requires the later SQL/Redis contention tests.

The preceding skeleton also passed on [GitHub Actions](https://github.com/khaled-abusalameh/TicketFlow/actions/runs/41119105579).
