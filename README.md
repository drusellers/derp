# DERP

DERP is a learning ERP for understanding how an order, a shipment, or a payment turns into inventory movement and accounting entries. Inspired by Microsoft Great Plains and IQMS, it puts those workflows in a codebase you can run locally, inspect, and change. It is not intended for production use or as a multi-tenant ERP.

## Project goals

- **Make ERP workflows understandable end to end.** Follow a business document from entry through fulfillment, settlement, and the general ledger. Make the rules and consequences of each action visible.
- **Keep business rules in one place.** Give modules clear ownership of their data and decisions, and reuse the same business operations across the browser, API, CLI, and integrations.
- **Build for PostgreSQL, not around it.** Keep business decisions and workflow orchestration in .NET; use PostgreSQL for durable state, integrity, concurrency, and efficient queries.
- **Make it easy to experiment.** Run the application locally against an isolated worktree database, load an example company when needed, and explore extensions such as subscription billing, controlled scripting, and PostgREST-inspired APIs without treating them as shipped features.

[Get started locally](#getting-started) · [Explore the source map](src/README.md) · [Read the database decision](#database-decision)

## Current implementation

### Runtime host and durable scheduling

The executable is now `src/hosts/DERP.Host` (`derp-host`), with `ui`, `api`, `scheduler` and `events` roles. Background-only operation uses the Generic Host without a public listener. Database migrations remain a separate deployment command.

PostgreSQL-backed scheduling, execution history, runtime heartbeats and shared UI/API/CLI administration are implemented, including opt-in diagnostic and read-only Planning jobs. One application image supports combined or split deployments with explicit migrations. See [runtime operation and security scope](docs/runtime-and-scheduling.md), [container deployment](docker/host/README.md) and the [verification record](docs/runtime-implementation-progress.md). This remains a local learning ERP, not production authentication or multi-tenancy.

### Event Management

C# module discovery and [native PostgreSQL Event Management](docs/event-management.md) are shared across programmatic services, CLI, API, UI and read-only MCP. The unified host's `events` role and finite `events drain` use one fenced runtime; the separate Worker executable has been retired. Stock → Planning notices remain advisory: no automatic refresh, buying or accounting. See the [operator guide](docs/event-operations.md); consumers default to no service grants.

### Company onboarding

`DERP.Onboarding` retains module-contributed setup tasks, discovery, decisions and explicit verification, separately from operational settings and FDD application. Run `mise run starter:company` after migrations (included in `starter:v23`), then open `/onboarding`. The starter preserves one database-owned company identity; no environment variable or company selector is required. This local binding is not multi-tenant authentication. See [onboarding](docs/onboarding.md).


## Source Organization

Optional [guided process foundations](docs/guided-processes.md) are separate from business execution in `src/operations`; `Processes:Enabled` defaults false. Standard ERP screens, APIs, CLI and integrations remain independent of learning sessions.

Browse the [ERP source map](src/README.md): OMS, WMS, FMS, PMS, IMS and MDM under `src/subsystems`, cross-module execution under `src/operations` and optional learning under `src/processes`, plus business configuration, integrations, platform and hosts. `/documentation/modules` exposes C#-owned subsystem membership and explicitly declared semantic dependencies; offline auditing verifies actual project references; no namespace, schema or transaction boundary changes are implied. The [business setup guide](src/business-configuration/README.md) distinguishes domain-owned setup from technical application configuration.

## Browser testing

Playwright coverage is selectable by subsystem (`--project=oms`, `--project=pms`, etc.). Audited-safe spec files run with four workers; shared-state workflows remain globally serial. See [browser testing](docs/browser-testing.md) for commands, disposable-database requirements and measured results.

## Test Companies

[Composable demo data](test-data/README.md) supports `mise run starter:v23` after `mise run init`, automatically followed by `starter:tax`. The tax layer supplies destination-matched 3% demo rates without changing customer exemptions. [Test companies](test-data/test-companies/README.md) provide fictional business scenarios and a jq-friendly JSON setup-data convention, starting with [v23](test-data/test-companies/v23/README.md), an online t-shirt retailer. [DERP.DataLoader](src/integrations/DERP.DataLoader/README.md) validates and atomically loads their setup through `data-load` CLI commands, with batched public-key resolution and insert-only/update-only/upsert modes.

## Architecture Direction

The project will be built around shared platform capabilities and independently understandable business modules.

```text
                         +---------------------+
                         |      API Clients     |
                         +----------+----------+
                                    |
                         +----------v----------+
                         |  PGRest API Layer    |
                         +----------+----------+
                                    |
              +---------------------+---------------------+
              |                                           |
   +----------v----------+                     +----------v----------+
   | Common Capabilities |                     | Business Modules    |
   | - DERP.Abstractions |                     | - DERP.IAM          |
   | - DERP.Configuration |                    | - General Ledger    |
   | - persistence shape |                     | - Sales / Receivables |
   | - query conventions |                     | - Subscriptions     |
   | - errors/metadata   |                     |                     |
   | - script hooks      |                     +---------------------+
   +----------+----------+
              |
   +----------v----------+
   |     PostgreSQL      |
   +---------------------+
```

## Database Decision

DERP is a PostgreSQL-native modular ERP. PostgreSQL is a strategic platform dependency, not an interchangeable persistence provider. DERP actively leverages PostgreSQL capabilities for transactional integrity, concurrency, search, messaging, operational reporting and data lifecycle management.

Business semantics and orchestration remain primarily in .NET. PostgreSQL is responsible for durable state, data integrity, atomicity and efficient set-based operations. This is an architectural direction, not a claim that every capability is already implemented; database capabilities complement rather than replace .NET domain logic and module ownership.

DERP targets PostgreSQL only, with local development and tests running on PostgreSQL 18. Earlier thoughts about supporting Microsoft SQL Server were dropped so the project can confidently use PostgreSQL data types, constraints, indexing options, and Npgsql/EF Core provider features instead of designing around a cross-database subset. PostgreSQL 19 property graph capabilities are expected to be evaluated when they ship.

## Shared Abstractions

`DERP.Abstractions` contains shared interfaces and small contracts that many assemblies can reference without depending on implementation-heavy modules. This follows the common .NET `*.Abstractions` idiom.

Identity-related examples:

- `ICurrentActor` - the logical actor used by infrastructure such as auditing.
- `ICurrentUser` - the current person/user abstraction for business modules.

Business modules should reference `DERP.Abstractions` for identity context and avoid referencing `DERP.IAM` unless they are implementing IAM behavior.

## Database-Backed Configuration

`DERP.Configuration` owns application/module configuration stored in PostgreSQL. Web hosts should load configuration in this order:

1. YAML bootstrap files
2. Database-backed configuration
3. Environment variables
4. Command-line arguments

YAML remains the bootstrap source for `ConnectionStrings:Derp`. Database values can override YAML application settings. Environment variables and CLI arguments remain highest precedence for deployment-time overrides.

The database provider participates in .NET configuration reloads. `IOptionsMonitor<T>` can observe changes, and newly-created `IOptionsSnapshot<T>` scopes see reloaded database values.

## Identity and Access Management

`DERP.IAM` owns identity data and stores it in PostgreSQL schema `IAM`.

Core concepts:

- `User` - the person acting in DERP.
- `Identity` - an authentication method for a user.

The initial implementation supports a local identity store. The model separates users from identities so future providers such as Microsoft Entra ID can be added without changing how business modules refer to the current user.

## Customers

`DERP.Customers` owns the shared customer master in PostgreSQL schema `customers`: stable UUID surrogate key, editable unique `customer_number` (sequence-generated and zero-padded by default), name, primary contact details and active/inactive status. Sales orders and Receivables documents reference this same customer identity. Billing terms, credit policy and balances belong in Receivables, not the customer master.

See [DERP.Customers](src/subsystems/mdm/DERP.Customers/README.md) for usage, validation and persistence limits, and [master-data identity](docs/master-data-identity.md) for the ERP-wide UUID + editable string public-key convention.

Customer full-text search uses ParadeDB pg_search through the official EF Core provider. Start with `db.Customers.SearchCustomers(text).Take(20).ToListAsync(ct)`; it defaults to active customers and ranks matches across number/name/contact fields. For direct `EF.Functions.MatchAny/MatchAll/Score` examples and matching semantics, see [Customers search](src/subsystems/mdm/DERP.Customers/README.md#search-with-pg_search).

## Vendors

`DERP.Vendors` owns the supplier master in `vendors.vendors`: stable UUID, editable unique sequence-generated vendor number, name, primary contact details and active status. Purchase orders and Payables documents share `VendorId`. Payment terms, balances and payments belong in Payables, not this master.

See [DERP.Vendors](src/subsystems/mdm/DERP.Vendors/README.md). Purchasing, physical receiving and Payables are implemented; see [purchase-to-pay](docs/purchase-to-pay.md).

## Inventory

`DERP.Inventory` owns the initial item master in schema `inventory`: UUID primary key, editable unique `item_number` with zero-padded sequence defaults, name, description and standard price. Sales order lines reference the item UUID and snapshot the agreed price. Each item has one immutable stocking unit (EA by default). Stock tracking is implemented in DERP.Stock; valuation remains deferred.

See [DERP.Inventory](src/subsystems/ims/DERP.Inventory/README.md).

## Warehouses

`DERP.Warehouse` owns shared facilities and bins, default-bin selection and immutable allocation history. `DERP.WarehouseManagement` is the first-class physical execution subsystem: durable outbound preparation, pick tickets and protected staging transfers, cartons/packing slips, independent picking/packing requirements and atomic dispatch. Start at `/warehouse/work` or CLI `warehouse-work`. Stock remains authoritative for quantities; Sales retains commercial demand and immutable fulfillment results. Waves, directed putaway and automated replenishment remain deferred. See [warehouse execution](docs/warehouse-execution.md) and [DERP.Warehouse](src/subsystems/wms/DERP.Warehouse/README.md).

## Stock

`DERP.Stock` owns immutable quantity receipts, issues, signed adjustments and atomic warehouse transfers in `stock.movements`. On-hand is derived from posted movements. The posting boundary prevents negative stock, authorizes each resource and supports caller-ID idempotency with retained decision evidence. Stock itself remains quantity-only; Accounting now integrates PO receiving and receipt accrual GL. Quantity-only sales fulfillment is implemented through SalesAccounting; full inventory costing/COGS remain deferred. See [DERP.Stock](src/subsystems/wms/DERP.Stock/README.md).

## Fulfillment and planning

Quantity-only SO shipments, explicit SO/PO line logistics schedules, supplier-item lead times and on-demand shortage previews are implemented. [Planning interfaces](docs/planning-interfaces.md) expose shortage inquiry, PO scheduling/previews and supplier lead-time setup through CLI, HTTP operations and Web. Planning pools stock/incoming receipts across SO demand without reservations or automatic buying. See [fulfillment and planning](docs/fulfillment-and-planning.md), [DERP.Planning](src/subsystems/ims/DERP.Planning/README.md) and [purchase proposals](docs/purchase-proposals.md): explicit refresh, buyer review and atomic draft PO conversion through API, UI and CLI.

## Sales

`DERP.Sales` owns `sales.sales_orders` and `sales.sales_order_lines`: customer/item UUID foreign keys, generated order numbers, order date, quantities and agreed price snapshots. See [DERP.Sales](src/subsystems/oms/DERP.Sales/README.md). Orders now have explicit submit/revise/cancel/close verbs, versioned decision traces, previews and lineage; quantity-only shipments and mutable logistics schedules are implemented. See the [decision-graph design guide](docs/decision-graphs.md) and [reusable workflow implementation/review prompt](docs/prompts/decision-graph-pattern.md). [DERP.OrderToCash](src/operations/DERP.SalesOperations/README.md) now prepares invoices and coordinates Receivables/GL posting.

## Purchasing

`DERP.Purchasing` owns `purchasing.purchase_orders` and `purchasing.purchase_order_lines`: vendor/item UUID foreign keys, generated order numbers, order dates, quantities and agreed unit-cost snapshots. See [DERP.Purchasing](src/subsystems/pms/DERP.Purchasing/README.md). PO lifecycle and physical receipts are implemented, with atomic Stock/accrual posting through Accounting.

## Payables

`DERP.Payables` owns receipt-matched vendor invoices, payments and applications. `PurchasingAccounting` coordinates receipt accruals, AP/GL posting, vendor settlement and as-of AP/received-not-invoiced reconciliation. See [DERP.Payables](src/subsystems/fms/DERP.Payables/README.md) and [purchase-to-pay](docs/purchase-to-pay.md). Full inventory costing, taxes, variances and corrective documents remain deferred.

## Common PGRest Capability

The first major effort is a common API capability inspired by PostgREST.

Planned concerns:

- Resource-oriented endpoints.
- Filtering, sorting, projection, and pagination.
- Consistent create/update/delete behavior.
- Consistent error responses.
- Metadata or discovery endpoints where useful.
- Authorization and business-rule hooks.
- A foundation reusable by every future ERP module.

## Guided configuration (Functional Design Documents)

`DERP.FunctionalDesign` provides versioned Markdown configuration interviews, question/answer import/export, prerequisite checks and reviewed atomic application through API/UI/CLI. Start at `/functional-design` or `fdd definitions`; initial coverage guides sales tax, shipping and posting accounts without inventing missing data or activating unavailable providers. See [functional design](docs/functional-design.md). New configurable features must include questionnaire/mapping coverage.

## Web Host and Configuration

`DERP.Host` serves Razor Pages at `/` and JSON APIs under `/api`. The local dev/test workbench includes GL account/journal writes and inquiry at `/finance`, shared-master maintenance at `/master-data`, and initial Order to Cash / Procure to Pay process screens. Initialize the local `sa` account at `/authentication/setup`, then sign in at `/authentication/login`; browser writes use the verified user's UUID. Authentication does not implement resource authorization: authenticated workbench permissions remain permissive, so keep the host local. See [authentication](docs/authentication.md). Antiforgery, concurrency, domain validation and posted-document protections remain enforced. See [Web](src/hosts/DERP.Host/README.md) and [web routes](docs/web-routes.md). It uses YAML configuration through `NetEscapades.Configuration.Yaml` instead of JSON appsettings files.

Configuration files should stay intentionally small. The key host-level value is `ConnectionStrings:Derp`; most application/module configuration should live in PostgreSQL through `DERP.Configuration`. Environment variable override name: `ConnectionStrings__Derp`.

Initial JSON API endpoints:

- `GET /api`
- `GET /api/status`
- `GET /api/schema`

Kubernetes health endpoints:

- `GET /livez` / `GET /health/live`
- `GET /readyz` / `GET /health/ready`
- `GET /healthz` / `GET /health`

Logging uses Serilog with Console output and dynamic `LoggingLevelSwitch` minimum levels. Development uses readable console logs; Production uses the compact JSON console renderer. Application code should use the static `Serilog.Log` logger when writing logs.

System log endpoints:

- `GET /api/system/logs` - returns allowed Serilog levels and current dynamic minimum levels.
- `POST /api/system/logs` - updates a known log source to a case-insensitive Serilog `LogEventLevel` value.

## Command-Line Interface

`DERP.CLI` uses System.CommandLine and Spectre.Console. It exposes shared masters/configuration, `gl` accounting, `purchasing`/`ap` purchase-to-pay, `sales`/`ar` order-to-cash, and `stock` quantity movements/inquiry. Sales, Purchasing and Stock also expose offline `operations` discovery and versioned `graph` export as Mermaid or JSON. Planning/purchasing scheduling, lead-time setup and shortage inquiry are available across CLI, HTTP and Web; see [planning interfaces](docs/planning-interfaces.md). See the [CLI backlog](TODO.md) for deferred item-measurement commands.

```bash
dotnet run --project src/hosts/DERP.CLI -- gl --help
```

Select a database explicitly with `ConnectionStrings__Derp` (or `--connection`); writes require `DERP_ACTOR` (or `--actor`). This is a trusted direct-database administration tool; actor labels are not authentication. See [DERP.CLI](src/hosts/DERP.CLI/README.md) for commands, JSON input/output, exit codes and safety boundaries.

## EDI X12

`DERP.EDI` provides a generic X12 text reader/writer, envelope validation and
file-based trading-partner profiles. Drive it through `DERP.CLI edi`:

```bash
dotnet run --project src/hosts/DERP.CLI -- edi --help
```

No database or network connection is required. The Web UI at `/edi/upload` also provides a generic segment/element viewer and reviewed inbound
005010 850 → draft sales-order creation for customer-linked profiles. VP identifiers match DERP
item numbers; addresses are selected manually afterward. Apply migrations first. Full guide
validation and VAN/FTP delivery remain deferred.
See [DERP.EDI](src/integrations/DERP.EDI/README.md) for sample files and the X12 document checklist.

## Scripting

The project will embed JavaScript scripting through [Jint](https://github.com/sebastienros/jint).

Intended uses include:

- Business rule hooks.
- Validations.
- Calculated values.
- Lightweight workflow customization.

Scripts should be sandboxed and exposed only to deliberate host APIs.

## Module Roadmap

### Foundational: Identity and Access Management

IAM provides the user/identity foundation for the application and keeps implementation details behind `DERP.Abstractions`.

### 1. General Ledger

The first business module. General Ledger is the accounting foundation for most ERP systems.

The initial `DERP.GL` module owns PostgreSQL schema `gl`: chart of accounts, journal entries containing multiple debit/credit postings, Draft → Posted validation, audit columns and concurrency guards. CLI inquiry includes as-of balances, account ledgers and trial balance; fiscal periods and HTTP reporting remain future work.

See [DERP.GL](src/subsystems/fms/DERP.GL/README.md) and the [Sales → Receivables → GL design](docs/accounting-flow.md).

### 2. Sales and Receivables Management

Sales owns order headers/lines, a small explicit lifecycle and immutable operation receipts in `sales`. [Receivables](src/subsystems/fms/DERP.Receivables/README.md) owns invoices, receipts and applications in `receivables`. [Accounting](src/operations/DERP.SalesOperations/README.md) implements the order-to-cash loop with provider-backed sales tax and manual freight: split order invoicing, atomic invoice/receipt and GL posting, partial/full applications, as-of customer statements and AR reconciliation. Orders themselves do not affect GL. Quantity-only fulfillment is implemented separately from billing; credit memos and COGS remain deferred. Customer addresses, freight, tax provenance, split allocation and API/UI/CLI are described in [sales tax and shipping](docs/sales-tax-and-shipping.md).

Likely concepts:

- References to the shared Customers and Inventory item masters.
- Orders and order lines.
- Pricing.
- Order status transitions.
- Fulfillment and invoicing touchpoints.
- Customer open balances, receipts and invoice applications.
- Receivables control-account reconciliation to GL.

### 3. Subscriptions

A subscription module will explore SaaS-oriented business models.

Likely concepts:

- Products and plans.
- Subscriptions.
- Billing cadence.
- Entitlements.
- Renewals and cancellations.

## Database Migrations

System bootstrap migrations enable vector and pg_search first. Migrations for Configuration, IAM, Customers, Vendors, Inventory, Warehouses, Stock, GL, Sales, Purchasing and Receivables are in `src/hosts/DERP.Migrations/`. Generate review SQL without changing a database:

```bash
dotnet tool restore
dotnet run --project src/hosts/DERP.Migrations -- script
```

Review `artifacts/migrations/all.sql`. When ready, apply to a new local database:

```bash
mise run db:migrate                 # this worktree's database
mise run db:migrate derp_review     # an explicitly named database
```

Do not apply initial migrations over old EnsureCreated tables. See [database migrations](docs/database-migrations.md) for inspection commands, existing-database cautions and adding migrations.

## Getting Started

The repository has bootstrap projects for shared abstractions, data access, database-backed configuration, IAM, and the web API host, plus initial Customers, Vendors, Inventory, Sales, Purchasing and General Ledger class libraries and tests.

To initialize this workspace and see the UI (Docker must be running):

```bash
mise run init                      # start/wait for PostgreSQL, create DB if missing, apply migrations
mise run web                       # open the listening URL printed at startup
mise run cli -- dev info            # show this worktree's database and live listeners
```

**Using Docker without Compose?** Replace `mise run init` with `mise run cli -- dev init`, then run `mise run web` as above. By default, worktrees share one PostgreSQL container but get separate databases. For a container and persistent volume dedicated to this worktree, run `mise run cli -- dev init --dedicated` instead. See the [Docker lifecycle guide](docker/postgres/README.md#docker-cli-workflow) for status, restart, and cleanup commands.

To load the example company explicitly after init:

```bash
mise run cli -- data-load validate test-data/test-companies/v23/data --json
mise run cli -- data-load preview test-data/test-companies/v23/data --json
mise run cli -- data-load run test-data/test-companies/v23/data --actor demo-loader
```

Init is safe to rerun: it does not reset data or seed a demo company. Database isolation is per checkout/worktree,
not branch name; switching branches in the same directory reuses the database. Migrations and web startup
restore/build their projects through `dotnet run`. The initial UI has no business data until you create it or explicitly load a dataset.

Discover commands with `mise tasks`, see a task's arguments with `mise run db:drop --help`, or print the Markdown task reference with `mise generate task-docs`. For downstream help, use `mise run cli -- customer --help` or `mise run test -- --help`.

Other development commands:

```bash
dotnet build
mise run test                      # isolated databases, including concurrent worktrees
```

The compose file builds a Debian-based PostgreSQL 18 image with pg_search 0.26.2 and pgvector 0.8.2. Build/start it with `docker compose up -d --build --wait postgres`. The old Alpine volume was intentionally reset for development bootstrap; [reset instructions](docker/postgres/README.md) are destructive and only for disposable data. It runs on localhost port `54329` with database/user/password `derp_test`/`derp`/`derp`. Data tests use that connection by default; set `DERP_TEST_POSTGRES_CONNECTION_STRING` to override it. Configuration tests use database `derp_configuration_test`; set `DERP_CONFIGURATION_TEST_POSTGRES_CONNECTION_STRING` to override it. IAM tests use database `derp_iam_test`; set `DERP_IAM_TEST_POSTGRES_CONNECTION_STRING` to override it. GL tests recreate database `derp_gl_test`; set `DERP_GL_TEST_POSTGRES_CONNECTION_STRING` to override it with a disposable test database. Customer tests recreate database `derp_customers_test`; set `DERP_CUSTOMERS_TEST_POSTGRES_CONNECTION_STRING` to override it with a disposable test database. Vendor tests recreate database `derp_vendors_test`; set `DERP_VENDORS_TEST_POSTGRES_CONNECTION_STRING` to override it with a disposable test database. Inventory tests recreate database `derp_inventory_test`; set `DERP_INVENTORY_TEST_POSTGRES_CONNECTION_STRING` to override it with a disposable test database.

### Disposable databases and worktrees

All checkouts share container `derp-postgres` and volume `derp_derp_postgres_data`. Mise defaults to a stable `derp_<checkout>_<path-hash>` database per checkout, independent of branch name. No selection file is required:

```bash
mise run init                       # start PostgreSQL, create/migrate worktree database
mise run db:create                  # empty worktree database
mise run db:connection              # .NET connection string (no Docker required)
mise run db:list
mise run db:migrate                 # create if missing, apply all migrations
mise run db:update                  # compatibility alias for db:migrate
mise run db:reset -- --yes           # destructive: DERP_DB or this worktree's default
mise run db:drop derp_review --yes   # destructive: explicitly named database
DERP_DB=derp_review mise run web
DERP_DB=derp_review mise run cli -- customer --help
mise run test -- tests/DERP.Configuration.Tests
```

For commands that accept `[name]`, an explicit name overrides `DERP_DB`, which overrides the worktree default. Names must start with `derp_`, contain only lowercase ASCII letters/digits/underscores, and fit PostgreSQL's 63-byte limit. Legacy test database names are reserved. Drop/reset can disconnect clients of the selected database and require `--yes` after the task name; mise's runner-level `--yes` does not confirm a database operation. Web/CLI do not migrate implicitly; migrate first.

### Parallel development hosts

Run `mise run init` and `mise run web` separately in each worktree. Open the URL printed at startup, or run `mise run cli -- dev info --json` to find it from another terminal. The default HTTP launch profile uses `127.0.0.1`: Kestrel tries the worktree's last assigned port, then a stable path-derived port, then the rest of the range. The main checkout prefers its historical port `5263` with the default range (`10000–19999`). Ports are claimed at bind time; there is no shared registry. Ignored `.derp-dev/` state lives at the worktree root; a saved port is not evidence that the host is running.

- `Development__Port=5270 mise run web` requests exactly that port and fails if it is in use. `Development__PortMin` and `Development__PortMax` change the automatic range (inclusive).
- Standard ASP.NET Core `--urls` / `ASPNETCORE_URLS`, `HTTP_PORTS` / `HTTPS_PORTS`, named Kestrel endpoints, and the explicit `https` launch profile bypass automatic selection. Operational-only HTTP and non-Development hosting retain their existing bindings. Stop each host from its own terminal; `web:stop` is a legacy port-5263 helper, not a worktree stop command.
- Database names still use the physical checkout path, not the branch. Renames, detached HEAD and even checking out the same branch in two worktrees do not share databases. Moving a checkout changes its default name; explicitly select the old name with `DERP_DB` if you intend to keep using it. Setting the same `DERP_DB` or connection string in two worktrees deliberately shares data.
- Direct Development host launches inside a checkout now default to the same local database as mise, not the fixed connection in the checked-in base settings. To keep using a database previously selected by that base file, configure it explicitly; no data is copied or renamed. Override with `DERP_DB`, `appsettings.Development.yaml`, `ConnectionStrings__Derp`, or normal startup arguments. Set a matching `ConnectionStrings__DerpMonitoring` explicitly if using monitoring. Non-diagnostic direct CLI commands still require an explicit connection. `dev info` distinguishes the database configured for this invocation from a live host's database when host startup arguments differ.
- Browser cookies are scoped by hostname, not port; use separate browser profiles if you need simultaneous signed-in sessions across worktrees.

### PostgreSQL without Docker Compose

Run `mise run cli -- dev init` in each worktree to provision or reuse shared PostgreSQL and migrate only that worktree's database. Then run `mise run web` or `dotnet watch --project src/hosts/DERP.Host run --launch-profile http`. The application runs natively; only PostgreSQL runs in Docker. `dev init --dedicated` opts into a separate container, volume and Docker-assigned loopback port. `dev info` reports the selected dependency and endpoint; `dev list` discovers shared and worktree-owned resources. See the [Docker lifecycle guide](docker/postgres/README.md#docker-cli-workflow) for stop, cleanup and plain Docker equivalents.

### Local wrapper and test safety

These wrappers are local-only: unset a conflicting `ConnectionStrings__Derp`; use `DERP_DB` instead. The CLI wrapper rejects `--connection` overrides. Direct `dotnet` commands retain arbitrary connection support. CLI offline commands do not require Docker. For clean connection-string capture use `mise run --quiet db:connection`.

`mise run test` overrides all existing test connection variables with local disposable connections. Fixed-name fixtures receive separate module databases per run, cleaned up on exit; GUID-generating fixtures keep their existing cleanup. Hard kills can leave databases behind: inspect `db:list` and drop individual names, never sweep prefixes. Direct `dotnet test` retains the legacy defaults described above and is **not worktree-safe**. Test databases use their fixtures' schema setup, not the development migration task.

Never use `docker compose down --volumes` for worktree cleanup: it deletes **every database** in the shared volume. See [PostgreSQL lifecycle](docker/postgres/README.md).

## Design Biases

- Prefer clear domain language over abstract framework names.
- Prefer explicit PostgreSQL-backed relational models and constraints.
- Keep modules small and composable.
- Let the common platform evolve from real module needs.
- Use manufacturing ERP experience as input, but keep SaaS scenarios in mind.
