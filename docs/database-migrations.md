# PostgreSQL migrations

For read-only migration inspection and monitoring role setup, see [Database Administration](database-administration.md).

## Event Management

`EventDbContext` owns schema `events` and its separate migration history; it runs immediately after System bootstrap. `EventFoundation` creates immutable CloudEvents/reference history, code-owned subscription identities, leased deliveries, retained attempts/operator receipts and a monotonic registry manifest fence. Partial queue/expired-lease indexes support native PostgreSQL dispatch. SQL triggers protect identities, completed deliveries and closed attempts; Down refuses to discard retained events or operator history. No business facts or subscriptions are seeded by migrations, and runtime hosts never create tables.

Publication accepts only the caller's active PostgreSQL transaction. Envelopes, reference indexing and fan-out commit/roll back with the business fact. Pause preserves future fan-out. Replays compare the immutable envelope/reference set and do not backfill later subscriptions. Registry initialization occurs under a short transaction lock; changed definitions require a deliberate code manifest-version bump, cannot re-enable paused subscriptions or reuse keys, and incompatible old hosts fail closed. Registry row locks detect stale SERIALIZABLE snapshots across deployment.

Planning `StockActivityNotices` adds retained scope notices and refresh snapshot markers without rewriting existing proposal evidence. Its triggers preserve notice identity and monotonic first observation; Down refuses to discard retained notice/snapshot evidence. The immutable `published_transaction` xid8 records the original publishing transaction for PostgreSQL snapshot-based advisory observation; it is not a commit-order/FIFO promise. Real production multi-tenant identity/RLS and retention deletion remain out of scope.

## Warehouse fresh-database baseline

The Warehouse refactor is a breaking pre-production baseline, not an upgrade path. Use a **new, explicitly named database**. The runner and combined script reject the old `locations` schema; neither converts, drops nor resets it. Individual context scripts also require a fresh target. Do not apply this rewritten migration history over a populated database.

Warehouse owns `warehouse.warehouses` and `warehouse.bins`. Warehouses are created with a required DEFAULT bin in one transaction. A deferred composite FK validates default-bin ownership; deferred checks require that bin to be active. Stock references bins; Sales/Purchasing schedules and Planning reference warehouses. Warehouse migrations precede Stock and commercial consumers. Custom retention triggers remain in the rewritten migration chain. Runtime startup does not apply migrations.

Offline review: `dotnet run --project src/hosts/DERP.Migrations -- script /tmp/derp-warehouse-sql`. Integration verification uses uniquely named disposable databases only. No existing database reset is authorized by this baseline.

## Onboarding schema

`OnboardingDbContext` runs after FunctionalDesign and owns schema `onboarding` with its own migration history. Initial migration creates onboarding/items/entries/attachments/dependencies/operation receipts and the local company binding. Composite FKs and immutable-history/snapshot triggers are deployment protections, not runtime startup tasks. The first authorized onboarding start establishes the explicitly configured company binding; migrations never invent a company or seed setup. Down refuses to discard retained onboarding. See [onboarding](onboarding.md).


## WarehouseFacility addresses and simulated freight

`WarehousePostalAddress` adds nullable `warehouse.warehouses.address` JSONB; legacy warehouses remain addressless.
`SalesOrderFreight` adds immutable `sales.sales_order_freight_calculations` and nullable current receipt references
on orders, with restrictive same-order FKs, precision/date checks and SQL UPDATE/DELETE/TRUNCATE retention.
Deferred checks require the current freight amount/destination to match the order. Existing orders are unchanged.
Apply Warehouses before Sales (existing runner order). Downgrade Sales before removing origin addresses;
only test downgrades on disposable data. Neither migration seeds addresses, defaults, quotes or carrier services.

Initial EF Core migrations and snapshots for all implemented persistent modules live in `src/hosts/DERP.Migrations/Migrations/`. The standalone runner does not boot the web host or its database-backed configuration provider.

| Context | Module schema | Business tables |
| --- | --- | --- |
| SystemDbContext | system | none (database extensions and migration history only) |
| ConfigurationDbContext | configuration | configuration_entries |
| UiDbContext | ui | screen_layouts, widget_placements, role_layout_overrides (technical presentation metadata) |
| LlmDbContext | llm | catalog_providers, catalog_models, catalog_state, approved_models, profiles, profile_entries, environment_defaults |
| IamDbContext | IAM | users, identities |
| CustomersDbContext | customers | customers, ship_tos, bill_tos |
| VendorsDbContext | vendors | vendors |
| EdiDbContext | edi | partners (customer/vendor-linked profiles and unlinked legacy imports) |
| InventoryDbContext | inventory | items, item_measurement_profiles |
| WarehouseDbContext | warehouse | warehouses, bins |
| StockDbContext | stock | movements |
| GlDbContext | gl | accounts, journal_entries, postings, accounting_periods, period_operations |
| SalesDbContext | sales | sales_orders, sales_order_lines, sales_order_tax_calculations, sales_orders_tax, order_operations, line_schedules, shipments, shipment_lines |
| PurchasingDbContext | purchasing | purchase_orders, purchase_order_lines, purchase_receipts, purchase_receipt_lines, purchase_operations, line_schedules, supplier_items |
| ReceivablesDbContext | receivables | invoices, invoice_lines, invoice_taxes, receipts, receipt_applications |
| PayablesDbContext | payables | invoices, invoice_lines, payments, payment_applications, operations |
| PlanningDbContext | planning | purchase_proposals, proposal_allocations, proposal_operations, proposal_scopes |
| FunctionalDesignDbContext | functional_design | sessions, operations |

The System context runs first and enables `vector` before `pg_search`; these are database-wide prerequisites. Each schema has its own `__EFMigrationsHistory` table. The runner uses one migrations assembly with separate migrations/snapshots per context, and applies modules in the order above. DERP.Data, DERP.Abstractions and the Accounting integration assembly do not own tables. Receivables references Customers, Sales orders/lines, Inventory items and GL journals; apply it after those modules. Sales references Customers, Inventory, Warehouses and Stock; Purchasing references Vendors, Inventory, Warehouses, Stock movements and GL journals through cross-schema foreign keys. Payables references Vendors, Purchasing orders/lines/receipt lines, Inventory items and GL journals; apply it after Purchasing. The receiving migration leaves legacy POs as drafts, never silently accepted. Stock references Inventory items and Warehouses; apply both master modules before Stock. Apply the master modules before their consumers.

## Accounting periods

GL `AccountingPeriods` adds immutable monthly calendar identities and retained operation receipts.
SQL checks enforce calendar dates, unique year/month and valid transitions in receipts.
At DateOnly extrema, the date checks also permit Npgsql's default infinity representation
of 0001-01-01 and 9999-12-31, only for the corresponding boundary months.
It seeds no year and performs no historical journal backfill. Create each needed year explicitly
through `/finance/periods` or `gl period create-year` before new posting. Existing journals remain unchanged
and readable. This development slice can be reviewed on a fresh disposable database; do not reset
unrelated databases. Normal GL SaveChanges enforces posting eligibility/calendar/history retention;
raw SQL and bulk changes are outside this supported application boundary.

## Order cash origin

The additive Receivables and Payables `CashOrderOrigin` migrations add nullable, indexed
`source_order_id` references on receipts/payments, restrictive FKs to their owning process order,
and triggers rejecting later origin changes (including null-to-value changes). Existing rows
remain null; no reference-text backfill, funding assignment or journal is created.
Apply these migrations before deploying the inline order workspace. Origin is provenance,
not order funding; the existing assignment/application tables and posting rules are unchanged.
Fresh-schema/idempotent-SQL tests and a pre-origin cash upgrade test cover this addition.

## Vendor invoice charges

Payables `VendorInvoiceCharges` adds nonnegative numeric(19,2) freight_amount and tax_amount
to invoices, defaulting existing documents to zero without changing totals or evidence.
Apply before deploying the updated host. Normal Payables guards retain posted/cancelled charges.
Down refuses to discard any nonzero charge rather than silently breaking retained invoice totals.
No settings/accounts, tax rates, freight estimates or journals are seeded by this migration.

## pg_search bootstrap

Local PostgreSQL 18 now uses the Debian-based image in `docker/postgres/Dockerfile`, with pg_search 0.26.2, pgvector 0.8.2 and pg_search preloaded. The approved development-bootstrap transition discards the old Alpine volume; see [the destructive reset instructions](../docker/postgres/README.md). Do not reuse an Alpine data directory with the new image.

The System `BootstrapExtensions` migration runs before Configuration/IAM/Customers and owns extension enablement, with its own `system.__EFMigrationsHistory`. Applying it requires extension-creation privileges and installed/preloaded server binaries. It cannot install binaries or restart PostgreSQL. Its Down deliberately retains extensions; remove them manually only after auditing every consumer. Runtime hosts never enable extensions automatically.

Customers `CustomerSearch` creates a `USING paradedb` index over id, customer_number, name, contact_name, email, phone and is_active. The model uses the official provider's index builder and simple case-insensitive text tokenizers. Down removes only this index, not customer data or shared extensions. The unique number index is unchanged. Applying the Customers migration alone requires System bootstrap first. New isolated EnsureCreated-style tests bootstrap System, then create the module tables/indexes explicitly.

`ModuleContexts` registers the same official EF provider as runtime data services. Module base contexts remove the provider's automatic pg_search extension annotation; only System tracks the shared extensions. Future search-enabled modules should reuse this convention rather than creating/dropping extensions themselves.

## Review SQL without changing a database

From the repository root:

```bash
dotnet tool restore
dotnet run --project src/hosts/DERP.Migrations -- script
```

This does not connect to PostgreSQL. It writes idempotent SQL to:

- `artifacts/migrations/all.sql`: System plus all fourteen business/platform module contexts, in application order.
- `artifacts/migrations/<ContextName>.sql`: individual module scripts.

Generated SQL is ignored by git; migrations and snapshots are checked-in source. Optional output directory:

```bash
dotnet run --project src/hosts/DERP.Migrations -- script /tmp/derp-sql
```

## Apply when ready

For the shared local Compose instance, prefer mise's worktree-aware tasks:

```bash
mise run db:migrate                  # stable database per checkout path
mise run db:migrate derp_review      # explicit name (or set DERP_DB)
mise run db:connection derp_review
DERP_DB=derp_review mise run web
```

`db:update` aliases `db:migrate`. Both start/wait for PostgreSQL, create if missing, and invoke this same runner with an explicit local connection. Re-running applies only pending migrations; avoid concurrent migrations against the same database. Conflicting `ConnectionStrings__Derp` settings are rejected by local wrappers. Use the direct commands below for arbitrary targets.

`mise run db:reset derp_review --yes` deliberately drops/recreates/migrates only that local database. Never reset valuable data or apply migrations to the EnsureCreated fixture databases; `mise run test` provides separate disposable databases and lets fixtures initialize them. Neither web nor CLI tasks implicitly migrate. See the [local workflow](../README.md#disposable-databases-and-worktrees).

**Use a new database, not a database created by the existing EnsureCreated tests.** For a local review database:

```bash
docker compose up -d postgres
export ConnectionStrings__Derp='Host=localhost;Port=54329;Database=derp_review;Username=derp;Password=derp'
dotnet run --project src/hosts/DERP.Migrations -- update
```

The runner requires this explicit environment variable and prints the host/database target. It can create a missing database if the login has permission (the Compose login does). It does not reset/drop existing databases. Running again applies only pending migrations.

The same environment variable selects the database when running DERP.Web. Its YAML currently defaults to `derp_test`, which is used by destructive tests; use the explicit review connection instead:

```bash
dotnet run --project src/hosts/DERP.Host
```

Alternatively, create the database yourself and apply the reviewed SQL with a PostgreSQL client. For the Compose instance:

```bash
# Only if the database does not already exist:
docker compose exec -T postgres createdb -U derp derp_review
docker compose exec -T postgres psql -U derp -d derp_review -v ON_ERROR_STOP=1 \
  < artifacts/migrations/all.sql
```

Module migrations are independently transactional, not one transaction across the whole application. Failure stops later modules; fix the problem and rerun. Do not apply migrations concurrently. Do not mix changes made manually in a SQL client with schema evolution unless they are reflected in a subsequent EF migration.

## Inspect tables

Connect your SQL client to localhost:54329, database `derp_review`, user/password `derp`/`derp`. For psql:

```bash
docker compose exec postgres psql -U derp -d derp_review
```

Useful psql commands:

```text
\dn
\dt *.*
\d customers.customers
\d vendors.vendors
\d inventory.items
\d warehouse.warehouses
\d stock.movements
\d sales.sales_orders
\d sales.sales_order_lines
\d purchasing.purchase_orders
\d purchasing.purchase_order_lines
\d gl.journal_entries
\d gl.postings
\ds customers.*
\ds vendors.*
\ds inventory.*
```

IAM's uppercase schema requires quotes in SQL, for example `SELECT * FROM "IAM".users;`.

## Configurable freight carriers

`ConfigurableFreightCarriers` adds nullable carrier ID/name snapshots and makes freight transit/arrival
nullable as a pair for First Class (no promised delivery date). It does not update old receipts or orders;
SQL retention and current-quote protections remain. Downgrade refuses new carrier/no-promise evidence
rather than erase snapshots or fabricate dates. Run `mise run init` before using the updated web model.
See [carrier configuration](freight-carriers.md).

## Standalone expense bills

`20261115231249_StandaloneExpenseBills` adds invoice kind (historical receipt-matched rows default
to 0), makes the source PO nullable only for expense bills, and creates `payables.expense_invoice_lines`
with retained GL-account references. It does not rewrite receipt matching, accounting totals or historical
operation evidence. Apply with the shared runner before using the new vendor-bill interfaces. No
application host migrates automatically. Down refuses to remove retained standalone bills or lines,
rather than dropping accounting history or manufacturing source-order UUIDs. See [vendor bills](vendor-bills.md).

## Add the next migration

The repository-local dotnet-ef tool is pinned to 10.0.10, matching EF Core. Always target the migrations project and specify the module context and folder:

```bash
dotnet ef migrations add AddCustomerAddresses \
  --project src/hosts/DERP.Migrations \
  --startup-project src/hosts/DERP.Migrations \
  --context CustomersDbContext \
  --output-dir Migrations/Customers
```

Review both Up and Down, regenerate SQL, and run tests. Design-time factories discover models without a database connection or the web host. For direct `dotnet ef database update`, set ConnectionStrings__Derp first; the explicit-target guard belongs to the standalone runner, not the EF CLI.

The business contexts do not automatically discover the deployment migrations assembly at runtime. Use this runner; if another host performs migrations, configure both the migrations assembly and schema-specific history table consistently with ModuleContexts. Do not call Migrate on a normally registered module context expecting it to find these migrations.

## Stock migration notes

The Inventory StockingUnit migration adds `stocking_unit` with EA backfill for existing items, a code check and a trigger preventing later unit changes. Review legacy units before adopting quantity tracking; non-EA legacy items require an explicit migration plan. InitialStock creates cross-schema item/warehouse FKs and a trigger rejecting movement UPDATE/DELETE/TRUNCATE. These triggers are migration SQL, not EnsureCreated model conventions. Down migrations remove the triggers/functions as well as their tables/columns; do not roll back a ledger with valuable data.

## Item measurement profiles

Inventory's ItemMeasurementProfiles migration adds packaged physical measurement
profiles with item FKs, unique item/presentation/quantity scope, explicit physical
units and positive finite measurements. Existing items receive **no profiles**:
unknown measurements are not backfilled with zeroes or fabricated packaging.
Bounding volume is derived in the domain, not stored. Down drops profiles and their
measurements but leaves items unchanged.

## Fulfillment and planning migrations

SalesFulfillment adds SO line schedules and immutable shipment headers/lines linked to Stock movements. PurchasingSchedules adds delivery schedules and supplier-item lead times. Neither fabricates legacy dates, warehouses or shipments. Sales must follow Warehouses/Stock, as the runner already does. Shipment retention triggers are installed by migrations, not EnsureCreated. Down removes shipment tables and the retention function; only exercise rollback on disposable/test data. Planning's PurchaseProposals migration now owns schema `planning`, applied after Purchasing: recommendations, immutable allocations/operation evidence and item/warehouse concurrency fences. No legacy proposals are fabricated. Retention triggers protect history, links and original recommendation evidence. Down removes these tables and triggers; use only with disposable data. See [purchase proposals](purchase-proposals.md).

## Sales tax, shipping and customer addresses

CustomerAddresses creates `customers.ship_tos` / `bill_tos`. SalesOrderTaxAndShipping follows it with customer-owned composite FKs, snapshotted addresses, order totals, tax calculation batches and `sales_orders_tax` provenance. InvoiceTaxAndShipping adds invoice charge totals, address snapshots and immutable source-tax allocations. Monetary fields are numeric(19,2); rates numeric(12,8). Existing order subtotals are derived from rounded lines; existing invoice subtotals retain their totals. Tax/freight start at zero, and no addresses or historical tax determinations are invented. Deferred constraints enforce header/detail sums and charge allocation limits. Downgrade dependent Receivables changes before Sales, and Sales before customer addresses. See [sales tax and shipping](sales-tax-and-shipping.md).

## Functional design interviews

FunctionalDesign creates schema `functional_design`, applied after the existing module contexts. Sessions retain immutable definition Markdown/hash/version/scope and current answer snapshots; append-only operations retain decisions and applied plan evidence. Application shares a SERIALIZABLE transaction with the existing configuration context. SQL triggers retain interviews/history and prohibit silent identity/definition/scope changes. No questionnaire answers, business data or configuration are auto-seeded by migrations. See [functional design](functional-design.md).

## Payment terms and credit defaults

PaymentTerms runs before billing modules and installs the single built-in PREPAY definition. ReceivablesTermsAndCredit/PayablesTermsAndCredit add financial settings, retained order terms/funding, invoice term snapshots and due-date override flags. They backfill counterparties with PREPAY / zero credit and install module-owned default-setting triggers for future master inserts. They do not invent payments or historical invoice terms/dates. Retention guards prohibit changing/deleting/truncating shared terms, order terms and funding assignments. Downgrade dependent AR/AP changes before PaymentTerms. See [payment terms and credit](payment-terms-and-credit.md).

## Existing databases and tests

These are **initial** migrations reflecting the current model, not upgrades from old EnsureCreated schemas. In particular, Customers starts with customer_number and its sequence; it does not rename an older number column. Existing tables with no migration history will conflict with the initial CREATE TABLE operations. Back up any valuable data and plan a deliberate baseline/data migration; do not fake history entries or drop tables to force this through.

Existing module tests still use isolated EnsureCreated databases. Migration integration tests create uniquely named disposable databases, apply System and all fifteen module contexts twice, and remove only those generated databases. They cover both EF application and idempotent SQL, and verify that model snapshots are current:

```bash
dotnet test tests/DERP.Migrations.Tests
dotnet test
```

Set `DERP_MIGRATIONS_TEST_POSTGRES_CONNECTION_STRING` to override the test PostgreSQL host/login. Its database component is ignored: migration tests create their own unique database names. The login needs CREATE/DROP DATABASE permission.


## Vendor EDI enrollment

EdiDbContext owns schema `edi` and runs after Vendors. `EdiVendorPartners` adds audited/versioned partner profiles, owned envelope fields and allowlist, Vendor/Unlinked role checks, a restrictive vendor FK and unique code/non-null vendor indexes. No profiles are seeded or files imported. Apply explicitly before deploying the new web setup. `/edi/partners/import` separately previews/confirms the legacy local catalog; it never changes source files. Down removes enrollment data: back up the company database first. No purchasing/order tables or control-number sequences change.
