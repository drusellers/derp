# derp

`derp` is a toy / learning ERP. The goal is to model lessons from systems like Microsoft Great Plains and IQMS in a small codebase that is easy to inspect, discuss, and evolve.

This is not intended to become a production ERP. It is a learning project for exploring ERP concepts, modular business software, accounting foundations, and SaaS-oriented extensions.

## Goals

- Build a modular ERP-shaped application.
- Implement APIs in .NET with a PostgREST / PGRest-inspired style.
- Use PostgreSQL as the database and lean on PostgreSQL/Npgsql capabilities where useful.
- Start with common platform capabilities before building business modules.
- Embed a controlled JavaScript scripting engine using Jint.
- Model traditional ERP ideas while also considering SaaS business models.

## Architecture Direction

The project will be built around shared platform capabilities and independently understandable business modules.

```text
                         +---------------------+
                         |      API Clients     |
                         +----------+----------+
                                    |
                         +----------v----------+
                         |  PGRest API Layer    |
                         +----------+----------+
                                    |
              +---------------------+---------------------+
              |                                           |
   +----------v----------+                     +----------v----------+
   | Common Capabilities |                     | Business Modules    |
   | - DERP.Abstractions |                     | - DERP.IAM          |
   | - DERP.Configuration |                    | - General Ledger    |
   | - persistence shape |                     | - Sales Orders      |
   | - query conventions |                     | - Subscriptions     |
   | - errors/metadata   |                     |                     |
   | - script hooks      |                     +---------------------+
   +----------+----------+
              |
   +----------v----------+
   |     PostgreSQL      |
   +---------------------+
```

## Database Decision

DERP targets PostgreSQL only, with local development and tests running on PostgreSQL 18. Earlier thoughts about supporting Microsoft SQL Server were dropped so the project can confidently use PostgreSQL data types, constraints, indexing options, and Npgsql/EF Core provider features instead of designing around a cross-database subset. PostgreSQL 19 property graph capabilities are expected to be evaluated when they ship.

## Shared Abstractions

`DERP.Abstractions` contains shared interfaces and small contracts that many assemblies can reference without depending on implementation-heavy modules. This follows the common .NET `*.Abstractions` idiom.

Identity-related examples:

- `ICurrentActor` - the logical actor used by infrastructure such as auditing.
- `ICurrentUser` - the current person/user abstraction for business modules.

Business modules should reference `DERP.Abstractions` for identity context and avoid referencing `DERP.IAM` unless they are implementing IAM behavior.

## Database-Backed Configuration

`DERP.Configuration` owns application/module configuration stored in PostgreSQL. Web hosts should load configuration in this order:

1. YAML bootstrap files
2. Database-backed configuration
3. Environment variables
4. Command-line arguments

YAML remains the bootstrap source for `ConnectionStrings:Derp`. Database values can override YAML application settings. Environment variables and CLI arguments remain highest precedence for deployment-time overrides.

The database provider participates in .NET configuration reloads. `IOptionsMonitor<T>` can observe changes, and newly-created `IOptionsSnapshot<T>` scopes see reloaded database values.

## Identity and Access Management

`DERP.IAM` owns identity data and stores it in PostgreSQL schema `IAM`.

Core concepts:

- `User` - the person acting in DERP.
- `Identity` - an authentication method for a user.

The initial implementation supports a local identity store. The model separates users from identities so future providers such as Microsoft Entra ID can be added without changing how business modules refer to the current user.

## Common PGRest Capability

The first major effort is a common API capability inspired by PostgREST.

Planned concerns:

- Resource-oriented endpoints.
- Filtering, sorting, projection, and pagination.
- Consistent create/update/delete behavior.
- Consistent error responses.
- Metadata or discovery endpoints where useful.
- Authorization and business-rule hooks.
- A foundation reusable by every future ERP module.

## Web Host and Configuration

`DERP.Web` is a minimal ASP.NET Core API host. It uses YAML configuration through `NetEscapades.Configuration.Yaml` instead of JSON appsettings files.

Configuration files should stay intentionally small. The key host-level value is `ConnectionStrings:Derp`; most application/module configuration should live in PostgreSQL through `DERP.Configuration`. Environment variable override name: `ConnectionStrings__Derp`.

Initial JSON API endpoints:

- `GET /api`
- `GET /api/status`
- `GET /api/schema`

Kubernetes health endpoints:

- `GET /livez` / `GET /health/live`
- `GET /readyz` / `GET /health/ready`
- `GET /healthz` / `GET /health`

## Scripting

The project will embed JavaScript scripting through [Jint](https://github.com/sebastienros/jint).

Intended uses include:

- Business rule hooks.
- Validations.
- Calculated values.
- Lightweight workflow customization.

Scripts should be sandboxed and exposed only to deliberate host APIs.

## Module Roadmap

### Foundational: Identity and Access Management

IAM provides the user/identity foundation for the application and keeps implementation details behind `DERP.Abstractions`.

### 1. General Ledger

The first business module. General Ledger is the accounting foundation for most ERP systems.

Likely concepts:

- Chart of accounts.
- Fiscal periods.
- Journal entries.
- Posting workflow.
- Account balances.
- Audit trails.

### 2. Sales Orders

A sales order module will model customer orders and their lifecycle.

Likely concepts:

- Customers.
- Orders and order lines.
- Pricing.
- Order status transitions.
- Fulfillment and invoicing touchpoints.

### 3. Subscriptions

A subscription module will explore SaaS-oriented business models.

Likely concepts:

- Products and plans.
- Subscriptions.
- Billing cadence.
- Entitlements.
- Renewals and cancellations.

## Getting Started

The repository has bootstrap projects for shared abstractions, data access, database-backed configuration, IAM, and the web API host.

Expected development commands:

```bash
docker compose up -d postgres
dotnet restore
dotnet build
dotnet test
```

The compose file runs PostgreSQL 18 on localhost port `54329` with database/user/password `derp_test`/`derp`/`derp`. Data tests use that connection by default; set `DERP_TEST_POSTGRES_CONNECTION_STRING` to override it. Configuration tests use database `derp_configuration_test`; set `DERP_CONFIGURATION_TEST_POSTGRES_CONNECTION_STRING` to override it. IAM tests use database `derp_iam_test`; set `DERP_IAM_TEST_POSTGRES_CONNECTION_STRING` to override it.

Run the API host with:

```bash
dotnet run --project src/DERP.Web
```

## Design Biases

- Prefer clear domain language over abstract framework names.
- Prefer explicit PostgreSQL-backed relational models and constraints.
- Keep modules small and composable.
- Let the common platform evolve from real module needs.
- Use manufacturing ERP experience as input, but keep SaaS scenarios in mind.
