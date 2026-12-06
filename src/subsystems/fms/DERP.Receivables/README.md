# DERP.Receivables

Order-local cash entry records nullable immutable `SourceOrderId` on receipts. It means
“started from this order,” not funded, assigned, reserved or settled. Existing rows remain null.
The process recording boundary authorizes the order, checks its partner, saves origin atomically
and includes origin in replay matching. EF guards and deployment triggers prohibit later changes;
a restrictive cross-schema FK retains the source order. See [order workspace UI](../../../../docs/ui-design.md#order-centered-department-actions).

Customer subledger in PostgreSQL schema `receivables`:

- `invoices`: customer UUID/name snapshot, source sales order, invoice/due dates, rounded total, Draft/Posted/Cancelled state, accounting date and GL journal link, plus draft cancellation actor/time/reason.
- `invoice_lines`: source order-line/item UUIDs, item-name snapshot, quantity, agreed price and rounded amount.
- `receipts`: customer UUID, receipt date, amount, external reference, Draft/Posted state, accounting date and GL journal link.
- `receipt_applications`: immutable allocations of a receipt to an invoice, with amount and effective application date.

Invoices and receipts have independent sequence-generated public numbers. Their caller-provided UUIDs support workflow retries. Customers, items, orders/order lines and journals are referenced through real cross-schema FKs; key-only mappings do not own those tables. Apply the master, GL and Sales migrations first.

## Customer terms read

`CustomerTermsInquiry.Get(customerId)` is a resource-authorized, no-tracking inquiry for a resolved customer. It independently requires `ReadCustomerFinancialSettings` and returns only that customer's selected term and limit in one joined read, not the entire payment-term catalog or current credit availability. Existing migration triggers seed PREPAY / zero on customer creation; the inquiry does not write defaults or require posting-account setup. Missing legacy settings use the existing new-order fallback. Missing required term data fails closed.

The Web host's `receivables.customer-terms` widget contributes this information to customer detail through an `ICustomerContext` capability. Its registration and compiled partial live with the Receivables UI adapter, without an ASP.NET dependency in this module or an AR dependency in the customer controller/view. See [composable UI](../../../../docs/composable-ui.md).

## Accounting meaning

The posted invoice **is** the receivable; there is no additional receivable record. A posted receipt is a customer credit, even before application. Settlement state and open amounts are derived from applications rather than stored as mutable balances or a Paid status.

- Invoice: debit AR, credit revenue.
- Receipt: debit cash, credit AR.
- Application: no additional journal.
- Net customer balance: open invoice amounts minus unapplied posted receipts.

The [Accounting workflow](../../../operations/DERP.SalesOperations/README.md) is the supported cross-module posting/preparation boundary. It creates each posted document and posted journal atomically. Do not expose entity Post methods or unrestricted EF CRUD as a posting API.

## Precision and persistence guards

Quantities/prices fit `numeric(19,4)` without implicit rounding. Round each extended line amount to two decimals using `MidpointRounding.AwayFromZero`, then sum the rounded lines. Totals, receipts, applications and GL amounts fit `numeric(19,2)`. Zero-valued lines are allowed, but a posted invoice must have a positive total.

Normal `ReceivablesDbContext.SaveChanges`:

- Rejects document deletion and edits/deletion of lines and applications.
- Rejects changes to posted invoice/receipt and cancelled invoice content. Application-only changes touch parent version/audit fields without changing accounting content.
- Validates complete invoice lines against the header total.
- Requires applications between posted documents of the same customer, dated on/after both accounting dates.
- Prevents applications exceeding either invoice remaining due or receipt unapplied amount.
- Updates both parent concurrency tokens for applications; concurrent allocations cannot silently merge.

Use `AddDerpReceivables` for standalone context audit/concurrency interceptors. The Accounting workflow supplies the same interceptor to its own fresh transactional contexts. Load complete Lines before appending to or posting an invoice.

PostgreSQL enforces FKs, unique numbers/source-line combinations/journal links, positive amounts, line calculations and consistent posting metadata. Cross-row totals, application rules and content immutability are **application-level**, not triggers. Preparation validates order-line ownership and billable quantities in the Accounting workflow, not in generic EF persistence. Direct SQL, bulk operations and direct construction of a posted document can bypass workflow-level guarantees; they must not be exposed as business APIs.

Draft invoices can be cancelled through `SalesAccounting.CancelDraftInvoice`; their lines remain as history but no longer reserve order quantities. Posted invoices cannot be cancelled. See [decision graphs](../../../../docs/decision-graphs.md) for the workflow/visualization pattern.

Customer financial settings, payment-term snapshots and retained order funding are implemented; see [payment terms and credit](../../../../docs/payment-terms-and-credit.md). No credit memos, reversals, standalone invoices, discounts, multicurrency, aging buckets or HTTP endpoints yet. Draft invoices reserve quantities until posted or explicitly cancelled. Invoice headers now snapshot addresses and include freight/tax; `invoice_taxes` retains source-component allocations with cancellation/remainder handling. See [sales tax and shipping](../../../../docs/sales-tax-and-shipping.md).

Deployment migration/snapshot: `src/hosts/DERP.Migrations/Migrations/Receivables/`. Domain tests: `tests/DERP.Receivables.Tests/`. Real PostgreSQL workflow/guard/concurrency tests: `tests/DERP.Accounting.Tests/`.
