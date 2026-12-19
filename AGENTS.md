# Agent guidance

## Parallel development

Run `mise run init` and `mise run web` in the current worktree; each checkout has its own default database and listening port. Use the startup URL or `mise run cli -- dev info --json`, not a hardcoded port. A shared `DERP_DB` or explicit connection opts out of database isolation. See [parallel development hosts](README.md#parallel-development-hosts) for port overrides and diagnostics. If Compose is unavailable, use `mise run cli -- dev init` and `mise run web`; use `dev init --dedicated` for a Docker dependency owned by this worktree. Never remove shared PostgreSQL resources as part of worktree cleanup.

## Browser routing

Give independently navigable pages, resources and lessons real path routes (for example `/documentation/processes/order-to-cash`). Do not use fragments or query-string selectors as substitutes for subpages. Generate links to canonical routes and test direct loads and unknown identities.

Fragments are appropriate for sections within one page, skip links and editor tabs that preserve unsaved form state. Query strings are appropriate for filters, pagination, revision selection, diagnostics and contextual state (such as an attached document or an action within the current workspace), not choosing a different page. Preserve authorization and command boundaries when splitting routes.

## HTTP errors

Use [RFC 9457 Problem Details](https://www.rfc-editor.org/rfc/rfc9457.html) for all HTTP API error responses, including authentication, validation and unexpected failures. Return `application/problem+json` with an HTTP status matching the problem's `status`. Use stable problem types and machine-readable `code` extensions where useful; validation details belong in structured extensions, not a competing error envelope. Reuse ASP.NET Core Problem Details infrastructure and never expose passwords, tokens, stack traces or other sensitive internals. Browser pages may render human-friendly error views; non-HTTP interfaces retain their native error conventions.

For authentication bootstrap, operational APIs return **503** with `engine_setup_required` until initialization completes, then **401** with `login_required` when authentication is missing or invalid. Do not use 425 for initialization; it addresses TLS early-data replay. Keep liveness separate from setup readiness, and distinguish database unavailability from an uninitialized engine. These are requirements for changes, not a claim that every existing endpoint already complies.

## Business capabilities

Use the [capability vocabulary and identity contract](docs/capability-architecture.md) for new application operations. Declare operations in the owning module with `ModuleOperation`; link the operation to an owner-declared `BusinessCapabilityId`, or mark technical operations `IsInfrastructure`. Existing unadopted operations remain visible. Keep existing IDs stable and bind actual adapters explicitly; don't infer business capabilities from routes, UI keys or SQL. Discovery never grants execution authority or proves readiness.

## PostgreSQL-native architecture

DERP is a PostgreSQL-native modular ERP. PostgreSQL is a strategic platform dependency, not an interchangeable persistence provider. DERP actively leverages PostgreSQL capabilities for transactional integrity, concurrency, search, messaging, operational reporting and data lifecycle management.

Business semantics and orchestration remain primarily in .NET. PostgreSQL is responsible for durable state, data integrity, atomicity and efficient set-based operations.

When designing or changing code:

- Use PostgreSQL/Npgsql capabilities directly where they fit; do not introduce database-provider portability abstractions or reduce designs to a cross-database lowest common denominator.
- Keep domain decisions and cross-module workflow orchestration primarily in .NET, while enforcing durable invariants and atomic state changes in PostgreSQL.
- Preserve module ownership and transaction boundaries when using database capabilities across modules.
- Treat these statements as architectural direction, not a claim that every capability is already implemented.

See [Database Decision](README.md#database-decision) and the [source map](src/README.md) for project context and ownership boundaries.
