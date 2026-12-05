# Ship Via delivery requirements

Sales chooses a delivery requirement, not a carrier. Configure Ship Via at
/settings/ship-via; maintain carrier offerings separately at /settings/freight.
Routing selects the cheapest active allowed demo service with a known transit time
within the requirement. Ties prefer faster transit, then ordinal carrier/service IDs.
No live carrier rates, performance scoring, business-day calendar or guarantee exists.

```fdd-definition
{"formatVersion":1,"id":"ship-via","version":1,"bindingVersion":1,"title":"Ship Via delivery requirements"}
```

## ship-via-catalog
Which delivery requirements should Sales offer?

Supply a JSON array, for example:
`[{"id":"standard","name":"Standard","maximumCalendarDays":3,"allowedServiceIds":["one-day","two-day","three-day"],"isActive":true}]`

**Mapping notes:** Replaces Freight:ShipVia in this scope after explicit fresh review,
not a row merge. IDs use lowercase letters, digits and hyphens (max 50), names fit
100 characters; maximum calendar days is 1–365. Use 1–50 unique options, each with
1–400 unique existing service IDs. At least one option must remain active. Each active
option must have an eligible active offering in the saved carrier catalog. Unknown
transit cannot meet a timed requirement. Configure offerings first; this interview
creates no carrier, warehouse, order, shipment, payment or posting account.
Keep IDs stable. Deactivate rather than reuse. No carrier success-rate data is assumed.

```fdd-question
{"id":"ship-via-catalog","kind":"json","required":true,"binding":"ship-via-catalog"}
```

## ship-via-default
Which active Ship Via ID should new Sales delivery forms select?

**Mapping notes:** Writes Freight:DefaultShipVia atomically with the proposed catalog.
It must be active and routable. Built-in starter: standard (3 calendar days), two-day
(2), next-day (1), default standard. Days include weekends. Prices remain the demo
catalog's fixed USD charge per order, not live rate shopping. Each quote snapshots
Ship Via, eligible candidates, selected carrier/service and charge in immutable evidence.
Requote affected drafts explicitly; resaving delivery invalidates tax. Old quotes and
accepted orders are not rewritten. Host overrides and polling still apply;
DatabaseConfigured is not runtime readiness or a delivery guarantee.

```fdd-question
{"id":"ship-via-default","kind":"text","required":true,"binding":"ship-via-default"}
```
