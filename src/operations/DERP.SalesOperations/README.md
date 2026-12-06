# DERP.SalesOperations

Business execution, independent of optional guided processes. Public types retain the `DERP.OrderToCash` namespace for source compatibility; project/assembly references now use the name above. Transaction semantics, command/decision identities, schemas and retained evidence are unchanged. See [guided process boundaries](../../../docs/guided-processes.md).

> Order approvals: new submissions now wait in PendingApproval for an explicit review decision.
> Focused document/editor/approval pages supplement the retained single-page process workspaces.
> See [order documents and approval](../../../docs/order-approvals.md) for commands, concurrency and deployment notes.
> Historical accepted orders and rejection receipts are not rewritten.


## Simulated outbound freight

`FreightCatalog` owns editable demo carriers/service levels, active flags, fixed order-level USD charges
and optional calendar-day estimates. Built-ins: Demo Express one-day/$30, two-day/$20, three-day/$10
(default); Demo Postal first-class/$5 with no promised date. `IFreightProvider`/`SimulatedFreightProvider`
quote the selected runtime offering; the browser never supplies a charge. `ShipViaCatalog` separates Sales delivery intent from carrier selection, choosing the cheapest eligible active demo offering.
`QuoteOrderFreight` prepares snapshots, calls outside transaction retries, compares selected offering and order/master versions
and atomically saves delivery plus immutable Sales evidence. `FreightHistory` authorizes history reads.
Manual delivery clears the current receipt but retains history; either path invalidates tax.
No carrier purchase, real shopping, payable or shipment occurs. Existing invoice freight allocation/GL is reused.
`FreightSettingsOperations`, runtime and supplemental `freight-carriers` v1 FDD share typed catalog validation
and scoped stale-save fences. API/CLI keep explicit external amounts; sales screens use Ship Via. `ship-via` v1 FDD and `starter:ship-via` configure delivery requirements/defaults. See [Ship Via](../../../docs/ship-via.md) for routing, configuration and immutable evidence.
See [carrier setup and deployment](../../../docs/freight-carriers.md).

## Order-local finance workspace

DERP.Web composes inline cash entry/posting/assignment and invoice review/post/cancel/application
over the existing `SalesAccounting` operations. `OrderFinance` supplies authorized, bounded current
cash/invoice facts and batched balances; it neither approves commands nor changes documents.
`RecordReceipt` retains its existing signature and adds an origin-aware overload. Nullable immutable
origin is stored atomically and checked during replay, without counting it as funding.
Order funding, invoice settlement and fulfillment remain independent. See
[order workspace UI](../../../docs/ui-design.md#order-centered-department-actions).


Order-to-cash integration: Sales → Stock / Receivables → GL. Document modules retain ownership of their entities and tables; this assembly coordinates atomic single-database operations. No generic workflow runtime is introduced. Explicit allocation/shipment HTTP commands call this coordinator; see [warehouse management](../../../docs/warehouse-management.md).

`SalesAccounting` takes an injected `NpgsqlDataSource`, `AccountingAccounts` (AR, revenue, cash UUIDs), `TimeProvider`, `ICurrentActor` and a required host-supplied `IOperationAuthorizer`. Audit identity is not authorization. The host owns/disposes the data source. DERP.Web composes this boundary through `WebBusinessOperations`; Razor handlers do not post documents through entity CRUD.

## Operations

- `CreateOrder`, `AddOrderLine`, `ChangeOrderLine`, `RemoveOrderLine`: capture/edit draft intent with idempotent command receipts. Add/change-line graphs v2 resolve omitted/null unit price from Inventory's current standard price within the transaction; explicit zero/overrides are preserved. The line/evidence snapshot the resolved price, and retries retain the original result even if the master price changes. Clearing the price on change-line explicitly reapplies the current item standard price; leaving the populated price unchanged preserves the agreed price. Graph v1 and explicit-price request identity remain interpretable. Removing a line reprices the order and invalidates current tax; retained tax references block deletion rather than discarding evidence.
- `SubmitOrder`: validate and freeze the draft in PendingApproval with a retained submission snapshot. `ApproveOrder` rechecks policy and accepts; `ReturnOrder` requires a reason; `WithdrawOrder` returns to Draft.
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

See [the decision-graph design guide](../../../docs/decision-graphs.md) for visualization goals and evidence/versioning rules, and the [reusable implementation/review prompt](../../../docs/prompts/decision-graph-pattern.md) for future workflows.

Sales and Purchasing return `DERP.Abstractions.OperationPreview` from inspection: resource ID/version/time, operation, graph identity/version and evaluation. Read permission is separate from execution permission; a reader denied command permission sees a `denied` evaluation. Inspections and lineage use normal snapshot reads, not command row locks. Evaluations stamp the actual graph identity/version; new evidence derives its version from that stamp. `OperationGraph(verb, version)` resolves retained definitions (Sales Close/Cancel current v2 and archived v1, other Sales v1; Purchasing current v2 and archived v1, scheduling v1). No schema migration or rewrite of old evidence is required for this JSON/contract standardization.

## CLI

`DERP.CLI sales` and `ar` exercise order entry/lifecycle, scheduling, quantity-only shipping, split invoicing, cash receipts/applications and as-of AR inquiry. All mutations call `SalesAccounting`. See the [CLI walkthrough](../../../docs/cli-order-to-cash.md) for account mapping, stock prerequisites, copyable `mise run cli -- ...` commands, advisory preview limits and the distinct sales retry semantics. No persistence or posting policy changes are required by this host integration.

## Example

With migrated schemas, an existing draft customer/item/order, three active accounts and a resource-aware authorizer:

```csharp
using DERP.OrderToCash;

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

Single company, one two-decimal functional currency, merchandise/service revenue earned at invoicing, plus explicit freight and tax. See [sales tax and shipping](../../../docs/sales-tax-and-shipping.md) for customer addresses, the pluggable stub provider, provenance, allocations, GL mappings and API/UI/CLI. The configured AR account is the single control account for the whole subledger: keep it consistent across workflow instances and existing transactions. AR/cash must be distinct active asset accounts; revenue must be a distinct active revenue account. Configuration is explicit, not automatically seeded or loaded from customer/item defaults.

Manual GL postings to AR are not forbidden yet; reconciliation reports the resulting difference. Quantity-only fulfillment is implemented; no fiscal-period validation, quotes, inventory valuation/COGS, deferred revenue, fees, write-offs, credit memos, reversals. HTTP allocation/shipping adapters use the same owner boundary. Invoice preparation snapshots customer/item names plus selected order address snapshots and immutable tax provenance; it does not invent historical order descriptions. Closed is a durable order lifecycle state; billing and settlement progress remain derived, not order status combinations. Denied requests are not written to business history; failed accounting evaluations expose a trace through `OperationBlockedException` but are not persisted. Receipt creation/posting retains document metadata rather than separate decision receipts. There is no database-configurable graph registry. Address setup, delivery and tax now have API/UI/CLI entry points; see the tax/shipping guide.

## Physical fulfillment and planning inputs

`ScheduleOrderLine` manages current sales-line logistics separately from accepted commercial content. Purchasing schedules belong to [DERP.ProcureToPay](../DERP.ProcureToPay/README.md). Their dedicated Explain methods return OperationPreview. `ShipOrder` posts quantity-only shipment/Stock issues/evidence atomically; `ExplainShipment` is advisory and `Fulfillment` reports source links and remaining quantities. Stable caller IDs protect retries. The separate DERP.Planning boundary reads one coherent snapshot without writing. See [fulfillment and planning](../../../docs/fulfillment-and-planning.md); [PO proposals](../../../docs/po-proposals-next.md) follow next.


Run:

```bash
dotnet test tests/DERP.Receivables.Tests
dotnet test tests/DERP.Accounting.Tests
dotnet test tests/DERP.Migrations.Tests
```

Accounting integration tests create/drop only uniquely named disposable PostgreSQL databases. They use `DERP_MIGRATIONS_TEST_POSTGRES_CONNECTION_STRING` (or the local Compose defaults); the configured database name is ignored. A login with CREATE/DROP DATABASE permission is required.
