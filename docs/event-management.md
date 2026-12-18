# Event Management V1

Native PostgreSQL, structured CloudEvents 1.0, at-least-once delivery. Not event sourcing, FIFO or asynchronous accounting. Modules own typed C# contracts and handlers; actual causal history is distinct from configured topology and the project-reference graph.

## Runtime

The unified [runtime host's events role](runtime-and-scheduling.md) and `derp events drain` share one bounded dispatcher; the Worker executable has been retired. Publication requires an existing active PostgreSQL transaction. Business facts/envelopes/references/fan-out commit together. Handlers use the supplied transaction/service principal; effects, child events and fenced completion commit together. Heartbeats, recovery, safe diagnostics, bounded exponential retry/jitter and retained dead letters are shared, never transport-specific.

Worker service grants default to none. `events.workers.run` enables the technical worker only; each consumer still needs its business grants. Host settings precedence is host defaults/files → database settings → environment → command line. Runtime identity/policy is snapshotted at startup. No host migrates on startup; see [database migrations](database-migrations.md).

## Reads and controls

- `/api/events/catalog`, `/catalog/{type}`, `/modules`, `/modules/{key}`, `/topology` inspect code.
- `/api/events`, `/{id}`, `/{id}/trace` inspect retained facts. `includePayload=true` additionally requires `events.payload.read`.
- `/api/events/subscriptions[/{id}]`, `/deliveries[/{id}]`, `/deliveries/{id}/attempts`, `/metrics` inspect operational state.
- POST `/subscriptions/{id}/enable`, `/subscriptions/{id}/disable`, `/deliveries/{id}/redrive`: antiforgery plus `commandId`, `expectedRevision`, `reason`. No publish/edit/delete endpoint.
- CLI: `events catalog list|show`, `modules list|show`, `topology`, `list`, `show`, `trace`, `subscriptions list|show|enable|disable`, `deliveries list|show|attempts|redrive`, `metrics`, `drain`. `--format json` is events-local; `--json` remains supported. Code discovery needs no database; persisted queries require explicit connection; writes also require an operator actor.
- Read-only Development MCP tools call these same catalog/query services, not a privileged agent path. No mutation/publication tool.

Read/control services enforce distinct `events.*` permissions. Scope is trusted host input, never a filter or actor label. V1 accepts only local scope without tenant/legal-entity IDs. A separate host `IEventResourceVisibility` supplies actual resource visibility; **every** linked entity must be allowed. The SQL boundary precedes totals, page selection, metrics, delivery joins and every causal hop. Default is deny; trusted database-wide local/development hosts explicitly opt in. Bounded allowlists (256 typed UUIDs) support restrictive hosts/tests; this is not production tenancy/RLS. Replacing host authentication requires supplying the matching resource boundary, not retaining development's database-wide authority.

Metadata DTOs never retrieve envelopes, payloads, lease tokens or raw exception/SQL messages. Event detail fetches an envelope only after independent payload authorization. Contract schemas describe static code, not real payload examples. Unreadable facts return not-found; denied capability access returns forbidden.

Pages: 1–100, offsets ≤100000. History windows: increasing UTC, maximum 31 days (default 7 days). Metrics: 1/6/24-hour buckets. Traces traverse causation, not correlation, with depth ≤16/nodes ≤200 and explicit truncation. UUID entity-reference filtering uses relational indexes, never payload JSON scans.

Enable/disable/redrive receipts are immutable and include actor/reason/request identity/result. Same command/request replays the retained result even after its expected revision becomes stale; different content/actor cannot reuse the UUID. Concurrent duplicate commands serialize. Pause keeps future fan-out/backlog; missing code remains unavailable. Redrive accepts only dead letters, preserves event/delivery/attempt identities, adds one bounded retry budget, and never resumes a paused subscription.

## Workspace and widgets

Event screens have distinct Razor routes: `/administration/events` (summary), `/administration/events/catalog[/{type}]`, `/administration/events/modules`, `/administration/events/topology`, `/administration/events/explorer[/{id}[/trace]]`, `/administration/events/subscriptions`, `/administration/events/deliveries[/{deliveryId}]`, `/administration/events/dead-letters`, and `/administration/events/entities`. No query-string page switch controls rendering; old `/events` and `?tab=` bookmarks redirect to canonical routes. Navigation starts the target screen without carrying unrelated filters.

Catalog supports search/module/classification/contract-status/paging; history supports UTC/type/correlation/entity/paging; subscriptions support search/paging; deliveries add delivery status; detail alone offers protected payload opt-in. Modules/topology/trace do not show a filter form. Applicable filters call the same authorized services; unsupported/unready storage reports an error, never specimen counts.

Twelve owner-shared typed widgets use the existing registry/composer and request-scoped services. Rendering is thin compiled Razor; no queries in views. Summary/throughput share an authorized request read. Controls declare their actual composite form contract, independent command permission, antiforgery, command UUID/revision, explicit confirmation/reason and reload-on-conflict behavior. Discovery exposes definitions, not business widget models. Standalone rendering remains unsupported.

Administration navigation and All pages expose the workspace. Item records contribute a fixed Event history tab using the same portable typed entity widget (`ims.inventory.item`), with resource checks independent of layout visibility. Changing tabs never eagerly fetches their sibling business data.

## Stock → Planning advisory slice

Stock publishes only `derp.wms.stock.received.v1`, `issued.v1`, `adjusted.v1`, `transferred.v1`, from its common transaction writer (including allocated shipments, staging transfers and purchasing receipts). A transfer remains one balanced movement/fact. Explicit typed item/warehouse/bin/movement and actual process references accompany publication. Command replay does not fabricate a second fact or backfill legacy movements. Manual coordinators must supply the same publisher composition; an unconfigured writer fails closed.

Planning has one code-owned subscriber per Stock contract. It records deduplicated advisory notices only for existing affected item/warehouse scopes, including both sides of transfers, and publishes `derp.ims.planning.proposal-stock-change-recorded.v1` as a causal child for each newly recorded notice. Missing scopes are successful no-ops, never fabricated proposals. The service needs `RecordProposalStockChange` for the item and warehouses in addition to `events.workers.run`.

Proposal detail across programmatic/CLI/API/UI includes retained activity and unobserved counts. No handler refreshes, purchases, reserves stock or posts accounting. Explicit refresh preserves its actual PostgreSQL snapshot (`pg_current_snapshot`); observation uses each fact's original xid8 via `pg_visible_in_snapshot`, never timestamp/FIFO guesses. The shared scope revision serializes notice/refresh races. A delayed notice already represented in the latest snapshot is recorded as observed; it never clears a newer unobserved notice. First observation is retained and cannot be reset/overwritten. Conversion keeps its existing live validation.

Notices are advisory, not complete freshness certification: delivery can lag, other inputs can change, and new scope creation does not request historical backfill.
