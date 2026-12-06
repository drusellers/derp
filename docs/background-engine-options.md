# Background business processing: options

Status: exploration / recommendation, not an implemented or accepted background-execution architecture. Subsequent work implements [fulfillment, planning inputs and on-demand previews](fulfillment-and-planning.md); the current-state observations below describe the earlier exploration.

## Recommendation

Keep business decisions in typed, testable C#. Use PostgreSQL to durably record follow-on work in the same transaction as the originating business change. Run that work in a .NET worker host. Treat `LISTEN/NOTIFY` as an optional wake-up mechanism, never as the work ledger.

For DERP's current size, start with a narrow PostgreSQL work queue and a `BackgroundService`, not a generic workflow engine. If we prefer a library to owning queue infrastructure, evaluate Wolverine first. A small proof of concept should settle that choice before building production-like queue machinery.

Separate three concerns:

1. **Domain policy:** what should happen, implemented in module-owned C#.
2. **Durable execution:** recording, claiming, retrying and observing work.
3. **Wake-up/scheduling:** when workers look for ready work.

A queue library addresses execution; it does not define purchasing policy.

## What exists today

- `SalesAccounting` and `PurchasingAccounting` expose explicit business commands with authorization, decision evidence and transaction boundaries.
- Posting business documents, Stock and GL already commits atomically where required. Do not turn those invariants into eventually consistent message chains.
- Existing deployment triggers protect Stock movement retention and immutable stocking units. They do not orchestrate business processing.
- There is no durable background engine, demand-planning model or sales stock-reservation model yet. Physical sales fulfillment is also deferred.
- `docs/decision-graphs.md` already separates facts, pure decision evaluation and effects. Background execution should reuse this style and supported business commands, not bypass it with EF CRUD.
- Existing sessions own fresh contexts on a shared Npgsql connection/transaction. Any queue/outbox integration must explicitly participate in that transaction, not open an unrelated transaction after commit.

## Options

| Option | Strengths | Limitations | DERP fit |
| --- | --- | --- | --- |
| Synchronous C# orchestration | Simple, immediate result; one transaction can protect invariants | Adds request latency and contention; external dependencies extend failures | Keep for required atomic effects, not all downstream planning |
| PostgreSQL NOTIFY only + worker | Low latency; very little initial infrastructure | Disconnected listeners miss notifications; no durable completion, retries or exclusive claiming | Not a reliable business-work mechanism on its own |
| Durable PG work queue + .NET worker | One database; explicit transaction coupling; ordinary C# handlers; easy to inspect | We own claims, recovery, backoff, poison-work handling, cleanup and operational tooling | Preferred small starting point |
| Wolverine + EF Core/PostgreSQL | Durable inbox/outbox, PostgreSQL persistence/transport, handlers and messaging infrastructure | Framework conventions; integration with our custom multi-context transactions must be proven | Strongest library candidate |
| Hangfire + PostgreSQL storage provider | Familiar C# jobs, retries, delayed/recurring work and dashboard | Enqueue is not automatically atomic with our EF transactions; still needs an outbox/verified enlistment; provider is a separate dependency | Good if job operations/dashboard are the priority |
| Quartz.NET | Calendar/cron scheduling; persistent and clustered scheduler configurations | Scheduling is not a transactional domain-event delivery mechanism | Useful for periodic planning, not the primary backbone |
| Temporal with .NET | Durable long-running orchestration, timers, signals and execution history | Additional service/operations; workflow determinism/versioning; activities still need idempotency; DB changes and workflow starts need reliable handoff | Revisit for multi-day approvals, escalations and external coordination |
| Broker + transactional outbox, e.g. RabbitMQ with MassTransit | Independent consumers, routing and service isolation | Broker operations plus outbox/inbox; no elimination of duplicate handling | Later if independent services or throughput justify it |
| CDC/logical decoding | Captures database changes outside the application too | Row changes are not business intent; connector/replication-slot operations and semantic mapping | Consider only if uncontrolled database writers are a real requirement |

An in-memory channel or in-process mediator can dispatch handlers, but neither substitutes for durable work. Event sourcing is also a separate decision; we do not need to replace authoritative documents to run background commands.

## Why NOTIFY is only a wake-up

PostgreSQL delivers notifications after commit, which is useful, but notifications are sent to listening sessions rather than retained as jobs for disconnected consumers. All listeners on a channel can receive the signal; it is not competing-consumer assignment. Repeated identical channel/payload notifications within one transaction can be folded together. Payloads are also small.

Use it as “there may be ready work; query the table.”

Workers must scan on startup, periodically, and after listener reconnects. Establish/commit LISTEN before the startup scan so work committed during initialization is not stranded. Use a dedicated listening connection, kept out of long transactions, and verify connection-pooler compatibility. Notification delivery must never determine correctness.

A tiny trigger on a queue table could emit wake-ups without putting business rules in SQL. Alternatively, poll first and add notifications only when latency warrants them. Do not put PO generation, vendor selection or shortage calculations in triggers.

## Proposed execution boundary

```text
SubmitOrder (C#)
  transaction:
    accept SO + record command evidence
    insert ReplanDemand work item
  commit
               ↓ optional NOTIFY
DERP.Engine (.NET worker host)
  claim ready work
  load current planning facts
  evaluate C# planning policy
  persist proposal / invoke supported business command
  record result and finish work durably
```

An internal work item is a durable command with one logical executor. A published fact such as `SalesOrderAccepted` may have several consumers, each requiring its own delivery/completion tracking. Do not use one `processed` flag on a shared event when multiple handlers must run.

A direct work-table insert can provide the needed atomic handoff without a separate outbox dispatcher. Add an outbox dispatcher when publishing to another transport or framework store requires it.

### Reliability contract

- **Atomic capture:** source change and work record both commit or both roll back.
- **At-least-once execution:** expect duplicate attempts; do not claim end-to-end exactly-once delivery.
- **Exclusive claims:** short `FOR UPDATE SKIP LOCKED` claim transactions; persist lease/attempt ownership before releasing locks. Expired leases allow recovery. Completion must check current lease ownership. Long tasks need renewal or a bounded duration.
- **Idempotent effects:** stable command IDs for retries; unique domain source/coverage links. Lease expiry can produce overlapping execution, so leases alone cannot prevent duplicate POs.
- **Completion boundary:** when supported, business effects and work completion share a transaction. If calling an existing command that commits separately, use its durable idempotency receipt so a crash before completion can safely retry. A multi-command PO build needs durable progress or an atomic module-owned operation, not a partially assembled PO treated as success.
- **Concurrency:** serialize/recheck planning for the same item/warehouse (and company when supported). Different SOs can compete for the same supply. Do not rely on global notification order.
- **Retries:** bounded backoff for transient infrastructure failures; business blocks become visible outcomes requiring changed facts or intervention, not infinite retries.
- **Failure visibility:** attempts, next attempt, last error, dead-letter/manual retry, queue age and oldest-ready-work alerts.
- **Audit:** initiating actor, engine actor/permission scope, correlation/causation IDs, source versions, policy version, decision evidence and output document links.
- **External effects:** sending a PO to a vendor needs a separate durable outbound handoff and a stable partner-visible identifier. A local transaction cannot make an external send atomic.

Keep operational attempt history distinct from immutable business decision history.

## SO demand should drive planning, not blindly create POs

“Accepted SO → create PO” is often the wrong business model. Several sales orders may share stock or one purchase order; purchasing has vendor constraints, lead times, minimum quantities and pack sizes.

A better first slice is:

1. Accept the SO and durably request planning for affected items.
2. Load current accepted demand, usable stock and outstanding eligible supply.
3. Apply a pure C# planning policy to a typed facts snapshot. Avoid double-counting inbound supply already assigned to demand. Reservation/allocation policy must be defined first; current DERP has neither.
4. Persist an explainable purchase proposal/requisition with SO-line demand links and quantities. This is not yet a committed supplier order.
5. Have a buyer approve/convert it through Purchasing commands. Later, permit policy-controlled automatic conversion.
6. Replan on cancellations, stock changes, PO changes and periodic reconciliation—not just SO acceptance.

A shortage calculation is time-phased: inbound stock arriving after the customer need date is not equivalent to supply available on time. Need dates, supplier-item eligibility, lead times and purchase pricing require new domain decisions/data; do not confuse Inventory's standard selling price with purchase cost.

Re-read current facts before committing a proposal. An old event is a reason to re-evaluate, not proof the demand still exists. If signals are coalesced per item, maintain a generation/version so updates arriving during a planning run force another pass rather than being lost.

Cancellation after a PO has been accepted or sent should produce a buyer exception or explicit change proposal, not silently edit frozen purchasing content.

Keep planning ownership separate from Accounting. A future `DERP.Planning` library can own policy and proposal documents; `DERP.Engine` is only a composition/execution host. Extract shared infrastructure only as actual handlers demonstrate the need.

## Test strategy

- Pure NUnit policy tests: shortage, shared supply, partial coverage, timing, minimum quantities, cancellation and deterministic explanations. No worker/database needed.
- PostgreSQL integration tests: atomic source/work capture, transaction rollback, competing claims, expired leases, stable-id retries, duplicate delivery and two simultaneous SOs for one item.
- Crash-window tests: before source commit, after claim, after business commit but before completion, listener downtime/reconnect and transient database failures.
- Workflow tests: a stale accepted-order signal after cancellation does not create new buying intent; multiple signals do not cover the same demand twice; partial multi-command execution resumes safely.
- Use controllable time for leases/backoff and invoke handlers directly in tests instead of sleeping for real notifications.

## Suggested next step

Prototype the same small `ReplanDemand` handler with (a) a narrow PG work table and (b) Wolverine. Prove rollback atomicity with DERP's existing multi-context sessions, restart recovery and duplicate-safe command execution. Compare actual code and operational burden before choosing. Do not start with a generic ERP workflow designer.

## References

- Existing architecture: `docs/decision-graphs.md`, `src/operations/DERP.SalesOperations/README.md`, `src/subsystems/oms/DERP.Sales/README.md`, `src/subsystems/pms/DERP.Purchasing/README.md`, `src/subsystems/wms/DERP.Stock/README.md`.
- [PostgreSQL NOTIFY semantics](https://www.postgresql.org/docs/current/sql-notify.html)
- [PostgreSQL SELECT locking / SKIP LOCKED](https://www.postgresql.org/docs/current/sql-select.html)
- [Wolverine PostgreSQL integration](https://wolverinefx.net/guide/durability/postgresql)
- [Wolverine EF Core integration](https://wolverinefx.net/guide/durability/efcore/)
- [Hangfire background processing](https://docs.hangfire.io/en/latest/background-processing/processing-background-jobs.html)
- [Hangfire recurring jobs](https://docs.hangfire.io/en/latest/background-methods/performing-recurrent-tasks.html)
- [Hangfire PostgreSQL provider](https://github.com/hangfire-postgres/Hangfire.PostgreSql)
- [Quartz.NET configuration](https://www.quartz-scheduler.net/documentation/quartz-3.x/configuration/reference.html) — reference for a later evaluation; not validated in a spike here.
- [Temporal .NET SDK guide](https://docs.temporal.io/develop/dotnet)

Library capabilities here are architectural comparisons, not a tested integration or version selection.
