# Vendor items and flat purchase prices

Purchasing owns the vendor/item catalog in `purchasing.supplier_items`. Vendors and Inventory
continue to own their masters; relationships use stable UUIDs, not editable public numbers.

## Maintain the catalog

Open **Vendor items and prices** at `/procure-to-pay/supplier-items`, or follow the link from an
item/vendor record. Browse by either master; select both to load and edit an existing pair.
The same pair cannot be duplicated. Save price, vendor item number, calendar-day lead time and preference:

- `UnitPrice`: nonnegative numeric(19,4), per item's immutable stocking unit; explicit zero is allowed.
- `VendorItemNumber`: required trimmed vendor reference, maximum 100 characters. It need not match our item number.
- `LeadTimeDays`: integer 0–3650, calendar days.
- `IsPreferred`: optional default source, at most one vendor per item. Selecting another clears the old preference
  atomically. All affected links require authorization; stale interactive saves return conflict.

An inactive vendor remains visible for history, but cannot be maintained or used for new PO commitments.
There are no quantity breaks, date-effective prices, multiple currencies, unit conversions or automatic buying.

## Buy from a vendor

A draft PO already names its vendor. Its item selector lists that vendor's linked items, showing vendor item number,
stocking unit and catalog price. Add/change operations and submission enforce the link in the backend too.
A legacy draft without links must have sourcing setup completed before submission. Accepted historical receiving
and billing continue using retained commercial terms, without retroactive catalog requirements.

Blank/null cost requests today's vendor/item price. An explicit cost is a buyer override; explicit zero means free.
Changing quantity alone with a populated agreed cost preserves that cost. Clearing it explicitly reapplies today's
catalog price. Never substitute Inventory.StandardPrice: that is a selling-price default, not purchase cost or valuation.

New PO lines snapshot vendor item number and agreed unit cost. Later catalog changes do not rewrite those snapshots.
Quantity/cost edits retain the original vendor item number. Operation evidence records resolved cost, catalog source/version
and buyer/default intent. Replaying a command UUID returns the original result even after catalog edits.

Purchase proposals expose supplier price/SKU/preference alongside lead time. On initial workspace load, an eligible active
preferred vendor is preselected; there is no automatic fallback for an inactive preferred vendor. Buyers may change source.
Untouched UI costs follow the selected supplier; manually edited costs stay put with an explicit reminder to review them.
Conversion still requires explicit costs and revalidates the vendor/item relationship atomically with PO creation.
Preference and prices do not change shortage arithmetic.

## API, CLI and imports

Existing API routes are retained. Supplier PUT requires `leadTimeDays`, `unitPrice`, `vendorItemNumber`,
`isPreferred` and `expectedVersion`. Use the current inquiry version for edits, empty UUID for a new pair.
Mutations retain antiforgery requirements. Inquiries remain bounded/authorized and include inactive vendors.

```sh
purchasing supplier-item list --item WIDGET --json
purchasing supplier-item set --item WIDGET --vendor SUPPLY --lead-time-days 3 \
  --unit-price 12.3456 --vendor-item-number SUP-WIDGET --preferred \
  --version 00000000-0000-0000-0000-000000000000 --actor buyer
```

DataLoader supplier rows require `vendorNumber`, `itemNumber`, `leadTimeDays`, `unitPrice` and
`vendorItemNumber`. Optional `isPreferred` preserves existing preference when omitted; new links default false.
Multiple explicit preferred vendors for one item are rejected. All setup still uses SupplierItemSetup in the caller's
atomic transaction; there is no independent supplier CRUD or partial import commit.

## Legacy/demo values and deployment

The SupplierItemPrices migration backfills existing supplier links only with price **1.0000** and SKU
**DEMO-<current item number>**, preference false. These are approved demo placeholders, not vendor quotes.
The UI flags DEMO item numbers for review. The v23 JSON sample contains explicit demo values too.
New records/imports require explicit values; no placeholder database defaults remain.

Existing PO costs, vendor item snapshots (null for old lines) and historical evidence remain unchanged.
Apply through the standalone migrations runner; do not reset a review database.

The `purchase-supplier-pricing` FDD records reviewed setup intent and placeholder review only.
It cannot apply prices, create links or certify the catalog from prose.
