# Agent Guide

This repository is a toy / learning ERP named `derp`. It exists to capture and model lessons from working with systems like Microsoft Great Plains and IQMS in a codebase that can be explored, reviewed, and improved over time.

## Workspace navigation

Shared navigation definitions belong in DERP.UserInterfaceManagement (`ui.workspace_navigation`); code-owned destination IDs and typed route metadata belong in the module's NavigationRegistry. Host route generation and shell selection live in DERP.Web/UserInterfaceManagement. Work as drives navigation through shared workspace role bindings, never authorization. Settings → Workspace navigation lists shared definitions; detail pages edit one workspace and its bindings; All pages includes conventional and composed-screen destinations without extending RecordScreenRegistry. See docs/workspace-navigation.md.

## UI capability discovery

DERP.UserInterfaceManagement owns reusable UI registries/definitions, discovery snapshots, address/context contracts and layout/workspace stores. Standardize code-owned definition sets on Registry (RecordScreenRegistry, NavigationRegistry, WorkspaceNavigationRegistry); normalization uses ScreenLayoutValidator. Host adapters live in DERP.Web/UserInterfaceManagement, never a module-to-Web dependency. Mapped entities/UiDbContext retain DERP.UI CLR identities for migration compatibility; no ui schema/history changes. `/ui/capabilities`, `/api/ui/capabilities` and Development-only read-only MCP tools share authorized inspection services. ReadScreenLayouts allows metadata inspection, not business execution. Customer/detail and Sales Posting are the focused semantic-address/field/action pilots. Context entities remain server-side/request-scoped; address checks return safe summaries. Transient composition and standalone/interactivity are metadata-only, explicitly unsupported for execution. See docs/ui-capabilities.md before extending adoption.

## Project Intent

- Build an ERP-shaped system for learning, not a production ERP.
- Prefer small, understandable slices over heavyweight enterprise abstractions.
- Model real ERP concepts faithfully enough to appreciate the domain.
- Keep the architecture modular so capabilities can be composed into larger business workflows.
- Bias toward SaaS-friendly design where it makes sense, even when borrowing from manufacturing ERP patterns.

## Voice and learning content

Follow [voice.md](voice.md) for user-facing copy: Jeff gives concise, firm directions; Rebecca explains the business with patience and precision. Maintain [docs/glossary.md](docs/glossary.md) when introducing or changing domain terminology. Teaching guides should use these references alongside the `teach` skill. Planned learning navigation is documented in `voice.md`; do not describe it as implemented until it exists.

## Technical Direction

Follow the global browser-routing rule in [AGENTS.md](AGENTS.md#browser-routing): independently navigable destinations use path routes; fragments and query strings are only for genuine in-page navigation or contextual state.

- Backend/API implementation: .NET.
- UI record references: prefer meaningful links to the owning record over bare UUID text. Use document numbers or master number/name as labels and stable UUIDs in routes; resolve line references to their owning document. Never guess destinations for unknown IDs. See `docs/ui-design.md`.
- Web routes: Razor Pages remain the default at `/`; the composed MVC customer record is now canonical at `/master-data/customers/{id}` (screen key `sales.customers.detail`, route name `customer.detail`). Maintenance is explicit at `/master-data/customers/{id}/edit`, creation at `/new`, and role layout editing at `/{id}/layout`. Old `/detail` and `/detail/layout` remain compatibility aliases; this does not migrate other entity pages. See `docs/composable-ui.md` for code-defined customer widgets, optional persisted global layouts (`DERP.UserInterfaceManagement`, schema `ui`) and opt-in local `?debug` diagnostics. Saved layouts replace defaults, contain only typed/versioned presentation metadata and require revision probes before metadata-cache access; Work as role assignments select shared layouts ahead of global/code fallback; they are browser presentation preferences, never IAM roles or authorization. Selection is reprobed per request. Customer detail links to a native role layout editor at `/master-data/customers/{id}/layout`; save atomically forks a profile and assigns it only to the edited role, with source/assignment CAS. Reset clears the override; shared/global profiles are never edited in place. No private assignments exist yet. `/api/ui/layouts` management retains authorization, antiforgery and optimistic concurrency. Never treat layout visibility as permission. Compose feature-available/applicable/authorized widget models before rendering; use request-scoped typed read keys and reauthorize cache hits. UI capability flags are not business-command authorization. Central DERP.Data command diagnostics retain no SQL/parameters. Regions/compiled partials never fetch widget data. Conventional screens remain valid.  JSON application APIs live under `/api`; operational routes use `/api/{oms|wms|fms|pms|ims|mdm}/...` according to primary resource/inquiry ownership. Supporting APIs (including `/api/antiforgery` and `/api/system/logs`) keep their separate paths. No legacy operational aliases are registered; see `docs/web-routes.md`. Health probes retain their root paths. Start UI rollout with General Ledger, then shared masters, then processes; see `docs/web-routes.md`. The local dev/test UI now supports GL writes, shared-master maintenance and initial processes. Login is intentionally deferred while building the model: `DevWebActor` stamps `web-dev`, and `DevWorkflowAuthorizer` is explicitly permissive. Retain antiforgery, concurrency, stable command UUIDs and domain posting protections; do not infer real permissions from an audit label.
- Master record rollout and screen catalog: vendors (`purchasing.vendors.detail`), items (`inventory.items.detail`) and warehouses (`warehouse.warehouses.detail`) now use composed MVC master views at their canonical record URLs, with explicit `/edit` maintenance and the shared visual role editor. Item inventory/vendors/demand remains an authorized Razor inquiry at `/{id}/inventory`. `RecordScreenDefinition` metadata is contributed alongside widget registrations; `RecordScreenRegistry` is code-owned and performs no queries. Shared `EntityLayoutPageModel` retains typed configuration and copy-on-write/CAS; identity-only editing reads authorize the owning entity. Configuration → Screen Management (`/ui/screens`) is a read-only `ReadScreenLayouts` all-screen registry discovered from Razor Page/MVC descriptors, grouping aliases and excluding APIs/probes/partials. Names link to `/ui/screens/{screenKey}` (existing composition keys or source-derived conventional page keys). Declared ScreenTemplate metadata identifies adopted patterns; conventional pages remain outside RecordScreenRegistry/widget composition. Only composable detail pages read bounded uncached layout/role metadata; the index/static details never read layout storage. It never queries business records, grants permissions or offers central assignment mutations.
- Entity screen anatomy: customer detail/editor and the sales-order document pilot use native Master/Editor/Transaction templates with controlled breadcrumb/identity, actions/summary/navigation and main/aside content. Sections group content without queries; tabs are distinct GET views chosen before composition. Sales owns its contributed customer Orders tab. Existing role layouts govern Overview; fixed tab placements are code-defined, not persisted. Keep legacy screens valid, preserve transaction line-grid width, and never invent metrics/capabilities. See `docs/ui-design.md#entity-screen-anatomy`.
- API style: strongly inspired by PostgREST / PGRest.
- Database: PostgreSQL only, targeting PostgreSQL 18 for local development/tests. Prefer explicit schema, constraints, auditable data models, and useful PostgreSQL/Npgsql capabilities over lowest-common-denominator SQL abstractions. Expect to evaluate PostgreSQL 19 property graph capabilities when they ship.
- Scripting: embed JavaScript scripting through [Jint](https://github.com/sebastienros/jint).
- Web host configuration uses YAML via `NetEscapades.Configuration.Yaml` for bootstrap only. Load order should be YAML, `DERP.Configuration` database provider, environment variables, then command-line arguments. Keep file/env configuration minimal, centered on `ConnectionStrings:Derp`.
- Web hosts should expose Kubernetes probe endpoints (`/livez`, `/readyz`, `/healthz`, plus `/health/live`, `/health/ready`, `/health`). PostgreSQL readiness should use the shared `DERP.Data.PostgresHealthCheck`.
- Logging uses Serilog with Console output and dynamic `LoggingLevelSwitch` minimum levels. Production should use Serilog's compact JSON console renderer. When writing application logs, use the static `Serilog.Log` logger consistently. `/api/system/logs` should expose GET current levels and POST case-insensitive `LogEventLevel` updates for known sources.
- Shared contracts belong in `DERP.Abstractions`; business modules should reference abstractions instead of implementation assemblies such as `DERP.IAM`.
- Modules should depend on common platform capabilities rather than duplicating infrastructure.
- Do not add Microsoft SQL Server/MSSQL support unless the project direction is explicitly changed again.

## Source Organization

See `src/README.md` for the ERP source map and `src/business-configuration/README.md` for domain-owned setup. Operational modules live under `src/subsystems/{oms,wms,fms,pms,ims,mdm}`; cross-subsystem business execution lives under `src/operations` (`DERP.SalesOperations`, `DERP.PurchasingOperations`), separate from document modules. Public execution types retain their `DERP.OrderToCash` / `DERP.ProcureToPay` namespaces. Optional guided learning metadata/runtime lives under `src/processes/DERP.Processes`; lower layers must not reference it. Business interviews/onboarding live under `src/business-configuration`. Subsystem membership and semantic module metadata now live in owner `*Module.cs` definitions and are composed through `DERP.ApplicationComposition` / `DERP.ModuleManagement`; they grant no permissions or navigation/configuration behavior. The old JSON membership registry is retired; the offline script audits only actual project references. Owner C# definitions declare reviewed application-method/permission inventories and CLI ownership roots; host discovery projects actual commands/endpoints and the existing UI registries. Trusted transaction plumbing is not advertised as a general executable command. See `docs/module-management.md`. Preserve the documented WMS → SalesOperations and Planning → PurchasingOperations shared-transaction dependencies and existing transaction guarantees. The legacy `DERP.Accounting.Tests` project covers both processes.

## Event Management

Owner C# module/event contracts feed one immutable registry/composition. `DERP.EventManagement` owns schema `events`, caller-transaction-only publication, fenced leased delivery, retained attempts/operator receipts and bounded scoped/resource-authorized queries. Worker/Web/drain share the engine; no runtime migrations, broker, generic command dispatcher or administrative publish/edit/delete. Consumer identity/grants are separate from originator labels and default to none. Stock publishes only real received/issued/adjusted/transferred facts in the common transaction; Planning records deduplicated advisory scope notices and a causal child. Refresh uses actual PostgreSQL snapshot/xid8 visibility, never timestamp/FIFO inference, and never clears newer unobserved activity. No automatic refresh/purchasing/accounting or production tenancy/RLS claim. Events uses separate Razor routes (`/administration/events/catalog`, `/administration/events/explorer`, `/administration/events/subscriptions`, `/administration/events/deliveries`, etc.), never a query-string selector for page content. Query strings filter the current resource only; each screen shows only its applicable filters. UI uses existing typed widget registries/loaders; controls retain antiforgery, UUID/revision/reason and confirmation. `event-management` FDD v1 checks existing owner-validated deployment settings only, never grants/starts processes. See docs/event-management.md and docs/event-operations.md.

## Guided processes

Guided processes are removable presentation, never business execution. `Processes:Enabled` defaults false; Independent learning mode also hides process presentation. Conventional order/invoice/cash pages and work queues remain operational even where their legacy URLs contain process names. The `instructional` region uses existing widget composition, code-owned process metadata, early feature/applicability checks and existing diagnostics; empty regions render nothing. Required validation, previews, warnings and commands remain normal ERP UI. Never require a process session or duplicate transaction/decision/state-machine rules in a wizard. OTC/PTP now have typed, authorized context evaluators and a shared navigation-first walkthrough at `/processes/{processKey}`. Step URLs are stateless bookmarks; all commands remain in standard ERP screens. `OrderProcessHints` holds shared pure next-step explanations. RTR (`return-to-refund`) is a learning definition only, with every operational step explicitly Unavailable and no subject attachment or fake return/credit/refund action. Persisted learning sessions and return business capabilities remain deferred. See `docs/guided-processes.md` and `plans/guided-process-architecture.md`.

## Major Building Blocks

### Shared Abstractions

`DERP.Abstractions` is the dependency-light contracts assembly. Put interfaces and small shared contracts here when multiple assemblies need them. Do not make every module reference implementation assemblies just to access common identity context.

Current identity contracts:

- `ICurrentActor` for auditing/infrastructure.
- `ICurrentUser` for the current person acting in business logic.

### Database-Backed Configuration

`DERP.Configuration` owns PostgreSQL-backed application/module configuration. It should integrate with the .NET configuration pipeline so normal `IOptions<T>`, `IOptionsSnapshot<T>`, and `IOptionsMonitor<T>` patterns work.

Required provider order for hosts:

1. YAML bootstrap files
2. DERP database-backed configuration
3. Environment variables
4. Command-line arguments

The database provider supports polling reloads; `IOptionsMonitor<T>` can observe changes and new `IOptionsSnapshot<T>` scopes should see reloaded values.

### Settings screens

Configuration is storage, not the user interface. Provide purpose-built, business-readable screens for routine settings maintenance (email: `/settings/email`). Keep technical values in DERP.Configuration, key names/validation in the owning capability, and Razor adapters thin over typed authorized/audited/atomic settings operations. Share owner validation and DerpConfigurationStore persistence with FDD; do not create hidden interviews for ordinary saves or expose arbitrary key editing. Show scope/inheritance/runtime override limits, reject stale snapshots, preserve unrelated values and antiforgery. FDD remains guided setup and decision history. Follow `docs/settings-screens.md` for the pattern.

### Functional design documents (FDD)

`DERP.FunctionalDesign` under `src/business-configuration` owns versioned Markdown configuration interviews, typed draft answers, explicit prerequisite checks, reviewed plans and immutable decision/application receipts in schema `functional_design`. Domain setup remains with its owner; technical settings remain in Configuration. Initial coverage is sales tax/shipping/posting; API/UI/CLI share the same boundary. See `docs/functional-design.md`.

**When adding or changing configurable business behavior, provider selections, durable defaults/policy or required setup data, include FDD questions and mapping notes in the same change.** Follow `docs/prompts/functional-design-questionnaire.md`: stable question/option IDs, versioned source/bindings, exact supported targets, conditions, data prerequisites, validation and tests. Never invent settings, treat unavailable adapters as configured, or infer executable configuration from essays. Human review is explicit. Apply only a fresh authorized review fingerprint; preserve scope, concurrency, atomicity, idempotency and evidence. DatabaseConfigured is not runtime/production readiness; host overrides and reloads still apply. Do not silently upgrade answered definitions or move module entities into the questionnaire subsystem.

### Identity and Access Management

`DERP.IAM` owns identity implementation and data. It stores data in PostgreSQL schema `IAM`.

IAM concepts:

- `User`: the person acting in DERP.
- `Identity`: an authentication method for a user.

The initial provider is a local identity store. Keep the model open for future providers such as Microsoft Entra ID by separating users from identities.

### Customers

`DERP.Customers` owns the shared customer master in PostgreSQL schema `customers`: stable UUID, editable unique customer number (sequence-generated and zero-padded by default), name, primary contact details and active status. Sales and Receivables should reference the same CustomerId. Customers also owns customer-scoped `ship_tos` and `bill_tos` with audited/versioned postal data; deactivate rather than delete. Orders reference customer-owned address UUIDs using composite FKs and snapshot the selected postal data. Keep payment terms, credit policy and balances in Receivables. Retain inactive customers for history and collections; new-order workflows should check active status. Use `AddDerpCustomers` for common audit/concurrency behavior. See `src/subsystems/mdm/DERP.Customers/README.md`.

### PostgreSQL search

Use the official `ParadeDB.EntityFrameworkCore` provider already registered by `UseDerpDatabase`. For Customers start with `db.Customers.SearchCustomers(text).Take(20).ToListAsync(ct)`; explicit `includeInactive: true` includes inactive customers. It is a composable ranked DTO projection, not a materialized list. Plain text matches any case-insensitive token across number/name/contact fields; punctuation splits tokens, not exact whole-number/email/phone matching. Keep exact public-key equality separate. See `src/subsystems/mdm/DERP.Customers/README.md` for tested `EF.Functions.MatchAny`, `MatchAll` and `Score` examples and namespace imports. Always bound results and keep predicates/scoring server-side; do not add custom translators or parser-string interpolation.

`SystemDbContext` migrations in DERP.Migrations run first and own vector/pg_search enablement. Module contexts deliberately remove the provider's automatic extension annotation; modules own search indexes, not shared extension lifetime. When constructing a search-enabled context directly with UseNpgsql, also register `pg => pg.UseParadeDb()`. Use the pg_search-enabled PostgreSQL 18 Compose image; see `docker/postgres/README.md`. Runtime startup does not install extensions/migrate automatically.

### Vendors

`DERP.Vendors` owns the supplier master in schema `vendors`: stable UUID, editable unique vendor number (zero-padded sequence default), name, primary contact details and active status. Purchasing and Payables reference the same VendorId, never the editable number. Retain inactive vendors for history; new-order workflows should check active status. Keep payment terms, balances and payments in Payables. Use `AddDerpVendors` for shared audit/concurrency. Normal EF saves reject deletion. See `src/subsystems/mdm/DERP.Vendors/README.md`.

### Inventory

`DERP.Inventory` owns the item master in PostgreSQL schema `inventory`: stable UUID, editable unique item number (zero-padded PostgreSQL sequence default), name, optional description and nonnegative standard price (numeric(19,4)). Future order lines reference ItemId and snapshot agreed prices; standard price is not inventory cost. Items have one immutable StockingUnit (EA default, selected at creation); no quantity-unit conversions. Packaged measurement profiles scope outer H/W/L and gross weight to a represented stocking quantity, with explicit length/mass UOMs and derived bounding volume; physical-unit conversions do not introduce a quantity UOM schedule. Quantity documents belong in DERP.Stock; no mutable item balance or valuation. Use `AddDerpInventory` for shared audit/concurrency behavior. See `src/subsystems/ims/DERP.Inventory/README.md`.

### Warehouses

Warehouses now own optional complete postal addresses for simulated outbound freight. Inventory-only/legacy warehouses remain addressless. `/settings/freight` maintains demo carriers/service levels, active flags, fixed per-order charges, optional calendar-day estimates and origin/default level. Built-ins: Demo Express Next Day/Two Day/Three Day ($30/$20/$10) and Demo Postal First Class ($5, no promised delivery date). Sales selects Ship Via delivery intent at `/settings/ship-via`; routing chooses the cheapest active allowed demo service within the configured calendar-day maximum. The API/CLI retain direct carrier/service and external charge paths. Immutable receipts snapshot carrier/service/rate/dates. `freight-carriers` v1 FDD supplements retained `simulated-freight` v1. Ship Via policies/candidates are snapshotted in quote evidence; success-rate scoring and real carrier adapters are deferred. `ship-via` v1 FDD and `starter:ship-via` share validated configuration; v23 composes it after carriers. See `docs/ship-via.md` and `docs/sales-tax-and-shipping.md`.

`DERP.Warehouse` under `src/subsystems/wms` owns facilities and bins in schema `warehouse`: stable UUIDs, globally unique warehouse codes and warehouse-scoped bin codes. Each warehouse is created atomically with a DEFAULT bin; default selection requires an active owned bin. Bin membership is immutable. Schedules and Planning reference WarehouseId; physical Stock movements reference BinId. Normal EF saves reject deletion; deactivate instead. Use `AddDerpWarehouse` for shared audit/concurrency and versioned authorized bin maintenance. Immutable allocation grants/releases/consumption and allocation-backed shipments are implemented through OrderToCash; all supported Stock withdrawals protect outstanding grants. Warehouse Web workspaces own explicit bin selection, partial shipment/release and split-bin PO receiving. Purchasing retains one financial receipt line per PO line with child bin movements. CLI/HTTP/Web share the same allocation/receiving boundaries; DataLoader accepts nested bins/default references. Warehouse setup FDD v1 checks existing owned active defaults and retains fixed manual/direct-receiving decisions without creating masters. See `docs/warehouse-management.md`. Full verification is tracked in `plans/warehouse-management.md`. This is a fresh-database baseline, not authorization to reset existing databases. See `src/subsystems/wms/DERP.Warehouse/README.md`.

### Warehouse management system (WMS)

`DERP.WarehouseManagement` under `src/subsystems/wms` owns schema `wms`: outbound shipment preparation, pick tickets/assignments, immutable confirmations, cartons/contents and command receipts. Sales retains commercial commitments and immutable posted fulfillment; Stock retains quantities. Pick/unpick atomically transfer Stock and relocate reservations; work-owned grants cannot be directly released or shipped outside their work. Picking and packing requirements are independent warehouse-owned fields, maintained through the authorized/versioned WMS policy boundary and checked by `warehouse-execution` v1 FDD (review only; no policy writes on apply). Web `/warehouse/work`, `/warehouse/outbound/{id}`, HTTP `/api/wms/warehouse`, and CLI `warehouse-work` share the same operations. WMS reuses the internal OrderToCash session/fulfillment posting boundary without a reverse dependency. Dispatch commits WMS status, immutable Sales shipment, Stock issues and grant consumption together with existing credit checks. Cancel only after unpack/unpick; no post-dispatch reversal workflow yet. See `docs/warehouse-execution.md` for precise controls, recovery and deferred capabilities. Do not infer waves, putaway, replenishment, count work, scanner/carrier integrations or costing from teaching presets.

### Stock

`DERP.Stock` owns immutable posted receipts, issues, signed-delta adjustments and single-record balanced transfers in `stock.movements`. StockOperations is the authorized/idempotent posting boundary; derive current on-hand from movements. Negative stock is blocked using per-item row locks inside READ COMMITTED transactions. Inactive warehouses can be drained but cannot receive stock. Retain unit/master-label snapshots, versioned graph evaluations and pre-movement balances with each document. Deployment triggers prohibit movement UPDATE/DELETE/TRUNCATE and stocking-unit changes. SQL INSERT bypasses workflow checks; do not expose stock CRUD. Stock remains quantity-only; `PurchasingAccounting` atomically integrates PO receiving and receipt accrual GL through its internal transaction-aware posting boundary. SalesAccounting integrates quantity-only shipments through the same transaction-aware Stock boundary. Warehouse-owned allocations protect every supported Stock withdrawal; HTTP business operations use StockOperations. No full costing is implemented. See `src/subsystems/wms/DERP.Stock/README.md`.

### Sales

`DERP.Sales` owns basic sales order headers and lines in schema `sales`. Headers reference customer UUIDs; lines reference item UUIDs and snapshot agreed unit prices. Cross-schema FKs restrict master deletion; order deletion cascades to lines. Key-only master mappings are excluded from Sales migrations. Use `AddDerpSales` for audit/concurrency. Sales owns a Draft/PendingApproval/Accepted/Rejected/Cancelled/Closed lifecycle and versioned immutable order-operation receipts. Submission validates and freezes content for explicit review; approval rechecks current policy. Self-approval is allowed with the shared development actor, not enforced separation of duties. See docs/order-approvals.md for dedicated document/editor/queue pages alongside the retained process workspaces. Sales owns immutable quantity-only shipments and separate mutable line schedules. SalesAccounting ships atomically with Stock issues/evidence using READ COMMITTED and SO/item locks; Close/Cancel execute graph v2 with v1 retained. Closing requires both full shipping and billing; cancellation blocks shipments. See docs/fulfillment-and-planning.md. `DERP.OrderToCash` prepares Receivables invoices from orders and coordinates GL posting. See `src/subsystems/oms/DERP.Sales/README.md`.

### Receivables and Accounting

`DERP.Receivables` owns invoices/lines, receipts and receipt applications in schema `receivables`. A posted invoice is the receivable; applications derive settlement, not another GL entry. Amounts use numeric(19,2), with per-line extension rounding away from zero from numeric(19,4) quantity/price. `DERP.OrderToCash.SalesAccounting` is the cross-module integration boundary: fresh contexts, shared serializable PostgreSQL transaction, common audit interceptor, bounded whole-operation retries, atomic document/GL posting and stable caller UUIDs for idempotency. It supports split invoicing, partial applications, as-of statements and AR reconciliation. One company/currency/control account; sales-order freight and provider-backed tax now flow into split invoices and separate tax-payable/freight-revenue GL credits. `DERP.Tax.ITaxProvider` is dependency-free and initially simulated/configurable; call providers outside transactions and compare-and-apply against the quoted order version. Retain batches in `sales_order_tax_calculations`, components in `sales_orders_tax`, and invoice allocations in `invoice_taxes`. Only the current batch sums to the order header; line/delivery changes invalidate tax. See docs/sales-tax-and-shipping.md. No COGS or credits/reversals. Quantity-only shipping is separate from invoicing. Draft invoice cancellation releases reserved quantities; posted documents cannot be cancelled. Do not expose direct entity posting/EF CRUD as business operations. See both module READMEs.

### Explainable business operations

Follow `docs/decision-graphs.md` when adding or changing lifecycle/workflow behavior, including future purchase orders. Model clear verbs over module-owned documents. Use the same versioned decision definition for execution and graph export; separate current previews, recorded history and document lineage. Keep predicates free of effects, authorize resources explicitly, record evidence atomically, and preserve retry/concurrency boundaries. Do not add a generic workflow designer or combine lifecycle, fulfillment, billing and settlement into one status enum. Purchasing should reuse this pattern, not Sales rules/tables. Reusable implementation/review prompt: `docs/prompts/decision-graph-pattern.md`. Sales/Purchasing inspection uses the shared `OperationPreview` contract and read permissions independently of execution permissions; denied command permission is a graph result for authorized readers. Do not take command row locks for previews/lineage. Stamp evidence with the evaluated graph identity/version and preserve prior definitions when changing semantics. Purchasing version 2 retains version 1 for historical rendering and rejects penny splits that would strand received quantities.

### Purchasing

`DERP.Purchasing` owns PO lifecycle, agreed-cost lines, immutable physical purchase receipts and versioned operation evidence in schema `purchasing`. Draft submission waits in PendingApproval for an explicit approve/return/withdraw decision; pending and accepted content is frozen, and historical orders are retained. See docs/order-approvals.md. `DERP.Payables` owns receipt-matched vendor invoices, standalone expense bills, payments, applications and evidence in schema `payables`. `DERP.ProcureToPay.PurchasingAccounting` coordinates the complete purchase-to-pay flow: receipt debits Inventory/credits ReceivedNotInvoiced, invoice clears accrual into AP, payment debits AP/credits Cash, application has no GL effect. All posting is atomic. Receiving uses READ COMMITTED plus PO/item locks; other commands/reports use SERIALIZABLE with whole-operation retries. Receipt matching uses exact costs and received quantities, one PO per matched invoice, split receiving/billing/settlement supported. Derive balances/progress; preserve receipt-line → Stock movement / invoice match → journals. Receipt-matched vendor invoice drafts now capture actual vendor-billed freight and nonrecoverable tax; posting expenses these separately and clears goods-only accrual. Core Inventory/ReceivedNotInvoiced/Payables/Cash mappings are maintained at `/settings/purchase-posting` with shared Cash and posted-control protections, plus purchasing-posting FDD v1. Configure distinct active expense accounts at `/settings/purchase-invoices` or through purchase-invoice-charges FDD v1. No automatic purchase tax, recoverable tax, landed-cost allocation, full inventory costing/COGS, price variances or returns/reversals. Standalone expense bills use separate expense lines, no PO/receipt, and debit coded Expense accounts / credit AP. UI, HTTP `/api/fms/payables`, local-development MCP `/mcp`, and CLI `ap invoice create` share the same authorized/idempotent boundary; payment/application remain explicit. No email capture or automatic posting. See `docs/vendor-bills.md`. Purchasing schedule/previews and supplier-item HTTP interfaces are documented in `docs/planning-interfaces.md`. See `docs/purchase-to-pay.md` and the module READMEs.

### Planning

DERP.Planning owns pure ShortagePolicy and authorized read-only PreviewShortages for one item/warehouse in a REPEATABLE READ snapshot. Pool stock by need date without reservations; include only unreceived accepted POs with valid schedules, exclude/flag overdue supply, and surface missing legacy schedules as incomplete. Supplier/item lead times use calendar days. Sales/Purchasing schedule tables are separate from frozen commercial terms and changed through supported commands with evidence. No invented historical shipments/dates, no COGS, background engine or automatic buying. CLI, HTTP operations and Web expose shortage inquiry, PO scheduling/previews and supplier-item calendar-day lead-time maintenance; see docs/planning-interfaces.md. Preserve antiforgery on the local dev HTTP operations and route writes through PurchasingAccounting, never entity CRUD. PurchaseProposalOperations now owns explicit persisted proposal refresh and buyer conversion in schema planning, with SO coverage, retained evidence, linked-draft intent netting, buyer exceptions and atomic draft PO conversion through an internal Purchasing boundary. Keep scope concurrency fencing, serializable whole-command retries, caller UUID idempotency and independent resource authorization. API/UI/CLI are implemented; see docs/purchase-proposals.md.

### Data-directory loading

`DERP.DataLoader` under integrations owns strict version-1 JSON directory parsing, pure public-key maps and atomic setup loading; CLI `data-load validate|preview|run` is a thin host. Batch-resolve targets once per attempt, never N+1 row lookups. Default upsert; insert-only skips existing, update-only skips missing. Omitted optional fields preserve and null clears. No deletes/renumbering or implicit migrate/seed. All modules and seven required posting-configuration keys (plus supplied optional ShippingRevenue/TaxPayable roles) commit together; supplier setup uses `SupplierItemSetup.SetInTransaction` with normal authorization/guards. Company metadata is descriptive only. See `src/integrations/DERP.DataLoader/README.md`.

### EDI

`DERP.EDI` is a dependency-free generic X12 text codec and trading-partner profile library. The existing `DERP.CLI` hosts commands under `edi`; do not add a separate EDI CLI project. Current scope is file/stdin/stdout reading, writing and envelope validation, not transaction implementation-guide validation or ERP processing. Portable CLI profiles remain file-based; web vendor enrollment belongs to `DERP.EdiIntegration` in schema `edi` with explicit legacy-catalog import. `/edi` groups partner setup and X12 support. One profile links to one customer or vendor. Customer 005010 850 uploads at `/edi/upload` validate and review before atomic draft sales-order creation: VP matches item number, units must match, addresses selected manually; duplicate partner/PO references reuse one command. Unsupported terms block import. No automatic acceptance or posting. PO 850 output is a bounded 005010 test-only preview with fixed demo control numbers, not full typed support, delivery or guide certification. No transport credentials. Business modules must not depend on EDI. VAN/FTP/AS2 and durable processing are deferred. Maintain the future transaction-set checklist in `src/integrations/DERP.EDI/README.md`; generic round-tripping does not count as typed document support.

### Common PGRest Capability

Build this first. This is the shared API layer that future modules will use.

Desired capabilities include:

- Resource-oriented endpoints over relational data.
- Filtering, sorting, projection, and pagination conventions.
- Consistent error responses.
- Predictable create/update/delete semantics.
- Metadata/discovery where useful.
- Authorization hooks, even if the initial implementation is simple.
- Room for module-specific business rules before and after persistence.

Do not implement a module-specific API style before the common PGRest capability exists unless there is a strong reason.

### Scripting Capability

Use Jint to allow controlled JavaScript customization.

Keep scripts sandboxed and explicit:

- Define what host APIs are exposed.
- Avoid unrestricted access to process, filesystem, network, or secrets.
- Prefer deterministic scripts for business rules, validations, calculated values, and workflow hooks.
- Treat script execution as part of the domain model, not as an unbounded plugin escape hatch.

### Modules

Modules should be isolated enough to reason about independently but integrated through shared platform capabilities.

Initial module roadmap:

0. Identity and Access Management
   - Foundational user/identity model.
   - Local identity store first.
   - Keep future external identity providers such as Entra ID in mind.
1. General Ledger
   - Core accounting foundation for the ERP.
   - Chart of accounts, journals, posting, periods, balances, audit trails.
2. Sales and Receivables Management
   - Sales owns order headers/lines, the order lifecycle and immutable operation receipts in PostgreSQL schema `sales`; see `docs/decision-graphs.md`.
   - Receivables Management owns invoices, receipts and applications in schema `receivables`; credit memos and billing settings remain planned. `DERP.OrderToCash` integrates the first order-to-cash loop.
   - Orders lead to invoices; posting invoices creates receivables and balanced GL journal entries. Ordinary sales orders do not themselves post to GL.
   - Preserve source documents and references across modules; see `docs/accounting-flow.md`.
3. Subscriptions
   - SaaS-oriented recurring products/services.
   - Plans, subscriptions, billing cadence, entitlements, renewals, cancellations.

Manufacturing ERP ideas are welcome, but the long-term design should also support SaaS-style businesses.

## Development Guidelines

- Keep changes small and reviewable.
- Business forms must not offer the operator's saved identity as customer/vendor data. For new business maintenance forms, use `autocomplete="off"` and `data-1p-ignore="true"` on both the form and its editable fields (input/select/textarea); 1Password can ignore autocomplete alone. Preserve semantic input types such as email/tel, leave hidden inputs free of on/off autocomplete tokens, and do not opt real login/operator-profile forms out of appropriate autofill. See `src/hosts/DERP.Web/README.md` and `tests/DERP.Web.Tests/FormAutocompleteTests.cs`.
- Add documentation when introducing concepts, conventions, or module boundaries.
- Prefer plain language names from the ERP/accounting domain.
- Do not use `System` as an application namespace segment; it shadows the .NET `System` namespace. Use names such as `Operations` for host administration and `Bootstrap` for shared extension migrations.
- Avoid inventing generic frameworks before the domain needs them.
- Make invariants visible in code and database constraints.
- Master-data identity uses a stable UUID surrogate primary key plus an editable unique string public key (for example `customer_number`). Default public keys come from PostgreSQL sequences with zero padding; explicit values and subsequent edits are allowed. Relationships target the UUID, never the editable public key. See `docs/master-data-identity.md`.
- Prefer tests around accounting, posting, and subscription lifecycle behavior.
- When adding .NET projects, ensure they are included in `derp.slnx`. Include a concise `<Description>` in the project file and an owner-contributed C# module definition registered in `DerpModules.CreateDefinitions`. Documentation → Modules now uses the shared C# registry; its dependency edges are declared semantic dependencies, not measured MSBuild edges. Preserve stable module keys/subsystem membership and keep supporting categories unassigned. Update offline source/project-reference audit coverage separately; do not restore build-generated semantic module catalogs.
- Deployment migrations live in `DERP.Migrations`, with separate snapshots/history tables per module schema. Add migrations there when persistence models change; see `docs/database-migrations.md`. Use the standalone runner for application. Never apply initial migrations over EnsureCreated tables without an explicit baseline plan.
- Add or update NUnit tests for new class libraries and module behavior.
- Expected commands:
  - `docker compose up -d postgres`
  - `dotnet restore`
  - `dotnet build`
  - `dotnet test`

## Naming Notes

- Use "General Ledger" and `GL` for the first accounting module.
- Use "PGRest" in informal docs if desired, but reference PostgREST when discussing the architectural inspiration.
- Use "SaaS" for software-as-a-service concepts.

## Current Status

The repository has bootstrap projects for `DERP.Abstractions`, `DERP.Data`, `DERP.Configuration`, `DERP.IAM`, and `DERP.Web`, plus initial `DERP.Customers`, `DERP.Vendors`, `DERP.Inventory`, `DERP.Sales`, `DERP.Purchasing`, `DERP.GL`, `DERP.Receivables`, `DERP.Payables` and `DERP.OrderToCash` and `DERP.ProcureToPay` class libraries and NUnit tests. GL owns schema `gl`, accounts, journal entries and postings; see `src/subsystems/fms/DERP.GL/README.md` for persistence guard boundaries and deferred features. Continue building the common PGRest-inspired platform capability and keep new modules dependent on abstractions/common capabilities rather than implementation assemblies.
