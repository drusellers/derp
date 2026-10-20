# pg_search integration with EF Core

## Context
- DERP is PostgreSQL-only, targeting PostgreSQL 18; local Compose currently uses `postgres:18-alpine` without pg_search.
- Modules share `DERP.Data`; deployment migrations belong in `DERP.Migrations` with module-owned histories.
- Goal: expose pg_search operations through EF Core without hiding PostgreSQL capabilities or building a general search framework.

## Approach
- Confirm pg_search means ParadeDB BM25 and choose a first searchable module.
- Reuse the official `ParadeDB.EntityFrameworkCore` integration instead of writing translators. Upstream documents version 0.4.0, `UseParadeDb()`, `EF.Functions.MatchAny/MatchAll/Score`, and `HasParadeDbIndex`. NuGet metadata includes net10.0 with Npgsql provider >=10.0.1, compatible at the dependency level with this repo's 10.0.3; runtime and migration compatibility still require tests.
- Own extension provisioning and BM25 indexes explicitly through deployment migrations; parameterize queries.

## Files to modify
- TBD after inspecting shared data registration, migrations and selected module.
- `docker-compose.yml`: extension-capable PostgreSQL image, preserving PostgreSQL 18 compatibility and existing-volume safety.

## Reuse
- Shared `DERP.Data` context/options registration (inspect next).
- Existing module migration and NUnit integration test conventions.

## Steps
- [ ] Confirm scope and inspect extension/operator compatibility.
- [ ] Provision pg_search and a module-owned BM25 index.
- [ ] Implement the smallest composable EF query integration required.
- [ ] Add SQL translation and real PostgreSQL integration tests; document usage and deployment.

## Verification
- Verify generated parameterized SQL and execute against pinned PostgreSQL/pg_search versions.
- Check matching, scoring, ordering, pagination and relational-filter composition as selected.
- Exercise migration application on a fresh disposable database; never reset an existing developer volume.

## Confirmed scope and discoveries
- User confirmed ParadeDB pg_search, Customers first, reusable LINQ support; API should be easy for an LLM to use.
- Installed: .NET/EF Core 10.0.10, Npgsql provider 10.0.3.
- `UseDerpDatabase` centralizes provider options, but migration/test contexts may configure Npgsql separately; registration must cover those paths too.
- `CustomersDbContext.ConfigureModel` is the module hook; `CustomerConfiguration` maps UUID `id`, number/name, nullable contact name/email/phone and active status.
- Existing customer tests use EnsureCreated, not deployment migrations. New search tests must actually install the BM25 index rather than assume it exists.
- Official package discovered: https://github.com/paradedb/efcore-paradedb. No homegrown operator translator is needed for the first slice.
- Current pg_search requires server-side `vector` binaries, preload configuration and per-database extension enablement (`CREATE EXTENSION pg_search CASCADE`). Migrations cannot install server binaries or restart PostgreSQL.
- Current docs use `USING paradedb`; `bm25` is an alias, and key_field semantics changed. Pin a matching extension/package combination rather than copying older examples.

## Open questions
- Plain-text matching versus advanced query syntax, fuzzy matching and highlighting in the first slice.
- Deployment image/volume compatibility must be verified before replacing PostgreSQL.
