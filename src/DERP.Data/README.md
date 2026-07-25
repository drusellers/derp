# DERP.Data

Common EF Core data foundation for DERP modules.

## Purpose

`DERP.Data` keeps module data access consistent while still letting modules own their entity models and EF Core configuration.

Current capabilities:

- EF Core base `DerpDbContext` for module contexts.
- PostgreSQL-only EF Core configuration through Npgsql.
- Reusable `PostgresHealthCheck` for API hosts and Kubernetes readiness checks.
- DI helpers for registering DbContexts with common DERP interceptors.
- Auditable entity interfaces and optional base entity classes.
- Application-managed optimistic concurrency using a `Guid Version` token.
- Soft-delete marker interface with a default query filter.
- Common relational conventions such as default decimal precision and audit actor max lengths.

## Example

```csharp
using DERP.Data;
using Microsoft.EntityFrameworkCore;

public sealed class AccountingDbContext(DbContextOptions<AccountingDbContext> options)
    : DerpDbContext(options)
{
    public DbSet<Account> Accounts => Set<Account>();

    protected override string? DefaultSchema => "gl";
}

public sealed class Account : SoftDeletableEntity<Guid>
{
    public required string Number { get; set; }
    public required string Name { get; set; }
}

builder.Services.AddDerpDbContext<AccountingDbContext>(options =>
{
    options.ConnectionString = builder.Configuration.GetConnectionString("Derp")!;
    options.MigrationsAssembly = typeof(AccountingDbContext).Assembly.FullName;
});
```

DERP intentionally targets PostgreSQL 18 for local development/tests, so modules may use PostgreSQL/Npgsql capabilities where they fit the domain instead of staying inside a lowest-common-denominator SQL subset. PostgreSQL 19 property graph capabilities are expected to be evaluated when they ship.

Register a `DERP.Abstractions.ICurrentActor` implementation in the web/API layer when audit columns should use the current user instead of `system`.

## Tests

`DERP.Data.Tests` is an NUnit test project. Integration tests expect PostgreSQL 18 from the root compose file:

```bash
docker compose up -d postgres
dotnet test
```

By default tests connect to `Host=localhost;Port=54329;Database=derp_test;Username=derp;Password=derp`. Set `DERP_TEST_POSTGRES_CONNECTION_STRING` to override it.
