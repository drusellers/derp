# Test companies

Named, fictional businesses for thinking through DERP and loading repeatable setup data with [DERP.DataLoader](../../src/integrations/DERP.DataLoader/README.md). Start with [v23](v23/README.md), an online t-shirt retailer.

These are business datasets, not .NET test projects. Each company lives in `<company-code>/`, with a business narrative in `README.md` and portable inputs in `data/`. DERP currently supports one company per database; these are alternative datasets, not multi-tenant Company records.

## Financial defaults

Customer/vendor records optionally include `paymentTermCode` (an existing normalized shared code) and `creditLimit` (nonnegative exact numeric(19,2)). Omitted fields preserve current financial setup; null is not allowed for these fields. New counterparties receive PREPAY / zero credit defaults in the same transaction. V23 explicitly sets Rebecca (0002) to NET30 / $500 credit and keeps Jeff, Charlie and both vendors on PREPAY / zero credit. Run `starter:payment-terms` before company loading to ensure PREPAY and NET30; the company loader defines no terms. See [payment terms and credit](../../docs/payment-terms-and-credit.md).

## Version 1 JSON contract

JSON is intentionally jq-friendly: UTF-8, two-space indentation, camelCase properties, string enums and numeric prices (not quoted amounts). Every file is an object and may include a `$schema` editor hint. Collection files wrap their records in an `items` array; metadata and posting mappings retain their named fields. No comments, duplicate JSON property names, database UUIDs, audit fields or concurrency versions. `$schema` is reserved document metadata, never an ERP field.

`data/manifest.json` is an object with required fields:

- `formatVersion`: integer `1`.
- `companyCode`: nonempty string matching the folder name and company profile.
- `files`: ordered array of `{ "type": "...", "path": "..." }` objects. Paths are unique filenames relative to `data/`, with no absolute paths or parent traversal. Types are unique and drawn from the table below. Include every listed type exactly once, in dependency order: profile, independent masters/accounts, then referencing setup.

| Type / conventional filename | Shape | Required fields |
| --- | --- | --- |
| `company` / `company.json` | Object | `code`, `name`, `description`, `currencyCode` (strings) |
| `customers` / `customers.json` | Object with `items` array | `number`, `name` (strings), `isActive` (boolean) |
| `vendors` / `vendors.json` | Object with `items` array | Same as customers |
| `items` / `items.json` | Object with `items` array | `number`, `name`, `stockingUnit` (strings), `standardPrice` (number) |
| `warehouses` / `warehouses.json` | Object with `items` array | `code`, `name` (strings), `isActive` (boolean) |
| `accounts` / `accounts.json` | Object with `items` array | `number`, `name`, `type` (strings), `isActive` (boolean) |
| `postingAccounts` / `posting-accounts.json` | Object | `orderToCash`, `procureToPay` (objects described below) |
| `supplierItems` / `supplier-items.json` | Object with `items` array | `vendorNumber`, `itemNumber`, `vendorItemNumber` (strings), `leadTimeDays` (integer), `unitPrice` (number); optional `isPreferred` (boolean) |

Customer/vendor optional fields: `contactName`, `email`, `phone` (string or null). Item optional field: `description` (string or null). On creation, omission/null means no optional value. On updates, omission preserves the stored value and explicit null clears it. Required fields cannot be null. Unknown fields are not extensions to the ERP model; revise the contract explicitly when needed.

### Field constraints and identity

- Master numbers and warehouse codes are unique within their collection, uppercase ASCII matching `^[A-Z0-9][A-Z0-9._-]{0,49}$`. Names are nonblank, trimmed, at most 200 characters. Customer/vendor contact names are at most 200, emails 320, phones 50 characters. Use synthetic contacts and reserved example domains.
- Account numbers are unique nonblank trimmed strings of at most 50 characters (GL does not impose the master-number character rule). `type` is exactly `Asset`, `Liability`, `Equity`, `Revenue` or `Expense`.
- `standardPrice` is a nonnegative selling-price default fitting numeric(19,4), at most 999999999999999.9999 with at most four decimal places. It is **not purchase cost or inventory valuation**. The loader validates raw number tokens exactly before decimal persistence, without binary floating-point arithmetic.
- `stockingUnit` matches `^[A-Z0-9][A-Z0-9._-]{0,9}$` and is immutable after creation. v23 uses `EA`; separate size/color combinations are separate items, not a new variants subsystem. Items have no active flag.
- Supplier/item pairs are unique; both public-key references must resolve. Lead times are calendar days, integer 0–3650. Flat unitPrice fits nonnegative numeric(19,4) in the item's stocking unit; vendorItemNumber is required trimmed text (maximum 100). At most one preferred vendor per item; omitted isPreferred preserves existing preference, new links default false. v23 uses explicit 1.0000 / DEMO-<item number> placeholders for buyer review, not quotes. See [vendor/item pricing](../../docs/vendor-item-pricing.md).
- Company fields are descriptive metadata, not an existing persisted Company entity. `currencyCode` is a three-uppercase-letter example assumption, not multi-currency configuration.

Use public keys in files, never preassigned database UUIDs. The loader batch-resolves public keys once at the start of each database attempt, before invoking domain behavior; relationships in PostgreSQL still target UUIDs. Input keys identify records, not permission to renumber persisted masters.

### Posting accounts

`posting-accounts.json` contains account-number strings:

- `orderToCash`: `receivables` (Asset), `revenue` (Revenue), `cash` (Asset); optional `shippingRevenue` (Revenue) and `taxPayable` (Liability). Optional roles cannot be null; omission leaves existing configuration untouched.
- `procureToPay`: `inventory` (Asset), `receivedNotInvoiced` (Liability), `payables` (Liability), `cash` (Asset); optional `freightExpense` and `purchaseTaxExpense` (both Expense). Optional roles cannot be null; omission leaves existing configuration untouched.

Every supplied role must resolve to an active account of the indicated type, distinct from other roles in the same process. Both cash roles must agree. These inputs map to `AccountingAccounts` and `PurchasingAccounts` constructor arguments after number-to-UUID resolution. They do not create persisted domain setup tables. Loading now explicitly writes the seven required and up to four optional existing `Sales:Accounts:*` / `Purchasing:Accounts:*` host-configuration keys with public account numbers (global by default, or an explicit environment scope), so CLI/Web can resolve the process constructor inputs. See [business setup ownership](../../src/business-configuration/README.md).

## Editor schemas and validation

Versioned [JSON Schemas](../schemas/v1) use Draft 2020-12. Every example includes a relative `$schema` reference, so schema-aware editors can offer completion, descriptions and validation without editor-specific configuration. Keep the `test-data/schemas/` and `test-data/test-companies/` layout when copying datasets.

Collection documents use this envelope (including items themselves):

```json
{
  "$schema": "../../../schemas/v1/items.schema.json",
  "items": [
    {
      "number": "SHIRT-BLK-S",
      "name": "Black shirt, small",
      "stockingUnit": "EA",
      "standardPrice": 25
    }
  ]
}
```

Use the corresponding schema for each file, not the item schema for other collections. `$schema` is optional for loaders but recommended for hand editing. Schemas reject unknown properties at every record/object level, require contract fields and constrain keys, lengths, enums, prices and lead times. The manifest requires every known type exactly once. The envelope is the version-1 contract consumed by the loader.

Schema validation does **not** enforce public-key/pair uniqueness, unique manifest paths, dependency order, folder/profile agreement, reference resolution, account role types/active status or matching cash roles. Duplicate JSON property names must be rejected while parsing, before schema validation. The C# loader enforces these rules in addition to JSON shape validation. Decimal-aware validation is necessary for exact price bounds/multiples; editor validators using binary floating point can disagree near boundaries. Schema references are editor hints only. The loader never fetches them; runtime validation is implemented in C# and tested against version-1 inputs.

Run the repeatable schema tests (no database or .NET host needed):

```sh
python3 -m venv /tmp/derp-schema-venv
/tmp/derp-schema-venv/bin/pip install -r test-data/schema-tests/requirements.txt
/tmp/derp-schema-venv/bin/python -m unittest discover -s test-data/schema-tests -v
```

## Loading boundaries

[DERP.DataLoader](../../src/integrations/DERP.DataLoader/README.md) owns directory parsing, validation, batched public-key resolution and atomic dependency-ordered loading; the CLI is a thin host:

```sh
mise run init
mise run starter:payment-terms
mise run cli -- data-load validate test-data/test-companies/v23/data --json
mise run cli -- data-load preview test-data/test-companies/v23/data --json
mise run cli -- data-load run test-data/test-companies/v23/data --actor demo-loader
mise run web
```

Default mode is `upsert`; `--mode insert-only` skips existing records, and `--mode update-only` skips missing records. Eligible unchanged records retain UUID/audit versions. Updates apply required editable fields; omitted optional fields preserve, explicit null clears. No deletion, renumbering or immutable field changes. Missing/incompatible references after applying a mode fail the complete transaction.

Writes require an explicit migrated database and actor. Masters use domain constructors/methods; supplier setup uses the same authorized Purchasing rules through its caller-owned transaction boundary. Posting mappings write existing host configuration keys. All stages commit together or roll back together; preview is read-only/advisory and execution rechecks current facts. See the loader README for diagnostics, scopes, retry and unknown-commit-outcome behavior.

No automatic seeding, database creation/migration/reset, company/currency entities, HTTP uploads or opening transactions are introduced. Do not store credentials here. General runtime configuration, IAM, payment terms, fiscal periods, opening balances and transactions remain outside version 1. Stock and journals must be created through supported posting boundaries, not fixture balance fields.

## Review and validate with jq

Run from the repository root. These are focused checks for the v23 example, not a complete reusable schema validator. jq number checks are a review aid; the C# loader performs exact numeric(19,4) validation independently.

```sh
D=test-data/test-companies/v23/data
for file in "$D"/*.json; do jq -e . "$file" >/dev/null || exit 1; done
jq -r '.files[].path' "$D/manifest.json" | while IFS= read -r file; do
  test -f "$D/$file" || exit 1
done

jq -e '.items | length == (map(.number) | unique | length)' "$D/customers.json"
jq -e '.items | length == (map(.number) | unique | length)' "$D/vendors.json"
jq -e '.items | length == (map(.number) | unique | length)' "$D/accounts.json"
jq -e '.items | length == (map(.code) | unique | length)' "$D/warehouses.json"
jq -e '.items | length == 12 and
  length == (map(.number) | unique | length) and
  all(.[]; .stockingUnit == "EA" and
    (.standardPrice | type == "number" and . >= 0 and
      . <= 999999999999999.9999 and (. * 10000 | round) == (. * 10000)))' "$D/items.json"
jq -e '.items | all(.[]; .isActive | type == "boolean")' "$D/customers.json" "$D/vendors.json" "$D/warehouses.json"
jq -e '.items | all(.[]; (.isActive | type == "boolean") and
  (.type | IN("Asset", "Liability", "Equity", "Revenue", "Expense")))' "$D/accounts.json"

jq -en --slurpfile vendors "$D/vendors.json" --slurpfile items "$D/items.json" \
  --slurpfile suppliers "$D/supplier-items.json" '
  $suppliers[0].items as $s |
  ($s | length) == ($s | map([.vendorNumber, .itemNumber]) | unique | length) and
  all($s[]; . as $r |
    (.leadTimeDays | type == "number" and . == floor and . >= 0 and . <= 3650) and
    any($vendors[0].items[]; .number == $r.vendorNumber) and
    any($items[0].items[]; .number == $r.itemNumber)) and
  all($items[0].items[]; .number as $n | any($s[]; .itemNumber == $n))'

jq -en --slurpfile accounts "$D/accounts.json" --slurpfile posting "$D/posting-accounts.json" '
  def valid($n; $t): any($accounts[0].items[]; .number == $n and .type == $t and .isActive == true);
  $posting[0] as $p |
  valid($p.orderToCash.receivables; "Asset") and
  valid($p.orderToCash.revenue; "Revenue") and
  valid($p.orderToCash.cash; "Asset") and
  valid($p.procureToPay.inventory; "Asset") and
  valid($p.procureToPay.receivedNotInvoiced; "Liability") and
  valid($p.procureToPay.payables; "Liability") and
  valid($p.procureToPay.cash; "Asset") and
  $p.orderToCash.cash == $p.procureToPay.cash'
```

For quick exploration: `jq '.items[] | {number, name, standardPrice}' "$D/items.json"` or `jq '.procureToPay' "$D/posting-accounts.json"`.
