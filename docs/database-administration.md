# Database Administration

Read-only PostgreSQL diagnostics for database-wide operators. The database monitor connection is not the ERP runtime connection. Nothing in the workspace installs extensions, applies migrations, executes plans, or controls sessions. Signed-in users can open the in-app setup checklist at `/administration/database/setup` without a diagnostics grant. On localhost, it checks the active monitor connection, role, grants and extension on each load. Before monitor credentials are configured, it checks only the standard `derp_monitor` role and setup metadata in the runtime database. The page never changes configuration or unlocks diagnostic access.

## Local Docker shortcut

Run `mise run init`, then `mise run db:monitor` from an interactive terminal. The task uses the current worktree database or `DERP_DB`; you can also pass a local database name. It installs and verifies `pg_stat_statements`, prompts twice for the new `derp_monitor` password without echoing it, and applies the monitoring grants. It does not migrate or reset the target database, store the password for DERP, or grant IAM access. Rerunning reuses the task-managed login without changing its password; it won't take over a manually created login of that name.

Use the connection template printed by the task to set `ConnectionStrings__DerpMonitoring` in startup secrets, then configure the DERP grants below.

## Provision PostgreSQL 18 manually

1. Add `pg_stat_statements` to `shared_preload_libraries` without removing existing entries such as `pg_search`, and restart PostgreSQL. The local Compose presets set both libraries explicitly (including for existing data volumes); recreate the service to pick up changed command settings.
2. As a deployment administrator, run `psql -X -v ON_ERROR_STOP=1 -d <target> -f scripts/database-monitor-extension.sql` in each target database. The local database migration wrapper does this explicitly for its selected database. On a managed service use its approved preload and extension procedures.
3. Provision a separate login that owns no objects and has no writer, superuser, create-role, create-database, replication or signal privileges. Set its credential via your secret provisioning mechanism. After applying DERP migrations, review and run `psql -X -v ON_ERROR_STOP=1 -v monitor_role=<login> -d <target> -f scripts/database-monitor-grants.sql` as a deployment administrator. It grants target database connect, statistics access, and read access to existing EF history tables (rerun after adding a migration context). Check ambient PUBLIC and inherited grants in your deployment. Do not grant business table access.
4. Set `ConnectionStrings__DerpMonitoring` via startup secrets for the intended target database and role, separately from `ConnectionStrings__Derp`. Do not put credentials in command-line arguments or database-backed settings.

`pg_read_all_stats` grants cluster-wide visibility of PostgreSQL statistics, including potentially sensitive text at the database level. Protect these credentials, use a dedicated deployment boundary for sensitive workloads, and do not treat this workspace as tenant isolation. DERP's session and statement reads are restricted to the monitored database; explicitly scoped server totals are marked separately.

## Grant access and verify

Grant individual capabilities to verified IAM user IDs in startup configuration. No account, including the bootstrap administrator, receives DBA access automatically. In startup YAML, for example:

```yaml
DatabaseAdministration:
  Grants:
    aaaaaaaa-bbbb-4ccc-8ddd-eeeeeeeeeeee:
      - database.read-health
      - database.read-activity
      - database.read-queries
      - database.read-catalog
```

For environment-based configuration, use keys such as `DatabaseAdministration__Grants__aaaaaaaa-bbbb-4ccc-8ddd-eeeeeeeeeeee__0` via your service manager, Compose environment, or `env 'key=value' command` (POSIX shell `export` does not accept hyphens in variable names).

Replace the example UUID with the actual IAM user ID. Restart affected HTML/API processes after changing startup configuration. Navigate to **System Administration → Database Administration** (or `/administration/database`). Use the layout settings button in the overview footer to edit widget placements for the current presentation role; changing a layout or workspace does not grant access. The seven pages have separate URLs, and session, query and table links address current PostgreSQL diagnostic identities. These identities can expire.

Run `derp database status --json`, `derp database activity`, `derp database queries --sort total-time`, and `derp database extensions` with the monitor secret in the CLI environment. For an authenticated API session, GET `/api/database/status` and the corresponding resource paths. Initialize DERP first: APIs distinguish setup required (503), login required (401), capability denied (403), and an unavailable monitor (503). A missing extension, an unavailable monitor and genuinely empty statistics are not reported as the same condition.

**Statement text is off by default.** Enable `DatabaseAdministration__EnableQueryText=true` only after reviewing who can access SQL; grant `database.read-query-text` in addition to `database.read-queries`. Query Detail requires an explicit request to show representative SQL (`includeText=true` in the API). A trusted-local CLI additionally requires `DERP_DATABASE_MONITOR_QUERY_TEXT_GRANTED=true` and `derp database queries <statement-key> --include-text`. Normalization is not redaction. Raw active session SQL and query text in listings never appear.

Migrations compare this build's compiled inventory against the monitor's target. After changing migrations, regenerate the inventory offline:

```sh
dotnet run --project src/hosts/DERP.Migrations -- manifest src/hosts/DERP.Migrations/migration-manifest.json
```

These are point-in-time snapshots, not history or a tracing tool. Cumulative counters may reset; wait relationships can change between samples. Transaction-rate and growth charts, pool metrics, ERP operation correlation, reconciliation, execution plans, administrative operations, and additional Maintenance, Integrity, Schema Explorer and Configuration screens are out of scope.
