# DERP.DataLoader

## Resource discovery and classification

`GET /api/resources` describes the existing version-1 JSON directory loader by resource and supported field subset, including validate/preview/run, prerequisites and trusted-admin scope. Both masters and configuration use this adapter; classification never implies import support. There is no HTTP upload, Parquet/YAML adapter, implicit deletion or company-wide export/restore contract. See [data classification](../../../docs/data-classification.md); domain validation and the loading rules below remain authoritative.

Warehouses accept an optional `address` object (`name`, `line1`, optional `line2`, `city`, `region`, `postalCode`, two-letter `countryCode`). Omission preserves the address; explicit null clears it. Complete normalized addresses enable simulated freight; no address is invented for legacy warehouses. V23 MAIN has a fictional demonstration address.

See [vendor/item flat pricing](../../../docs/vendor-item-pricing.md) for required sourcing links, default/override semantics, preferred suppliers and demo-value review.

Customer/vendor inputs now accept optional `paymentTermCode` and `creditLimit`. Codes must already exist in shared PaymentTerms; omitted fields preserve financial settings, null is rejected. New masters always receive PREPAY / zero credit defaults. Financial overrides require their resource-specific setup permissions, are batch-planned and commit with all other setup. V23 explicitly uses PREPAY only. See [payment terms and credit](../../../docs/payment-terms-and-credit.md).

Reusable .NET 10 DLL for the [version-1 data-directory contract](../../../test-data/test-companies/README.md).
No CLI/host dependency, migration runner, database creation or automatic seed behavior.

## CLI quick start

From the repository root, with Docker running:

```sh
mise run init
mise run cli -- data-load validate test-data/test-companies/v23/data --json
mise run cli -- data-load preview test-data/test-companies/v23/data --json
mise run cli -- data-load run test-data/test-companies/v23/data --actor demo-loader
mise run web
# http://localhost:5263
```

`validate` and help need no database/actor. `preview` needs a connection but no write actor.
`run` requires an explicit actor and a migrated database. The mise CLI wrapper selects this worktree's
database (or `DERP_DB`); direct CLI uses `--connection` / `ConnectionStrings__Derp`.
The actor is an audit label, **not authentication**. This is trusted database administration.

All commands take an optional directory (default `./data`) containing `manifest.json`, not a company
code or arbitrary JSON file. The directory's parent folder must match manifest/profile companyCode.
There is no recursive discovery. Loading v23 creates setup only: no stock, opening balances or transactions.

## Modes and patch semantics

`preview` and `run` accept `--mode upsert|insert-only|update-only` (default `upsert`).

| Mode | Missing key | Existing key |
| --- | --- | --- |
| upsert | Insert | Update supplied editable fields |
| insert-only | Insert | Skip unchanged, regardless of input differences |
| update-only | Skip | Update supplied editable fields |

The policy applies to customers, vendors, items, warehouses, accounts, supplier pairs and each of the
seven required posting configuration keys plus any supplied optional sales or purchase charge roles. Skips have explicit reasons; identical eligible records are
`Unchanged` and retain UUIDs, audit timestamps and concurrency versions. Records not in the input
are never deleted or changed. Keys match exactly; the file contract requires canonical uppercase master
keys. UUIDs are assigned internally; inputs cannot renumber/recreate persisted identities.

Omitted optional contact/description fields preserve existing values; explicit null clears them.
For new records both mean no value. Blank optional text is normalized by its domain.
Required fields apply to eligible records. Stocking unit and GL account type cannot change; an
eligible incompatible update fails the load. Packaged measurement profiles are untouched.

## Validation and resolution

Offline validation checks JSON duplicates/unknown fields/required values/types, exact numeric(19,4)
prices from raw number tokens, key/enum/field constraints, manifest completeness/dependency order,
unique keys/pairs and dataset-contained references. It returns source file/path/key diagnostics.
Malformed datasets are rejected even if a selected mode might later skip a record.

Files must be unique plain .json filenames relative to the selected directory; no absolute paths,
parent/subdirectories, manifest self-reference or symlinked manifest/entries. Unlisted files are
ignored. `$schema` is editor metadata only and is **never fetched**. Runtime validation uses C#
and domain constraints, not a network schema engine or Python dependency.

Each database attempt resolves existing targets in **seven batched reads** at its beginning:
configuration (including selected/global scopes and soft-deleted keys), customers, vendors, items,
warehouses, accounts (including retained configured roles), and supplier links. The pure
`RecordResolver<T>` indexes those results once; all public-key/reference planning uses those maps.
No database lookups occur inside planner row loops. Domain writes perform bounded batch revalidation,
not N+1 queries: configuration uses one batch lookup/save; supplier setup uses three batch reads/save.

The planner validates the actual state left by skipped/applied records. It never silently creates
missing parents against the selected mode. Active supplier eligibility, immutable fields and actual
posting-account roles/types/distinctness/cash agreement are rechecked. Missing update-only posting
keys are reported as not configured (`postingReady: false`), not silently inserted.

## Atomicity and preview

The loader owns one PostgreSQL SERIALIZABLE transaction and fresh audited module contexts.
Every stage saves inside that transaction, in manifest dependency order. No business inserts use
raw SQL. Supplier writes use `SupplierItemSetup.SetInTransaction`, preserving Purchasing guards
and vendor/item authorization without committing independently.

Any validation/write/authorization/cancellation failure before commit rolls back **all** row changes,
including earlier configuration saves. PostgreSQL sequences can still have gaps. Recognized
serialization/deadlock/unique-key races retry the whole attempt up to three times with fresh contexts
and newly resolved maps. Network/ambiguous commit failures are not automatically retried: an explicit
unknown-outcome error asks you to inspect the target. This is not an immutable import receipt system.

Preview uses the same change planner with a read-only repeatable-read snapshot, no saves, command row
locks or sequence consumption. `committed: false` and proposed IDs/counts are advisory, not reservations.
Execution always replans current data; IDs shown for proposed new records are not guaranteed.
Default CLI preview and run output use colored change totals and posting-account numbers/source
scopes. Preview labels proposed inserts/updates; run labels committed inserts/updates and confirms
that the load was saved atomically. Add `--detailed` to either command for individual public-key
actions and skip reasons. Unchanged records stay in the summary rather than flooding the action list.
No UUIDs or nested JSON are shown; `--json` always returns the full structured result, unaffected by
`--detailed`.

```sh
mise run cli -- data-load run test-data/test-companies/v23/data --actor demo-loader --detailed
```

Results contain company metadata, mode/scope, committed flag, per-record changes/skip reasons, per-type
counts and resolved posting roles. A failed load never reports attempted changes as committed.
Default validation output is a human-readable company/file/count report; failures group field/key diagnostics by file. Interactive terminals use green success, red errors, cyan headings and yellow diagnostic warehouses. Redirected output and `NO_COLOR` remain plain. `--json` retains machine-readable results and structured diagnostics on stderr; successes go to stdout. Expected validation
errors exit 2; missing connection/actor and general error conventions match existing CLI commands.
Unknown commit outcomes exit 5. Cancellation before commit exits 130.

## Posting mappings

Dataset posting roles write these existing host-wiring keys with **public GL account numbers**, not UUIDs:

- `Sales:Accounts:Receivables`, `Revenue`, `Cash`; optional `ShippingRevenue` (Revenue) and `TaxPayable` (Liability). Omitted optional mappings are untouched; explicit null is rejected. Supplied roles must be active and distinct. V23 supplies all five sales roles using dedicated shipping/tax accounts.
- These optional roles are the existing `sales-shipping` / `sales-tax` bindings in the sales-posting FDD and settings screen; this loader extension adds no new configurable behavior or questionnaire version.
- `Purchasing:Accounts:Inventory`, `ReceivedNotInvoiced`, `Payables`, `Cash`; optional `FreightExpense` and `PurchaseTaxExpense` (both active distinct Expense accounts). Omission leaves configuration untouched; null, wrong types, inactive or shared accounts are rejected. V23 supplies `6100` for inbound freight and `6200` for nonrecoverable purchase tax.
- Purchase charge mapping notes: these are the existing `purchase-freight-expense` / `purchase-tax-expense` bindings in purchase-invoice-charges FDD v1 and `/settings/purchase-invoices`. They expense actual vendor-billed charges on invoice posting, not recoverable tax, tax calculation or landed-cost allocation. This loader extension introduces no new policy or questionnaire version.

Global/default scope is used unless `--environment NAME` is explicit; no environment is inferred.
Existing inactive/soft-deleted keys count as existing for mode selection; eligible updates restore
them through `DerpConfigurationStore`. Other scopes and unrelated key metadata are left alone.
Returned mappings show selected/global fallback sources. Both workflows must share Cash.

This is host configuration of existing process constructor inputs—not new domain setup tables,
company/currency persistence, or a generic ERP configuration catalog. Environment variables and host
command-line providers can override database values; `postingReady` validates database scope resolution,
not the effective settings of an already-running host.

## Library composition

`DataDirectoryReader.ReadAsync` is the standalone offline entry point.
Construct `DataLoader` with a caller-owned `NpgsqlDataSource`, clock, current actor and
`IOperationAuthorizer`; call `PreviewAsync` or `LoadAsync` with directory and optional `LoadOptions`.
The loader disposes its own contexts/connection/transaction, not the supplied data source.

The general master/config load is a trusted database administration boundary; the authorizer is used
for supplier setup's resource permissions, not a new universal master-data authorization layer.
The CLI supplies its existing trusted-local authorizer. Do not expose this DLL as a public upload API
without designing authentication/authorization, resource limits and import security.

## Checks

```sh
mise run test -- tests/DERP.DataLoader.Tests
mise run test -- tests/DERP.CLI.Tests
mise run test -- tests/DERP.Accounting.Tests
mise run test
```

Database tests create/migrate/drop unique disposable databases using the existing migrations-test
connection override; never load the example over a production database.
