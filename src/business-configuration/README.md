# Business setup and configuration

See [data classification](../../docs/data-classification.md): setup is not a data class. Published policies/definitions are configuration, shared identities remain masters, and interviews/decisions/application history are transaction evidence. `/api/resources` describes supported interfaces without moving ownership or changing configuration behavior.

## Company onboarding

[DERP.Onboarding](DERP.Onboarding/README.md) owns persistent discovery, snapshotted module tasks, progress, configuration references and explicit verification. It does not apply configuration or replace FDD interviews. See [onboarding](../../docs/onboarding.md) for the explicit local database/company binding and workflow.


This area documents domain-owned setup and hosts [DERP.FunctionalDesign](DERP.FunctionalDesign/README.md), the versioned configuration-interview coordinator. FDD owns decisions and application evidence, not a universal setup data model. Business setup remains with the domain whose rules it controls; technical settings remain in DERP.Configuration.

## Existing concepts

| Concept | Owner / implementation |
| --- | --- |
| Customer, vendor, item and warehouse identities | [MDM](../subsystems/mdm/), [IMS](../subsystems/ims/) and [WMS](../subsystems/wms/README.md): shared identities, not application settings |
| Shared payment terms | [DERP.PaymentTerms](../subsystems/fms/DERP.PaymentTerms/README.md): immutable PREPAY/NetDays definitions |
| Customer/vendor financial defaults and credit limits | Receivables/Payables typed financial settings; [payment terms and credit](../../docs/payment-terms-and-credit.md) |
| Functional design questions, decisions, prerequisites and reviewed application | [DERP.FunctionalDesign](DERP.FunctionalDesign/README.md); source Markdown plus retained interviews/history |
| AR/revenue/cash/tax-payable/freight-revenue posting accounts | `AccountingAccounts` in [OrderToCash/SalesAccounting.cs](../operations/DERP.SalesOperations/SalesAccounting.cs) |
| Inventory/accrual/AP/cash posting accounts | `PurchasingAccounts` in [ProcureToPay/PurchasingAccounting.cs](../operations/DERP.PurchasingOperations/PurchasingAccounting.cs) |
| Vendor/item flat prices, vendor item numbers, preference and lead times | Purchasing's `SupplierItem` in [Entities/PlanningInputs.cs](../subsystems/pms/DERP.Purchasing/Entities/PlanningInputs.cs), mapped in [PlanningInputConfiguration.cs](../subsystems/pms/DERP.Purchasing/EntityFramework/PlanningInputConfiguration.cs); maintained through `PurchasingAccounting.SetSupplierItem` in [PurchasingSchedules.cs](../operations/DERP.PurchasingOperations/PurchasingSchedules.cs) |
| Item stocking unit and packaged measurements | Inventory's [Item.cs](../subsystems/ims/DERP.Inventory/Entities/Item.cs), [ItemMeasurementProfile.cs](../subsystems/ims/DERP.Inventory/Entities/ItemMeasurementProfile.cs) and [MeasurementUnits.cs](../subsystems/ims/DERP.Inventory/MeasurementUnits.cs) |
| Chart of accounts | [GL](../subsystems/fms/DERP.GL/README.md); account identities and posting validation remain finance-owned |

Posting-account records are explicit constructor inputs, **not persisted setup tables** or automatically seeded defaults. The CLI host resolves `Sales:Accounts:*` and `Purchasing:Accounts:*` configuration values (GL public account numbers, with optional environment/flag overrides) into these inputs; this is host wiring, not new domain setup entities. See the [order-to-cash](../../docs/cli-order-to-cash.md) and [purchase-to-pay](../../docs/cli-purchase-to-pay.md) CLI walkthroughs. Keep account choices consistent across workflow instances. Item units and measurement rules remain with item invariants; they are not a detached generic configuration catalog.

## Guided configuration (FDD)

Open `/functional-design`, or use `fdd` in the CLI. The first interview guides sales tax/shipping/posting choices, validates chart/account/customer ship-to prerequisites, then previews exact scoped setting changes for explicit application. Missing data is a blocker with supported setup/loader guidance, not a request to fabricate masters. See [functional design](../../docs/functional-design.md). Every newly configurable feature should ship question/mapping coverage using the [authoring checklist](../../docs/prompts/functional-design-questionnaire.md).

## Example company datasets

The [test-company data convention](../../test-data/test-companies/README.md) captures portable JSON setup inputs using public master keys, starting with [v23](../../test-data/test-companies/v23/README.md). The files follow the ownership boundaries above; they are not new persistence modules or automatic seeds. [DERP.DataLoader](../integrations/DERP.DataLoader/README.md) explicitly loads these files through CLI `data-load` commands in one transaction. Posting mappings populate existing Sales/Purchasing host-configuration keys (account numbers, not UUIDs); no domain setup table or company/currency record is introduced. v23 starts with purchased finished shirts and records in-house printing and print-on-demand fulfillment as future scenarios.

## Future business setup

These are ownership guidelines, not claims of implemented capabilities:

- Further customer/vendor finance policy remains with Receivables/Payables. Payment terms and credit defaults are implemented above; do not expand shared masters with balances or settlement policy.
- Fiscal calendars, periods and closing controls: GL.
- Future numbering/defaulting setup: the document/master owner, following shared identity conventions where applicable.

Add domain-owned setup only when a concrete business slice needs it. Do not create placeholder projects or a universal key/value business-setup framework.

## Technical application configuration

[DERP.Configuration](../platform/DERP.Configuration/README.md) integrates PostgreSQL-backed application/module settings with .NET configuration and options. Hosts load YAML bootstrap configuration, database configuration, environment variables, then command-line arguments. `ConnectionStrings:Derp` remains a bootstrap concern.

The provider is infrastructure, not the repository for arbitrary ERP setup entities. See the [source map](../README.md) for module placement and dependencies.
