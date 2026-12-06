# JSON data-directory loader

## Context
- Add a reusable DLL that owns the `data/` directory convention, JSON parsing/validation and dependency-ordered database loading. `DERP.CLI` exposes it under `data-load`; the library must not depend on CLI.
- Existing `test-data/test-companies/README.md` and `test-data/schemas/v1/` define format version 1; `test-data/test-companies/v23/data/manifest.json` is the first real input.
- Inputs cover descriptive company metadata, customers, vendors, items, locations, GL accounts, posting-account mappings and supplier/item calendar-day lead times. No opening balances or transactions.
- Current files explicitly defer an importer and repeat-load/conflict policy. Existing uncommitted interface/init work must be preserved.

## Approach
- Proposed project: `src/integrations/DERP.DataLoader`, plus NUnit tests. Own portable input DTOs, strict parser, directory/manifest handling, validation, load orchestration and structured results.
- Reuse the version-1 contract rather than inventing another seed format. Public keys in input resolve to stable database UUIDs.
- Validate the complete dataset before database writes. Reject unsupported versions, unknown fields, duplicate JSON properties/public keys/pairs/types/paths, unsafe paths, invalid exact decimal values and unresolved references.
- Use module constructors/methods, shared auditing and existing database configuration; supplier-item writes must respect Purchasing's supported boundary. No raw SQL business inserts, database reset, migrations or web-startup seeding.
- Keep CLI responsible for arguments, connection/actor composition, output and exit codes only.
- Confirmed: support explicit `insert-only`, `update-only` and `upsert` modes; all-or-nothing database load; persist posting-account mappings into existing Sales/Purchasing configuration keys so CLI/Web can post immediately.
- Existing `SetSupplierItem` owns a separate SERIALIZABLE transaction through internal `PurchasingSession`; nesting calls from the loader cannot provide dataset atomicity. Extract/reuse a small transaction-aware supplier setup boundary rather than bypass Purchasing's save guards or granting the loader friend-assembly access.
- GL account number/type and item stocking unit have no mutation methods; matching public keys retain UUIDs. Incompatible immutable values fail for records eligible for update; insert-only skips existing records without trying to change them.
- `DerpConfigurationStore` and shared CLI connection/actor/error composition can be reused; configuration saves enlist in the supplied context's transaction.
- Confirmed mode semantics: default `upsert`; `insert-only` skips existing targets; `update-only` skips missing targets. Skips are reported, not errors, but final references/invariants must still hold. Apply the same policy to masters, supplier links and individual posting configuration keys.
- Confirmed optional-field updates: omission preserves existing values; explicit null clears. Preserve property presence in DTOs rather than collapsing missing/null during deserialization. Required fields remain authoritative for eligible records.
- `DerpConfigurationStore.SetAsync` saves through its supplied context without opening a separate transaction, so it can participate in the loader transaction. Precheck the selected mode using `IgnoreQueryFilters` so inactive/soft-deleted keys count as existing; updating restores them using store behavior.
- Existing master constructors/methods cover creation, rename, contacts, active state, description and standard price. Merge omitted contact fields with stored values before calling the all-fields `UpdateContact` method. Preserve item measurement profiles and unrelated fields/tables.
- Manifest lists all eight types exactly once. Offline validation uses the dataset itself; database preflight must additionally evaluate actual retained/skipped rows and effective posting mappings, not blindly trust the JSON's proposed values.

### DLL and directory contract
- Build `DERP.DataLoader` as a .NET 10 class library under integrations, referencing the required master/GL/Configuration modules, ProcureToPay and shared abstractions/data. No dependency on hosts, migrations or CLI; no generic plugin/import framework.
- Public intent-level entry points: validate a directory offline, preview against a database, and load. Accept a directory path, defaulting to `./data`; examples use `test-data/test-companies/v23/data`. Require that directory's `manifest.json`; no recursive discovery, arbitrary JSON import or inferred company selection. Retain folder/company/profile agreement from version 1.
- Split cohesive code into input DTOs, `DataDirectoryReader`, `DataSetValidator`, mode/change planning, load session and `DataLoader` orchestration. Return structured diagnostics with file/record/property/public key, per-type inserted/updated/unchanged/skipped counts and skip reasons, company metadata and resolved posting mappings. Do not echo connection secrets or contact payloads.
- Use System.Text.Json with case-sensitive, strict known fields, required/null/type checks and duplicate-property detection at every object depth. Treat `$schema` solely as optional document metadata. Implement runtime contract validation in C# with domain constants/constructors; do not add a schema-fetching engine or depend on Python at runtime. Keep runtime/schema parity covered by fixtures/tests.
- Read each listed file once into a validated, immutable in-memory dataset, preserving optional-field presence. Require all eight known types exactly once and valid dependency order (company first, then all independent masters/accounts in any order, then referencing posting/supplier setup). Honor valid manifest ordering, not incidental filesystem ordering.
- Reject absolute/parent/subdirectory paths, manifest self-reference, duplicate resolved paths, missing/non-regular files and symlinked manifest/entries that could escape the selected directory. Ignore unlisted files. Do not resolve or fetch `$schema` references.
- Validate raw price number tokens exactly before decimal conversion so excessive precision cannot silently round into range; no double arithmetic. Enforce documented keys, enum strings, lengths, required booleans, integer lead times, uniqueness and dataset-contained references.
- Company/currency remain descriptive returned metadata, not persisted Company/multi-currency entities. No automatic data loading in `init` or Web.

### Mode semantics and effective data
| Mode | Target missing | Target exists |
| --- | --- | --- |
| `insert-only` | Create | Skip, report existing |
| `update-only` | Skip, report missing | Update editable supplied fields |
| `upsert` (default) | Create | Update editable supplied fields |

- Match masters/accounts by public key; supplier links by resolved vendor/item UUID pair; configuration by normalized key plus exact selected scope. Never renumber, delete, recreate or remove records absent from the dataset.
- Omitted contact/description fields preserve existing values; explicit null clears. For creation, omission/null means no value. Required fields apply to eligible records, using existing domain methods and normalization. Compare effective values first so unchanged reruns do not advance audit/version fields.
- Plan all changes against one database snapshot before saving anything; validate actual retained/skipped rows, not just proposed input. Enforce immutable item units/GL types for updates, active supplier vendor eligibility and posting role types/active status/distinctness required by existing process coordinators.
- A skipped missing parent can make an eligible dependent insert/update impossible: fail with a clear reference diagnostic and roll back, never silently create the parent contrary to mode. A skipped dependent needs no invented parent or business write. Missing configuration keys skipped by update-only are reported as not configured, not implicitly inserted; do not claim posting-ready setup.
- Map posting inputs to seven existing `Sales:Accounts:{Receivables,Revenue,Cash}` / `Purchasing:Accounts:{Inventory,ReceivedNotInvoiced,Payables,Cash}` keys, storing public account numbers through `DerpConfigurationStore`. Global scope by default; optional explicit `--environment` follows existing CLI semantics, never inferred from ASPNETCORE_ENVIRONMENT. Include inactive/soft-deleted keys in existence checks; eligible updates restore them through the existing store. Preserve unrelated metadata where possible.
- Validate resulting configured roles, including retained insert-only keys, and report environment/global fallback or missing roles honestly. Both cash roles must agree when configured together; do not mutate other scopes. Host environment/command-line providers can still override database settings; document that this is not proof of the running host's effective configuration.

### Atomic database orchestration
- Loader owns fresh module contexts sharing one Npgsql connection and SERIALIZABLE transaction, with a common `AuditingSaveChangesInterceptor` using caller-supplied actor/clock. Use EF transaction enlistment and register ParadeDB for search-enabled contexts; no EF per-command auto-retry strategy inside the transaction.
- Apply eligible independent masters/accounts before referencing setup, saving stages only inside the same uncommitted transaction. Configuration store saves join that transaction. Commit only after all stages/invariants succeed; cancellation/conflict/failure leaves no partial row changes (PostgreSQL sequences may still have gaps).
- Extract a small `SupplierItemSetup` service in ProcureToPay. Keep one shared rule implementation used by existing `PurchasingAccounting.SetSupplierItem` and a caller-owned-transaction entry point. The public transaction-aware entry point builds only the needed audited/enlisted contexts, requires an active transaction, enforces authorizations for vendor/item, validates active vendor/existing item and lead time, and never commits the caller transaction. Keep Purchasing's internal planning-write gate scoped inside this trusted boundary; do not expose a public bypass or add loader `InternalsVisibleTo` privileges.
- DLL accepts explicit data source, actor, clock and authorizer. CLI supplies its existing trusted-local authorization policy; actor is not authentication. No stored procedures/raw SQL business inserts or CLI subprocess calls.
- Bounded whole-operation retries for recognized serialization/deadlock/unique-key races use fresh contexts and recompute the change plan from the already validated input. Do not retry arbitrary failures or ambiguous commit/network errors. Report those as an unknown outcome requiring inspection/rerun; identical upsert reruns converge without duplicate identities, not a new immutable import-receipt system.
- Database preview uses the same mode/change planner in a read-only repeatable-read snapshot, with no saves, row locks, audit mutations or sequence consumption. Preview is advisory; execution replans/revalidates current data.

### CLI surface
```sh
mise run init
mise run cli -- data-load validate test-data/test-companies/v23/data --json
mise run cli -- data-load preview test-data/test-companies/v23/data --mode upsert --json
mise run cli -- data-load run test-data/test-companies/v23/data --actor demo-loader
mise run cli -- data-load run test-data/test-companies/v23/data --mode insert-only --actor demo-loader
mise run cli -- data-load run test-data/test-companies/v23/data --mode update-only --actor demo-loader
mise run web
```
- `validate` and all help are offline and require neither connection nor actor. Validation includes dataset references but cannot certify target database state.
- `preview` requires selected connection, not a write actor; `run` requires connection and explicit valid actor. Both accept mode and optional configuration environment. Reuse CLI output/error/exit conventions; validation/domain diagnostics must remain structured under `--json`. Failed transaction results never report attempted rows as committed.
- No HTTP loader endpoint, browser upload, automatic database creation/migrations or reset/seed task in this slice.

## Files to modify
- New `src/integrations/DERP.DataLoader/`: `.csproj`, DTOs, directory reader/validator, mode/change planner, session/orchestrator/results and README.
- New `tests/DERP.DataLoader.Tests/` NUnit project, fixtures and validation/load tests; reference existing migration tooling only from tests.
- New `src/operations/DERP.PurchasingOperations/SupplierItemSetup.cs`; refactor `PurchasingSchedules.cs` to delegate existing setup to the shared rule implementation. Update relevant module docs/tests. No migration or public bypass in PurchasingDbContext.
- New `src/hosts/DERP.CLI/DataLoadCommands.cs`; update `CliApp.cs`, `DERP.CLI.csproj`, CLI README and new `tests/DERP.CLI.Tests/DataLoadCommandTests.cs`.
- `derp.slnx`, `src/README.md`, root `README.md`, `AGENT.md`, `test-data/test-companies/README.md`, `test-data/test-companies/v23/README.md`, `src/business-configuration/README.md` and affected schema descriptions that still say initial-load only. Retain JSON v1 shapes; document patch/mode/config-persistence semantics explicitly.
- Existing worktree test wrapper: reuse `DERP_MIGRATIONS_TEST_POSTGRES_CONNECTION_STRING` for newly GUID-named loader-test databases and fixture-owned cleanup; no new fixed database or wrapper variable needed.

## Reuse
- `test-data/test-companies/README.md`: authoritative version-1 shapes, constraints, references and loading boundaries.
- `test-data/schemas/v1/`: trusted, versioned editor schemas; never fetch schemas from input `$schema` URLs.
- `test-data/test-companies/v23/data/`: first end-to-end fixture.
- `src/business-configuration/README.md`: business setup ownership.
- `src/operations/DERP.PurchasingOperations/PurchasingSchedules.cs`: supported supplier-item maintenance.
- `src/hosts/DERP.CLI/CliApp.cs`: `BindHost`, `Failure`, shared options, write actor checks and exit conventions. Offline validation must bind without `BindHost`'s connection requirement; follow `EdiCommands`' offline-host pattern.
- `src/hosts/DERP.CLI/WorkflowCliHelpers.cs`: existing trusted-local authorizer; `CliOutput.cs`: camelCase/string-enum JSON and human-readable rendering.
- `src/master-data/DERP.{Customers,Vendors,Inventory,Locations}/Entities/`: constructors, rename/contact/state/description/price methods and key/unit constants. Do not import EF entity dumps.
- `src/subsystems/fms/DERP.GL/Entities/Account.cs`: creation, rename/activate/deactivate; no type mutation.
- `src/platform/DERP.Configuration/Store/DerpConfigurationStore.cs`: transaction-participating writes/restoration; `ConfigurationKeys` for exact environment and key normalization.
- `src/operations/DERP.PurchasingOperations/PurchasingSession.cs`: fresh multi-context/audit/enlistment pattern. `src/subsystems/wms/DERP.Stock/StockOperations.cs`: precedent for transaction-aware domain composition, not a reason to extend friend-assembly privileges.
- `src/platform/DERP.Data/Auditing/AuditingSaveChangesInterceptor.cs`, EF `UseTransactionAsync` and ParadeDB registration for shared audit/concurrency and PostgreSQL behavior.
- `src/hosts/DERP.Migrations/ModuleContexts.cs`, existing CLI integration tests and `scripts/local-db.sh test`: migrated disposable PostgreSQL verification.

## Steps
- [x] Confirm repeat-load, failure/atomicity and posting-mapping behavior.
- [x] Inspect module construction, context/audit composition and transaction boundaries; identify reusable loading methods.
- [x] Implement strict offline directory parsing and full dataset validation in the DLL.
- [x] Extract/test transaction-aware supplier setup without weakening existing Purchasing guards or authorization.
- [x] Implement shared database change planning, read-only preview and atomic ordered loading with mode/skip/conflict reporting.
- [x] Add thin `data-load` CLI commands and library/CLI tests.
- [x] Update schema/loading documentation and verify v23 through the CLI.

## Implementation notes
- Review feedback incorporated: `TargetSnapshot.Read` batch-resolves targets once per attempt; pure `RecordResolver<T>` handles all planner lookups in memory. Tests assert exactly seven resolution SELECTs for both the original input and an input with 100 extra records.
- Supplier setup and configuration store each use bounded batch revalidation/writes, rather than per-row lookups. Existing standalone supplier behavior delegates to the same rules; no domain friend-assembly privileges were added.
- Verified `dotnet build` (zero warnings/errors), full worktree-isolated `mise run test`, seven Python schema tests in a temporary venv, and a real CLI validate/preview/load/unchanged-rerun/inquiry smoke against a uniquely named disposable migrated database. The smoke database was dropped; the workspace database was not seeded or reset.

## Verification
- Offline tests: v23; all required/unknown/null/type/enum cases; duplicate properties at every depth; duplicate keys/pairs; exact money boundaries and overprecision; missing/unresolved references; manifest completeness/dependency order/version/folder agreement; traversal, absolute paths, duplicate resolved paths, symlinks; `$schema` never causes I/O/network access. No schema package/runtime downloads.
- Disposable migrated PostgreSQL tests: v23's 3 customers, 2 vendors, 12 items, 2 locations, chart, supplier links and seven posting keys; correct UUID references, audit actor and public account numbers. Company profile must create no company/currency row. Verify existing CLI/Web mapping resolution reads loaded configuration.
- Mode matrix across every persisted type: insert-only leaves existing values untouched; update-only creates nothing missing; upsert inserts/updates; unchanged reruns retain UUIDs/audit versions; omitted optional values preserve and null clears; inactive/soft-deleted configuration scope behavior; immutable mismatch aborts only eligible updates; unrelated records/profiles remain intact.
- Validate actual post-mode relationships: skipped parent/missing dependent errors, retained account type/active/cash-role conflicts, supplier vendor inactive after mode application, missing update-only configuration reported rather than invented.
- Atomicity tests deliberately fail a late supplier/config stage after earlier saves and assert all earlier inserts/updates roll back. Verify authorization denial, cancellation and concurrent loaders/race retries; preview never writes/locks/consumes sequence values and execution rechecks stale previews. Existing supplier setup regression tests remain green.
- CLI tests: offline help/validate without DB/env/actor; default upsert and explicit modes; invalid mode; connection/actor requirements; environment scoping; JSON diagnostic locations/counts/skip reasons and nonzero errors. End-to-end load v23 twice and inspect through existing CLI master/setup commands.
- Implementation commands: `dotnet build`, `mise run test -- tests/DERP.DataLoader.Tests`, CLI and Accounting test projects, then `mise run test` and `git diff --check`. Use only unique disposable test databases; no planning-time database changes. Preserve all existing worktree changes.
