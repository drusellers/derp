# DERP.PurchasingOperations

Business execution, independent of optional guided processes. Public types retain the `DERP.ProcureToPay` namespace for source compatibility; project/assembly references now use the name above. Transaction semantics, command/decision identities, schemas and retained evidence are unchanged. See [guided process boundaries](../../../docs/guided-processes.md).

> Order approvals: new submissions now wait in PendingApproval for an explicit review decision.
> Focused document/editor/approval pages supplement the retained single-page process workspaces.
> See [order documents and approval](../../../docs/order-approvals.md) for commands, concurrency and deployment notes.
> Historical accepted orders and rejection receipts are not rewritten.


## Order-local finance workspace

DERP.Web composes inline cash entry/posting/assignment and invoice review/post/cancel/application
over the existing `PurchasingAccounting` operations. `OrderFinance` supplies authorized, bounded current
cash/invoice facts and batched balances; it neither approves commands nor changes documents.
`RecordVendorPayment` retains its existing signature and adds an origin-aware overload. Nullable immutable
origin is stored atomically and checked during replay, without counting it as funding.
Order funding, invoice settlement and fulfillment remain independent. See
[order workspace UI](../../../docs/ui-design.md#order-centered-department-actions).


Procure-to-pay integration: Purchasing → Stock / Payables → GL. Document modules retain ownership of their entities and tables; this assembly coordinates atomic single-database operations. The host owns the data source; audit identity is not authorization. No generic workflow runtime is introduced. Explicit HTTP receiving commands call this coordinator; see [warehouse management](../../../docs/warehouse-management.md).

Core purchasing account maintenance is available at `/settings/purchase-posting`.
`PurchasePostingSettingsOperations` provides authorized, audited, atomic scoped saves and explicit
account creation. `PurchasePostingPolicy` is shared with purchasing-posting FDD v1: distinct active
typed mappings, shared Cash compatibility and protection of posted Inventory/accrual/AP mappings.
See [settings screens](../../../docs/settings-screens.md#purchasing-posting-accounts).

Actual vendor-billed freight and nonrecoverable tax are supported on receipt-matched invoice drafts.
`PurchasingAccounts` accepts optional FreightExpense/PurchaseTaxExpense UUIDs, required for nonzero
charges at posting. `PrepareVendorInvoice` and `ExplainPreparation` accept freightAmount/taxAmount,
default zero. Routine setup is `/settings/purchase-invoices`, with a matching FDD v1. See
[purchase invoice charges](../../../docs/purchase-to-pay.md#receive-the-vendors-invoice-freight-and-tax).

Standalone vendor expense bills are supported through `PrepareExpenseBill`, with explicit invoice
posting/cancellation and the existing payment/application boundary. Posting debits the captured
Expense accounts and credits AP without inventory or receipt accrual. All UI/API/MCP/CLI adapters
share this owner; see [vendor bills](../../../docs/vendor-bills.md). No email/OCR capture is implemented.

`PurchasingAccounting` coordinates PO lifecycle, immediate physical purchase receipts, exact-cost receipt-matched vendor invoices, payments/applications, as-of vendor statements, AP reconciliation and received-not-invoiced reconciliation. It requires `PurchasingAccounts` (Inventory, ReceivedNotInvoiced, Payables, Cash UUIDs), a host-owned data source, time provider, audit actor and explicit resource-aware authorizer.

```csharp
using DERP.ProcureToPay;

var purchasing = new PurchasingAccounting(source,
    new PurchasingAccounts(inventoryAccountId, accrualAccountId, apAccountId, cashAccountId),
    TimeProvider.System, currentActor, operationAuthorizer);

var po = await purchasing.CreatePurchaseOrder(Guid.NewGuid(), vendorId, date);
await purchasing.AddPurchaseOrderLine(Guid.NewGuid(), po.Id, itemId, 10m, 5m);
var lineId = (await purchasing.OrderLineage(po.Id)).Lines.Single().OrderLineId;
await purchasing.SubmitPurchaseOrder(Guid.NewGuid(), po.Id);
await purchasing.SchedulePurchaseOrderLine(Guid.NewGuid(), po.Id, lineId, warehouseId, date);
// binId must be an active bin in warehouseId; physical splits retain one commercial receipt line.
var goods = await purchasing.ReceivePurchaseOrder(Guid.NewGuid(), po.Id, date,
    [new ReceivingSelection(lineId, binId, 10m)]);
var bill = await purchasing.PrepareVendorInvoice(Guid.NewGuid(), po.Id, "V-100", date, date.AddDays(30));
await purchasing.PostVendorInvoice(Guid.NewGuid(), bill.Id, date);
var payment = await purchasing.RecordVendorPayment(Guid.NewGuid(), vendorId, date, 50m, "Bank transfer");
await purchasing.PostVendorPayment(Guid.NewGuid(), payment.Id, date);
await purchasing.ApplyVendorPayment(Guid.NewGuid(), bill.Id, payment.Id, 50m, date);
await purchasing.ClosePurchaseOrder(Guid.NewGuid(), po.Id);
var ap = await purchasing.Reconcile(date);
var receiving = await purchasing.ReconcileReceiving(date);
```

The `Guid.NewGuid()` values illustrate new intentions; retain each generated command/document UUID for retries after ambiguous responses. Posting methods require their command UUID separately from document UUID. Same command/request/actor replays its retained result; posting with a new command after posting is blocked.

Receipt posting debits Inventory / credits ReceivedNotInvoiced; invoice posting debits ReceivedNotInvoiced / credits AP; payment posting debits AP / credits Cash. Applications have no GL effect. Receiving uses a shared READ COMMITTED transaction with the PO and Stock item locks; other commands/reports use SERIALIZABLE. Never compose the standalone public Stock posting transaction inside a purchasing transaction.

`Operations`, `OperationGraph`, `OrderActions`, `ExplainOrder`, `ExplainReceiving`, `ExplainPreparation`, `ExplainInvoice`, `ExplainPayment`, `ExplainApplication`, `OrderHistory`, `PayablesHistory` and `OrderLineage` provide discovery, current previews, historical evidence and provenance. See [purchase-to-pay](../../../docs/purchase-to-pay.md) for transaction/retry details, strict matching, rounding, authorization, migrations and limits.

Receipt accruals are implemented, **not full inventory costing**: valued issues, FIFO/average costing and COGS remain deferred. Purchasing schedule/previews and supplier-item setup have [HTTP, CLI and Web interfaces](../../../docs/planning-interfaces.md); explicit split-bin receipt endpoints also share this boundary. Additional purchasing/payables interfaces remain separately scoped.


## Inspection contracts

Sales and Purchasing return `DERP.Abstractions.OperationPreview` from inspection: resource ID/version/time, operation, graph identity/version and evaluation. Read permission is separate from execution permission; a reader denied command permission sees a `denied` evaluation. Inspections and lineage use normal snapshot reads, not command row locks. Evaluations stamp the actual graph identity/version; new evidence derives its version from that stamp. `OperationGraph(verb, version)` resolves retained definitions (Sales Close/Cancel current v2 and archived v1, other Sales v1; Purchasing current v2 and archived v1, scheduling v1). No schema migration or rewrite of old evidence is required for this JSON/contract standardization.


## Scheduling and planning inputs

`SchedulePurchaseOrderLine` changes logistics separately from accepted commercial content. `SetSupplierItem` maintains audited flat prices, required vendor item numbers, preference and calendar-day lead times in Purchasing through shared `SupplierItemSetup` rules. Add/change default blank costs from that vendor/item pair and enforce sourcing; submission rechecks links. Existing agreed costs never change on catalog edits. See [vendor/item pricing](../../../docs/vendor-item-pricing.md). `SupplierItemSetup.SetInTransaction` accepts a caller-owned transaction and a batch, performs resource authorization and bounded batched validation, preserves the internal planning-write guard and never commits the caller transaction. DataLoader uses this boundary for atomic setup imports; ordinary `SetSupplierItem` retains its existing transaction/retry wrapper. `SupplierItems` provides bounded, authorized inquiry (including inactive vendor visibility) without command locks. Planning reads a coherent snapshot without writing; see [fulfillment and planning](../../../docs/fulfillment-and-planning.md).

Run:

```bash
dotnet test tests/DERP.Receivables.Tests
dotnet test tests/DERP.Accounting.Tests
dotnet test tests/DERP.Migrations.Tests
```

Accounting integration tests create/drop only uniquely named disposable PostgreSQL databases. They use `DERP_MIGRATIONS_TEST_POSTGRES_CONNECTION_STRING` (or the local Compose defaults); the configured database name is ignored. A login with CREATE/DROP DATABASE permission is required.
