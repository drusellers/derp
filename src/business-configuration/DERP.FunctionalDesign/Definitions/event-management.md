# Event Management: reviewed worker deployment

```fdd-definition
{"formatVersion":1,"id":"event-management","version":1,"bindingVersion":1,"title":"Event Management worker deployment"}
```

Review a native PostgreSQL at-least-once consumer deployment. This interview **checks existing stored settings/defaults and records decisions only**. It never starts a process, grants permissions, changes queue policy, resumes subscriptions, publishes facts, refreshes proposals or posts accounting. Do not enter credentials or connection strings.

Apply reviewed deployment migrations first. The runtime supports local single-database scope only, not production tenant identity/RLS. Environment and command-line overrides can differ from the database review; restart/recheck the actual host. DatabaseConfigured is not runtime verified or production ready.

## consume-events

Should a separately authorized service consume the registered integration events?

```fdd-question
{"id":"consume-events","kind":"boolean","required":true,"binding":"event-worker-enabled"}
```

Choose false until the deployment and narrow service grants are ready. False is an explicit decision, not unanswered. Unknown/new handlers are not granted by module registration.

**Mapping notes:** compiled read-only check of `Events:Worker:Enabled` and the exact configured `Events:Worker:AllowedOperations:0`…`:31`, or `DERP_EVENTS_WORKER_OPERATIONS`. True requires `events.workers.run`; false requires no grants and Web hosting disabled. Missing settings use owner runtime defaults (no grants, Web disabled). No automatic setting/removal/grant occurs. Supply an explicit connection outside this interview.

## hosting

Where will the operator run the shared consumer runtime?

```fdd-question
{"id":"hosting","kind":"single","required":true,"binding":"event-worker-hosting","options":[{"id":"worker","label":"Independent Worker application"},{"id":"web","label":"Opt-in Web hosting"},{"id":"both","label":"Both processes, safely competing"}],"when":[{"questionId":"consume-events","equals":true}]}
```

All modes use identical leases, retries, transactions and handler registration. A finite `derp events drain` is an operator action, not an always-running scheduler. Independent Worker starts no HTTP server and runs no migrations.

**Mapping notes:** `worker` checks `Events:Worker:Enabled=false`; `web`/`both` check true. Starting/stopping the separate Worker process is an explicit deployment decision this interview cannot verify. “Both” records reviewed intent; it does not claim a running second process. Pausing subscriptions is a separate audited control and continues fan-out.

## service-identity

Which non-human service label will identify execution and retained attempts?

```fdd-question
{"id":"service-identity","kind":"text","required":true,"binding":"event-worker-actor","when":[{"questionId":"consume-events","equals":true}]}
```

For example, `events-worker`. This is audit provenance, **not authentication or a grant**. Do not use the publishing user's identity or enter a secret.

**Mapping notes:** must exactly match existing `Events:Worker:ActorId` / `DERP_EVENTS_WORKER_ACTOR` or the `events-worker` default. Owner validation rejects empty/control-character/overlong labels. This answer never impersonates a person or writes the label.

## execution-bounds

What bounded runtime execution policy has the operator configured?

```fdd-question
{"id":"execution-bounds","kind":"json","required":true,"binding":"event-worker-bounds","when":[{"questionId":"consume-events","equals":true}]}
```

Supply exactly one complete object in an array. Defaults:

```json
[{"concurrency":4,"pollMilliseconds":1000,"handlerTimeoutSeconds":300,"retryBaseMilliseconds":2000,"retryMaxMilliseconds":900000}]
```

**Mapping notes:** owner validation maps these checks to existing `Events:Worker:Concurrency`, `PollInterval`, `HandlerTimeout`, `RetryBaseDelay`, `RetryMaxDelay`. Configuration stores durations as invariant .NET TimeSpan strings, for example `00:00:01`. Concurrency: 1–32; poll: 10 ms–1 minute; handler deadline: 1 second–30 minutes; retry base ≥10 ms, max ≥base and ≤1 day. The exact selected policy must match stored values/defaults. Exponential retries include bounded jitter. No automatic tuning is applied. Per-subscription attempt/lease policies remain code-owned; this interview does not invent dynamic overrides.

## consumers

Which implemented business consumer has been explicitly authorized?

```fdd-question
{"id":"consumers","kind":"single","required":true,"binding":"event-worker-consumers","options":[{"id":"stock-planning","label":"Stock → Planning advisory notices only"},{"id":"automatic-buying","label":"Automatic purchasing (unsupported)"},{"id":"external-webhooks","label":"External webhook delivery (unsupported)"}],"when":[{"questionId":"consume-events","equals":true}]}
```

Stock emits receipts, issues, adjustments and transfers. Planning retains advisory notices for existing scopes; missing scopes are successful no-ops. Delivery can lag. No notices is not a freshness certificate. Refresh remains explicit; conversion revalidates live facts.

**Mapping notes:** the supported slice checks an **exact** grant set `events.workers.run,RecordProposalStockChange`, via the existing allowed-operations keys/alias. No privilege is inferred from labels, essays, metadata or host mode. Unsupported choices block review instead of installing an adapter. No automatic grants are applied; an operator must configure narrowly scoped service authority. Production identity/RLS is not provided by this local-host review.

## operations-review

Record who will monitor leases/retries/dead letters and perform audited recovery.

```fdd-question
{"id":"operations-review","kind":"essay","required":false,"binding":"review-note","when":[{"questionId":"consume-events","equals":true}]}
```

Describe deployment migration review, actual host override verification, service grants, pause/backlog handling, shutdown, redrive reasons and incident ownership. Do not put payloads or credentials in notes.

**Mapping notes:** explicit human review/disposition only. No setting, subscription state or event is inferred. Claims/attempts are atomic; database handlers commit business effects/child events/completion together. Lost leases roll back effects. Redrive only dead letters, retain lifetime history, require command UUID/revision/reason/confirmation and never resume a paused subscription. External effects would require downstream idempotency and are unsupported in this slice.
