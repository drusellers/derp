# DERP.Inventory

Item master in PostgreSQL `inventory.items`. Quantity documents and current on-hand belong to [DERP.Stock](../../wms/DERP.Stock/README.md); valuation and fulfillment remain deferred.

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

Matches the [master-data identity convention](../../../../docs/master-data-identity.md):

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

## Packaged measurement profiles

An item can have no measurements (unknown), or packaged measurement profiles in
`inventory.item_measurement_profiles`. Each profile describes the **outer bounding
box and gross weight, including packaging**, of a specific quantity in the item's
immutable stocking UOM. For example, 12 EA in a package is not a new CASE unit or a
quantity conversion. Do not multiply a single-item box's dimensions by twelve.

```csharp
var item = new Item("Widget", stockingUnit: "EA");
var package = item.AddPackagedMeasurements(
    quantity: 12m,
    height: 120m, width: 80m, length: 200m, dimensionUnit: LengthUnit.Millimeter,
    weight: 450m, weightUnit: MassUnit.Gram);
db.Items.Add(item);
await db.SaveChangesAsync();

var volume = package.BoundingVolume; // 1,920,000
var volumeUnit = package.BoundingVolumeUnit; // CubicMillimeter
var cubicMeters = package.BoundingVolumeIn(VolumeUnit.CubicMeter); // 0.00192
var kilograms = package.WeightIn(MassUnit.Kilogram); // 0.45
```

- Scope is explicit: `ItemPresentation.Packaged`. Bare/loose presentations are not
  implemented. One profile per item/presentation/quantity; multiple quantities are
  allowed. Alternate packaging for the same quantity is deferred.
- All three dimensions and weight are required and positive. Missing measurements
  are represented by no profile, not zeroes or invented defaults. Partial profiles
  are not supported in this slice.
- Supported length units: millimeter, centimeter, meter, inch, foot. Supported mass
  units: gram, kilogram, avoirdupois ounce and pound. All three dimensions share one
  explicit length unit; weight has its own explicit mass unit.
- Measurements fit numeric(10,4), up to 999999.9999; quantity fits positive
  numeric(19,4). Domain methods reject precision/range loss instead of rounding.
- Bounding volume is derived as H × W × L in the corresponding cubic length unit;
  it is neither persisted nor independently editable. It is not material volume,
  liquid capacity, dimensional weight, or a carrier's rounded billable volume.
- `MeasurementUnits` provides dimension-specific physical conversions using decimal
  arithmetic and exact standard factors; nonterminating results have decimal
  precision. Conversion does not rewrite stored measurements or change item quantity.
- Load `Include(i => i.MeasurementProfiles)` before adding/removing profiles on an
  existing item. A unique database index also rejects competing duplicate inserts.
  Use `ChangeMeasurements(...)` to replace the complete measurement set, or
  `item.RemoveMeasurementProfile(profileId)` to clear unknown/obsolete measurements.
- Profiles have independent audit/concurrency fields. Normal EF saves prohibit
  changing a profile's item, presentation or represented quantity; remove/recreate
  to change scope. Measurements remain editable defaults, not shipment history.
  Future shipment drafts must snapshot their own actual package measurements.
- Profiles cascade when an otherwise deletable item is deleted. Raw SQL/bulk writes
  bypass domain/audit/scope guards; database checks still enforce supported scope,
  units and positive finite measurements. PostgreSQL may round excess numeric scale.

### Maintenance interfaces

- Browser: `/master-data/items/{id}/measurements`, linked from the item overview and editor. Inspect profiles, add a complete package, edit its measurements, or explicitly remove it. Readers require owning-item `ReadItem`; writes also require `MaintainItem`. Forms use antiforgery, profile versions and failed-input retention. Stocking unit and existing profile scope are never editable.
- CLI: `item measurements list|add|update|remove`; see [command syntax](../../../hosts/DERP.CLI/README.md). Add requires represented quantity and the complete measurement set; update requires the complete set and a current profile `--version`; remove requires its version. CLI is trusted local administration; writes require an actor. Profiles retain their independent audit/version fields, not an artificial item-master edit.
- The setup data loader still leaves measurement profiles untouched. No new configuration/FDD mapping, API or schema migration is introduced by these maintenance interfaces.

No GP-style UOM schedules, packaging hierarchy, automatic cartonization, freight
shopping, shipping intent or shipment/Stock operations are introduced.

## Sales boundary and deferred scope

Future Sales order lines should reference Item.Id and snapshot the agreed name/description/unit price. StandardPrice is a default selling price, not inventory cost or a live link that rewrites existing orders.

This master stores no quantities. Stock owns bin receipts/issues/adjustments/transfers; Warehouse owns facilities, bins and physical allocations. Order schedules and Planning use warehouses, while physical execution uses bins. Unit conversions, valuation, GL distributions, currencies, pricing rules, item active status and item-specific HTTP APIs remain deferred. No item deactivation workflow is implemented yet. Sales, Purchasing and Stock foreign keys restrict deletion of referenced items.

Initial deployment migrations live in `DERP.Migrations`; see [database migrations](../../../../docs/database-migrations.md) to review SQL and apply all module schemas together. Do not apply initial migrations over existing EnsureCreated tables without a baseline plan. Web startup does not apply migrations automatically. Raw SQL/bulk operations bypass domain validation and audit/concurrency interception; PostgreSQL still enforces uniqueness, format, length and nonnegative finite prices (numeric scale may round raw inputs).

## Tests

```bash
docker compose up -d postgres
dotnet test tests/DERP.Inventory.Tests
```

Integration tests **recreate** dedicated database `derp_inventory_test` on localhost:54329, user/password `derp`. Override with `DERP_INVENTORY_TEST_POSTGRES_CONNECTION_STRING`, pointing only to a disposable test database.
