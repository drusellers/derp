# Make draft → review → post explicit

## Context
Users lose the connection between preparing a document and posting it while walking procure-to-pay and order-to-cash. Explain the accounting handoff beside the action, not just in a separate graph.

Initial finding: the order-to-cash order page already prepares draft invoices/receipts and redirects to posting actions. Existing copy describes drafts, but the two stages are not consistently presented as one connected process. The development actor/authorizer does not enforce different preparer and approver identities.

## Approach
Educational presentation only, covering customer/vendor invoices, customer receipts and vendor payments in both inline order workspaces and standalone pages.

Add one small shared Razor teaching partial with explicit presentation inputs (prepare versus review/post, document kind); select it using stable action identifiers, never heading-text matching. Render immediately below the relevant decision-action heading:
- **Stage 1 of 2 — Prepare draft.** Save the document for review. This action does not post accounting. Next: review and post this same document, not create another.
- **Stage 2 of 2 — Review and post.** The draft is saved but not posted. Review the party, lines/amounts, reference and accounting date as relevant; posting records this document's accounting effect.

Mark the current stage with visible text and accessible semantics, not color alone. Keep existing literal Post button labels and operation-specific Guidance/Afterwards. Consolidate redundant prose rather than adding several competing explanations. Do not add stage cues to order submission, goods receiving/shipping, cancellation, assignment, application or posted-document action forms.

A quiet **Learn why drafting and posting are separate** link opens a canonical read-only guide at `/learn/draft-review-post` in a disclosed new tab, preserving form inputs. Explain:
- Draft preparation and posting are separate business actions, not a database two-phase commit; posting itself atomically commits the document and GL journal.
- A preparer captures the transaction; a reviewer checks it before posting. Organizations often separate these responsibilities to catch errors and reduce misuse. DERP currently allows the same actor to do both; no approval status, second-person check or security guarantee is being added.
- A draft is not consequence-free: invoice drafts reserve billable/matched quantities, but do not create a posted receivable/payable or GL journal. Existing purchase-receipt accrual is not created again by invoice preparation.
- Posting an invoice does not move cash or stock. Recording/posting payments and receipts documents money paid/received outside DERP; it does not initiate a transfer. Assignment and invoice application remain separate.

Include a small illustrative vendor-invoice example (goods already received: draft bill → review/post clears receipt accrual into AP → payment/application later), real register links for both processes, and stable sections `#two-stages`, `#review-controls`, `#accounting-effects`. No global navigation redesign or graph-definition changes.

## Files to modify
Web paths below are relative to `src/hosts/DERP.Web/`:
- New `Pages/AccountingStage.cs` (small presentation record/enum) and `Pages/Shared/_AccountingStage.cshtml`; use existing lesson/help styles, adding narrowly scoped rules in `wwwroot/css/site.css` only if needed.
- `Pages/OrderToCash/Orders/Details.cshtml[.cs]` and `Pages/ProcureToPay/Orders/Details.cshtml[.cs]`: prepare-invoice orientation and successful draft handoff copy.
- `Pages/Shared/_OrderFinancialAction.cshtml` (inline RecordCash/PostCash/PostInvoice orientation), `Pages/Shared/_OrderInvoiceAction.cshtml` (remove redundant draft explanation if superseded), and `Pages/OrderWorkspace.cs` (presentation mapping/help only if needed).
- `Pages/OrderToCash/Invoices/Details.cshtml[.cs]` and `Pages/ProcureToPay/Invoices/Details.cshtml[.cs]`: stage cue for draft Post only; retain cancel/apply semantics.
- `Pages/OrderToCash/Receipts/{New,Details}.cshtml` and `Pages/ProcureToPay/Payments/{New,Details}.cshtml`: prepare/review-post cues.
- New `Pages/Learn/DraftReviewPost.cshtml`; link the existing `Pages/OrderToCash/PaymentGuide.cshtml` to its review-controls section rather than duplicating the explanation.
- `docs/glossary.md`: clarify Draft/Posting and add review/segregation-of-duties vocabulary with explicit current limitation. `docs/accounting-flow.md` and `docs/purchase-to-pay.md`: document the same business-stage distinction.
- `tests/DERP.Web.Tests/OperationTeachingTests.cs`, `OrderWorkspaceTests.cs`, and new `AccountingStageTests.cs` / `DraftReviewPostGuideTests.cs`.

## Reuse
- `Pages/OperationForm.cs` and `Pages/Shared/_OperationLesson.cshtml`: existing operation-specific Guidance/Afterwards. Do not change the positional OperationForm contract merely to add the common stage cue.
- `Pages/Shared/_DecisionActionHeader.cshtml` and `Pages/OperationOwnership.cs`: existing responsibility/decision-graph context. Responsibility remains descriptive, not authorization.
- `Pages/OrderWorkspace.cs`: existing typed action IDs, invoice/cash names and draft snapshots; retain current redirects and selected IDs after preparation.
- `Pages/OrderToCash/PaymentGuide.cshtml` and `CustomerPaymentGuideTests.cs`: read-only Razor guide, `gl-guide` styling, anchored navigation and database-independent testing.
- `tests/DERP.Web.Tests/OrderWorkspaceTests.cs` and `WebWriteTests.cs`: existing create/prepare/post helpers, isolated PostgreSQL fixture and inline heading assertions.
- `voice.md`: Jeff for next action, Rebecca for business meaning; save ≠ post, previews ≠ approval.

## Steps
- [x] Implement the small shared presentation partial and explicit stage/document inputs; no workflow engine or lifecycle additions.
- [x] Add stage 1 at both PrepareInvoice actions and all RecordCash/new cash forms; add stage 2 at inline PostInvoice/PostCash and standalone draft invoice/cash posting actions. Avoid duplicate cues in nested partials.
- [x] Preserve the screenshot's heading “Review and post the vendor invoice”; put the stage explanation directly below it. Make successful draft messages state that the draft is saved, not posted, and name review/post as the next action.
- [x] Add the shared guide and contextual links; connect the existing customer-payment guide, glossary and process docs.
- [x] Add positive and negative stage coverage plus guide/link tests. Keep command IDs, antiforgery, redirects, validation recovery, authorization, graph identities/history and accounting behavior unchanged.

## Verification
- Build: `dotnet build derp.slnx`.
- Run `dotnet test tests/DERP.Web.Tests/DERP.Web.Tests.csproj`. PostgreSQL 18 test service must already be available; the WebWrite fixture creates its own unique test database using `DERP_WEB_TEST_POSTGRES_CONNECTION_STRING` or the repository's design-time connection. Report unavailable infrastructure rather than altering a running environment without permission.
- Test all four document kinds: draft action shows stage 1; successful preparation keeps the same document ID and next screen shows stage 2; posting succeeds through unchanged handlers. Check no new journal is created by drafting and existing posting assertions still pass.
- Negative checks: cancellation, assignment, application, shipping/receiving and posted states do not show misleading prepare/post prompts. Failed posting retains stage 2, validation inputs and stable command IDs without claiming success or approval.
- Guide loads with an unavailable database connection, contains no forms/commands, and all emitted learning anchors resolve exactly once. Links use `target="_blank"`, `rel="noopener"` and accessible new-tab disclosure.
- Manually inspect inline and standalone flows at desktop/mobile widths and supported themes; keyboard/screen-reader order clearly identifies the current stage. Confirm learning links do not submit forms or discard unsaved input.
- Review diff for presentation/docs/test changes only: no persistence migrations, permissions, business-state changes, graph version changes or new approval workflow.

## Execution results
- Incorporated review feedback: both draft and review/post icons remain visible on relevant panels; the current stage has highlighted styling, emphasized text and `aria-current="step"`.
- Integrated with the newer `ActionPanelModel` / `_ActionPanelHeader.cshtml` structure so the inline stage appears directly after its heading; no duplicate cue in nested document partials.
- `dotnet build derp.slnx`: passed (final incremental build: no warnings/errors).
- Targeted stage, guide, workspace, recovery and existing teaching/component tests: 48 passed.
- Full Web suite: 461 passed, 6 failed outside these flows: autofill assertion, GL question-link count, three database-independent planning/setup pages and planning schedule text. Left these unrelated failures untouched. Logs: `/tmp/derp-draft-tests-final.log` and `/tmp/derp-draft-targeted.log`.
- `git diff --check`: passed. Existing unrelated working-tree changes were preserved.
- Browser/mobile/theme visual inspection was not performed: no browser automation tool was available. Server-rendered tests verify both icons, one current stage, real guide links, draft identity, no draft journal, negative states and retained failed-post inputs.

## Confirmed decisions and discoveries
- Dru selected teaching only (no enforced second-person approval), covering invoices, payments and receipts in both processes; General Ledger screens are out of scope.
- Screenshot pinpoints the heading “Review and post the vendor invoice.” Put the explanation directly beside that action.
- `OperationForm` already provides Guidance and Afterwards; `_OperationLesson` renders these. Preserve that model for existing explanations.
- Cash creation/posting standalone pages use inline descriptions rather than `OperationForm`; shared orientation must work on both patterns.
- Order workspaces also support inline cash and invoice actions, so standalone-page-only changes would miss the main walkthrough.
