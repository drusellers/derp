# CLI backlog

Deferred CLI work (the existing procure-to-pay and order-to-cash command groups remain available):

- [x] Planning and purchasing scheduling/setup CLI, HTTP operations and web UI — see [planning interfaces](docs/planning-interfaces.md). Shortage inquiry remains read-only; no proposals or automatic buying.
- [ ] Item packaged measurements CLI
  - Inspect/add/update/remove existing packaged measurement profiles through item-domain methods.
  - Require explicit represented stocking quantity, dimensions/length unit and gross weight/mass unit.
  - Preserve immutable stocking UOM and profile scope; do not introduce quantity conversions or invent missing measurements.
