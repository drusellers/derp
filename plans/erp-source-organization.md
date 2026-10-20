# ERP-oriented source organization

## Context

The flat `src/DERP.*` layout hides the ERP's business structure. Organize navigation around master data and end-to-end business processes without weakening existing module ownership.

Initial findings:
- Customers, Vendors, Inventory (item master), and Locations are explicitly shared masters in `AGENT.md`.
- Purchasing/Payables implement procure-to-pay; Sales/Receivables implement order-to-cash.
- `DERP.Accounting` coordinates both processes with GL and Stock; it cannot honestly belong to only one process.
- `DERP.Configuration` is database-backed application configuration, not a collection of ERP setup/master tables.
- Existing module assemblies and PostgreSQL schemas are meaningful boundaries worth preserving.

## Approach

Provisional: introduce physical grouping folders, keeping project/assembly names, namespaces, schemas, and behavior unchanged. Mirror groups in `derp.slnx`.

Recommended starting groups:
- `master-data`: Customers, Vendors, Inventory, Locations.
- `procure-to-pay`: Purchasing, Payables.
- `order-to-cash`: Sales, Receivables.
- `finance`: GL, Accounting (shared cross-process posting coordination).
- `supply-chain`: Stock, Planning.
- `platform`: Abstractions, Data, Configuration, IAM.
- `integrations`: EDI.
- `hosts`: Web, CLI, Migrations.

Do not create an empty configuration-data bucket or move setup entities out of their owning modules just to fill it. Clarify the intended meaning of configuration data before finalizing.

## Files to modify

To inventory after agreeing on scope:
- `src/DERP.*/` project directories.
- `derp.slnx` and project references in source/test `.csproj` files.
- `README.md`, `AGENT.md`, module README links, `docs/`, and other active path-based tooling.

## Reuse

- Preserve all existing module projects and their public APIs.
- Preserve `DERP.Accounting`'s existing SalesAccounting/PurchasingAccounting integration boundaries.
- Preserve `DERP.Configuration` and its existing .NET configuration-provider role.

## Steps

- [ ] Agree on grouping, master ownership, configuration meaning, and refactor scope.
- [ ] Inventory path-sensitive references and finalize the move map.
- [ ] Move existing projects into agreed groups and update solution/project/tooling references without semantic changes.
- [ ] Update active documentation and verify build/test/discovery behavior.

## Verification

- Compare solution project membership before/after.
- Restore and build the solution; run relevant tests (PostgreSQL tests only against disposable databases).
- Check active project references, documented commands, and relative documentation links for stale paths.

## Confirmed direction and further findings

- User selected shared master data, a clear distinction between business setup and technical configuration, and consideration of module-boundary changes.
- `DERP.Accounting` already has separate SalesAccounting/PurchasingAccounting partial classes and separate AccountingSession/PurchasingSession transaction boundaries. This makes process-specific orchestration assemblies a plausible improvement rather than just moving a shared catch-all.
- Accounting currently references both processes and all relevant masters, GL, and Stock. CLI references Accounting; Accounting integration tests reference Accounting, Planning, and Migrations.
- Existing source and test project references use both slash styles; path updates must handle both.
- `mise.toml` embeds Web, CLI, and Migrations paths.
- Tests can stay physically flat to avoid expanding the source-navigation change unnecessarily.

## Open decisions

- Split Accounting into process-specific assemblies now, or retain it and organize internally?
- Represent business setup through an ownership/navigation guide now, or extract actual setup entities? Inspect existing setup types before deciding; do not invent new persistence modules.
