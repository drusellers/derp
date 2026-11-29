# Payment terms, credit limits and recorded payments

## Setup and ownership

- `DERP.PaymentTerms` owns immutable shared definitions in `payment_terms.terms`.
  PREPAY is the built-in default, installed by its migration with a stable UUID.
  NetDays terms calculate invoice date + 0–3650 calendar days; PREPAY is **not** NetDays(0).
- Receivables owns customer `financial_settings`; Payables owns vendor `financial_settings`.
  Each row references a shared term UUID and a nonnegative numeric(19,2) credit limit.
  These are typed domain settings, not Configuration key/value entries or master balances.
- Deployment migrations backfill existing counterparties with PREPAY / zero credit. Module-owned
  AFTER INSERT triggers initialize the same defaults for every subsequently created customer/vendor
  in the master's transaction, regardless of whether the entry point is Web, CLI or DataLoader.
  Defaults have explicit bootstrap/default audit actors. No payments, historical due dates,
  historical term agreements, accepted statuses or journals are fabricated.
- Customer limits mean credit **we extend**. Vendor limits mean credit **suppliers extend to us**,
  not a purchasing budget. Zero never means unlimited.
- Financial-settings screens are linked from customer/vendor editors. Updates require the current
  settings version and resource-specific setup permission; stale forms cannot overwrite newer policy.
- V23 selects NET30 / $500 credit for Rebecca (0002); Jeff, Charlie and both vendors retain PREPAY / zero credit. `starter:payment-terms` ensures shared PREPAY and NET30 before v23 loads partner defaults. It preserves matching immutable definitions and rejects conflicts. Company loading never creates terms; the migration still contains only PREPAY. See [payment-terms starter](../test-data/payment-terms/README.md).

Shared definitions are immutable, including their public codes: create a new code rather than
changing a rule already used by documents. Manage them at **Setup → Payment terms** (`/settings/payment-terms`), or through `terms list` / `terms create`. Web and CLI reuse `PaymentTermOperations` for independent read/create authorization, owner validation, audited inserts and unique codes. The Web form retains a stable definition UUID so replaying the same submission does not create a second term; changed replay payloads are rejected. There is no edit/delete operation.
New orders snapshot their selected default in module-owned `order_terms` rows. Submission of legacy
drafts captures the current agreement. Legacy accepted orders without captured terms use a
conservative PREPAY release policy, not today's changing customer/vendor default and not a claim
about their original commercial agreement.

## Credit decisions

Sales SubmitOrder v3 and Purchasing SubmitPurchaseOrder v3 check projected exposure. Earlier
graph versions remain renderable. PREPAY intent can be accepted while awaiting payment; it is not
an extension of unsecured credit. ShipOrder v2 and ReceivePurchaseOrder v3 recheck release eligibility.

For net-credit orders, exposure counts each counterparty order obligation once:

- Outstanding posted invoices plus the accepted/closed commitment not represented by them.
- Draft invoices do not create another commitment.
- Received-not-invoiced purchasing remains a commitment; receiving alone does not free credit.
- Submission includes its candidate once. Other draft/rejected/cancelled intent is excluded.
- Eligible funding reduces only its matching order obligation, floored at zero per order.
  Excess funding on one order cannot pay for another order implicitly.
- Posting an invoice moves obligation between categories; it does not double exposure.
- Unfunded PREPAY commitments awaiting fulfillment do not consume another order's net-credit allowance.
  Posted PREPAY invoice debt is still included.
- A limit reduction affects the next fulfillment check, not historical acceptance evidence.

A real write fence on the counterparty financial-settings row serializes acceptance, fulfillment,
payment assignment and invoice applications, including READ COMMITTED shipping/receiving.
SERIALIZABLE waiters retry the whole operation with fresh contexts. The fence advances the row's
version and audit metadata; this intentionally invalidates a financial-settings form opened before
concurrent account activity. Settings edits also participate in that concurrency boundary.

Previews are advisory consistent reads: no credit/cash reservations and no command row locks.
Execution checks again. Credit evidence records term ID/code, policy version, as-of date, limit,
projected exposure, headroom, order total and eligible funding. Order operation evidence retains
payment assignment IDs, source receipt/payment IDs, amounts, accounting dates and method labels.
Authorization runs before protected facts. Missing financial rows conservatively default to
PREPAY / zero credit (for legacy/non-migrated test models); deployed migrations materialize the defaults.
Do not expose these workflow checks as entity CRUD.

Credit gates never prevent recording legitimate invoices for already delivered/received goods,
posting cash, or applying settlement. Invoice due-date/term overrides do not waive the order's
credit/PREPAY release policy. No manager credit-override path is implied.

## Recorded payment: no gateway integration

Use the existing posted on-account receipt/payment model:

1. Record an AR receipt or AP payment with the real settled amount, date and an external transaction
   reference. For a conceptual card payment, the reference can be the provider's transaction ID.
2. Explicitly post it through the existing cash workflow.
3. Assign that entire posted document to one draft/accepted order, using method label `CreditCard`,
   `BankTransfer`, etc. The order screen and CLI expose this operation.
4. PREPAY fulfillment requires the **full order total** to be covered before the first release.
   Multiple assigned payments can contribute; partial shipments/receipts do not spend the same
   allocated money twice. Future-accounting-date funds cannot authorize an earlier release.
5. Once an invoice is posted, apply the receipt/payment normally. An assigned source may settle
   only invoices for its matching order. Settlement does not double-count original order funding.

This is **recorded settled cash**, not a card authorization, a simulated successful capture, or an
integration with Stripe/a bank. Never enter PANs, security codes, gateway credentials or secrets.
Assignments do not create a second receipt, payment or cash journal. The unique source-document
index and counterparty write fence prevent one posted payment from funding two orders.

Existing accounting remains explicit: AR receipts debit Cash / credit AR; AP payments debit AP /
credit Cash. Before invoicing these are on-account credit/debit balances. Later application creates
no GL journal and existing reconciliation includes them. Separate customer-deposit liability and
supplier-advance asset accounts/reclassification are **not** implemented in this slice; these
documents must not be presented as that distinct accounting model.

Assignments and captured terms are immutable through both SaveChanges and migration-installed
UPDATE/DELETE/TRUNCATE guards. A failed evidence write rolls the assignment back with its transaction.
Cash already posted in the earlier step remains on account if assignment fails; retry the assignment,
not the cash posting. Stable command IDs are bound to the actor and canonical request.

Not supported: splitting one source payment across several orders, silently moving an assignment,
refunds, chargebacks, posted reversals, partial-deposit release schedules or card processing.
Cancellation does not silently free assigned money. Corrections require an explicit future
retained workflow; do not delete evidence or edit posted cash.

## Invoice terms and due dates

AR/AP preparation accepts an optional term-code override and optional due-date override.
Otherwise use the captured order term. The invoice captures the selected rule JSON and whether
its due date was explicitly overridden. Terms/default changes never re-date existing invoices;
legacy invoices retain their original dates and have no fabricated term snapshot.

Web sales/purchase order invoice forms provide a shared-term dropdown. Its blank option explicitly uses the order’s captured term, not today’s customer/vendor default. The nearby management link opens a new tab to preserve unsaved invoice input. Vendor invoice number remains free text: it is the external number printed on the supplier’s bill, not an existing invoice selection.

The Web order form leaves due date blank by default. CLI `ar/ap invoice prepare` accepts
`--term` and optional `--due`. Existing explicit-date calls and their no-term-override request
identities are preserved. Existing statements already report outstanding invoices with due dates;
bucketed aging reports remain a separate reporting follow-up.

## CLI examples

```bash
mise run cli -- terms list --json
mise run cli -- terms create --code NET30 --description "Net 30" --kind NetDays --days 30 --actor setup
mise run cli -- sales financial-settings CUSTOMER --json
mise run cli -- sales set-financial-settings CUSTOMER --term NET30 --credit-limit 5000 --version SETTINGS_UUID --actor setup
mise run cli -- purchasing financial-settings VENDOR --json
mise run cli -- purchasing set-financial-settings VENDOR --term PREPAY --credit-limit 0 --version SETTINGS_UUID --actor setup

# Record/post using existing ar receipt or ap payment commands first:
mise run cli -- sales order assign-payment ORDER_UUID --receipt RECEIPT_UUID --method CreditCard --command-id COMMAND_UUID --actor operator
mise run cli -- purchasing order assign-payment PO_UUID --payment PAYMENT_UUID --method CreditCard --command-id COMMAND_UUID --actor operator
mise run cli -- sales order credit ORDER_UUID --json
mise run cli -- purchasing order credit PO_UUID --json
```

CLI remains trusted local administration; actor labels are not authentication.
The published `payment-terms-and-credit` FDD records reviewed setup/operating decisions only.
It does not create definitions, infer limits, verify every counterparty, contact a gateway or
write arbitrary Configuration keys. Apply domain data through the supported setup boundaries.

FDD mapping remains unchanged: v1 `term-definitions` records reviewed intent about `payment_terms.terms`; verify the saved catalog at `/settings/payment-terms` or `terms list`. `counterparty-credit` still maps to customer/vendor financial settings, not the catalog create form. The new screen exposes the already-supported immutable definition setup; it adds no term kind, configurable default, auto-application or interview binding. Published v1 questions and answered sessions are not rewritten.

## Deployment and verification

Apply PaymentTerms before Receivables/Payables (ModuleContexts handles ordering). Module contexts
reference the shared term table without owning its migrations. Downgrade AR/AP changes before
PaymentTerms; downgrade dependent billing modules before Sales/Purchasing. Exercise rollback only
on disposable databases; it drops retained new feature data.

Tests cover exact/over limits, parallel acceptance/assignment, release rechecks, full PREPAY flows
and browser payment assignment, immutable snapshots, explicit invoice overrides, application
ownership, source reconciliation, migration/idempotent SQL, V23 loader defaults and reviewed FDD.
The SDK is pinned by global.json to the same 10.0.400 feature band as mise.toml.
