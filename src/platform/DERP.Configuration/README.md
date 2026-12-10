# DERP.Configuration

Database-backed configuration for DERP.

## Purpose

`DERP.Configuration` owns configuration values that should live in PostgreSQL instead of YAML files or environment variables. It integrates with .NET's `IConfiguration` pipeline, so normal `IOptions<T>`, `IOptionsSnapshot<T>`, and `IOptionsMonitor<T>` binding continues to work.

## Configuration precedence

Application hosts should add providers in this order:

1. YAML bootstrap files
2. DERP database-backed configuration
3. Environment variables
4. Command-line arguments

Later providers override earlier providers.

```csharp
builder.Configuration.Sources.Clear();
builder.Configuration
    .AddYamlFile("appsettings.yaml", optional: false, reloadOnChange: true)
    .AddYamlFile($"appsettings.{builder.Environment.EnvironmentName}.yaml", optional: true, reloadOnChange: true)
    .AddDerpDatabaseConfiguration(options =>
    {
        options.EnvironmentName = builder.Environment.EnvironmentName;
        options.Optional = true;
        options.ReloadOnChange = true;
    })
    .AddEnvironmentVariables()
    .AddCommandLine(args);
```

YAML remains the bootstrap source for the database connection string. Database configuration can override YAML application settings; environment variables and CLI arguments can still override database values for deployment-time or emergency changes.

## Database model

The module uses PostgreSQL schema `configuration` and table `configuration.configuration_entries`.

Each row stores a .NET configuration key such as `FeatureFlags:NewLedgerPosting`, plus a string value. `EnvironmentName` can be empty/global or environment-specific. During load, global values are applied first and environment-specific values override them.

## CLI administration

Use `DERP.CLI config` to list metadata, read values, set/replace scoped values and soft-delete overrides:

```sh
dotnet run --project src/hosts/DERP.CLI -- config --help
dotnet run --project src/hosts/DERP.CLI -- config set FeatureFlags:NewLedgerPosting --value true --environment Development
dotnet run --project src/hosts/DERP.CLI -- config get FeatureFlags:NewLedgerPosting --environment Development --effective --json
```

Configure an explicit database connection and an actor for writes. Omitted environment means global; environment names are case-sensitive. `get --effective` resolves only database values (environment then global), not later host environment/CLI providers. Values are plaintext; use `--stdin` to avoid putting sensitive values in command arguments. List and mutation output omit values; get reveals them. See [CLI documentation](../../hosts/DERP.CLI/README.md#database-configuration) for replacement, fallback, reload and safety semantics.

## Web diagnostics

The web host exposes a read-only `/configuration` list under Setup. Filter by key, named/global
environment and active/inactive/deleted status; results are paged. Values are hidden by default,
with credential-like keys redacted when stored values are requested. This is raw database
storage, not effective runtime configuration. Use purpose-built settings screens for changes.

## Email transport

Email settings belong here, not in host appsettings: `Email:Provider` (`null`, `filesystem` or `smtp`),
conditional `Email:Directory` (absolute path) and `Email:Smtp:*` connection/authentication/timeout settings.
Use **Settings → Email** for maintenance, write-only password input and an explicit test email; the v2 **How do you send email?**
FDD supports reviewed non-secret application, never credential answers. SMTP passwords currently use existing plaintext storage;
write-only fields/redaction are not encryption. Encrypted sensitive settings and a transactional-email API adapter are tracked
in TODO.md. See [DERP.Email](../DERP.Email/README.md) for keys, runtime behavior and usage.

## Migrations

Initial deployment migrations live in `DERP.Migrations`, with history in `configuration.__EFMigrationsHistory`. See [database migrations](../../../docs/database-migrations.md) for the shared runner and review SQL. Migrate before starting hosts that require database-backed configuration.

## Hot reload

The database configuration provider supports polling reloads. When database values change, the provider calls the .NET configuration reload pipeline.

- `IOptionsMonitor<T>` can observe changes via `OnChange`.
- `IOptionsSnapshot<T>` gets the latest values in newly-created scopes after reload.
- Existing scoped snapshots keep their scoped value, as expected for `IOptionsSnapshot<T>`.

`ReloadInterval` defaults to 30 seconds.
