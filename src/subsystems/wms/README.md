# Warehouse Management System (WMS)

WMS groups three existing modules without merging their persistence or authority:

| Module | Schema | Authority |
| --- | --- | --- |
| [DERP.Warehouse](DERP.Warehouse/README.md) | `warehouse` | Facilities, bins, allocation grants/history |
| [DERP.Stock](DERP.Stock/README.md) | `stock` | Posted physical movements and derived on-hand quantities |
| [DERP.WarehouseManagement](DERP.WarehouseManagement/README.md) | `wms` | Outbound execution intent, pick work/confirmations, protected staging, cartons, queues and dispatch |

Commercial commitments and immutable commercial fulfillment/receipt results remain in Sales/Purchasing; financial documents and ledgers remain separate. Grouping Stock under WMS does not introduce valuation or COGS.

**Retained architectural exception:** WarehouseManagement directly references DERP.OrderToCash to reuse the trusted shared-transaction dispatch/fulfillment integration. No dependency inversion is attempted during filesystem relocation. See the [source map](../../README.md#existing-dependencies-and-architectural-exceptions).

See [warehouse execution](../../../docs/warehouse-execution.md) for current behavior and explicit limitations. Receiving, putaway, waving, replenishment, inventory control and work management are a destination capability map, not a claim that all workflows are implemented.
