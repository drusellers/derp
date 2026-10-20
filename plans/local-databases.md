# Local disposable databases

## Context
- One shared Docker PostgreSQL 18 instance should host many disposable databases for manual testing and Git worktrees.
- `mise.toml` currently provides `postgres`, `db:sql`, and `db:update`; update hardcodes `derp_test` despite claiming explicit connection selection.
- Compose currently fixes the container name/port but leaves project/volume identity directory-dependent, which is unsafe across worktrees.
- Existing migrations host owns all module migrations; preserve that boundary and the pg_search/pgvector image.
- Working tree contains unrelated in-progress changes; preserve them.

## Approach

### Shared PostgreSQL instance
- Pin Compose project identity to `derp` and volume name to the existing `derp_derp_postgres_data`; preserve container `derp-postgres`, image, credentials, port 54329 and data. Read-only inspection confirmed those identities are already in use.
- Route task Compose calls through an explicit repository compose path and project name, independent of caller directory/COMPOSE_PROJECT_NAME. Start with `up -d --wait postgres` before database operations; connection-string output needs neither Docker nor a running server.
- Do not add teardown/volume-reset tasks. Document that direct `docker compose down --volumes` destroys every database in this shared instance, not merely the current worktree.

### Selection and task interface
- Implement a small Bash helper in `scripts/local-db.sh`, invoked by thin mise tasks; use existing Git, Docker, Bash and dotnet tools, with no new runtime/package dependency. Use argument arrays, not eval, and compute the root from the script path.
- Default name: `derp_<checkout-slug>_<path-hash>` using the canonical checkout root (not branch name or common Git directory). Bound the slug to 20 ASCII lowercase/number/underscore characters; use 10 hex characters from `git hash-object --stdin` over the canonical path. Different worktrees with identical basenames remain distinct; branch switches retain the database.
- Precedence for database commands: optional positional name, then `DERP_DB`, then worktree default. Web/CLI use `DERP_DB` or the same default. No persisted selection file or global connection environment; direct dotnet execution remains unchanged.
- Validate all selected names as ASCII lowercase `derp_` identifiers, at most 63 bytes, and reject `derp_test`, protected PostgreSQL databases, and malformed/empty names before invoking Docker. Reserve the existing legacy test defaults rather than making them eligible for reset.
- Local connection is always `Host=localhost;Port=54329;Database=<selected>;Username=derp;Password=derp`. Web/CLI/migration wrappers reject a conflicting `ConnectionStrings__Derp`; an identical value is allowed. Arbitrary database connections remain available through direct dotnet commands.

| Task | Behavior |
| --- | --- |
| `mise run postgres` | Start/wait for the one shared instance. |
| `mise run db:create [name]` | Create an empty database; existing database is a reported no-op, never reset. |
| `mise run db:list` | List local `derp_` databases, without interpolating untrusted SQL. |
| `mise run db:connection [name]` | Print only the selected .NET connection string to stdout; diagnostics go to stderr. |
| `mise run db:migrate [name]` | Start, create if missing, and invoke existing migrations runner for that database. |
| `mise run db:update [name]` | Compatibility alias for `db:migrate`; remove hardcoded derp_test environment. |
| `mise run db:drop [name] --yes` | Require explicit confirmation flag; print target and drop only that validated local database. Missing database is a no-op. |
| `mise run db:reset [name] --yes` | Validate confirmation first, then drop/create/migrate exactly that target. |
| `mise run db:sql` | Preserve existing offline SQL generation. |
| `DERP_DB=derp_review mise run web` | Set selected connection; preserve HTTP launch profile. No implicit migration/reset. |
| `DERP_DB=derp_review mise run cli -- <args>` | Set selected connection and forward CLI arguments/exit status; reject CLI --connection overrides in this local-only wrapper (use direct dotnet for arbitrary connections). No implicit migration/reset. |
| `mise run test -- <dotnet-test-args>` | Run .NET tests with isolated disposable connections (below). |

- Use Docker's `psql`/`createdb`/`dropdb` through `compose exec -T`; no host PostgreSQL client dependency. Pass names as separate arguments, connect administration commands to `postgres`, enable SQL error stopping, and handle already-exists races without suppressing other failures. Drop/reset may terminate connections only to the named target (`dropdb --force`). Never drop volumes or prefix-match databases for deletion.
- Web launch profiles do not override database environment variables. Keep fixed HTTP port 5263; simultaneous web-server port isolation is out of scope. CLI offline commands should not acquire a new Docker requirement.

### Automated tests
- Existing tests mix fixed-name destructive EnsureCreated fixtures and uniquely generated integration databases. Reuse all existing overrides; do not change fixture code or pre-migrate EnsureCreated databases.
- Each test invocation generates a bounded worktree-specific plus random run prefix, with separate database suffixes for Data, Configuration, IAM, GL, Customers, Vendors, Inventory, Locations and CLI. This isolates concurrent worktrees and concurrent test runs in one checkout, and keeps the dev database untouched.
- Explicitly set all 12 existing variables in the child process, overriding inherited test settings for this local-only task: `DERP_TEST_POSTGRES_CONNECTION_STRING` and `DERP_{CONFIGURATION,IAM,GL,CUSTOMERS,VENDORS,INVENTORY,LOCATIONS,CLI,STOCK,WEB,MIGRATIONS}_TEST_POSTGRES_CONNECTION_STRING`. Accounting uses the MIGRATIONS override. STOCK/WEB/MIGRATIONS fixtures already replace the database name with unique GUID names; preserve their existing create/drop lifecycle.
- Run `dotnet test` with forwarded arguments from the repository root. Preserve its exit status; best-effort cleanup only the exact per-run fixed database names generated by the wrapper after the child exits (including failure/interruption). Never sweep GUID/prefix databases: fixture cleanup remains responsible for those; hard kills can leave disposable databases listed for manual removal.
- Direct `dotnet test` retains existing defaults and is explicitly not guaranteed worktree-safe. No test-company seeding/loader or database cloning in this change.
- The migration runner remains unchanged: it already creates missing databases, reports its target, applies contexts in order, and stops on failure.

## Files to modify
- `mise.toml`: task definitions, argument forwarding and remove hardcoded migration target.
- `docker-compose.yml`: stable project and existing volume identity.
- `scripts/local-db.sh` (new): shared selection, lifecycle and process wrappers.
- `tests/scripts/local-db-tests.sh` (new): Bash regression checks with mocked Docker/dotnet commands and temporary directories.
- `README.md`: concise mise quick start and worktree-safe test command; preserve unrelated edits.
- `docs/database-migrations.md`: selected-database migration workflow and EnsureCreated caveat.
- `docker/postgres/README.md`: shared-instance lifecycle and global destructive-reset warning.

## Reuse
- `mise.toml`: preserve `postgres`, `web`, `cli`, `db:sql`, and `db:update` entry points.
- `docker-compose.yml`, `docker/postgres/Dockerfile`: existing PostgreSQL 18 + pg_search + pgvector image and persistent volume.
- `src/hosts/DERP.Migrations/Program.cs`, `ModuleContexts.cs`: ordered bootstrap/module migration execution; no duplicate extension SQL.
- Existing connection override hooks in `tests/DERP.*.Tests` (Data, Configuration, IAM, GL, Customers, Vendors, Inventory, Locations, CLI, Stock, Web, Migrations; Accounting reuses Migrations).
- `src/hosts/DERP.Web/Properties/launchSettings.json`: existing HTTP startup behavior.

## Steps
- [x] Pin shared Compose identity while retaining existing volume/data; make postgres startup wait for health.
- [x] Add shared Bash helper and create/list/connection/migrate/update/drop/reset tasks, including name validation and --yes protections.
- [x] Route web/CLI to the selected database and add worktree/run-isolated test wrapper using existing fixture overrides and exact-name cleanup.
- [x] Add mocked command regression coverage and update quick-start, migration and PostgreSQL documentation.
- [x] Run syntax/task checks and disposable database integration checks; report results and preserve unrelated working-tree changes.

## Verification
- Static: `bash -n scripts/local-db.sh tests/scripts/local-db-tests.sh`, `mise tasks validate`, `docker compose config`; run mocked script tests.
- Mocked checks: stable path-derived names, distinct same-basename checkout paths, branch-independent naming, length bounds, selection precedence, unsafe names rejected before Docker, missing --yes rejected before mutation, conflicting connection rejected, stdout-only connection output, exact argv forwarding, exit-code propagation and per-run cleanup. Ensure all 12 test overrides are set to local isolated connections.
- Live disposable smoke test: create two uniquely named scratch databases, create twice, migrate one twice, verify vector/pg_search and schema-specific migration histories, and assert the second database remains empty. Reset/drop only these scratch targets with --yes; verify no other database changes.
- Worktree scenario: verify a second checkout resolves a different default but uses the same container ID and volume; start postgres from both without provisioning a second instance or deleting any data. Do not use repository's existing dirty work as scratch data.
- Run a targeted test project through `mise run test -- tests/DERP.Configuration.Tests`, then the full suite when practical. Exercise concurrent invocations with a small project to prove fixed-name fixtures no longer collide; confirm test cleanup preserves a sentinel dev database.
- Check web readiness against a migrated scratch database and CLI help/read-only command forwarding; preserve actor requirements and CLI offline behavior. No implicit migrations in web/CLI.
- Implementation-time database creation/drop is limited to explicitly generated disposable targets; never reset the current volume or existing application/test databases.
