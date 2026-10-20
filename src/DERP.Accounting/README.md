# DERP.Accounting

A small integration assembly for Sales → Receivables → GL and Purchasing → Stock / Payables → GL. Business modules keep ownership of their entities/tables; this assembly intentionally references their implementations to coordinate a single-database workflow. No generic event bus, accounting framework or module-specific HTTP API is introduced.

`SalesAccounting` takes an injected `NpgsqlDataSource`, `AccountingAccounts` (AR, revenue, cash UUIDs), `TimeProvider`, `ICurrentActor` and a required host-supplied `IOperationAuthorizer`. Audit identity is not authorization. The host owns/disposes the data source. It is not wired into DERP.Web yet; the common PGRest/business-operation boundary is still pending.

## Operations

- `CreateOrder`, `AddOrderLine`, `ChangeOrderLine`: capture/edit draft intent with idempotent command receipts.
- `SubmitOrder`: evaluate the versioned acceptance graph; accept or reject the draft with a retained trace.
- `ReviseOrder`, `CancelOrder`, `CloseOrder`: explicit lifecycle commands; cancellation requires no active invoices or shipments; closing requires all quantities posted to invoices and shipped (not paid).
- `CancelDraftInvoice`: retain a draft as cancelled, recording actor/time/reason and releasing its quantity reservation. Posted invoices are immutable.
- `PrepareInvoice`: require an accepted order and snapshot the customer name, item names and agreed order prices into a Receivables invoice. Null quantities bills the remaining order; an explicit order-line-ID/quantity dictionary supports split invoices. Both drafts and posted invoices reserve quantities, preventing duplicate/overbilling. An existing order may be billed for an inactive customer; new-order eligibility is a separate Sales concern.
- `PostInvoice`: debit AR and credit revenue; atomically persist a posted invoice and posted GL journal.
- `RecordReceipt` (also available as `CreateReceipt`) / `PostReceipt`: record a draft receipt, then debit cash and credit AR atomically with posting it. Inactive customers may still pay. Unapplied receipts are allowed and reduce net AR.
- `ApplyReceipt`: allocate posted cash to a posted invoice without another journal. Partial applications are supported. Applications cannot predate either document's accounting date.
- `Statement`: as-of open invoices and unapplied receipts for one customer. Balances use accounting/application dates, not creation timestamps. Fully settled items are omitted.
- `Reconcile`: all posted invoices minus all posted receipts versus the configured GL AR account, as of the same accounting date. Difference is subledger minus GL. Applications change allocation, not net AR.

- `Operations` / `OperationGraph(...).ToMermaid()`: neutral discovery and graph export from executable definitions.
- `OrderActions`, `ExplainOrder`, `ExplainPreparation`, `ExplainInvoice`: read-only current evaluations; execution rechecks authorization and current facts.
- `OrderHistory` / `OrderLineage`: retained command paths and independent lifecycle/billing/settlement projections with invoice/application/journal source links.

See [the decision-graph design guide](../../docs/decision-graphs.md) for visualization goals and evidence/versioning rules, and the [reusable implementation/review prompt](../../docs/prompts/decision-graph-pattern.md) for future workflows.

Sales and Purchasing return `DERP.Abstractions.OperationPreview` from inspection: resource ID/version/time, operation, graph identity/version and evaluation. Read permission is separate from execution permission; a reader denied command permission sees a `denied` evaluation. Inspections and lineage use normal snapshot reads, not command row locks. Evaluations stamp the actual graph identity/version; new evidence derives its version from that stamp. `OperationGraph(verb, version)` resolves retained definitions (Sales Close/Cancel current v2 and archived v1, other Sales v1; Purchasing current v2 and archived v1, scheduling v1). No schema migration or rewrite of old evidence is required for this JSON/contract standardization.

## Example

With migrated schemas, an existing draft customer/item/order, three active accounts and a resource-aware authorizer:

```csharp
await using var source = NpgsqlDataSource.Create(connectionString);
var accounting = new SalesAccounting(source,
    new AccountingAccounts(arAccountId, revenueAccountId, cashAccountId),
    TimeProvider.System, currentActor, operationAuthorizer);

// Keep these caller-generated IDs if retrying after an ambiguous response.
var invoiceId = Guid.NewGuid();
var receiptId = Guid.NewGuid();
var applicationId = Guid.NewGuid();
var date = new DateOnly(2026, 10, 20);

var submission = await accounting.SubmitOrder(Guid.NewGuid(), orderId);
if (submission.Outcome != "accepted") throw new InvalidOperationException("Order was not accepted.");

var invoice = await accounting.PrepareInvoice(invoiceId, orderId, date, date.AddDays(30));
await accounting.PostInvoice(invoice.Id, date);
var receipt = await accounting.RecordReceipt(receiptId, invoice.CustomerId, date, 40m, "Bank transfer");
await accounting.PostReceipt(receipt.Id, date);
await accounting.ApplyReceipt(applicationId, invoice.Id, receipt.Id, 40m, date);

var statement = await accounting.Statement(invoice.CustomerId, date);
var reconciliation = await accounting.Reconcile(date);
```

For a $100 invoice and $40 receipt/application, the invoice has $60 remaining, receipt $0 unapplied, net customer debt $60, and GL AR $60.

## Transactions and retries

Sales operations own fresh contexts sharing one Npgsql connection and one explicitly enlisted **serializable** transaction, except shipping, which uses READ COMMITTED plus SO/item locks. Reads/reports also use a consistent snapshot. Interceptors provide normal DERP audit/concurrency values. The GL journal is saved before the Receivables document so its FK exists, but both commit or roll back together.

The entire operation is retried up to three times after serialization/deadlock or concurrent unique-key conflicts, always using a fresh transaction/context set. Other failures propagate. Tests inject an invoice-update failure after the GL save to prove rollback of both sides.

Use stable caller IDs for preparation, receipt creation and application retries; mismatched document parameters are rejected. Repeated posting returns the existing journal when the accounting date matches. The GL unique source key is `("receivables", document UUID)`. One journal per invoice or receipt; invoice and receipt UUIDs therefore must not collide.

No document or allocation may be corrected by editing posted content. Linked credit/reversal/unapplication workflows are not implemented yet.

## Sales scope and limitations

Single company, one two-decimal functional currency, untaxed service revenue earned at invoicing. The configured AR account is the single control account for the whole subledger: keep it consistent across workflow instances and existing transactions. AR/cash must be distinct active asset accounts; revenue must be a distinct active revenue account. Configuration is explicit, not automatically seeded or loaded from customer/item defaults.

Manual GL postings to AR are not forbidden yet; reconciliation reports the resulting difference. Quantity-only fulfillment is implemented; no fiscal-period validation, quotes, inventory valuation/COGS, deferred revenue, taxes, fees, write-offs, credit memos, reversals or HTTP endpoints. Invoice preparation snapshots the available customer/item names, not full billing addresses or historical order descriptions. Closed is a durable order lifecycle state; billing and settlement progress remain derived, not order status combinations. Denied requests are not written to business history; failed accounting evaluations expose a trace through `OperationBlockedException` but are not persisted. Receipt creation/posting retains document metadata rather than separate decision receipts. No graphical UI, database-configurable graph registry or HTTP business endpoints are added.

## Physical fulfillment and planning inputs

`ScheduleOrderLine` / `SchedulePurchaseOrderLine` manage current line logistics separately from accepted commercial content. Their dedicated Explain methods return OperationPreview. `ShipOrder` posts quantity-only shipment/Stock issues/evidence atomically; `ExplainShipment` is advisory and `Fulfillment` reports source links and remaining quantities. Stable caller IDs protect retries. `SetSupplierItem` maintains audited calendar-day lead times. The separate DERP.Planning boundary reads one coherent snapshot without writing. See [fulfillment and planning](../../docs/fulfillment-and-planning.md); [PO proposals](../../docs/po-proposals-next.md) follow next.

## Purchase-to-pay

`PurchasingAccounting` coordinates PO lifecycle, immediate physical purchase receipts, exact-cost receipt-matched vendor invoices, payments/applications, as-of vendor statements, AP reconciliation and received-not-invoiced reconciliation. It requires `PurchasingAccounts` (Inventory, ReceivedNotInvoiced, Payables, Cash UUIDs), a host-owned data source, time provider, audit actor and explicit resource-aware authorizer.

```csharp
var purchasing = new PurchasingAccounting(source,
    new PurchasingAccounts(inventoryAccountId, accrualAccountId, apAccountId, cashAccountId),
    TimeProvider.System, currentActor, operationAuthorizer);

var po = await purchasing.CreatePurchaseOrder(Guid.NewGuid(), vendorId, date);
await purchasing.AddPurchaseOrderLine(Guid.NewGuid(), po.Id, itemId, 10m, 5m);
var lineId = (await purchasing.OrderLineage(po.Id)).Lines.Single().OrderLineId;
await purchasing.SubmitPurchaseOrder(Guid.NewGuid(), po.Id);
var goods = await purchasing.ReceivePurchaseOrder(Guid.NewGuid(), po.Id, date,
    [new ReceivingSelection(lineId, locationId, 10m)]);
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

`Operations`, `OperationGraph`, `OrderActions`, `ExplainOrder`, `ExplainReceiving`, `ExplainPreparation`, `ExplainInvoice`, `ExplainPayment`, `ExplainApplication`, `OrderHistory`, `PayablesHistory` and `OrderLineage` provide discovery, current previews, historical evidence and provenance. See [purchase-to-pay](../../docs/purchase-to-pay.md) for transaction/retry details, strict matching, rounding, authorization, migrations and limits.

Receipt accruals are implemented, **not full inventory costing**: valued issues, FIFO/average costing and COGS remain deferred. There are no purchasing/payables HTTP endpoints.

Run:

```bash
dotnet test tests/DERP.Receivables.Tests
dotnet test tests/DERP.Accounting.Tests
dotnet test tests/DERP.Migrations.Tests
```

Accounting integration tests create/drop only uniquely named disposable PostgreSQL databases. They use `DERP_MIGRATIONS_TEST_POSTGRES_CONNECTION_STRING` (or the local Compose defaults); the configured database name is ignored. A login with CREATE/DROP DATABASE permission is required.
