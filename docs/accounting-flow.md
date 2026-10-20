# Sales, Receivables Management, and General Ledger

## Module boundaries

These are DERP design choices informed by Great Plains, not a reproduction of GP's tables.

| Module | Assembly | PostgreSQL schema | Owns |
| --- | --- | --- | --- |
| Customers | DERP.Customers | customers | Shared customer identity, name, primary contact details and active status |
| Inventory | DERP.Inventory | inventory | Item identity, name, description and standard selling price (no stock tracking yet) |
| Sales | DERP.Sales | sales | Sales orders, lines, prices, fulfillment and invoice preparation |
| Receivables Management | DERP.Receivables | receivables | Customer billing accounts, invoices, credit memos, receipts and applications |
| General Ledger (GL) | DERP.GL | gl | Chart of accounts, journal entries and postings |

Customers, the Inventory item master and the GL foundation are implemented; Sales and Receivables remain planned. Schemas express ownership within one PostgreSQL database; they are not separate services or automatic security boundaries.

The business flow is:

```text
sales order → invoice → open customer receivable
                          └─ posting → GL journal entry → account postings

customer receipt → receipt application → reduced open receivable
        └─ posting → GL journal entry → account postings
```

Documents remain in their owning modules: an order does not disappear into an invoice, and a receivable does not disappear into GL. Preserve source links throughout.

## Sales is intent; Receivables is the customer subledger

An ordinary sales order creates no receivable or GL entry. Fulfillment and billing produce an invoice. Posting that invoice establishes a receivable and creates a balanced GL journal entry. One order may produce several invoices; invoice lines should retain order/line references.

Receivables tracks *which customer owes what*. GL tracks balances by account, not individual unpaid invoices. Receipt applications connect receipts/credits to invoices, support partial settlements, and do not inherently create another GL entry: recognizing the cash receipt already did that. Unapplied receipts and write-offs need explicit policies later.

The [Customers module](../src/DERP.Customers/README.md) owns the shared customer master. Sales orders and receivables documents will reference its stable UUID CustomerId, rather than keeping independent customer identities or referencing the editable customer number. See [master-data identity](master-data-identity.md) for the surrogate/public-key distinction. Keep sales-specific settings in Sales and billing/accounting settings (payment terms, credit policy, balances) in Receivables. Inactive customers remain available for historical documents and collecting existing invoices; new-order workflows should check active status. Snapshot document details where later master-data changes must not alter history.

The [Inventory item master](../src/DERP.Inventory/README.md) provides the other Sales prerequisite: ItemId, editable item number, name, description and standard price. Order lines will reference ItemId and snapshot their agreed unit price, rather than changing when the master price changes. Quantities on hand, inventory movements, costing and COGS accounting remain future work.

## Worked example

A $100 sale plus $10 tax, billed on account:

| Event | Debit | Credit |
| --- | --- | --- |
| Order accepted | No GL entry | No GL entry |
| Invoice posted | Accounts Receivable 110 | Sales Revenue 100; Sales Tax Payable 10 |
| Customer pays 110 | Cash 110 | Accounts Receivable 110 |
| Receipt applied to invoice | No additional GL entry | No additional GL entry |

Receivables ends with no amount due; GL's receivables control account returns to zero. A partial payment of 40 would leave both at 70. An invoice credit reverses the relevant revenue/tax and receivable amounts through a new document and journal.

This example assumes revenue is earned at billing. Subscriptions may instead credit deferred revenue, then recognize revenue in later journals. Inventory/COGS, payment fees, deposits, discounts and foreign exchange are separate accounting events, not hidden inside this example.

## Integration rules for the future modules

- Each module owns its writes; Sales and Receivables do not construct arbitrary GL table rows.
- A posting workflow prepares the receivable document and its balanced GL journal atomically in one database transaction. GL validation failure must not leave a posted invoice behind.
- Separate EF contexts will need an explicitly shared connection/transaction. Do not assume independent SaveChanges calls are atomic.
- The initial GL source key is unique on (source module, source document ID). Retries must retrieve the existing journal rather than post twice.
- This slice allows one journal per source document. If a document later produces several accounting events, introduce an event identity before relaxing that constraint.
- Retain accounting date, posting timestamp/actor and source references. Accounting date controls reporting; creation time does not.
- Reconcile the Receivables subledger to GL's receivables control account as of the same accounting date. Eventually restrict manual postings to control accounts.
- Avoid implementing domain-specific HTTP conventions before the common PGRest layer exists. Posting is a business operation, not unrestricted CRUD on posted rows.

## GL foundation

See [DERP.GL](../src/DERP.GL/README.md) for the implemented model and limits.

Next slices:

1. Fiscal calendars/periods and period-close validation.
2. Explicit reversal workflow with links to original journals.
3. Receivables invoice posting into GL, including default account distributions.
4. Sales order invoicing into Receivables.
5. Receipts, partial applications and subledger/control-account reconciliation.
