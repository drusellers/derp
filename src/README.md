# Source map

[Business data classification](../docs/data-classification.md) defines configuration, master and transaction **resources**, independently of these folders. `/api/resources` discovers their implemented HTTP, CLI, UI and loader interfaces; it does not grant permissions or enable CRUD.

Company setup progress and discovery live in [DERP.Onboarding](configuration-data/DERP.Onboarding/README.md), alongside (not replacing) FunctionalDesign. Modules contribute through `DERP.Abstractions.Onboarding`; the engine does not reference module implementations.


DERP is organized by shared ERP capabilities and end-to-end business processes, not technical layers.

| Folder | Projects / responsibility |
| --- | --- |
| [master-data](master-data/) | Customers, Vendors, Inventory (item master), Warehouse (facilities/bins): shared identities used across processes |
| [configuration-data](configuration-data/README.md) | Domain-owned setup guide; FunctionalDesign owns Markdown interviews, decisions, prerequisites and reviewed configuration application |
| [procure-to-pay](procure-to-pay/) | Purchasing owns POs/receipts; Payables owns vendor invoices/payments; ProcureToPay coordinates lifecycle, receiving, billing and settlement |
| [order-to-cash](order-to-cash/) | Sales owns SOs/shipments/tax evidence; Receivables owns invoices/receipts/charge allocations; OrderToCash coordinates lifecycle, shipping, billing and settlement |
| [warehouse-management](warehouse-management/) | WarehouseManagement owns physical execution: outbound preparation, pick work, protected staging, cartons, dispatch and work queues; Warehouse/Stock retain shared identities and quantity ledgers |
| [finance](finance/) | GL owns accounts, journals and postings |
| [supply-chain](supply-chain/) | Stock owns bin quantity movements; Planning owns shortage previews and buyer-reviewed purchase proposals |
| [platform](platform/) | Abstractions, Data, Configuration and IAM: common contracts and runtime capabilities |
| [integrations](integrations/) | EDI: generic X12 codec; EdiIntegration: database-backed vendor trading partners and test-only PO 850 previews; DataLoader: strict JSON data-directory validation and atomic setup loading |
| [hosts](hosts/) | Web, CLI and Migrations: entry points and composition |

## Placement and dependency rules

- Shared customer/vendor/item and warehouse/bin identities belong in master data, not process-specific copies.
- Document modules retain their entities, invariants, schemas and migrations. A grouping folder is not a new dependency boundary or database schema.
- `DERP.OrderToCash.SalesAccounting` and `DERP.ProcureToPay.PurchasingAccounting` own cross-module transactions. Neither process coordinator depends on the other or the other process's document modules.
- WMS owns physical execution intent, separate from commercial commitments and posted quantity/financial results. Its first integration enlists the existing internal OrderToCash fulfillment boundary in one transaction; Sales/Stock do not reference WMS. See [warehouse execution](../docs/warehouse-execution.md).
- GL, Stock and master data are shared capabilities; do not place them exclusively inside either commercial process.
- Business setup stays with its domain owner; technical application settings remain in `DERP.Configuration`. See the [setup guide](configuration-data/README.md).
- Shared contracts belong in `DERP.Abstractions`; shared infrastructure belongs in platform modules. Do not introduce generic frameworks just to connect folders.
- Tests remain flat under `../tests`; `DERP.Accounting.Tests` exercises both process coordinators and their integrations.

The former `DERP.Locations` project is replaced by `DERP.Warehouse` under master-data; warehouse/bin identities are explicit. This is a breaking fresh-database baseline; see [warehouse management](../docs/warehouse-management.md). Other existing project names/namespaces remain stable except that the former `DERP.Accounting` assembly is replaced by [DERP.OrderToCash](order-to-cash/DERP.OrderToCash/README.md) and [DERP.ProcureToPay](procure-to-pay/DERP.ProcureToPay/README.md). Their shared `ProcessOperation` and `OperationBlockedException` contracts live in Abstractions. No database changes accompany this source reorganization.
