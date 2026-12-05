# Warehouse management subsystem

WMS owns physical execution intent and work. Start with [DERP.WarehouseManagement](DERP.WarehouseManagement/README.md): picking, containerization, shipment preparation/dispatch and work queues live together until separate assemblies are justified.

Shared facilities/bins and allocation primitives remain in `../master-data/DERP.Warehouse`; authoritative quantity movements remain in `../supply-chain/DERP.Stock`. Commercial commitments remain in Sales/Purchasing; financial ledgers remain separate.

The destination capability map includes receiving, putaway, allocation, picking, waving, replenishment, containerization, shipping, inventory control and work management. This is an ownership map, not a claim that all those workflows are implemented. See [warehouse execution](../../docs/warehouse-execution.md).
