# FedEx sandbox setup responsibilities

```fdd-definition
{"formatVersion":1,"id":"fedex-sandbox-setup","version":1,"bindingVersion":1,"title":"FedEx sandbox setup responsibilities"}
```

FedEx is available for staged sandbox credential setup only. Maintain test credentials at
[FedEx sandbox setup](/settings/freight/fedex). No rates, labels, shipment purchases or
connection tests are installed. Never put account numbers, API keys or secrets in answers,
notes or exports. Existing simulated freight and Ship Via routing remain unchanged.

## sandbox-responsibility

Who maintains the test account, and how will they keep production credentials out of sandbox setup?

Describe the responsible role and test-data handling, not credentials. Explicit review with
rationale is required. Database and backup access must be restricted: settings storage is
plaintext, not a secret vault. No FedEx account or credential prerequisite is needed to retain
this decision; saving partial credentials separately does not verify readiness.

**Mapping notes:** Reviewed `review-note` essay only; supported executable targets: none.
This interview never reads or writes `Freight:FedEx:Sandbox:AccountNumber`,
`Freight:FedEx:Sandbox:ApiKey` or `Freight:FedEx:Sandbox:ApiSecret`.
The settings operation owns bounded single-line validation, environment scoping, audited atomic
saves and stale-snapshot checks. Blank fields preserve inheritance; explicit clear masks it.
No answer enables a production provider or adds FedEx to the simulated rate catalog.

```fdd-question
{"id":"sandbox-responsibility","kind":"essay","required":true,"binding":"review-note"}
```
