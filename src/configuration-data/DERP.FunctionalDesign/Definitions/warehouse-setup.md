# Warehouse and bin setup

A warehouse is a facility; a bin is a stock-holding position inside it. Planning and order schedules choose a warehouse. Receiving, allocation and shipping choose physical bins.

Maintain records at Warehouse → Warehouses and bins (/warehouse/warehouses). This interview checks existing setup and records reviewed intent. Applying it creates no warehouse, bin, allocation, shipment, receipt or configuration override. Setup is company-database scoped, not environment-specific.

```fdd-definition
{"formatVersion":1,"id":"warehouse-setup","version":1,"bindingVersion":1,"title":"Warehouse and bin setup"}
```

## facility
Which warehouse should this setup review check? Enter its exact code, for example MAIN.

**Mapping notes:** warehouse-facility references warehouse.warehouses by normalized warehouse code. The warehouse must be active and its designated default bin must exist, be active and belong to that warehouse. Create records in warehouse maintenance or use warehouse create / warehouse bin create with an explicit connection and audit actor. DataLoader accepts warehouses.json with nested bins and defaultBin. This binding only checks prerequisites; it writes no setting or master data. Identities, versions, active status and default-bin identity enter the reviewed fingerprint.

```fdd-question
{"id":"facility","kind":"reference","required":true,"binding":"warehouse-facility","reference":"warehouse"}
```

## default-bin
Which actual default bin should be verified? Enter WAREHOUSE/BIN, for example MAIN/DEFAULT.

**Mapping notes:** warehouse-default-bin references warehouse.bins using the owning warehouse code and warehouse-scoped bin code. The exact bin must be active, owned by the facility selected above and equal that facility's current DefaultBinId. Missing, inactive, foreign or non-default selections block review. Choose a replacement in bin maintenance, then refresh this interview. Applying a reviewed plan does not change the default or move stock. Both owner and bin versions are checked again on apply.

```fdd-question
{"id":"default-bin","kind":"reference","required":true,"binding":"warehouse-default-bin","reference":"warehouse-bin"}
```

## allocation
How will outbound bin allocation be selected?

**Mapping notes:** manual records the implemented policy only: choose bins/quantities, grant available physical stock to accepted scheduled sales lines, then ship against grants or explicitly release them. All withdrawals protect outstanding grants; warehouse changes and cancellation require explicit release first. automatic is an unsupported blocker, not a configurable feature. No quantity, policy key or background task is created.

```fdd-question
{"id":"allocation","kind":"single","required":true,"binding":"warehouse-allocation-policy","options":[{"id":"manual","label":"Manual bin and quantity selection"},{"id":"automatic","label":"Automatic picking or bin selection (unsupported)"}]}
```

## receiving
How will incoming stock reach storage bins?

**Mapping notes:** direct-bins records the implemented policy only: receive directly into active bins in the PO line's scheduled warehouse, optionally splitting one commercial receipt line across bins. The receipt/accrual is extended once per PO line. staging-tasks blocks review because separate staging/putaway tasks are not implemented. No receiving task, setting or posting is inferred.

```fdd-question
{"id":"receiving","kind":"single","required":true,"binding":"warehouse-receiving-policy","options":[{"id":"direct-bins","label":"Receive directly into storage bins"},{"id":"staging-tasks","label":"Separate staging and putaway tasks (unsupported)"}]}
```

Review and apply a fresh fingerprint explicitly. DatabaseConfigured means these prerequisites and decisions were reviewed; it does not certify stock accuracy, shipment readiness, production authorization or financial valuation. Bin quantity tracking does not select a financial cost-pool scope.
