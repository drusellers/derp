# Infrastructure backlog

- [ ] Implement SMTP email transport behind `IEmailSender`, with TLS, secret references, timeouts/cancellation and delivery-failure tests. Extend the email FDD with supported mappings/prerequisites; do not store credentials in interview answers. SMTP selection is blocked until implemented.

# CLI backlog

Deferred CLI work (the existing procure-to-pay and order-to-cash command groups remain available):

- [x] Planning and purchasing scheduling/setup CLI, HTTP operations and web UI — see [planning interfaces](docs/planning-interfaces.md). Shortage inquiry remains read-only; explicit buyer-reviewed [purchase proposals](docs/purchase-proposals.md) now span API, UI and CLI. No automatic buying.
- [ ] Make data import a first-class onboarding workflow: copy source data into a designated import location when an import is initiated, then let users run the import process from the UI.
- [ ] Item packaged measurements CLI
  - Inspect/add/update/remove existing packaged measurement profiles through item-domain methods.
  - Require explicit represented stocking quantity, dimensions/length unit and gross weight/mass unit.
  - Preserve immutable stocking UOM and profile scope; do not introduce quantity conversions or invent missing measurements.
