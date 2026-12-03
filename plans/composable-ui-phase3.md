# Composable UI Phase 3

## Scope and decisions
Finish the existing customer/AR vertical slice: module-owned registration (already present), code-defined capability gating, structured composition decisions, request-scoped authorized read deduplication, and centrally instrumented EF commands surfaced in the local inspector. No layout persistence or personalization.

Repository inspection found no implemented feature manager. Dru selected explicit startup capabilities, not new database switches/FDD policy. Onboarding/configuration completion is not inferred as enablement. Disabled UI capabilities never disable business commands or grant permission.

## Approach
- Freeze explicit capability registrations; widgets declare a required capability. Explain disabled/mismatched/denied/included/failed contributions using sanitized activity events with placement occurrence indexes.
- Scoped, bounded read cache with complete typed query keys, authorization on every call, sequential factories (no concurrent shared EF operations), failure/cancellation eviction and no cross-request reuse. Use it in the AR widget; prove two placements issue only one AR read.
- Shared DERP.Data DbCommandInterceptor attached centrally by DerpDbContext, including manually constructed module contexts. Observation is opt-in via a request-owned ambient capture; no raw SQL, parameters or errors retained. Count/time reader/scalar/nonquery commands, failures/cancellations and bounded keyed template fingerprints for *potential* duplicates. Raw Npgsql and connection/transaction work remain outside EF command coverage.
- Preserve bounded/owned TraceStore and existing debug/grid gate. Root summaries survive dropped command spans; capped event/fingerprint collections report truncation. Inspector displays measured SQL/cache summaries and actual composition decisions using native HTML/JS.

## Critical paths
- `src/platform/DERP.Data/EntityFramework/DerpDbContext.cs` and new `Diagnostics/` infrastructure.
- `src/hosts/DERP.Web/UiComposition/`, owner widget registrations/loaders, `Diagnostics/TraceSnapshot.cs`, collector/middleware and shared inspector/client.
- Data/Web tests, deterministic browser fixtures and `docs/composable-ui.md`.

## Verification
- Data tests: sync/async EF reader/scalar/nonquery interception; failure/cancel; no SQL hashing or command spans outside observation; fingerprint confidentiality; limits and request isolation.
- Composer/cache tests: feature disabled skips authorization/loading, decisions, every-call authorization before cache access, typed/resource/parameter separation, concurrent equivalent reads, serial different reads, retries after failure/cancel, bounds and reentrancy.
- Actual HTTP: default two EF reads, owner-denied/feature-disabled AR has no AR read, duplicate AR placements reuse one query, completed session-owned trace contains decisions and metrics without business contents.
- Build solution; repository-safe Web/Data test runs; native JS and browser inspector regressions. Known unrelated sales-tax assertion remains documented if encountered.

## Results
- Implemented the requested code-defined capability policy, final per-occurrence decisions, authorized scoped read cache, shared EF interceptor and inspector summaries.
- Actual HTTP tests verify two default EF commands, one AR read for repeated placements, no AR read or authorization for disabled capability, no AR read/cache access for denied permission, fresh caching on the next request, and retained totals under a one-span trace budget.
- Full Web suite: **755 passed, one known pre-existing sales-tax failure**, 756 total. The unchanged assertion at SalesTaxWebTests.cs:72 expects 49.5 but receives 55; prior baseline reproduction is recorded in the Phase 1 plan. No unrelated business behavior changed.
- Data suite: **10 passed**, including all command modes, sync/async, failure/cancel, bounded detail capture, no capture outside observation and nested/concurrent scope isolation.
- Native JavaScript: **38 passed**. Browser inspector/grid/toggle fixtures: **20 passed** across both themes/mobile, with and without JS for the native header controls.
- Solution builds; git diff whitespace check clean. No migration, business-setting switch, production trace exposure or external telemetry dependency added.
