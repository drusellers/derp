# v23 — online t-shirts

Payment terms: **PREPAY only**, with zero unsecured credit for every customer/vendor. Orders can be accepted before payment, but shipping/receiving requires full assigned posted funds. See [payment terms and credit](../../docs/payment-terms-and-credit.md).

v23 is a fictional direct-to-consumer t-shirt brand. Its web storefront is business context, not an implemented DERP e-commerce integration. The company provides a small, understandable example for testing buying, stocking, selling and collecting payments over time.

## Initial setup: buy finished shirts

v23 buys already-printed shirts from two fictional suppliers, holds stock and fulfills online orders. The [data manifest](data/manifest.json) follows the [test-company JSON standard](../README.md).

- Two designs: Logo ($25) and Orbit ($30).
- Each design comes in black and white, sizes S/M/L: **12 distinct EA SKUs**. Each shirt is one stocking unit; no implicit pack conversion or variant tables.
- Threadline supplies Logo shirts with a seven-calendar-day lead time; Inkworks supplies Orbit shirts with a fourteen-calendar-day lead time. Every SKU has one supplier relationship; this is not preferred-vendor selection logic.
- Three individual customer masters with synthetic contacts, not IAM accounts or an anonymous catch-all customer.
- MAIN fulfillment stockroom and OVERFLOW storage are independent flat locations, not a hierarchy.
- Eight active GL accounts cover Cash, AR, Inventory, AP, Received Not Invoiced, Owner Equity, Sales Revenue and Operating Expenses. Both workflow mappings use Cash 1000.

USD and the displayed dollar prices are example assumptions for the current single-company/currency model. Standard prices are selling defaults, not costs. Orders will snapshot agreed prices; purchase costs belong on future purchasing documents.

## Sourcing roadmap

We want to explore **all three models over time**, not choose one permanently:

1. **Purchased finished goods — now:** buy printed shirts, receive into stock and sell from a warehouse. This dataset supplies the supported master/accounting/planning setup, not transactions.
2. **In-house printing — later:** buy blanks and transform them into printed shirts. Explore materials, production and costing when manufacturing capabilities exist. No BOMs, routings or pretend production stock movements are included now.
3. **Print-on-demand / supplier fulfillment — later:** a supplier prints and ships customer orders. Explore dropship procurement, fulfillment evidence and settlement explicitly; do not pretend warehouse receipts/issues implement this model.

## What these files do not do

Load the setup explicitly (not an automatic seed):

```sh
mise run init
mise run cli -- data-load validate test-companies/v23/data --json
mise run cli -- data-load preview test-companies/v23/data --json
mise run cli -- data-load run test-companies/v23/data --actor demo-loader
mise run web
```

Open http://localhost:5263. Default upsert is repeatable; insert-only/update-only modes are also supported.
See [loader behavior](../../src/integrations/DERP.DataLoader/README.md). Company metadata creates no
company/currency entity; posting mappings populate existing host configuration keys, not new domain setup tables.

There are no opening balances, stock quantities, orders, shipments, invoices, payments or journals here. Begin any future transaction scenario from separately loaded setup and use supported domain posting operations. Setup alone leaves stock and financial balances at zero in a fresh database.

Taxes, COGS, full inventory valuation, payment terms, fiscal periods, production, dropshipping and storefront integration are deliberately not modeled as working features. Future scenarios should make these limitations explicit rather than imply a complete retail ERP accounting loop.
