# Warehouse execution controls

Sales owns commercial demand. Warehouse management owns physical work. Stock owns posted quantities. Picking transfers stock into staging without shipping it; dispatch issues stock and records Sales fulfillment without invoicing.

This company-database-scoped review checks existing policies and prerequisites. Save policies at /warehouse/work before reviewing. Apply records the review only: it creates no policy, default, task, carton, movement or financial posting. No environment override applies to these warehouse-owned fields. Existing work retains its requirements; dispatch also rejects work missing newly required controls. No policy change upgrades or rewrites old work.

```fdd-definition
{"formatVersion":1,"id":"warehouse-execution","version":1,"bindingVersion":1,"title":"Warehouse execution controls"}
```

## facility
Which warehouse will execute this work?

**Mapping notes:** warehouse-facility checks warehouse.warehouses by exact code, active status and active owned default bin. Its identity, version and independent require_picking / require_packing fields enter the review fingerprint. Create or activate facilities and bins in warehouse maintenance. No master or default is created by this interview.

```fdd-question
{"id":"facility","kind":"reference","required":true,"binding":"warehouse-facility","reference":"warehouse"}
```

## picking
Must shipments use directed picking?

**Mapping notes:** warehouse-picking-policy compares the answer with warehouse.warehouses.require_picking, maintained through WarehouseExecutionOperations.SetPolicy with a stable command UUID, expected warehouse version and MaintainWarehouseExecutionPolicy permission. optional permits direct shipping and optional pick work; required blocks direct dispatch. A mismatch blocks review; applying this interview never writes the field.

```fdd-question
{"id":"picking","kind":"single","required":true,"binding":"warehouse-picking-policy","options":[{"id":"optional","label":"Picking optional; direct dispatch permitted"},{"id":"required","label":"Require directed pick confirmations"}]}
```

## staging
Which bin will be used as an example outbound staging location?

**Mapping notes:** warehouse-staging-bin checks an existing active bin in the selected warehouse using WAREHOUSE/BIN. Identity, ownership, active status and version enter the fingerprint. Shipments explicitly select a staging bin distinct from their source bins. This answer establishes no default. Optional picking shipments also require a valid staging bin at creation.

```fdd-question
{"id":"staging","kind":"reference","required":true,"binding":"warehouse-staging-bin","reference":"warehouse-bin","when":[{"questionId":"picking","equals":"required"}]}
```

## packing
Must all executable quantities be packed into closed cartons?

**Mapping notes:** warehouse-packing-policy compares the answer with warehouse.warehouses.require_packing, saved through the same authorized/versioned policy boundary. Packing is independent of picking: required packing with optional picking is supported. Carton contents describe protected physical stock; they never create a second balance or quantity movement. Mismatches block review. No policy is written on apply.

```fdd-question
{"id":"packing","kind":"single","required":true,"binding":"warehouse-packing-policy","options":[{"id":"optional","label":"Carton packing optional"},{"id":"required","label":"Require closed cartons for all shipped quantities"}]}
```

Teaching presets are examples, not a numeric runtime setting: direct execution, allocation controls, directed picking, carton packing, coordinated waves, advanced warehouse. Waves, directed putaway, automated replenishment, scan-device integrations, lot/serial tracking and automated container selection are not implemented. They cannot be enabled by answers or inferred from a teaching level.

Review and explicitly apply a fresh fingerprint. DatabaseConfigured confirms reviewed prerequisites and matching policy, not stock accuracy, production authorization, carrier readiness or financial valuation. Partial picks and shortages require explicit confirmations; unpick/unpack precede cancellation. Dispatch is irreversible here and requires a separate compensating business transaction rather than editing history.
