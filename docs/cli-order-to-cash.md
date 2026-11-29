# Exercise order-to-cash from the CLI

> Order approvals: new submissions now wait in PendingApproval for an explicit review decision.
> Focused document/editor/approval pages supplement the retained single-page process workspaces.
> See [order documents and approval](order-approvals.md) for commands, concurrency and deployment notes.
> Historical accepted orders and rejection receipts are not rewritten.


Warehouse/bin cutover: see [Warehouse management](warehouse-management.md) for explicit bin selection, allocation-required shipping, split-bin receiving and current CLI/HTTP payloads. Plan SO/PO lines by warehouse first. `ship` consumes grants; use `allocate-and-ship` for the atomic quick path. Quantities belong to bins, not facility UUIDs. An omitted CLI bin selects the designated default; invalid explicit bins never fall back.

This walkthrough sells ten widgets at $10: ship six, invoice six, collect/apply
$20, then finish shipping, billing and settlement. Commands call
`DERP.OrderToCash.SalesAccounting`; they do not post entities or patch status directly.

Use a disposable local development database with current migrations applied.
The CLI never starts PostgreSQL, migrates, seeds, charges a card or contacts a bank.
It is trusted direct-database administration with an explicitly permissive local
authorizer. Actor labels provide auditing, not authentication or permissions.

## 1. Masters, stock and account mappings

Set your chosen database and actor:

```sh
export ConnectionStrings__Derp='Host=localhost;Port=54329;Database=derp_test;Username=derp;Password=derp'
export DERP_ACTOR='dru'

mise run cli -- customer create --number ACME --name 'Acme Corporation'
mise run cli -- item create --number WIDGET --name Widget --standard-price 12.50 --stocking-unit EA
mise run cli -- warehouse create --code MAIN --name 'Main stockroom'

mise run cli -- gl account create 1100 --name 'Accounts receivable' --type Asset
mise run cli -- gl account create 4000 --name 'Sales revenue' --type Revenue
mise run cli -- gl account create 1000 --name Cash --type Asset
mise run cli -- config set Sales:Accounts:Receivables --value 1100
mise run cli -- config set Sales:Accounts:Revenue --value 4000
mise run cli -- config set Sales:Accounts:Cash --value 1000
```

Reuse existing masters/accounts rather than recreating duplicates. **For shipping,
receive at least ten WIDGET into MAIN first**, for example through the
[purchase-to-pay CLI walkthrough](cli-purchase-to-pay.md). Its six-unit and four-unit
receipts leave ten units available if nothing else has issued them. Merely creating
an item/warehouse or billing a customer does not create stock. Current on-hand,
not reconstructed historical availability, governs shipping.

Alternatively, for a **quantity-only local exercise**, seed opening stock through
Stock's supported boundary (no PO receipt/accrual journal is created):

```sh
OPENING_STOCK_ID=$(uuidgen)
mise run cli -- stock receive --id "$OPENING_STOCK_ID" --item WIDGET --warehouse MAIN --quantity 10 --date 2026-10-20 --reason 'Opening stock for sales exercise'
mise run cli -- stock on-hand --item WIDGET --warehouse MAIN
```

Do not seed twice if the purchasing walkthrough already supplied these quantities.

The three account mappings are CLI-host configuration values containing exact,
case-sensitive GL **public account numbers**, not UUIDs or domain setup tables.
`AccountingAccounts` remains the process coordinator's explicit input. Receivables
and Cash must be distinct active asset accounts; Revenue must be a distinct active
revenue account. Keep the control account consistent across workflow instances and
existing documents; changing configuration does not reclassify past journals.

Both `sales` and `ar` accept `--ar-account`, `--revenue-account`, `--cash-account`
overrides and optional `--environment Test` for database account mappings. Flags
win; otherwise active environment values override active global values. Environment
names are case-sensitive and never inferred from host environment variables. Blank
values are real overrides and fail validation, not requests for fallback. Plain
inquiry, order entry/shipping, invoice preparation/cancellation, cash drafts and
applications need no mapping. Posting, invoice validate and reconciliation do.

## 2. Enter and submit the sales order

Generate and retain each ID **before** its command. The following creates new
intentions; do not rerun `uuidgen` when retrying an ambiguous result.

```sh
SO_ID=$(uuidgen)
CREATE_COMMAND=$(uuidgen)
ADD_LINE_COMMAND=$(uuidgen)
SUBMIT_COMMAND=$(uuidgen)

mise run cli -- sales order create --id "$SO_ID" --command-id "$CREATE_COMMAND" --customer ACME --date 2026-10-20
mise run cli -- sales order add-line "$SO_ID" --command-id "$ADD_LINE_COMMAND" --item WIDGET --quantity 10 --unit-price 10
mise run cli -- sales order show "$SO_ID" --json
```

Copy the line UUID from `lines` (not the order UUID or generated order number):

```sh
LINE_ID='<copy line UUID here>'
mise run cli -- sales order actions "$SO_ID"
mise run cli -- sales order submit "$SO_ID" --command-id "$SUBMIT_COMMAND"
# Submission waits for review. Copy the current version from show:
mise run cli -- sales order show "$SO_ID" --json
ORDER_VERSION='<copy current version UUID here>'
APPROVE_COMMAND="$(uuidgen)"
mise run cli -- sales order approve "$SO_ID" --command-id "$APPROVE_COMMAND" --version "$ORDER_VERSION" --submission "$SUBMIT_COMMAND"
```

Order entry and acceptance have no GL effect. Price is explicitly agreed on the
order, not silently read from the item's current standard selling price. Accepted
commercial content is frozen; `change-line` only edits Draft orders. Rejected
orders can `revise` back to Draft. `cancel` requires a reason and no active invoices
or shipments.

Optional logistics are maintained independently, even after acceptance:

```sh
SCHEDULE_COMMAND=$(uuidgen)
mise run cli -- sales order preview-schedule "$SO_ID" --line "$LINE_ID" --warehouse MAIN --need-date 2026-10-20
mise run cli -- sales order schedule "$SO_ID" --command-id "$SCHEDULE_COMMAND" --line "$LINE_ID" --warehouse MAIN --need-date 2026-10-20
```

Scheduling does not reserve stock or implicitly select shipping quantities.

## 3. Ship six

```sh
printf '[{"orderLineId":"%s","warehouse":"MAIN","quantity":6}]\n' "$LINE_ID" > ship-six.json
SHIPMENT_ID=$(uuidgen)

mise run cli -- sales order preview-ship "$SO_ID" --date 2026-10-20 --file ship-six.json
mise run cli -- sales order ship "$SO_ID" --id "$SHIPMENT_ID" --date 2026-10-20 --file ship-six.json
mise run cli -- sales shipment show "$SHIPMENT_ID"
mise run cli -- sales order fulfillment "$SO_ID"
```

Shipping immediately commits the immutable shipment, Stock issues and retained
operation evidence in one transaction. There is no shipment draft. Shipping is
**quantity-only**: it does not post Inventory expense/COGS or any GL journal.
Stocking units are retained; no quantity conversion is implied. Multiple selections
may span lines/warehouses; each line/warehouse pair must be unique.

`--file -` reads stdin. Required properties are strict; unknown properties, missing
fields, nulls and empty arrays fail. Preview is advisory, reserves nothing and
rechecks nothing on your behalf after returning; execution evaluates again.

## 4. Invoice six, independently of shipping

Billing uses sales order lines, not shipment or Stock movement lines. Omit `--file`
to bill all remaining unreserved order quantities, even if not yet shipped. Supply
an explicit selection to bill six now:

```sh
printf '[{"orderLineId":"%s","quantity":6}]\n' "$LINE_ID" > bill-six.json
INVOICE_ID=$(uuidgen)

mise run cli -- ar invoice preview-prepare --order "$SO_ID" --file bill-six.json
mise run cli -- ar invoice prepare --id "$INVOICE_ID" --order "$SO_ID" --date 2026-10-20 --due 2026-11-19 --file bill-six.json
mise run cli -- ar invoice validate "$INVOICE_ID"
mise run cli -- ar invoice post "$INVOICE_ID" --date 2026-10-20
mise run cli -- ar invoice show "$INVOICE_ID"
```

Preparing reserves quantities but does not create a receivable or GL. Posting the
$60 invoice debits AR and credits Revenue. Drafts and posted invoices both reserve
order quantities. `preview-cancel` / `cancel` releases a draft's reservations while
retaining it; cancellation requires a new `--command-id` and `--reason`. Posted
invoices cannot be cancelled, edited or unposted.

Previews reflect **only the coordinator's existing checks**: preview-prepare checks
state/selections/available quantities, not invoice/due dates; validate checks
state/total/accounts, not accounting dates. They are not promises of full posting
validation. The existing sales coordinator has no posting-date chronology or fiscal
period policy; use sensible dates. Applications do enforce dates on/after both
posted accounting dates. No new date policy is invented by this CLI.

## 5. Collect and apply $20

```sh
RECEIPT_ID=$(uuidgen)
APPLICATION_ID=$(uuidgen)

mise run cli -- ar receipt create --id "$RECEIPT_ID" --customer ACME --date 2026-10-20 --amount 20 --reference 'Bank transfer'
mise run cli -- ar receipt post "$RECEIPT_ID" --date 2026-10-20
mise run cli -- ar customer statement ACME --as-of 2026-10-20
mise run cli -- ar receipt apply "$RECEIPT_ID" --id "$APPLICATION_ID" --invoice "$INVOICE_ID" --amount 20 --date 2026-10-20
mise run cli -- ar receipt applications "$RECEIPT_ID"
mise run cli -- ar invoice applications "$INVOICE_ID"
mise run cli -- ar customer statement ACME --as-of 2026-10-20
mise run cli -- ar reconcile --as-of 2026-10-20
```

Cash-receipt posting debits Cash $20 / credits AR $20. Before application the
statement shows a $60 invoice and $20 unapplied receipt, net $40. After application
it shows the invoice with $40 remaining and no unapplied receipt. Applying cash
creates **no additional journal**. AR reconciliation should show subledger $40,
GL $40, difference $0. A posted unapplied receipt already reduces net AR.

There is no receipt-posting or application preview API in the current coordinator,
so the CLI does not expose misleading `receipt validate` / `preview-apply` commands.
Use document inquiry and statements; execution enforces the actual domain rules.

## 6. Finish shipping, billing and settlement

```sh
printf '[{"orderLineId":"%s","warehouse":"MAIN","quantity":4}]\n' "$LINE_ID" > ship-four.json
FINAL_SHIPMENT_ID=$(uuidgen)
FINAL_INVOICE_ID=$(uuidgen)
CLOSE_COMMAND=$(uuidgen)

mise run cli -- sales order ship "$SO_ID" --id "$FINAL_SHIPMENT_ID" --date 2026-10-20 --file ship-four.json
mise run cli -- ar invoice prepare --id "$FINAL_INVOICE_ID" --order "$SO_ID" --date 2026-10-20 --due 2026-11-19
mise run cli -- ar invoice post "$FINAL_INVOICE_ID" --date 2026-10-20
mise run cli -- sales order close "$SO_ID" --command-id "$CLOSE_COMMAND"
mise run cli -- sales order fulfillment "$SO_ID"
mise run cli -- sales order lineage "$SO_ID"
```

Closing requires full shipping and posted invoicing with no invoice drafts, **not
payment**. At this point $80 remains owed: $40 on each invoice. Finish with one
$80 receipt and two applications:

```sh
FINAL_RECEIPT_ID=$(uuidgen)
FIRST_FINAL_APPLICATION=$(uuidgen)
SECOND_FINAL_APPLICATION=$(uuidgen)
mise run cli -- ar receipt create --id "$FINAL_RECEIPT_ID" --customer ACME --date 2026-10-20 --amount 80 --reference 'Final bank transfer'
mise run cli -- ar receipt post "$FINAL_RECEIPT_ID" --date 2026-10-20
mise run cli -- ar receipt apply "$FINAL_RECEIPT_ID" --id "$FIRST_FINAL_APPLICATION" --invoice "$INVOICE_ID" --amount 40 --date 2026-10-20
mise run cli -- ar receipt apply "$FINAL_RECEIPT_ID" --id "$SECOND_FINAL_APPLICATION" --invoice "$FINAL_INVOICE_ID" --amount 40 --date 2026-10-20
mise run cli -- ar customer statement ACME --as-of 2026-10-20
mise run cli -- ar reconcile --as-of 2026-10-20
mise run cli -- sales order lineage "$SO_ID"
mise run cli -- gl trial-balance --as-of 2026-10-20
```

The customer balance should be zero, reconciliation difference zero and settlement
`Settled`. These are recorded accounting operations, not electronic collections.

## IDs, evidence and boundaries

- `sales order create` takes distinct document `--id` and `--command-id` inputs.
  Edits, scheduling, lifecycle and draft cancellation use `--command-id`. Shipping,
  invoice preparation, cash-receipt creation and applications use retained `--id`.
  Master references use normalized public keys; document/line references use UUIDs.
- Unlike purchase-to-pay, `ar invoice post` and `ar receipt post` replay by document
  UUID plus accounting date, **without a separate command ID**. Same date returns
  the existing journal; another date fails. Invoice/receipt UUIDs must not collide,
  since they share the `receivables` journal source namespace.
- Order-command/shipment/preparation evidence checks request and actor on replay.
  Cash-receipt creation and application replay check document parameters, not the
  original actor. Posting replay is document/date-based, not actor-bound. Every
  mutation still requires a valid current audit label. Do not claim uniform
  actor-bound idempotency across all sales operations.
- Lifecycle decisions, including blocked/rejected outcomes, are retained by the
  sales coordinator and may advance the order version. Retrying that same command
  replays the retained outcome, even after facts change; use a **new** command ID
  for a new intention after fixing blockers. Previews themselves never write.
- Blocked/rejected operations and previews emit their decision result on stdout
  and exit 2. Missing records exit 3. Other handled errors use stderr and existing
  CLI exit codes. JSON is available via `--json`; text is rendered without markup.
- `sales order history` retains order-command evidence; lineage shows billing and
  settlement links, while fulfillment shows schedules, shipment/Stock links and
  independent shipping progress. Receipt creation/posting have document audit
  metadata, not a fabricated separate command-history API.
- Statements/reconciliation use inclusive accounting/application dates. Current
  lineage/fulfillment are not as-of reports. Manual GL control postings may cause
  reconciliation differences; a balanced trial balance alone is not proof of AR
  reconciliation.
- No tax, COGS, reservations, returns, credits, reversals, unapplication, multicurrency,
  bank transmission or HTTP endpoints are added. Billing remains the current
  untaxed service-revenue model even when quantity-only shipping is exercised.
