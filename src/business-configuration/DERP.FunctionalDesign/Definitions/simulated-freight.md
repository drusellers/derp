# Simulated freight and shipping origins

Configure outbound sales freight for learning and testing. Prices are fixed USD charges per order:
1 calendar day/$30, 2 calendar days/$20, 3 calendar days/$10. They do not depend on weight, distance or packages.
The built-in service default is three-day. Estimates add calendar days to an editable planned ship date
(default today UTC), not actual shipping guarantees. No carrier purchase, label, tracking, payment or carrier bill is created.

Maintain addresses at /warehouse/warehouses and routine defaults at /settings/freight.
The interview checks existing data; it never creates warehouses or addresses from answers.
Review the exact scoped changes before applying. Host overrides and polling still apply; database configuration
is not runtime readiness. Existing orders/quotes are not changed: explicitly resave delivery and recalculate tax.
Manual freight, including zero, remains an explicit alternative. Split invoices allocate freight once across the order.

```fdd-definition
{"formatVersion":1,"id":"simulated-freight","version":1,"bindingVersion":1,"title":"Simulated freight and warehouse addresses"}
```

## freight-provider
Which freight provider do you intend to use?

**Mapping notes:** Simulated is the only executable provider. FedEx, USPS and UPS record future intent and block application;
they are not substituted or activated. No provider-selection key or credentials are written.

```fdd-question
{"id":"freight-provider","kind":"single","required":true,"binding":"freight-provider","options":[{"id":"simulated","label":"Simulated fixed freight"},{"id":"fedex","label":"FedEx (future)"},{"id":"usps","label":"USPS (future)"},{"id":"ups","label":"UPS (future)"}]}
```

## freight-origin
Which warehouse is the default shipping origin?

**Mapping notes:** Enter the exact warehouse code, e.g. MAIN. It must exist, be active, and have a complete postal address
(name, line1, optional line2, city, region, postalCode, two-letter countryCode).
Writes Freight:DefaultOriginWarehouseId using the resolved stable UUID. Orders may override the origin.
Missing data blocks application with a maintenance link; changing the warehouse stales a reviewed plan.
No arbitrary warehouse or address is created. Inventory-only warehouses may remain addressless.

```fdd-question
{"id":"freight-origin","kind":"reference","required":true,"binding":"freight-origin","reference":"warehouse","when":[{"questionId":"freight-provider","equals":"simulated"}]}
```

## freight-service
Which service should new simulated deliveries initially select?

**Mapping notes:** Writes Freight:DefaultService. Stable IDs one-day, two-day and three-day mean 1/$30, 2/$20 and 3/$10
calendar days/USD respectively. Rates are fixed, not editable configuration. Three-day is the built-in default.
An unanswered question is not inferred consent to apply a default.

```fdd-question
{"id":"freight-service","kind":"single","required":true,"binding":"freight-service","options":[{"id":"one-day","label":"1 day / $30"},{"id":"two-day","label":"2 days / $20"},{"id":"three-day","label":"3 days / $10 (default)"}],"when":[{"questionId":"freight-provider","equals":"simulated"}]}
```

## ship-to-customer
Which sample customer will verify destination setup?

**Mapping notes:** Checks an active customer by exact public number and at least one active customer-owned ship-to.
This checks one sample, not every order destination. It writes no settings or addresses.
Maintain customer addresses through /master-data/customers before refreshing the plan.

```fdd-question
{"id":"ship-to-customer","kind":"reference","required":true,"binding":"customer-ship-to","reference":"customer","when":[{"questionId":"freight-provider","equals":"simulated"}]}
```

## shipping-revenue-account
Which account receives freight charged to customers?

**Mapping notes:** Writes Sales:Accounts:ShippingRevenue using an existing active Revenue account number.
Reuses distinct-role/shared-cash/used-AR validation against preserved posting mappings.
Freight revenue is credited when an invoice posts, not when quoting or shipping. Configure other sales posting roles separately.
Selecting an account does not create a journal, payable, cash receipt or carrier expense.

```fdd-question
{"id":"shipping-revenue-account","kind":"reference","required":true,"binding":"sales-shipping","reference":"gl-account","when":[{"questionId":"freight-provider","equals":"simulated"}]}
```
