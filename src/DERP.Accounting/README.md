# DERP.Accounting

A small integration assembly for Sales → Receivables → GL. Business modules keep ownership of their entities/tables; this assembly intentionally references their implementations to coordinate a single-database workflow. No generic event bus, accounting framework or module-specific HTTP API is introduced.

`SalesAccounting` takes an injected `NpgsqlDataSource`, `AccountingAccounts` (AR, revenue, cash UUIDs), `TimeProvider`, `ICurrentActor` and a required host-supplied `IOperationAuthorizer`. Audit identity is not authorization. The host owns/disposes the data source. It is not wired into DERP.Web yet; the common PGRest/business-operation boundary is still pending.

## Operations

- `CreateOrder`, `AddOrderLine`, `ChangeOrderLine`: capture/edit draft intent with idempotent command receipts.
- `SubmitOrder`: evaluate the versioned acceptance graph; accept or reject the draft with a retained trace.
- `ReviseOrder`, `CancelOrder`, `CloseOrder`: explicit lifecycle commands; cancellation requires no non-cancelled invoices, closing requires all quantities posted (not paid).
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

See [the decision-graph design guide](../../docs/decision-graphs.md) for visualization goals, evidence/versioning rules and adoption by future PO workflows.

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

Every operation owns fresh contexts sharing one Npgsql connection and one explicitly enlisted **serializable** transaction. Reads/reports also use a consistent snapshot. Interceptors provide normal DERP audit/concurrency values. The GL journal is saved before the Receivables document so its FK exists, but both commit or roll back together.

The entire operation is retried up to three times after serialization/deadlock or concurrent unique-key conflicts, always using a fresh transaction/context set. Other failures propagate. Tests inject an invoice-update failure after the GL save to prove rollback of both sides.

Use stable caller IDs for preparation, receipt creation and application retries; mismatched document parameters are rejected. Repeated posting returns the existing journal when the accounting date matches. The GL unique source key is `("receivables", document UUID)`. One journal per invoice or receipt; invoice and receipt UUIDs therefore must not collide.

No document or allocation may be corrected by editing posted content. Linked credit/reversal/unapplication workflows are not implemented yet.

## Scope and limitations

Single company, one two-decimal functional currency, untaxed service revenue earned at invoicing. The configured AR account is the single control account for the whole subledger: keep it consistent across workflow instances and existing transactions. AR/cash must be distinct active asset accounts; revenue must be a distinct active revenue account. Configuration is explicit, not automatically seeded or loaded from customer/item defaults.

Manual GL postings to AR are not forbidden yet; reconciliation reports the resulting difference. No fiscal-period validation, quotes, fulfillment, inventory/COGS, deferred revenue, taxes, fees, write-offs, credit memos, reversals or HTTP endpoints. Invoice preparation snapshots the available customer/item names, not full billing addresses or historical order descriptions. Closed is a durable order lifecycle state; billing and settlement progress remain derived, not order status combinations. Denied requests are not written to business history; failed accounting evaluations expose a trace through `OperationBlockedException` but are not persisted. Receipt creation/posting retains document metadata rather than separate decision receipts. No graphical UI, historical graph-definition registry or HTTP business endpoints are added.

Run:

```bash
dotnet test tests/DERP.Receivables.Tests
dotnet test tests/DERP.Accounting.Tests
dotnet test tests/DERP.Migrations.Tests
```

Accounting integration tests create/drop only uniquely named disposable PostgreSQL databases. They use `DERP_MIGRATIONS_TEST_POSTGRES_CONNECTION_STRING` (or the local Compose defaults); the configured database name is ignored. A login with CREATE/DROP DATABASE permission is required.
