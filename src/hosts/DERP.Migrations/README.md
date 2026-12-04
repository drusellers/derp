# DERP.Migrations

`LlmDbContext` owns schema `llm` (catalog providers/models/state, approved models, profiles/entries and environment defaults), with separate migration history. Migration preserves existing Configuration credentials and legacy preferences; it never downloads metadata, approves models or creates defaults. Active profiles require exactly one System One, enforced by deferred PostgreSQL constraints. See [LLM management](../../../docs/llm-management.md).

Standalone EF Core deployment project for Configuration, UI presentation metadata, IAM, Customers, Vendors, Inventory, Warehouses, Stock, GL, Sales, Purchasing, Receivables, Payables, Planning and FunctionalDesign. FunctionalDesign retains interviews and operation evidence; it does not seed answers or settings. Planning follows Purchasing and retains purchase proposals, demand/PO allocations and command evidence. Stock is applied after Inventory/Warehouses; Sales after Customers/Inventory; Purchasing after Vendors/Inventory/Warehouses/Stock/GL; Payables after Purchasing. Existing POs backfill as drafts; no historical receipts or accrual journals are fabricated.

```bash
# Generate review SQL without database access:
dotnet run --project src/hosts/DERP.Migrations -- script

# Explicit target required; no automatic reset/drop:
export ConnectionStrings__Derp='Host=localhost;Port=54329;Database=derp_review;Username=derp;Password=derp'
dotnet run --project src/hosts/DERP.Migrations -- update
```

`UiDbContext` owns `ui.screen_layouts`, `ui.widget_placements` and `ui.role_layout_overrides`, with separate history and no seeded layouts. Parent/placement revision triggers support cross-host metadata-cache invalidation; Down refuses to drop populated layout storage. Work as overrides assign existing shared layouts through audited, same-screen foreign keys; they introduce no business permissions/policies or private personal assignments. Their migration preserves Phase 4 records and refuses downgrade while override records remain. See [composable UI](../../../docs/composable-ui.md).

See [database migrations](../../../docs/database-migrations.md) for SQL inspection, EF commands, migration history, existing-database cautions and tests.

Workspace navigation adds `ui.workspace_navigation`, a singleton JSONB presentation aggregate with audit/revision triggers and bounded payload. It seeds no rows, preserves existing screen layouts, and refuses populated downgrade. See [workspace navigation](../../../docs/workspace-navigation.md).
