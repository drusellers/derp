# Agent Guide

This repository is a toy / learning ERP named `derp`. It exists to capture and model lessons from working with systems like Microsoft Great Plains and IQMS in a codebase that can be explored, reviewed, and improved over time.

## Project Intent

- Build an ERP-shaped system for learning, not a production ERP.
- Prefer small, understandable slices over heavyweight enterprise abstractions.
- Model real ERP concepts faithfully enough to appreciate the domain.
- Keep the architecture modular so capabilities can be composed into larger business workflows.
- Bias toward SaaS-friendly design where it makes sense, even when borrowing from manufacturing ERP patterns.

## Technical Direction

- Backend/API implementation: .NET.
- API style: strongly inspired by PostgREST / PGRest.
- Database: PostgreSQL only, targeting PostgreSQL 18 for local development/tests. Prefer explicit schema, constraints, auditable data models, and useful PostgreSQL/Npgsql capabilities over lowest-common-denominator SQL abstractions. Expect to evaluate PostgreSQL 19 property graph capabilities when they ship.
- Scripting: embed JavaScript scripting through [Jint](https://github.com/sebastienros/jint).
- Web host configuration uses YAML via `NetEscapades.Configuration.Yaml` for bootstrap only. Load order should be YAML, `DERP.Configuration` database provider, environment variables, then command-line arguments. Keep file/env configuration minimal, centered on `ConnectionStrings:Derp`.
- Web hosts should expose Kubernetes probe endpoints (`/livez`, `/readyz`, `/healthz`, plus `/health/live`, `/health/ready`, `/health`). PostgreSQL readiness should use the shared `DERP.Data.PostgresHealthCheck`.
- Logging uses Serilog with Console output and dynamic `LoggingLevelSwitch` minimum levels. Production should use Serilog's compact JSON console renderer. When writing application logs, use the static `Serilog.Log` logger consistently. `/system/logs` should expose GET current levels and POST case-insensitive `LogEventLevel` updates for known sources.
- Shared contracts belong in `DERP.Abstractions`; business modules should reference abstractions instead of implementation assemblies such as `DERP.IAM`.
- Modules should depend on common platform capabilities rather than duplicating infrastructure.
- Do not add Microsoft SQL Server/MSSQL support unless the project direction is explicitly changed again.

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

### Identity and Access Management

`DERP.IAM` owns identity implementation and data. It stores data in PostgreSQL schema `IAM`.

IAM concepts:

- `User`: the person acting in DERP.
- `Identity`: an authentication method for a user.

The initial provider is a local identity store. Keep the model open for future providers such as Microsoft Entra ID by separating users from identities.

### Customers

`DERP.Customers` owns the shared customer master in PostgreSQL schema `customers`: stable UUID, editable unique customer number (sequence-generated and zero-padded by default), name, primary contact details and active status. Sales and Receivables should reference the same CustomerId. Keep payment terms, credit policy and balances in Receivables. Retain inactive customers for history and collections; new-order workflows should check active status. Use `AddDerpCustomers` for common audit/concurrency behavior. See `src/DERP.Customers/README.md`.

### Vendors

`DERP.Vendors` owns the supplier master in schema `vendors`: stable UUID, editable unique vendor number (zero-padded sequence default), name, primary contact details and active status. Purchasing and future Payables should reference the same VendorId, never the editable number. Retain inactive vendors for history; new-order workflows should check active status. Keep payment terms, balances and payments in future Payables. Use `AddDerpVendors` for shared audit/concurrency. Normal EF saves reject deletion. See `src/DERP.Vendors/README.md`.

### Inventory

`DERP.Inventory` owns the item master in PostgreSQL schema `inventory`: stable UUID, editable unique item number (zero-padded PostgreSQL sequence default), name, optional description and nonnegative standard price (numeric(19,4)). Future order lines reference ItemId and snapshot agreed prices; standard price is not inventory cost. Keep this slice simple: no quantities, warehouses, movements or valuation yet. Use `AddDerpInventory` for shared audit/concurrency behavior. See `src/DERP.Inventory/README.md`.

### Sales

`DERP.Sales` owns basic sales order headers and lines in schema `sales`. Headers reference customer UUIDs; lines reference item UUIDs and snapshot agreed unit prices. Cross-schema FKs restrict master deletion; order deletion cascades to lines. Key-only master mappings are excluded from Sales migrations. Use `AddDerpSales` for audit/concurrency. Order workflows, active-customer eligibility checks, fulfillment and invoicing are deferred. See `src/DERP.Sales/README.md`.

### Purchasing

`DERP.Purchasing` owns basic purchase order headers and lines in schema `purchasing`. Headers reference vendor UUIDs; lines reference item UUIDs and snapshot agreed unit costs, not standard selling prices. Cross-schema FKs restrict master deletion; order deletion cascades to lines. Key-only master mappings are excluded from Purchasing migrations. Use `AddDerpPurchasing` for audit/concurrency. Active-vendor checks, approvals, receiving, Payables and GL posting are deferred. See `src/DERP.Purchasing/README.md`.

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
   - Sales owns basic order headers/lines in PostgreSQL schema `sales`; lifecycle workflows are planned.
   - Receivables Management owns invoices, credit memos, receipts and applications in schema `receivables` (planned).
   - Orders lead to invoices; posting invoices creates receivables and balanced GL journal entries. Ordinary sales orders do not themselves post to GL.
   - Preserve source documents and references across modules; see `docs/accounting-flow.md`.
3. Subscriptions
   - SaaS-oriented recurring products/services.
   - Plans, subscriptions, billing cadence, entitlements, renewals, cancellations.

Manufacturing ERP ideas are welcome, but the long-term design should also support SaaS-style businesses.

## Development Guidelines

- Keep changes small and reviewable.
- Add documentation when introducing concepts, conventions, or module boundaries.
- Prefer plain language names from the ERP/accounting domain.
- Avoid inventing generic frameworks before the domain needs them.
- Make invariants visible in code and database constraints.
- Master-data identity uses a stable UUID surrogate primary key plus an editable unique string public key (for example `customer_number`). Default public keys come from PostgreSQL sequences with zero padding; explicit values and subsequent edits are allowed. Relationships target the UUID, never the editable public key. See `docs/master-data-identity.md`.
- Prefer tests around accounting, posting, and subscription lifecycle behavior.
- When adding .NET projects, ensure they are included in `derp.slnx`.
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

The repository has bootstrap projects for `DERP.Abstractions`, `DERP.Data`, `DERP.Configuration`, `DERP.IAM`, and `DERP.Web`, plus initial `DERP.Customers`, `DERP.Vendors`, `DERP.Inventory`, `DERP.Sales`, `DERP.Purchasing` and `DERP.GL` class libraries and NUnit tests. GL owns schema `gl`, accounts, journal entries and postings; see `src/DERP.GL/README.md` for persistence guard boundaries and deferred features. Continue building the common PGRest-inspired platform capability and keep new modules dependent on abstractions/common capabilities rather than implementation assemblies.
