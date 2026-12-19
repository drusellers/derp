# Development PostgreSQL

PostgreSQL 18 (Debian Bookworm), pg_search 0.26.2 and pgvector 0.8.2. The Dockerfile builds pgvector from its pinned upstream source and installs the matching architecture's official pg_search package. The stock PostgreSQL sample configuration has no preloaded libraries; this image enables pg_search at initialization. If you configure additional preload libraries, retain pg_search in the comma-separated list.

## Shared local instance

Every worktree uses Compose project `derp`, container `derp-postgres`, port 54329 and the existing volume `derp_derp_postgres_data`. `mise run postgres` selects the compose file explicitly and waits for health, regardless of checkout directory or `COMPOSE_PROJECT_NAME`. Start it normally; do not reset the volume to create a worktree database.

Use `mise run db:create`, `db:migrate`, `db:list`, and `db:connection`; each checkout gets its own stable default database. Override with a positional name or `DERP_DB`. `db:drop` and `db:reset` require `--yes` and affect only the selected database. See the [workflow and test isolation guide](../../README.md#disposable-databases-and-worktrees).

## Docker CLI workflow

These commands require a local Docker daemon, not the Compose plugin. From the worktree root (or use `dotnet run --project src/hosts/DERP.CLI -- dev …` in place of `mise run cli -- dev …`):

```sh
mise run cli -- dev init                 # reuse or start shared PostgreSQL; create/migrate this database
mise run web                             # or dotnet watch --project src/hosts/DERP.Host run --launch-profile http
mise run cli -- dev info --json           # selected PostgreSQL endpoint and live HTTP URL
mise run cli -- dev list                  # managed containers, volumes and legacy Compose dependency
```

A new shared dependency is `derp-dev-postgres` on `127.0.0.1:54329`, with volume `derp-dev-postgres-data`. If the existing `derp-postgres` Compose container is present instead, DERP reuses it as-is (including its old port binding), and reports it as `shared-compose`. It does not relabel, replace, stop or remove it. If only the Compose volume remains, start Compose to reattach it; the Docker workflow refuses to substitute an empty volume. Use one shared stack at a time. Existing Compose commands and the shared database naming and overrides are unchanged. The older `mise init`, `db:*`, and test provisioning tasks remain Compose workflows; use `dev init` for Compose-free migrations. No command seeds a company.

```sh
mise run cli -- dev init --dedicated     # select dedicated mode and initialize this worktree
mise run cli -- dev stop                # stop only this worktree's container; retain data
mise run cli -- dev start               # restart selected dependency; no migration
mise run cli -- dev clean --yes         # DESTRUCTIVE: remove only this worktree's dedicated container and volume
mise run cli -- dev init --shared        # switch to shared and initialize its copy of this worktree's database
```

Dedicated mode uses the full worktree identity in container and volume names. The ignored `.derp-dev/postgres-mode` marker records the selection, not the port. The host and CLI inspect Docker when they resolve a dedicated connection; restart the native application after restarting PostgreSQL because Docker may pick a different port. If the selected dedicated container is missing or stopped, DERP does not silently fall back to shared. `dev clean` keeps the mode selection; `dev stop --dedicated` and `dev clean --dedicated --yes` can target the current worktree's dedicated resources even while shared mode is selected. Switching modes does not copy data. Clean dedicated resources before moving or removing a worktree; the path is part of their identity.

`DERP_DB` can select an alternate local database name. `dev init` does not use `ConnectionStrings__Derp`; unset it before provisioning. An explicit connection still overrides normal host/CLI connection discovery. Use `dev info` to check database and dependency separately if you set such an override. If Docker is unavailable, `dev info` can still report the worktree and HTTP state. For errors, check the active Docker context, `docker ps -a`, and `docker logs <container>`.

### Equivalent plain Docker commands

The following Bash example provisions a **new** shared dependency (run only if no existing shared container or legacy volume needs to be reused). For dedicated mode, set `scope` to this worktree's `identity` from `dev info --json`, `name="derp-dev-postgres-$scope"`, and `publish=127.0.0.1::5432` instead. The password is the existing local-only development credential.

```bash
scope=shared
name=derp-dev-postgres
publish=127.0.0.1:54329:5432
volume="$name-data"
image=derp-postgres:18-pg-search-0.26.2
labels=(--label derp.managed=true --label derp.environment=development
        --label "derp.instance=$scope" --label derp.role=postgres)
docker build --tag "$image" docker/postgres
docker volume create "${labels[@]}" "$volume"
docker container create --name "$name" "${labels[@]}" --publish "$publish" \
  --env POSTGRES_DB=derp_test --env POSTGRES_USER=derp --env POSTGRES_PASSWORD=derp \
  --mount "type=volume,source=$volume,target=/var/lib/postgresql" \
  --health-cmd 'pg_isready -h 127.0.0.1 -U derp -d derp_test' \
  --health-interval 2s --health-timeout 3s --health-retries 30 \
  "$image" postgres -c shared_preload_libraries=pg_search,pg_stat_statements
docker container start "$name"
docker port "$name" 5432/tcp
docker container ls -a --filter label=derp.managed=true --filter label=derp.role=postgres
docker volume ls --filter label=derp.managed=true --filter label=derp.role=postgres
```

Use `dev init` (add `--dedicated` if appropriate) to wait for readiness and apply database migrations. For stop and cleanup, prefer the CLI, which checks ownership and requires confirmation for permanent volume removal.

## Historical incompatible-volume reset (destructive)

The old Alpine data directory is **not compatible** with this image. The historical bootstrap required discarding that old data; this is **not** an ordinary setup or worktree-cleanup step:

```bash
# Destructive: deletes EVERY database across ALL worktrees in the shared volume.
docker compose down --volumes
docker compose up -d --build --wait postgres
```

Do not run the reset against valuable/shared data. Ordinary subsequent starts only need `docker compose up -d --wait postgres`.

Installing server binaries and preloading pg_search does not enable extensions in every database. The deployment runner's first System migration enables vector and pg_search before module indexes are created. See [database migrations](../../docs/database-migrations.md). The migration login must have extension-creation privileges. Runtime logins need not be superusers.
