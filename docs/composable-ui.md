# Composable UI — diagnostics-first foundation

Build an ERP with composable screens, not a UI framework containing an ERP. Phase 1 establishes a small opt-in seam; conventional Razor Pages continue working without composition metadata or UI database records.

## Decisions and repository reconciliation

- Existing browser routes remain Razor Pages. The explicitly approved native MVC pilot adds `GET /master-data/customers/{id:guid}/detail`; it does not replace the editor, create customer records or alter any POST/antiforgery/concurrency behavior.
- Route name `customer.detail` is distinct from stable screen identity `sales.customers.detail`. Use dot-separated route names; hyphens can occur inside a segment (such as `abc-def.detail`). `[Screen]` is native endpoint metadata, not a registry or routing engine. Named-route links use ASP.NET Core's existing link generation.
- `CustomersController` checks existing `ReadCustomer` authorization before querying. It reads one no-tracking Customer and passes a request-local `CustomerScreenContext` to a compiled Razor view. Widgets/renderers must treat detached entities as read-only. No DbContext, lazy loads or entity serialization into configuration.
- Customer masters have no company association; the pilot does not invent one. It deliberately excludes address and finance queries.
- The MVC view explicitly reuses `Pages/Shared/_Layout.cshtml`, theme and navigation. No runtime Razor compilation or frontend framework is introduced.
- Host-local `UiComposition/` owns UI identity/instrumentation; `Diagnostics/` independently owns collection, access and retrieval. A new platform project is unnecessary until another host consumes it.
- No generic feature manager or authenticated user integration exists to reuse. Workspace roles and `web-dev` are presentation/auditing, not permission. Existing development business authorization remains permissive; never deploy this learning host publicly.

## Try the inspector

With a migrated database and an existing customer:

```bash
DERP_UI_DIAGNOSTICS=true mise run web
```

Open the saved customer editor, follow **View customer details**, then append `?debug` to its URL. A native **Screen inspector** disclosure retrieves the completed request after page load. Reload without the query key to stop collecting/rendering diagnostics for that request, even if the cookie remains.

Access requires **all** of:

1. Explicit bootstrap/environment opt-in and Development environment.
2. Literal `localhost`, `127.0.0.1` or `[::1]` Host and a real loopback peer (null fails closed).
3. Same-origin/direct navigation browser metadata; cross-site/same-site-but-not-same-origin requests are rejected. Origin, when present, must match scheme/Host/port.
4. A random five-minute Data Protection-protected local diagnostic session cookie, issued only on an allowed screen GET with the `debug` query key. It is HttpOnly, SameSite=Strict, Secure on HTTPS.

This is **trusted-local developer authorization**, not ERP authentication. Do not use reverse proxies/forwarded headers to bypass the direct-peer gate. A trace ID alone, audit actor, workspace role or `?debug` is not authority. Future real user authorization can replace the local gate without changing metadata or snapshot contracts.

Debug HTML and retrieval use `Cache-Control: no-store`. No credential/session token is embedded in markup or query strings. The browser only receives the current trace ID and uses same-origin credentials for retrieval. Local session expiry can make a trace unavailable before its retention expires.

## Collection and lifecycle

A host-started/disposed ActivityListener observes `DERP.UI` and `Microsoft.AspNetCore`. It snapshots only selected requests, never retains Activity/HttpContext/entities, and does not alter distributed W3C IDs or require an external exporter.

```text
HTTP request
└── screen.execute
    ├── screen.resolve
    ├── context.resolve
    │   └── db.customer.get
    └── screen.render
```

Middleware after routing supplies execution/identity timing; the controller times resolution/querying; an opt-in MVC result filter times Razor execution, including layout rendering. Failures/cancellation record safe status/codes, never exception text. The explicit `db.customer.get` span times that query call, **not** SQL command counting or network-only database time.

The ASP.NET request activity begins before screen middleware. Selection reserves its identity, and its stop callback later copies the root snapshot. The collector tracks eligible child starts/stops; the trace becomes completed only after root stop and all tracked children close. Expiration cleans up abandoned requests. Children beyond the bounded span budget are dropped with a truncation flag, rather than creating unbounded outstanding-span state.

Captured ancestors are matched using both trace ID and the actual server-request span, excluding sibling requests. The store never merges traces on client-supplied `traceparent`. Retrieval resolves only captures owned by the local session; multiple captures with the same distributed trace ID in one session fail closed as ambiguous. Session A cannot inspect session B's capture even with the same distributed ID.

Snapshots contain IDs, parent IDs, stable operation names, UTC starts, durations, safe status, allowlisted scalar tags and allowlisted events. Limits: 16 tags/events each, 160 characters per tag string. Raw URLs/query strings, customer/contact data, cookies, baggage, SQL/parameters, credentials, exception messages/stacks and status descriptions are not copied. Unrecognized activity names become `operation` and the request name becomes `HTTP request`.

## Bounds and configuration

No database trace storage, migrations or persistent UI configuration are introduced. Defaults are five-minute retention, 500 active+completed captures, 500 total recorded/reserved spans per capture. Root capacity is reserved; truncation is explicit. Capacity evicts the oldest capture, and expiry applies to pending and complete requests. Periodic cleanup and all accesses use an injected TimeProvider.

Optional **bootstrap** settings (YAML, environment or command line, not DERP.Configuration business settings):

| Setting | Default | Validation |
| --- | --- | --- |
| `DERP_UI_DIAGNOSTICS` | false | explicit host opt-in |
| `UiDiagnostics:Retention` | 00:05:00 | 1 second–1 hour |
| `UiDiagnostics:MaximumTraces` | 500 | 1–5000 |
| `UiDiagnostics:MaximumSpans` | 500 | 1–5000 |

Environment examples use `UiDiagnostics__MaximumTraces`. Invalid bounds fail startup. Instrumentation is compatible with ordinary ActivitySource listeners/exporters; the in-process store is optional local tooling.

## Retrieval contract

`GET /api/_diagnostics/traces/{traceId}` uses MVC and the existing JSON-under-/api convention, rather than the brief's root `/_diagnostics` example. It has no Screen metadata and is not collected.

- 404: gate/session denied, foreign/missing/expired/evicted capture, or ambiguous ID.
- 400: malformed/all-zero trace ID **after** the caller passes access checks.
- 202: owned capture still pending.
- 200: completed immutable JSON snapshot, including truncation indicator.

The client waits for page load, retries 202 at most 20 times (250 ms delay), and aborts after eight seconds or navigation. Other statuses stop polling. No request fan-out. The waterfall uses one shared millisecond ruler and continuous gridlines, with parent-indented rows and rounded bars positioned by actual start/duration. Request, screen and data colors identify categories, not success or performance budgets; errors have a distinct color. Near-zero spans retain a visible marker and exact timing remains available. Fractional .NET timestamps preserve sub-millisecond offsets. Missing parents/truncation remain visible, and descendants extending beyond their root expand the time domain rather than disappearing.

Select a span with a mouse or keyboard to inspect its raw operation name, start offset, duration, status, span/parent IDs and sanitized tags. **Copy summary** copies the trace ID and indented timing summary; clipboard denial has an explicit fallback. The chart scrolls horizontally on small screens instead of breaking the common timeline. Native disclosures, textContent and theme-aware CSS keep the inspector accessible and injection-safe. SQL/widget metrics and Context/Composition tabs are not invented to match a mockup.

The inspector displays actual screen/server/context/render timing. Composition, widget counts and SQL counts are explicitly not measured; no fabricated spans or success indicators.

## Follow-ups, not implemented

Regions, widget definitions/capability interfaces, cross-module/feature-aware composition, structured inclusion decisions, deduplication, SQL interceptors, effective layouts/JSONB placement persistence, personalization, dashboards and deferred loading remain later phases. Add these only around concrete business needs; keep screen identity stable and context authorization separate from personalization. Deferred requests must reconstruct/reauthorize context; add ScreenInstanceId correlation then. Budget warnings, browser timing, metrics and OpenTelemetry export are also follow-ups.

No new Workspace/Surface abstractions, generalized contribution engine, custom controller base, custom routing or database-defined endpoints.

## Verification

```bash
dotnet build derp.slnx
mise run test -- tests/DERP.Web.Tests
node --test tests/DERP.Web.Tests/diagnostics.test.cjs
(cd src/hosts/DERP.Web/ClientApp && npm run test:browser -- diagnostics.spec.ts)
```

Use the repository disposable database runner, not direct legacy-default database tests. Store/access/listener tests cover bounded concurrency, expiry, root completion, cross-host/session isolation and sanitization. Customer HTTP tests render the compiled MVC view/shared layout and retrieve the completed owned trace; TestServer supplies a loopback peer in test-only middleware rather than weakening production checks. The deterministic Playwright waterfall fixture verifies ruler/bar geometry, keyboard inspection, tiny spans and mobile overflow in both themes at 320/768/1440 pixels, without business data or bypasses in application code.
