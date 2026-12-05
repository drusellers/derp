# DERP.Payables

Vendor invoices retain separate FreightAmount and TaxAmount (nonrecoverable) header charges;
Total includes matched goods plus both. Physical receipt matching remains goods-only. See
[purchase invoice charges](../../../../docs/purchase-to-pay.md#receive-the-vendors-invoice-freight-and-tax)
for settings, draft/review/post, accounting and migration requirements.

Order-local cash entry records nullable immutable `SourceOrderId` on payments. It means
“started from this order,” not funded, assigned, reserved or settled. Existing rows remain null.
The process recording boundary authorizes the order, checks its partner, saves origin atomically
and includes origin in replay matching. EF guards and deployment triggers prohibit later changes;
a restrictive cross-schema FK retains the source order. See [order workspace UI](../../../../docs/ui-design.md#order-centered-department-actions).

Vendor subledger in PostgreSQL schema `payables`:

- `invoices`: vendor/name snapshot, source PO, internal document number and distinct vendor invoice number, invoice/due dates, total, Draft/Posted/Cancelled state, posting/journal and cancellation metadata.
- `invoice_lines`: source purchase receipt line, PO line and item UUIDs, retained description/quantity/agreed cost and allocated receipt value.
- `payments`: vendor UUID, amount/date/reference, internal number, Draft/Posted state and posting/journal metadata.
- `payment_applications`: immutable allocations of posted payments to posted invoices, with effective dates.
- `operations`: ordered immutable command requests, actor/time, versioned decision traces and evidence.

A posted invoice **is** the payable. Posted unapplied payments already reduce net vendor debt; applications allocate settlement without another journal. Open amounts and settlement are derived, never mutable balance/Paid columns.

| Posting | Debit | Credit |
| --- | --- | --- |
| Vendor invoice | Received-not-invoiced | AP |
| Vendor payment | AP | Cash |
| Application | No additional journal | |

Use `AddDerpPayables` for audited read contexts. Normal EF mutation is restricted to the trusted `DERP.ProcureToPay.PurchasingAccounting` workflow; entity Post methods are not supported posting APIs. It coordinates Payables, Purchasing and GL atomically on one database transaction. There are no HTTP endpoints or host registration for business workflows yet.

`Invoice.Kind` distinguishes ReceiptMatched (0, historical default) from ExpenseBill (1).
Expense bills have no PurchaseOrderId and use `expense_invoice_lines` with AccountId, description
and positive two-decimal amount instead of fabricated receipt/item references. Both kinds share
vendor-number uniqueness, AP posting/settlement and immutable history. Only active Expense
accounts are allowed, rechecked at posting. Draft capture is complete; cancel/re-enter to correct.

Receipt matching is received goods only, one PO per matched invoice, multiple receipts allowed, exact agreed costs. Draft and posted invoices reserve receipt quantities and values; cancelling a draft releases them while retaining its document. External vendor invoice numbers are trimmed, case-sensitive, unique per vendor among non-cancelled invoices, and distinct from sequence-generated DERP numbers.

Money uses numeric(19,2); quantities/costs use numeric(19,4). Partial invoice amounts allocate **retained receipt value**, including rounding residuals, rather than independently recomputing extensions. This lets fully invoiced receipts clear their original accrual exactly. A partial allocation on a valued receipt must both allocate and retain positive value; otherwise consolidate the remaining quantity. This is an executable `rounding` gate, not a silent money adjustment. See [purchase-to-pay](../../../../docs/purchase-to-pay.md) for the allocation formula and positive-total limits.

Normal persistence additionally rejects deletion, line/application modifications, posted/cancelled content changes, invalid totals, cross-vendor/unposted/early-dated applications and over-allocation. Applications advance both parent concurrency tokens. Cross-schema restricted FKs retain referenced vendors, items, POs/lines, receipt lines and journals; key-only mappings do not own those tables. Database constraints/unique keys cover individual row shape and identity, not all cross-row workflow rules. Raw SQL/bulk writes can bypass application guards; no new Payables immutability triggers are installed.

Migration order: masters + Stock + GL → Purchasing → Payables. Apply through `DERP.Migrations`; do not use EnsureCreated for deployment. The integration tests create/drop only disposable `derp_purchasing_test_<uuid>` databases using `DERP_MIGRATIONS_TEST_POSTGRES_CONNECTION_STRING` or local defaults.

Vendor financial defaults, credit limits, invoice-term snapshots and retained order funding are implemented; see [payment terms and credit](../../../../docs/payment-terms-and-credit.md). Standalone expense bills are now supported alongside receipt-matched invoices; see [vendor bills](../../../../docs/vendor-bills.md). No asset-coded bills, price variances, automatic purchase tax, recoverable tax, landed-cost allocation or discounts, credits, reversals, unapplication, fiscal periods, multicurrency or production authentication. Local UI, HTTP API, MCP and CLI support expense bill entry and settlement.

```bash
dotnet test tests/DERP.Payables.Tests
dotnet test tests/DERP.Accounting.Tests
dotnet test tests/DERP.Migrations.Tests
```
