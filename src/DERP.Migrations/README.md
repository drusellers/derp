# DERP.Migrations

Standalone EF Core deployment project for Configuration, IAM, Customers, Inventory, GL and Sales. Sales is applied after its Customers and Inventory dependencies.

```bash
# Generate review SQL without database access:
dotnet run --project src/DERP.Migrations -- script

# Explicit target required; no automatic reset/drop:
export ConnectionStrings__Derp='Host=localhost;Port=54329;Database=derp_review;Username=derp;Password=derp'
dotnet run --project src/DERP.Migrations -- update
```

See [database migrations](../../docs/database-migrations.md) for SQL inspection, EF commands, migration history, existing-database cautions and tests.
