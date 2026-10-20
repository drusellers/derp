# DERP.Sales

Basic sales-order persistence in PostgreSQL schema `sales`:

- `sales_orders`: UUID, sequence-generated zero-padded unique order number, customer UUID and order date.
- `sales_order_lines`: UUID, order UUID, positive line number, inventory item UUID, positive quantity and nonnegative agreed unit price.
- Quantity and price use `numeric(19,4)`; domain methods reject excess precision/range instead of silently rounding.
- Both tables use shared audit columns and optimistic concurrency through `AddDerpSales`.

Real database foreign keys target `customers.customers(id)` and `inventory.items(id)`, never editable master numbers. Key-only reference mappings are excluded from Sales migrations; Sales does not own or modify master data. Apply Customers and Inventory migrations first (the standalone runner already does this). Referenced masters cannot be deleted. Deleting an order cascades to its lines.

```csharp
services.AddDerpSales(options => options.ConnectionString = connectionString);

var order = new SalesOrder(customerId, new DateOnly(2026, 10, 20));
order.AddLine(itemId, quantity: 2.5m, unitPrice: 12.3456m);
db.SalesOrders.Add(order);
await db.SaveChangesAsync(); // assigns order.Number
```

Prices are explicit snapshots: changing an item's standard price does not change existing lines. Load the complete Lines collection before adding lines to an existing order; numbering is unique within each order. Concurrent additions of the same line number fail the database unique constraint and require reload/retry.

This is persistence, not an order workflow/API. Empty orders are allowed. Active-customer eligibility must be checked by a future new-order workflow; a foreign key checks existence, not active status. No status transitions, fulfillment, discounts, taxes, currency conversion, totals/rounding policy, invoices, stock movements or GL posting are implemented. Raw SQL bypasses application auditing/concurrency and PostgreSQL may round excess numeric scale.

Deployment migration/snapshot: `src/DERP.Migrations/Migrations/Sales/`. Unit/model tests: `tests/DERP.Sales.Tests/`. Cross-module PostgreSQL tests in `tests/DERP.Migrations.Tests/` exercise both EF migrations and idempotent SQL in disposable databases.
