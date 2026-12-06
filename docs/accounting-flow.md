# Sales, Receivables Management, and General Ledger

## Module boundaries

These are DERP design choices informed by Great Plains, not a reproduction of GP's tables.

| Module | Assembly | PostgreSQL schema | Owns |
| --- | --- | --- | --- |
| Customers | DERP.Customers | customers | Shared customer identity, name, primary contact details and active status |
| Inventory | DERP.Inventory | inventory | Item identity, name, description and standard selling price; Stock separately owns quantity movements |
| Sales | DERP.Sales | sales | Sales orders, lines, agreed prices, logistics schedules and quantity-only shipments |
| Receivables Management | DERP.Receivables | receivables | Invoices, receipts and applications; billing settings and credit memos remain planned |
| General Ledger (GL) | DERP.GL | gl | Chart of accounts, journal entries and postings |

Customers, the Inventory item master, basic Sales orders, the GL foundation and the first Receivables accounting loop are implemented. `DERP.OrderToCash` coordinates order invoicing, invoice/receipt posting, partial applications and as-of reconciliation; see [its usage and limits](../src/operations/DERP.SalesOperations/README.md). Schemas express ownership within one PostgreSQL database; they are not separate services or automatic security boundaries.

The business flow is:

```text
sales order → invoice → open customer receivable
                          └─ posting → GL journal entry → account postings

customer receipt → receipt application → reduced open receivable
        └─ posting → GL journal entry → account postings
```

Documents remain in their owning modules: an order does not disappear into an invoice, and a receivable does not disappear into GL. Preserve source links throughout.

## Draft → review → post

Invoice preparation and cash recording save drafts without creating GL journals. Invoice drafts do reserve billable quantities. Review the same draft before posting; do not create a second document to continue the process. Posting establishes the supported accounting effect and atomically commits the document and journal.

A preparer captures the transaction; a reviewer checks the evidence and accounting details. Organizations often separate these duties, but DERP currently allows the same actor to prepare and post: there is no separate approval status or enforced second-person control. A graph preview is not approval. These are two business stages, not a database two-phase commit.

The in-app guide at `/learn/draft-review-post` explains both processes and the distinction between posting, funding assignment and settlement.

## Explainable lifecycle and clear verbs

Orders flow through `CreateOrder` → edit → `SubmitOrder` (accept/reject), with `ReviseOrder`, `CancelOrder` and `CloseOrder` for explicit transitions. Only accepted orders can prepare new invoices. `CancelDraftInvoice` retains the invoice while releasing its quantity reservation; posted documents are never cancelled or edited. Closing requires all quantities invoiced and shipped, not customer settlement.

See [Decision graphs](decision-graphs.md) for executable definitions, visualization goals, preview/history/lineage boundaries, authorization and transaction guarantees, and reuse by future purchase-order workflows.

## Sales is intent; Receivables is the customer subledger

An ordinary sales order creates no receivable or GL entry. Shipping and billing are separate operations; billing produces an invoice. Posting that invoice establishes a receivable and creates a balanced GL journal entry. One order may produce several invoices; invoice lines should retain order/line references.

Receivables tracks *which customer owes what*. GL tracks balances by account, not individual unpaid invoices. Receipt applications connect receipts to invoices, support partial settlements, and create no additional GL entry: recognizing the cash receipt already did that. Posted unapplied receipts reduce net customer debt and GL AR immediately; applications only allocate that credit. Write-offs and credit memos remain future work.

The [Customers module](../src/subsystems/mdm/DERP.Customers/README.md) owns the shared customer master. Sales orders and receivables documents reference its stable UUID CustomerId, rather than keeping independent customer identities or referencing the editable customer number. See [master-data identity](master-data-identity.md) for the surrogate/public-key distinction. Keep sales-specific settings in Sales and billing/accounting settings (payment terms, credit policy, balances) in Receivables. Inactive customers remain available for historical documents and collecting existing invoices; new-order workflows should check active status. Snapshot document details where later master-data changes must not alter history.

The [Inventory item master](../src/subsystems/ims/DERP.Inventory/README.md) provides the other Sales prerequisite: ItemId, editable item number, name, description and standard price. Order lines reference ItemId and snapshot their agreed unit price, rather than changing when the master price changes. Stock owns quantity movements/on-hand and Sales owns linked quantity-only shipments. Inventory costing and COGS remain future work. See [fulfillment and planning](fulfillment-and-planning.md).

## Worked example

Conceptual example: a $100 sale plus $10 tax, billed on account. Sales tax is now implemented through a pluggable provider boundary (initially simulated); credit memos remain deferred:

| Event | Debit | Credit |
| --- | --- | --- |
| Order accepted | No GL entry | No GL entry |
| Invoice posted | Accounts Receivable 110 | Sales Revenue 100; Sales Tax Payable 10 |
| Customer pays 110 | Cash 110 | Accounts Receivable 110 |
| Receipt applied to invoice | No additional GL entry | No additional GL entry |

Receivables ends with no amount due; GL's receivables control account returns to zero. A partial payment of 40 would leave both at 70. An invoice credit reverses the relevant revenue/tax and receivable amounts through a new document and journal.

This example assumes revenue is earned at billing. Subscriptions may instead credit deferred revenue, then recognize revenue in later journals. Inventory/COGS, payment fees, deposits, discounts and foreign exchange are separate accounting events, not hidden inside this example.

## Integration rules

- Each module owns its writes; Sales and Receivables do not construct arbitrary GL table rows.
- `DERP.OrderToCash.SalesAccounting` posts the receivable document and its balanced GL journal atomically in one serializable PostgreSQL transaction. Failure of either save leaves neither side posted. Invoice preparation is a separate, non-accounting operation.
- The workflow explicitly shares one connection/transaction across fresh EF contexts, including common audit interceptors. Independent SaveChanges calls alone are not atomic.
- The initial GL source key is unique on (source module, source document ID). Retries must retrieve the existing journal rather than post twice.
- This slice allows one journal per source document. If a document later produces several accounting events, introduce an event identity before relaxing that constraint.
- Retain accounting date, posting timestamp/actor and source references. Accounting date controls reporting; creation time does not.
- Statement/reconciliation queries use accounting dates and effective application dates. Reconciliation compares all posted invoices minus all posted receipts to the single configured AR control account. Manual postings to that account are detectable differences, not prohibited yet.
- Avoid implementing domain-specific HTTP conventions before the common PGRest layer exists. Posting is a business operation, not unrestricted CRUD on posted rows.

## GL foundation

See [DERP.GL](../src/subsystems/fms/DERP.GL/README.md) for the implemented model and limits.

## Implemented first slice

See [Receivables](../src/subsystems/fms/DERP.Receivables/README.md) and [Accounting](../src/operations/DERP.SalesOperations/README.md). The loop supports explicit sales tax and freight: order → draft invoice → posted invoice/journal → posted receipt/journal → partial/full application. Split invoicing retains order-line links; drafts also reserve billable quantities. Preparation snapshots customer/item names and agreed order prices. Round each line extension to two decimals, away from zero, then sum rounded lines.

Next slices:

1. Fiscal calendars/periods and period-close validation.
2. Credit/reversal/unapplication workflows with links to original documents/journals.
3. Richer Sales quote/fulfillment behavior; basic lifecycle and draft cancellation are implemented.
4. Customer billing terms, account defaults and control-account restrictions.
5. Shared PGRest business-operation exposure; no accounting HTTP endpoints exist yet.
