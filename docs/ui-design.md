# Web UI direction

DERP uses `/Users/drusellers/dev/acm/design` as a design reference, not a runtime dependency. Keep Razor Pages and native CSS; do not import the workbench's React stack or copy its specimen content. The decision-graph viewer is a deliberate, isolated React Flow + ELK.js island; it does not own routing, forms or business rules.

## Record references: links, not UUIDs

When a UI references an existing business record, link to its canonical page instead of displaying a bare UUID. Prefer the document number or master number/name as the link label (for example, “Sales order SO-0012” or “VENDOR-01 · Vendor name”). Route by the stable UUID; editable business numbers are labels, not foreign keys. Resolve labels in batches, not one query per row. Do not guess an entity type from a UUID or turn line IDs into order URLs: resolve the owning document explicitly. Preserve read authorization and normal Razor encoding. Unknown/unavailable references may remain clearly labeled diagnostic text; command IDs and evidence without a navigable record are not fabricated links.

Purchase proposals separate current totals, input problems, buyer exceptions and eligible vendor lead times. Incomplete inputs remain explicit even when netted shortage is zero. Sales/purchase issues link to their orders, excess line-level supply links to its owning PO, vendor options link to vendor maintenance, and proposal selections link to proposal detail. These are read-only navigation links, not implicit commands.

Sales-order Logistics shows the freight provider retained on each shipment (or “Not recorded”) and links each stock movement to `/stock/movements/{id}`. The read-only movement page uses Stock's authorized history boundary and displays quantity, item/location links and retained evidence. The optional provider is captured when shipping; it does not change historical shipments or book a carrier.

## Customer workspace

`/master-data/customers/{id}` keeps Customer details, Bill-to, Ship-to and Terms and credit in on-page tabs.
Switching tabs never fetches another page or submits a form, and retains unsaved DOM values.
Each address has an independent antiforgery-protected, version-checked form using the existing
CustomerAddressOperations boundary; saves return to the customer and the appropriate tab.
Failed saves retain the attempted address and reopen its editor/tab without overwriting sibling forms.
Customer details, address and terms handlers bind only their own inputs. Terms and credit uses the
existing authorized SalesAccounting financial-settings boundary, retaining the expected version and
failed inputs; saving updates defaults only, not captured order/invoice terms. The shared payment-term
catalog remains a separate setup destination. Forms have distinct DOM IDs and
are never nested. Finish one form at a time: a save reloads the page rather than preserving unsaved
changes in other forms. Address changes still do not rewrite order snapshots.

Tabs support arrow keys, Home/End and deep-link fragments. Without JavaScript, the same page shows
all sections with anchor navigation and working forms. New customers must be saved before address
tabs appear. The legacy `/addresses` and `/financial-settings` routes and atomic bill-to/ship-to pair
operation remain compatible for existing callers. Sales-order financial-settings links target the
customer’s Terms and credit tab.

`CustomerTabsWebTests` covers inline create/update/deactivation, isolated validation, stale versions,
foreign ownership and independent customer saves; existing paired-address tests still pass.
`CustomerTermsTabWebTests` covers audited saves, antiforgery, form isolation, invalid terms/limits,
retained inputs and stale versions.
`ClientApp/browser-tests/customer-tabs.spec.ts` uses an explicit `DERP_CUSTOMER_URL` for 16 read-only
checks at 320/390/768/1440 in both themes, with and without JavaScript, including unsaved values,
keyboard/deep-link navigation, no accidental POSTs, unique IDs and no horizontal overflow.

## Item overview

`/master-data/items/{id}` is a read-only overview: vendor links and commercial terms,
posted on-hand by location (including inactive locations and zero balances with movement history),
and open demand from accepted sales-order lines less posted shipments. Missing schedules are explicit.
Quantities use the item's stocking unit; on-hand is not reserved stock or available-to-promise.
Vendor and demand lists are paged independently; demand totals cover all matching lines.
Stock and demand share a repeatable-read snapshot and resource authorization includes off-page
documents used in totals. Item maintenance lives at `/master-data/items/{id}/edit`;
successful creation or editing returns to the overview.

## First pass

- `Pages/Shared/_Layout.cshtml` owns the workspace shell, dev/test notice and skip target.
- `Pages/Shared/_Navigation.cshtml` owns grouped destinations. Exact destinations use `aria-current="page"`; descendant forms/details use `aria-current="location"` on their parent list. Query parameters do not change navigation selection. Ledger overview is exact-only, so it does not compete with Accounts or Journals.
- Desktop navigation is independently scrollable and sticky; narrow viewports use a native disclosure. Both render the same partial, with only the appropriate copy displayed and exposed to accessibility APIs.
- The home page groups tasks by business purpose instead of presenting every destination as an equally weighted card. This is navigation, not a dashboard: no invented metrics or activity.
- `wwwroot/css/tokens.css` defines a small primitive → semantic → contextual token contract. `site.css` consumes roles for surfaces, text, actions, fields, feedback, fonts and density. Extend the contract rather than hardcoding component colors.
- Compact density is the application default. Controls retain a 2.5rem minimum height. Light/dark initially follows the OS/browser preference. The header’s “Dark mode” toggle saves an explicit light/dark choice in localStorage (`derp.theme`). `wwwroot/js/theme.js` restores it before styles load to avoid a wrong-theme flash. Storage failures do not prevent switching for the current page. Without JavaScript, CSS still follows the system preference and the inactive toggle remains hidden. Theme colors use CSS `light-dark()` with the root `color-scheme` (modern browsers).
- Separate content primarily through headings, spacing and rules. Reserve boxes for meaningful containers and feedback. Error boundaries and text supplement color; focus is visible.
- Keep wide tables in their scroll containers and numeric columns right-aligned with tabular figures. Main layout must reflow rather than acquire a fixed page width.

This pass changes presentation only. Antiforgery, command IDs, concurrency fields, authorization boundaries, audit labels and posting behavior remain unchanged. It does not make the permissive dev actor a production authentication system.

## Role-based Open Work

The header's native **Work as** dropdown selects one of `ErpRoles.All` and opens
`/open-work?role={id}`. It is a presentation lens, never impersonation or authorization.
The dedicated antiforgery-protected form cannot submit the document form below it.
Keep the Open work button usable without JavaScript and preserve all navigation.
A validated browser cookie remembers the choice; explicit Open Work links take precedence.
Overview and the brand link remain unchanged. Workspace navigation lists Overview, then Open Work.

Open Work shows the selected role badge, company-wide scope and explicit suggestion-not-approval
guidance. Sections use headings/rules, real document-number/name links and dates/reasons. Each section
has an exact authorized count, independently paged 20-row list and distinct empty/unavailable states.
Planning counts line tasks; other sections count documents. No matching work is not a statement that
the company's work is complete. Missing schedules remain visible; unscheduled warehouse work is
not labeled ready to ship or receive.

All eight roles have live queues. Sales stays focused on selling; Purchasing responds to saved
proposals and vendor commitments; Planning maintains schedules; Warehouse owns physical movement;
AR/AP own billing and settlement; Accounting owns manual journals; Implementation lead owns draft
setup interviews. Creation, inquiry and reconciliation links are separate shortcuts, not fake tasks.
Do not hide blocked orders, infer stock readiness, require a shipment before all customer billing,
or equate closed orders with settled debt. Existing operation forms remain the execution boundary.

## GL interview learning links

All GL account questions and the chart-of-accounts prerequisite link to `/functional-design/learn/general-ledger`.
`GlQuestionHelp` maps stable bindings, not question titles or definition versions, to specific reasoning anchors.
The guide explains the five posting roles, invoice/receipt timing, a balanced worked example and the limits of saving/applying mappings.
Links sit in the question introduction so they remain available for saved answers, existing configuration and conditional questions.
They explicitly open a new tab to preserve any unsaved interview input; the guide itself is read-only and needs no database.
When adding a GL posting role, add its reasoning section and binding target together.

## Order-centered department actions

Sales and purchase order details are the workspace for routine processing. A contextual AR/AP
panel appears before the next order action for PREPAY shortfalls or outstanding invoice work.
Keep recording a cash draft, reviewing/posting it, assigning order funding and applying cash
to an invoice as explicit, separate commands. Invoice preparation returns to inline review,
not a mandatory trip to the invoice screen. Sales delivery/freight/tax also have local forms.
Standalone document and Charges pages remain optional inspection/entry routes.

The next order action remains visible, with other valid verbs in a native **Other available actions**
disclosure. Fulfillment, billing and settlement are independent; invoice work need not wait for
full fulfillment, and settlement remains available after closing. Suggestions never approve
commands or bypass PREPAY, stock, invoice-match or posting rules.

Department panels reuse `ErpRoles` identity: AR/AP own financial actions, Warehouse owns movement,
Planning owns schedules, and Sales/Purchasing own commitments. Role-colored borders, headings and
subtle theme-aware surfaces supplement explicit labels/icons; they are not success colors or IAM.
The process drawer follows the focused inline financial action as well as ordinary order verbs.

Successful commands redirect back to the order workspace with a named-document confirmation.
Resolved forms disappear after fresh reads; related cash/invoice/journal links and history stay.
Failures retain selected documents, input and retry IDs. Forms have independent antiforgery and
command identities; GET selectors and links never execute commands. The flow also works without JS.

Cash recorded here retains immutable nullable `SourceOrderId` provenance, independently of assignment.
Resuming a linked draft across sessions does not count it as funding, reserve it, or settle invoices.
Legacy documents stay unlinked. The process-owned finance read projection authorizes each exposed
order, invoice and cash document, batches balances/eligibility and caps each document list at 100,
with an explicit overflow notice and register link.

Verification: 17 Playwright cases cover both processes at 320/390/768/1440 in both themes and
the no-JS path, including distinct department surfaces, no horizontal overflow, durable draft
continuation, post/assign, inline invoice review/post/apply and disappearing completed panels.
Disposable-database web tests additionally cover partial funding/applications, multiple drafts,
forged targets, retry/validation retention, draft cancellation, settlement after closing and
delivery/tax invalidation. Accounting and migration tests cover origin, permissions and upgrades.
Unrelated current web-suite failures are recorded in `plans/order-inline-department-actions.md`.

## Shared status bar

`Pages/Shared/_StatusBar.cshtml` renders typed `StatusBar` / `StatusBarItem` presentation data. Use it for read-only document status and headline facts on interviews, sales/purchase orders, customer/vendor invoices, customer receipts, vendor payments and journals. Keep independent lifecycle, billing, settlement and fulfillment/receiving states separately labeled; the bar does not imply permission to execute commands.

Labels and values sit inline with a quiet status badge, compact padding and content-driven wrapping rather than wide fixed columns or stacked cards. Long names and references wrap without truncation. Geometry follows `--status-bar-padding-x/y` density tokens; themes use the shared surface/text tokens. The semantic labeled definition list is not an ARIA live region or progress bar. Razor encodes all values; callers supply text, never raw HTML.

## Decision-graph actions

Workflow commands use the shared `.decision-action` panel and `_DecisionActionHeader` partial: a soft sage/olive surface, branching icon and explicit “Decision-graph action” label. This is an invitation to act, not success feedback or a claim that the graph will allow the command. The semantic `--decision-action-*` tokens support both themes.

Place commands near the content they affect. “Add a draft line” sits immediately below agreed lines, with a compact item/quantity/optional-price row. The remaining operation dropdown stays below Logistics in the same panel treatment. Selection performs a read-only GET (`?operation=Ship`, etc.) and renders only that action’s fields, guidance and named submit button. JavaScript automatically loads the selection; without JavaScript, “Show form” performs the same GET. Selection never executes a command. Switching actions starts a fresh form; failed submissions retain the selected action, values and command UUID. Fields reflow at narrow widths and keep the shared control-height minimum. Each form retains its own command UUID and antiforgery token; failed add-line submissions retain their command UUID and entered values. Execution still uses the existing workflow boundary.

### Sales item availability

Draft sales-order item options show total posted on-hand, conservative available-to-promise (ATP) now,
unreceived accepted purchase quantities and expected receipt dates. Ineligible receipts remain visible
but are marked excluded from ATP. The selected-item summary uses the entered quantity to show current
coverage or the earliest eligible receipt date covering it; changing quantity does not change agreed price.
Expected receipts are not customer delivery promises. Totals span locations, and a single shipment still
requires sufficient stock at its chosen location. Missing demand destinations show unknown ATP rather
than zero. The calculation explanation is a native disclosure; option facts remain available without JS.

The picker is a native customizable HTML select (`button` / `selectedcontent`, `appearance: base-select`
and `::picker(select)`). Supporting Chromium browsers show item identity, three quantity columns and
expected-receipt rows in a theme-aware, viewport-bounded popover. The closed control shows just item
identity; selection, keyboard interaction and submission stay browser-owned. Feature-scoped CSS leaves
unsupported browsers with the native text-option fallback. No custom listbox or JavaScript picker is used.
`ClientApp/browser-tests/sales-item-picker.spec.ts` provides 16 read-only checks (set
`DERP_SALES_DRAFT_URL` to an existing draft route and select its database explicitly), including native
keyboard/pointer selection, no accidental POSTs, popup bounds, both themes and the no-JS path.

Verified read-only against the referenced draft at 320/390/768/1440 widths in both themes with and
without JavaScript: no page overflow, visible option facts and selected summary, unchanged price on
quantity edits. Planning policy, disposable-database inquiry/web tests and Node tests cover netting,
partial receipts/shipments, inactive/overdue/missing supply, permissions and validation redisplay.

### Teaching the operation

Name each action panel for its selected command, not its category: **Review and post the vendor invoice**, not “Order accounting”; **Post invoice**, not “Invoice operation”. Order panels can reuse the suggested next-step title only when it describes the same selected operation and is not pointing to a separate finance action. Explicit choices and failed POSTs keep their own action title, even if funding is still short. Shared order-finance panels use the `<action-panel>` Tag Helper with `ActionPanelModel`. `ActionKind` and `ActionCatalog` are the single UI metadata source for all twelve customer/vendor record/post/assign, invoice post/cancel and application actions. The catalog selects the owner from `ErpRoles`, so its icon, color and role label remain consistent and independent of execution status. Existing wire commands (`PostInvoice`, etc.) remain route/handler identifiers; the enum is presentation identity, not a workflow or permission model.

`TagHelpers/ActionPanelTagHelper.cs` owns the section shell, accessible heading ID, role styling/data attributes and encoded `_ActionPanelHeader` metadata. Its child-content slot contains selected-document review and a single form; the form’s `action-panel__footer` groups its submit and secondary navigation. No reads or commands run inside the component. The invoice review uses one labeled status bar, lines, date and footer. Other documents/actions are in an initially collapsed disclosure, with explicit payment/receipt/invoice captions; the selected document is omitted from that list. Missing invoice selections open the chooser. `OrderWorkspace` remains a fact-derived adapter over authorized snapshots, not a second execution boundary.

Order and invoice dropdowns show a concise explanation with each verb (for example, “Post invoice — Record the invoice in accounting”). A native “Learn what each action means” disclosure provides the full glossary without changing forms or requiring JavaScript.

Every selected operation explains **What this does** and **After this action succeeds**. These distinguish a draft from a posted bill, accounting from cash movement, funding assignment from invoice application, scheduling from reservation, and closing from settlement. These are teaching notes, not new domain rules.

A separate **Where to go next** hint reflects current document facts: empty/rejected/draft orders, required tax, PREPAY funding/credit holds, outstanding scheduling and fulfillment, prepared invoice drafts, open/partly settled/settled invoices, and completed or cancelled documents. Links only navigate to forms; they never execute commands. When no action is explicitly selected, invoice pages open the Apply form for posted invoices and order pages can preselect their suggested local action. Explicit choices and failed submissions are preserved.

Full hints deliberately say “suggestion, not approval”; the compact hint inside order action panels retains only the explanation, without repeating the heading or generic disclaimer. Neither format replaces graph previews, inspects all possible prerequisites or imposes a mandatory sequence. Shipping, billing and settlement remain independently tracked. `OperationTeachingTests` checks all 25 choices; the end-to-end web flow checks the changing hints and default selections through both processes, including partial settlement.

### Purchase-order action availability and related records

Purchase-order Logistics is a separate section, with section-sized spacing before Order operation.
The native action select marks known unavailable choices as disabled; the selected form repeats
the reason and disables its command button. Explicit old links and failed submissions retain
their selected form, input and command UUID. GET selection never executes a command.

`PurchaseOrderActions` is advisory presentation data. Lifecycle availability uses the existing
authorized domain previews. Selection-dependent forms use known status, remaining receiving/
unreserved invoicing quantities, current credit release and posted-payment facts; missing form
inputs do not become false blockers or promises of permission. The command boundary still
authorizes and checks all rules, including direct POSTs. A submission that may result in rejection
remains available: rejection is a valid evaluated outcome, not a pre-execution blocker.
Default selection prefers suggested available work and never automatically chooses cancellation.

**Action availability and current previews** lives inside Order operation. It explains every
choice, retaining graph traces under nested **Current decision details** disclosures.
Predicted outcomes are labeled as predictions, not completed transitions. Rich details remain
outside the native select for cross-browser keyboard and no-JavaScript support; customizable
HTML selects are not required.

Related invoices and Physical receipts show explicit empty states, explaining the business
document and linking to its form when available, or to the current prerequisite (draft lines,
submission, revision, funding or financial settings). Terminal orders link to the order list,
not an impossible receive/prepare action.

Verified with unit/integration tests and read-only browser checks of the referenced accepted
PREPAY order at 320/390/768/1440 widths in both themes, including disabled choices, in-panel
previews, separated sections, no page overflow and the no-JavaScript GET selector.

### Purchase-order recovery feedback

Purchase orders keep terms-specific guidance inside the credit/funding container as microcopy.
PREPAY guidance links to vendor payment entry with the source order retained and to the
order's payment-assignment form; credit terms link to vendor financial settings.

Blocked purchase-order transitions use typed `OperationFailure` / `OperationFailureReason`
data keyed by operation and failed check IDs, with declarative copy and contextual
`RecoveryAction` navigation. Graph questions remain under **Decision details**, not the
error headline. Permission and unsupported checks do not invent bypass actions.
Recovery links are GET navigation only; failed forms retain their input and command UUID.
The current mapping covers purchase-order operations, not every module's transitions.
Ordinary validation summaries also omit decorative bullets.

### Actionable setup errors

Missing or invalid Sales posting-account mappings carry structured recovery information from the web composition layer. Invoice/receipt error summaries link directly to the functional-design page with the sales tax/shipping/posting questionnaire selected, plus GL account maintenance. The message explains that answers must be reviewed and explicitly applied before retrying. Links perform GET navigation only; they do not create an interview, change configuration or retry posting. `PostingSetupRecoveryTests` covers missing/invalid mappings, the selected destination, retained command IDs and unposted documents.

### App-wide coverage

- Sales and purchase orders: draft creation, line entry/change, lifecycle, schedule, shipping/receiving, funding assignment and invoice preparation.
- Customer and vendor invoices: focused post, cancel-draft and settlement-application forms. Cancellation has no unrelated date field or requirement.
- Receipts and vendor payments: draft recording and dated posting; failed posting retains the supplied command UUID and date.
- Delivery/freight and tax: distinct graph-backed actions beside their related content.
- Purchase proposals: refresh and conversion panels; preview buttons remain explicitly read-only.
- Functional-design interviews: create, save answers, import and reviewed configuration application.
- Manual journals: create, append and post share the panel treatment, but use “Business-rule action” rather than falsely claiming a decision graph.

Ordinary master-data, supplier-link, financial-setting and email-setting editors stay neutral. Read-only searches/previews are not presented as completed or guaranteed operations.

`OperationForm` is presentation metadata only. `_OperationSelector` and `operation-forms.js` share the read-only selection interaction across order and invoice pages. Domain execution, authorization, idempotency, antiforgery, concurrency and atomic posting boundaries remain in their existing handlers/coordinators.

## Process orientation drawer

Order to Cash and Procure to Pay pages share `_ProcessDrawer.cshtml` / `_ProcessDiagram.cshtml`, rendered once above the page body by `_Layout.cshtml`. `ProcessMap.cs` owns typed stages, lanes, edges and exact Razor-page mappings. Setup/planning pages are excluded even when their routes share a process prefix.

The drawer background spans the full workspace width directly beneath the dev/test bar, with an inset top shadow to suggest a recessed tray. Blue semantic `--process-drawer-*` tokens distinguish educational content from sage workflow actions, including tinted swimlanes and a blue current-stage marker in both themes. Page content retains its normal gutter.

The native disclosure starts closed on every page load; its summary names the pipeline and current stage. Connected boxes read left to right across Sales/Purchasing, Warehouse and Accounting swimlanes. Ownership is illustrative, not IAM configuration. An optional Assign prepayment branch distinguishes order funding from invoice application. Billing and fulfillment can overlap, and cash can precede the invoice: the map is orientation, not a mandatory sequence or completion checklist.

The single `aria-current="step"` marker uses the resolved selected order/invoice operation (including suggested defaults and failed POSTs), falling back to the screen’s document stage. It does not inspect document progress, approve commands or mark preceding stages complete. Nodes are not links or controls. Existing document status bars and next-step hints remain separate.

The map scrolls within its own labeled keyboard-focusable region at narrow widths; role labels stay pinned. `process-drawer.js` brings the current box into view when opened without moving focus, persisting state, changing form values or submitting commands. Native disclosure and manual scrolling remain usable without JavaScript.

`ProcessDrawerTests` covers definitions/routes/actions/rendering and disposable-database integration. `ClientApp/browser-tests/process-drawer.spec.ts` checks 320/390/768/1440 widths in both themes, closed-on-reload behavior, current-node visibility, pinned labels, no page overflow, keyboard interaction, unchanged unsaved inputs and no-JavaScript scrolling. Browser tests need a migrated database supplied through `ConnectionStrings__Derp` when the default database is not initialized.

## Current action previews

`Pages/Shared/_ActionPreview.cshtml` and the typed `ActionPreview` model render
already-authorized previews for sales, purchasing, scheduling and purchase proposals.
Native disclosures show readable action names, a status icon plus an explicit predicted
outcome, evaluated time and labeled Passed/Failed/Not evaluated checks. Unknown outcomes
stay neutral; rejection is not styled as success. These are current predictions, never
recorded transitions or permission to execute.

Graph links open the catalogued process/graph at the preview's exact definition version
in a new tab, preserving unsaved forms. “Rule definition version” identifies the rules
evaluated, not the document's concurrency version. No reads or commands run inside the
component; graph questions remain diagnostic detail rather than validation headlines.

## Recorded operation history

Sales and purchase orders share `_RecordedHistory.cshtml`, a native Razor/CSS adaptation of shadcn's Trace pattern. Compact icon/title/outcome/time rows expand into retained decision steps, actor, definition version and lifecycle transition. Step states are explicitly labeled; color is supplementary. Recorded evidence and the original decision JSON remain in nested disclosures. No decisions are re-evaluated, history is not a live preview, and source ordering is preserved. Empty history is explicit; unparseable historical traces retain their raw diagnostic content. Native disclosures work with keyboard and without JavaScript; shared tokens support both themes and timestamps wrap on narrow screens.

## Verification

Open Work's 12 browser checks passed at 320/390/768/1440 widths in light and dark themes,
covering all roles, persistence, Overview preservation, keyboard typeahead, no-JavaScript submission,
explicit links without cookies, empty queues and invalid requests. They use a freshly migrated
disposable database and do not change live company records. Domain-backed web tests exercise
partial shipments/receipts, split invoice coverage, cancelled drafts, applications, date boundaries,
exact counts, off-page read denial, independent pagination and read-only navigation.
Owner tests cover proposal evidence authorization/conversion/supersession and draft-interview paging/application.

Verification for this change: build succeeded (one existing StatusBarTests nullable warning);
62 PurchasingAccounting tests, 43 FunctionalDesign tests, 6 Planning tests and 12 Node tests passed.
The full web suite returned 341 passed / 6 failed: the existing business-form autocomplete scan,
three database-free planning-form tests, and two workflow-copy/hint assertions. Open Work and
role-selection tests pass; these unrelated failures are not represented as a green full suite.

Sales-order action panels were browser-checked at 320, 390, 768 and 1440 CSS pixels in light and dark themes without page-level horizontal overflow. `DecisionActionPanelTests` covers placement, separate command IDs/antiforgery, failed-submit value/ID retention, draft-only visibility and the exact field set for all nine operation forms. Browser checks also covered all nine dropdown selections and the no-JavaScript “Show form” fallback.

The teaching pass additionally browser-checked the three invoice and nine sales-order explanations at 320, 390, 768 and 1440 pixels in both themes, plus no-JavaScript glossary/selection behavior.

The app-wide pass browser-checked the invoice’s three forms, all nine sales-order selections and draft-creation pages at 320, 390, 768 and 1440 pixels in both themes. The invoice selector also works without JavaScript. Other document states are exercised by integration tests against disposable PostgreSQL databases; no live documents were changed for browser checks.

`OperationUiCoverageTests` tracks panel/label coverage across 16 workflow pages. `OperationUiRolloutTests` exercises all ten purchase-order field sets, invoice field isolation/retries, cancellation without a date and stable receipt/payment posting retries. The end-to-end flow still verifies stock and GL atomicity.

`dotnet test tests/DERP.Web.Tests/DERP.Web.Tests.csproj`

`node --test tests/DERP.Web.Tests/theme.test.cjs`

Theme tests cover early restoration, system changes before choosing, invalid saved values and unavailable storage. Browser checks additionally verify keyboard operation, actual color changes, reload/navigation persistence, the 320px header and the no-JavaScript fallback.

`WorkspaceLayoutTests` covers current-location output, landing-page grouping, CSS inclusion and the skip target without database setup. The broader web suite exercises existing business operations against disposable PostgreSQL databases.

Browser smoke checks for the first pass covered Home, General Ledger and New journal at 320, 390, 768, 1024 and 1440 CSS pixels in light and dark modes: no page-level horizontal overflow; mobile disclosure, current destination, skip-link focus, antiforgery and hidden command ID checked. Data-heavy detail screens still warrant individual visual passes; this is a shared foundation, not a claim that every workflow has been redesigned.
