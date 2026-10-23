# Sales tax, shipping and posting design

This interview configures database-scoped sales posting and simulated tax, and checks required master data.
It does not establish legal tax compliance, enable unavailable adapters, or certify production readiness.
Do not put credentials or secrets in answers. Review the plan before applying it.

Version 2 includes explicit customer exemptions alongside simulated rates and shipping taxability.
For routine maintenance use `/settings/tax` (rates, shipping taxability, exemptions and unsaved previews)
and `/settings/sales-posting` (posting accounts). Those screens do not rewrite FDD decision history.
Existing v1 interviews and the supplemental simulated-tax-exemptions v1 remain available; no answers are automatically upgraded.

Answers apply only to the interview's selected database scope. Environment-specific settings can override global
values, and host environment/command-line overrides and configuration reload delays still apply. Verify effective
host behavior with a representative draft order; database configuration is not production readiness.

```fdd-definition
{"formatVersion":1,"id":"sales-tax-and-posting","version":2,"bindingVersion":1,"title":"Sales tax, shipping and posting"}
```

## business-context
What are you selling, where are customers located, and what tax or shipping assumptions need human review?

**Mapping notes:** This is a retained design decision, not executable configuration. If answered, explicitly review it and record a rationale. No prose is converted to rates, jurisdictions or settings.

```fdd-question
{"id":"business-context","kind":"essay","required":false,"binding":"review-note"}
```

## intended-use
Which implementation constraints apply?

**Mapping notes:** Sandbox use can proceed with simulated tax. Requiring a live tax provider blocks this version's application; it is not silently downgraded to the stub. Neither answer certifies production readiness.

```fdd-question
{"id":"intended-use","kind":"multiple","required":true,"binding":"intended-use","options":[{"id":"sandbox","label":"Learning / sandbox configuration"},{"id":"live-tax-required","label":"Real provider calculations are required before go-live"}]}
```

## chart-loaded
Has the chart of accounts been loaded or maintained in DERP?

**Mapping notes:** Yes does not bypass validation: selected accounts must exist, be active and have correct types. No creates a prerequisite to use DataLoader or GL maintenance; this interview never fabricates accounts or opening balances.

```fdd-question
{"id":"chart-loaded","kind":"boolean","required":true,"binding":"chart-loaded"}
```

## receivables-account
Which GL account should hold customer receivables?

**Mapping notes:** Select an active Asset account by public account number. Writes Sales:Accounts:Receivables. Changing a used AR control account requires an accounting migration/reconciliation plan, not this interview.

```fdd-question
{"id":"receivables-account","kind":"reference","required":true,"binding":"sales-ar","reference":"gl-account"}
```

## revenue-account
Which GL account should receive merchandise or service revenue?

**Mapping notes:** Select an active Revenue account. Writes Sales:Accounts:Revenue; this is separate from tax payable and freight revenue.

```fdd-question
{"id":"revenue-account","kind":"reference","required":true,"binding":"sales-revenue","reference":"gl-account"}
```

## cash-account
Which GL account should hold customer cash receipts?

**Mapping notes:** Select an active Asset account. Writes Sales:Accounts:Cash. Sales and Purchasing must use the same Cash account when Purchasing is configured. All selected posting roles must be distinct.

```fdd-question
{"id":"cash-account","kind":"reference","required":true,"binding":"sales-cash","reference":"gl-account"}
```

## manual-shipping
Will users enter shipping charges on sales orders?

**Mapping notes:** Yes asks for freight revenue and a customer ship-to setup probe. No records intent and skips those questions; it does not disable existing shipping commands, delete mappings or alter orders. There is no fictitious shipping-enabled configuration key.

```fdd-question
{"id":"manual-shipping","kind":"boolean","required":true,"binding":"manual-shipping"}
```

## shipping-revenue-account
Which GL account should receive shipping-charge revenue?

**Mapping notes:** Select an active Revenue account, distinct from the other roles. Writes Sales:Accounts:ShippingRevenue. Required only when manual shipping is selected.

```fdd-question
{"id":"shipping-revenue-account","kind":"reference","required":true,"binding":"sales-shipping","reference":"gl-account","when":[{"questionId":"manual-shipping","equals":true}]}
```

## ship-to-customer
Which customer will you use to verify the ship-to setup workflow?

**Mapping notes:** Select an active customer by customer number. DERP checks that this customer has an active ship-to. If missing, maintain/load customer addresses through the supported address workflow. This verifies a sample customer only, not every customer, and creates no address or order automatically.

```fdd-question
{"id":"ship-to-customer","kind":"reference","required":true,"binding":"customer-ship-to","reference":"customer","when":[{"questionId":"manual-shipping","equals":true}]}
```

## tax-provider
Which tax provider is intended?

**Mapping notes:** Only the configurable stub is implemented. TaxJar and Avalara are retained intentions with explicit blockers; they are not activated by writing a provider key. Provider composition still belongs to the hosts. Do not enter credentials here.

```fdd-question
{"id":"tax-provider","kind":"single","required":true,"binding":"tax-provider","options":[{"id":"stub","label":"Simulated configurable stub"},{"id":"taxjar","label":"TaxJar (adapter not implemented)"},{"id":"avalara","label":"Avalara (adapter not implemented)"}]}
```

## stub-rates
Which explicit simulated jurisdiction/type rates should the stub use?

Enter a JSON array, for example:
`[{"jurisdiction":"TEST-STATE","taxType":"sales","rate":0.05}]`

**Mapping notes:** Writes Tax:Stub:Rates. Rates are fractional (0.05 = 5%), from 0 to 1, with up to eight decimals and unique jurisdiction/type pairs. An explicit empty array means simulated zero tax, not a real exemption. Jurisdictions are user-supplied test labels; DERP does not infer nexus or legal rates. State/county/city rows add together, not compound, and every configured row applies to every destination: there is no address-based jurisdiction lookup. Each line/rate component rounds separately to cents away from zero. Empty rates retain explicit SIMULATED-NO-RATES evidence, not a customer exemption. The settings screen accepts percentages; this JSON requires fractional rates.

```fdd-question
{"id":"stub-rates","kind":"json","required":true,"binding":"stub-rates","when":[{"questionId":"tax-provider","equals":"stub"}]}
```

## shipping-taxable
Should the stub apply its test rates to shipping charges?

**Mapping notes:** Writes Tax:Stub:ShippingTaxable as true or false. This affects simulated calculations, not a jurisdiction-specific legal determination. Customer exemptions override this setting and zero the taxable basis of both merchandise and shipping. Changing this setting affects subsequent calculations only; explicitly review and recalculate affected draft orders. It does not re-rate accepted orders or historical invoices.

```fdd-question
{"id":"shipping-taxable","kind":"boolean","required":true,"binding":"shipping-taxable","when":[{"questionId":"tax-provider","equals":"stub"}]}
```

## exemptions
Which customers should be explicitly exempt from simulated sales tax?

Enter a JSON array of existing customer UUIDs and reasons, for example:
`[{"customerId":"00000000-0000-0000-0000-000000000001","reason":"Illustrative resale exemption"}]`
Use actual customer IDs from customer records/API; the example UUID is not seeded.
Enter `[]` explicitly if no customers should be exempt in this scope.

**Mapping notes:** Writes Tax:Stub:Exemptions in the same atomic plan as rates, shipping taxability and posting mappings. Each customer must exist and occur once, with a nonempty single-line reason of at most 500 characters. Inactive customers may retain exemptions. Missing customers block application; maintain/load them first at `/master-data/customers`. No customer, address or certificate is created. An unanswered question blocks this branch; `[]` explicitly clears scoped exemptions and masks inherited exemptions. Choosing an unsupported provider makes this answer inactive without deleting saved exemptions.

An exemption zeros merchandise and shipping taxable amounts, preserving configured component rates and customer/reason evidence. Non-exempt calculations retain stub provider v1; exempt calculations use provider v2. These provider versions are separate from this questionnaire's version. This is not a verified legal certificate: no expiry, certificate validation, filing, remittance or purchase tax is implemented.

Review and explicitly recalculate affected draft orders after changing rates or exemptions. Existing calculations are retained; accepted orders and historical invoices are never silently re-rated. Order line/delivery changes invalidate current tax; delivery orders require a current calculation before acceptance. Split invoices retain source tax allocations and final remaining pennies; posting credits tax payable separately from merchandise and shipping revenue. Applying this interview does not change orders, prepare invoices or post journals.

```fdd-question
{"id":"exemptions","kind":"json","required":true,"binding":"stub-exemptions","when":[{"questionId":"tax-provider","equals":"stub"}]}
```

## tax-payable-account
Which GL liability account should hold sales tax owed?

**Mapping notes:** Select an active Liability account. Writes Sales:Accounts:TaxPayable. This interview requires an explicit mapping even for a zero-rate test so later nonzero test invoices have a known posting role.

```fdd-question
{"id":"tax-payable-account","kind":"reference","required":true,"binding":"sales-tax","reference":"gl-account","when":[{"questionId":"tax-provider","equals":"stub"}]}
```
