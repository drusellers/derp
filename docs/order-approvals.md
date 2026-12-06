# Order documents and explicit approval

Sales and purchase orders have two views of the same stable record:

| | Sales | Purchasing |
| --- | --- | --- |
| Register | /sales/orders | /purchasing/orders |
| Create draft | /sales/orders/new | /purchasing/orders/new |
| Document | /sales/orders/{id} | /purchasing/orders/{id} |
| Draft editor | /sales/orders/{id}/edit | /purchasing/orders/{id}/edit |
| Approval queue | /sales/orders/approvals | /purchasing/orders/approvals |
| Full process | /order-to-cash/orders/{id} | /procure-to-pay/orders/{id} |

The Order documents navigation group provides focused maintenance and review. The existing
Order to Cash / Procure to Pay workspaces retain inline funding, physical movement and billing.
Review panels in those workspaces use the same review commands and return to the same workspace.

## Lifecycle

```text
Draft → Submit → PendingApproval → Approve → Accepted
                       ├→ Return for changes (reason) → Rejected → Revise → Draft
                       └→ Withdraw submission → Draft
```

Submission validates and freezes commercial content; it no longer immediately accepts an order.
Failed validation leaves it Draft (blocked), not human-rejected. Approval separately rechecks current
customer/vendor eligibility, lines, sourcing, tax readiness where applicable and credit.
A failed approval leaves the order pending. Return for changes requires a reason.
Historical automatic rejections keep their original receipt/graph meaning.

Only drafts can be edited. The focused editor saves header/line changes atomically against the
aggregate version, including PO line removal/change. Party identity stays fixed after creation.
A scheduled line or a Sales line with retained tax evidence cannot be removed. Sales line/date
changes invalidate applicable current tax; date changes also clear the current freight reference,
retaining immutable calculation evidence. Recheck delivery, freight and tax in the process workspace.
Cancellation retains the order; there is no hard-delete order endpoint.

Pending orders are not accepted commitments for Stock allocation, shipping, receiving, invoicing
or accepted planning supply/demand. Existing proposal-owned draft-intent handling is unchanged.
Cash can still be recorded, posted and assigned; funding is neither approval nor invoice settlement.
Approval creates no GL journal or Stock movement and does not reserve stock.

## Identity and review evidence

Self-approval is allowed. The Web host still uses a shared development actor and permissive
authorizer; this is not production authentication or enforced separation of duties.
Operation permissions remain independently checked at the resource boundary.

Each review carries a stable command UUID, expected current order version and the exact submission
receipt UUID. Withdraw/resubmit makes an old review stale. Concurrent review actions have one winner.
Submission and decisions retain actor/time, versioned graph, exact content evidence and outcome in
the existing immutable module-owned receipt tables. Submit records the pre-submission content version;
review requests reference the immutable submission. History is not recomputed against today's masters.
Successful exact retries return the original receipt, but are still authorized.

## API and CLI

Antiforgery-protected JSON commands live under /api/oms/sales/orders/{id} and
/api/pms/purchasing/orders/{id}:

- POST /submit: commandId, expectedVersion.
- POST /approve, /return, /withdraw: commandId, expectedVersion, submissionId; return also requires reason.
- GET /actions and /history: separately authorized read-only inspection.
- PUT /draft: commandId, expectedVersion, date, lines; Sales also accepts customerReference.
  Lines carry optional existing id, itemId, quantity and explicit price (agreed unit cost for PO lines).

CLI: sales order / purchasing order have submit, approve, return and withdraw.
Submit now waits for review. Get the submission receipt and current version from submit output,
show and history; never invent a submission UUID. Review example:

```sh
derp sales order approve ORDER_UUID --command-id COMMAND_UUID --version CURRENT_VERSION --submission SUBMISSION_RECEIPT_UUID
derp purchasing order return ORDER_UUID --command-id COMMAND_UUID --version CURRENT_VERSION --submission SUBMISSION_RECEIPT_UUID --reason "Correct quantities"
```

Imports/proposal conversion continue creating drafts; no interface silently auto-approves.
Existing accepted orders remain accepted without fabricated approval receipts.

## Setup and deployment

Mandatory review is fixed behavior in this slice. No threshold, routing or separation-of-duties
configuration is introduced, and no FDD answers are required to enable approval.
Existing payment/credit and sourcing FDD mappings remain applicable; they do not grant approval.
Do not add arbitrary approval configuration keys or silently upgrade answered questionnaires.

Apply the Sales and Purchasing OrderApprovals migrations through the explicit-target migration runner
before using these screens. They extend the lifecycle constraint to numeric value 5 without renumbering
existing states or rewriting documents/history. Downgrade refuses while orders await review; historical decision receipts are not rewritten. No application host migrates automatically. Never reset an existing database to enable this feature.
