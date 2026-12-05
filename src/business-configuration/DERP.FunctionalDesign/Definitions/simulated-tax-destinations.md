# Destination-scoped simulated tax

Version 1 adds explicit ship-to country/region selectors to stub rates. Existing
sales/tax v1/v2 interviews remain available; their unscoped rows still apply everywhere.
This supplemental interview changes only rates and shipping taxability, not exemptions
or posting accounts. Routine maintenance is available at /settings/tax.

```fdd-definition
{"formatVersion":1,"id":"simulated-tax-destinations","version":1,"bindingVersion":1,"title":"Destination-scoped simulated tax"}
```

## stub-rates
Which demo rates should apply to each ship-to destination?

Example: `[{"jurisdiction":"US-TX","taxType":"sales","rate":0.03,"countryCode":"US","region":"TX"}]`

**Mapping notes:** Writes Tax:Stub:Rates using fractional rates (0.03 = 3%).
CountryCode and Region must either both be absent/null (global additive component)
or both be uppercase two-letter codes. Matching is case-insensitive against the
ship-to country/region; county, city, postal code and nexus are not inferred.
Matching components and global components add together, without compounding.
Unique jurisdiction/type/country/region pairs are required; a global and scoped
row cannot share a jurisdiction/type (that would duplicate a component). Rates are 0–1 with
at most eight decimals. Each line/component rounds to cents away from zero.
If any destination-scoped rows are configured, an unmatched destination blocks
calculation, never silently charges zero. An empty list means explicit simulated
zero tax, not an exemption. Customer exemptions still zero taxable merchandise
and freight while retaining selected rates and customer/reason evidence.

The US starter supplies a deliberately fictional 3% for 50 states, DC, AS/GU/MP/PR/VI
and AA/AE/AP (military codes are treated as demo US regions). No legal rates,
certificates, tax registration, filing or remittance are provided.
Scoped calculations retain provider version 3; historical v1/v2 evidence is unchanged.
Recalculate affected drafts explicitly; accepted orders/invoices are not re-rated.
Saving replaces the selected scope's rate list, not a row merge. Global scope
can be overridden by environment settings, host environment variables or CLI flags.

```fdd-question
{"id":"stub-rates","kind":"json","required":true,"binding":"stub-rates"}
```

## shipping-taxable
Should selected simulated rates also apply to freight?

**Mapping notes:** Writes Tax:Stub:ShippingTaxable as true/false in the same reviewed
atomic application. Exemptions override taxable basis for both goods and freight.
This is a simulation choice, not a jurisdiction-specific legal determination.
No exemptions, customer data, GL mappings or orders are created or changed.

```fdd-question
{"id":"shipping-taxable","kind":"boolean","required":true,"binding":"shipping-taxable"}
```
