# Source map

DERP is organized as subsystems, cross-module business processes and shared supporting capabilities. All 31 existing source assemblies are accounted for; no placeholder assemblies are introduced. Grouping does not change namespaces, database schemas, module identity or transaction boundaries.

[Business data classification](../docs/data-classification.md) defines configuration, master and transaction **resources**, independently of these folders. `/api/resources` describes implemented interfaces; discovery and subsystem membership never grant permission or enable CRUD.

## Operational subsystems

| Folder | Assemblies | Implemented responsibility |
| --- | --- | --- |
| [subsystems/oms](subsystems/oms/) — Order Management System | DERP.Sales | Order entry, agreed pricing, approvals, schedules and immutable commercial shipment results |
| [subsystems/wms](subsystems/wms/README.md) — Warehouse Management System | DERP.Warehouse, DERP.Stock, DERP.WarehouseManagement | Facilities/bins, allocations, authoritative physical quantities, pick work, protected staging, cartons, dispatch and queues |
| [subsystems/fms](subsystems/fms/) — Financial Management System | DERP.GL, DERP.Receivables, DERP.Payables, DERP.PaymentTerms | General ledger, fiscal periods, AR/AP, settlement, credit and shared payment terms |
| [subsystems/pms](subsystems/pms/) — Purchasing Management System | DERP.Purchasing | Purchase orders/approvals, supplier pricing/lead times and commercial goods-receipt results |
| [subsystems/ims](subsystems/ims/) — Inventory Management System | DERP.Inventory, DERP.Planning | Item master/stocking units/measurements, shortage analysis, ATP and buyer-reviewed purchase proposals |
| [subsystems/mdm](subsystems/mdm/) — Master Data Management | DERP.Customers, DERP.Vendors | Shared customer/vendor identities and customer-owned addresses; no financial balances or duplicated process-specific masters |

TMS (Transportation Management System) is a capability label, **not an extracted subsystem/project**: simulated freight, carrier/service catalogs and Ship Via routing remain embedded in DERP.OrderToCash. Extraction is deferred.

## Supporting groups

| Folder | Existing assemblies / responsibility |
| --- | --- |
| [processes](processes/) | DERP.OrderToCash and DERP.ProcureToPay coordinate commercial lifecycle, quantity/financial posting and settlement across modules |
| [integrations](integrations/) | DERP.EDI, DERP.EdiIntegration, DERP.DataLoader: generic X12, reviewed ERP adapters and explicit atomic setup loading |
| [business-configuration](business-configuration/README.md) | DERP.FunctionalDesign and DERP.Onboarding: reviewed decisions/application evidence, discovery/progress and explicit verification; setup stays with the domain owner |
| [platform](platform/) | DERP.Abstractions, DERP.Configuration, DERP.Data, DERP.Email, DERP.IAM, DERP.Llm, DERP.Tax, DERP.UI: shared contracts, infrastructure and technical services |
| [hosts](hosts/) | DERP.Web, DERP.CLI, DERP.Migrations: composition and entry points |

Tests remain flat under `../tests`; the historical DERP.Accounting.Tests name covers both processes and WMS integration. Routes such as `/order-to-cash`, `/procure-to-pay` and `/master-data` remain unchanged; they are not filesystem aliases.

## Ownership and persistence boundaries

A subsystem can contain multiple independent module schemas. WMS is the clearest example:

| Module | Schema | Authoritative for |
| --- | --- | --- |
| DERP.WarehouseManagement | `wms` | Execution intent, assignments, confirmations, cartons and dispatch work |
| DERP.Warehouse | `warehouse` | Facilities/bins, physical allocation grants and retained allocation history |
| DERP.Stock | `stock` | Immutable posted physical movements and derived on-hand quantities |

Sales/Purchasing retain commercial commitments and posted commercial results. FMS owns financial documents and ledgers; moving Stock under WMS does not turn quantities into valuation or implement COGS. IMS owns item identity/planning, not a second stock balance. MDM's grouping does not move item or warehouse masters out of their operational owners.

Modules retain their existing entities, invariants, schemas, migration contexts/history, UUIDs and shared contracts. Platform contracts remain in DERP.Abstractions. No data migration, reset, namespace change or business-operation behavior change accompanies this reorganization.

## Existing dependencies and architectural exceptions

The directory hierarchy is an ownership map, not an assertion of a perfectly layered assembly graph. The catalog shows **actual direct ProjectReference edges**, not conceptual collaboration, transitive closure or database foreign keys.

| Caller | Existing non-platform dependencies | Reason / boundary |
| --- | --- | --- |
| WMS / DERP.Stock | IMS / DERP.Inventory; WMS / DERP.Warehouse | Item units/identity, physical locations and protected allocations; Stock remains the movement posting authority |
| **WMS / DERP.WarehouseManagement** | **processes / DERP.OrderToCash** | **Explicit architectural exception:** reuses the trusted transaction session and internal fulfillment boundary so dispatch, stock issues, grant consumption, commercial results and credit checks remain atomic. Do not invert/extract this dependency during relocation. Sales/Stock do not reference WMS execution. |
| IMS / DERP.Planning | OMS / Sales; PMS / Purchasing; WMS / Stock and Warehouse; MDM / Vendors; processes / ProcureToPay | Existing planning inquiry/proposal coordination and reviewed PO conversion. The module-to-process dependency is also retained explicitly, not hidden by subsystem grouping. |
| DERP.OrderToCash | OMS / Sales; FMS / GL and Receivables; IMS / Inventory; WMS / Stock and Warehouse; MDM / Customers | Existing order-to-cash coordination and shared-transaction posting; simulated TMS capabilities stay here |
| DERP.ProcureToPay | PMS / Purchasing; FMS / GL and Payables; IMS / Inventory; WMS / Stock and Warehouse; MDM / Vendors | Existing receipt/accrual, billing and settlement coordination |
| DERP.EdiIntegration | Customers, Vendors, Inventory, Purchasing, OrderToCash and DERP.EDI | Reviewed inbound drafts and test-only outbound preview; business modules do not depend on EDI |
| DERP.DataLoader | Customers, Vendors, Inventory, Warehouse, GL, Receivables and ProcureToPay | Explicit setup integration, not a new owner of business records |
| DERP.FunctionalDesign | Customers, Warehouse, GL, OrderToCash and ProcureToPay | Existing prerequisite checks and whitelisted reviewed configuration application; business setup remains domain-owned |

Receivables/Payables reference PaymentTerms within FMS. Hosts compose the modules they expose. Platform dependencies are omitted above for readability, not removed. See [warehouse execution](../docs/warehouse-execution.md) for the retained safety guarantees. A future dependency cleanup must be its own design/change with equivalent transaction and authorization tests.

## Subsystem/module discovery

`subsystems/catalog.json` is the code-owned registry of six subsystem keys/names and their 13 module keys/assembly names. Other source assemblies remain in their supporting category and have no subsystem membership.

`scripts/module-catalog.mjs` recursively discovers source projects, excluding build/dependency directories, and evaluates MSBuild Description, AssemblyName and ProjectReference metadata. It rejects duplicate keys/assemblies, missing descriptions, references outside the discovered catalog, stale membership and membership inconsistent with source location. No placeholder project or compiler-pruned assembly reference is used to infer membership.

The embedded module catalog carries a stable module `key`, existing assembly `name`, source `category`, optional `{key,name}` subsystem and direct dependencies. `/documentation/modules` groups the directory and Mermaid graph by subsystem, with processes/business configuration/integrations/platform/optional hosts alongside them. The directory lists the six subsystems first, then supporting groups, with each group collapsed initially. Native disclosure controls work without JavaScript; enhanced controls expand/collapse all groups and reveal groups targeted by module/dependency links. This is presentation only; the graph and dependency metadata are unchanged. Membership is descriptive: it does not alter onboarding, navigation, configuration, composable-screen registration or authorization.

Vocabulary: **ERP (DERP) → subsystem (WMS) → module (WarehouseManagement) → capability (Picking) → operation (Confirm pick)**. Only subsystem/module membership is catalog metadata in this change; capabilities and operations are not invented as new registry entities.
