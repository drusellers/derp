# DERP.Locations

Locations now own nullable `address` JSONB using `LocationAddressData`: addressee/name, line1,
optional line2, city, region, postalCode and two-letter countryCode. `SetAddress` normalizes complete
single-line fields; null explicitly clears. Legacy/inventory-only locations need no address.
Simulated outbound freight requires an active addressed location and snapshots it on the order.
Web edit preserves concurrency/auditing; CLI accepts `--address-json` (object or null).
DataLoader omission preserves the address; explicit null clears it. No carrier verification is claimed.

Flat inventory location master in PostgreSQL `locations.locations`. A location names a place where stock is held; [DERP.Stock](../../supply-chain/DERP.Stock/README.md) owns quantities and movements. Locations does not own valuation.

| Column | Model | Meaning |
| --- | --- | --- |
| id | Id | Stable UUID; future stock records reference this, not the code |
| location_code | Code | Editable unique public key, up to 50 characters |
| name | Name | Required display name, up to 200 characters; not unique |
| is_active | IsActive | Defaults to true; inactive locations remain queryable |

Includes shared audit fields and optimistic-concurrency Version.

## Usage

```csharp
services.AddDerpLocations(options => options.ConnectionString = connectionString);

// Resolve LocationsDbContext within a scope.
var location = new Location(" main ", " Main stockroom ");
db.Locations.Add(location);
await db.SaveChangesAsync(); // Code = MAIN

location.ChangeCode("STOCK-01"); // UUID stays the same
location.Rename("Primary stockroom");
location.Deactivate();
await db.SaveChangesAsync();

location.Activate();
await db.SaveChangesAsync();
```

Codes are trimmed and uppercased: ASCII letters/digits, dots, underscores and hyphens, starting with a letter/digit. Names are trimmed. Blank/overlength required fields are rejected before mutation.

Following the [master-data identity convention](../../../docs/master-data-identity.md), `new Location("Main stockroom")` leaves the code empty until PostgreSQL assigns a zero-padded sequence value (`000001`). Explicit codes bypass the sequence; padding never truncates larger values. Sequences can have gaps. Manual numeric codes can collide with generated codes; uniqueness rejects collisions. Manual codes do not advance the sequence. Changing a code releases the old value; no alias history is retained. Inactive locations still reserve their codes.

## Boundaries

- Use AddDerpLocations for shared audit/concurrency behavior.
- Normal EF saves reject deletion; deactivate instead to preserve future history.
- Raw SQL/bulk writes bypass domain validation, deletion protection and audit/concurrency interception. PostgreSQL still enforces required fields, lengths, code format and uniqueness.
- Deactivation neither moves stock nor changes historical records. Stock blocks incoming quantities into inactive locations but permits draining them through issues, outgoing transfers and negative adjustments. Stock foreign keys also restrict deletion of referenced locations.
- No hierarchy, warehouses/bins, addresses, item-location assignments, reservations, valuation, GL posting or HTTP endpoints. Stock owns quantities/receipts/transfers; Inventory owns stocking units.
- Deployment migrations live in DERP.Migrations. See [database migrations](../../../docs/database-migrations.md). Web startup does not apply them automatically.

## Tests

```bash
docker compose up -d postgres
dotnet test tests/DERP.Locations.Tests
```

Integration tests **recreate** dedicated database `derp_locations_test` at localhost:54329 with user/password derp/derp. Override `DERP_LOCATIONS_TEST_POSTGRES_CONNECTION_STRING` only with a disposable test database.
