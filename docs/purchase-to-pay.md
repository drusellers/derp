# Purchase orders, receiving, Payables and GL

> Order approvals: new submissions now wait in PendingApproval for an explicit review decision.
> Focused document/editor/approval pages supplement the retained single-page process workspaces.
> See [order documents and approval](order-approvals.md) for commands, concurrency and deployment notes.
> Historical accepted orders and rejection receipts are not rewritten.


## Draft → review → post

Preparing a matched vendor invoice saves a draft and reserves received quantities; it does not create a posted payable or another GL journal. Receiving may already have recorded inventory and receipt accrual. Review the same draft, then post it to clear receipt accrual into accounts payable. Recording a vendor payment also saves a draft; posting records AP/Cash accounting for money already paid outside DERP, not a bank transfer. Assignment and invoice application remain separate.

A preparer captures the transaction; a reviewer checks it before posting. Organizations often separate these responsibilities (segregation of duties), but DERP currently allows the same actor to prepare and post. These accounting documents have no separate approval status or enforced second-person approval. Sales and purchase orders have a separate explicit review lifecycle; self-approval is allowed. A graph preview is not approval. These two business stages are not a database two-phase commit; posting itself atomically commits the document and journal.

The shared in-app guide at `/learn/draft-review-post` connects these stages for vendor/customer invoices and payments/receipts.


See [vendor/item flat pricing](vendor-item-pricing.md) for required sourcing links, default/override semantics, preferred suppliers and demo-value review.

DERP's purchase-to-pay flow borrows Great Plains concepts, not its table layout. All modules share one PostgreSQL database; schema names denote ownership, not separate services.

```text
Accepted purchase order
  → purchase receipt → posted Stock movements + inventory/accrual journal
    → receipt-matched vendor invoice → posted AP + accrual/AP journal
      ← payment application ← posted vendor payment + AP/cash journal
```

## Ownership and accounting

| Module | Owns |
| --- | --- |
| Vendors | Shared supplier UUID, number, name, active status |
| Inventory / Warehouses | Item/stocking-unit and warehouse masters |
| Purchasing | PO lifecycle, agreed costs, immutable physical purchase receipts and command evidence |
| Stock | Immutable posted quantity movements; derived current on-hand |
| Payables | Vendor invoices and receipt matches, payments, immutable applications and command evidence |
| GL | Accounts, journals and postings |
| Accounting | `PurchasingAccounting`, the supported cross-module command boundary |

For 10 units costing $5:

| Operation | Debit | Credit |
| --- | --- | --- |
| Create/accept PO | None | None |
| Receive goods | Inventory $50 | Received-not-invoiced $50 |
| Post vendor invoice | Received-not-invoiced $50 | AP $50 |
| Post vendor payment | AP $50 | Cash $50 |
| Apply payment | No additional journal | |

A posted invoice **is** the payable. There is no additional mutable payable/balance record. Posted unapplied payments already reduce net AP; application only allocates settlement. Use “purchase receipt” for physical goods, “vendor payment” for cash, and “command receipt” for technical operation evidence.

## PO lifecycle and receiving

- `CreatePurchaseOrder`, `AddPurchaseOrderLine`, `ChangePurchaseOrderLine` capture draft intent with caller UUIDs and evidence.
- `SubmitPurchaseOrder` validates and freezes a nonempty eligible draft in PendingApproval. Failed checks leave it Draft. `ApprovePurchaseOrder` separately rechecks policy and accepts; `ReturnPurchaseOrder` requires a reason; `WithdrawPurchaseOrder` returns it to Draft.
- `RevisePurchaseOrder` returns rejected intent to draft. Accepted content is frozen.
- `CancelPurchaseOrder` requires a reason and no purchase receipts or non-cancelled invoices.
- `ClosePurchaseOrder` requires full receiving, full posted receipt matching, and no draft invoice. Payment is not required.
- `ReceivePurchaseOrder` immediately posts one immutable purchase receipt, one Stock movement per order-line/warehouse selection, and one accrual journal. There is no receipt draft/reservation.
- Each receipt belongs to one PO; a PO may have many receipts. A receipt can contain several items and several destinations for one order line. Duplicate order-line/warehouse selections in one request are invalid.
- Quantities cannot exceed remaining ordered quantities. Incoming warehouses must be active. Existing accepted commitments may receive and invoice an inactive vendor.
- Receipt accounting date must be on/after the order date. It also serves as the Stock movement business date. Stock's current-on-hand semantics remain unchanged; this does not reconstruct historical availability.

Lifecycle, receiving progress, invoice reservations/posted billing and settlement are separate. No combined “PartiallyReceivedPartiallyPaid” status is stored.

## Strict receipt matching and rounding

Each receipt-matched vendor invoice belongs to one PO and can match several of its receipts. Lines reference the exact receipt line, PO line and item UUID. Invoice quantity/cost/item/description come from retained purchase receipts, never today's selling price. Receipt matching does not accept a price override, unreceived quantity or cross-PO consolidation. Standalone expense bills use a separate entry operation and expense-line table, with no PO or receipt; see [vendor bills](vendor-bills.md).

`PrepareVendorInvoice` accepts a receipt-line-ID/quantity dictionary. Null selects all currently unreserved received quantities; an explicit empty selection is invalid. Both drafts and posted invoices reserve receipt quantities and values. `CancelDraftVendorInvoice` retains its document and releases these reservations. Posted invoices are immutable and cannot be cancelled.

Vendor invoice numbers are separate from DERP's sequence-generated document numbers. They are trimmed, case-sensitive and unique per vendor among non-cancelled invoices. A cancelled draft's external number may be reused; use a new document/command UUID.

Quantities/costs fit numeric(19,4) without rounding. Money fits numeric(19,2). Receipt extensions round each selected quantity × agreed unit cost away from zero, then sum the rounded lines. For partial vendor matching:

1. Subtract all non-cancelled invoice quantities/amounts from each receipt line.
2. Allocate `round(remaining receipt value / remaining quantity × selected quantity, 2)` away from zero.
3. If selecting the entire remaining quantity, take its exact remaining value.
4. For a valued receipt line, a partial allocation must have positive value **and leave positive value** for the remaining quantity. Otherwise the `rounding` decision blocks the request and asks for consolidated remaining quantity. This applies even when other invoice lines make the total positive.

This retains exact cost snapshots while distributing receipt-level pennies, including after a draft cancellation. For example, 3 units at $0.0033 retain $0.01: matching 1 unit would allocate $0.00, and matching 2 would consume all $0.01. Both partial selections are blocked before reserving anything; matching all 3 is safe. Rejecting zero-valued partial reservations also prevents a later draft cancellation from restoring quantity without value. The guard prevents new stranded splits; it does not repair historical posted allocations by editing or inventing money. The allocated invoice amount need not equal a separately rounded quantity × cost extension. Fully invoicing a receipt clears precisely its original accrual, not a newly calculated value. Receipt and invoice totals must be positive; zero-cost lines can accompany valued lines, but zero-only receipts/invoices are not supported. Consolidate selections when their rounded value would otherwise be zero.

Posting must be on/after the invoice date and every matched receipt's accounting date. Invoice date itself may precede receipt, as a vendor can have dated its invoice before delivery; preparation still requires already posted goods receipts.

## Receive the vendor’s invoice: freight and tax

After physical receiving, the Accounts payable handoff offers **Receive vendor invoice**.
This captures the vendor invoice number, dates, exact matched goods and the actual freight and
nonrecoverable purchase tax on this bill. Saving reserves matched quantities but posts nothing;
review goods, freight, tax and total on the same order, then explicitly post and apply payment.

Goods still match retained receipt values exactly. FreightAmount and TaxAmount are separate
nonnegative numeric(19,2) header amounts; zero explicitly means no charge. Invoice Total includes
goods plus charges. A partial bill carries only its own charges; remaining bills default to zero,
not an automatic allocation of previously entered freight/tax. Cancel and replace an incorrect draft;
posted invoices remain immutable. No charge-only or unmatched invoice, price variance or PO repricing.

Posting debits ReceivedNotInvoiced for matched goods only, FreightExpense for inbound freight,
PurchaseTaxExpense for nonrecoverable tax, and credits Payables for the full invoice total.
AP balances, credit exposure, payment application and reconciliation include the full bill;
received-not-invoiced reconciliation still uses goods values only. No new Stock movement or
inventory-cost allocation occurs. Invoice charges do not increase the PO’s captured PREPAY amount.

Configure separate active Expense accounts at **/settings/purchase-invoices**, or use the
**Purchase invoice charges** FDD v1. Owned keys are Purchasing:Accounts:FreightExpense and
Purchasing:Accounts:PurchaseTaxExpense. Nonzero charges require eligible accounts at posting;
zero-charge legacy invoices require no new mapping. Configuration is environment scoped,
audited and stale-snapshot checked; database polling/host overrides still apply. Setup creates
no accounts or journals and never changes existing posted documents.

Web, CLI and domain commands use the same validation. CLI prepare/preview-prepare accept
`--freight` and `--tax`; omission means zero. Charges are canonical retry inputs and retained in
invoice evidence. PrepareVendorInvoice/PostVendorInvoice execute decision graph v3 and retain
v1/v2 for historical rendering. Old zero-charge request shapes remain replay compatible.

Apply Payables migration **VendorInvoiceCharges** before running the updated host. It adds
zero-defaulted charge columns without rewriting invoice totals or historical evidence.
Downgrade refuses to discard nonzero retained charges. No sales-tax rates/providers or outbound
carrier setup is reused. Recoverable VAT/GST, landed costs, discounts and other charges remain unsupported.

## Payments and reporting

- `RecordVendorPayment` records a positive draft payment for an existing vendor, including inactive vendors.
- `PostVendorPayment` posts AP/cash atomically, dated on/after the payment date. Unapplied payments are supported.
- `ApplyVendorPayment` requires posted documents of the same vendor, a date on/after both accounting dates, and an amount within both remaining balances. Payments may settle several invoices, and invoices may receive several payments.
- `Statement(vendorId, asOf)` derives open invoices and unapplied payments using accounting/application dates, not creation timestamps.
- `Reconcile(asOf)` compares all posted invoices minus posted payments with GL AP credits minus debits.
- `ReceivedNotInvoiced(asOf)` reports receipt-line received/invoiced quantities and values. Draft reservations are not posted invoicing.
- `ReconcileReceiving(asOf)` compares outstanding retained receipt value with GL received-not-invoiced credits minus debits.
- `OrderLineage` is current document provenance, not an as-of report. It retains receipt-line → Stock movement, invoice match → journal, and application → payment/journal links. Independent receiving/billing/settlement projections are derived.

Manual GL control-account postings are not prohibited; reconciliation exposes their differences. Four distinct active accounts are required: Inventory and Cash assets, ReceivedNotInvoiced and Payables liabilities. Keep these configured control accounts consistent across workflow instances and existing documents.

## Atomicity, isolation and retries

Every command uses fresh module contexts on one enlisted Npgsql connection/transaction and common audit interception. A PO row lock and aggregate version coordinate downstream operations. Posting never calls the public standalone Stock transaction from inside a purchasing transaction: an internal, trusted-assembly enlistment boundary reuses Stock's existing authorization, canonical validation, locks, availability rules and evidence generation.

Receiving uses **READ COMMITTED**, locks its PO before reading remaining quantities, and holds the normal item-row locks until commit. This is important: a waiter must read the preceding Stock writer's committed movements, not an older serializable snapshot. Multi-item receipts acquire item locks in UUID order. Incoming warehouse rows remain locked by Stock through commit; posting-account rows are share-locked to stabilize account eligibility as well. Receipt, every movement, GL journal and purchasing command evidence commit or roll back together.

Other operations/reports use **SERIALIZABLE** transactions. Preparation, cancellation and invoice posting advance the PO aggregate version; applications touch both Payables parent concurrency tokens. Serialization/deadlock/concurrent unique conflicts and optimistic conflicts retry the entire transaction with fresh contexts at most three additional times. No failed tracked state is reused.

Retain caller UUIDs across ambiguous responses. Same UUID/verb/resource/canonical request/actor returns prior results; changing them is an error. Null remaining selections are retained distinctly from explicit selections. Posting requires a command UUID as well as document UUID; retry that same command, rather than posting an already-posted document with a new command. Stock movement/journal child UUIDs are created inside the atomic operation and reused through the committed parent result, not supplied independently by the caller.

Journal source namespaces are `purchasing.receipts`, `payables.invoices` and `payables.payments`, each with its document UUID. This avoids cross-document-type source collisions.

## Explainability and persistence boundaries

Follow [decision graphs](decision-graphs.md). `Operations` and `OperationGraph(verb)` provide transport-neutral discovery and executable Mermaid definitions. `OrderActions`, `ExplainOrder`, `ExplainReceiving`, `ExplainPreparation`, `ExplainInvoice`, `ExplainPayment` and `ExplainApplication` return the same `OperationPreview` contract as Sales: resource/version/time, operation, graph identity/version and evaluation. Application previews include the related payment version. They reserve nothing, and commands authorize/evaluate again. Inspection and lineage use ordinary snapshot reads, never command PO/account row locks.

Read permissions permit inspection independently of execution permissions. A reader denied command permission receives a `denied` first-gate evaluation with later nodes not evaluated, without loading protected downstream facts. Missing read permission still throws. Actual denied commands throw and write no business evidence. Outcomes name predicted effects (`received`, `prepared`, `posted`, etc.), not `ready`. `OrderActions` covers lifecycle choices; use parameterized receiving/matching previews for operations needing request facts.

Purchasing retains ordered immutable `purchase_operations`; Payables retains `operations`, including canonical requests, actor/time, graph version, trace and evidence. Historical PO submission receipts may record automatic rejection. New review decisions are separate from validation failures. Blocked/denied attempts are not persisted as successful business receipts. Dependency failures propagate as errors, never policy acceptance/rejection. `OrderHistory` / `PayablesHistory` replay retained evidence, not current master data. New trace metadata and receipt versions come from the actual evaluated graph. Purchasing executes version 2 and preserves the original version 1 definitions in code: render historical evidence with `OperationGraph(verb, retainedVersion)`. Version 2 adds permission gates, named outcomes and the safe-split decision; unknown versions fail rather than falling back. Legacy evidence/posted documents are not rewritten. This is not a configurable policy engine.

Resource-aware authorization is required, including on retries. Receiving additionally authorizes Stock item/warehouse resources. Linked lineage requires access to invoices, receipts, stock item/warehouses and payments, not just the PO. `ReadPurchaseOrderHistory` and `ReadPayablesHistory` explicitly grant access to retained accounting evidence; hosts must not treat these as ordinary PO-summary read permissions. Aggregate reconciliations require their dedicated permission with Guid.Empty scope.

Normal EF guards freeze non-draft PO content, protect line ownership and retain historical orders. Purchase receipt creation is restricted to the integration assembly; receipts/lines/history are immutable through normal saves. Payables normal EF mutations require the trusted workflow boundary; its guards additionally retain documents, validate totals, freeze posted/cancelled content, and bound applications. Stock deployment triggers still reject movement UPDATE/DELETE/TRUNCATE.

These are not security boundaries against raw SQL, bulk operations, owner credentials or direct entity construction. There are no new purchasing/payables immutability triggers. Cross-schema restricted FKs, monetary/shape constraints, unique numbers and source keys remain database-enforced. Do not expose direct CRUD or status PATCH as a business API.

## Deployment and limits

Apply migrations through `DERP.Migrations`: Stock, GL and master schemas precede Purchasing receiving; Payables follows Purchasing. Existing POs backfill to **Draft**, not Accepted. No historical receipts or journals are fabricated. Review legacy intent and explicitly accept it before receiving. Migration downgrade drops new documents/evidence and is only suitable for disposable test databases or an explicit rollback plan.

Scope: one company, one two-decimal functional currency, exact-cost receipt matching. No automatic purchase tax calculation, recoverable tax, landed-cost allocation, discounts, price variances, invoice-before-receipt posting, service/nonstock procurement, configurable approval routing/thresholds, over-receipt tolerances, returns, debit/credit memos, reversals, unapplication, fiscal-period validation, multicurrency or HTTP endpoints.

**Receipt accrual values are not full inventory costing.** Stock still owns quantities only. Standalone issues, adjustments and transfers have no costing/GL effects. FIFO/average cost, valued issues and COGS remain future work; inventory GL must not be claimed to reconcile to all Stock activity.

See [Purchasing](../src/subsystems/pms/DERP.Purchasing/README.md), [Payables](../src/subsystems/fms/DERP.Payables/README.md) and [Accounting](../src/operations/DERP.PurchasingOperations/README.md) for module usage. Tests create/drop only uniquely named disposable PostgreSQL databases; they never migrate/reset the configured application database.


## Vendor EDI preview

Purchase orders show a vendor setup callout when no trading partner is linked, or View X12 doc for supported active setup. `/edi/purchase-orders/{id}/x12` reads current ordered quantities and retained agreed costs in a consistent read-only snapshot. The 005010 outbound 850 demo always uses T and fixed demonstration control numbers; preview only, do not send. It does not submit/change the PO, post journals, allocate numbers or deliver documents. Unsupported setup/data has explicit blockers. Vendor/customer relationship distinctions belong to EdiIntegration; customer and sales-order work is deferred.
