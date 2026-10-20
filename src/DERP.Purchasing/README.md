# DERP.Purchasing

Basic purchase-order persistence in PostgreSQL schema `purchasing`:

- `purchase_orders`: UUID, sequence-generated zero-padded unique order number, vendor UUID and order date.
- `purchase_order_lines`: UUID, order UUID, positive line number, inventory item UUID, positive quantity and nonnegative agreed unit cost.
- Quantity and cost use `numeric(19,4)`; domain methods reject excess precision/range rather than silently rounding.
- Shared audit columns and optimistic-concurrency tokens are enabled through `AddDerpPurchasing`.

Real database FKs target `vendors.vendors(id)` and `inventory.items(id)`, never editable master numbers. Key-only master mappings are excluded from Purchasing migrations; Purchasing does not own master tables or reference their implementation assemblies. Apply Vendors and Inventory first; the standalone migration runner already does this.

Referenced vendors/items cannot be deleted. Deleting a purchase order cascades to its lines; this initial slice has no issued/posted lifecycle or document-retention guard.

## Usage

```csharp
services.AddDerpPurchasing(options => options.ConnectionString = connectionString);

// Resolve PurchasingDbContext in a DI scope.
var order = new PurchaseOrder(vendorId, new DateOnly(2026, 10, 20));
order.AddLine(itemId, quantity: 3.5m, unitCost: 7.25m);
db.PurchaseOrders.Add(order);
await db.SaveChangesAsync(); // assigns order.Number
```

The independent `purchasing.purchase_order_number_seq` starts at 1: `000001`, `000002`, etc. Six digits is a minimum width. Sequence gaps are allowed. Header/line UUIDs are assigned in the domain.

Unit cost is an explicit agreed purchase-cost snapshot, not the item's standard selling price or an inventory valuation. Master renumbering/price changes do not rewrite orders. No totals or currency/rounding policy are introduced.

Load the complete `Lines` collection before adding lines to an existing order. Concurrent additions of the same line number fail the unique constraint and require reload/retry. Shared audit/version interception applies to normal EF saves; raw SQL/bulk operations bypass it and PostgreSQL may round excess numeric scale.

## Boundaries

This is persistence, not a purchasing workflow or HTTP API. Empty orders are allowed. A future new-order workflow must check vendor active status; FKs only check existence, so inactive vendors remain referenceable for history/imports.

Approvals, status transitions, receiving, stock movements, vendor invoices, Payables, taxes/discounts, currency conversion and GL posting are deferred. A purchase order by itself does not post to GL.

## Future workflow and visualization

Follow [the decision-graph design guide](../../docs/decision-graphs.md) when implementing the PO lifecycle. Use clear intent-level verbs, typed versioned decision definitions shared by execution and graph export, side-effect-free previews, atomic command receipts/evidence, and retained document lineage. Keep PO lifecycle separate from receiving, billing and settlement progress. Reuse the Sales pattern—not Sales rules, statuses or receipt tables. The guide includes illustrative purchasing verbs/policies and a checklist; none of those future purchasing workflows are implemented here.

Deployment migration/snapshot: `src/DERP.Migrations/Migrations/Purchasing/`. See [database migrations](../../docs/database-migrations.md).

```bash
dotnet test tests/DERP.Purchasing.Tests
dotnet test tests/DERP.Migrations.Tests
```

Unit/model tests cover construction, numeric validation and shared conventions. Cross-module migration tests cover EF application and idempotent SQL, stable references/cost snapshots, FK restrictions, constraints and cascading deletion in uniquely named disposable databases.
