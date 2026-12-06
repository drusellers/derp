# Sales-order tax, customer addresses and shipping charges

## Simulated freight

For outbound sales, select **Ship Via**, the delivery requirement, on the order or delivery/charges page. Routing chooses the cheapest eligible demo carrier service; see [Ship Via](ship-via.md).
The server derives the charge from the editable demo catalog at `/settings/freight`.
Demo Express starts with Next Day/$30, Two Day/$20, Three Day/$10 (default), using calendar days including weekends.
Demo Postal offers First Class/$5 with no promised delivery date. Charges are fixed per order, independent of
weight, dimensions or distance. These are demo carriers, not real FedEx/USPS adapters. Ship Via is a separate configurable delivery requirement.
See [carriers and service levels](freight-carriers.md) for setup, API contracts, evidence and deployment.

Maintain a complete origin postal address at `/warehouse/warehouses/{id}`, then select the default
origin/service at `/settings/freight` or through `simulated-freight` v1 FDD. The supplemental `freight-carriers` v1 FDD configures the editable catalog/default. Orders can override the origin.
Inventory-only/legacy warehouses may remain addressless; simulated quoting requires an active addressed origin
and active customer-owned destination. Missing defaults never cause a guessed origin.

Saving simulated delivery records immutable `sales.sales_order_freight_calculations` with origin/destination
snapshots, provider/version, service, currency/amount, planned/estimated dates and input/output evidence.
Order pages render readable current/historical receipts suitable for browser printing. These are simulated
quotes, not payment receipts or purchased carrier services. Requote explicitly after master/default edits;
old evidence never changes. Manual freight (including zero) clears the current quote, not its history.

Both paths invalidate tax and feed existing `ShippingAmount`, tax-on-freight, split-invoice allocation and
shipping-revenue posting. Fixed freight is charged once across split invoices, not per shipment.
Saving a quote creates no GL journal, stock movement, cash receipt or carrier bill.

API: `POST /api/oms/sales/orders/{id}/freight/quote` takes `commandId, originWarehouseId, shipToId, billToId,
serviceId, plannedShipDate` and optional `carrierId`; prices are server-derived and extra request properties are rejected.
`GET /api/oms/sales/orders/{id}/freight` reads retained evidence. Commands require antiforgery and stable UUIDs.

## Implemented flow

1. Maintain customer-owned ship-to/bill-to addresses.
2. Select Ship Via on a draft order; the server routes to an eligible service and supplies freight. API integrations can instead provide an externally calculated amount.
3. Explicitly calculate tax through `DERP.Tax.ITaxProvider`.
4. Accept the order only with a current calculation when delivery tax is required.
5. Prepare full/split invoices with retained tax allocations and freight; post AR, merchandise revenue,
   shipping revenue and sales tax payable atomically.

There is no carrier integration, rate shopping or automatic address validation. The initial provider is a
**configurable simulation**, not TaxJar/Avalara or a claim of tax compliance. No external accounts/credentials
are needed, and no real tax API calls are made. Purchase-side tax remains deferred.

## Ownership and identities

- `DERP.Customers` owns `customers.ship_tos` and `customers.bill_tos`: UUID, customer UUID, customer-scoped
  code, active flag, normalized postal data, audit and optimistic version. Deactivate rather than delete.
- `sales.sales_orders.ship_to_id` is a real **composite FK with customer_id** to `customers.ship_tos`.
  A different customer's destination cannot be assigned, even through SQL. Bill-to has the same ownership rule.
- The order snapshots the selected postal data. Updating an address master does not silently move an existing
  order. Saving delivery again with a new command UUID explicitly refreshes its snapshot.
- Order headers retain `subtotal`, `shipping_amount`, `tax_amount`, `total`, `tax_required` and
  `current_tax_calculation_id`. Subtotal is the sum of two-decimal, away-from-zero line extensions.
- `sales.sales_order_tax_calculations` retains successful calculation batches: provider/version/provider ID,
  simulated flag, complete request/response evidence, SHA-256 input fingerprint, actor/time and total.
- **`sales.sales_orders_tax`** retains each batch's line/shipping jurisdiction/type components, taxable basis,
  rate and tax amount. Its calculation FK identifies the provenance. The order's **current batch** sums to the
  header tax amount; old batches remain history and must not be summed into current tax owed.
- `receivables.invoice_taxes` retains allocations from immutable source tax components. Invoice headers retain
  their source calculation, address snapshots, subtotal, freight, tax and total. Cancelled drafts retain all evidence.

SQL constraints enforce address ownership, order/header/component totals and invoice totals/charge allocation
limits. Deferred triggers allow header and detail changes to commit atomically. Tax evidence/allocations cannot
be rewritten/deleted/truncated through deployment schemas. As with other workflows, database credentials remain
trusted: raw SQL INSERT is not an authorized business API.

## Tax maintenance

Open `/settings/tax` from Setup or an order's delivery/tax page. Maintain percentage-based jurisdiction/type rows, taxable shipping and explicit customer exemptions, and preview unsaved form values. Unscoped rows apply everywhere; paired country/region codes select rows matching the ship-to destination. Matching rows add together without compounding; no county/city/postal-code lookup or nexus determination is inferred. Tax-payable account maintenance links to `/settings/sales-posting`.

`Tax:Stub:Exemptions` stores `[{"customerId":"EXISTING-CUSTOMER-UUID","reason":"Resale simulation"}]`. Each customer must exist and occur once, with a single-line reason of 1–500 characters. `[]` explicitly clears exemptions for the scope. Exemptions zero merchandise and shipping taxable amounts while retaining component rates and customer/reason evidence. They are not verified legal certificates. The web and CLI use the same stub behavior; legacy unscoped non-exempt calculations retain provider v1 and exempt calculations use v2. Destination-scoped calculations use v3 and retain the matched rates and ship-to country/region. No filing/remittance is added.

The FDD `sales-tax-and-posting` v2 covers rates, shipping taxability, exemptions and posting mappings in one reviewed atomic plan. The supplemental `simulated-tax-exemptions` v1 remains available for exemption-only setup; sales-tax-and-posting v1 and existing interviews are retained unchanged. See [settings screens](settings-screens.md) for scoping, authorization, stale-save and runtime-override details. Recalculate affected draft orders explicitly; accepted orders and historical invoices are not re-rated.

## Tax provider contract

`src/platform/DERP.Tax` is dependency-free. `ITaxProvider.Calculate(TaxRequest, CancellationToken)` is asynchronous
and transport-neutral. Requests include stable request/order/customer UUIDs, date, currency, snapshotted ship-to,
optional bill-to/origin and line references/quantities/prices/amounts. Shipping is a separate `shipping` reference.
Results identify the provider/version/calculation ID, simulation status, jurisdiction/type components and evidence.
A zero result is still explicit evidence; omitting line results is an invalid/incomplete provider response.

`CalculateOrderTax` first reads an authorized consistent snapshot, calls the provider **outside database
transactions**, then reauthorizes and compare-and-applies against the quoted order version. Stale responses
are blocked. Provider calls are never repeated by automatic database transaction retries. Adapters must pass
`RequestId` through as provider correlation/idempotency: simultaneous callers may quote the same request before
one commits, but they cannot apply it twice. Retrying an already successful command returns its original receipt
without calling the provider again. A failed atomic write may require quoting the same request again; retain its UUID.
Provider failures/invalid responses never become a zero-tax result and never partially replace a calculation.
Cancellation propagates. Failed provider calls are not successful calculation history.

Future TaxJar/Avalara adapters implement this interface and are selected in host composition. They must supply
merchant origin/nexus/registration configuration as required, bound timeouts, sanitize retained provider evidence
(no credentials), and distinguish calculation from commit/remit/refund. None of those production integrations
or tax-document commit/refund lifecycles is implemented in this slice.

## Guided setup

Use the [Functional Design Document workflow](functional-design.md) at `/functional-design` to decide posting roles, simulated tax behavior and shipping intent, check required master data, and review exact configuration changes before application. The questionnaire records unsupported TaxJar/Avalara intentions as blockers, not activated adapters.

## Stub configuration

`Tax:Stub:Rates` is a JSON array of explicit fractional test rates, not a jurisdiction lookup engine:

```json
[
  { "jurisdiction": "TEST-STATE", "taxType": "sales", "rate": 0.05 },
  { "jurisdiction": "TEST-COUNTY", "taxType": "sales", "rate": 0.0125 }
]
```

`Tax:Stub:ShippingTaxable` is `true` by default. Set false to retain an explicit zero-taxable shipping result.
Rates must be 0–1 with at most eight decimals and unique jurisdiction/type/country/region pairs.
Global and scoped rows cannot share the same jurisdiction/type component key.
Optional `countryCode` and `region` must both be present (uppercase two-letter codes) or both absent/null.
Unscoped rows apply everywhere; scoped rows match ship-to country/region case-insensitively. Matching and
global rows add together. If scoped rows exist, an unmatched destination blocks calculation rather than
inventing zero tax. Selected rates apply to merchandise and, if enabled, freight, rounding **each component**
to cents away from zero. Example scoped row:
`{"jurisdiction":"US-TX","taxType":"sales","rate":0.03,"countryCode":"US","region":"TX"}`.
Use `mise run starter:tax` for the [59-jurisdiction 3% demo layer](../test-data/tax/us/README.md).
The supplemental `simulated-tax-destinations` v1 FDD captures reviewed rates/shipping without changing exemptions.
Unconfigured/empty rates produce explicitly labeled `SIMULATED-NO-RATES` zero components, not a real exemption.
All request amounts are currently USD, matching this slice's single-currency limitation.

The web host resolves an injectable `ITaxProvider` and database-backed configuration normally; CLI composes the
same stub from scoped database configuration (`--environment` supported). Configure using the existing CLI:

```bash
mise run cli -- config set Tax:Stub:Rates --value '[{"jurisdiction":"TEST-STATE","taxType":"sales","rate":0.05}]' --actor setup
mise run cli -- config set Tax:Stub:ShippingTaxable --value true --actor setup
mise run cli -- config set Sales:Accounts:TaxPayable --value 2200 --actor setup
mise run cli -- config set Sales:Accounts:ShippingRevenue --value 4100 --actor setup
```

Create the GL accounts explicitly first: TaxPayable must be an active **Liability**; ShippingRevenue an active
**Revenue**. They must be distinct from the existing Receivables/Revenue/Cash mappings and each other.
Missing/invalid mappings block posting when the corresponding charge is nonzero, with no partial journal.
Zero-charge legacy invoices need no new mappings. DataLoader's existing fixed posting-key contract is not expanded;
set these new optional mappings using configuration maintenance.

## Financial behavior and splitting

- Any draft line/quantity/price change or delivery/freight change invalidates current tax (`current_tax_calculation_id`
  becomes null, tax amount zero). Old calculations remain immutable. Explicit recalculation is required before acceptance.
- Accepted/historical order content is frozen. No silent tax re-rating at invoice preparation/posting.
- Line tax components allocate by selected quantity for that line; freight and shipping tax allocate by merchandise
  value (quantity fallback for zero-priced orders). Final remaining selections receive each remaining penny.
- Draft and posted invoices both consume allocation capacity; cancelled drafts release it. Each component's
  non-cancelled allocations cannot exceed the source amount. Concurrent preparation uses the existing SERIALIZABLE
  whole-operation retry boundary, not independent invoice/GL writes.
- Line extension rounding remains unchanged. PrepareInvoice graph v2 blocks penny splits that would overbill,
  mismatch the final line extension, or strand remaining quantities with no billable cents. Bill a compatible
  larger quantity instead; no hidden selling-price change/rounding adjustment is invented.
- Posting debits AR for the full invoice; credits merchandise Revenue for subtotal, ShippingRevenue for freight,
  and TaxPayable for tax. Receipt/application/statement/reconciliation use the inclusive invoice total.
- Existing addressless untaxed service orders remain supported. Their FKs are nullable; no migration fabricates
  addresses or historical taxes. Selecting delivery opts into the tax-required workflow. This is an explicit
  compatibility mode, not an automatic legal tax-exemption determination.

SubmitOrder v2, PrepareInvoice v2 and PostInvoice v2 retain their v1 graph definitions for historical rendering.
SetOrderDelivery and CalculateOrderTax have versioned v1 decisions and immutable operation receipts.

## UI

- Customer edit → **Bill-to and ship-to addresses**:
  `/master-data/customers/{id}/addresses` supports new/edit/deactivate with optimistic versions.
- Sales-order details → **Delivery, freight and tax**:
  `/order-to-cash/orders/{id}/charges` selects customer-owned addresses, enters freight, saves delivery,
  explicitly calculates tax and displays all calculation batches, current/historical distinction and provenance.
- Order and invoice details show subtotal/freight/tax/total. Invoice tax allocations link back to source evidence.

Forms retain antiforgery and stable command UUIDs; validation/provider errors do not create new successful tax
history. Postal fields disable operator-profile autofill. The host is still a local dev/test workbench with a
fixed audit actor and permissive dev authorizer, **not production authentication/authorization**.

## API

Successful responses use the shared `data/meta/links` envelope. HTTP writes require cookie and
`X-CSRF-TOKEN` from `GET /api/antiforgery`, including address setup.

| Method | Path | Inputs |
| --- | --- | --- |
| GET | `/api/mdm/customers/{customerId}/addresses` | Bounded ship-to/bill-to lists, including inactive records and versions |
| PUT | `/api/mdm/customers/{customerId}/ship-tos/{id}` | Address request below; route ID must match body |
| PUT | `/api/mdm/customers/{customerId}/bill-tos/{id}` | Same address request |
| POST | `/api/oms/sales/orders/{id}/delivery` | `commandId`, `shipToId`, optional `billToId`, required explicit `shippingAmount` |
| POST | `/api/oms/sales/orders/{id}/tax/calculate` | `commandId` (retain for retry) |
| GET | `/api/oms/sales/orders/{id}/tax` | Order totals plus retained calculation batches and all component results |

Address request (version omitted only for creation; include returned version to edit):

```json
{
  "id": "ADDRESS_UUID", "code": "MAIN", "isActive": true,
  "address": {
    "name": "Acme Receiving", "line1": "1 Main St", "line2": null,
    "city": "Austin", "region": "TX", "postalCode": "78701", "countryCode": "US"
  }
}
```

Codes are customer-scoped normalized public keys; UUIDs identify relationships. Postal data requires recipient,
street/city/region/postal code and a two-letter country code. Address normalization is not a postal verification service.
Writes return normal Problem Details for bad input (400), denied access (403), missing resources (404),
blocked/stale/conflicting requests (409). Tax provider failure returns **502**, never an ordinary tax rejection
or zero calculation. Unexpected database/infrastructure errors remain server errors. Responses are `no-store`.

## CLI

```bash
sales address list --customer ACME --json
sales address set-ship-to --customer ACME --file ship-to.json --actor setup --json
sales address set-bill-to --customer ACME --file bill-to.json --actor setup --json
sales order delivery ORDER_UUID --ship-to MAIN --bill-to HQ --shipping 10.01 --command-id CALLER_UUID --actor sales
sales order calculate-tax ORDER_UUID --command-id CALLER_UUID --actor sales --json
sales order tax ORDER_UUID --json
sales operations --json
sales graph SubmitOrder --version 1     # retained definition; omit version for current
sales graph CalculateOrderTax --json
```

Address files use the API body above; `--file -` reads stdin. Delivery resolves exact ship-to/bill-to codes within
the order's customer. Omit bill-to when not selected. Existing invoice preparation/posting commands automatically
carry allocations. Provider failures exit 5; blocked commands exit 2; stale address versions exit 4.

## Migrations and verification

Run `mise run db:migrate` before the new UI/API/CLI. CustomerAddresses precedes SalesOrderTaxAndShipping;
InvoiceTaxAndShipping follows Sales. Existing order subtotals are backfilled from their rounded lines and existing
invoice subtotals from their retained totals; tax/freight remain zero. Downgrade dependent Receivables migrations
before Sales, and Sales before customer addresses—never bypass dependencies with CASCADE.

Tests cover current/history sums, ownership FKs, address snapshots, invalidation, provider failures and late
responses, atomic evidence rollback, split/final-penny allocation, cancellation/release, concurrent invoicing,
SQL retention, inclusive GL/settlement/reconciliation and API/UI/CLI round trips. Generate review SQL with
`dotnet run --project src/hosts/DERP.Migrations -- script`; runtime hosts never migrate implicitly.
