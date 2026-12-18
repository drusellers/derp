# DERP.Host

## Runtime roles

`derp-host run --roles all|ui,api|ui|api|scheduler,events` selects responsibility, not content type. Standard `Runtime:Roles` configuration and environment arrays are supported. Development defaults to all; other environments require explicit roles. UI-only includes UI-specific JSON; API-only includes public APIs/OpenAPI and development-local MCP without Razor rendering. Background-only deployments build the Generic Host with no public listener. `Runtime:OperationalHttp:Enabled=true` separately enables health-only HTTP.

Continuous event and scheduling execution require their explicit service grants (`events.workers.run` / `scheduling.workers.run`); otherwise those roles are explicitly idle. No role runs migrations at startup. Use the independent migration executable. Shared scheduling/runtime administration and combined/split container deployment are available; see [runtime operation](../../../docs/runtime-and-scheduling.md), [deployment](../../../docker/host/README.md) and [verification results](../../../docs/runtime-implementation-progress.md). Existing `DERP.Web.*` CLR namespaces are retained deliberately; the executable/assembly is `derp-host`.

## UI capability explorer

`/ui/capabilities` and `/api/ui/capabilities` inspect the shared DERP.UserInterfaceManagement registries; the existing Development-only MCP endpoint exposes read-only list/get/resolve tools. Host-specific adapters live in `UserInterfaceManagement/`; reusable definitions/registries are module-owned. See [UI capabilities](../../../docs/ui-capabilities.md) for adoption, permission/availability semantics and deferred transient execution.

Optional [guided process foundations](../../../docs/guided-processes.md) are enabled with `Processes:Enabled` (default false). `/processes` is process discovery; `/processes/order-to-cash` and `/processes/procure-to-pay` are document-attached, navigation-first walkthroughs with stateless step bookmarks. `/processes/return-to-refund` is a learning-only definition with unavailable operations, not usable return/refund execution. Customer/vendor instructional widgets use the existing composer and configurable `instructional` region. Conventional order/invoice/cash workspaces, queues and APIs remain available with the feature disabled. `Operations/WebBusinessOperations.cs` composes the relocated execution assemblies; their compatibility namespaces remain unchanged.

## Business resource discovery

`GET /api/resources` returns the compiled, database-independent business inventory: configuration/master/transaction classifications, explicit ownership, implemented HTTP/CLI/UI/loader surfaces and derived inquiries. `/api` and `/api/schema` link to it; existing schema fields remain unchanged. `/documentation/api` displays/searches the same resource context, grouped by operational subsystem and owner module before supporting APIs. It uses the primary resource owner, not URL prefixes or secondary effects; inquiry owners are explicitly declared in `ApiOrganization`. Section search also matches subsystem keys/names and module names, opens matching groups, and works without JavaScript. Metadata is not authorization, runtime readiness or record-state availability; UI entries are navigation only. No credential values or company rows are returned. See [data classification](../../../docs/data-classification.md).

## Company onboarding bootstrap

After migrations, run `mise run starter:company` (also the first step of `starter:v23`), then open `/onboarding`. The repeatable starter creates one persistent UUID in `onboarding.local_company_binding`, preserving existing bindings/history. Web reads it without an environment variable or company selector; runtime reads never seed it. Legacy `DERP_ONBOARDING_COMPANY_ID` is an optional restriction and mismatches still deny access. Do not relabel an operational database. This local identity is not production IAM or multi-company isolation. See [onboarding](../../../docs/onboarding.md).


ASP.NET Core host for DERP's Razor Pages UI, additive MVC customer detail pilot and JSON API.

## Customer detail and local screen inspector

The composed Master convention also covers vendor, item and warehouse main records, with explicit `/edit` maintenance and a shared visual role editor at `/ui/screens/{screenKey}/records/{id}/layout`. Existing item inventory/vendor/open-demand inquiry is `/master-data/items/{id}/inventory`. Configuration → **Screen Management** (`/ui/screens`) is an authorized read-only all-screen registry, automatically discovering routed Razor pages and MVC actions and grouping aliases. Search and RegistryPage page the inventory; click a screen for `/ui/screens/{screenKey}` details. Conventional pages use source-derived keys and code metadata only; existing composed record keys retain the widget/layout inspector. APIs/probes/partials are excluded and discovery does not enroll pages in composition. It shows code ownership/navigation/regions/views/widgets and uncached bounded saved-layout/default/role data, with per-layout authorized placement inspection. Choose actual records through their lists to enter the editors. No business widgets load in the editor or catalog, and no schema migration/automatic seed/central assignment mutations were added. See [rollout plan](../../../plans/entity-rollout-screen-management.md).

The main customer record is the composed read-only `/master-data/customers/{id}` (named route `customer.detail`, stable screen key `sales.customers.detail`); `/detail` remains an alias. **Edit customer** opens `/{id}/edit`, new records use `/master-data/customers/new`, and the layout editor is `/{id}/layout` with the old `/detail/layout` alias retained. Customer creation/saves stay in explicit maintenance for related setup; record navigation opens the main view. The detail page uses a code-defined `main` region and capability-based `sales.customer-details` widget: applicability/authorization and typed model preparation happen before Razor, with no repeat customer query. Receivables also contributes `receivables.customer-terms`, showing AR-owned payment terms and credit through a separately authorized joined read, without changes to the customer controller/view. The inspector traces each widget's composition, loading and region/widget rendering, plus EF commands and read-cache hits/misses. It explains included/excluded contributions, selected code/saved global layout, revision and payload-cache state. Owner registration provides code-defined UI availability (`AddReceivablesScreenWidgets(enabled: false)` hides AR contributions, not business commands); unknown capabilities fail closed. AR reads use a request-only, every-call-authorized cache. Zero layout records uses code defaults after schema migration. Phase 4 adds optional saved global layouts through authorized, antiforgery/concurrency-protected `/api/ui/layouts/{id}` operations; the first Phase 5 slice assigns saved layouts to the public Work as roles through `/api/ui/screens/{screenKey}/roles/{roleKey}/layout`, with role → global → code precedence. This grants no permissions. The picker preserves the current local screen/query rather than opening Open Work; JavaScript also preserves the fragment. Sales can contribute `sales.customer-open-orders`, and Accounting can use the existing terms/credit widget through saved role layouts. Customer detail now links to **Edit role layout**, a native Razor editor for add/remove/hide, reorder, grid sizing and typed options. Save atomically creates a role copy; reset inherits global/code defaults. It works without JavaScript and never mutates shared templates. Private personal assignments remain deferred. `DERP.UserInterfaceManagement` owns JSONB persistence; code owns regions, widget implementations and typed options. Revision probes keep bounded metadata caches current across hosts without caching business data or permission decisions. Existing customer maintenance stays on Razor Pages. Start with `DERP_UI_DIAGNOSTICS=true mise run web` and open the detail URL with bare `?debug` to inspect the completed request. Use `?grid` for labeled screen/region/widget outlines without collecting a trace, or `?grid&debug` for both; the same local access gate applies. When that gate is open, **Trace** in the header and **Grid** in the footer toggle these independently with native GET navigation, preserving filters and fragments. They show active state and are disabled on pages without Screen metadata. This additionally requires Development, direct loopback Host/peer and a short-lived protected local session. Production and disabled hosts never expose traces. The query flag is not authentication and never grants access independently of the verified request identity. See [composable UI foundation](../../../docs/composable-ui.md) for bounds, security, API and remaining phases.

## Entity screen anatomy pilot

Customer detail and its role layout editor use the Master/Editor anatomy: controlled breadcrumbs/identity, actions, optional summary, native view navigation, primary content and supporting aside. Semantic sections group fields/related collections without owning queries. Main/Aside/Summary placement choices reuse existing storage. Sales independently contributes the customer Orders tab; only the selected view is composed. Overview retains role layouts; Orders is fixed code composition for now. `/sales/orders/{id}` proves the full-width Transaction template without sacrificing its line grid or command forms. Vendors/items/warehouses have not been converted. See [UI design](../../../docs/ui-design.md#entity-screen-anatomy).

## Subsystem API paths

Business JSON operations are canonical under `/api/{oms|wms|fms|pms|ims|mdm}/...`, retaining the existing resource path after that prefix. Example: `/api/fms/payables/bill-options`. Allocation routes with a sales-order context belong under `/api/wms/sales/orders/{id}/allocations`; commercial shipment results remain under `/api/oms/sales/orders/{id}/shipments`. Old operational paths are removed, not aliased or redirected. Supporting APIs, including antiforgery, keep their paths. See [route map](../../../docs/web-routes.md#subsystem-scoped-json-api-routes). This changes paths only, not command contracts, authorization or transaction behavior.

## CLI reference

Documentation → CLI reference (`/documentation/cli`) provides searchable, read-only command definitions,
arguments, options and local administration guidance. The embedded snapshot comes from the actual CLI
command tree; Web does not reference or execute the CLI host. Search and disclosure controls work without JavaScript.

After changing CLI registrations, regenerate from the repository root:

```sh
dotnet build src/hosts/DERP.CLI
dotnet run --no-build --project src/hosts/DERP.CLI -- reference > src/hosts/DERP.Host/Reference/cli.json
```

`CommandReferenceTests` checks the snapshot against registered commands without database access.
Rebuild Web to embed the updated reference. This metadata does not grant permissions or promise runtime readiness.

## Module documentation

Documentation → Modules (`/documentation/modules`) opens the subsystem-first, collapsible module directory.
The dependency graph has its own GET page at `/documentation/modules/graph`; ordinary view links preserve
`includeHosts` in both directions, and no hash-based view switching or JavaScript is required for navigation.
The shared header keeps the host checkbox and Apply view button in a wrapping filter row. Only the graph
page loads Mermaid. Hosts are optional. The web build recursively discovers source projects, evaluates
MSBuild metadata and validates membership against `src/subsystems/catalog.json`, then embeds the catalog; deployed
servers do not need the source tree. Dependencies come from evaluated `ProjectReference`
items, not compiler-pruned assembly references. Descriptions come from each project's
`<Description>` property. Add that property when adding a module; a missing description
fails catalog generation. The catalog reflects the build configuration, not runtime loading,
database foreign keys or business-process flow. External packages and transitive-only edges
are not shown. Diagram rendering is progressive enhancement; the directory includes direct
dependency links without JavaScript.

## Razor Pages — dev/test workbench

- `/` — application home (Overview), unchanged by the selected role.
- `/open-work?role={id}` — company-wide next-work queues for all eight ERP business roles. The header selector remembers a browser preference, not a user identity or permission.
- `/finance` — General Ledger workspace.
- `/finance/accounts` — chart of accounts; number/name search and 50-row pages.
- `/finance/accounts/{id}` — account details and posted ledger; inclusive `From`/`To` dates.
- `/finance/accounts/new`, `/finance/accounts/{id}/edit` — create, rename and activate/deactivate accounts; existing numbers/types remain fixed.
- `/finance/journals` — draft/posted journals; `Status` filter and 50-row pages.
- `/finance/journals/new` — create a manual draft journal.
- `/finance/journals/{id}` — postings, totals, posting validation and actor/time/source references; append lines and post manual drafts.
- `/finance/trial-balance` — posted-only balances through inclusive `AsOf` date.

Document routes use stable UUIDs. List pagination uses `PageNumber`; account search uses `Search`.
Account ledgers default to the current UTC year through today; trial balance defaults to today.
Reports reuse `GlReports` and its repeatable-read snapshots, without duplicating accounting calculations.
Report results are complete for the selected period (not paginated); narrow ledger date ranges for large histories.
Posting amounts/balances are displayed to two decimals; agreed unit prices/costs and standard prices retain four decimals. Sales-order documents show the USD symbol for totals, charges and agreed prices, matching the current USD-only financial model and independent of server locale. Other screens retain their existing number formatting.

This is a **local dev/test workbench** with local browser authentication. Apply IAM deployment migrations, initialize the application `sa` account once at `/authentication/setup` on an actual loopback connection, then use `/authentication/login`. Sessions expire after 30 minutes idle or 8 hours absolute; POST logout revokes the session. Browser writes use verified user UUIDs, not `web-dev`. Authenticated business access remains permissive: this is not production resource authorization. Keep it off public networks. See [authentication](../../../docs/authentication.md) for TLS/locality, Data Protection, lifecycle/error behavior and worker/MCP/CLI boundaries.
In the Development UI host, save an existing `.cshtml` file and refresh the browser to recompile it without restarting. C# changes still require a rebuild. Set `Runtime__RazorRuntimeCompilation__Enabled=false` to use compiled views instead (for example, with Hot Reload). Runtime compilation is off outside Development.

Forms retain antiforgery, input/domain validation, stale-version feedback and posted-document protections.
Business edit and inquiry forms and their editable fields explicitly use `autocomplete="off"`: customer/vendor contacts are other
people's records, not the operator's saved browser profile. Contact email/phone inputs retain `email`/`tel`
types for validation and mobile keyboards. Do not use personal-profile autofill tokens on ERP codes,
account names, amounts or business dates; future operator-profile/login forms should use appropriate
semantic tokens instead. Browser autocomplete is a hint, not a security or validation boundary.
Password managers can ignore `autocomplete="off"` and mistake business contact, address or account fields
for the operator's identity or credentials. When adding business maintenance forms, also add
`data-1p-ignore="true"` to the form and each editable input, select and textarea; a form-level marker alone
is not a substitute for field-level markers. Keep `autocomplete="off"` and semantic input types as well.
Do not apply these opt-outs to real login or operator-profile forms. Follow the customer editor and
`Pages/Shared/_CustomerAddressEditor.cshtml` examples, and add regression coverage in
`tests/DERP.Web.Tests/FormAutocompleteTests.cs` for new form families.
Process commands carry stable caller UUIDs across submission retries; successful writes redirect.
Source journals cannot be modified through the manual journal editor.

Business JSON APIs remain deferred to the common PGRest/operation boundary. The host does not create, seed
or migrate databases; apply deployment migrations separately before using data-backed pages. Home and the
finance landing page do not require GL tables.

### Role-based Open Work

Open Work sits directly after Overview. Sales is the default; a valid explicit role query overrides
the saved browser choice. The antiforgery-protected header form saves a one-year HttpOnly,
SameSite=Lax preference cookie (Secure on HTTPS), then returns to the same validated local screen/query.
On Open Work it also updates the explicit role query. JavaScript submits on change and preserves the
fragment; the native Apply role button works without JavaScript. The form never submits document
fields, but reloading can discard unsaved edits (stated in its help). Invalid explicit role/page values
return 400; invalid saved preferences fall back to Sales. No navigation is hidden.

Queues split responsibility: Sales completes drafts/rejections; Purchasing reviews proposals, orders,
late deliveries and closure; Planning handles missing/overdue line schedules; Warehouse handles
remaining shipping/receiving; AR/AP handle billing, posting and settlement; Accounting reviews manual
draft journals; Implementation lead completes draft interviews. Trial balance/setup/creation links
are shortcuts, not invented counted tasks.

Sections return exact matching counts and 20 rows per page, with independent `{sectionId}Page`
parameters (1–100000). Planning counts line tasks; other queues count documents. Count/page reads
use repeatable-read, read-only snapshots. Authorization covers all counted records and related
quantity/settlement/evidence sources, not just visible rows. A denied read makes the section
unavailable, without labels/counts. Database read failures are also unavailable, never reported as
zero work. Resource authorization streams keys; proposal evidence checks use bounded batches.
Exact authorized counts therefore require work proportional to the matching resources.

Partial shipping, receiving, billing and settlement remain separate. Draft invoices reserve quantities,
cancelled drafts release them, and applications determine open balances. Overdue means before today
in UTC; today is not overdue. Saved proposals are retained recommendations, not newly calculated
shortages. Opening a workspace does not refresh proposals, assign work, post documents or approve
operations. All links navigate to existing document forms whose commands recheck business rules.
Personal assignment, notification, reservation and automatic buying remain outside this feature. Host login is a separate prerequisite, not a queue permission model.

### Shared masters

`/master-data/customers`, `vendors`, `items` and `warehouses` provide searchable 50-row lists, `/new` forms,
and UUID record/edit forms at `/{id}`. Customers use the existing ranked pg_search query (including inactive
records). Blank public keys on creation use database sequence defaults. Master edits carry concurrency
versions. Customers/vendors/warehouses can be deactivated, never deleted. Item stocking units stay immutable;
packaged measurements are inspected/maintained at `/master-data/items/{id}/measurements`, linked from the item overview and editor. Explicit represented quantity, complete outer H/W/L, length unit, gross weight and mass unit are required. Editing preserves scope; remove/recreate to change represented quantity. Profiles have independent optimistic versions/audit stamps; this does not move stock or alter historical shipments. The page checks owning-item `ReadItem` on every read/redisplay and `MaintainItem` on writes; forms retain antiforgery and invalid input.

### Processes

- `/order-to-cash/orders` and `/procure-to-pay/orders`: 50-row order lists and `/new` forms.
- `/{process}/orders/{id}`: draft line entry/change, lifecycle operations, line scheduling,
  one-line partial shipping/receiving, prepare remaining invoice, advisory action previews, history/evidence,
  logistics and document lineage.
- `/{process}/invoices` and `/{process}/invoices/{id}`: list, inspect, post, cancel draft or apply settlement.
- `/order-to-cash/receipts` and `/procure-to-pay/payments`: list, `/new`, UUID detail/post forms,
  remaining unapplied amounts and applications.

Workflow commands use shared sage operation panels with explicit rule-checking guidance and named submit buttons. Order/invoice dropdowns load focused forms via read-only GET; without JavaScript, use “Show form”. Single-purpose actions stay beside their content. Manual journals use “Business-rule action”, not a decision-graph claim. Ordinary maintenance forms remain neutral; see [UI direction](../../../docs/ui-design.md).

All process writes call `SalesAccounting` / `PurchasingAccounting`, never entity CRUD. Stock changes and GL
posting preserve their existing atomic boundaries. Receiving/shipping currently selects one order line per
command; repeat for additional lines or partial quantities. Invoice preparation selects all remaining eligible
quantities; custom split-invoice selection is not yet exposed. Physical receipts and shipments are inspected
on their source orders; separate collection/detail routes are future work.

Browser errors render HTML while API errors retain Problem Details. JSON application endpoints live under
`/api`; the former JSON `/` alias and `/system/logs` have been removed. Health probes retain their existing paths.

The rollout covers GL writes, shared masters and initial process workbenches; host authentication is documented separately above.
See [web routes](../../../docs/web-routes.md) for boundaries and deferred screens.

## Decision graph frontend

`/setup/decision-graphs` hosts a small read-only React Flow island, with ELK.js for automatic layout
and orthogonal routing in a web worker. Definitions/version selection remain server-owned Razor
Pages; the escaped JSON payload is generated from the same definitions used by business operations.
No editing or business-command endpoints are exposed by the viewer. The text table and Mermaid
source work without JavaScript and remain available on layout/load failures.

Node.js 24 and npm are needed to **build** the Web host (`mise install` installs the pinned tools).
MSBuild incrementally runs `npm ci` and `npm run build` in `ClientApp/`, generating ignored assets
under `wwwroot/dist/`. Publish includes the bundle, CSS, worker and license notice; production does
not need Node. No CDN or frontend dev server is required. After frontend changes while the host
is running, rebuild with `dotnet build src/hosts/DERP.Web` and refresh.

Frontend checks:

```sh
# From repository root, use the initialized local database:
export ConnectionStrings__Derp="$(bash scripts/local-db.sh connection)"
cd src/hosts/DERP.Web/ClientApp
npm ci
npm run build
npm test
npx playwright install chromium
npm run test:browser # runs a separate host on 5278; build the .NET host first
```

## Razor build troubleshooting after SDK changes

Use the SDK pinned in `global.json` and `mise.toml`. After switching SDKs, stale build-server
state can produce cascading Razor errors (`RZ1021`, or HTML names such as `partial` and `h2`
reported as missing C# types). During the upgrade to 10.0.400, these also reproduced in a fresh
Razor project; resetting the build servers resolved them without changing page markup:

```sh
# From repository root:
dotnet build-server shutdown
dotnet build -t:Rebuild
```

To distinguish build-server state from source errors, try `dotnet build --disable-build-servers`.
If errors persist, investigate the first Razor diagnostic rather than the downstream C# errors.

## Configuration

`DERP.Web` uses YAML configuration through `NetEscapades.Configuration.Yaml`.

The host intentionally keeps file/environment configuration small. Application/module configuration lives in PostgreSQL through `DERP.Configuration`. The important host-level bootstrap setting is the database connection string:

```yaml
ConnectionStrings:
  Derp: "Host=localhost;Port=54329;Database=derp_test;Username=derp;Password=derp"
```

Configuration loading order:

1. `appsettings.yaml`
2. `appsettings.{Environment}.yaml`
3. DERP database-backed configuration
4. Environment variables
5. Command-line arguments

The database provider supports polling reloads, so standard .NET options patterns can consume changes: `IOptionsMonitor<T>` observes reloads and new `IOptionsSnapshot<T>` scopes see reloaded values.

Override the connection string with `ConnectionStrings__Derp` when needed.

### Posting-account mappings

Process entry/lifecycle screens do not require posting mappings. Before receiving/posting, configure these
keys with existing active GL **account numbers**, not UUIDs:

| Process | Keys |
| --- | --- |
| Sales | `Sales:Accounts:Receivables`, `Sales:Accounts:Revenue`, `Sales:Accounts:Cash` |
| Purchasing | `Purchasing:Accounts:Inventory`, `Purchasing:Accounts:ReceivedNotInvoiced`, `Purchasing:Accounts:Payables`, `Purchasing:Accounts:Cash` |

Use the existing CLI `config set` or environment overrides such as `Sales__Accounts__Revenue=4000`.
Web resolves mappings through the standard configuration pipeline (including database/global/environment
values and higher-priority environment/CLI overrides). Keep control account choices consistent across
workflow instances and existing documents. Missing/invalid mappings return form feedback; they never
silently select the first account. Domain posting evaluations validate account types/distinctness.
See [order-to-cash](../../../docs/cli-order-to-cash.md) and [purchase-to-pay](../../../docs/cli-purchase-to-pay.md).
There is no persisted generic setup entity or posting-account setup screen yet.

## Planning and purchasing setup

`/planning/shortages` exposes current snapshot shortage inquiry, completeness issues, coverage and supplier timing.
`/procure-to-pay/supplier-items` provides lead-time setup/inquiry. PO details include schedule execution and
read-only scheduling previews. `/planning/proposals` adds explicit recommendation refresh, buyer multi-selection
and atomic draft PO conversion; `/planning/proposals/{id}` retains demand/PO lineage and recorded decisions.
See [purchase proposals](../../../docs/purchase-proposals.md) for API calls, CLI examples and the required
Planning migration. No reservations or automatic buying.

See [planning interfaces](../../../docs/planning-interfaces.md) for all routes, JSON bodies, CLI equivalents
and the antiforgery cookie/header flow required for PUT/POST HTTP operations. These endpoints use verified request UUIDs and require login/CSRF. Their authenticated business authorization remains permissive; they are not production-secured.

## Sales tax and shipping

Customer edit links to bill-to/ship-to maintenance. Sales-order details link to delivery/freight/tax setup and retained calculation history. Invoice totals and GL include allocated charges. See [sales tax and shipping](../../../docs/sales-tax-and-shipping.md) for configuration, migrations and API/CLI calls. The initial tax provider is simulated, not TaxJar/Avalara.

## Functional design interviews

`/settings/email` provides everyday provider/directory editing backed by DERP.Configuration, with scope/source
visibility, shared typed validation, audited atomic writes and stale-form protection. FDD is a separate guided-setup
flow, not a prerequisite for routine settings edits. See [settings screens](../../../docs/settings-screens.md).

`/functional-design` guides configuration decisions, prerequisite checks, Markdown question/answer exchange and explicit reviewed application. `/api/functional-design` exposes the same domain workflow. Apply the FunctionalDesign migration first. See [functional design](../../../docs/functional-design.md); initial scope is sales tax, shipping and posting accounts. Database configuration is not runtime/production certification.

## Standalone vendor bills and local MCP

Vendor invoices now offers **Enter vendor bill** for expense-only bills without a PO/receipt.
`/api/fms/payables` supplies explicit draft/post/cancel/payment/application operations with the normal
JSON envelope and antiforgery protections. Development also exposes the official SDK’s stateless
MCP endpoint at `/mcp` for trusted local non-browser clients, with explicit tool registration and
Host/Origin/loopback restrictions. It is not production authentication or automatic posting.
All adapters share PurchasingAccounting. Apply the StandaloneExpenseBills migration before use;
the host never migrates automatically. See [vendor bills](../../../docs/vendor-bills.md) for contracts,
CLI examples, limits and future email-ingestion notes.

## API endpoints

Current bootstrap endpoints:

- `GET /api` - API root document.
- `GET /api/status` - status and PostgreSQL configuration presence. Does not return the connection string.
- `GET /api/schema` - initial JSON envelope/schema conventions.

Responses use a small JSON envelope with `data`, `meta`, and optional `links` properties. Error responses should use JSON Problem Details.

## Kubernetes health endpoints

The host exposes common Kubernetes probe endpoints:

- `GET /livez` and `GET /health/live` - liveness; only verifies the process is running.
- `GET /readyz` and `GET /health/ready` - readiness; verifies PostgreSQL is reachable using `DERP.Data.PostgresHealthCheck`.
- `GET /healthz` and `GET /health` - aggregate health; currently includes liveness and PostgreSQL readiness checks.

Health responses use `application/health+json`; Kubernetes can rely on the HTTP status code.

## Tests

`dotnet test tests/DERP.Web.Tests` checks API/HTML boundaries, GL/master writes, antiforgery, concurrency,
precision, blocked shipping, missing account mappings, idempotent receiving, and complete browser-driven
purchase-to-pay then order-to-cash flows (including settlement and balanced source journals). Tests create/drop
only a uniquely named disposable PostgreSQL database. Set `DERP_WEB_TEST_POSTGRES_CONNECTION_STRING`
to choose the PostgreSQL server/login (the database name is replaced); the login needs CREATE/DROP DATABASE.
Default server is localhost:54329, user/password derp/derp. No configured application database is deleted.

## Logging

`DERP.Web` uses Serilog with Console output and dynamic `LoggingLevelSwitch` minimum levels.

- Development/non-production: readable console output.
- Production: Serilog compact JSON console output.
- Application logs should use the static `Serilog.Log` logger consistently.

System log endpoints:

- `GET /api/system/logs` - returns allowed Serilog levels and current dynamic minimum levels.
- `POST /api/system/logs` - updates a known log source to one of Serilog's `LogEventLevel` values. Level validation is case-insensitive.

Example:

```bash
curl -X POST http://localhost:5263/api/system/logs \
  -H 'Content-Type: application/json' \
  -d '{"source":"DERP","level":"debug"}'
```

## Workspace navigation

The shell uses a code-owned destination catalog and shared configurable workspaces selected by Work as role bindings. `/settings/workspaces` lists definitions; `/settings/workspaces/{id}` edits one workspace and its roles; `/pages` lists all available destinations; `/settings` collects existing settings links. The anchored sidebar footer contains Settings only. See [workspace navigation](../../../docs/workspace-navigation.md).
