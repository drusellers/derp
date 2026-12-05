# Demo carriers and service levels

Configure directly selected demo carriers, their service levels and fixed USD charges
per sales order. No ship-via abstraction, real FedEx/USPS adapter, label, tracking,
carrier bill or rate shopping is installed. Maintain these values at /settings/freight.
The existing simulated-freight v1 interview remains available for origin/warehouse and
posting prerequisites. This supplemental interview does not create origin addresses
or posting accounts. Existing orders and immutable quotes are never repriced.

```fdd-definition
{"formatVersion":1,"id":"freight-carriers","version":1,"bindingVersion":1,"title":"Demo carriers and service levels"}
```

## freight-catalog
Which carriers, service levels and fixed per-order charges should sales offer?

Enter a JSON array. Example:
`[{"id":"demo-postal","name":"Demo Postal","isActive":true,"levels":[{"id":"first-class","name":"First Class","calendarDays":null,"amount":5,"isActive":true}]}]`

**Mapping notes:** Replaces Freight:Carriers in the selected scope, not a row merge.
Built-ins are Demo Express: one-day / Next Day / $30 / 1 calendar day;
two-day / Two Day / $20 / 2 calendar days; three-day / Three Day / $10 /
3 calendar days. Demo Postal: first-class / First Class / $5 / no promised date.
Dates are planned ship date plus calendar days (weekends included), never guarantees.
Blank/null days retains no arrival estimate; it does not mean same-day or zero days.

Use 1–20 carriers, each with 1–20 levels; IDs use lowercase letters, digits and
hyphens (max 50), names fit 100 characters, and service IDs are unique across carriers.
Amounts are nonnegative numeric(19,2); days are 1–365 or null. At least one active
carrier/level must remain. Keep IDs stable when changing names. Deactivation blocks
new choices; old receipts retain the original carrier/service name, charge and dates.
No customer, warehouse, receipt, shipment, payment or GL document is created.

```fdd-question
{"id":"freight-catalog","kind":"json","required":true,"binding":"freight-catalog"}
```

## freight-catalog-default
Which service-level ID should new sales delivery forms initially select?

**Mapping notes:** Writes Freight:DefaultService. Must identify an active service
on an active carrier in the proposed catalog. The form derives its carrier from
this unique level ID; there is no separate routing abstraction. Built-in default
is three-day. Catalog and default apply atomically after authorized fresh review.
An unanswered or inactive choice is not consent to another default.

Sales selects carrier then service level; the server determines the charge. The
API also retains explicit external shipping amounts through its separate delivery
operation. Neither path charges once per shipment: split invoices allocate the
order's freight once. Resaving delivery invalidates tax, so recalculate affected
drafts explicitly. Acceptance freezes the existing charge as before.

Environment-specific configuration masks global values; host environment/CLI
overrides and polling reload delays still apply. DatabaseConfigured is not live
carrier readiness. Saved rates take effect on subsequent quotes, not old evidence.
A quote compares the selected runtime offering again before applying a late response.

```fdd-question
{"id":"freight-catalog-default","kind":"text","required":true,"binding":"freight-catalog-default"}
```
