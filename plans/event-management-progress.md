# Event Management implementation checkpoint

Approved source: the reviewer's approval message for `plans/event-management.md`. Additional confirmed decisions: existing host-owned master CRUD is moved into shared application services; manual source/process journals are protected in every host. Dru is away: defer any further questions to the end and use fail-closed behavior where safety is uncertain.

## Completed gate: step 1 / milestone 0
- Owner C# module identities, subsystem membership, application method signatures, authorization aliases, resource/projection definitions and CLI ownership roots; no build-generated semantic catalog or JSON membership authority remains.
- Shared immutable registry/query/schema services and shared application/data registration. Common master and manual-journal mutation services are used by Web and CLI. Transaction-owning accounting coordinators and trusted batch integration retain their existing atomic boundaries; no fabricated account mappings or generic record dispatcher.
- Actual CLI command-tree and HTTP descriptor/resource-binding discovery, plus separately authorized UI registry projection; programmatic contracts and transport invocations remain distinct. No generic execution through metadata.
- Source/method inventory, immutable snapshots, source placement, schema allowlisting/export, trust boundaries, real adapter discovery, explicit-null patching, concurrency and source-journal protection verified.

## Historical prerequisite verification
- Solution build succeeds (two existing nullable warnings in Web tests).
- ModuleManagement: 14 tests passed.
- CLI: 208 tests passed excluding the pre-existing DataLoadPostgresTests failures; full run reproduced exactly three loader failures. A clean `git archive HEAD` baseline in `/private/tmp/derp-event-baseline-J68qKv` reproduces the same three missing-payment-term fixture failures. Do not treat them as event/module regressions or silently remove their checks.
- Focused Web/module/resource/master/profile/journal gate: 42 tests passed (`/tmp/derp-module-focused-web.log`). Broad partial-class WebWrite runs exceeded 180/300-second tool limits without reported test failures; use precise method filters or a sufficiently long final-suite timeout.
- Offline project-reference audit executed against the repository; its 5 Node tests pass.
- `git diff --check` passes. Disposable test databases only; no application reset, deployment migration or commit.

## Completed gate: step 2 / milestone 1
Typed module publisher/consumer declarations, classification markers, strict registry validation, generated payload schemas, module surfaces/topology, authorized code-only catalog queries and structured CloudEvents 1.0 construction are implemented. Stable fact/source/type UUIDv5 identities, scope/owner/DTO/reference validation and bounded envelopes are tested. EventManagement foundation: 10 tests passed; the module framework's 14 tests still pass with the new project.

## Completed gate: step 3 / milestone 2
PostgreSQL event/subscription/delivery/attempt/entity-reference/operator-receipt/registry-state schema, deployment migration and SQL retention/identity protections are implemented. The module-bound publisher uses only its caller's active native transaction and atomically persists envelope/reference/fan-out state. Pause/backlog preservation, immutable replay/conflict checks, concurrent bootstrap, manifest fencing (including stale serializable snapshots), additive migration/idempotent SQL and retained-history downgrade refusal are tested.

EventManagement: 21 tests passed. All migration models/snapshots: 1 test passed. Combined module migration/SQL-double-apply: 2 tests passed. Reviewed scripts generated without applying to an application database in `/tmp/derp-event-review-sql`.

## Completed gate: step 4 / milestone 3
Shared native queue/dispatcher/executor and thin Worker application now support atomic SKIP LOCKED claims/attempts, separate heartbeat connections, expired-lease recovery, bounded exponential retries/jitter, permanent/exhausted dead letters, lifetime attempt retention and transactional child publication/fenced completion. Separate allowlisted consumer identity defaults to no grants; handler service scopes cannot inherit browser/CLI user identity. Optional Web hosting and finite `events drain` share this engine. Drain reports remaining-due (explicitly unknown if bounded observation fails), counts and stop reason. Shared database → environment → command-line settings precedence is preserved; startup never creates schema.

EventManagement: 32 PostgreSQL/foundation tests passed, including concurrent claims, live heartbeat/shutdown, stale completion after business writes, worker death/recovery, rollback of outgoing events, restrictive grants and continuous hosting. CLI: 2 drain contract/security tests passed. ModuleManagement: 14 passed. Focused Web resource/module runtime gate: 22 passed. Solution build passed with only the two existing Web-test nullable warnings.

## Completed gate: step 5 / milestone 4
Implemented bounded event/entity history/detail/causal trace, subscriptions, deliveries/attempts and metric queries, plus immutable enable/disable/redrive receipts. Trusted local/resource predicates precede totals, pages, joins, metrics and traversal; default resource visibility denies. Payload access is independent. Metadata never retrieves payloads, lease tokens or raw error text. Concurrent duplicate operator UUIDs serialize; revision conflicts and request-identity reuse are rejected. Redrive grants one bounded budget without resetting lifetime history or pause state.

Seventeen HTTP routes, full event CLI inspection/control groups (`--format json` compatibility included), fourteen read-only guarded MCP tools, module operation schemas and four resource-catalog entries reuse these services. No administrative publication/deletion API. See `docs/event-management.md` for boundaries and limits.

EventManagement: 39 passed. Focused HTTP/MCP/resource/API-reference gate: 30 passed. ModuleManagement: 14 passed. CLI module/event contract gate: 8 passed. Solution build and diff whitespace gate passed (only existing Web-test nullable warnings).

## Completed gate: step 6 / milestone 5
`/events` now offers authorized summary/throughput, catalog/schema, module surfaces, tabular configured topology, explorer/detail/causal trace, subscriptions, deliveries/attempts, dead letters and typed entity history. Twelve owner-shared widget definitions/loaders reuse the existing registry/composer. Native Razor renders prepared DTOs only; summary/throughput share an authorized request read. Controls declare actual composite form/submission contracts, require confirmation/reason/antiforgery and retain command/revision checks. Navigation, semantic workspace address, module/widget discovery and a fixed Item Event history tab are registered without module-to-Web references.

Focused UI/API/resource/registry/navigation gate: 34 passed. ModuleManagement: 14 passed. Solution build passed with only existing nullable warnings; whitespace/audit gates passed. Unready event/layout storage returns an explicit error, not fabricated activity.

## Completed gate: step 7 / milestone 6
All four real Stock contracts publish through the shared transaction writer, including allocated shipments/staging transfers and purchasing receipts with real process references/correlation. Unconfigured writers fail closed. Existing command replay does not fabricate/backfill facts. Planning's four code-owned consumers retain per-event/subscription/scope notices only for existing scopes and emit a causal child; proposal detail services/CLI/API/UI expose the advisory history. Explicit refresh stores its PostgreSQL snapshot and acknowledges only facts visible in it via original publishing xid8. Scope revisions fence refresh/consumer races; late/out-of-order delivery never clears newer activity. SQL retains immutable notice identity and first observation.

Accounting regression: 254 passed (including seven new integration cases); independent thin Worker process/SIGTERM: 1 passed. New tests cover causal trace/item references, both transfer sides/no-op scopes, duplicate invocation, whole parent rollback, delayed delivery, held publication excluded from refresh snapshot, and concurrent refresh/dispatch. CLI: 211 passed excluding the same three baseline loader failures. Stock: 44 passed before two final assertion cases; event platform: 39 passed; migrations: 7 passed; module registry: 14 passed. Relevant receiving/outbound/proposal Web workflows: 4 passed after correcting a stale test expectation from vendor edit URL to its existing canonical detail URL. Broad Web run reached 147 passing tests before a 240-second time budget; no failure was reported in that incomplete run.

## Completed gate: step 8 / milestone 7
Published `event-management` FDD v1 with compiled owner-validated read-only checks of actual stored worker defaults/settings, explicit unsupported blockers, conditions, human review and stale-plan protection. It never grants privileges, writes policy or starts processes. Runtime bootstrap shares the owner configuration validator. Operator guide, architecture/source map, scope/classification/schema caveats, migration notes, routes/UI/module discovery and glossary are updated. Safe categorical failure diagnostics expose no raw messages/SQL/payloads.

### Final release verification
- **2106 tests passed, zero failures**, across all 28 test projects, with exactly four verified pre-existing failures excluded. Includes Web 930, CLI 211, Accounting 255, FunctionalDesign 107, Stock 46, EventManagement 39, ModuleManagement 14 and Migrations 7. Full log: `/tmp/derp-event-release-verified.log`.
- The initial unfiltered full run exercised 2110 tests and exposed four baseline failures plus three stale contract/navigation assertions. Those three expectations were corrected and the complete filtered suite rerun successfully; no new failures remain.
- Baseline exclusions: three `DataLoadPostgresTests` missing-payment-term fixture failures, reproduced on clean HEAD (`/tmp/derp-baseline-cli-canonical.log`); one `Sales_tax_addresses_shipping_and_invoice_posting_work_through_UI_and_API` expected 49.5/actual 55, independently reproduced on clean HEAD (`/tmp/derp-baseline-sales-tax-web.log`). Baseline source: `/private/tmp/derp-event-baseline-J68qKv`. Their business checks are not removed or silently changed.
- **3 Playwright browser workflows passed** against a uniquely named migrated disposable database, including native pause/resume, catalog/schema/mobile layout, JavaScript-disabled topology/navigation. Log: `/tmp/derp-event-browser-gate.log`. Browser database was dropped afterward; no user database was changed.
- Offline architecture audit: **5 passed**. Client tests: **5 passed**; TypeScript/frontend build passed. Final idempotent SQL generated/reviewed at `/tmp/derp-event-final-sql`; migration tests verify combined double apply, snapshots and retained-history safeguards.
- Independent Worker process handles a real Stock fact without Web and shuts down cleanly on SIGTERM; causal/snapshot/rollback/race tests passed. Source/build/schema/authorization coverage and `git diff --check` passed.

### Handoff
All eight approved milestones are implemented. No further design questions arose. Deployment remains explicit: apply reviewed migrations to the chosen application database, configure the narrow consumer service grants, then choose Worker/Web/drain hosting. Default service grants remain **none**. Production identity/tenancy/RLS, external-effect consumers, graphical topology and valuation/accounting changes remain out of scope. No commits were made, and no reset/migration was performed against a user application database.

Pre-existing item-measurement work is preserved; its adapters now call the shared authorized measurement service without changing its UI/profile semantics. Other pre-existing TODO/FINISH changes remain untouched.
