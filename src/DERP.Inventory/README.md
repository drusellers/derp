# DERP.Inventory

Item master in PostgreSQL `inventory.items`. Quantity documents and current on-hand belong to [DERP.Stock](../DERP.Stock/README.md); valuation and fulfillment remain deferred.

| Column | Model | Meaning |
| --- | --- | --- |
| id | Id | UUID surrogate primary key; future order lines reference this |
| item_number | Number | Editable unique public identifier, up to 50 characters |
| name | Name | Required name, up to 200 characters |
| description | Description | Optional text |
| standard_price | StandardPrice | Nonnegative numeric(19,4), defaults to zero in the model |
| stocking_unit | StockingUnit | Immutable stocking unit code, up to 10 characters; defaults to EA |

Common DERP audit fields and optimistic-concurrency Version are included.

## Identity

Matches the [master-data identity convention](../../docs/master-data-identity.md):

- Without a supplied number, PostgreSQL sequence `inventory.item_number_seq` assigns `000001`, `000002`, etc. on insertion.
- Six digits is a minimum width: larger values are not truncated.
- Explicit numbers bypass generation; ChangeNumber edits the public identifier without changing the UUID.
- Numbers are trimmed and uppercased, beginning with an ASCII letter/digit and allowing ASCII letters, digits, dots, underscores and hyphens.
- Sequences can have gaps. Manual numeric values can collide with future sequence values; uniqueness rejects collisions rather than overwriting items. Manual values do not advance the sequence.
- Renumbering releases the old value; alias history is not implemented.

## Usage

```csharp
services.AddDerpInventory(options => options.ConnectionString = connectionString);

// Resolve InventoryDbContext within a scope.
var item = new Item("Widget", 12.3456m, "A basic widget");
// Or: new Item("WIDGET-001", "Widget", 12.3456m, "A basic widget");
db.Items.Add(item);
await db.SaveChangesAsync(); // populates Number when omitted

item.ChangeNumber("WIDGET-001");
item.ChangeStandardPrice(15m);
item.Rename("Updated widget");
item.ChangeDescription(null);
await db.SaveChangesAsync();
```

Use AddDerpInventory for common auditing and version updates. In the domain, excess price precision/range is rejected rather than silently rounded. Names/descriptions are trimmed; blank descriptions become null.

## Stocking units

Pass `stockingUnit: "KG"` (or `EA`, `FT`, etc.) when creating an item. Codes are trimmed, uppercased and restricted to ASCII letters/digits/dots/underscores/hyphens, starting with a letter/digit. There is no unit master or conversion table. Stock quantities are always expressed in this unit; fractional EA quantities are allowed.

Choose the unit at creation. There is no unit-change method, normal EF saves reject changes, and deployment migrations install a PostgreSQL trigger preventing changes even through SQL. This avoids silently reinterpreting old quantities. The StockingUnit migration backfills existing items to **EA**; review legacy item semantics before using stock operations. Non-EA legacy data needs an explicit migration plan, not a unit PATCH. EnsureCreated tests do not install custom triggers.

## Sales boundary and deferred scope

Future Sales order lines should reference Item.Id and snapshot the agreed name/description/unit price. StandardPrice is a default selling price, not inventory cost or a live link that rewrites existing orders.

This master stores no quantities. Stock owns receipts/issues/adjustments/transfers; Locations owns flat location identities. Warehouses/hierarchies, unit conversions, reservations, valuation, GL distributions, currencies, pricing rules, active status and item-specific HTTP APIs remain deferred. No item deactivation workflow is implemented yet. Sales, Purchasing and Stock foreign keys restrict deletion of referenced items.

Initial deployment migrations live in `DERP.Migrations`; see [database migrations](../../docs/database-migrations.md) to review SQL and apply all module schemas together. Do not apply initial migrations over existing EnsureCreated tables without a baseline plan. Web startup does not apply migrations automatically. Raw SQL/bulk operations bypass domain validation and audit/concurrency interception; PostgreSQL still enforces uniqueness, format, length and nonnegative finite prices (numeric scale may round raw inputs).

## Tests

```bash
docker compose up -d postgres
dotnet test tests/DERP.Inventory.Tests
```

Integration tests **recreate** dedicated database `derp_inventory_test` on localhost:54329, user/password `derp`. Override with `DERP_INVENTORY_TEST_POSTGRES_CONNECTION_STRING`, pointing only to a disposable test database.
