# Web routes

General Accounting has canonical `/finance`, `/finance/dimensions/{id}`, `/finance/income-statement`, `/finance/balance-sheet`, `/finance/general-ledger` and `/finance/account-activity/{id}` routes alongside books, periods and journals. Ledger/date/classification/account/type query parameters filter the current inquiry; they do not select another page. See [General Accounting](general-accounting.md).


## First-class browser destinations

Independent pages, resource details and lessons use path routes, not fragment or query-string page selectors. Generated links prefer canonical routes; direct loads and unknown identities must be tested. Fragments remain valid for guide sections, skip links and customer-editor tabs preserving unsaved values. Query strings remain valid for filters, pagination, revisions, diagnostics, document attachment and action/edit state within the current workspace. Route changes must preserve resource authorization, feature gates and business-command boundaries. See `AGENTS.md`.

> Order approvals: new submissions now wait in PendingApproval for an explicit review decision.
> Focused document/editor/approval pages supplement the retained single-page process workspaces.
> See [order documents and approval](order-approvals.md) for commands, concurrency and deployment notes.
> Historical accepted orders and rejection receipts are not rewritten.


Warehouse navigation owns `/warehouse/warehouses`, `/warehouse/warehouses/{id}/bins`, `/warehouse/bins/{id}`, `/warehouse/stock`, `/warehouse/allocations`, `/warehouse/orders/{salesOrderId}` and `/warehouse/purchase-orders/{purchaseOrderId}`. Sales/PO pages and Warehouse Open Work link to physical workspaces. Business APIs under `/api` share owner boundaries; see [warehouse management](warehouse-management.md). The former generic location project/routes are retired; no compatibility aliases.
 and rollout

## Runtime Administration

- `/administration/runtime` — instance/role and scheduling overview; links to the existing Event Bus.
- `/administration/runtime/instances/{id}` and `/administration/runtime/diagnostics` — per-lifetime heartbeat evidence and local runtime configuration, not remote lifecycle control.
- `/administration/jobs` — Job Administration overview and recent visible executions. Legacy `/administration/runtime/jobs/...` bookmarks redirect on GET/HEAD only.
- `/administration/jobs/definitions` and `/administration/jobs/definitions/{key}` — code-owned jobs and parameter schemas.
- `/administration/jobs/schedules`, `/new`, `/{id}` and `/{id}/edit` — durable schedule intent, revision-aware maintenance and explicit pause/resume/run commands.
- `/administration/jobs/executions` and `/{id}` — immutable execution evidence. Lists use query-string filters/pagination; identities have real paths and unknown identities return 404.

These UI routes call shared authorized application services directly. The API role independently maps `/api/runtime/*` and `/api/jobs/*`; selecting a role does not grant authority. See [runtime hosting and scheduling](runtime-and-scheduling.md).

## Events

`/administration/events` is the shared, permission-filtered Event Management workspace (`events.workspace`): catalog/schema, summary/throughput, modules/topology, explorer/detail/trace, subscriptions, deliveries/attempts/dead letters and typed entity history. Separate pages at `/administration/events/catalog`, `/administration/events/modules`, `/administration/events/topology`, `/administration/events/explorer`, `/administration/events/subscriptions`, `/administration/events/deliveries`, `/administration/events/dead-letters` and `/administration/events/entities` prepare only their own data; catalog/event/delivery details use resource routes. Query strings are filters only, not page selectors. Filter fields differ by resource; cross-page navigation does not carry unrelated filters. Native controls POST to `/administration/events/control` and retain antiforgery, explicit confirmation/reason, command UUIDs and expected revisions. Item records contribute an Event history tab. Seventeen supporting `/api/events` routes reuse the same services; no administrative publication or payload editing endpoint exists. See [Event Management](event-management.md) and [operator guide](event-operations.md).

## Routing audit

The process reference, walkthrough lessons, decision-graph definitions and packing slips now have path identities. Module dependencies and widget owners use existing module detail pages.

Retained fragments are actual page sections: guide contents, short ERP-role cards, module categories, skip links, and editor sections/tabs that preserve unsaved values. Retained queries include search/pagination, graph revisions, diagnostics, attached documents, draft-form prefill and actions/edit state inside an existing workspace. The UI capability explorer's Kind/Key selection remains an inline metadata inspector alongside its results and address checker; splitting that inspector into a separate detail screen is a possible follow-up, not a mechanical query replacement. LLM catalog/provider/model parameters prefill a new approval; saved approvals already use UUID paths. Legacy screen-selection queries already redirect to screen detail paths.

## Company onboarding

`/onboarding`, `/onboarding/{id}`, `/onboarding/{id}/items/{itemId}` are Razor Pages under Setup. `/onboarding/learn` is the shared read-only workflow guide; contextual links preserve unsaved forms. JSON commands and bounded reads live at `/api/companies/{companyId}/onboarding`; every route enforces company/resource access. Native forms and API mutations retain antiforgery, command UUIDs and aggregate concurrency. Missing `DERP_ONBOARDING_COMPANY_ID` disables onboarding rather than inventing company ownership. See [onboarding](onboarding.md).


Freight setup: `/settings/freight` maintains carriers, service levels, active flags, charges and default origin/service; Warehouses maintenance captures origin
postal addresses. Sales order details and `/order-to-cash/orders/{id}/charges` share carrier/service-level selection
and readable freight receipts. JSON `GET /api/oms/sales/orders/{id}/freight` reads history;
`POST /api/oms/sales/orders/{id}/freight/quote` saves configured service delivery with antiforgery. `GET /api/sales/freight/services` lists active offerings; the separate `/delivery` API still accepts external freight amounts.
See [sales freight](sales-tax-and-shipping.md#simulated-freight).

Razor Pages remain the default for browser routes from `/`. The composed MVC customer record is canonical at read-only `GET /master-data/customers/{id:guid}` (route name `customer.detail`, screen key `sales.customers.detail`). Customer maintenance and its POST handlers are explicit at `/{id}/edit`; creation remains `/master-data/customers/new`, and role layout editing is `/{id}/layout`. Canonical customer record POSTs return 405, never perform maintenance. `GET /api/_diagnostics/traces/{traceId}` is a no-store, session-owned, development-only local diagnostic read, activated on the pilot with `?debug` and explicit host opt-in. See [composable UI foundation](composable-ui.md). JSON HTTP APIs belong under `/api`, including system logging at
`/api/system/logs`. Kubernetes health probes retain existing root paths. No duplicate JSON aliases at
browser routes. Planning/purchasing JSON operations use the shared envelope and HTTP operation filter;
full PGRest-style resource CRUD remains deferred. See [planning interfaces](planning-interfaces.md).

## Presentation overview and widget registry

`GET /ui` is the user-interface overview, with permission-filtered links to Screen Management, Widget registry, Screen templates, Workspace navigation, and module contributions. It is read-only/no-store and uses existing navigation authorization rather than granting new permissions.

`GET /ui/widgets` lists registered widget definitions (`Search`, `PageNumber`, 50/page). `GET /ui/widgets/{widgetKey}` shows one definition and its code-default/fixed-tab placements, linking known screens to `/ui/screens/{screenKey}`. Both require ReadScreenLayouts and return no-store metadata only; they do not load models, evaluate business callbacks, read saved layouts, or query business data. Unknown widget keys return 404 after authorization; malformed searches/pages return 400. Module Contributed widgets and screen-inspector names link to these detail routes.

## Composed master records and Screen Management

| Record | Main GET / named route | Maintenance | Other retained workflow |
| --- | --- | --- | --- |
| Customer | `/master-data/customers/{id}` · `customer.detail` | `/{id}/edit` | Customer address/terms forms remain in maintenance |
| Vendor | `/master-data/vendors/{id}` · `vendor.detail` | `/{id}/edit` | EDI enrollment, payment terms and supplier pricing remain native |
| Item | `/master-data/items/{id}` · `item.detail` | `/{id}/edit` | Existing stock/vendor/open-demand inquiry at `/{id}/inventory` |
| Warehouse | `/warehouse/warehouses/{id}` · `warehouse.detail` | `/{id}/edit` | Bins/default bin, stock and origin-address maintenance retained |

All three new masters follow the controlled Master anatomy and have a permission-gated gear for role layout editing. New records remain at each collection's `/new`. Vendor/warehouse saves stay in explicit maintenance; item saves open its main record. Main record POSTs are 405, not forwarded maintenance requests. Existing record links prefer the named routes. This is the approved expansion of the MVC slice, not a broad Razor migration.

`GET /ui/templates` (Configuration → **Screen templates**) is a ReadScreenLayouts-protected, read-only gallery of List/Master/Editor/Transaction anatomy, with no business or saved-layout queries. Example links enter real record collections rather than fabricating UUIDs. It does not register conventional list pages for widget composition.

`GET /ui/screens` (Configuration → **Screen Management**) inventories all routed Razor pages and MVC screens, grouping route aliases under a single source identity. APIs/probes/partials/non-routed views are excluded. `Search` filters metadata and `RegistryPage` pages 50 entries without business or layout-store reads.

`GET /ui/screens/{screenKey}` opens one screen's registry details. Composed keys remain unchanged (`sales.customers.detail`); conventional page keys derive from source paths (`pages.masterdata.customers.index`). Static screens display code metadata only; composable screens retain widgets/tabs/regions and the layout inspector. `PageNumber` pages saved layouts (50/page), and optional `Layout` inspects an authorized same-screen payload. Legacy `/ui/screens?screen=...` bookmarks redirect here. Index/detail require global ReadScreenLayouts, are no-store and read-only; selected payload reads additionally authorize its UUID. Counts/defaults/role bindings are uncached metadata. Editor links go through owning record lists rather than inventing a sample entity UUID. Customer keeps `/{id}/layout`; the other record editors keep `/ui/screens/{screenKey}/records/{id}/layout`.

## Documentation views

`/documentation/processes` is the always-available read-only process index. Each registered topic has an independent reference page at `/documentation/processes/{processKey}` (order-to-cash, procure-to-pay, expense-bills, return-to-refund), with one map, objectives, capability limits and operational entry points. Unknown keys return 404; references never resolve business subjects or require guided presentation. Old fragment bookmarks land on linked index entries. `/processes` remains the feature-gated learning area; bare `/processes/{processKey}` selects the first/recommended lesson, while `/processes/{processKey}/steps/{step}` identifies a specific lesson. Optional `subjectId` attaches authorized current facts; legacy `?step=` bookmarks redirect after validation/authorization. RTR lessons have unavailable operations and no subject attachment. All walkthrough routes return 404 before lookup when disabled/Independent. There is no persisted learning session or wizard-owned command.

Decision-graph identities use `/setup/decision-graphs/{process}/{operation}` with optional `?version=`; the bare entry retains its default graph. Legacy process/operation queries redirect after definition validation. Printable packing slips use the read-only `/warehouse/outbound/{id}/packing-slip`, sharing the shipment page's authorized inspection and retained data without exposing command forms or handlers. Legacy `?packingSlip=true` redirects after authorized inspection; shipment writes stay on `/warehouse/outbound/{id}`. Conflicting/duplicate selectors are rejected.

`/documentation` links to the Module, Database, API, CLI, and MCP references. Every module has a detail page at `/documentation/modules/{key}` (including `event-management`), and each subsystem has a page at `/documentation/subsystems/{key}`. The directory links to both; subsystem pages list their member modules, and module pages show owner descriptions, declared dependencies/dependents, public operations, available screen entry points and widget definitions. Detail links preserve `includeHosts`; unknown keys return 404 and all pages retain module inspection authorization. `/documentation/modules` defaults to the collapsible subsystem directory; `/documentation/modules/graph` is the separate dependency graph page. Ordinary GET navigation works without JavaScript and preserves `includeHosts` between the two views. Module dependency and widget-owner links use module detail routes rather than directory fragments; group navigation and old directory fragment bookmarks remain in-page navigation. Only the graph loads Mermaid; no JavaScript tabs or hidden duplicate directory/graph panels are used. Each directory module also lists **Contributed screens**: available context-free entry points from `NavigationRegistry`, using explicit module ownership and the existing feature/permission checks and typed route generation. This includes conventional and composed-page entry points, not every record/edit URL or cross-module widget. Modules with no available registered entries say so. Each module also lists **Contributed widgets** from the immutable WidgetRegistry, using each definition's explicit canonical project owner (`DERP.Customers`, `DERP.Sales`, etc.), not widget-key prefixes or the screen where it appears. Entries show name/key, supported regions, required feature and its availability, and the business read permission name. Disabled features remain documented; modules without widgets say so. This reads definitions only, never widget models, business data or saved layouts. Ownership is descriptive and does not change workspace membership or authorization.

## Subsystem-scoped JSON API routes

Operational APIs use `/api/{subsystem}/{existing-resource-path}`. The subsystem follows the primary resource owner (and explicit inquiry owner), not the adapter file or related transaction effects.

| Subsystem | Implemented route families |
| --- | --- |
| OMS | `/api/oms/sales/orders/...`: approvals, drafts, delivery/tax/freight evidence and immutable commercial shipment results |
| WMS | `/api/wms/warehouse/...`, `/api/wms/stock/...`, `/api/wms/sales/orders/{id}/allocations/...` |
| FMS | `/api/fms/payables/...`: bill options, invoices, posting, payments, applications and statements |
| PMS | `/api/pms/purchasing/...`: approvals, drafts, supplier items, schedules and commercial receipts |
| IMS | `/api/ims/planning/...`: shortages, inventory inquiry and purchase proposals |
| MDM | `/api/mdm/customers/...`: existing address operations, not new master CRUD |

For example, `/api/payables/bill-options` is replaced by `/api/fms/payables/bill-options`. This is a breaking pre-production path relocation: old operational URLs are not aliases or redirects. Update callers, and retain the same request/body/command UUID and actor after an ambiguous result; domain receipts and transaction boundaries are unchanged. JSON envelopes, request types, permissions, antiforgery, version checks, ledger guards and idempotency are unchanged.

Supporting APIs do not acquire a fictional operational subsystem. Root/status/schema/resource discovery, `/api/antiforgery`, `/api/ui/...`, `/api/system/logs`, FDD and company onboarding retain their existing routes. Process-owned demo offering catalogs (`/api/sales/freight/services` and `/api/sales/freight/ship-vias`) also remain unchanged; TMS extraction is deferred. Browser page routes, health probes and MCP routes are unchanged.

`/api` and `/api/schema` publish canonical links. `/api/resources` and `/documentation/api` discover the actual registered canonical routes—no URL rewriting middleware or duplicate endpoint registration is used.

## API reference

**Documentation → API reference** opens `/documentation/api`, a read-only Razor reference generated from ASP.NET
API Explorer and endpoint metadata (`AddEndpointsApiExplorer`). It groups `/api` routes into the six operational subsystems first, then business configuration, processes, integrations and other supporting interfaces. Within each group it lists owner modules, methods, paths, summaries, request parameters/content types and declared responses. Primary resource ownership and the module catalog determine subsystem membership; related effects and URL/adapter tags do not. Projections have explicit inquiry-owner declarations in `ApiOrganization`; this is reference organization only, not an API contract or permission change.
GET search (`?q=`) matches subsystem keys/names, module names, paths, methods, resource/class labels, tags and summaries without JavaScript. Matching sections open automatically.
Types are .NET contract names, not a full JSON schema; missing response metadata is called out
rather than inferred from handler implementations. Health probes, Razor Pages and MCP are excluded.
The page uses DERP theme tokens and native disclosures, with no endpoint execution controls
or new Swagger UI dependency. `ApiReferenceTests` verifies discovery, filtering, encoding,
navigation and read-only rendering.

## CLI and MCP references

`/documentation/cli` and `/documentation/mcp` use the same layout: subsystems first, supporting groups below, and entries grouped by owning module. CLI uses declared command roots (the longest match wins); MCP reads owner metadata from the registered tools. Search by subsystem, module, or entry without JavaScript. Opening a definition does not run a command or tool.

## Inventory and shortages

- `/inventory`: combined physical quantities, dated demand/incoming supply, physical shortage and buying need; optional item/warehouse filters and independent unassigned-input paging.
- `/planning/shortages`: company-wide exceptions by default; same filters and exact-pair time-phased detail.
- Both workbenches offer current-page selection → refresh preview → explicit confirmation. Each scope commits independently. No automatic buying or cross-scope PO conversion.
- `/api/ims/planning/inventory` and `/api/ims/planning/proposals/refresh/bulk[/preview]`: additive explicit operations; existing pair APIs remain unchanged. See [planning interfaces](planning-interfaces.md).

## EDI

**EDI Management** contains operational pages and links to the standalone X12 inspector and documentation.
Trading partners remain independent profiles; customer/vendor relationships are deferred:

- `/edi/upload`: the standalone, non-retaining X12 inspection tool (not the receive flow).
- `/documentation/edi/x12-document-support`: generic envelope capabilities, the typed X12 document catalog and transport/automation limits. The old exact `/edi/documents` path redirects here; retained receipts at `/edi/documents/{id}` are unaffected.
- `/edi/partners`: saved offline profiles, including inactive enrollments.
- `/edi/partners/edit/{id?}`: enroll, edit and deactivate with antiforgery and optimistic version checks.
- `/edi/partners/edit/{id}?handler=Export`: download the saved active profile in CLI-compatible JSON; read-only, not a send action.

Profiles remain server-local JSON under the web content root at `App_Data/edi`, outside wwwroot;
they are not company-database-scoped. Preserve this directory across host replacements and back it up.
No live transport, typed transaction processing or customer/vendor linking is implied.
The `edi-partner-enrollment` FDD records reviewed intent only. See [EDI](../src/integrations/DERP.EDI/README.md).

## LLM management

**Setup → LLM management** contains `/llm` overview, `/llm/providers` connections/diagnostics, `/llm/models` catalog/approvals, `/llm/models/edit/{id?}` custom/approved model maintenance, `/llm/profiles` defaults and `/llm/profiles/edit/{id?}` named System One/System Two selections. These are first-class management pages, not generic settings. `/settings/llm` redirects GET to providers and rejects old POSTs without mutation. See [LLM management](llm-management.md).

## Purchasing setup and cash reads

`/settings/purchase-posting` is the routine core purchasing-account editor; invoice-charge
accounts remain at `/settings/purchase-invoices`. Both retain antiforgery, typed owner
validation, audited atomic saves and snapshot concurrency. See [settings screens](settings-screens.md).

Customer receipt detail GET and POST redisplay require resource-specific `ReadReceipt`.
Application disclosure independently requires `ReadInvoice` for every linked invoice; denial
returns 403 before rendering the receipt. The receipt register requires `ReadReceipt` on
Guid.Empty plus every candidate in its bounded page (including lookahead). A denied candidate
denies the entire page, rather than filtering after pagination or leaking counts/next-page state.
This is a fail-closed list contract, not a permission-filtered search facility.

Customer receipt posting deliberately uses receipt UUID plus accounting date for replay:
same date returns the existing journal, different date is rejected, and authorization is
rechecked. There is no decorative caller command-ID field on that form. Vendor payment posting
retains its separate command UUID/request/actor receipt contract. Both screens explain posting,
on-account cash, order funding and invoice application separately and render actionable failures.
Purchase receipt history links to the actual Stock movement UUID only when history/item/warehouse
reads are allowed; denied movement links are labeled unavailable.

## Local dev/test mode

Operational pages and APIs require local authentication. `/authentication/setup` is one-time, actual-loopback-only initial `sa` provisioning; `/authentication/login` signs in; `/authentication/logout` revokes the current session through an antiforgery-protected POST. Browser writes use verified user UUIDs. API challenges are RFC 9457 503 `engine_setup_required` before setup, then 401 `login_required`; storage outages are distinct 503 `authentication_unavailable`. See [authentication](authentication.md). Authenticated business permissions remain permissive: do not expose the host publicly.
Antiforgery-protected POST forms, domain rules, optimistic concurrency and stable operation UUIDs remain.
No database creation, migration or seeding occurs on web startup.

Do not use `System` as an application namespace segment: .NET already owns that name. Host administration
uses `DERP.Web.Operations`; shared extension migrations use `DERP.Migrations.Migrations.Bootstrap`.
These namespace choices do not rename HTTP routes, database schemas, migration IDs or history tables.

## Decision graph browser

Setup → **Decision graphs** opens `/setup/decision-graphs`. Choose an operation from
Order to cash, Procure to pay, Purchase proposals, Functional design or Stock.
The page passes the owning module's executable definition to an isolated read-only React Flow
viewer. ELK.js lays out nodes and orthogonal Yes/No branches in a web worker; React Flow provides
pan, zoom, fit-to-view and a minimap. Bundles and the worker are served locally (no CDN).
The text alternative and Mermaid source remain available without JavaScript or if layout fails.
Viewing definitions does not require database access. Use `/setup/decision-graphs/sales/SubmitOrder?version=1` for a specific
retained definition; omitting version uses the current definition. Unknown definitions
return 404, never a fallback to different rules. These are static definitions, not
document previews, recorded evaluations or permission grants.

## General Ledger

| Route | Purpose |
| --- | --- |
| `/` | Application home and workspace links |
| `/finance` | GL workspace |
| `/finance/accounts` | Searchable 50-row chart of accounts, including inactive accounts |
| `/finance/accounts/new` | Create an account |
| `/finance/accounts/{id}` | Account metadata and posted activity for inclusive From/To dates |
| `/finance/accounts/{id}/edit` | Rename and activate/deactivate; number/type remain immutable |
| `/finance/journals` | 50-row journals, optionally filtered by Draft/Posted |
| `/finance/journals/new` | Create a manual draft journal |
| `/finance/journals/{id}` | Lines, totals and metadata; append lines and post manual drafts |
| `/finance/trial-balance` | Posted-only trial balance as of an inclusive accounting date |

Stable UUIDs identify records in URLs. Account numbers/names are visible labels; journal numbers do not
exist yet and are not invented by the UI. Drafts never affect balances. Posted journals are immutable;
draft lines remain append-only. The manual journal editor rejects process-owned source journals.
Account ledgers/trial balances show complete selected report results using existing repeatable-read reports.

## Shared masters

`/master-data/customers`, `/master-data/vendors`, `/master-data/items`, `/warehouse/warehouses`:

- Collection page: search and 50-row pagination.
- `/new`: creation, with optional public number/code (blank uses database default numbering).
- `/{id}`: combined record/edit form with optimistic version checking.
- Customer/vendor contact maintenance; customer/vendor/warehouse activation/deactivation.
- Item descriptions/standard prices; stocking unit selected at creation and immutable afterward.
- No delete handlers. Packaged measurement-profile maintenance remains deferred.

Customer text search uses the existing ranked pg_search projection, including inactive records. Exact
master-key lookups in process forms remain separate. UI fields cannot mutate balances or settlement policy.

## Initial process workbenches

| Route family | Current screens/actions |
| --- | --- |
| `/order-to-cash/orders` | List, /new, UUID detail; draft lines, lifecycle, scheduling, shipping, invoice preparation |
| `/order-to-cash/invoices` | List, UUID detail; posting, draft cancellation, receipt application |
| `/order-to-cash/receipts` | List, /new, UUID detail; recording, posting, unapplied balance and applications |
| `/procure-to-pay/orders` | List, /new, UUID detail; draft lines, lifecycle, scheduling, receiving, invoice preparation |
| `/procure-to-pay/invoices` | List, /new standalone expense bill entry, UUID detail; posting, draft cancellation, payment application |
| `/procure-to-pay/payments` | List, /new, UUID detail; recording, posting, unapplied balance and applications |

Every write calls the owning process coordinator. No direct Stock, Sales, Purchasing, Receivables or
Payables entity CRUD is exposed. Receiving/shipping selects one existing line/quantity/warehouse per command;
repeat for more lines/partial quantities. Invoice preparation currently selects all remaining eligible
quantities, rather than exposing the full split-invoice selection API. Supplier/item/unit eligibility,
no-negative-stock checks, exact receipt matching, rounding, immutable evidence, accounting transactions,
and module-specific retry semantics remain in the existing domain code.

Order pages separate lifecycle, logistics, billing and settlement; they expose current advisory action
previews separately from recorded evidence/history. Failed workflow commands render their retained-in-memory
decision trace without pretending the failure was persisted. Physical receipts/shipments are inspected
on the source order, with stock movement references and purchase receipt accrual journal links. Invoice
and settlement pages link posted GL journals and applications.

Before receiving/posting, configure existing GL public account numbers under `Sales:Accounts:*` and
`Purchasing:Accounts:*` using the standard configuration pipeline; see the [Web host](../src/hosts/DERP.Host/README.md).
Missing mappings render form feedback, not invented defaults. Posting-account records remain explicit
process constructor inputs, not new business setup tables.

## Planning and purchasing setup

- `/planning/shortages`: current snapshot inquiry by item/warehouse/planning date, completeness warnings,
  time-phased coverage/shortages, supplier timing and evidence.
- `/procure-to-pay/supplier-items`: paged supplier-link inquiry and calendar-day lead-time maintenance.
- PO details include a read-only schedule preview alongside schedule execution and current logistics.

See [planning interfaces](planning-interfaces.md) for CLI/HTTP equivalents and antiforgery requirements.
`/planning/proposals` adds intent-aware inquiry, explicit refresh, multi-selection buyer conversion and
`/planning/proposals/{id}` retained decisions/SO/PO lineage. See [purchase proposals](purchase-proposals.md).
No reservations or automatic buying.

## Still deferred

- Standalone shipment/physical receipt collections and detail pages.
- Aging and matched gross-margin reporting (not the implemented partial-invoice, statement/reconciliation and posting-setup pages).
- Standalone supply-chain on-hand/movement inquiry pages.
- Production resource authorization, account-management UI, MFA, password recovery and external-provider sign-in.

See [source organization](../src/README.md) and [business setup](../src/business-configuration/README.md).
