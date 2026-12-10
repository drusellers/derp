# Feature pattern checklist

Review baseline: `a468f1f`. This is a source review of the current build, not a browser walkthrough or a claim that the test suite passed.

DERP is a learning ERP: a feature should help someone **do the work, understand its business effect, and follow the evidence afterward**. These checks capture patterns already demonstrated in this repository, rather than a wish list for a production ERP.

- Checked items below identify existing reference implementations, not universal coverage.
- Unchecked items identify follow-up work. “Gap” means uneven adoption of an existing pattern; “Extension” means an additional surface for existing behavior; “Deferred” means deliberately unbuilt scope.
- Priorities are recommended sequencing, not severity ratings or authorization to implement.

## 1. Patterns already worth preserving

| Pattern | Existing reference | What to carry into another feature |
| --- | --- | --- |
| [x] Instructions and explanations have different jobs | [`voice.md`](../voice.md), `Pages/Shared/_OperationLesson.cshtml` | Tell the user what to do, explain why, then describe the result conditionally. Use the glossary's business terms. |
| [x] Contextual, read-only teaching | `Pages/Finance/Accounts/Index.cshtml`, `Pages/Finance/Journals/Index.cshtml`, `Pages/ProcureToPay/Invoices/New.cshtml` | Use the shared learning panel rather than inventing a new help interaction. Preserve unsaved input and the browser visibility preference. |
| [x] Draft → review → post is visible | `Pages/Shared/_AccountingStage.cshtml`, `Pages/Learn/DraftReviewPost.cshtml` | Saving a draft is not posting. Explain irreversible effects before posting and link the resulting journal. |
| [x] Named business actions explain their consequences | `Pages/OperationForm.cs`, sales/purchase order and invoice detail pages | Use concrete verbs, prerequisites, “What this does,” and “After this action succeeds.” |
| [x] Rules are inspectable | [`decision-graphs.md`](decision-graphs.md), `Pages/Setup/DecisionGraphs.cshtml.cs` | Reuse the executing definition for graph exports and previews; preserve historical versions. Do not fabricate a graph for a feature that has only validation. |
| [x] Current preview, recorded history and lineage are distinct | `Pages/Shared/_ActionPreview.cshtml`, `_RecordedHistory.cshtml` | Label advisory evaluations, retained outcomes and linked documents differently. A preview neither reserves nor authorizes. |
| [x] Role handoffs orient the learner | `Pages/ProcessMap.cs`, `Pages/OperationOwnership.cs`, sales/purchase order detail pages | Identify the next responsibility without implying impersonation or permission. Physical progress, billing and settlement remain separate. |
| [x] Open Work is actionable navigation, not an invented dashboard | [`ui-design.md`](ui-design.md), `Processes/OpenWorkQuery.cs` | Exact authorized counts, bounded queues, independent paging, and distinct empty/unavailable states. Keep blocked and unscheduled work visible. |
| [x] Business records link to their owners | `Pages/Shared/_SalesOrderLogistics.cshtml`, item overview | Use UUID routes and meaningful labels; resolve line IDs to documents and batch label reads. Unknown references are diagnostic text, not guessed links. |
| [x] Routine settings and guided setup complement each other | `Pages/Settings/SalesPosting.cshtml`, [`settings-screens.md`](settings-screens.md) | Typed owner validation, authorized/audited atomic saves, stale-snapshot checks, scope and runtime override disclosure. FDD records guided decisions, not ordinary hidden saves. |
| [x] Configurable behavior has reviewed setup mappings | `DERP.FunctionalDesign/Definitions`, [`functional-design.md`](functional-design.md) | Version questions/bindings, name prerequisites and supported targets, require explicit review, and retain immutable application evidence. |
| [x] Posting crosses modules atomically | `SalesAccounting`, `PurchasingAccounting` | Keep documents, Stock/GL effects and applicable operation evidence in one transaction; retain authorization, replay and concurrency protections. |
| [x] Documents retain commercial facts | Sales/Purchasing/Receivables/Payables models | Snapshot agreed prices, terms, addresses and relevant provider evidence; do not rewrite history from today's master data. |
| [x] Master identity and maintenance are consistent | [`master-data-identity.md`](master-data-identity.md), shared master modules | Stable UUID relationships, editable unique public labels, audited/versioned changes, deactivation rather than historical deletion. |
| [x] UI works beyond the happy path | Customer tabs, learning panel, workspace shell and their tests | Preserve failed input, isolate forms, retain antiforgery, support keyboard/no-JavaScript behavior, narrow layouts and both themes. |

Source paths beginning `Pages/` or `Processes/` are relative to `src/hosts/DERP.Host/`. Module names refer to the source map in [`src/README.md`](../src/README.md).

## 2. Missed or uneven adoption

### P1 — complete the existing workflows

Implementation follow-up: F01–F05 below are now delivered. Their **Observed** paragraphs retain
the original review findings, not current behavior. Purchasing setup is at `/settings/purchase-posting`
with purchasing-posting FDD v1; receipt reads fail closed (including linked invoice reads and list
lookahead); cash screens share lessons/recovery; the unused receipt command ID was removed in favor
of its existing document/date replay contract; purchase receipt movements have authorized links.
See [settings](settings-screens.md#purchasing-posting-accounts) and
[route/read contracts](web-routes.md#purchasing-setup-and-cash-reads). Focused settings, FDD,
cash/retry, denial and movement-link tests cover these follow-ups.

#### F01 · Completed follow-up: purchase posting setup and recovery lag Sales

**Observed:** Sales has a typed posting-account screen and targeted recovery. `WebBusinessOperations.Purchasing` requires Inventory, ReceivedNotInvoiced, Payables and Cash, but `/settings/purchase-invoices` maintains only FreightExpense and PurchaseTaxExpense. `WebBusinessOperations.AccountFailure` produces a typed setup exception only for Sales keys. `_PostingValidation.cshtml` always links to sales posting setup. The data loader can supply the core Purchasing mappings, but that does not provide an equivalent routine setup screen.

- [x] Add owner-validated maintenance for the four core Purchasing account roles, following Sales' settings pattern.
- [x] Include FDD questions/mappings for those roles; current purchase-invoice-charges FDD covers the two expense roles, not the core four.
- [x] Route purchase receipt/invoice/payment setup failures to the appropriate setup destination, not Sales or a raw configuration-key message alone.
- [x] Preserve account types, distinctness, shared Cash compatibility, existing-control-account protections, scope, runtime overrides and stale-save checks.
- [x] Test missing/inactive/wrong-type accounts, stale settings, denied saves, and successful retry without a duplicate document/journal.

**Evidence:** `Processes/WebBusinessOperations.cs`; `Pages/Settings/SalesPosting.cshtml`; `Pages/Settings/PurchaseInvoices.cshtml`; `Pages/Shared/_PostingValidation.cshtml`; `DERP.FunctionalDesign/Definitions/purchase-invoice-charges.md`.

#### F02 · Completed follow-up: customer receipt reads skip the explicit permission pattern

**Observed:** Vendor payment details checks `ReadVendorPayment` before loading. Customer receipt details and list read their context directly without an equivalent `ReadReceipt` check. The Sales coordinator and Open Work already use `ReadReceipt`. Command authorization inside `PostReceipt` does not protect an earlier page read.

- [x] Apply resource-aware receipt read authorization before disclosure on detail GET and POST redisplay.
- [x] Define authorized list/pagination behavior rather than filtering only the visible page after computing unrestricted totals.
- [x] Review linked application/invoice disclosure independently; permission to read one document should not implicitly grant another.
- [x] Add deny-authorizer tests proving no protected receipt or application data appears, including failed POST redisplay.

This is consistency work for the existing authorizer seam, **not** a claim that the intentionally permissive local host has production authentication.

**Evidence:** `Pages/OrderToCash/Receipts/Details.cshtml.cs`; `Pages/OrderToCash/Receipts/Index.cshtml.cs`; `Pages/ProcureToPay/Payments/Details.cshtml.cs`; `DERP.OrderToCash/SalesProcess.cs`; `Processes/OpenWorkQuery.cs`.

#### F03 · Completed follow-up: standalone cash screens have weaker action feedback

**Observed:** Receipt and payment detail pages have named posting forms and accounting-stage labels, but neither uses the shared operation lesson or a document-specific next-step hint. Payment details shows only the ordinary validation summary. Both inherit the default null `Failure`, so a blocked graph falls back to generic feedback in `WritePageModel`. Invoice/order pages provide richer instruction and recovery.

- [x] Give receipt/payment posting the same prerequisite → effect → after-success explanation as invoice posting.
- [x] Render useful blocked reasons and available decision details instead of only “review the document status and decision details” without corresponding detail.
- [x] After posting, explain unapplied money and link to the real assignment/application destinations as appropriate. Do not equate posting, order funding and invoice settlement.
- [x] Add recovery tests for rule rejection, missing setup, retained accounting date and permission denial; opening help must never post.

**Evidence:** `Pages/OrderToCash/Receipts/Details.cshtml`; `Pages/ProcureToPay/Payments/Details.cshtml`; their PageModels; `Pages/WritePageModel.cs`; `Pages/Shared/_OperationLesson.cshtml`.

#### F04 · Completed follow-up: receipt command identity is misleading at the adapter

**Observed:** Customer receipt details generates, binds and validates `CommandId`, but calls `PostReceipt(id, Date, ct)` without it. The coordinator already makes posting idempotent by receipt ID and accounting date, so this is **not evidence of duplicate posting**. Vendor payment posting passes the caller command ID through its operation boundary.

- [x] Make the receipt adapter's replay contract explicit: either remove the unused command-ID requirement or deliberately extend the operation to retain command identity/evidence.
- [x] Test same-document/same-date retry and different-date retry against the chosen contract.
- [x] If adding command receipts, keep authorization on replay, request matching and atomic evidence, and preserve existing document-level idempotency.

**Evidence:** `Pages/OrderToCash/Receipts/Details.cshtml.cs`; `DERP.OrderToCash/SalesAccounting.cs` (`PostReceipt`); `Pages/ProcureToPay/Payments/Details.cshtml.cs`.

#### F05 · Completed follow-up: purchase receipt → Stock navigation stops at a UUID

**Observed:** Sales shipment history links to the existing Stock movement detail route. Purchase receipt history prints `line.StockMovementId` as bare text, although the same destination can inspect it.

- [x] Link each PO physical-receipt movement to `/stock/movements/{id}` with a meaningful label.
- [x] Preserve the receipt number, item, quantity and accrual-journal context.
- [x] Test correct movement destinations and read authorization; do not turn receipt-line IDs into movement links.

**Evidence:** `Pages/ProcureToPay/Orders/Details.cshtml` (physical receipts); `Pages/Shared/_SalesOrderLogistics.cshtml`; `Pages/Stock/Movements/Details.cshtml`.

### P2 — make the learning experience consistent

#### F06 · Learning navigation and canonical vocabulary

**Implemented:** `/learn/glossary` renders the embedded canonical `docs/glossary.md` with stable heading and composition-term anchors. `/learn` brings existing business guides together. The navigation footer exposes Business guides, Glossary and Decision graphs across workspaces. Decision graphs is classified under Learning and retains its existing URL; the older observation that it belonged under Setup was stale.

- [x] Add a read-only glossary screen backed by the canonical vocabulary and stable term anchors.
- [x] Put Glossary and Decision graphs together in Learning, retaining compatibility with existing graph URLs.
- [x] Make existing business guides discoverable from Learning rather than only contextual links.
- [x] Update `voice.md`'s implementation-status notes after implementing the UI.
- [x] Test navigation selection, real destinations and glossary anchors, including database-unavailable and guided-process-disabled operation.
- [ ] Manually verify keyboard use and narrow/no-JavaScript layouts. The pages use native links and a native term-index disclosure without client scripts.

**Evidence:** `Pages/Shared/_Navigation.cshtml`; `Pages/Learn/DraftReviewPost.cshtml`; [`voice.md`](../voice.md); [`glossary.md`](glossary.md).

#### F07 · Extension: reuse contextual teaching outside GL and expense entry

**Observed:** `_LearningPanel` is instantiated on chart of accounts, journal list and standalone vendor-bill entry. Other surfaces have useful inline guidance, but not equivalent shared-panel coverage. Sales has a dedicated payment guide; Purchasing has inline handoffs and expense-bill teaching, but no corresponding dedicated payment/receipt-matching guide.

- [ ] Add a purchase-to-pay guide explaining receipt accrual, matched invoices versus expense bills, posting, prepayment and application with one consistent numerical example.
- [ ] Add contextual guide links/panels where they answer a real question: PO receiving/matching, customer/vendor cash, inventory/planning, and supplier-item setup.
- [ ] Explain on-hand versus available-to-promise, schedules versus reservations, and proposal conversion versus order acceptance in planning help.
- [ ] Reuse `LearningPanel` and existing browser behavior; do not add panels to every page mechanically or duplicate canonical definitions.
- [ ] Test help links, examples against actual journal behavior, unsaved-value preservation and the shared hide/show preference.

**Evidence:** `Pages/LearningPanel.cs`; `Pages/Shared/_LearningPanel.cshtml`; `Pages/OrderToCash/PaymentGuide.cshtml`; `Pages/ProcureToPay/Invoices/_BillLearning.cshtml`; `Pages/Planning/Shortages.cshtml`.

#### F08 · Gap: cash/application references lose business context

**Observed:** Standalone receipt/payment detail headings identify the cash document, but do not link its customer/vendor or source order. Their application lists use generic “Invoice” links; vendor invoice applications similarly use “Payment.” Customer invoice applications already show receipt numbers. The domain retains counterparty/source references.

- [ ] Show authorized counterparty links and optional source-order links on standalone cash detail pages.
- [ ] Resolve invoice/payment numbers for application labels in batches, following the customer-invoice receipt-number example.
- [ ] Keep unavailable references explicit and avoid leaking labels for denied records.
- [ ] Test multiple applications, missing/unavailable references and bounded query behavior.

**Evidence:** receipt/payment detail views; `Pages/ProcureToPay/Invoices/Details.cshtml`; `Pages/OrderToCash/Invoices/Details.cshtml`; receipt/payment models.

#### F09 · Extension: vendor maintenance can reuse the customer workspace pattern

**Observed:** Customer maintenance combines details, addresses and financial defaults in isolated, accessible tabs. Vendor maintenance sends payment terms/credit to a separate page, while vendor items and EDI are linked separately. Vendors do not need to inherit customer-only address concepts.

- [ ] Evaluate bringing vendor details and existing financial defaults into one workspace, retaining links to vendor-item and EDI ownership.
- [ ] If adopted, reuse independent forms, version checks, failed-input retention, deep-link/keyboard support and no-JavaScript fallback.
- [ ] Keep financial defaults distinct from captured PO/invoice terms; preserve existing financial-settings URLs.

**Evidence:** [`ui-design.md`](ui-design.md), customer workspace section; `Pages/MasterData/Customers/Edit.cshtml`; `Pages/MasterData/Vendors/Edit.cshtml`; `Pages/MasterData/Vendors/FinancialSettings.cshtml`.

#### F10 · Extension: finish the inquiry side of the accounting loop

**Observed:** Browser users can inspect GL trial balance and linked posted journals. AR/AP statements and reconciliation exist in the process/CLI surfaces, and AP statements also have an HTTP endpoint, but there are no corresponding statement/reconciliation Razor pages in the current page inventory. These are existing inquiries, not the deferred aging feature.

- [ ] Expose customer/vendor as-of statements through authorized browser inquiry pages.
- [ ] Expose AR/AP control-account and receiving-accrual reconciliation where existing boundaries support it.
- [ ] Link inquiries from counterparties and appropriate accounting shortcuts; do not invent queue tasks for reports.
- [ ] Teach accounting date versus current document progress, unapplied funds and why an application adds no GL entry.
- [ ] Test inclusive as-of dates, partial settlement, unapplied cash, denied access and snapshot-consistent totals.

**Evidence:** `DERP.CLI/ReceivablesCommands.cs`; `PayablesCommands.cs`; `PurchasingCommands.cs`; `Api/PayablesApiEndpoints.cs`; `Pages/Finance/TrialBalance.cshtml`.

### P3 — known deferred surfaces, not accidental regressions

#### F11 · Deferred: setup import has no first-class browser onboarding

- [ ] Implement explicit UI import initiation, designated source-copy warehouse, validation, preview/review and authorized apply through DataLoader's existing boundary.
- [ ] Teach public-key matching, omitted versus null values, atomicity and retry behavior before applying.
- [ ] Keep sample-company loading explicit; never seed/migrate as a side effect of visiting setup.

Already tracked in [`TODO.md`](../TODO.md). Reference: `DERP.DataLoader/README.md` and `DERP.CLI/DataLoadCommands.cs`.

#### F12 · Deferred: packaged measurement maintenance is not exposed

**Observed:** Item measurement profiles and domain tests exist. Item editing explicitly says packaged measurement maintenance follows separately; CLI maintenance is already on the backlog.

- [ ] Expose add/edit/remove of existing domain measurement profiles through supported UI/CLI boundaries.
- [ ] Explain represented stocking quantity, outer dimensions, gross weight and explicit physical units; do not imply quantity-UOM conversion or inventory valuation.
- [ ] Test immutable stocking UOM/profile scope, incomplete measurements and failed-input preservation.

**Evidence:** `Pages/MasterData/Items/Edit.cshtml`; `DERP.Inventory/MeasurementUnits.cs`; `tests/DERP.Inventory.Tests/MeasurementProfileTests.cs`; [`TODO.md`](../TODO.md).

## 3. Checklist for every new feature slice

Use this in implementation/review. Mark non-applicable items explicitly; do not force every maintenance form into a workflow graph or every read into a command.

### Business and teaching

- [ ] Name the business owner, document and intent-level actions.
- [ ] Explain where the feature fits, what comes before it and what comes next.
- [ ] Separate required instruction from explanation and suggested next steps, using [`voice.md`](../voice.md).
- [ ] Explain each material effect and non-effect: stock, GL, debt, cash, reservation, external delivery.
- [ ] Update the canonical glossary when introducing/changing terminology; link real guides and stable anchors.
- [ ] Reuse read-only teaching components; help must preserve unsaved inputs and perform no writes.

### Workflow, persistence and safety

- [ ] Keep lifecycle, physical progress, billing and settlement separate; derive balances from retained documents.
- [ ] Keep rules in the owner; adapters invoke supported operations, never direct status/posted-content CRUD.
- [ ] Where graphs exist, execution, previews and exports share definitions; semantic changes retain old versions.
- [ ] Distinguish current preview, recorded evidence and document lineage in both UI and API.
- [ ] Authorize reads, commands, linked resources and retries independently; role selection is presentation only.
- [ ] Specify caller/document identity, request matching, concurrency and retry behavior; no decorative unused command IDs.
- [ ] Commit cross-module effects and required evidence atomically; preserve snapshots and posted immutability.
- [ ] Include schema constraints, deployment migrations and migration tests when persistence changes.

### Setup and interface completeness

- [ ] For configurable behavior, add/update typed owner validation and FDD questions/mappings in the same change.
- [ ] Provide routine settings maintenance where needed; disclose scope, inheritance, overrides and reload delay.
- [ ] Offer actionable missing-setup recovery to an existing owning screen; do not claim saved settings guarantee readiness.
- [ ] Deliberately decide Web/API/CLI coverage and document omissions instead of assuming automatic parity.
- [ ] Use meaningful authorized record links, stable UUID routes, bounded queries and batch label resolution.
- [ ] Add role handoffs/Open Work discovery only where there is real work, with exact count and empty/unavailable semantics.

### Verification

- [ ] Test success, each important blocker, invalid input and recoverable setup failure.
- [ ] Test denied read/write/replay, stale versions, retry request mismatch, rollback and competing commands where relevant.
- [ ] Test preview non-mutation and historical graph/evidence meaning where applicable.
- [ ] Test antiforgery, isolated forms, retained failed input and deterministic post-success navigation.
- [ ] Test keyboard/no-JavaScript behavior, narrow viewports, both themes and no accidental POSTs from help/navigation.
- [ ] Extend coverage to new pages: `OperationUiCoverageTests` enumerates pages explicitly, so a new screen is not automatically checked.

## Onboarding adoption after the baseline review

The new company onboarding slice applies these patterns without claiming that the gaps above are resolved:

- Shared learning panel plus a canonical read-only guide at `/onboarding/learn`; help links remain outside edit-only branches and open a disclosed new tab.
- Named, labelled implementation-lead action sections; retained failed input and actual failed graph gates, rather than generic blocked feedback alone.
- GL `gl.fiscal-year` v2 references owner-managed calendar periods and links to their canonical detail route. Earlier instances keep v1 metadata; closing/reopening remains exclusively GL-owned.
- Explicit reference/version validation, source discovery and immutable review history; onboarding completion is not runtime/production readiness.
- Web/API covered deliberately; uploads, CLI/MCP and Open Work integration remain excluded. The setup-import backlog above is not implemented by onboarding.
- The page enumeration in `OperationUiCoverageTests` now includes onboarding index/detail/item; focused service, owner-reference, migration and browser tests cover the new behavior.

## 4. Scope guardrails

Do not treat these as missed pattern adoption: production login, real permissions rollout, multi-company/currency, posted reversals/returns, aging, full inventory costing/COGS, SMTP/carrier transport, full typed EDI/delivery, subscriptions, or a generic workflow designer. Their absence is intentional or separately planned. See [`TODO.md`](../TODO.md), module READMEs and existing plans before expanding scope.

Suggested implementation order: **F01–F05** (finish existing boundaries and recovery), **F06–F08** (learning and navigability), then **F09–F12** as explicit extensions. No application behavior was changed by this review.
