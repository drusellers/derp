# ERP feature roadmap

Cross-feature review: [feature pattern checklist](docs/feature-checklist.md) — existing patterns, concrete coverage gaps, and a reusable checklist for new slices.

1. [ ] Inventory costing and cost of goods sold (COGS) — FIFO selected in [FMS evolution](plans/fms-evolution.md); runtime not implemented. Accounting Engine and Cost Management require later detailed plans/review. The [moving-average plan](plans/inventory-costing-and-cogs.md) and pure arithmetic/tests are historical, not the current runtime direction. See [current disposition](FINISH.md).
2. [ ] AR/AP aging — follow inventory costing/COGS. Use payment terms, due dates and as-of outstanding balances for aging buckets, collections and payment prioritization.

## Future exploration

- [ ] RMA / Returns — explore return authorization, physical returns and related credit/corrective documents.
- [ ] Subscriptions — especially interesting future exploration: SaaS plans, recurring billing, entitlements, renewals and cancellations.

# Infrastructure backlog

- [x] SMTP email transport behind `IEmailSender`: required TLS, bounded timeouts/cancellation, sanitized failures and transport tests. DERP.Configuration and Settings → Email provide write-only credentials and an explicit test email; FDD v2 maps non-secret settings/prerequisites without credential answers. Existing plaintext storage remains intentional for now. See [SMTP plan](plans/smtp-email.md) and [email documentation](src/platform/DERP.Email/README.md).
- [ ] Add encrypted sensitive settings to DERP.Configuration: protect stored credentials, define key custody/rotation and backup/recovery, migrate existing plaintext secrets, and preserve write-only UI/redaction. SMTP initially uses the current storage model; it does not claim encryption at rest.
- [ ] Explore a transactional-email HTTP API adapter behind `IEmailSender` after SMTP. Choose a provider deliberately; scope authentication, timeouts, error mapping, delivery evidence and webhook verification separately. Keep application callers independent of the transport.

# CLI backlog

Deferred CLI work (the existing procure-to-pay and order-to-cash command groups remain available):

- [x] Planning and purchasing scheduling/setup CLI, HTTP operations and web UI — see [planning interfaces](docs/planning-interfaces.md). Shortage inquiry remains read-only; explicit buyer-reviewed [purchase proposals](docs/purchase-proposals.md) now span API, UI and CLI. No automatic buying.
- [ ] Make data import a first-class onboarding workflow: copy source data into a designated import location when an import is initiated, then let users run the import process from the UI.
- [x] Item packaged measurements CLI and browser maintenance (`item measurements`; `/master-data/items/{id}/measurements`)
  - Inspect/add/update/remove existing packaged measurement profiles through item-domain methods.
  - Require explicit represented stocking quantity, dimensions/length unit and gross weight/mass unit.
  - Preserve immutable stocking UOM and profile scope; do not introduce quantity conversions or invent missing measurements.
