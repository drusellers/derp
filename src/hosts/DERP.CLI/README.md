# DERP.CLI

Warehouse execution is available through `warehouse-work`: outbound creation/lifecycle, pick assignment/confirmations, cartons, protected staging, dispatch and independent execution policies. See [warehouse execution](../../../docs/warehouse-execution.md) for commands, JSON payloads and safety boundaries.


## Shared payment-term starter

`mise run starter:payment-terms` ensures PREPAY and NET30 configuration definitions. `terms create --id <UUID> --code NET30 --description "Net 30" --kind NetDays --days 30` supports retry-safe definition creation; omit `--id` for a generated UUID. Exact replays retain the original definition; changed payloads or duplicate codes are rejected. The starter preserves matching existing codes and never changes customer/vendor defaults. `starter:v23` applies Rebecca (0002) NET30 / $500 separately through company loading. See [payment-terms starter](../../../test-data/payment-terms/README.md).

## Accounting periods

Use an explicit connection and audit actor, as for other writes:

```bash
mise run cli -- gl period create-year --year 2026 --command-id "$(uuidgen)" --actor accountant
mise run cli -- gl period list --year 2026 --json
mise run cli -- gl period show <period-uuid>
mise run cli -- gl period close <period-uuid> --version <version-uuid> --reason "January reviewed" --command-id <command-uuid> --actor accountant
mise run cli -- gl period reopen <period-uuid> --version <new-version-uuid> --reason "Late vendor bill" --command-id <new-command-uuid> --actor accountant
mise run cli -- gl period history --year 2026 --limit 100 --offset 0 --json
```

Retain each command UUID for exact retries; obtain current period/version UUIDs from list/show.
The year starts with twelve Open months. Missing/Closed periods reject postings by accounting date,
including process postings. Drafts remain editable; close warns about drafts but does not require
their removal. Close/reopen retains reasons and does not change balances, certify reconciliation or
generate financial statements. No permanent or year-end closing is implemented.


## Simulated freight

`warehouse create|update --address-json '{"name":"Warehouse","line1":"100 Example Lane","city":"Austin","region":"TX","postalCode":"78701","countryCode":"US"}'`
stores a complete postal origin; JSON null clears it. Omitted input preserves the address on update.

`sales order quote-freight ORDER_UUID --command-id COMMAND_UUID --ship-to MAIN [--bill-to HQ]
[--origin LOCATION_CODE] [--carrier CARRIER_ID] [--service SERVICE_LEVEL_ID] [--ship-date yyyy-MM-dd] --actor sales --json`
saves simulated delivery/receipt. Omitted origin/service use scoped freight defaults; service falls back to
three-day/$10, and ship date to today UTC. Keep dates/UUIDs explicit for repeatable retries.
Built-ins: Demo Express Next Day/$30, Two Day/$20, Three Day/$10; Demo Postal First Class/$5 with no promised delivery date.
Catalog rates are editable at `/settings/freight`; the server validates active carrier/level ownership and derives the price.
`sales order freight ORDER_UUID --json` reads current/historical receipts.
Existing `sales order delivery ... --shipping 0` remains the manual alternative.
`fdd definition simulated-freight --version 1` covers address/default/posting readiness;
`fdd definition freight-carriers --version 1` covers the editable catalog/default. See [carrier configuration](../../../docs/freight-carriers.md).
No FedEx/USPS/UPS shopping, labels or carrier purchase is implemented.

Inventory workbench: `planning inventory --date yyyy-MM-dd [--item NUMBER] [--warehouse CODE] [--exceptions-only] [--show-all] [--limit 50] [--offset 0] [--unassigned-offset 0] --json`. Bulk proposals: `planning proposals preview-refresh-bulk --file manifest.json --json`, then `refresh-bulk --file manifest.json --actor buyer --json`. Keep the exact child command UUIDs after ambiguous responses; mixed business results exit 2 and interrupted batches exit 1 with partial outcomes. See [planning interfaces](../../../docs/planning-interfaces.md).

.NET 10 CLI using **System.CommandLine** for parsing/help and **Spectre.Console** for human-readable tables. Master data lives under `customer`, `vendor`, `item` and `warehouse`; database configuration under `config`; purchase-to-pay under `purchasing` and `ap`; order-to-cash under `sales` and `ar`; inventory quantities under `stock`; General Ledger commands under `gl`; file-based X12 commands under `edi`.

## LLM catalog

`llm catalog refresh --actor YOUR_NAME` atomically refreshes the shared models.dev provider/model/price/capability cache; `llm catalog status` reads freshness and counts without network access. Both use `--connection` / `ConnectionStrings__Derp` and support `--json`. Refresh is a write, requires an actor and returns nonzero on failure while retaining the last successful catalog. No approval/profile commands or implicit migrations. See [LLM management](../../../docs/llm-management.md).

## Command reference

Browse `/documentation/cli` in the Web host for searchable command definitions and options.
`mise run cli -- reference` exports the registered command tree as JSON without opening a database.
See the Web README for snapshot regeneration; command-specific `--help` remains the parser reference
for defaults and allowed values.

## Mise shortcut

From the repository root, forward CLI arguments with:

```sh
mise run cli -- --help
mise run cli -- config --help
mise run cli -- customer list --json
```

The task preserves stdin/stdout for piping. Database commands still require `ConnectionStrings__Derp` (or `--connection`), and writes require `DERP_ACTOR` (or `--actor`). It does not start PostgreSQL, migrate or seed automatically.

## EDI files

```sh
dotnet run --project src/hosts/DERP.CLI -- edi --help
dotnet run --project src/hosts/DERP.CLI -- edi read order.x12 --output order.json
dotnet run --project src/hosts/DERP.CLI -- edi write order.json --output regenerated.x12
dotnet run --project src/hosts/DERP.CLI -- edi validate regenerated.x12
dotnet run --project src/hosts/DERP.CLI -- edi partner-validate acme.partner.json
```

EDI commands need no database connection or actor. Input `-` reads stdin; conversion
output defaults to stdout. Output files must not already exist. Optional `--partner`
checks a profile; `--direction inbound|outbound` defaults to inbound for read/validate
and outbound for write. EDI formats are fixed by the command, independent of the
global `--json` flag; errors are plain text on stderr.

Validation checks envelope structure, counts and control numbers, **not** a complete
transaction schema or partner implementation guide. There are no ERP writes or
VAN/FTP connections. See [DERP.EDI](../../integrations/DERP.EDI/README.md) for examples, configuration,
limitations and the future X12 transaction checklist.

## Run and connect (database commands)

```sh
dotnet run --project src/hosts/DERP.CLI -- --help
dotnet run --project src/hosts/DERP.CLI -- gl --help

# Select the database explicitly. No default connection, auto-create, migrations or seeding.
export ConnectionStrings__Derp='Host=localhost;Port=54329;Database=derp_review;Username=derp;Password=derp'
export DERP_ACTOR='dru'
dotnet run --project src/hosts/DERP.CLI -- gl account list
```

Prepare the database separately with [DERP.Migrations](../DERP.Migrations/README.md). Do not point migrations at old EnsureCreated test tables.

Global options work before or after subcommands:

- `--connection <connection-string>` overrides `ConnectionStrings__Derp`. Prefer environment configuration to avoid shell-history/process-list exposure of credentials.
- `--actor <label>` overrides `DERP_ACTOR`; required for every mutation, maximum 200 characters.
- `--json` emits camelCase JSON with string enum values and exact decimal numbers. Human output uses Spectre tables and treats user-supplied text as text, not markup.

**Security boundary:** this is a trusted local/direct-database administration host, not a remote authenticated API client. Database credentials grant access. The actor is an operator-supplied audit label, not an authenticated identity or authorization mechanism. Do not expose the executable to untrusted users with privileged credentials. No IAM login or environment-profile store is provided. Purchasing/Payables, Sales/Receivables and Stock use an explicitly permissive trusted-local authorizer; this is not a remote-user authorization policy.

## Master data

```text
customer list [--inactive] [--limit 100] [--offset 0]
customer search <text> [--inactive] [--limit 20] [--offset 0]
customer show <number>
customer create --name <name> [--number <number>]
                [--contact-name <name>] [--email <email>] [--phone <phone>]
customer update <number> [--number <new-number>] [--name <name>]
                [--contact-name <name>] [--email <email>] [--phone <phone>]
customer activate <number>
customer deactivate <number>

vendor list/show/create/update/activate/deactivate   # same master-data options as customer; no search

item list [--limit 100] [--offset 0]
item show <number>
item create --name <name> [--number <number>] [--description <text>]
            [--standard-price <amount>] [--stocking-unit <code>]
item update <number> [--number <new-number>] [--name <name>]
            [--description <text>] [--standard-price <amount>]
item measurements list <number>
item measurements add <number> --quantity <q>
             --height <h> --width <w> --length <l> --dimension-unit <LengthUnit>
             --weight <gross-weight> --weight-unit <MassUnit>
item measurements update <number> <profile-id> --version <profile-version>
             --height <h> --width <w> --length <l> --dimension-unit <LengthUnit>
             --weight <gross-weight> --weight-unit <MassUnit>
item measurements remove <number> <profile-id> --version <profile-version>

warehouse list [--inactive] [--limit 100] [--offset 0]
warehouse show <code>
warehouse create --name <name> [--code <code>]
warehouse update <code> [--code <new-code>] [--name <name>]
warehouse activate <code>
warehouse deactivate <code>
```

- Omit `--number`/`--code` on creation for a zero-padded sequence-generated key. Explicit keys and lookup arguments are trimmed and uppercased using each module's domain rules. UUIDs remain stable through renumbering; the old key is released without alias history.
- Updates change **only supplied fields** and require at least one field. Pass `--email ''`, `--phone ''`, `--contact-name ''` or `--description ''` to clear optional text. Required names and keys cannot be cleared. A failed update saves none of its changes.
- Lists sort by public key then UUID, with limit 1–1000 and nonnegative offset. Customer/vendor/warehouse lists show active records by default; `--inactive` includes both statuses. Show can always inspect inactive records. Items have no active status or activation commands.
- Item price defaults to zero, accepts up to four decimal places without rounding, and is a selling-price default, **not inventory cost**. Stocking unit defaults to `EA` and is selectable only at creation. These commands do not change stock quantities, post GL or delete items. Item show includes existing measurement profiles; `item measurements list` returns profiles ordered by represented quantity, with IDs, versions, audit stamps and derived bounding volume.
- Show and mutation results include UUID, current public key, audit fields and concurrency version. Shared module registration provides audit/concurrency guards. Reads need no actor; all writes require one. Duplicate keys/constraint failures follow existing exit code 5. There are no automatic write retries; inspect stored records after an ambiguous failure before repeating a create.

Packaged measurements describe the complete package's outer H/W/L and gross weight, including packaging, for an explicit quantity in the immutable stocking unit. All six measurement/unit options are required for add/update; update replaces the complete set, never the represented quantity. Length units: `Millimeter`, `Centimeter`, `Meter`, `Inch`, `Foot`; mass units: `Gram`, `Kilogram`, `Ounce`, `Pound` (names are case-insensitive, numeric enum values are rejected). Dimensions/weight must be positive numeric(10,4); represented quantity is positive numeric(19,4), without rounding. Update/remove require the profile's current `--version`; stale writes exit 4. A profile ID must belong to the specified item. Remove/recreate to change scope. There are no quantity conversions, guessed measurements, automatic packaging or changes to historical shipments. Profile mutations use independent audit/version fields; the item's own version is unchanged. These are master measurements, not configurable business policy; no FDD/configuration keys or loader fields are added.

Example setup (after configuring the connection and actor above):

```sh
dotnet run --project src/hosts/DERP.CLI -- customer create --number ACME --name 'Acme Corporation'
dotnet run --project src/hosts/DERP.CLI -- vendor create --number SUPPLY --name 'Widget Supply'
dotnet run --project src/hosts/DERP.CLI -- item create --number WIDGET --name Widget --standard-price 12.3456 --stocking-unit EA
dotnet run --project src/hosts/DERP.CLI -- warehouse create --code MAIN --name 'Main stockroom'
dotnet run --project src/hosts/DERP.CLI -- customer update acme --email billing@example.com
dotnet run --project src/hosts/DERP.CLI -- item show widget --json
```

### Try customer search

With the connection configured as above and current migrations applied:

```sh
mise run cli -- customer create --number ACME-001 --name 'Acme Copper Works' --contact-name Alice --email alice@example.com
mise run cli -- customer search 'copper'
mise run cli -- customer search 'acme alice' --limit 10 --json
mise run cli -- customer search 'acme' --inactive --offset 10 --limit 10
```

Search is read-only and needs no actor. It returns customer identity/contact fields, active status and BM25 score, sorted by score descending then UUID. Any case-insensitive plain-text token can match number, name, contact name, email or phone; punctuation splits tokens, so this is not exact-number/contact lookup, substring matching or advanced parser syntax. Inactive customers are excluded unless `--inactive` is passed. Limit must be 1–1000 (default 20); offset must be nonnegative. No matches returns an empty result with exit code 0. Requires the pg_search-enabled server, System bootstrap and Customers search migration; the CLI does not install or migrate anything. See [Customers search](../../subsystems/mdm/DERP.Customers/README.md#search-with-pg_search).

## Database configuration

```text
config list [--environment <name>] [--limit 100] [--offset 0]
config get <key> [--environment <name>] [--effective]
config set <key> (--value <text> | --stdin) [--environment <name>]
           [--content-type <type>] [--description <text>]
config unset <key> [--environment <name>]
```

These commands manage `DERP.Configuration` through its existing store, using the same connection, actor, JSON and exit-code conventions as other database commands. They never edit YAML, process environment variables or host command-line arguments.

- **Scope:** omitted/blank `--environment` means global. Environment names are trimmed but case-sensitive, and are never inferred from `ASPNETCORE_ENVIRONMENT` or `DOTNET_ENVIRONMENT`. Keys are trimmed and case-insensitive. List/get/unset target exactly one scope by default.
- **Inquiry:** list omits values and includes inactive (but not soft-deleted) entries, ordered by normalized key/UUID with limit 1–1000 and nonnegative offset. Exact get exposes the stored value, metadata and auditing even if inactive. Missing get exits 3.
- **Resolution:** `get --effective` selects the active environment override, falling back to the active global value. The result's `environmentName` identifies the source. This is **database-only resolution**, not the application's final effective configuration: YAML is below it; host environment variables and command-line arguments can override it. A blank value is a real override, not a request for fallback.
- **Set:** creates or replaces one scoped entry, reactivating/restoring it through the module store. Omitted content type resets to `text/plain`; omitted description clears it. Content type is metadata only, not JSON/type/schema validation. `--value ''` stores an empty string; `--stdin` preserves all input including trailing newlines. Supply exactly one value source.
- **Unset:** soft-deletes one exact scoped entry; a missing key is a successful no-op. Removing an environment override can expose its global fallback. It does not write an empty value or permanently delete history. A later set restores the same entry identity.
- **Safety:** values are plaintext database configuration, not an encrypted secret store. List/set/unset omit values; get deliberately reveals them. Avoid sensitive values in shell history/process arguments by using `--stdin`, and protect get output. Both mutations require an actor. No automatic write retries are performed.
- **Reload:** running hosts observe changes through their normal polling provider (30 seconds by default). Commands do not force a host reload, restart hosts or apply migrations.

```sh
dotnet run --project src/hosts/DERP.CLI -- config set FeatureFlags:NewPosting --value false
dotnet run --project src/hosts/DERP.CLI -- config set FeatureFlags:NewPosting --value true --environment Development
dotnet run --project src/hosts/DERP.CLI -- config get FeatureFlags:NewPosting --environment Development --effective --json
dotnet run --project src/hosts/DERP.CLI -- config list --environment Development
dotnet run --project src/hosts/DERP.CLI -- config unset FeatureFlags:NewPosting --environment Development
printf '%s' 'multiline or sensitive text' | dotnet run --project src/hosts/DERP.CLI -- config set App:Text --stdin
```

## Purchase-to-pay

See the [complete CLI walkthrough](../../../docs/cli-purchase-to-pay.md) for master/account setup, partial receiving, vendor invoicing, partial payment, settlement and reconciliation with `mise run cli -- ...`.

```text
purchasing order list [--status <status>] [--limit 100] [--offset 0]
purchasing order show|lineage|history|actions <order-id>
purchasing order create --id <uuid> --vendor <number> --date <date>
purchasing order add-line <order-id> --command-id <uuid> --item <number> --quantity <q> --unit-cost <cost>
purchasing order change-line <order-id> --command-id <uuid> --line <uuid> --quantity <q> --unit-cost <cost>
purchasing order submit|revise|close <order-id> --command-id <uuid>
purchasing order cancel <order-id> --command-id <uuid> --reason <text>
purchasing order preview-receive <order-id> --date <date> --file <path|->
purchasing order receive <order-id> --id <uuid> --date <date> --file <path|->
purchasing receipt show <receipt-id>
purchasing received-not-invoiced|reconcile-receiving --as-of <date>

ap invoice create --id <uuid> --vendor <number> --vendor-invoice <number> --date <date> --file <path|-> [--due <date>] [--term <code>]
ap invoice bill-options [--vendor-search <text>] [--account-search <text>] [--limit 50]
ap invoice list [--vendor <number>] [--status <status>] [--limit 100] [--offset 0]
ap invoice show|history <invoice-id>
ap invoice preview-prepare --order <uuid> --vendor-invoice <number> --date <date> --due <date> [--file <path|->]
ap invoice prepare --id <uuid> --order <uuid> --vendor-invoice <number> --date <date> --due <date> [--file <path|->]
ap invoice validate <invoice-id> --date <date>
ap invoice post <invoice-id> --command-id <uuid> --date <date>
ap invoice preview-cancel <invoice-id>
ap invoice cancel <invoice-id> --command-id <uuid> --reason <text>

ap payment list [--vendor <number>] [--status <status>] [--limit 100] [--offset 0]
ap payment show|history <payment-id>
ap payment create --id <uuid> --vendor <number> --date <date> --amount <amount> --reference <text>
ap payment validate <payment-id> --date <date>
ap payment post <payment-id> --command-id <uuid> --date <date>
ap payment preview-apply <payment-id> --invoice <uuid> --amount <amount> --date <date>
ap payment apply <payment-id> --id <uuid> --invoice <uuid> --amount <amount> --date <date>
ap vendor statement <number> --as-of <date>
ap reconcile --as-of <date>
```

Receiving JSON: `[{"orderLineId":"<uuid>","warehouse":"MAIN","quantity":6}]`.
Optional matching JSON: `[{"receiptLineId":"<uuid>","quantity":2}]`. Omitting the matching file selects remaining unreserved received quantities; an explicit empty array is invalid. Both formats reject unknown/missing fields. `-` reads stdin.

Configure four active, distinct GL public account numbers with `config set Purchasing:Accounts:Inventory`, `Purchasing:Accounts:ReceivedNotInvoiced`, `Purchasing:Accounts:Payables` and `Purchasing:Accounts:Cash`. Posting/previews and reconciliations resolve them using optional `--environment` (global fallback); recursive flags `--inventory-account`, `--rni-account`, `--ap-account`, `--cash-account` override individual mappings. Inventory/Cash must be assets; RNI/AP liabilities. Keep control accounts consistent across operations. No mapping is needed for plain document inquiry, PO entry, preparation, payment drafts or applications.

All mutations call `PurchasingAccounting`. Retain caller IDs and retry the same request/actor, not a new posting ID. Receiving posts immediately; invoice/payment drafts post explicitly. Previews reserve nothing. Blocked operations/previews emit the decision trace on stdout with exit 2; rejected submissions also exit 2 but retain the rejection. Current actions, retained history and document lineage are separate inquiries. Applications do not post GL, and PO closing does not require payment. No unpost/delete/returns or bank transmission is exposed.

## Order-to-cash

See the [complete CLI walkthrough](../../../docs/cli-order-to-cash.md) for setup, partial shipping/invoicing, cash receipts, applications, closing and reconciliation. Commands call `DERP.OrderToCash.SalesAccounting` and preserve its existing retry/evidence semantics.

```text
sales order list [--status <status>] [--limit 100] [--offset 0]
sales order show|lineage|fulfillment|history|actions <order-id>
sales order create --id <uuid> --command-id <uuid> --customer <number> --date <date>
sales order add-line <order-id> --command-id <uuid> --item <number> --quantity <q> --unit-price <price>
sales order change-line <order-id> --command-id <uuid> --line <uuid> --quantity <q> --unit-price <price>
sales order submit|revise|close <order-id> --command-id <uuid>
sales order cancel <order-id> --command-id <uuid> --reason <text>
sales order preview-ship <order-id> --date <date> --file <path|->
sales order ship <order-id> --id <uuid> --date <date> --file <path|->
sales order preview-schedule <order-id> --line <uuid> --warehouse <code> --need-date <date>
sales order schedule <order-id> --command-id <uuid> --line <uuid> --warehouse <code> --need-date <date>
sales shipment show <shipment-id>

ar invoice list [--customer <number>] [--status <status>] [--limit 100] [--offset 0]
ar invoice show|applications <invoice-id>
ar invoice preview-prepare --order <uuid> [--file <path|->]
ar invoice prepare --id <uuid> --order <uuid> --date <date> --due <date> [--file <path|->]
ar invoice validate <invoice-id>
ar invoice post <invoice-id> --date <date>
ar invoice preview-cancel <invoice-id>
ar invoice cancel <invoice-id> --command-id <uuid> --reason <text>

ar receipt list [--customer <number>] [--status <status>] [--limit 100] [--offset 0]
ar receipt show|applications <receipt-id>
ar receipt create --id <uuid> --customer <number> --date <date> --amount <amount> --reference <text>
ar receipt post <receipt-id> --date <date>
ar receipt apply <receipt-id> --id <uuid> --invoice <uuid> --amount <amount> --date <date>
ar customer statement <number> --as-of <date>
ar reconcile --as-of <date>
```

Shipping JSON: `[{"orderLineId":"<uuid>","warehouse":"MAIN","quantity":6}]`. Optional billing JSON: `[{"orderLineId":"<uuid>","quantity":6}]`. Inputs are strict nonempty arrays; unknown/missing fields, nulls and duplicate selections fail. Omitting the billing file means remaining unreserved **order** quantities, independently of shipments. `-` reads stdin. Shipping posts quantity-only Stock issues immediately; no GL/COGS effect. Scheduling is independent and reserves no stock. Closing requires full shipping and posted billing, not payment.

The CLI resolves three active, distinct GL public account numbers from `Sales:Accounts:Receivables`, `Sales:Accounts:Revenue`, `Sales:Accounts:Cash` (via `config set`). AR/Cash must be assets, Revenue a revenue account. Recursive flags `--ar-account`, `--revenue-account`, `--cash-account` override individual mappings; optional `--environment` selects active environment overrides with global fallback. This is host mapping into `AccountingAccounts`, not new domain setup tables. Keep control accounts consistent. Plain inquiry, order entry/shipping, preparation/cancellation, cash drafts and applications need no mapping.

**Sales is not identical to Purchasing:** order creation requires both document and command IDs. Invoice/receipt posting uses document UUID plus accounting date, with **no `--command-id`**; same-date replay returns the existing journal. Order/shipment/preparation replay is actor/request-bound; receipt creation/application check their document parameters, not the original actor. Invoice and receipt UUIDs must not collide. All writes still require an actor.

Previews are advisory and read-only. Invoice preparation preview checks quantities/state, not invoice/due dates; invoice validate checks state/total/accounts, not accounting-date policy. Receipt posting/application preview APIs do not currently exist and are not invented by the CLI. The coordinator has no posting-date chronology/fiscal-period policy; application dates are checked against both accounting dates. Use sensible dates. Blocked/rejected lifecycle commands can retain evidence and advance order versions; retries with the same command ID replay that outcome, so corrected intentions need a new command ID. Blocked/rejected results exit 2 with decisions on stdout. Applications allocate cash without another journal. No unpost/delete/credit/reversal/returns or bank transmission is exposed.

## Data-directory loader

`data-load validate [directory]` is offline; `data-load preview [directory]` reads a target snapshot;
`data-load run [directory] --actor LABEL` atomically loads it. Default directory is `./data` and default
mode is `upsert`; `--mode insert-only|update-only` skips existing/missing targets respectively.
Optional `--environment` selects the exact posting-configuration scope; omitted means global.
No implicit migration/reset/deletion. Example:

```sh
mise run cli -- data-load run test-data/test-companies/v23/data --actor demo-loader
```

The [DataLoader DLL](../../integrations/DERP.DataLoader/README.md) owns the JSON contract, validation,
one-time batched reference resolution and orchestration—not this CLI. See its README for patch
semantics, preview/atomicity guarantees, skip diagnostics and unknown commit outcomes.

## Planning and purchasing setup

`planning shortages`, `purchasing order schedule` / `preview-schedule`, and
`purchasing supplier-item list` / `set` expose existing read-only planning and purchasing boundaries.
See [planning interfaces](../../../docs/planning-interfaces.md) for examples, completeness warnings,
calendar-day lead times, HTTP equivalents and web pages. These commands need no GL account mappings.
`planning proposals` adds preview, refresh, list/show, buyer conversion and offline graph discovery.
See [purchase proposals](../../../docs/purchase-proposals.md) for JSON selections and retry semantics.
No reservations or automatic buying.

## Sales tax, addresses and freight

`sales address list|set-ship-to|set-bill-to`, `sales order delivery|calculate-tax|tax` expose the same address/tax boundaries as the web/API. Existing invoice commands include allocated charges and separate GL credits. See [sales tax and shipping](../../../docs/sales-tax-and-shipping.md) for JSON files, stub-rate configuration and account mappings.

### Simulated tax configuration layers

After `mise run init`, compose `mise run starter:v23 ::: starter:tax` (Mise requires
`:::` between tasks). See [demo layers](../../../test-data/README.md).

`sales order quote-freight <order-id> --ship-via standard --origin MAIN --ship-to MAIN --ship-date 2026-01-01 --command-id <UUID>` routes to the cheapest eligible active demo offering. Do not combine `--ship-via` with `--carrier`/`--service`.

`sales freight-settings save-ship-via --file <SaveShipViaCatalog.json|->` saves `{expectedVersion,policies,defaultShipViaId}` through authorized/audited scoped configuration; `starter:ship-via` supplies Standard, Two Day and Next Day. See [Ship Via](../../../docs/ship-via.md).

`sales freight-settings show [--environment <scope>]` returns the freight settings fingerprint.
`sales freight-settings save-catalog --file <SaveFreightCatalog.json|-> [--environment <scope>]`
saves `expectedVersion`, `carriers` and `defaultServiceId` through the authorized/audited
freight settings boundary, preserving the origin warehouse. `mise run starter:carriers`
uses this to persist Demo Express/Postal; reruns replace the catalog/default service.

`sales tax-settings show [--environment <scope>]` returns a rate-section fingerprint.
`sales tax-settings save-rates --file <SaveTaxRates.json|-> [--environment <scope>]`
accepts `expectedVersion`, `rates` and `shippingTaxable`. It saves only rates/shipping
atomically through TaxSettingsOperations, preserving exemptions; stale fingerprints fail.
Both support `--json`; writes require `--actor`. Omitted scope is global.
Rates may include paired `countryCode`/`region` selectors. Unmatched destinations
block scoped calculations. No tax GL mappings, exemptions or existing orders are changed.

## Functional design interviews

`fdd definitions|definition|operations|graph` are offline. `fdd create|list|show|export|answer|import|preview|apply` operate on retained interviews; import/save do not configure anything. Apply requires a reviewed fingerprint and interview version. Export is raw question/answer Markdown by default. See [functional design](../../../docs/functional-design.md) for examples and limitations.

## Stock

See the [Stock CLI walkthrough](../../../docs/cli-stock.md). Stock owns current posted quantities, not GL/costing. No account mapping is needed. Integrated PO receiving and SO shipping still belong to their process commands.

```text
stock on-hand --item <number> --warehouse <code>
stock movement list [--item <number>] [--warehouse <code>] [--kind Receipt|Issue|Adjustment|Transfer]
                    [--from <date>] [--to <date>] [--limit 100] [--offset 0]
stock movement show|evidence <movement-uuid>
stock receive --id <uuid> --item <number> --warehouse <code> --quantity <q> --date <date> --reason <text>
stock issue --id <uuid> --item <number> --warehouse <code> --quantity <q> --date <date> --reason <text>
stock adjust --id <uuid> --item <number> --warehouse <code> --delta <signed-q> --date <date> --reason <text>
stock transfer --id <uuid> --item <number> --from <code> --to <code> --quantity <q> --date <date> --reason <text>
stock preview-receive|preview-issue|preview-adjust|preview-transfer <same business flags, no --id>
```

Posting is immediate and immutable through `StockOperations`; there is no stock draft/update/delete/unpost. Retain the same caller UUID, canonical request and actor for replay. Transfers are one atomic movement. Adjustment is a signed delta, not a replacement count. Quantities fit numeric(19,4) without rounding; receipts/issues/transfers are positive. Incoming warehouses must be active; inactive warehouses can be drained. Writes require an actor; reads/previews do not. Previews reserve/write nothing but use the domain's short-lived item/warehouse locks; blocked previews/posting return decisions on stdout with exit 2.

On-hand includes **all business dates**, with no `--as-of` or historical availability claim. List dates are inclusive document filters, ordered by movement date/UUID; warehouse matches either transfer side. Show returns the stored movement/raw evidence; evidence renders the retained JSON without re-evaluation (original PascalCase evidence keys are preserved). Missing masters/movements exit 3. Neither standalone Stock nor quantity-only shipping posts costing/GL effects.

## Offline decision discovery and graph export

```sh
mise run cli -- sales operations
mise run cli -- purchasing operations --json
mise run cli -- stock operations
mise run cli -- sales graph CloseOrder --version 1 > close-order-v1.mmd
mise run cli -- purchasing graph ReceivePurchaseOrder --version 2
mise run cli -- stock graph StockPosting --json
```

No connection, actor or account mapping is needed. `operations` is the full domain catalog (including AR/AP under sales/purchasing), not a promise that every operation has a CLI execution command. It reports actual current graph IDs/versions. Graph names are exact domain verbs, not CLI spelling. Stock accepts StockPosting or Receipt/Issue/Adjustment/Transfer, all sharing its v1 definition. `--version` selects a retained definition; omission selects current, and unknown operations/versions exit 2 without fallback.

Graph output is raw Mermaid source, bypassing terminal layout so redirects preserve source; `--json` emits the structured graph object instead. Use retained evidence's version when interpreting old history. Exports are static definitions, not previews or an editable policy engine. See [decision-graph CLI](../../../docs/cli-decision-graphs.md) and the deferred work in [TODO.md](../../../TODO.md).

## General Ledger commands

```text
gl account list [--type Asset|Liability|Equity|Revenue|Expense] [--inactive]
gl account show <number>
gl account create <number> --name <name> --type <type>
gl account update <number> --name <name>
gl account deactivate <number>
gl account activate <number>
gl account balance <number> --as-of yyyy-MM-dd
gl account ledger <number> --from yyyy-MM-dd --to yyyy-MM-dd

gl journal list [--status Draft|Posted] [--from yyyy-MM-dd] [--to yyyy-MM-dd]
                [--limit 100] [--offset 0]
gl journal show <uuid>
gl journal create --date yyyy-MM-dd --description <description>
                  [--source-module <module> --source-document-id <document>]
gl journal create --file <path|->
gl journal add-line <uuid> --account <number> [--debit <amount> | --credit <amount>]
gl journal validate <uuid>
gl journal post <uuid>

gl trial-balance --as-of yyyy-MM-dd
```

Account numbers are exact, case-sensitive public keys; UUIDs are the stable internal references. Account `update` currently renames only; it does not change the number or type. `--inactive` includes inactive accounts, rather than selecting only inactive ones. Journal IDs are UUIDs; journal numbering is not implemented. Journal list pages use stable accounting-date/UUID ordering; limit must be 1–1000, offset nonnegative. List includes both drafts and posted entries unless filtered.

### Record and verify an entry

```sh
dotnet run --project src/hosts/DERP.CLI -- gl account create 1000 --name Cash --type Asset
dotnet run --project src/hosts/DERP.CLI -- gl account create 3000 --name 'Owner Equity' --type Equity

dotnet run --project src/hosts/DERP.CLI -- gl journal create --date 2026-08-01 --description 'Owner investment'
# Copy the returned ID into JOURNAL_ID.
dotnet run --project src/hosts/DERP.CLI -- gl journal add-line "$JOURNAL_ID" --account 1000 --debit 1000.00
dotnet run --project src/hosts/DERP.CLI -- gl journal add-line "$JOURNAL_ID" --account 3000 --credit 1000.00
dotnet run --project src/hosts/DERP.CLI -- gl journal validate "$JOURNAL_ID"
dotnet run --project src/hosts/DERP.CLI -- gl journal post "$JOURNAL_ID"
dotnet run --project src/hosts/DERP.CLI -- gl trial-balance --as-of 2026-08-31 --json
```

### Atomic JSON draft creation

```json
{
  "date": "2026-08-01",
  "description": "Owner investment",
  "lines": [
    { "account": "1000", "debit": 1000.00 },
    { "account": "3000", "credit": 1000.00 }
  ]
}
```

```sh
dotnet run --project src/hosts/DERP.CLI -- gl journal create --file entry.json --json
# Or pipe JSON into:
dotnet run --project src/hosts/DERP.CLI -- gl journal create --file - --json
```

JSON also accepts `sourceModule` and `sourceDocumentId` together. `lines` defaults to an empty array; empty or unbalanced drafts are allowed. Unknown properties, invalid accounts and invalid amounts fail the entire creation before saving. File input cannot be combined with header flags. Creating a draft never posts it. One file means one journal, not a bulk import. Amounts must fit numeric(19,2); no implicit rounding. CLI amount flags use a decimal point regardless of shell locale.

## Accounting and operational semantics

- Inquiry includes **posted entries only**, using inclusive **accounting dates**, not posting timestamps. Inactive accounts remain visible in reports.
- Signed opening/running/closing balances are debit minus credit. Balance/trial-balance output also exposes explicit debit and credit balances, so credit-normal accounts are not mislabeled. Trial totals are sums of net account debit/credit balances, not gross turnover.
- Ledger/report reads use a repeatable-read snapshot for consistent opening/closing totals. Within a date, movements sort by journal UUID then line number; this is deterministic, not posting-time order.
- `validate` is read-only and advisory; it reports balance/state/account blockers without changing the journal version. Posting rechecks rules through the domain and guarded `GlDbContext.SaveChanges`.
- Writes use shared audit/concurrency interceptors. Draft lines are append-only. Posted journals cannot be modified or deleted. Correct drafts by creating replacements.
- No automatic write retries: create/add-line are not idempotent. If a connection fails ambiguously, inspect stored documents before retrying. A repeated `post` fails rather than silently succeeding.
- Domain limits still apply, including application-level posted immutability and the existing race against concurrent account deactivation; see [DERP.GL](../../subsystems/fms/DERP.GL/README.md).
- Linked reversal, cancellation, draft line editing/removal, fiscal periods/closing, financial statements, CSV imports, batches, approvals and multiple companies/currencies remain deferred. There is intentionally no `unpost`, direct status update or delete command.

## Exit codes and streams

| Code | Meaning |
| --- | --- |
| 0 | Success |
| 1 | Command-line parsing/usage error |
| 2 | Invalid input/business-rule failure, blocked preview/command, or retained rejected submission |
| 3 | Requested record not found |
| 4 | Concurrency conflict; reload before retrying |
| 5 | Database connection/write failure |
| 130 | Operation cancelled |

Results go to stdout; errors go to stderr. With `--json`, handled errors use `{ "code": ..., "error": ... }` on stderr. Parser errors/help retain System.CommandLine's standard text format. A blocked `validate` emits its structured preview on stdout with code 2, not an exception/error envelope.

## Tests

```sh
docker compose up -d postgres
dotnet test tests/DERP.CLI.Tests
dotnet test tests/DERP.GL.Tests
```

Existing CLI integration fixtures **recreate** `derp_cli_test` on localhost:54329, user/password `derp`. Override `DERP_CLI_TEST_POSTGRES_CONNECTION_STRING` only with a disposable database; never use an application or shared test database. Purchase-to-pay, order-to-cash and Stock tests use that server/login to create, migrate and drop uniquely named `derp_cli_purchasing_<uuid>` / `derp_cli_sales_<uuid>` / `derp_cli_stock_<uuid>` databases instead; they require CREATE/DROP DATABASE permissions and the PostgreSQL extensions required by current migrations. They exercise the CLI end-to-end, including Stock/GL effects, partial cycles, retries, previews, cancellation, input validation and reconciliation.
