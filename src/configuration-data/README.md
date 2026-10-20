# Business setup and configuration

This folder is a navigation guide, not a persistence module. Business setup belongs with the domain whose rules it controls. Technical configuration is a different concern.

## Existing concepts

| Concept | Owner / implementation |
| --- | --- |
| Customer, vendor, item and location identities | [master-data](../master-data/): shared masters, not application settings |
| AR/revenue/cash posting accounts | `AccountingAccounts` in [OrderToCash/SalesAccounting.cs](../order-to-cash/DERP.OrderToCash/SalesAccounting.cs) |
| Inventory/accrual/AP/cash posting accounts | `PurchasingAccounts` in [ProcureToPay/PurchasingAccounting.cs](../procure-to-pay/DERP.ProcureToPay/PurchasingAccounting.cs) |
| Supplier/item lead times (calendar days) | Purchasing's `SupplierItem` in [Entities/PlanningInputs.cs](../procure-to-pay/DERP.Purchasing/Entities/PlanningInputs.cs), mapped in [PlanningInputConfiguration.cs](../procure-to-pay/DERP.Purchasing/EntityFramework/PlanningInputConfiguration.cs); maintained through `PurchasingAccounting.SetSupplierItem` in [PurchasingSchedules.cs](../procure-to-pay/DERP.ProcureToPay/PurchasingSchedules.cs) |
| Item stocking unit and packaged measurements | Inventory's [Item.cs](../master-data/DERP.Inventory/Entities/Item.cs), [ItemMeasurementProfile.cs](../master-data/DERP.Inventory/Entities/ItemMeasurementProfile.cs) and [MeasurementUnits.cs](../master-data/DERP.Inventory/MeasurementUnits.cs) |
| Chart of accounts | [GL](../finance/DERP.GL/README.md); account identities and posting validation remain finance-owned |

Posting-account records are explicit constructor inputs, **not persisted setup tables** or automatically seeded defaults. The CLI host resolves `Sales:Accounts:*` and `Purchasing:Accounts:*` configuration values (GL public account numbers, with optional environment/flag overrides) into these inputs; this is host wiring, not new domain setup entities. See the [order-to-cash](../../docs/cli-order-to-cash.md) and [purchase-to-pay](../../docs/cli-purchase-to-pay.md) CLI walkthroughs. Keep account choices consistent across workflow instances. Item units and measurement rules remain with item invariants; they are not a detached generic configuration catalog.

## Example company datasets

The [test-company data convention](../../test-companies/README.md) captures portable JSON setup inputs using public master keys, starting with [v23](../../test-companies/v23/README.md). The files follow the ownership boundaries above; they are not new persistence modules or automatic seeds. [DERP.DataLoader](../integrations/DERP.DataLoader/README.md) explicitly loads these files through CLI `data-load` commands in one transaction. Posting mappings populate existing Sales/Purchasing host-configuration keys (account numbers, not UUIDs); no domain setup table or company/currency record is introduced. v23 starts with purchased finished shirts and records in-house printing and print-on-demand fulfillment as future scenarios.

## Future business setup

These are ownership guidelines, not claims of implemented capabilities:

- Customer payment terms and credit policy: Receivables; vendor payment terms: Payables. Do not expand the shared customer/vendor masters with balances or settlement policy.
- Fiscal calendars, periods and closing controls: GL.
- Future numbering/defaulting setup: the document/master owner, following shared identity conventions where applicable.

Add domain-owned setup only when a concrete business slice needs it. Do not create placeholder projects or a universal key/value business-setup framework.

## Technical application configuration

[DERP.Configuration](../platform/DERP.Configuration/README.md) integrates PostgreSQL-backed application/module settings with .NET configuration and options. Hosts load YAML bootstrap configuration, database configuration, environment variables, then command-line arguments. `ConnectionStrings:Derp` remains a bootstrap concern.

The provider is infrastructure, not the repository for arbitrary ERP setup entities. See the [source map](../README.md) for module placement and dependencies.
