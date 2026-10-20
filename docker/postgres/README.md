# Development PostgreSQL

PostgreSQL 18 (Debian Bookworm), pg_search 0.26.2 and pgvector 0.8.2. The Dockerfile builds pgvector from its pinned upstream source and installs the matching architecture's official pg_search package. The stock PostgreSQL sample configuration has no preloaded libraries; this image enables pg_search at initialization. If you configure additional preload libraries, retain pg_search in the comma-separated list.

## Shared local instance

Every worktree uses Compose project `derp`, container `derp-postgres`, port 54329 and the existing volume `derp_derp_postgres_data`. `mise run postgres` selects the compose file explicitly and waits for health, regardless of checkout directory or `COMPOSE_PROJECT_NAME`. Start it normally; do not reset the volume to create a worktree database.

Use `mise run db:create`, `db:migrate`, `db:list`, and `db:connection`; each checkout gets its own stable default database. Override with a positional name or `DERP_DB`. `db:drop` and `db:reset` require `--yes` and affect only the selected database. See the [workflow and test isolation guide](../../README.md#disposable-databases-and-worktrees).

## Historical incompatible-volume reset (destructive)

The old Alpine data directory is **not compatible** with this image. The historical bootstrap required discarding that old data; this is **not** an ordinary setup or worktree-cleanup step:

```bash
# Destructive: deletes EVERY database across ALL worktrees in the shared volume.
docker compose down --volumes
docker compose up -d --build --wait postgres
```

Do not run the reset against valuable/shared data. Ordinary subsequent starts only need `docker compose up -d --wait postgres`.

Installing server binaries and preloading pg_search does not enable extensions in every database. The deployment runner's first System migration enables vector and pg_search before module indexes are created. See [database migrations](../../docs/database-migrations.md). The migration login must have extension-creation privileges. Runtime logins need not be superusers.
