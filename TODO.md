# CLI backlog

Deferred CLI work (the existing procure-to-pay and order-to-cash command groups remain available):

- [ ] Planning and purchasing scheduling/setup CLI
  - Expose existing shortage previews by item/location/planning date, with incomplete-data and overdue-supply warnings.
  - Add PO line scheduling and its read-only preview alongside the existing sales scheduling commands.
  - Maintain supplier/item calendar-day lead times through the supported purchasing boundary.
  - Keep shortage inquiry read-only; do not invent reservations, automatic buying or PO proposals not yet implemented.
- [ ] Item packaged measurements CLI
  - Inspect/add/update/remove existing packaged measurement profiles through item-domain methods.
  - Require explicit represented stocking quantity, dimensions/length unit and gross weight/mass unit.
  - Preserve immutable stocking UOM and profile scope; do not introduce quantity conversions or invent missing measurements.
