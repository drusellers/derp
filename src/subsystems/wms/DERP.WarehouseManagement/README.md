# DERP.WarehouseManagement

First-class warehouse execution in schema `wms`: outbound shipments, durable pick tickets and confirmations, cartons/contents, work queues and execution policy operations.

See [warehouse execution](../../../../docs/warehouse-execution.md) for ownership, lifecycle, transaction guarantees, Web/API/CLI use, FDD review and explicit limitations.

Stock remains authoritative for quantities. Sales retains immutable dispatch results. Warehouse retains shared facilities, bins and allocation primitives. WMS reuses the trusted internal posting integration in one transaction; neither Sales nor Stock depends on WMS.
