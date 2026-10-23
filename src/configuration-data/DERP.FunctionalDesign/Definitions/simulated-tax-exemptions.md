# Simulated customer tax exemptions

Use this supplemental interview alongside Sales tax, shipping and posting. Routine maintenance is at `/settings/tax`.
This configures the built-in simulation only, not a real provider, certificate registry or legal exemption determination.
Existing version-1 sales-tax interviews retain their original questions and mappings.

```fdd-definition
{"formatVersion":1,"id":"simulated-tax-exemptions","version":1,"bindingVersion":1,"title":"Simulated customer tax exemptions"}
```

## exemptions
Which customers should be explicitly exempt from simulated sales tax?

Enter a JSON array of customer UUIDs and reasons, for example:
`[{"customerId":"00000000-0000-0000-0000-000000000001","reason":"Illustrative resale exemption"}]`
Use actual existing customer IDs, available from customer records/API; the example UUID is not seeded.

**Mapping notes:** Writes `Tax:Stub:Exemptions` atomically in the interview's selected scope. Each customer must exist and occur only once; a nonempty single-line reason of at most 500 characters is required. Inactive customers may retain exemptions. No customer, address or certificate is created; missing customers block application and must be maintained/loaded first. `[]` explicitly clears exemptions in this scope, masking inherited exemptions. Host composition and overrides still apply.

An exemption makes merchandise and shipping taxable amounts zero while preserving configured component rates and the customer ID/reason in each new calculation's evidence. Removing it affects subsequent calculations only. Review and explicitly recalculate affected draft orders; accepted orders and historical invoices are never silently re-rated. Rates remain additive per-line components, not compounded, and do not select by destination. No purchase tax, expiry, certificate validation, filing or remittance is implemented.

```fdd-question
{"id":"exemptions","kind":"json","required":true,"binding":"stub-exemptions"}
```
