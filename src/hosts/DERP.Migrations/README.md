# DERP.Migrations

`LlmDbContext` owns schema `llm` (catalog providers/models/state, approved models, profiles/entries and environment defaults), with separate migration history. Migration preserves existing Configuration credentials and legacy preferences; it never downloads metadata, approves models or creates defaults. Active profiles require exactly one System One, enforced by deferred PostgreSQL constraints. See [LLM management](../../../docs/llm-management.md).

Standalone EF Core deployment project for Configuration, IAM, Customers, Vendors, Inventory, Warehouses, Stock, GL, Sales, Purchasing, Receivables, Payables, Planning and FunctionalDesign. FunctionalDesign retains interviews and operation evidence; it does not seed answers or settings. Planning follows Purchasing and retains purchase proposals, demand/PO allocations and command evidence. Stock is applied after Inventory/Warehouses; Sales after Customers/Inventory; Purchasing after Vendors/Inventory/Warehouses/Stock/GL; Payables after Purchasing. Existing POs backfill as drafts; no historical receipts or accrual journals are fabricated.

```bash
# Generate review SQL without database access:
dotnet run --project src/hosts/DERP.Migrations -- script

# Explicit target required; no automatic reset/drop:
export ConnectionStrings__Derp='Host=localhost;Port=54329;Database=derp_review;Username=derp;Password=derp'
dotnet run --project src/hosts/DERP.Migrations -- update
```

See [database migrations](../../../docs/database-migrations.md) for SQL inspection, EF commands, migration history, existing-database cautions and tests.
