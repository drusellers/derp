# Development PostgreSQL

PostgreSQL 18 (Debian Bookworm), pg_search 0.26.2 and pgvector 0.8.2. The Dockerfile builds pgvector from its pinned upstream source and installs the matching architecture's official pg_search package. The stock PostgreSQL sample configuration has no preloaded libraries; this image enables pg_search at initialization. If you configure additional preload libraries, retain pg_search in the comma-separated list.

The old Alpine data directory is **not compatible with this bootstrap reset**. As approved for this development repository, discard the old Compose database volume before starting this image:

```bash
# Destructive: deletes all local DERP Compose database data.
docker compose down --volumes
docker compose up -d --build --wait postgres
```

Do not run the reset against valuable/shared data. Ordinary subsequent starts only need `docker compose up -d --wait postgres`.

Installing server binaries and preloading pg_search does not enable extensions in every database. The deployment runner's first System migration enables vector and pg_search before module indexes are created. See [database migrations](../../docs/database-migrations.md). The migration login must have extension-creation privileges. Runtime logins need not be superusers.
