# DERP.Warehouse

Warehouse facilities and bins in PostgreSQL schema `warehouse`. Replaces DERP.Locations as a breaking pre-production refactor; no compatibility aliases.

## Current foundation

- `WarehouseFacility`: stable UUID, globally unique normalized code (zero-padded sequence default), name, active flag, optional complete postal address and required default bin.
- `Bin`: stable UUID, immutable warehouse membership, warehouse-scoped unique normalized code, name and active flag.
- Creating a facility constructs its DEFAULT bin. Save the complete aggregate atomically; do not overwrite the facility UUID afterward.
- Change the default only to an active owned bin. Select a replacement before deactivating the current default. Deactivating the facility does not move stock.
- `AddDerpWarehouse` registers audited/concurrency-aware persistence and `WarehouseOperations`. Bin maintenance requires a resource-aware `IOperationAuthorizer` and expected versions.
- Normal EF saves reject deletion and bin reparenting. Deployed migrations additionally enforce default ownership/active status and immutable bin membership.
- Stock owns immutable quantities by bin; sales/purchasing schedules and Planning use warehouse identities. Neither bin nor warehouse has a mutable stock balance.
- Postal origin belongs to the warehouse, not its bins. Addresses are normalized but not carrier-verified.
- Immutable allocation grants/events/command receipts are implemented. OrderToCash coordinates manual Allocate, Release, Ship allocations and Allocate & ship; Stock protects outstanding grants on every supported withdrawal. Allocation does not move stock.
- Warehouse Web pages provide bin/default maintenance, stock/allocation inquiry, sales-order allocation/shipping/release and direct split-bin PO receiving. A receipt keeps one commercial extension/accrual line per PO line, with multiple physical bin links.
- CLI/API/Web share owner operations; DataLoader supports nested bins/default selection without duplicate DEFAULT creation. Warehouse setup FDD v1 checks active owned defaults and records fixed policies without changing master records. See [warehouse management](../../../../docs/warehouse-management.md) for routes, commands and invariants; full verification remains tracked in `plans/warehouse-management.md`.

## Example

```csharp
services.AddDerpWarehouse(o => o.ConnectionString = connectionString);
var facility = new WarehouseFacility("MAIN", "Main warehouse");
var bin = facility.AddBin("A-01", "Aisle one");
db.Warehouses.Add(facility);
await db.SaveChangesAsync(); // facility and both bins, one transaction
facility.ChangeDefaultBin(bin); // does not move stock
await db.SaveChangesAsync();
```

Use the fresh-database migration baseline in `DERP.Migrations`; do not apply it over a populated legacy database. No automatic reset or conversion is supported. See `docs/database-migrations.md`.

## Tests

`dotnet test tests/DERP.Warehouse.Tests --filter 'FullyQualifiedName!~Postgres'` runs model/domain tests without a database. PostgreSQL fixtures create/drop uniquely named disposable databases only; an optional `DERP_WAREHOUSE_TEST_POSTGRES_CONNECTION_STRING` selects host/login, never the database to drop.
