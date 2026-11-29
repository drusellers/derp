# Exercise purchase-to-pay from the CLI

> Order approvals: new submissions now wait in PendingApproval for an explicit review decision.
> Focused document/editor/approval pages supplement the retained single-page process workspaces.
> See [order documents and approval](order-approvals.md) for commands, concurrency and deployment notes.
> Historical accepted orders and rejection receipts are not rewritten.


Warehouse/bin cutover: see [Warehouse management](warehouse-management.md) for explicit bin selection, allocation-required shipping, split-bin receiving and current CLI/HTTP payloads. Plan SO/PO lines by warehouse first. `ship` consumes grants; use `allocate-and-ship` for the atomic quick path. Quantities belong to bins, not facility UUIDs. An omitted CLI bin selects the designated default; invalid explicit bins never fall back.

This walkthrough buys ten widgets at $5, receives six, posts a $30 vendor invoice,
pays/applies $20, then completes receiving and invoicing. It exercises the existing
`PurchasingAccounting` boundary, not direct entity posting or status updates.

Use a **disposable local development database**. Commands do not automatically
create databases, apply migrations, start PostgreSQL, seed records or contact a bank.
This is a trusted direct-database administration tool; the actor is an audit label,
not authentication. Its explicitly permissive local workflow authorizer is not a
remote-user security policy.

## 1. Prepare the database and masters

Start PostgreSQL and apply migrations to your chosen database using the existing
[migration instructions](database-migrations.md). Set these in your shell, for example:

```sh
export ConnectionStrings__Derp='Host=localhost;Port=54329;Database=derp_test;Username=derp;Password=derp'
export DERP_ACTOR='dru'

mise run cli -- vendor create --number SUPPLY --name 'Widget Supply'
mise run cli -- item create --number WIDGET --name Widget --standard-price 12.50 --stocking-unit EA
mise run cli -- warehouse create --code MAIN --name 'Main stockroom'

mise run cli -- gl account create 1200 --name Inventory --type Asset
mise run cli -- gl account create 2100 --name 'Received not invoiced' --type Liability
mise run cli -- gl account create 2000 --name 'Accounts payable' --type Liability
mise run cli -- gl account create 1000 --name Cash --type Asset

mise run cli -- config set Purchasing:Accounts:Inventory --value 1200
mise run cli -- config set Purchasing:Accounts:ReceivedNotInvoiced --value 2100
mise run cli -- config set Purchasing:Accounts:Payables --value 2000
mise run cli -- config set Purchasing:Accounts:Cash --value 1000
```

Reuse existing masters/accounts rather than recreating duplicates. The item's
standard price is a **selling-price default**, not the agreed PO cost.

Account mappings store exact GL **public account numbers**, not UUIDs. Posting and
posting previews require four distinct active accounts with the types shown above.
Reconciliation validates the same mapping. Keep it consistent across all documents;
changing the control account later does not move existing GL entries.

`purchasing` and `ap` accept recursive overrides `--inventory-account`,
`--rni-account`, `--ap-account`, `--cash-account`. Flags override database mappings.
`--environment Test` selects active environment-specific mapping values with global
fallback, matching the database provider. Names are case-sensitive; environment is
not inferred from host variables. Empty values do not fall back. These groups do
not load YAML or host environment-variable/command-line configuration providers.
Plain document inquiry, PO entry, invoice preparation, payment drafts and
applications do not require account mappings. No accounts are silently seeded.

## 2. Create, inspect and submit a PO

Generate and **retain** IDs before each new intention. The following is for a new
run, not a retry: do not regenerate IDs after an ambiguous response.

```sh
PO_ID=$(uuidgen)
ADD_LINE_COMMAND=$(uuidgen)
SUBMIT_COMMAND=$(uuidgen)

mise run cli -- purchasing order create --id "$PO_ID" --vendor SUPPLY --date 2026-10-20
mise run cli -- purchasing order add-line "$PO_ID" --command-id "$ADD_LINE_COMMAND" --item WIDGET --quantity 10 --unit-cost 5
mise run cli -- purchasing order show "$PO_ID" --json
```

Copy the line's `id` from `lines` (not the order's header ID):

```sh
LINE_ID='<copy line UUID here>'
mise run cli -- purchasing order actions "$PO_ID"
mise run cli -- purchasing order submit "$PO_ID" --command-id "$SUBMIT_COMMAND"
# Submission waits for review. Copy the current version from show:
mise run cli -- purchasing order show "$PO_ID" --json
ORDER_VERSION='<copy current version UUID here>'
APPROVE_COMMAND="$(uuidgen)"
mise run cli -- purchasing order approve "$PO_ID" --command-id "$APPROVE_COMMAND" --version "$ORDER_VERSION" --submission "$SUBMIT_COMMAND"
```

PO entry, submission and approval create **no GL postings**. Empty/ineligible submissions
are blocked with exit 2 and remain Draft. Explicit review can return a submitted order for changes with a reason. Use `revise` to return a
rejected PO to Draft. Accepted commercial content is frozen; `change-line` is
Draft-only.

## 3. Preview and receive six widgets

Receiving input is a strict JSON array. It supports multiple order lines and
warehouses; warehouses use public codes, order lines use UUIDs. Each line/warehouse
pair must be unique. Unknown properties, missing required fields, nulls and empty
arrays fail rather than posting a different selection.

```sh
printf '[{"orderLineId":"%s","warehouse":"MAIN","quantity":6}]\n' "$LINE_ID" > receipt-six.json

mise run cli -- purchasing order preview-receive "$PO_ID" --date 2026-10-20 --file receipt-six.json

RECEIPT_ID=$(uuidgen)
mise run cli -- purchasing order receive "$PO_ID" --id "$RECEIPT_ID" --date 2026-10-20 --file receipt-six.json
mise run cli -- purchasing receipt show "$RECEIPT_ID"
mise run cli -- purchasing order lineage "$PO_ID"
mise run cli -- purchasing reconcile-receiving --as-of 2026-10-20
```

`--file -` reads stdin instead. **Receive immediately posts**, atomically:

- Six units into Stock at MAIN, with immutable movement IDs on receipt lines.
- Debit Inventory $30 / credit Received-not-invoiced $30.
- Purchase receipt, command evidence and the updated PO aggregate version.

The accrual reconciliation should show subledger $30, GL $30, difference $0.
There is no receipt draft. Preview reserves nothing; execution checks again.

## 4. Prepare and post the vendor invoice

Without `--file`, prepare selects all unreserved **received** quantities, not all
ordered quantities. Drafts reserve receipt quantities/value. Invoice input is
optional: `[{"receiptLineId":"<receipt-line UUID>","quantity":2}]` selects a split.
Explicit empty input is invalid, never shorthand for all remaining.

```sh
INVOICE_ID=$(uuidgen)
INVOICE_POST_COMMAND=$(uuidgen)

mise run cli -- ap invoice preview-prepare --order "$PO_ID" --vendor-invoice V-100 --date 2026-10-20 --due 2026-11-19
mise run cli -- ap invoice prepare --id "$INVOICE_ID" --order "$PO_ID" --vendor-invoice V-100 --date 2026-10-20 --due 2026-11-19
mise run cli -- ap invoice validate "$INVOICE_ID" --date 2026-10-20
mise run cli -- ap invoice post "$INVOICE_ID" --command-id "$INVOICE_POST_COMMAND" --date 2026-10-20
mise run cli -- ap invoice show "$INVOICE_ID"
mise run cli -- purchasing received-not-invoiced --as-of 2026-10-20
```

Posting debits Received-not-invoiced $30 / credits AP $30. The invoice uses retained
receipt costs, not today's item selling price. The accrual balance is now $0.
Vendor invoice number `V-100` is separate from DERP's generated invoice number.

To correct an unposted draft, `ap invoice preview-cancel` / `cancel` retains it and
releases reservations; cancel requires `--command-id` and `--reason`. Posted
invoices cannot be cancelled, edited or unposted.

## 5. Record, post and apply $20

```sh
PAYMENT_ID=$(uuidgen)
PAYMENT_POST_COMMAND=$(uuidgen)
APPLICATION_ID=$(uuidgen)

mise run cli -- ap payment create --id "$PAYMENT_ID" --vendor SUPPLY --date 2026-10-20 --amount 20 --reference 'Bank transfer'
mise run cli -- ap payment validate "$PAYMENT_ID" --date 2026-10-20
mise run cli -- ap payment post "$PAYMENT_ID" --command-id "$PAYMENT_POST_COMMAND" --date 2026-10-20
mise run cli -- ap vendor statement SUPPLY --as-of 2026-10-20
mise run cli -- ap payment preview-apply "$PAYMENT_ID" --invoice "$INVOICE_ID" --amount 20 --date 2026-10-20
mise run cli -- ap payment apply "$PAYMENT_ID" --id "$APPLICATION_ID" --invoice "$INVOICE_ID" --amount 20 --date 2026-10-20

mise run cli -- ap vendor statement SUPPLY --as-of 2026-10-20
mise run cli -- ap reconcile --as-of 2026-10-20
mise run cli -- purchasing order lineage "$PO_ID"
mise run cli -- gl trial-balance --as-of 2026-10-20
```

Posting debits AP $20 / credits Cash $20. **Application creates no additional GL
entry**. Before application the statement shows a $30 open invoice and $20
unapplied payment, net $10. After application it shows a $10 open invoice and no
unapplied payment. AP reconciliation should show $10 on both sides and $0 difference.
These commands record accounting only; they do not transmit payments.

## 6. Complete the PO independently of settlement

```sh
printf '[{"orderLineId":"%s","warehouse":"MAIN","quantity":4}]\n' "$LINE_ID" > receipt-four.json
REMAINDER_RECEIPT_ID=$(uuidgen)
REMAINDER_INVOICE_ID=$(uuidgen)
REMAINDER_POST_COMMAND=$(uuidgen)
CLOSE_COMMAND=$(uuidgen)

mise run cli -- purchasing order receive "$PO_ID" --id "$REMAINDER_RECEIPT_ID" --date 2026-10-20 --file receipt-four.json
mise run cli -- ap invoice prepare --id "$REMAINDER_INVOICE_ID" --order "$PO_ID" --vendor-invoice V-101 --date 2026-10-20 --due 2026-11-19
mise run cli -- ap invoice post "$REMAINDER_INVOICE_ID" --command-id "$REMAINDER_POST_COMMAND" --date 2026-10-20
mise run cli -- purchasing order close "$PO_ID" --command-id "$CLOSE_COMMAND"
mise run cli -- purchasing order lineage "$PO_ID"
mise run cli -- ap vendor statement SUPPLY --as-of 2026-10-20
mise run cli -- purchasing reconcile-receiving --as-of 2026-10-20
mise run cli -- ap reconcile --as-of 2026-10-20
```

The PO can close once fully received and posted-invoiced, with no invoice drafts,
**even though $30 remains unpaid**. Post another $30 payment and apply $10 to the
first invoice and $20 to the second to finish settlement. The same payment can
settle multiple invoices, and each application needs its own retained `--id`.

## Discovery, IDs, dates and failure behavior

- `mise run cli -- purchasing --help`, `purchasing order --help`, `ap invoice --help`
  and `ap payment --help` work offline. Lists support stable pagination and status
  filters. Invoices/payments also support `--vendor`.
- Master references use normalized public vendor/item/warehouse keys. Document,
  line and command references are UUIDs, not generated document numbers. GL account
  numbers are exact, case-sensitive public keys.
- New PO/receipt/invoice/payment/application `--id` also identifies its creation
  command. Editing, transitions, posting and cancellation use a separate
  `--command-id`. There are no silently generated retry IDs.
- Replay the **same ID, request, resource and actor** after an ambiguous result.
  Changing them is an error. Posting with a new command ID after a successful post
  is blocked, not a harmless retry. The workflow owns bounded whole-transaction
  retries for recognized concurrency failures; the CLI adds no retries of its own.
- Dates use `yyyy-MM-dd`; quantity/cost flags use an invariant decimal point, up to
  four decimal places. Amounts use two decimal places. There is no implicit rounding
  of input. Receipt extensions/matching use the domain's retained-value rules.
- Previews are read-only, advisory and need no actor. Blocked/denied/rejected
  previews and blocked commands emit their decision evaluation on stdout and exit 2.
  Failed submission validation leaves the order Draft. Returned-for-changes decisions are separate retained review receipts. Other handled
  errors use stderr and the existing CLI exit codes. Missing documents exit 3.
- Read current traces with `purchasing order history`, `ap invoice history` and
  `ap payment history`. Lineage is current provenance; reconciliations/statements
  are as-of accounting/application-date reports, not posting-time reports.
- There are no returns, price variances, taxes, bank transmission, unapplication,
  reversals, service/non-PO invoices, full costing, or valued issues/COGS. Receipt
  accrual GL is not reconciliation of every kind of Stock activity. Requisitions,
  configurable sourcing and approval-routing workflows are not invented by this CLI; order approval uses the shared explicit review boundary.
