# Unified runtime image

This is a **local learning deployment**, not production authentication or multi-tenant isolation. The sample binds browser/API ports to loopback, publishes no PostgreSQL/background ports and uses explicit local credentials. Do not publish it on the Internet.

```sh
# Build one image containing Host, Migrations and CLI.
docker compose -f compose.runtime.yml build all

# Explicit deployment ownership: migrate once, independently of runtime roles.
docker compose -f compose.runtime.yml --profile migrate run --rm migrate

# Choose ONE topology.
docker compose -f compose.runtime.yml --profile combined up -d all
# UI + API: http://localhost:5264/administration/runtime

# Stop combined hosting before starting split (the UI port is shared).
docker compose -f compose.runtime.yml stop all
docker compose -f compose.runtime.yml --profile split up -d ui api scheduler events
# UI http://localhost:5264/administration/runtime ; API http://localhost:5265/api
```

All runtime services use exactly `derp-runtime:dev`. Scheduler/events construct only a Generic Host; inherited ASP.NET URL settings do not create listeners. Separate health HTTP is opt-in through `Runtime:OperationalHttp:Enabled`, defaulting to loopback port 9090; `Runtime:OperationalHttp:Urls` can explicitly override it. Starting a runtime never applies migrations.

The named key volume shares ASP.NET Data Protection keys between browser/API hosts with application name `DERP`. It protects existing local cookies/tokens, not user authentication. Do not delete it to solve deployment problems. Database/key volumes are intentionally retained by ordinary `docker compose down`.

CLI from the same image (after explicit migrations):

```sh
docker compose -f compose.runtime.yml run --rm --no-deps --entrypoint dotnet api /app/cli/DERP.CLI.dll --json runtime instances list
docker compose -f compose.runtime.yml run --rm --no-deps --entrypoint dotnet api /app/cli/DERP.CLI.dll --json jobs definitions list
```

Inspect readiness through `/readyz`, process liveness through `/livez`, and heartbeat availability through Runtime Administration. An available heartbeat is not readiness or a distributed ownership lease. Worker grants in Compose are explicit sample policy: diagnostic scheduling plus Stock → Planning advisory events. Planning shortage checks additionally require opt-in feature configuration and their documented read grants. No schedule is enabled automatically.

For isolated validation, pass a unique Compose project (`-p derp-runtime-check`). This creates separate database/key volumes without touching the ordinary local-development PostgreSQL container. Only remove validation volumes after confirming their exact project identity.
