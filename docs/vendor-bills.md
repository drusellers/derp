# Standalone vendor expense bills

Enter an ordinary bill under **Procure to Pay → Vendor invoices → Enter vendor bill**
(`/procure-to-pay/invoices/new`). This is a vendor invoice without a purchase order or goods receipt.
Receipt-matched purchasing invoices remain available from their source orders.

## Initial scope

- An existing active vendor, its external invoice number and invoice date.
- Vendor payment terms captured at entry; optional explicit term and due-date overrides.
- 1–100 expense lines: active Expense account, description and a positive two-decimal amount.
- Save a complete draft, review, then explicitly post. Draft creation has no GL effect.
- Cancel/re-enter to replace incorrect captured content in this initial version. Posted bills cannot be edited or cancelled.
- One company and functional currency. No email scanning, attachments/OCR, automatic posting, asset coding,
  recoverable tax, automatic tax calculation, inventory receipt/valuation, credits or reversals.

Include actual nonrecoverable tax in the appropriate expense lines. Do not code recoverable tax as an expense
merely to get a bill entered. No legal tax treatment is inferred. External bill numbers are trimmed,
case-sensitive and unique per vendor across both invoice kinds while not cancelled.

## Accounting and payment

An illustrative $100 internet bill:

| Action | Debit | Credit |
| --- | --- | --- |
| Save bill draft | None | None |
| Post bill | Internet expense $100 | Accounts payable $100 |
| Post payment already made outside DERP | Accounts payable $100 | Cash $100 |
| Apply payment to bill | None | None |

Split bills debit each captured expense line and credit AP for their total. Posting uses the configured
`Purchasing:Accounts:Payables` active Liability account and rechecks every coded Expense account.
It does **not** require Inventory, ReceivedNotInvoiced or the receipt-invoice freight/tax mappings.
Payment posting requires only distinct active AP (Liability) and Cash (Asset) mappings.
V23 supplies AP 2000, Cash 1000 and Expense accounts including 6000.

Vendor statements, open-invoice balances, as-of AP reconciliation and payment applications include both
invoice kinds. Partial payments and applications work normally. An order-assigned payment cannot settle a
standalone bill; posting and applying payment never contacts a bank or sends money.

## UI

The entry screen supports adding/removing the last line without JavaScript, retaining the command identity
and entered values. Vendor/account suggestions are bounded to 100 active choices; exact public numbers can
also be typed. Validation retains attempted inputs. A shared learning panel explains the accounting.

The shared invoice detail shows expense-account links and descriptions instead of receipt quantities or a
fabricated source order. A separate expense-bill process map avoids implying that goods were received.
Post/cancel forms retain the invoice version. Saving a draft never posts it automatically.

## Shared boundary and persistence

`PurchasingAccounting.PrepareExpenseBill` owns creation; `PostVendorInvoice`, `CancelDraftVendorInvoice`,
`RecordVendorPayment`, `PostVendorPayment` and `ApplyVendorPayment` own subsequent effects.
All hosts call these same operations. They authorize resources and use audited atomic transactions,
whole-operation serialization/deadlock retries, stable caller UUIDs and retained decision evidence.

Invoice kind 0 is ReceiptMatched, preserving all existing data; kind 1 is ExpenseBill with no PO identity.
`payables.expense_invoice_lines` references existing GL account UUIDs. Receipt-line tables and their foreign
keys remain intact. Domain/persistence guards reject mixed line kinds, mismatched totals, changed retained
lines and posted/cancelled document edits. Raw SQL and bulk EF writes bypass application guards and are not
supported business interfaces.

Creation UUIDs must be reused only for an identical request and actor. Post/cancel/application commands
use separate UUIDs. Exact retries return the retained result; changed content or actor with the same ID is
rejected. HTTP/MCP commands require current document versions. CLI supports `--version` on post while
retaining its existing trusted-local command interface. Use new UUIDs for new documents/actions or to
replace a retained request. Validation failures with no saved draft retain the form’s draft UUID.

Creation uses PrepareExpenseBill graph v1. Invoice posting uses PostVendorInvoice v4; versions 1–3 are retained.
Payment posting uses v3 (AP/Cash eligibility), and application v3 explains order-funding compatibility; earlier
definitions remain available for historical traces. Preview and execution use the same definitions.

## CLI

Use the normal explicit connection/environment and audit actor options. For example, save `bill-lines.json`:

```json
[
  { "accountNumber": "6000", "description": "Internet service, November", "amount": 100.00 }
]
```

```sh
mise run cli -- ap invoice bill-options --account-search expense
mise run cli -- ap invoice create --id BILL_UUID --vendor VEND-THREAD \
  --vendor-invoice INTERNET-2026-11 --date 2026-11-15 --file bill-lines.json --actor ap-clerk
mise run cli -- ap invoice show BILL_UUID
mise run cli -- ap invoice validate BILL_UUID --date 2026-11-15
mise run cli -- ap invoice post BILL_UUID --command-id POST_UUID \
  --date 2026-11-15 --version CURRENT_VERSION --actor ap-clerk
mise run cli -- ap invoice history BILL_UUID
```

Replace UUID/version placeholders with actual nonempty UUIDs. `--file -` reads a JSON array from stdin.
Optional `--term` and `--due` override vendor terms. Existing `ap invoice list`, `cancel`, `ap payment
create|post|apply`, `ap vendor statement` and `ap reconcile` cover inquiry and settlement. Use the same
configured AP mapping when reconciling. Expense bill posting and payment posting work without inventory setup.

## HTTP API

All JSON responses use the existing `data` envelope and operation error conventions. Obtain a token and
cookie from `GET /api/antiforgery`, retain its cookie, and send its request token as `X-CSRF-TOKEN` on every
write. MCP is a separate protocol endpoint, not an antiforgery exemption on these API routes.

| Method | Route | Purpose |
| --- | --- | --- |
| GET | `/api/fms/payables/bill-options?vendorSearch=...&accountSearch=...&limit=50` | Active bounded vendor/expense choices |
| GET | `/api/fms/payables/invoices?limit=50&offset=0&vendorId=...&status=0` | Both invoice kinds; draft=0, posted=1, cancelled=2 |
| POST | `/api/fms/payables/invoices` | Create an expense bill draft |
| GET | `/api/fms/payables/invoices/{id}` | Header, lines, kind and version |
| GET | `/api/fms/payables/invoices/{id}/history` | Retained decision evidence |
| GET | `/api/fms/payables/invoices/{id}/posting-preview?accountingDate=2026-11-15` | Read-only posting preview |
| POST | `/api/fms/payables/invoices/{id}/post` | Explicit accounting posting |
| POST | `/api/fms/payables/invoices/{id}/cancel` | Cancel a draft with a reason |
| POST | `/api/fms/payables/payments` | Record a payment draft |
| GET | `/api/fms/payables/payments/{id}` | Payment state and version |
| POST | `/api/fms/payables/payments/{id}/post` | Explicit payment accounting |
| POST | `/api/fms/payables/invoices/{id}/applications` | Allocate posted payment |
| GET | `/api/fms/payables/vendors/{id}/statement?asOf=2026-11-15` | Open invoices and unapplied cash |

Creation body: `id`, `vendorId`, `vendorInvoiceNumber`, `invoiceDate`, `lines` of
`{accountId, description, amount}`, plus optional `dueDate` and `paymentTermCode`.
Use UUIDs from bill-options, not guessed account/vendor identities.

Post body: `{commandId, expectedVersion, accountingDate}`. Cancel body:
`{commandId, expectedVersion, reason}`. Payment draft: `{id, vendorId, paymentDate, amount, reference}`.
Application body: `{id, paymentId, invoiceVersion, paymentVersion, amount, applicationDate}`.
List/lookups accept 1–100 rows, with stable ordering; invoice offsets are bounded to 1000000.

## MCP

The official `ModelContextProtocol.AspNetCore` SDK hosts a stateless Streamable HTTP endpoint at
`http://localhost:5263/mcp` in Development. Point a compatible **local non-browser** MCP client at that URL.
Tools are explicitly registered from `PayablesTools`, not discovered across all application assemblies:

- `vendor_bill_options`, `list_vendor_invoices`, `get_vendor_invoice`, `vendor_invoice_history`
- `create_vendor_bill_draft`, `preview_vendor_invoice_posting`, `post_vendor_invoice`, `cancel_vendor_invoice_draft`
- `record_vendor_payment_draft`, `get_vendor_payment`, `post_vendor_payment`, `apply_vendor_payment`, `vendor_statement`

Mutation tools with a `request` argument use the same typed payloads described above. Read tools accept
individual documented parameters. Tools publish structured output and read-only/destructive/idempotency
hints. Hints and descriptions are not enforced human approval: a trusted caller must still choose an explicit
post/payment action. No tool silently chains draft creation into posting or payment.

The endpoint rejects non-loopback hosts/connections and browser Origin/Sec-Fetch requests to reduce DNS
rebinding and cross-site request risk. It does not use browser cookies as authority, enables no CORS or legacy
SSE, and is disabled outside Development. It is denied until engine bootstrap completes. This is still permissive trusted-local tooling with an explicit `trusted-local-mcp` audit identity, **not browser authentication or production agent permissions**. See [authentication boundaries](authentication.md).
Unexpected failures are sanitized by the SDK; expected validation/conflict failures are tool errors, not success.

## Configuration/FDD and future email capture

No new business policy, provider, feature toggle, default posting account or configuration key is introduced.
Expense codes are reviewed transaction data, not questionnaire answers. AP and Cash use the existing
Purchasing mappings; vendor term defaults use the existing payment-terms-and-credit setup/FDD. There is no
purchasing-posting FDD definition to silently change or claim as implemented. Receipt-invoice charge FDD
remains independent; its freight/tax roles are not prerequisites for these bills.

Later email/OCR ingestion can resolve a known vendor, propose expense coding and submit a stable draft
request through the same operation/API/MCP contract. Source storage, extraction confidence, attachment
retention, duplicate-message handling and human review need their own design; none are implemented here.

## Deployment and verification

Migration `20261115231249_StandaloneExpenseBills` is required. Review/apply it using the existing migration
runner (for example `mise run db:migrate` against the intended local database), then restart the Web host.
No running company database is automatically migrated or seeded by this feature. Downgrade refuses to
remove retained expense bills/lines; it never fabricates PO identities.

Tests cover domain accounting, precision and eligibility, duplicate/retry identity, cancellation/replacement,
permission denial, concurrent retries, order-assigned cash, migrations, UI/API/MCP and CLI. Browser tests in
`vendor-bills.spec.ts` require a migrated disposable database with v23 setup and exercise the full bill → post
→ payment → application flow, both themes at 320/390/768/1440, with and without JavaScript.
