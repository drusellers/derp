# Demo carriers and service levels

DERP's outbound sales freight is a teaching simulation. Sales chooses a [Ship Via](ship-via.md)
delivery requirement; routing picks the cheapest eligible active carrier/service.
This page maintains the underlying offerings. There is no real FedEx or USPS adapter,
live rate shopping, label, tracking, carrier bill or payment.

| Carrier | Service-level ID | Level | Per order (USD) | Transit |
| --- | --- | --- | --- | --- |
| Demo Express | one-day | Next Day | 30.00 | 1 calendar day |
| Demo Express | two-day | Two Day | 20.00 | 2 calendar days |
| Demo Express | three-day | Three Day | 10.00 | 3 calendar days |
| Demo Postal | first-class | First Class | 5.00 | No promised delivery date |

These are built-in demo defaults, not real carrier prices. Days include weekends,
with no business-day, holiday or cutoff model. First Class has null transit days
and null estimated delivery date; the system does not invent an arrival promise.
A selected service's fixed charge is per order, independent of packages, weight,
distance or split shipments. Existing tax and split-invoice allocation reuse it once.

## Setup and sales

At `/settings/freight`, edit carriers, service levels, active flags, USD charges,
transit days and the default service-level ID. A blank row is available for a new
carrier/level; save to get another blank row. Keep IDs stable when renaming.
Service IDs are globally unique. Deactivate offerings to stop new selections.
At least one active carrier/level and an active default must remain. An explicit
zero charge is supported. Blank days means no promise, not zero days.

The origin/default editor requires an active WarehouseFacility with a complete postal
address. The carrier editor does not require an origin yet, so setup can be layered.
Both forms use authorized, audited, atomic scoped saves with optimistic concurrency.
Save one before editing the other. Catalog and default service save together;
other keys, environments and existing metadata are preserved. Unchanged values
are not rewritten. Saving a carrier catalog replaces that scope's whole catalog.

Sales order details and Charges use Ship Via selectors, including without JavaScript.
The server resolves the policy to the cheapest eligible active offering; the quote
retains the intent and routing candidates. Direct carrier/service selection remains
available through API/CLI. See [Ship Via](ship-via.md) for constraints and tie-breakers.
A missing origin leads to setup, not an invented address. Legacy/manual deliveries
remain unchanged until explicitly saved again through the new form.

## Configuration and history

`Freight:Carriers` stores a typed JSON array of `{id,name,isActive,levels}`. Levels
contain `{id,name,isActive,calendarDays,amount}`. `Freight:DefaultService` is a
service-level ID (built-in three-day); its carrier is derived from that ID.
`Freight:DefaultOriginWarehouseId` remains the UUID of an addressed WarehouseFacility.
The catalog validator is shared by runtime, settings and the versioned
`freight-carriers` v1 FDD. Existing simulated-freight v1 interviews are retained.

Environment scope overrides global configuration. The host normally polls every
30 seconds; environment variables/command-line overrides can mask saved settings.
Settings pages show database sources and loaded defaults. Runtime quoting uses the
loaded catalog; database save does not imply immediate host reload. A late quote
compares the selected offering again, as well as order and address versions, before
applying it. Carrier changes do not affect existing orders or immutable receipts.

New quotes snapshot carrier and service IDs/names, charge, optional transit/arrival,
origin/destination and provider inputs/outputs. Provider version 2 and quote graph
version 2 identify the new semantics; old versions/evidence remain readable.
Stable command UUID/request/actor replay returns original results even after a
carrier is renamed, repriced or deactivated. A new intent needs a new UUID.
Requoting delivery invalidates tax. Explicitly recalculate draft taxes; acceptance
still freezes order contents. No automatic repricing, shipment or GL posting occurs.

## API and CLI

- `GET /api/sales/freight/services`: active runtime carrier/service offerings.
- `POST /api/oms/sales/orders/{id}/freight/quote`: `commandId, originWarehouseId,
  shipToId, billToId, serviceId, plannedShipDate`, and optional `carrierId`.
  If carrierId is supplied it must own the selected level. Omitting it derives
  the carrier from the unique service ID. Charges are server-derived; extra
  properties such as shippingAmount are rejected on the quote route.
- `POST /api/oms/sales/orders/{id}/delivery`: `commandId, shipToId, billToId,
  shippingAmount`. This intentionally supports freight calculated elsewhere,
  including explicit zero, without pretending it was a catalog quote. It clears
  the current quote reference but retains prior immutable receipts.
- `GET /api/oms/sales/orders/{id}/freight`: retained/current quote history.

Mutations retain existing authorization, antiforgery and idempotency requirements.
The CLI `sales order quote-freight` supports `--service` and optional `--carrier`,
with origin/default scope as before. `sales order delivery --shipping` remains
available for external/manual charges; the sales browser form does not expose it.

## Deployment

Run `mise run init` to apply the additive `ConfigurableFreightCarriers` Sales
migration before using the changed receipt model. It adds nullable carrier snapshots
and allows paired-null days/arrival. It does not backfill carriers, reprice orders,
or rewrite immutable evidence. SQL retention/ownership/current-quote protections
remain enabled. Downgrade is refused once new carrier/no-promise evidence exists,
rather than discard snapshots or invent delivery dates.
