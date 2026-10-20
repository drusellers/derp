# Customer search with pg_search and EF Core

## Context
DERP targets PostgreSQL 18, EF Core 10.0.10 and Npgsql provider 10.0.3. The user wants ParadeDB pg_search, starting with Customers, with reusable LINQ that a coding LLM can confidently write.

Confirmed first slice: plain-text matching across customer number, name, contact name, email and phone; relevance ranking; active customers by default with explicit inclusion of inactive customers. No runtime agent tool, HTTP endpoint, fuzzy/autocomplete, highlighting, advanced parser syntax or cross-module search in this slice.

## Approach
### Reuse the official EF integration
- Add pinned `ParadeDB.EntityFrameworkCore` 0.4.0 to `DERP.Data`. Its NuGet metadata supports net10.0 and Npgsql >=10.0.1. Verify against the repo's exact versions before proceeding; do not upgrade unrelated dependencies.
- Register `UseParadeDb()` inside the existing Npgsql options callback in `UseDerpDatabase`, and in `ModuleContexts.Options<T>` for design-time/migration parity. Inventory direct `UseNpgsql` callers and update contexts that exercise the search model.
- Use upstream `EF.Functions.MatchAny`, `MatchAll` and `Score` and upstream index configuration. Do not build custom method translators, SQL generators, database wrapper functions or a second query DSL.
- Dependency compatibility is established from metadata, not yet from restore/build/runtime tests. If the pinned package cannot support UUID scoring, nullable text, or migrations with this stack, stop and revise the plan rather than silently implementing another provider.

### PostgreSQL and migration ownership
- Keep PostgreSQL 18. Build a small Debian-based PostgreSQL 18 development image with pinned pg_search 0.26.2 and pgvector binaries, using upstream packages for the target CPU architecture. Configure `shared_preload_libraries` without losing existing entries. Verify package availability/image startup as the first implementation gate.
- Approved feedback: the local database is disposable bootstrap data; discard the old Alpine Compose volume and initialize a fresh Debian-based volume. Preserve local port and credentials, and document the destructive reset clearly.
- Approved feedback: enable extensions in a separate early System deployment migration, before all modules; enable vector explicitly before pg_search. Customers owns only its search index. Server binaries/preload/restart are deployment prerequisites, not things EF migrations can install.
- Model one Customers-owned ParadeDB index containing UUID id, the five searchable fields, and is_active. Use the upstream index builder with deliberate text tokenizers; names/contact names use case-insensitive token matching, while punctuation-heavy number/email/phone behavior is documented and tested. Existing normalized-number equality remains the exact identity lookup.
- Current upstream SQL uses `USING paradedb`; `bm25` is a compatibility alias, and old key_field examples are obsolete. Use version-matched package APIs rather than old copied DDL.
- Keep the ordinary unique customer-number index. Represent the search index in model/snapshot so EnsureCreated and migrations agree where supported. Review generated SQL and extension placement; do not mutate the initial migration.
- Rollback removes the customer index but retains database-wide extensions, which future modules may share. Avoid automatic extension downgrades or DROP EXTENSION CASCADE.

### Small, LLM-friendly customer query surface
- Add `SearchCustomers(text, includeInactive = false)` as an extension on `IQueryable<Customer>`, returning a server-composable ranked query with customer identity/display fields and score. This centralizes the default filter, field selection, and ordering without hiding the official lower-level LINQ operations.
- Validate nonblank input and use plain-text matching, not a query-parser string. Combine field predicates with OR, exclude inactive customers unless requested, and order by score descending then UUID for deterministic ties. Do not materialize or cap results inside the helper; callers compose filters/projection and bounded pagination before execution.
- Handle nullable contact fields using supported upstream semantics; avoid COALESCE expressions unless verified to preserve indexed-field recognition.
- All query text remains parameters. No interpolated SQL fragments, string field names, or client-side evaluation. Demonstrate projection/ordering with score in SQL, not an accidental client-evaluated projection.
- Add short copyable examples for the helper and `EF.Functions.MatchAny/MatchAll/Score`, including the required namespace, explicit inactive inclusion, cancellation and `Take(20)`. Document that term matches are not arbitrary substring/fuzzy matches and BM25 scores are query-relative.

## Files to modify
- `src/DERP.Data/DERP.Data.csproj`: official package reference.
- `src/DERP.Data/EntityFramework/DerpDbContextOptionsBuilderExtensions.cs`: provider integration.
- `src/DERP.Migrations/ModuleContexts.cs`: same provider configuration for migrations.
- `src/DERP.Customers/EntityFramework/CustomerConfiguration.cs`: search index configuration.
- New `src/DERP.Customers/Queries/CustomerSearchExtensions.cs` and result contract alongside it.
- New Customers migration/designer under `src/DERP.Migrations/Migrations/Customers/`, plus `CustomersDbContextModelSnapshot.cs`.
- `docker-compose.yml` and new `docker/postgres/Dockerfile`: extension-capable PostgreSQL 18 with an approved disposable-volume reset.
- New `src/DERP.Migrations/SystemDbContext.cs` and migrations under `Migrations/System/`: early shared extension bootstrap.
- New `tests/DERP.Customers.Tests/CustomerSearchTests.cs`: SQL translation and integration behavior.
- `tests/DERP.Migrations.Tests/MigrationTests.cs`: extension/index and migrated-search coverage.
- `src/DERP.Customers/README.md`, `src/DERP.Data/README.md`, `docs/database-migrations.md`, `README.md`, `AGENT.md`: setup and discoverable query conventions.

## Reuse
- `UseDerpDatabase` and its Npgsql configuration callback: common provider setup.
- `CustomerConfiguration`, `CustomersDbContext.ConfigureModel`, and existing UUID/customer-number mappings: no new search table or identity model.
- `AddDerpCustomers` and existing audit/concurrency infrastructure: unchanged writes, with indexes maintained transactionally by PostgreSQL.
- `CustomersPostgresTests`: customer creation/contact/activation conventions. These currently use EnsureCreated; verify the new model index is actually created, rather than assuming migration SQL runs there.
- `MigrationPostgresTests` and `ModuleContexts`: uniquely named disposable databases, per-module histories, EF and idempotent-script application, snapshot drift checks. Use this safety pattern for new search integration fixtures instead of resetting developer databases.
- Upstream official API/docs: https://github.com/paradedb/efcore-paradedb and https://www.paradedb.com/docs/start/configure-your-environment.

## Steps
- [x] Verify pinned package/provider/UUID/index compatibility and provision PostgreSQL 18 + pg_search after the approved local volume reset; document reset/setup.
- [x] Wire the official provider in runtime and design-time paths; configure and migrate the Customers search index and database extensions, with snapshot parity.
- [x] Implement the composable customer search helper using upstream LINQ APIs and explicit matching/filtering/ranking semantics.
- [ ] Add SQL translation, real database and migration tests; document copyable LLM-friendly examples and deployment requirements.

## Verification
- After approval: restore/build and verify resolved dependencies do not downgrade EF/Npgsql; inspect direct provider registrations.
- On a fresh disposable database, verify PostgreSQL version, pg_search/vector versions, preload settings, index definition and successful search through the official provider.
- Inspect ToQueryString and captured commands for parameters, expected operators/scoring, server ORDER BY/LIMIT and composed relational filters. Execute both helper and direct documented LINQ examples.
- Cover every searchable field, case behavior, multiple tokens, nullable contacts, punctuation in identifiers/contact data, quotes/parser-like input treated as text, no matches, blank-input validation, active defaults/inactive opt-in, stable pagination and tie-breaking. Test controlled relevance ordering, not exact floating-point score constants.
- Rename/update/deactivate customers and verify indexed results reflect committed changes. Verify exact customer-number lookup still uses its existing semantics.
- Apply all deployment migrations twice through EF and idempotent scripts; assert extension/index existence and execute ranked customer search. Check snapshots have no pending changes; test index-only rollback/reapply on disposable data.
- Run `dotnet test tests/DERP.Customers.Tests`, `dotnet test tests/DERP.Migrations.Tests`, then `dotnet test`. Review generated migration SQL in an isolated output directory.
- Do not start containers, install packages, change configuration, run destructive test fixtures, or alter any database during planning. Only this markdown plan has been changed.
