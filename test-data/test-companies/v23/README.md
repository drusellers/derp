# v23 — online t-shirts

Payment terms: **Rebecca Jackson (0002) uses NET30 with $500 credit**. Jeff, Charlie and both vendors use **PREPAY with zero credit**. NET30 invoices are due 30 calendar days after their invoice date; net-credit orders remain subject to exposure checks. PREPAY shipping/receiving requires full assigned posted funds. See [payment terms and credit](../../../docs/payment-terms-and-credit.md).

v23 is a fictional direct-to-consumer t-shirt brand. Its web storefront is business context, not an implemented DERP e-commerce integration. The company provides a small, understandable example for testing buying, stocking, selling and collecting payments over time.

## Initial setup: buy finished shirts

v23 buys already-printed shirts from two fictional suppliers, holds stock and fulfills online orders. The [data manifest](data/manifest.json) follows the [test-company JSON standard](../README.md).

- Two designs: Logo ($25) and Orbit ($30).
- Each design comes in black and white, sizes S/M/L: **12 distinct EA SKUs**. Each shirt is one stocking unit; no implicit pack conversion or variant tables.
- Threadline supplies Logo shirts with a seven-calendar-day lead time; Inkworks supplies Orbit shirts with a fourteen-calendar-day lead time. Every SKU has one supplier relationship; this is not preferred-vendor selection logic.
- Three individual customer masters: **Jeff Vanlandingham**, **Rebecca Jackson**, and **Charlie Copa**, Rebecca has **NET30 and $500 credit**; Jeff and Charlie have **PREPAY and zero credit**. Contacts and postal addresses are fictional demo data, not IAM accounts. Name-independent customer numbers are `0001` (Jeff), `0002` (Rebecca), and `0003` (Charlie), so future name changes do not require renumbering.
- One warehouse facility, **MAIN**, contains five locations (bins): DEFAULT, RECEIVING, A-01 (primary picking), PACKING and OVERFLOW. DEFAULT remains the default bin. These are physical stock positions, not automated workflow stages; transfers are explicit. These records contain no stock quantities.
- The chart of accounts is master data; journal entries and postings are transaction data. Thirteen active GL accounts cover Cash, AR, Inventory, AP, Received Not Invoiced, Owner Equity, Sales Revenue, Cost of Goods Sold, Operating Expenses, Shipping Revenue, Tax Payable, Inbound Freight Expense and Nonrecoverable Purchase Tax Expense. Both workflow mappings use Cash 1000.
- Dedicated numbered subaccounts `4000-10` (Shipping Revenue, Revenue) and `2000-10` (Tax Payable, Liability) keep shipping charges and collected tax separate from merchandise revenue and supplier payables. GL is flat: these are separate posting accounts, not parent/child rollups. The loader saves all eleven posting mappings atomically with the chart, so `starter:v23` configures sales shipping/tax and purchase invoice charges without a manual settings step. The task then automatically runs `starter:carriers` to persist Demo Express/Postal then `starter:ship-via` to save Standard (3 calendar days), Two Day and Next Day delivery requirements (default Standard), then `starter:tax` to load demo rates. Sales selects Ship Via, not a carrier; routing chooses the cheapest eligible active demo offering. See [Ship Via](../../../docs/ship-via.md).

Purchase invoice charge defaults are `6100` Inbound Freight Expense → `Purchasing:Accounts:FreightExpense` and `6200` Nonrecoverable Purchase Tax Expense → `Purchasing:Accounts:PurchaseTaxExpense`. Both are separate active Expense accounts used for actual vendor-billed charges when invoices post. These are not sales tax payable or recoverable tax accounts; they do not calculate tax or allocate landed cost. Maintain them at `/settings/purchase-invoices`; the existing purchase-invoice-charges FDD uses the same mappings.

The default chart uses the [common US numbering convention](../../../src/subsystems/fms/DERP.GL/README.md#model): `5000` is Cost of Goods Sold and `6000` is Operating Expenses, both Expense accounts. Ranges 7000–9999 are reserved for other income/expenses, taxes/non-operating expenses and special accounts; no unused posting accounts are created. This does not enable automatic COGS posting.

**Existing datasets:** this is a starter-data change, not a migration. The payment-terms starter alone does not change customer setup. Reloading v23 setup explicitly changes Rebecca (0002) to NET30 / $500; existing orders retain their captured terms. Review established customer credit policy before rerunning. Review before rerunning an upsert against an older company: the loader matches by number, so it would rename the old `5000` Operating Expenses account to Cost of Goods Sold and add `6000`, not reclassify historical postings. Do not use a starter reload to correct an established ledger.

USD and the displayed dollar prices are example assumptions for the current single-company/currency model. Standard prices are selling defaults, not costs. Orders will snapshot agreed prices; purchase costs belong on future purchasing documents.

## EDI purchase-order demo

Both suppliers can use active, test-only trading partner profiles. These are fictional
agreements for learning, not live EDI connections. Enroll each from its vendor record:

| Profile field | Threadline | Inkworks |
| --- | --- | --- |
| Vendor / partner code | VEND-THREAD | VEND-INK |
| Partner name | Threadline Finished Apparel | Inkworks Finished Tees |
| Our ISA qualifier / ISA ID / GS ID | ZZ / V23DEMO / V23DEMO | ZZ / V23DEMO / V23DEMO |
| Partner ISA qualifier / ISA ID / GS ID | ZZ / THREADDEMO / THREADDEMO | ZZ / INKDEMO / INKDEMO |
| ISA version / GS version | 00501 / 005010 | 00501 / 005010 |
| Usage / transaction sets / active | T / 850 / checked | T / 850 / checked |

Saving the profile enables the vendor's limited **View X12 doc** purchase-order preview
when the order data supports it. Preview only — do not send. No delivery, acknowledgment
automation, stock movement or accounting is enabled. See the in-app guide at
`/edi/learn/trading-partners` for the meaning of each choice.

Profiles belong to the selected company database. The v1 data loader and `starter:v23`
do not enroll EDI profiles; use the vendor setup screen after loading the masters.
Existing real agreements must not be overwritten with these demonstration values.

## Sourcing roadmap

We want to explore **all three models over time**, not choose one permanently:

1. **Purchased finished goods — now:** buy printed shirts, receive into stock and sell from a warehouse. This dataset supplies the supported master/accounting/planning setup, not transactions.
2. **In-house printing — later:** buy blanks and transform them into printed shirts. Explore materials, production and costing when manufacturing capabilities exist. No BOMs, routings or pretend production stock movements are included now.
3. **Print-on-demand / supplier fulfillment — later:** a supplier prints and ships customer orders. Explore dropship procurement, fulfillment evidence and settlement explicitly; do not pretend warehouse receipts/issues implement this model.

`mise run starter:v23` runs `starter:company` first to initialize or reuse the database's single persistent company identity (no onboarding environment variable required), then `starter:payment-terms` to ensure shared PREPAY and NET30 definitions, initializes the opening fiscal year, then loads company setup, stock and addresses. After these succeed it runs `starter:carriers`, `starter:ship-via`, then `starter:tax` (destination-matched 3% demo rates, exemptions preserved). Tax can also be rerun separately. See [composable demo data](../../README.md).

## Starter pack: 50 of every SKU

For a ready-to-sell quantity demo, load setup and post **50 EA of each of the 12
size/color/design SKUs at MAIN (600 shirts total)**:

```sh
mise run init
mise run starter:v23
mise run web
```

The starter uses the selected local database (`DERP_DB`, as with `mise run cli`).
Before loading company setup, it explicitly creates the current **UTC calendar year** through the GL period commands: twelve January–December months, with elapsed opening months empty and **Closed**, and the current/future months **Open**. In November 2026 this means January–October closed and November–December open. No journal entries or GL opening balances are generated.

The creation receipt anchors the original opening month. Reruns resume missing closes but do not advance that cutoff, reopen closed months or re-close manually reopened months. Existing operator-created years are preserved. If elapsed opening months already contain draft or posted journals, the starter refuses automatic initialization; review periods in Finance instead. Closures use expected versions, stable command UUIDs and retained reasons. Commands commit separately; run this demo bootstrap without concurrent operational posting.

It then loads setup and posts twelve standalone Stock receipts through the CLI.
It also creates a MAIN ship-to and MAIN bill-to for each customer from
[customer-addresses.json](customer-addresses.json), outside the version-1 setup directory.
Both roles use the same fictional demo postal address for that customer. Existing MAIN
addresses are preserved on rerun, including user edits or inactivation; missing roles
are created through the normal customer address commands. Address writes commit separately.
Fixed command UUIDs, business date `2026-01-01`, reason and actor `v23-starter`
make reruns safe: they replay receipts, not add another 50 or replenish sold stock.
Opening stock goes into MAIN's default bin (DEFAULT on fresh setup); the other bins receive nothing.
Existing stock is not reset; these receipts add 50 per SKU. Reloading setup does not delete
an older OVERFLOW warehouse or move its stock; review existing facilities separately.
Each receipt commits separately; on failure, correct the problem and rerun to resume.
Do not change the retained command identity/request to retry.

These are **quantity-only opening receipts**, not purchases: no vendor invoice,
payment, inventory valuation or GL opening balance is created.
The version-1 setup JSON remains transaction-free.

## Setup only (no stock)

Load the setup explicitly (not an automatic seed):

```sh
mise run init
mise run starter:payment-terms
mise run cli -- data-load validate test-data/test-companies/v23/data --json
mise run cli -- data-load preview test-data/test-companies/v23/data --json
mise run cli -- data-load run test-data/test-companies/v23/data --actor demo-loader
mise run web
```

Open http://localhost:5263. Default upsert is repeatable; insert-only/update-only modes are also supported.
See [loader behavior](../../../src/integrations/DERP.DataLoader/README.md). Company metadata creates no
company/currency entity; posting mappings populate existing host configuration keys, not new domain setup tables.

The setup JSON contains no opening balances, stock quantities, orders, shipments, invoices, payments or journals. Begin any future transaction scenario from separately loaded setup and use supported domain posting operations. Setup alone leaves stock and financial balances at zero in a fresh database.

Setup-only loading does not create fiscal periods; create the year explicitly before financial posting, or use the full starter above. January–December period setup/close/reopen is implemented; custom fiscal calendars and year-end closing entries are not.

Legal tax compliance, COGS, full inventory valuation, production, dropshipping and storefront integration are deliberately not modeled as working features. Future scenarios should make these limitations explicit rather than imply a complete retail ERP accounting loop.
