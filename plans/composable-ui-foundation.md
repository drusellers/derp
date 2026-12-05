# Composable UI foundation — diagnostics-first vertical slice

## Context
Introduce stable screen identity and an explainable, bounded request trace before dynamic composition. Existing screens must remain valid without opting in. This plan covers Phase 1 only.

## Findings / conflicts
- Repository browser UI is **Razor Pages**, not MVC controllers (`AGENT.md`, `docs/web-routes.md`). Dru explicitly selected an MVC customer pilot; retain all existing Pages alongside it.
- Login is intentionally deferred; `web-dev` and the development workflow authorizer are not authentication. Dru selected an explicit development-only local diagnostic session, activated on the pilot with `?debug`; this is a tooling boundary, not ERP user authentication.
- Customer has a combined editor at `/master-data/customers/{id?}` with address/terms POST handlers, not a separate read-only detail page. An additive MVC detail route avoids disrupting those workflows.
- Startup uses native DI, explicit `UseRouting`, `MapRazorPages` and minimal `/api` endpoints. MCP already checks Development, literal loopback Host and remote address to limit local tooling.
- Shared layout lives in `Pages/Shared/_Layout.cshtml`; MVC must reference it explicitly and supply its own view imports/start. Existing layout safely handles non-Page models.
- No existing `ActivitySource`, `ActivityListener`, `AddAuthentication`, or `AddAuthorization` registrations found in `src` on initial scan.

## Approach
### Customer MVC pilot
- Add `GET /master-data/customers/{id:guid}/detail`, named `customer.detail`, using native `AddControllersWithViews` / `MapControllers` alongside existing Pages. Dru approved this additive route. Use dot-separated route names, allowing hyphens within a segment (for example, `abc-def.detail`). Link from the existing customer editor and back to it; no redirect or editor migration.
- Mark the action `[Screen("sales.customers.detail")]` (confirmed by Dru); use a small attribute and constants, not a registry/routing engine. Native endpoint metadata supplies identity without a database lookup. Canonical link generation uses the native named route for now; defer a screen-aware link service.
- Check the existing `IOperationAuthorizer.IsAllowed("ReadCustomer", id, ct)` before reading. Denied access returns 403 without querying/rendering; absent customer returns 404. Keep the development authorizer's limitations explicit.
- Query `CustomersDbContext.Customers.AsNoTracking().SingleOrDefaultAsync` once. Return a strongly typed `CustomerScreenContext(Customer Customer)` and compiled Razor view. No invented Company context: customer masters currently have no company association. No context service, DbContext in the model, lazy loads, extra address/financial queries or mutations.
- Show number, name, active status and primary contact fields; Razor encoding and existing theme tokens apply. MVC gets its own imports/start and explicitly uses `/Pages/Shared/_Layout.cshtml`; do not relocate the shared Page layout.

### Instrumentation and trace lifecycle
- Keep generic collection/access code separate from UI identity code under host `Diagnostics/` and `UiComposition/`; no new project until another host needs it. Use native `ActivitySource` (`DERP.UI`), plus a small generic diagnostics source if needed; no external telemetry service/package required.
- Middleware after routing wraps metadata-bearing endpoints in `screen.execute` (through response rendering); records `screen.resolve`. Controller wraps the resolved entity lookup/permission check in `context.resolve`, with child `db.customer.get`. An opt-in MVC result filter wraps Razor result execution in `screen.render`, including the shared layout. Instrument centrally where possible; context timing stays in the controller for this first slice. Mark safe error/cancellation status without logging exception text or entity values.
- Do not fabricate composition/widget/SQL spans or metrics. Toolbar shows screen key, measured context/render/screen/server durations and the actual waterfall; composition, SQL counts and widgets are explicitly not measured yet.
- Initialize/dispose an `ActivityListener` with host startup/shutdown, before serving requests. Listen only to named DERP sources and `Microsoft.AspNetCore` request activities; retain snapshots only for selected debug requests. ASP.NET request activity starts before middleware, so retain its final snapshot on stop after selection, rather than claiming late sampling captures its start callback. Do not alter global W3C ID settings or depend on an external listener.
- Copy completed spans to immutable DTOs with trace/span/parent IDs, UTC start, duration, allowlisted scalar tags/events and safe status/error codes. Never retain `Activity`, HttpContext, entities, SQL/parameters, URL/query strings, cookies, baggage, arbitrary exception messages or stacks. Bound event/tag counts and string lengths as well as spans.
- TraceStore: locked/thread-safe state and immutable read snapshots, injected `TimeProvider`, default five-minute TTL, 500 active+completed requests and 500 spans/request; bounded options validated at startup. Periodic expiry plus capacity eviction also covers pending/abandoned requests. Expose truncation/eviction as diagnostic states, never fail business execution.
- Associate each capture with the server request span and owning local session, not just client-supplied distributed TraceId. Capture only descendants of that request; exclude sibling/unrelated work. Reused incoming `traceparent` IDs must never merge/overwrite captures across sessions. Retrieval by TraceId resolves only the owning session's unambiguous capture; collisions fail closed rather than exposing another request.
- Track request-root stop and outstanding eligible child activities; completed means the ASP.NET request root has stopped and tracked children are closed. Pending traces remain pending until then (or expire); exceptions, aborts, re-execution and out-of-order stops must not leak collector state. No arbitrary delay or Razor-time completion heuristic.

### Local diagnostic access and toolbar
- Host bootstrap/environment opt-in `DERP_UI_DIAGNOSTICS=true` (read from bootstrap configuration, not business DB settings), Development environment, explicit loopback Host and loopback peer are all required. Ignore forwarded headers for this boundary; null/non-loopback peer fails closed. This intentionally supports direct local development only, not proxies/public hosts.
- On an allowed pilot GET containing the `debug` query key (including bare `?debug`), validate browser origin/fetch metadata and issue/validate a random, expiring Data Protection-protected diagnostic-session cookie (HttpOnly, SameSite=Strict, Secure on HTTPS). Accept direct navigation or same-origin access, reject cross-origin/cross-site activation and retrieval. No third-party CORS. Query flag is activation only, never authorization; no cookie token in markup, URL or logs. Existing session alone does not activate other screens or future requests lacking `?debug`.
- Only the allowed active capture renders the toolbar shell and trace ID. Apply no-store to debug HTML and trace responses. Add `GET /api/_diagnostics/traces/{traceId}` via MVC controller to honor the repository's JSON-under-`/api` convention (deliberate deviation from brief example). Enforce all local gates plus protected-session ownership on every fetch; trace ID alone grants nothing. Invalid IDs return 400; unavailable/foreign captures indistinguishably return 404; known pending returns 202, completed returns 200. Production/disabled routes reveal no trace data.
- Browser fetches after page load with same-origin credentials and bounded polling for 202; stop on ready, timeout, 404, denial or navigation. Exclude retrieval and static assets from collection. Use a small native JS/CSS toolbar with accessible disclosure and waterfall rows ordered by parentage/start time, relative offsets and duration. Use textContent, not HTML injection; handle missing parents, zero durations and truncated traces. No new UI library, bundler dependency or client framework.
- Document that this is trusted-local developer authorization, not real ERP user auth; future authentication can replace the access gate without changing screen metadata or snapshot contracts.
- Fail closed for diagnostic access: Development plus explicit host opt-in, literal loopback Host/peer, same-origin browser checks and a protected short-lived local session; `?debug` activates collection/toolbar but is not an access credential. Trace retrieval also checks session ownership.
- No widgets, layout persistence, route engine, context resolver framework or generalized contributions yet.

## Files to modify
Existing:
- `src/hosts/DERP.Web/Program.cs` — MVC/DI registration, collector startup, routing middleware and diagnostic API classification if needed.
- `src/hosts/DERP.Web/Pages/Shared/_Layout.cshtml` — conditional inspector shell/assets only.
- `src/hosts/DERP.Web/Pages/MasterData/Customers/Edit.cshtml` — additive detail link for saved customers.
- `src/hosts/DERP.Web/DERP.Web.csproj` — update host description for MVC; no new runtime packages expected.
- `AGENT.md`, `docs/web-routes.md`, `docs/ui-design.md`, `src/hosts/DERP.Web/README.md` — document explicitly approved additive MVC exception, local debug usage/security and unchanged editor.
- `docs/glossary.md` — add concise UI vocabulary entries, clearly distinguishing architectural terms from implemented capabilities.
New (grouped by capability, final file granularity kept small):
- `src/hosts/DERP.Web/UiComposition/{ScreenAttribute,ScreenKeys,ScreenExecutionMiddleware,ScreenRenderFilter,UiDiagnostics}.cs`.
- `src/hosts/DERP.Web/Controllers/CustomersController.cs`, `Models/Customers/CustomerScreenContext.cs`, `Views/Customers/Detail.cshtml`, `Views/{_ViewImports,_ViewStart}.cshtml` (all under the Web host).
- `src/hosts/DERP.Web/Diagnostics/` — options, access/session gate, immutable snapshots, collector, TraceStore, trace controller and service registration.
- `src/hosts/DERP.Web/Pages/Shared/_DeveloperToolbar.cshtml`, `wwwroot/js/diagnostics.js`, `wwwroot/css/diagnostics.css`.
- `tests/DERP.Web.Tests/{ScreenDiagnosticsTests,TraceStoreTests,DiagnosticAccessTests,CustomerDetailWebTests}.cs`, `diagnostics.test.cjs`.
- `docs/composable-ui.md` — decisions, trace/access contracts, limits, implementation scope and later phases.

## Reuse
- `Program.cs`: `AddDerpCustomers`, existing native DI/`UseRouting`, explicit bootstrap configuration; MCP loopback/Host checks as precedent, not a reusable browser policy (MCP rejects all browsers).
- `src/subsystems/mdm/DERP.Customers/Entities/Customer.cs`: actual resolved entity and existing private-set domain data.
- `Pages/MasterData/Customers/Edit.cshtml.cs`: established no-tracking lookup and unchanged maintenance handlers.
- `src/platform/DERP.Abstractions/BusinessOperations.cs`: `IOperationAuthorizer`; `ReadCustomer` is already used by Sales, EDI and FDD. Never use `DevWebActor` or workspace role selector as authority.
- `Pages/Shared/_Layout.cshtml`, `wwwroot/css/tokens.css`: shared theme/navigation; existing `ProcessMap.Resolve` tolerates MVC models.
- `tests/DERP.Web.Tests/DerpWebApiTests.cs`: `DerpWebApplicationFactory`; `WebWriteTests.cs`: real PostgreSQL migration/fixture patterns. Diagnostic middleware tests supply a loopback peer explicitly; never relax production code for TestServer's missing peer.
- Existing NUnit, node:test `.test.cjs` and native JS patterns; injected `TimeProvider` for deterministic expiration tests. No schema/migrations or business settings/FDD change: host-only development tooling opt-in is not durable ERP policy.
- No existing ActivitySource/listener, generic feature-management service or usable authenticated-user policy found. Workspace role presentation is not feature enablement or authorization; do not build future widget gating from it.

## Steps
- [x] Resolve preferences: MVC, customer, additive detail route, local session with `?debug` activation.
- [x] Inspect host, customer query/editor, authorization, layout and test patterns.
- [x] Add MVC pilot and explicit resource read authorization, metadata, typed context and view.
- [x] Add native activity boundaries and opt-in middleware/result filter without affecting conventional screens.
- [x] Implement bounded sanitized snapshots/store/collector and verified request completion lifecycle.
- [x] Add fail-closed local activation/session gate and session-owned trace retrieval.
- [x] Add conditional toolbar, bounded pending polling and accessible waterfall.
- [x] Add unit/integration/client tests, update architecture/routing/security documentation, run checks.

## Verification
- Unit tests: metadata identity, no activity assumptions when no listeners; parentage and result-filter lifetime; immutable sanitized snapshots including events/status, tag/string/event caps; exception/cancellation behavior.
- Store/collector tests: concurrent add/read/stop, out-of-order stops, pending→ready only after root completion, late children, expiry at boundary with a fake clock, active+completed eviction, 500-span truncation, shutdown disposal and no cross-request/session/host interference. Verify no collection for conventional/debug-off/retrieval requests and spoofed incoming trace IDs cannot join captures.
- Access matrix: enabled/disabled, Development/Production, valid/foreign Host, IPv4/IPv6 loopback/non-loopback/null peer, spoofed forwarding, Origin/fetch metadata, missing/tampered/expired cookie, session A vs B and plain `?debug` without gates. Verify no-store headers and 202/200/400/404 behavior; no entity/contact/query/credential/SQL/exception details in trace payloads.
- Customer integration: existing entity displayed from a no-tracking context; deny `ReadCustomer` returns 403 before query; missing/invalid IDs return 404; debug on/off renders same business content. Existing editor tabs, POST/antiforgery/concurrency, new-customer route, navigation, API reference and unrelated Pages remain functional. Exercise compiled MVC view/shared layout discovery in actual HTTP tests.
- Client tests: polling bounded and cancelled, accessible pending/error states, correct tree/offsets with missing parents/zero durations, no text injection and no retrieval without an enabled shell.
- Implementation checks: `dotnet build derp.slnx`; `mise run test -- tests/DERP.Web.Tests` (repository-managed disposable test databases, never direct legacy-default DB tests); `node --test tests/DERP.Web.Tests/diagnostics.test.cjs`. Build/test may invoke existing client restore targets; run only after plan approval.
- Manual: Development host with `DERP_UI_DIAGNOSTICS=true`, open a real customer's `/detail?debug`; inspect completed HTTP → screen.execute → context.resolve/db.customer.get and screen.render hierarchy after initial response. Reload without `?debug` and confirm no toolbar/capture. Confirm disabled/Production/another browser session cannot retrieve the trace. Check keyboard disclosure, mobile layout, both themes and existing customer editing.

## Execution results
- Implemented all six remaining steps; the trace API also uses a native MVC action convention to reuse the existing ResourcePlatformEndpointMetadata contract. This was required by the repository's API resource coverage test, not a new discovery framework.
- `dotnet build derp.slnx`: successful (two existing nullable warnings in RecordedHistoryTests/StatusBarTests).
- `mise run test -- tests/DERP.Web.Tests`: 705 passed, one failed, 706 total. The sole failure is `Sales_tax_addresses_shipping_and_invoice_posting_work_through_UI_and_API`, expecting 49.5 but receiving 55 at SalesTaxWebTests.cs:72. Reproduced identically in a separate untouched HEAD archive using the disposable database runner; unrelated business behavior left unchanged.
- `node --test tests/DERP.Web.Tests/*.test.cjs`: 31 passed, including six new inspector tests.
- `git diff --check`: clean.
- Actual HTTP integration verifies compiled MVC/shared layout rendering, a completed owned trace and no-tracking context. Real-browser visual/keyboard checks in both themes/mobile were not performed in this execution.

## Scope boundaries / decisions
No widget registry, regions, composition decisions pretending widgets exist, persistence, migrations, dashboard/personalization, SQL interceptor, deferred requests, ScreenInstanceId, telemetry exporter, generalized context resolver, new module framework or authentication rollout. Native MVC is an explicitly approved addition, not an app-wide migration. External telemetry remains compatible through ordinary ActivitySource semantics; diagnostic budgets, full platform extraction and real user authorization are follow-ups, not claims of this slice.
