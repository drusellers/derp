# Test companies and reusable setup data

## Context
Add named example companies to reason about and test DERP. The first is `v23`, an online t-shirt retailer. Each company owns a `data/` directory that will establish a reusable ERP loading convention.

## Findings
- `tests/` currently contains .NET test projects, not business datasets.
- Domain setup belongs to owning modules; `src/business-configuration/README.md` documents that distinction.
- Master records use stable UUIDs plus editable public keys. Stock and accounting documents must use supported posting boundaries, not direct fixture inserts.
- No company dataset convention has been selected yet.

## Approach
- Files and documentation only; no importer, database writes or new runtime projects.
- Use pretty-printed camelCase JSON, string enums and JSON numbers for prices, matching existing CLI conventions. JSON is chosen explicitly for jq review.
- Include masters, chart of accounts, posting-account mappings and supplier/item lead times; no transactions or opening balances.
- Keep company examples in `test-data/test-companies/`, separate from .NET test projects.
- DERP currently supports one company per database: these folders are alternative datasets, not a new persisted Company entity or multi-tenancy implementation.
- Posting-account mappings are constructor inputs, not DERP.Configuration rows. Keep company profile metadata separate from persisted master/setup records.
- Version 1 uses `data/manifest.json` with `formatVersion: 1`, company code and an explicit file/type inventory in dependency order. Record collections use objects containing an `items` array; all documents support an optional `$schema` editor hint. Versioned Draft 2020-12 schemas live in `test-data/schemas/v1/`; company profile and posting mappings keep their named fields.
- Use explicit public keys (`number`, location `code`) instead of baked-in database UUIDs. Supplier items reference `vendorNumber`/`itemNumber`; posting mappings reference account numbers. Future loaders resolve keys to UUIDs before invoking domain operations; these are portable input documents, not EF entity dumps.
- Document types/required fields, unique keys, optional nulls, enum values and precision. Reject duplicate keys, unknown format versions and unresolved references in the future loading contract. No implicit destructive resets or renumbering; repeat-load/update policy is deferred until importer design.
- v23 initially buys finished printed shirts: two designs × two colors × S/M/L = 12 EA SKUs, three fictional customers, two finished-shirt suppliers, two flat locations and lead times covering every SKU. Size/color/design are encoded in SKU/name/description, not invented ERP variant fields.
- Include a small chart: Cash, AR, Inventory, Received Not Invoiced, AP, Owner Equity, Sales Revenue and Operating Expenses. Map both workflow account records to those accounts, sharing Cash. All records initially active where supported; items have no active flag. Use synthetic contacts with reserved example domains.
- Document all three desired v23 sourcing models: purchased finished goods now; in-house printing and print-on-demand/supplier fulfillment later. Do not invent manufacturing, dropship, e-commerce integration, taxes or COGS functionality.
- No balances, stock quantities, costs masquerading as standard prices, payment terms, fiscal periods, credentials or technical runtime configuration. USD is a documented example assumption, not newly persisted currency support.

## Files to modify
New:
- `test-data/test-companies/README.md`: version-1 contract, file/field reference, loading boundaries and jq review/validation examples.
- `test-data/test-companies/v23/README.md`: business story, setup summary, assumptions and three-model roadmap.
- `test-data/test-companies/v23/data/manifest.json`
- `test-data/test-companies/v23/data/company.json`
- `test-data/test-companies/v23/data/customers.json`
- `test-data/test-companies/v23/data/vendors.json`
- `test-data/test-companies/v23/data/items.json`
- `test-data/test-companies/v23/data/locations.json`
- `test-data/test-companies/v23/data/accounts.json`
- `test-data/test-companies/v23/data/posting-accounts.json`
- `test-data/test-companies/v23/data/supplier-items.json`
Existing:
- `README.md`: add a focused link to example companies without disturbing pending edits.
- `src/business-configuration/README.md`: link domain-owned setup to the example dataset.
No runtime code, projects, migrations or test-project changes.

## Reuse
- `src/business-configuration/README.md`: business setup ownership.
- `src/master-data/DERP.{Customers,Vendors,Inventory,Locations}/Entities/`: existing constructors, names, key normalization, contact fields and price/unit constraints.
- `src/subsystems/fms/DERP.GL/Entities/Account.cs`: account types and field limits.
- `src/operations/DERP.SalesOperations/SalesAccounting.cs`: `AccountingAccounts(Receivables, Revenue, Cash)`.
- `src/operations/DERP.PurchasingOperations/PurchasingAccounting.cs`: `PurchasingAccounts(Inventory, ReceivedNotInvoiced, Payables, Cash)`.
- `src/subsystems/pms/DERP.Purchasing/Entities/PlanningInputs.cs`: supplier-item lead times, integer calendar days in 0–3650; future loading through `PurchasingAccounting.SetSupplierItem`.
- `src/hosts/DERP.CLI/README.md`: camelCase JSON/string-enum conventions. Existing CLI does not load these datasets; do not imply otherwise.

## Steps
- [x] Document the version-1 JSON contract and folder layout in `test-data/test-companies/README.md`.
- [x] Add v23's narrative, manifest and coherent master/accounting/planning setup files.
- [x] Link datasets from the root README and business setup guide; document future sourcing models and loading limitations.
- [x] Validate JSON, keys, references, field constraints and documentation links; review the scoped diff.

## Verification
- Run `jq -e .` on each JSON file and check the manifest's files all exist and contain the documented object/array shapes.
- Use jq assertions (documented as copy/paste commands) for unique public keys and vendor/item pairs, 12 SKUs, nonnegative prices with at most four decimals, EA units, valid active flags/account enums, and integer lead times in 0–3650.
- Assert every supplier-item reference resolves, every SKU has supplier coverage, and every posting role resolves to an active account of the correct type; Cash must agree between workflows.
- Review required fields, public-key syntax and domain length limits against existing entities. Check all new Markdown links and `git diff --check` for changed paths.
- Run the Python schema regression tests documented in `test-data/test-companies/README.md`. No PostgreSQL or .NET test run is needed for data/schema/documentation-only changes; do not claim executable loading or runtime schema validation exists.
- Preserve all pre-existing worktree changes (source reorganization is already in progress).

## Confirmed preferences
- Dataset files and standard only; executable loading deferred.
- JSON for jq-friendly inspection.
- Include supported accounting and planning setup, not sample transactions.
- Start with purchased finished shirts; explicitly retain all three sourcing models on v23's roadmap.
