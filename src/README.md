# Source map

DERP is organized as subsystems, cross-module business processes and shared supporting capabilities. All source assemblies are accounted for by owner module definitions or explicit host inventory; no placeholder assemblies are introduced. Grouping does not change namespaces, database schemas, module identity or transaction boundaries.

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

TMS (Transportation Management System) is a capability label, **not an extracted subsystem/project**: simulated freight, carrier/service catalogs and Ship Via routing remain embedded in DERP.SalesOperations. Extraction is deferred.

## Supporting groups

| Folder | Existing assemblies / responsibility |
| --- | --- |
| [operations](operations/) | DERP.SalesOperations and DERP.PurchasingOperations own commercial lifecycle, quantity/financial posting and settlement across modules |
| [processes](processes/) | DERP.Processes owns optional code-defined learning metadata and evaluation contracts, never business execution |
| [integrations](integrations/) | DERP.ApplicationComposition explicitly shares host registration; DERP.EDI, DERP.EdiIntegration, DERP.DataLoader: generic X12, reviewed ERP adapters and explicit atomic setup loading |
| [business-configuration](business-configuration/README.md) | DERP.FunctionalDesign and DERP.Onboarding: reviewed decisions/application evidence, discovery/progress and explicit verification; setup stays with the domain owner |
| [platform](platform/) | DERP.Abstractions, DERP.Configuration, DERP.Data, DERP.DatabaseAdministration, DERP.Email, DERP.IAM, DERP.Llm, DERP.Tax, DERP.UserInterfaceManagement, DERP.ModuleManagement, DERP.EventManagement, DERP.Scheduling and DERP.RuntimeManagement: shared contracts, infrastructure and technical services |
| [hosts](hosts/) | DERP.Host (role-selectable runtime), DERP.CLI and DERP.Migrations: composition and explicit entry points |

Tests remain flat under `../tests`; the historical DERP.Accounting.Tests name covers both operation coordinators and WMS integration. Routes such as `/order-to-cash`, `/procure-to-pay` and `/master-data` remain unchanged; they are not filesystem aliases.

## Event Management

`platform/DERP.EventManagement` owns native PostgreSQL transactional publication, durable leased delivery, bounded authorized inspection and retained operator receipts. `hosts/DERP.Host --roles events` provides continuous hosting; finite CLI drain uses the same engine. The separate Worker executable has been retired. Stock owns its four immutable movement contracts; Planning retains deduplicated advisory notices without automatic refresh, buying or accounting. See [architecture](../docs/event-management.md) and [operations](../docs/event-operations.md). Scope is local single-database only; no production tenancy/RLS claim.

## Database Administration

`platform/DERP.DatabaseAdministration` owns the shared read-only PostgreSQL diagnostics and permission contracts. Browser dashboards, HTTP and CLI adapters use a dedicated monitor role and independent authorization rather than business DbContexts. See [operator provisioning](../docs/database-administration.md).

## User Interface Management

`platform/DERP.UserInterfaceManagement` evolves the former DERP.UI assembly into the shared owner of UI definition registries, discovery/addressing contracts and existing layout/workspace persistence. ASP.NET/Razor, concrete business context and transport adapters remain under `hosts/DERP.Host/UserInterfaceManagement`. Registry/Definition/Snapshot/Resolver/Validator/Store names distinguish responsibilities. Only mapped entities/DbContext retain DERP.UI CLR identities for historical migrations; the ui schema is unchanged. This is a platform module, not a new operational subsystem. See [UI capabilities](../docs/ui-capabilities.md).

## Ownership and persistence boundaries

DERP is PostgreSQL-native: PostgreSQL is a strategic platform dependency, not an interchangeable persistence provider. Business semantics and cross-module orchestration remain primarily in .NET; PostgreSQL owns durable state, data integrity, atomicity and efficient set-based operations. Use its native capabilities without weakening module ownership or transaction boundaries. See the [database decision](../README.md#database-decision) for the architectural direction.

A subsystem can contain multiple independent module schemas. WMS is the clearest example:

| Module | Schema | Authoritative for |
| --- | --- | --- |
| DERP.WarehouseManagement | `wms` | Execution intent, assignments, confirmations, cartons and dispatch work |
| DERP.Warehouse | `warehouse` | Facilities/bins, physical allocation grants and retained allocation history |
| DERP.Stock | `stock` | Immutable posted physical movements and derived on-hand quantities |

Sales/Purchasing retain commercial commitments and posted commercial results. FMS owns financial documents and ledgers; moving Stock under WMS does not turn quantities into valuation or implement COGS. IMS owns item identity/planning, not a second stock balance. MDM's grouping does not move item or warehouse masters out of their operational owners.

Modules retain their existing entities, invariants, schemas, migration contexts/history, UUIDs and shared contracts. Platform contracts remain in DERP.Abstractions. No data migration, reset, namespace change or business-operation behavior change accompanies this reorganization.

## Existing dependencies and architectural exceptions

The directory hierarchy is an ownership map, not an assertion of a perfectly layered assembly graph. The offline architecture audit measures **actual direct ProjectReference edges**; the runtime module directory labels owner-declared semantic dependencies separately from event topology and database relationships.

| Caller | Existing non-platform dependencies | Reason / boundary |
| --- | --- | --- |
| WMS / DERP.Stock | IMS / DERP.Inventory; WMS / DERP.Warehouse | Item units/identity, physical locations and protected allocations; Stock remains the movement posting authority |
| **WMS / DERP.WarehouseManagement** | **operations / DERP.SalesOperations** | **Explicit architectural exception:** reuses the trusted transaction session and internal fulfillment boundary so dispatch, stock issues, grant consumption, commercial results and credit checks remain atomic. Preserve this shared transaction boundary. Sales/Stock do not reference WMS execution. |
| IMS / DERP.Planning | OMS / Sales; PMS / Purchasing; WMS / Stock and Warehouse; MDM / Vendors; operations / PurchasingOperations | Existing planning inquiry/proposal coordination and reviewed PO conversion. The module-to-operations dependency is also retained explicitly, not hidden by subsystem grouping. |
| DERP.SalesOperations | OMS / Sales; FMS / GL and Receivables; IMS / Inventory; WMS / Stock and Warehouse; MDM / Customers | Existing order-to-cash coordination and shared-transaction posting; simulated TMS capabilities stay here |
| DERP.PurchasingOperations | PMS / Purchasing; FMS / GL and Payables; IMS / Inventory; WMS / Stock and Warehouse; MDM / Vendors | Existing receipt/accrual, billing and settlement coordination |
| DERP.EdiIntegration | Customers, Vendors, Inventory, Purchasing, SalesOperations and DERP.EDI | Reviewed inbound drafts and test-only outbound preview; business modules do not depend on EDI |
| DERP.DataLoader | Customers, Vendors, Inventory, Warehouse, GL, Receivables and PurchasingOperations | Explicit setup integration, not a new owner of business records |
| DERP.FunctionalDesign | Customers, Warehouse, GL, SalesOperations and PurchasingOperations | Existing prerequisite checks and whitelisted reviewed configuration application; business setup remains domain-owned |

Receivables/Payables reference PaymentTerms within FMS. Hosts compose the modules they expose. Platform dependencies are omitted above for readability, not removed. See [warehouse execution](../docs/warehouse-execution.md) for the retained safety guarantees. A future dependency cleanup must be its own design/change with equivalent transaction and authorization tests.

The operation assemblies preserve their public `DERP.OrderToCash` / `DERP.ProcureToPay` namespaces for source compatibility; compiled consumers must rebuild against the renamed assemblies. Guided processes are opt-in presentation (`Processes:Enabled`, default false). No subsystem or business operation depends on a guided process or learning session. See [guided processes](../docs/guided-processes.md) for the implemented OTC/PTP walkthroughs, RTR learning definition and deferred return business capabilities.

## Subsystem/module discovery

Owner `*Module.cs` definitions now declare the six subsystem keys/names and their 13 module keys/assembly aliases. `DERP.ModuleManagement` validates immutable metadata; `DERP.ApplicationComposition` explicitly composes the same modules for hosts. Supporting modules have no subsystem membership. Short keys and assembly aliases are preserved, with a qualified identity such as `wms.stock`. See [module management](../docs/module-management.md).

`scripts/module-catalog.mjs` remains an offline structural audit of actual source projects and evaluated MSBuild dependencies; the old JSON membership file has been retired. Neither the script nor its emitted JSON supplies runtime semantic discovery. C# module coverage tests independently compare registered definitions with source projects. Declared semantic dependencies must not be presented as measured project-reference edges.

The C# module registry carries a stable module `key`, existing assembly alias, source category, optional subsystem and declared semantic dependencies. Web no longer embeds a generated module catalog. `/documentation/modules` is the default directory; `/documentation/modules/graph` is the separate Mermaid graph page. Both use real GET navigation links that preserve the optional host filter and group modules by subsystem, with processes/business configuration/integrations/platform/optional hosts alongside them. The directory lists the six subsystems first, then supporting groups, with each group collapsed initially. Native disclosure controls work without JavaScript; enhanced controls expand/collapse all groups and reveal groups targeted by module/dependency links. The graph now explicitly labels declared semantic dependencies; actual project-reference auditing remains separate. Membership is descriptive: it does not alter onboarding, navigation, configuration, composable-screen registration or authorization.

Vocabulary: **ERP (DERP) → subsystem (WMS) → module (WarehouseManagement) → capability (Picking) → operation (Confirm pick)**. The module registry also supports typed commands/queries, permissions, events, owned business resources and host adapter projections. Application method/permission inventories and owner CLI roots are declared in C#. Host surfaces come from actual command trees/API descriptors and existing UI registries; registration is not readiness or an execution grant. Existing UI registry inspection remains separately authorized.
