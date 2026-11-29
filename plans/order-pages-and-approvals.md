# Dedicated order pages and explicit approvals

Status: implemented; see execution results below. Existing application databases have not been migrated.

## Confirmed direction

- Keep the single-page Order to Cash and Procure to Pay experiences.
- Add dedicated document maintenance pages for sales orders and purchase orders first.
- Every newly submitted order waits for an explicit human approval action.
- Allow self-approval for this learning app. Record actor evidence, but do not claim separation of duties: the current Web host uses `web-dev` and a permissive development authorizer.
- Invoices, cash receipts, payments and their approval behavior are outside this first pass.

## Current implementation

- `Pages/OrderToCash/Orders/{Index,New,Details}.cshtml[.cs]` and the corresponding `ProcureToPay` pages already provide lists, creation and large combined document/process detail pages.
- Sales offers draft-line changes/removal inline. Purchasing's detail page principally offers adding lines; dedicated maintenance must close this parity gap through supported owner operations.
- `SalesAccounting.SubmitOrder` and `PurchasingAccounting.SubmitPurchaseOrder` currently evaluate policy and immediately accept/reject drafts. This is automatic acceptance, not a human approval control.
- Sales and Purchasing own separate lifecycle models and immutable operation evidence. Their process coordinators own supported command boundaries, transactions, authorization and retries.
- Accepted content is frozen. Billing, fulfillment/receiving and settlement are separate projections and must stay separate.
- `plans/draft-review-post.md` concerns educational cues for accounting documents, not this new order approval lifecycle. Do not extend its scope or suggest posting equals approval.

## 1. Two views of the same order

Proposed routes (to implement and document, not existing routes):

| Purpose | Sales | Purchasing |
| --- | --- | --- |
| Searchable register | `/sales/orders` | `/purchasing/orders` |
| Create draft | `/sales/orders/new` | `/purchasing/orders/new` |
| Document detail | `/sales/orders/{id}` | `/purchasing/orders/{id}` |
| Focused draft editor | `/sales/orders/{id}/edit` | `/purchasing/orders/{id}/edit` |
| Approval queue | `/sales/orders/approvals` | `/purchasing/orders/approvals` |
| Existing process workspace | `/order-to-cash/orders/{id}` | `/procure-to-pay/orders/{id}` |

Preserve existing flow routes, IDs, deep links and inline finance/logistics capabilities. Existing flow collection/new URLs remain usable; avoid a disruptive route migration. Both views link clearly to each other using document numbers and stable UUIDs. Creating through a flow returns to the flow; creating through maintenance returns to the document.

Navigation distinguishes **Documents** (Sales orders/Purchase orders) from **Processes** (Order to Cash/Procure to Pay). Do not add a generic CRUD or workflow framework.

### Registers and document detail

- Bounded server-side search/filter/pagination: document number, partner, order date range and lifecycle; approval queue defaults to pending orders, oldest submission first.
- Rows show document number, customer/vendor, date, total and lifecycle. Include Sales customer PO reference where useful.
- Detail shows header, lines, totals, delivery/terms where applicable, approval state/history and links to downstream records, without embedding all posting and physical operations.
- Pending review shows the exact submitted content, submission actor/time, current checks, and Approve / Return for changes actions. Return requires a reason.
- Keep previews advisory and distinguish current validation from retained decisions.

### Maintenance semantics

- Draft editor provides header maintenance plus add/change/remove lines, with consistent Sales/Purchasing affordances and clear totals. Preserve stock units, supplier links, agreed-price snapshots and existing tax/freight invalidation rules.
- Explicitly define supported editable headers: order date, Sales customer PO reference and existing owner-supported delivery/terms actions. Party identity stays fixed after creation in this slice; correcting a wrong party means cancel and recreate, not silently retarget dependent data.
- Use atomic version-checked saves for a focused header/line edit unit; do not simulate one Save button with independently committing HTTP calls. Reuse existing validation helpers/owner logic rather than duplicating business rules in Razor.
- Only drafts are editable. Pending and accepted content is frozen. Returned orders explicitly revise to Draft before editing.
- No hard-delete order action: Cancel with reason retains identity/history. Draft-line removal uses owner rules and remains blocked where evidence/references require retention.
- Accepted-order amendments, copying orders and bulk approval are deferred.

## 2. Explicit lifecycle and approval semantics

Proposed transitions:

```text
Draft --Submit--> PendingApproval --Approve--> Accepted
                          |
                          +--Return for changes (reason)--> Rejected
Rejected --Revise--> Draft --Submit--> PendingApproval
PendingApproval --Withdraw submission--> Draft
```

Reuse the existing `Rejected` persisted state for returned-for-changes intent, with clear new UI labels and decision evidence. Historical automatic rejections retain their original recorded meaning; do not relabel their history as human decisions. Confirm enum storage/migration requirements before adding `PendingApproval`; never renumber stored enum values.

- Submit validates the current order, freezes submitted content and records immutable submission evidence. Failed checks leave it Draft with a blocked explanation, not a human rejection.
- Approve is separately authorized and rechecks current policy under transaction/locks before accepting. A failed approval check leaves it PendingApproval; it does not become a human rejection or silently auto-return.
- Return for changes is an explicit review decision with reason and no accounting effect.
- Withdraw submission invalidates the current pending review; edits then require a new submission and approval. Check its own resource permission; do not pretend the dev actor proves ownership.
- Cancel continues to enforce existing downstream-document/physical-movement restrictions. Extend permitted source states deliberately to include PendingApproval.
- Existing accepted orders remain accepted; do not retroactively fabricate approvals or block historical fulfillment.
- Revise, close and historical rejection behavior remain valid for existing documents.
- Pending orders cannot ship, receive, prepare invoices or become committed planning supply/demand. Do not block legitimate existing cash/prepayment workflows merely because an order awaits review. Audit allocation, EDI export and other commitment paths individually.
- Approval changes no GL/Stock balances and is not invoice posting, payment authorization or a stock reservation.

Use module-specific Approve/Return/Withdraw commands (Sales and Purchasing own their rules), exposed consistently through operation discovery, previews, history, Web, HTTP and CLI. New Submit semantics must apply across all callers, including import/proposal-created drafts; no hidden auto-approve compatibility path. Document the behavior change and update scripts/tests that currently assume Submit means Accepted.

## 3. Evidence, safety and compatibility

- Retain submission snapshots and reviewer decision receipts atomically with lifecycle changes: actor, timestamp, reason, submitted order version, submission receipt ID, graph identity/version and outcome.
- Every review command includes expected current version and pending submission identity. Reject stale reviews after withdraw/resubmit; do not approve different content through an old browser tab.
- Record the submitted content version separately from the resulting PendingApproval version. Approval references the immutable submission snapshot and verifies the current pending revision.
- Include versions/submission identity in canonical idempotency requests. Same command ID/same request returns original evidence after authorization; reuse with changed content fails.
- Preserve resource-aware read/command authorization, antiforgery, concurrency tokens, whole-operation retries and atomic evidence persistence.
- Update EF guards, lifecycle constraints and module migrations; inspect actual database constraints before choosing migration details. Deploy without resetting existing databases.
- Version graphs when Submit changes meaning; retain earlier definitions verbatim for historical rendering. Add real decision graphs for approval, return and withdrawal. Execution and previews use the same definitions.
- Shared UI/query contracts are acceptable; shared Sales/Purchasing business tables or a generic approval engine are not.
- No configurable thresholds/routing/delegation in this slice: mandatory review is fixed behavior. Include versioned FDD questions/mapping notes for any durable approval setup introduced during implementation; never invent unsupported configuration. Update existing questionnaire guidance where it describes immediate acceptance.

## 4. Implementation sequence

1. **Inventory and contract tests.** Locate every acceptance assumption across domain/persistence, Web action selection/workspaces/Open Work, Warehouse, planning, EDI, HTTP/CLI, import, proposal conversion, fixtures and sample scripts. Capture existing accepted-order behavior before changing it.
2. **Sales lifecycle vertical slice.** Add pending submission, version-checked review commands, evidence and migration; update Submit/preview/history/discovery and downstream guards together. Preserve legacy graphs.
3. **Purchasing lifecycle vertical slice.** Apply the same interaction contract with purchasing-owned supplier/cost/credit checks and receiving protections; retain exact-cost matching behavior.
4. **All adapters and existing flows.** Update API/CLI contracts, action labels, inline review panels, next-step selection and Open Work. Submission stops at review; approval resumes the existing single-page progression without changing order IDs. Surface pending work in appropriate Sales/Purchasing responsibility queues; labels are not security controls.
5. **Dedicated maintenance.** Add document routes, bounded registers, detail/editor pages and missing supported header/PO-line commands. Reuse small record/approval partials and query projections, not the entire large process page model or request forwarding between Razor handlers.
6. **Approval queues and navigation.** Add separate domain queues and review sections on document pages; link into the same review commands from process pages. Clear confirmation names the order and next action.
7. **Documentation and regression.** Update `docs/web-routes.md`, `docs/decision-graphs.md`, process/module READMEs, `docs/glossary.md`, affected FDD definitions/mappings and `AGENT.md` lifecycle descriptions. Follow `voice.md`; never imply production identity or two-person enforcement exists.

Each slice should include its tests rather than deferring safety checks until UI completion. Do not expose mandatory pending orders in an intermediate deployed version without an available review command.

## 5. Verification and acceptance

- Domain tests for both modules: Submit waits; validation failures stay Draft; approval accepts; return requires reason; revise/resubmit; withdraw/resubmit; cancel; accepted content remains frozen.
- PostgreSQL tests: lifecycle constraints, atomic evidence rollback, parent version changes on line edits, retained historical graphs and migration over existing Draft/Accepted/Rejected records.
- Race tests: two reviewers; approve versus return/withdraw/cancel; stale submission identity; changed customer/vendor policy between submission and approval; retry returns original result without duplicate evidence.
- Authorization tests: read versus submit versus approve permissions; denied commands do not disclose order/history. Self-approval succeeds when authorized and is honestly labeled.
- Downstream tests: pending orders cannot allocate/ship/receive/invoice or count as accepted planning commitments; approved orders continue existing partial fulfillment, billing, credit and settlement behavior. No journal/movement is created by approval itself.
- Web/API/CLI tests: no Submit caller bypasses approval; antiforgery/version validation; current queue entries disappear after a decision; filters/pagination remain bounded; invalid edits retain values and stable command IDs; validation failures are not labeled reviewer rejection.
- Document editor tests: header/line updates, PO supplier/cost validation, removal safeguards, Sales freight/tax invalidation, all-or-nothing save, no editing pending/accepted orders and no hard-delete handlers.
- Browser tests in `ClientApp/browser-tests`: create/edit/submit/review/approve from dedicated pages, then continue the same record in each existing process workspace. Exercise return/revise/resubmit and stale tabs; check keyboard/mobile layouts and both directions of document/process links.
- Run `dotnet build derp.slnx`, targeted Sales/Purchasing/Accounting/Web/CLI/Migrations suites and relevant browser tests using available PostgreSQL infrastructure. Report unavailable infrastructure and pre-existing failures rather than resetting databases or repairing unrelated work.

## Working-tree constraint

The repository already has extensive unrelated in-progress warehouse changes across these modules and tests. Implementation preserves that work; do not reset or attribute the entire working-tree diff to this feature. Only isolated, disposable test databases were migrated for verification.

## Execution results

Implemented:
- Dedicated Sales/Purchasing registers, creation, details, atomic header/line editors and approval queues.
- Shared review presentation on the existing single-page process workspaces; successful inline review returns to the same workspace.
- PendingApproval appended as value 5; existing state values and historical submission graph definitions retained.
- Version/submission-fenced Approve, Return and Withdraw commands, current-policy rechecks, immutable evidence and authorization on retries.
- Named API/CLI commands, discovery/previews/history, Open Work queues and pending-order funding support.
- Two module-owned constraint migrations; Down refuses pending orders rather than rewriting them.
- Current-policy approval evidence, pre-submission content version, exact submission references, stale-tab protection and no second-person claim.
- Documentation/glossary updates; fixed mandatory review introduces no new configurable policy or questionnaire answers.

Verification:
- Full solution build passed; two existing nullable warnings in Web tests.
- Full accounting regression: 223 passed before the additional safety cases; latest focused approval/editor suite: 14 passed, including review rollback, denied retries, races and migration round trips.
- Full Web regression: 635 passed; latest focused document/Open Work/availability checks: 13 passed, including the two additional API cases.
- Targeted CLI lifecycle/posting/help regression: 57 passed. Broader CLI run also encountered two data-loader count assertions (expected 63 changes, actual 64); these were left unchanged rather than changing unrelated loader work.
- Sales/Purchasing unit suites: 20/13 passed. Migration suite: 7 passed.
- Playwright: 10 passed, covering Sales/Purchasing at 390/1440 widths in light/dark and with JavaScript disabled; actual editor staging, return/revise/resubmit and approval in the original process route.
- Browser testing caught and fixed an ambient Rows-handler issue on the editor Save form. Screenshots were inspected; no page overflow or nested forms.
- Idempotent migration SQL generated under /tmp/derp-order-approval-sql; git diff --check passed.
- Application databases were not migrated. Browser verification used only derp_order_approval_browser_20261129, created for this task and removed after verification.

Scope notes:
- No order hard-delete endpoint, bulk approval, accepted amendments, threshold/routing configuration, real login or enforced separation of duties.
- Existing invoices/receipts/payments retain their prior accounting draft/post semantics.

