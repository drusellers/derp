# DERP.EventManagement

Code-owned event declarations and authorized discovery, followed by native PostgreSQL transactional publication/delivery. See the approved `plans/event-management.md` and implementation checkpoint for gate status.

## Contracts and discovery

Modules use `ModuleEvent.Publishes<T>` and `Consumes<T,THandler>` in their normal C# definitions. The registry validates versioned namespaced kebab-case identities, exact payload types, one authoritative originating module per V1 contract, related entity types, handler references and bounded retry/lease policies. Consumer activation is a typed code delegate; persisted data never selects a CLR type.

Classification is Domain, Integration or External. Domain markers/catalog entries do not make an event a durable integration message. Retired contracts cannot be newly published. Registry-generated schemas, module surfaces (including empty ones) and textual topology require no database or business execution. Runtime traces are a separate persisted concern.

`EventCatalog` is the shared authorized query surface. Contracts require `events.catalog.read`; topology requires `events.topology.read`. These are definition-inspection permissions, never payload or business execution grants.

## Envelope

Platform-owned structured CloudEvents 1.0 uses stable UUIDv5 identity from the business fact UUID, source and type; `time` is the occurrence time. Extension attributes are lowercase (`correlationid`, `causationid`, `scopeid`, `actor`). Related entity UUIDs are separate structured references, not arbitrary JSON searches. Envelope size is bounded to 256 KiB.

Publication requires a trusted registered module, exact concrete DTO, actor and supported host scope. V1 supports only the current local database scope; tenant/legal-entity scope is not inferred from actor labels or query fields. Unsupported scope and ownership fail closed. Administrative arbitrary publication and event sourcing are not capabilities.

## Persistence and publication

Deployment migrations create `events.event`, `subscription`, `delivery`, `delivery_attempt`, `entity_reference`, `operation` and `registry_state`. Immutable history/identity protections are enforced in PostgreSQL as well as read-only EF boundaries. Delivery attempts retain lifetime numbering and a separate absolute retry budget, so later audited redrives do not erase history.

`PostgresEventPublisherFactory.ForModule<TModule>()` binds publication authority to a registered module type. Its publisher requires the caller's active `NpgsqlTransaction`, never opens an independent transaction and never silently falls back to autocommit. Exact replays compare envelopes and reference sets; conflicting identities fail. Disabled subscribers still accumulate deliveries. No implicit historical fan-out is performed on replay.

Registry reconciliation preserves pause state and identities. A changed registry requires a deliberate higher code manifest version; old/same-version incompatible hosts cannot replace it. Transaction/row locks prevent stale serializable snapshots from accepting old generations. Bootstrap never executes handler constructors or database migrations. See [database migrations](../../../docs/database-migrations.md).

## Runtime, adapters and advisory integration

`EventDeliveryQueue` / `EventConsumerExecutor` / `EventDispatcher` implement atomic claims/attempts, token/owner/expiry fences, heartbeat/recovery, bounded retry/jitter and retained dead letters. Thin independent Worker, optional Web hosting and finite CLI drain share this engine; no host runs migrations. Consumer grants default to none and never inherit the publishing user's identity. Handler effects/child events/completion commit together.

`EventQueries` and `EventOperations` enforce bounded trusted local/resource boundaries, independent payload access, safe categorical failure diagnostics and retained idempotent operator receipts. CLI/API/MCP and twelve existing-registry widgets reuse them. FDD v1 performs owner-validated read-only deployment checks, never grants or starts processes. Stock → Planning is advisory only and preserves actual PostgreSQL snapshot visibility rather than timestamp/FIFO assumptions.

See [architecture](../../../docs/event-management.md), [operator guide](../../../docs/event-operations.md), and [Worker](../../hosts/DERP.Worker/README.md). Registration never claims runtime/production readiness.
