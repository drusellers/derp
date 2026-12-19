# DERP.Data

## Opt-in EF command diagnostics

All `DerpDbContext` subclasses centrally install `DerpCommandInterceptor.Instance` in OnConfiguring, including explicitly constructed transaction/session contexts. Do not register another copy. Observation is otherwise dormant: a trusted host/tool explicitly opens `using var capture = DbRequestDiagnostics.Begin()`. It can read `capture.Snapshot()` and listen to ActivitySource `DERP.Data` / `db.command`. No Web/UI dependency or external telemetry server is required.

Scopes track sync/async reader, scalar and nonquery execution attempts, execution durations, failures/cancellation and potential repeated SQL templates. There is no SQL/parameter/error-text retention; template IDs are process-keyed HMACs, not public hashes of sensitive literals. Matching templates can use different parameters and are only *potential* repeats. Observation never deduplicates or changes business queries.

Bounds are 256 active records/fingerprints and 65,536 SQL characters for hashing; exhaustion marks details truncated, not business failure. Dispose scopes lexically; inherited async work cannot keep writing to a disposed capture. Connection/transaction operations, raw Npgsql and reader streaming are outside this interceptor's coverage. Hosts own access control and request association; the Web host enables observation only for its authorized local debug captures.


Business operation attribution is separate from this capture. See the [PostgreSQL correlation handoff](../../../docs/capability-architecture.md#handoff-to-postgresql-correlation-3) before adding EF or direct Npgsql attribution.

Common EF Core data foundation for DERP modules.

## Purpose

`DERP.Data` keeps module data access consistent while still letting modules own their entity models and EF Core configuration.

Current capabilities:

- EF Core base `DerpDbContext` for module contexts.
- PostgreSQL-only EF Core configuration through Npgsql, with the official `ParadeDB.EntityFrameworkCore` 0.4.0 integration.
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

## pg_search LINQ

`UseDerpDatabase` registers `UseParadeDb()` on the Npgsql options builder. Module queries can use the official `EF.Functions.MatchAny`, `MatchAll` and `Score` methods from `ParadeDB.EntityFrameworkCore.Extensions`. See [Customers search](../../subsystems/mdm/DERP.Customers/README.md#search-with-pg_search) for tested, bounded, parameterized examples. Do not implement duplicate SQL translators or treat these functions as client-side C# methods.

Database-wide extension ownership belongs to the first `SystemDbContext` deployment migration, which enables vector before pg_search. `DerpDbContext` removes the provider's automatic pg_search extension annotation so ordinary module migrations do not repeatedly enable/drop a shared extension. A module owns its search index, not extension lifetime. Adding a search index requires both model configuration and a deployment migration. The server must already have the binaries and preload setting; EF cannot install them.

Direct Npgsql context registration that queries a search-enabled model must also call `pg => pg.UseParadeDb()` (including connection-sharing sessions and design-time factories). This does not create extensions at runtime. Isolated model-created test databases must bootstrap System first, then create module tables/indexes; EnsureCreated is not a deployment migration substitute.

## Tests

`DERP.Data.Tests` is an NUnit test project. Integration tests expect PostgreSQL 18 from the root compose file:

```bash
docker compose up -d postgres
dotnet test
```

By default tests connect to `Host=localhost;Port=54329;Database=derp_test;Username=derp;Password=derp`. Set `DERP_TEST_POSTGRES_CONNECTION_STRING` to override it.
