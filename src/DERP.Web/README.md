# DERP.Web

Minimal ASP.NET Core API host for DERP.

## Configuration

`DERP.Web` uses YAML configuration through `NetEscapades.Configuration.Yaml`.

The host intentionally keeps file/environment configuration small. Application/module configuration lives in PostgreSQL through `DERP.Configuration`. The important host-level bootstrap setting is the database connection string:

```yaml
ConnectionStrings:
  Derp: "Host=localhost;Port=54329;Database=derp_test;Username=derp;Password=derp"
```

Configuration loading order:

1. `appsettings.yaml`
2. `appsettings.{Environment}.yaml`
3. DERP database-backed configuration
4. Environment variables
5. Command-line arguments

The database provider supports polling reloads, so standard .NET options patterns can consume changes: `IOptionsMonitor<T>` observes reloads and new `IOptionsSnapshot<T>` scopes see reloaded values.

Override the connection string with `ConnectionStrings__Derp` when needed.

## API endpoints

Current bootstrap endpoints:

- `GET /api` - API root document.
- `GET /api/status` - status and PostgreSQL configuration presence. Does not return the connection string.
- `GET /api/schema` - initial JSON envelope/schema conventions.

Responses use a small JSON envelope with `data`, `meta`, and optional `links` properties. Error responses should use JSON Problem Details.

## Kubernetes health endpoints

The host exposes common Kubernetes probe endpoints:

- `GET /livez` and `GET /health/live` - liveness; only verifies the process is running.
- `GET /readyz` and `GET /health/ready` - readiness; verifies PostgreSQL is reachable using `DERP.Data.PostgresHealthCheck`.
- `GET /healthz` and `GET /health` - aggregate health; currently includes liveness and PostgreSQL readiness checks.

Health responses use `application/health+json`; Kubernetes can rely on the HTTP status code.
