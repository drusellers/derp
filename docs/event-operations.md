# Operating Event Management

## Deploy deliberately

1. Review generated SQL for `EventDbContext` and Planning `StockActivityNotices`; apply through the deployment migration host, before application rollout. Hosts never create/migrate schema.
2. Confirm the single-database local scope, the same code registry in every host, and database credentials outside exported answers/configuration evidence. Changed manifests require a deliberate manifest-version bump; incompatible/superseded hosts fail closed. Do not repurpose subscription keys.
3. Review `event-management` FDD v1 against stored configuration/defaults. It is check-only: it never grants, starts processes or certifies effective environment/command-line overrides. Current defaults deny all consumer grants and disable Web hosting.
4. Configure exactly the intended service authority. This slice needs `events.workers.run,RecordProposalStockChange` (`DERP_EVENTS_WORKER_OPERATIONS`, or indexed `Events:Worker:AllowedOperations:*`). `events-worker` is an audit label, not authentication. No wildcard authority or publisher impersonation.
5. Select the unified host's `events` role, alone or combined with `ui`, `api` and/or `scheduler`. The Worker executable and Web-enabled activation flag are retired. Use identical module registrations/images. Verify actual startup/configuration and a real transaction/notice/trace; database-configured is not runtime-verified or production tenancy. See [runtime hosting](runtime-and-scheduling.md).

Configuration precedence: host defaults/files → database configuration → environment → command line. Actor/grant/policy settings are snapshotted on startup. Restart to adopt changes; do not silently mutate policy under a live lease. Runtime deployments/CLI require explicit database configuration; never invent posting accounts.

## Runtime settings and limits

`Events:Worker`: `ActorId`, `Concurrency` (1–32, default 4), `PollInterval` (10 ms–1 minute, default 1 second), `HandlerTimeout` (1 second–30 minutes, default 5 minutes), `RetryBaseDelay` (≥10 ms, default 2 seconds), `RetryMaxDelay` (base…1 day, default 15 minutes), indexed `AllowedOperations`. Durations use .NET TimeSpan notation. `DERP_EVENTS_WORKER_ACTOR` / `DERP_EVENTS_WORKER_OPERATIONS` are explicit host aliases. `Events:Worker:Enabled` is retained solely for historical FDD v1 interpretation and is ignored by host activation. Current deployment review is FDD event-management v2; it records human decisions, never grants or starts processes.

Subscription max attempts and lease durations are code-owned definitions, not invented dynamic tuning keys. V1 Stock → Planning uses five attempts and a 60-second lease. Polling is reliable; no broker, FIFO or LISTEN/NOTIFY dependency. Transient storage failures retry polling; incompatible registry/schema/grants fail closed.

## Inspect before changing state

- `derp events catalog list --format json`, `modules list`, `topology`: code metadata; no business connection required.
- `events list`, `show <event-uuid>`, `trace <event-uuid>`: authorized bounded history. Default window 7 days, max 31 days. A correlation ID groups work but does not prove causation.
- `subscriptions list|show`, `deliveries list|show|attempts`, `metrics`: operational state. Metadata excludes payloads, lease tokens and raw exception/SQL text. Payload inspection is an independent permission, even for an operator.
- `/administration/events` has the same authorized views; proposal/item history uses typed UUID references, not display-number guesses or JSON payload scans. Its basic health indicator distinguishes a local worker that has successfully polled, an idle worker missing its run grant, a retrying or stopped loop, and a separate host observed through runtime heartbeats. A separate host's heartbeat is evidence of process presence, not proof of delivery readiness.

The generic module catalog, UI layout visibility and Work as navigation never grant execution. Source actor labels are provenance only. Scope predicates and all-related-resource visibility precede counts/pages/metrics/causal hops. Production identity/tenancy/RLS remains deferred; replacing development authorization requires replacing its trusted resource boundary too.

## Pause and drain

Disabling a subscription pauses new claims but continues fan-out. Already in-flight work may finish. Enabling resumes eligible backlog. Removed/missing code stays unavailable; nothing acknowledges an absent handler. New subscriptions receive future facts only—no implicit historical backfill.

Controls require distinct permissions, a caller-generated command UUID, expected revision and audit reason; UI additionally requires explicit confirmation and antiforgery. Keep the same UUID/request when retrying an uncertain response. Different content or actor cannot reuse it. Stale state must be reloaded, not silently merged.

`derp events drain --max-deliveries 100 --max-seconds 60 --actor operator --json` uses the same engine, not a retry bypass. It processes immediately eligible work/downstream deliveries and waits for its own in-flight results; it does not wait for scheduled retries, paused subscriptions or other owners' leases. Reported stop reason is `empty`, `limit`, `deadline` or `cancelled`. Remaining-due is a bounded authorized observation (null means unknown), not a claim that the entire queue is empty. Cleanup may extend the claim deadline briefly to roll back safely.

## Lease loss and shutdown

Claims increment lifetime attempts and create attempt history in one short transaction. Heartbeats use separate connections and token/owner/expiry checks. Completion must match a live lease and commits with business mutations and outgoing child events; a stale/expired token forces all effects to roll back. Never recover by changing tokens/payloads/history manually.

SIGINT/SIGTERM stop claims and cancel/roll back in-flight work through the same fences. A hard crash leaves processing leases; recovery closes the attempt as abandoned and retries/dead-letters within its existing budget. Expired workers cannot close a newer owner's attempt. Repeated crashes consume the same bounded budget.

## Retry and redrive

Transient handler failures roll back business work and schedule bounded exponential retry with jitter. Permanent authorization/contract failures and exhausted budgets become retained dead letters. Exception messages, SQL details and payloads are never logged or put in metadata diagnostics. Inspect safe retained outcomes and deployment/service configuration first.

In **Events Administration → Dead letters**, the queue lists deliveries that stopped retrying automatically, filtered by when the source event was published (not when the delivery failed). Open a row to review its latest failure and retained attempts. If authorized, use **Retry delivery** on that detail page and record why it is safe to retry.

Fix the cause, inspect current revision/pause/code availability, then redrive only a dead letter. Redrive adds a bounded retry budget without resetting attempt numbering or duplicating event/delivery history. It does not enable a paused subscription. Replaying the same control UUID returns its retained receipt rather than granting another budget. Keep the reason and incident ownership in audit evidence.

Database handlers must use the supplied transaction, identity, authorizer and publisher; independent commits/external side effects are outside V1. External consumers would need downstream idempotency—there is no exactly-once promise.

## Planning caveat

Stock activity notices are advisory, not complete freshness certification. Late dispatch/other planning changes exist. Explicit refresh records its actual PostgreSQL snapshot and observes only source transactions visible in it. Delayed/out-of-order deliveries never clear newer notices. A new scope does not request historical backfill. No automatic refresh, purchasing, allocation changes or accounting is authorized by a notice or a zero count.
