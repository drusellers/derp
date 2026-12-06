# Inline department actions on orders

## Context
Sales and purchase orders currently send users to separate financial documents to fund, post and settle work. The requested experience keeps the order as the workspace: walk down the page, complete contextual department-owned actions inline, then remove resolved action forms and reveal the next work.

## Approach
- Insert contextual accounting action panels on both order detail pages, using established department colors and explicit ownership labels.
- Reuse existing document operations rather than changing accounting rules or inventing a workflow engine.
- Completed forms disappear; durable related-document links/history remain.
- Keep fulfillment, billing and settlement independently tracked; guidance is not execution approval.
- Confirmed: cover the whole financial flow on both orders, keep record/post/assign as explicit successive steps, and recommend the next action without hiding other valid work.
- Existing order handlers redirect invoice preparation to invoice detail; replace this with an order-local review/post step.
- Funding entry currently prepopulates from `sourceOrderId`, but recording creates a partner-level draft and drops order context. Inline continuation must retain the selected document without treating it as assigned funding.
- Confirmed: include inline sales delivery/freight/tax and a durable order-origin reference for newly recorded cash drafts.
- Financial document entities currently have no order-origin field. Add nullable immutable `SourceOrderId` metadata at creation, not a new funding state. Existing documents remain null; do not infer origin from reference text.
- AR/AP already have excluded key-only order mappings and explicit funding tables. Reuse those order references for origin FKs; posting and application rules remain unchanged.

### Workspace behavior
1. Keep identity/status and agreed lines at the top, draft editing and sales delivery/tax adjacent to their content, then logistics and a **Next action** workspace. Keep related records and history below.
2. If the URL selects `Receive`/`Ship` but PREPAY is short, insert the AP/AR funding panel immediately before that blocked operation, with the order number, partner, funded/required/shortfall amounts and why funding is needed. Preserve the requested operation as the return target. Completing funding removes that interstitial and exposes the operation; it never executes fulfillment automatically.
3. The funding panel offers linked draft continuation, eligible existing posted cash, and recording new cash. Prefill the order partner (not editable), shortfall, date and an order reference. Separate **Record draft → Review and post → Assign to order** actions. Posting alone does not satisfy PREPAY; assignment does not settle an invoice. Show all linked drafts clearly if more than one exists; never silently choose an unrelated partner draft.
4. Invoice preparation stays on the order and opens inline review: number, dates, quantities, totals, freight/tax where relevant, then explicit post or cancel-draft. For posted invoices, show remaining balance, eligible posted funds, application amount/date and an explicit apply action. If funds are missing, use the same record/post sequence without unnecessarily assigning funds to the order. Show outstanding invoices individually, with one focused action form at a time.
5. Recommend funding before blocked fulfillment; otherwise retain existing lifecycle/scheduling/fulfillment guidance, while exposing available billing/settlement through **Other available actions**. Do not make billing wait for full fulfillment, and do not hide settlement when an order is closed. Fully received/shipped and billed orders may still be closed independently of settlement. Cancelled orders must not suggest impossible fulfillment, but retain legitimate existing financial work/history.
6. Successful POSTs use redirect-after-post back to the order and a stable workspace anchor, with a concise confirmation naming the document. Completed forms disappear based on freshly loaded facts; summaries, journals and document links remain. No modal, iframe or automatic financial action. Failed POSTs retain their form, fields, document selection, intended operation and command IDs. Selection/navigation stays GET-only.

### Department styling
- Use `ErpRoles` colors and explicit labels: Sales, Purchasing, Planning, Warehouse, Accounts receivable and Accounts payable. AR/AP are the financial owners here, not the separate manual-journal Accounting role.
- Extend the shared decision-action treatment with a role-colored border/header and subtle role-tinted surface using theme-aware semantic tokens. Neutral body text and accessible button/focus contrast remain shared. Apply the same ownership treatment to ordinary order actions, not just funding.
- Color is supplementary to role name/icon and action title. Update operation ownership/process-stage resolution for inline cash, invoice and application actions so the drawer does not keep calling them an order-stage action. Work-as remains a presentation lens, never permission.

### Persistence and execution
- Extend cash-recording operations compatibly (retain existing caller signatures) to accept optional origin. Authorize reading the source order, verify the same customer/vendor and atomically persist origin with the draft. Include origin in duplicate-request matching and retained payment evidence; a replay cannot attach the same UUID to a different order.
- Store nullable `SourceOrderId` on `Receipt`/`Payment`, index it and add restrictive order FKs. Protect origin from later mutation, including draft updates. Migration is additive, with no legacy backfill, assignment, GL entry or configurable policy.
- Origin means “started from this order,” not reserved/assigned cash. It never contributes to funded totals or overrides existing application/assignment eligibility. No new restrictions on partner cash reuse beyond existing business rules.
- Add bounded, authorized order-finance projections in the owning process coordinators for origin drafts, assigned funds, invoice review and application candidates/remaining balances. Require read permission on each exposed order, invoice and cash document; do not leak finance data through raw page-model EF queries. Filter existing funding/application conflicts; command boundaries still recheck eligibility under their existing locks/transactions.
- Keep Razor handlers thin over existing process operations. Share small presentation models/partials and typed handler helpers where useful, not a generic workflow engine. Use separate bound inputs/handlers per action so unrelated required fields do not invalidate a submission.
- Preserve current idempotency contracts: record UUIDs and application/assignment command UUIDs; AP post command UUIDs; AR invoice/receipt posting is already idempotent by document ID plus accounting date. Do not retrofit a new posting contract unnecessarily.
- Retain existing standalone finance and Charges pages as optional inspection/entry routes. Update source-order entry on standalone cash creation to persist origin consistently.

## Files to modify
Paths below are relative to the repo root; new filenames are proposed.

**Order UI and shared presentation**
- `src/hosts/DERP.Web/Pages/{ProcureToPay,OrderToCash}/Orders/Details.cshtml` and `.cshtml.cs`.
- `src/hosts/DERP.Web/Pages/OrderToCash/Orders/Charges.cshtml.cs` and shared delivery/tax partials extracted from `Charges.cshtml`.
- New `src/hosts/DERP.Web/Pages/OrderWorkspace.cs` and `Pages/Shared/_OrderFinancialAction.cshtml` plus focused invoice/funding partials.
- `src/hosts/DERP.Web/Pages/{OperationOwnership,ProcessMap,OperationFailure}.cs` and shared decision-action header/feedback partials as needed for explicit inline operation ownership and finance failures.
- `src/hosts/DERP.Web/wwwroot/css/{roles,tokens,site}.css`; extend existing operation-selection JS only if needed for read-only selection/focus enhancement.
- `src/hosts/DERP.Web/Pages/ProcureToPay/Payments/New.cshtml.cs` and `Pages/OrderToCash/Receipts/New.cshtml.cs` to retain supplied source-order origin.

**Owned persistence and process boundaries**
- `src/subsystems/fms/DERP.Payables/Entities/Payment.cs`, `EntityFramework/PayablesDbContext.cs`.
- `src/subsystems/fms/DERP.Receivables/Entities/Receipt.cs`, `EntityFramework/ReceivablesDbContext.cs`.
- `src/operations/DERP.PurchasingOperations/VendorSettlement.cs` and new `OrderFinanceWorkspace.cs`.
- `src/operations/DERP.SalesOperations/{SalesAccounting,SalesProcess}.cs` and new `OrderFinanceWorkspace.cs`.
- `src/hosts/DERP.Migrations/Migrations/`: new Payables/Receivables origin migrations and their existing context snapshots.

**Tests and documentation**
- New `tests/DERP.Web.Tests/OrderWorkspaceTests.cs`; update affected operation-panel/teaching/ownership/process-drawer/recovery tests.
- `tests/DERP.Accounting.Tests/{SalesAccountingTests,PurchasingAccountingTests,CreditControlTests}.cs` for origin, authorization and retry invariants.
- New `src/hosts/DERP.Web/ClientApp/browser-tests/order-workspace.spec.ts`.
- `docs/ui-design.md`, `docs/database-migrations.md` and relevant AR/AP/process READMEs. No new settings or FDD questionnaire are required: this changes presentation and document provenance, not configuration policy.

## Reuse
- Existing order operation forms, next-step hints, action previews, related records and recorded history.
- `Pages/ProcureToPay/Payments/{New,Details}.cshtml.cs`: `RecordVendorPayment`, `PostVendorPayment`.
- `Pages/OrderToCash/Receipts/{New,Details}.cshtml.cs`: `RecordReceipt`, `PostReceipt`.
- Both `Pages/{ProcureToPay,OrderToCash}/Invoices/Details.cshtml.cs`: post, cancel-draft, apply, dates, remaining balances and review data.
- `Pages/OrderToCash/Orders/Charges.cshtml.cs`: `SetOrderDelivery`, `CalculateOrderTax` and customer address loading.
- `Pages/OperationOwnership.cs`, `Pages/Shared/_DecisionActionHeader.cshtml`, `_RoleBadge.cshtml`, `wwwroot/css/roles.css`: explicit AR/AP ownership and existing department colors. Do not relabel AR/AP as the manual-journal Accounting role.
- `Processes/WebBusinessOperations.cs`: existing sales/purchasing composition and posting setup recovery; inspect exact boundaries next.

## Steps
- [x] Add nullable immutable cash-origin metadata, additive migrations and compatible recording overloads; verify atomic persistence and replay matching.
- [x] Add authorized, bounded order-finance projections and a small fact-derived next-action presentation model for both processes.
- [x] Implement explicit order-local record/post/assign forms and blocked Receive/Ship interstitials; retain return operation and failures.
- [x] Keep invoice preparation on the order; add inline review/post/cancel and per-invoice settlement with record/post cash recovery.
- [x] Bring sales delivery/freight/tax actions inline over the existing boundaries, preserving tax invalidation and accepted-order immutability.
- [x] Integrate top-to-bottom placement, secondary available actions, role colors/labels, process orientation, confirmations and durable related records.
- [x] Update regression tests, add disposable-database end-to-end/browser coverage and document the workflow.

## Verification
- Run `dotnet build` and relevant suites in `tests/DERP.Web.Tests`, `tests/DERP.Accounting.Tests`, AR/AP tests and migration tests using the repository’s disposable-database workflow. Review migration SQL and test both a fresh database and an upgrade with existing null-origin documents. Do not migrate or mutate the live localhost company during verification.
- PREPAY PO and SO: start with explicit blocked Receive/Ship URL → record draft → reload/new session resumes linked draft → review/post → assign → interstitial disappears → original fulfillment form available. Verify no GL or funding from recording, one GL posting from posting, no new journal from assignment, and no stock movement until explicit fulfillment.
- Full flows: partial receiving/shipping, split invoices, draft cancellation/replacement, per-invoice posting, terms-based cash creation and partial applications; outstanding finance remains actionable after closing. Existing posted funding can be applied without recording duplicate cash. Overpayments and multiple linked drafts/invoices are explicit, not auto-consumed.
- Safety: forged invoice/order/cash IDs, wrong partner, unrelated funding, denied reads/commands, duplicate POSTs, changed replay payload/origin, stale balances, missing posting setup and tax-provider failure. Assert errors remain on the order with retained inputs/IDs and no partial posting. GETs and role selection must never execute operations.
- Sales draft: delivery/address save, freight, tax calculation and line-change invalidation all work inline; accepted commercial terms remain frozen.
- Browser checks at 320/390/768/1440 widths in both themes: AP/AR ownership colors, keyboard controls, no nested forms or page overflow, correct process-drawer stage, confirmation/anchor after success, and no-JavaScript selection/submission. Verify untouched standalone record pages still work.
- Update existing tests that intentionally asserted invoice redirects, external funding hints or exact operation field sets; report pre-existing failures separately from regressions.

## Implementation results

- Implemented all seven steps. Existing accounting command boundaries remain in use; completed forms disappear and related document/journal links remain.
- Solution build: succeeded, zero warnings/errors on the final build. `git diff --check`: clean.
- Accounting integration tests: **133 passed**.
- Payables/Receivables tests: **4 + 14 passed**.
- Migration tests: **4 passed**, including additive upgrade with legacy cash left unlinked and idempotent migration SQL. Reviewed scripts under `/tmp/derp-ws-migration-sql`.
- Web tests: **404 passed / 6 failed**. The remaining failures are in untouched existing customer-address autofill markup, duplicated GL-guide questions, three database-free planning-form expectations, and the old “Expected 2026-01-15” planning status-copy assertion. Order-workspace tests (6), legacy full-flow tests, financial posting recovery, role ownership and process-drawer tests pass.
- Playwright: **17 passed** covering both processes at 320/390/768/1440 in light/dark plus a no-JS/keyboard path. Verified distinct department surfaces, disabled unfunded fulfillment, draft continuation across reloads, explicit cash record/post/assign, inline invoice review/post/apply, resolved-panel removal and no page overflow. Screenshots are in the ignored `ClientApp/test-results/order-workspace-*/` directories.
- Browser checks used a newly created, migrated, seeded `derp_ws_browser_*` database only. The live company database and running localhost:5263 app were not migrated, reset or modified.
- Deployment: apply the two new `CashOrderOrigin` migrations and restart the web host before opening the updated order workspace. These are additive provenance changes, not funding or GL backfills.

