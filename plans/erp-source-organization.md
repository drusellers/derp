# ERP-oriented source organization

## Context

The flat `src/DERP.*` layout hides the ERP's business structure. Make shared masters, setup ownership, and end-to-end processes visible while preserving module-owned documents and database boundaries.

Confirmed with Dru:
- Centralize shared masters, including Customers and Vendors.
- Distinguish technical configuration from business setup.
- Split the existing Accounting integration assembly into process-specific coordinators.
- Use a configuration-data navigation guide, not a generic setup assembly.

The working tree contains substantial existing tracked and untracked work, including purchasing CLI and pg_search changes. Preserve it in place during relocation; do not reset, overwrite, or omit untracked source files.

## Approach

### Target source tree

```text
src/
  master-data/
    DERP.Customers/
    DERP.Vendors/
    DERP.Inventory/          # existing item master; no rename in this change
    DERP.Locations/
  configuration-data/
    README.md               # business setup map, not another assembly
  procure-to-pay/
    DERP.Purchasing/
    DERP.Payables/
    DERP.ProcureToPay/       # extracted PurchasingAccounting orchestration
  order-to-cash/
    DERP.Sales/
    DERP.Receivables/
    DERP.OrderToCash/        # extracted SalesAccounting orchestration
  finance/
    DERP.GL/
  supply-chain/
    DERP.Stock/
    DERP.Planning/
  platform/
    DERP.Abstractions/
    DERP.Data/
    DERP.Configuration/     # technical .NET configuration provider
    DERP.IAM/
  integrations/
    DERP.EDI/
  hosts/
    DERP.Web/
    DERP.CLI/
    DERP.Migrations/
```

Mirror the physical grouping in `derp.slnx`. Keep tests physically flat and retain existing test project names, including `DERP.Accounting.Tests`, to avoid unnecessary test-suite churn. Existing source assemblies/namespaces stay unchanged except for the explicitly split Accounting assembly.

### Split process orchestration, not document ownership

Retire `DERP.Accounting` after extracting its existing files:

| New assembly / namespace | Existing files from `src/DERP.Accounting/` |
| --- | --- |
| `DERP.OrderToCash` | `SalesAccounting.cs`, `AccountingSession.cs`, `AccountingDecisions.cs` (except shared exception), `SalesProcess.cs` (except shared descriptor), `OrderWorkflow.cs`, `OperationPreviews.cs`, `SalesFulfillment.cs` |
| `DERP.ProcureToPay` | `PurchasingAccounting.cs`, `PurchasingSession.cs`, `PurchasingDecisions.cs`, `PurchaseOrderWorkflow.cs`, `PurchaseReceiving.cs`, `PurchasingSchedules.cs`, `PurchasingReports.cs`, `VendorInvoicing.cs`, `VendorSettlement.cs` |

Keep the public coordinator class names `SalesAccounting` and `PurchasingAccounting`, existing account records, and operation APIs. Change their namespaces to match the new assemblies and update consumers. No compatibility facade is required for this learning repository.

Extract the genuinely shared `ProcessOperation` descriptor (currently in `SalesProcess.cs`) and `OperationBlockedException` (currently in `AccountingDecisions.cs`) into `DERP.Abstractions`, alongside existing decision contracts. Both processes use them; neither should depend on the other. Do not introduce a common workflow runtime or unify their transaction sessions.

Give each coordinator only its required module references: OrderToCash references Sales/Receivables and their shared masters/Stock/GL/platform needs; ProcureToPay references Purchasing/Payables and their shared masters/Stock/GL/platform needs. Neither references the other process's document modules. Explicit references are preferred for directly used contracts and types.

Update friend-assembly permissions: Sales grants internal access to OrderToCash, Purchasing and Payables to ProcureToPay, and Stock to both. Preserve any other legitimate friend declarations. This is necessary for the existing transaction-aware posting and persistence guard boundaries.

Preserve database schemas, migration IDs/snapshots/history, graph IDs/versions, evidence payloads, transaction isolation/locks/retries, authorization, rounding, idempotency, and CLI behavior. No new migrations or business features.

### Configuration-data ownership

Add `src/business-configuration/README.md` distinguishing:
- Shared master identities: Customers, Vendors, item master, Locations.
- Current posting setup: `AccountingAccounts` in OrderToCash and `PurchasingAccounts` in ProcureToPay; currently explicit constructor inputs, not persisted setup tables.
- Existing supplier/item lead times: Purchasing-owned inputs maintained through `PurchasingAccounting.SetSupplierItem`; document actual entity paths discovered during implementation.
- Existing units/measurement rules: Inventory-owned; do not detach them from item invariants.
- Future payment terms/credit policy: Receivables/Payables ownership as appropriate; fiscal calendars/periods: GL ownership. Mark these as future, not implemented capabilities.
- Technical application configuration: `platform/DERP.Configuration`; it is not a generic business-setup repository.

Business setup lives with its owner; the guide provides a single place to discover it. Do not create empty placeholder projects or move setup entities merely to fill the navigation folder.

## Files to modify

- All existing `src/DERP.*/` directories relocate per the map, including current untracked source additions; do not carry generated `bin/obj` outputs into the intended source change.
- `src/DERP.Accounting/` files split as above; create the two coordinator `.csproj` files and focused READMEs.
- `src/platform/DERP.Abstractions/`: extracted shared operation contract/exception files.
- `derp.slnx`: grouped paths; replace Accounting with both process projects.
- Source/test `.csproj` project references: handle existing forward-slash and backslash paths.
- `AssemblyInfo.cs` in Sales, Purchasing, Payables, Stock: friend assembly updates.
- CLI consumers, especially `PurchasingCliHost.cs`, `PurchasingCommands.cs`, `PayablesCommands.cs`, and `CliApp.cs`: namespaces/shared exception handling and references.
- `tests/DERP.Accounting.Tests/*.cs`: explicit process/abstractions imports; tests currently resolve old types through their enclosing namespace.
- `tests/DERP.Web.Tests/DerpWebApiTests.cs`: `GetWebProjectPath` currently hardcodes `src/DERP.Web`; update to `src/hosts/DERP.Web`.
- `mise.toml`: Web, CLI, migration task paths.
- `README.md`, `AGENT.md`, module READMEs, and active `docs/` references/commands, including `docs/cli-purchase-to-pay.md` and database migration guides. Relocation adds a directory level to module-to-root links.
- New `src/README.md`: source map and dependency/placement rules; new `src/business-configuration/README.md`: setup map.
- Inspect tracked/untracked tooling and build inputs for additional path dependencies before moving. Historical plans may retain old paths when clearly historical; do not rewrite prior planning work blindly.

## Reuse

- Existing `SalesAccounting` / `PurchasingAccounting` partial classes, operation APIs, and independent session implementations in `src/DERP.Accounting/`.
- Existing decision/authorization contracts in `src/DERP.Abstractions/`; add only the two shared types already used by both processes.
- Existing transaction-aware Stock posting boundary and module persistence guards; adjust assembly access, not semantics.
- Existing `DERP.Configuration` provider and precedence rules remain untouched.
- Existing Accounting integration, decision-contract, purchasing-safety, fulfillment/planning, CLI, and migration tests remain the regression suite; no duplicate test harness.

## Steps

- [x] Record the current dirty-tree baseline, inventory path-sensitive files and direct dependencies, and preserve all existing work before relocation.
- [x] Relocate existing projects into the target groups; update solution structure, project references, tasks, Web test content-root discovery, and relative runtime content paths without changing behavior.
- [x] Extract shared operation types into Abstractions; split Accounting into OrderToCash and ProcureToPay, update friend access, CLI/tests/imports, and remove obsolete Accounting project references.
- [x] Add the source/setup ownership guides, split the Accounting README by process, and update active documentation links and commands.
- [x] Verify source/solution membership, dependency boundaries, builds, tests, documented entry points, and preservation of pre-existing changes.

## Verification

- Before/after solution membership: existing 20 source projects become 21 (Accounting replaced by two); all existing test projects remain included.
- Run `dotnet restore`, `dotnet build`, and `dotnet test`. Use only disposable PostgreSQL test databases per current test documentation; report unavailable dependencies rather than treating skipped DB tests as passed.
- Specifically run Accounting integration/safety/decision/fulfillment/planning tests, CLI tests (including current purchasing additions), Web tests, Stock tests, and migration tests. Preserve rollback, retry/idempotency, archived graph rendering, and shared preview behavior assertions.
- Smoke-test `mise run cli -- --help`, CLI `gl --help` and `edi --help`, and the purchasing/payables help commands found in the current CLI. Start Web and check `/livez` and `/api` when local dependencies are available.
- Generate migration review SQL through the relocated runner into a temporary artifact; verify ordering/content is unchanged apart from intentional pre-existing work. Do not apply migrations as part of this structural refactor.
- Check every project reference resolves and both new process assemblies build independently without references to each other or the opposite process's document modules.
- Search active files for obsolete `src/DERP.*`, backslash equivalents, `using DERP.Accounting`, old project references, and `InternalsVisibleTo("DERP.Accounting")`. Allow the retained test namespace/project name and explicitly historical text.
- Validate relocated module-to-root links and YAML/content copying, confirm Web test root lookup succeeds, and review the diff for accidental business-rule/migration changes or lost dirty-tree content.
