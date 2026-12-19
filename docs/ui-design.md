# Web UI direction

## Workspace navigation shell

Use a workspace title and persistent Overview and Open Work links above independently scrolling contextual navigation. Anchor All pages, Settings, Learning and Documentation at the sidebar bottom as accessible icon links (square-text, settings-2, graduation cap and book). Learning links to the `/learning` landing page, which offers Business guides, Glossary and Decision graphs. The footer uses ordinary links, not a flyout; Learning remains highlighted within its reference pages. Existing `/learn` guide URLs remain unchanged. Work as selects navigation via shared role bindings; there is no separate workspace picker. Mobile retains normal-flow native disclosure. Workspace management is a list at `/settings/workspaces`, with per-workspace detail editors for navigation and bindings. Workspaces configure presentation, not permissions. The directory is a conventional page, not a record-screen composition. See [workspace navigation](workspace-navigation.md).

DERP uses `/Users/drusellers/dev/acm/design` as a design reference, not a runtime dependency. Keep existing Razor Pages and native CSS; the approved additive MVC customer detail pilot shares the same layout/theme without migrating editors (see [composable UI](composable-ui.md)); do not import the workbench's React stack or copy its specimen content. The decision-graph viewer is a deliberate, isolated React Flow + ELK.js island; it does not own routing, forms or business rules.

## Entity screen anatomy

Customer detail, its role layout editor, and the sales-order document established the native Razor anatomy pilot. Vendors, items and warehouses now use the same Master conventions, shared visual role editor and code-owned screen catalog; their maintenance and inquiry workflows remain native. Other entity pages are not yet converted. A screen has seven named structural areas: breadcrumb, identity, actions, summary, navigation, main and aside. Breadcrumb/identity remain code-controlled; widget placement initially supports Main/Aside and AR Summary. Do not make every structural area user-editable merely because it is named.

**Templates** express families: List standardizes collection identity/actions, search and validation, full-width results with honest current-page counts and empty states, and search-preserving pagination. Customers, Vendors, Items, Warehouses and Sales orders (including approvals) use it; feature-owned queries, columns and permissions remain unchanged. Customers now has a role-layout results widget and a permission-gated collection layout editor; the other lists remain conventional. Grid columns are still feature-owned, not database-defined. Master uses a primary column and supporting aside, Editor keeps configuration prominent with guidance alongside, and Transaction gives lines/totals/commands full available width. At narrow widths the aside stacks below main; tables scroll inside their section rather than widening the page. Do not invent a sidebar on transaction documents.

**Regions place; sections group; widgets function.** The optional `entity-section` helper renders encoded headings/descriptions, native collapsible details, and explicit ready/empty/loading/error states. Section kinds provide code-defined fields, metrics, related collection, timeline, chart and document-content slots. Chart/files/tasks/notes are not implemented capabilities simply because a slot name exists. Sections never query, authorize business reads or suppress business failures. Presentation visibility is not permission.

**Tabs are views, not hide/show containers over eagerly loaded data.** Customer Overview uses existing role layouts. Sales independently registers the customer Orders tab; native GET links with aria-current select it before composition. The active view alone prepares its data, with feature/context/permission checks. Customer owner code knows neither the Sales partial nor its query. Tabs and sections remain code-defined and are not persisted. Existing Overview layouts remain compatible.

Render breadcrumb trails through `@section Breadcrumb` so the shared layout places them in the workspace bar above the page body. Use `entity-breadcrumb` for ancestor links and a text-only current item marked `aria-current="page"`. Omit the breadcrumb when there is no meaningful trail. The workspace bar identifies the signed-in account separately from the **Work as** presentation role; sign-out remains in the sidebar.

Keep presentation controls out of business actions and breadcrumbs. The shared footer places the role layout editor gear beside the configurable view label.

The role editor progressively enhances the native form into a Summary/Main/Aside canvas with named widget boxes, move grips and bottom-right width handles. Select a box for its existing settings; do not load business widget models into this arrangement preview. Use Pointer Events for mouse/touch/pen, snap widths to 12 columns within each region, accept only supported regions, and retain keyboard and ordinary form alternatives. Cancelled gestures must not mutate the draft. Saving remains explicit, authorized, antiforgery-protected copy-on-write; no drag autosave. A small accessible SVG region map in the guidance sidebar labels the controlled and placement areas.

Use the `entity-screen`, `entity-breadcrumb`, `entity-identity`, `entity-actions`, `entity-summary`, `entity-tabs`, `entity-view` and `entity-section` helpers and scoped entity-screen.css. Do not force every level on simple pages. Use real record numbers, actual status/dates and implemented actions; no specimen balances, customer class/currency/territory or unimplemented hold buttons. Summary can be empty until real contributions exist.

## User interface overview and widget registry

`/ui` is the presentation overview linked from Settings and All pages. It explains screens, templates, widgets, saved layouts and workspaces, and links to their existing tools plus module contributions. Tool links are filtered through the existing authorized navigation resolver; the overview itself is read-only/no-store and grants no management or business permissions. Screen/widget registry breadcrumbs return here.

`/ui/widgets` is a searchable, 50-per-page inventory of all registered widget definitions, including disabled features. Each name links to `/ui/widgets/{widgetKey}` for owner/context/regions/permission/feature/configuration metadata and code-defined default/fixed-tab placements. Module Contributed widgets and screen-inspector widget names link to the same detail route. Owner links return to module documentation; known placement links go to the screen registry, never fabricated records. These pages require ReadScreenLayouts and are read-only/no-store. They never load widget models, evaluate resource/applicability callbacks, inspect saved layouts, or query business data. Code-defined placements are not a claim of effective visibility or exhaustive saved-layout usage.

## Module contributions

The module directory (`/documentation/modules`) lists Contributed screens and Contributed widgets for each module. Widget ownership uses the definition's canonical project name, independent of screen ownership or key prefixes (Customer details belongs to DERP.Customers, Open sales orders to DERP.Sales, and AR terms to DERP.Receivables). Show registered metadata and feature availability, including disabled features, without instantiating loaders or authorizing/fetching business records. Empty modules explicitly show No registered widgets. These lists are documentation, not permission grants or a widget editor.

## Screen Management

Configuration → **Screen Management** (`/ui/screens`) is the read-only registry of screens discovered from Razor Page and MVC action descriptors. Route aliases share one entry; APIs, health probes, partials, and non-routed views are excluded. Search and independent `RegistryPage` pagination bound display to 50 entries. Discovery never executes pages, widget loaders, or business/layout queries.

**Static** describes code-defined presentation, not data freshness: static screens can show live business data. **Configurable** means the screen supports role layouts; it does not grant permission to edit them. Fixed tabs remain code-defined. **Not declared** means the screen has not adopted a named screen template. The View kind, Template, and Routes and aliases column headers show this guidance on hover.

Every screen name links to `/ui/screens/{screenKey}`: composed records retain their established keys (for example `sales.customers.detail`); conventional pages use stable source-derived keys (for example `pages.masterdata.customers.index`). Details show source identity, technology, template, routes/aliases and Static/Configurable presentation capability. Only registered composable screens offer the existing widget/layout inspector: code-owned owners/regions/tabs/capabilities, saved layouts, defaults and public Work as assignments. The index needs no layout-store reads; static detail pages do not read layouts. Require ReadScreenLayouts on index and detail, and retain per-layout authorization, no-store, read-only behavior and bounded layout paging. Legacy `?screen=` bookmarks redirect to the detail route. No fabricated record links or central assignment mutations.

## View kind footer

Every page using the shared shell labels its presentation in the footer: **Static view · Razor** for conventional pages; **Configurable view · Role layout** for registered composed record or collection views using role layouts, including code-default fallback; **Static view · Code-defined layout** for fixed composed tabs. Classification uses already prepared composition/tab metadata and the code-owned record/collection catalogs, never extra business or layout queries. The label describes presentation capability, not the viewer's permission to edit. On configurable views, `_EntityLayoutSettings` adds the gear for a supported local editor URL when the viewer has layout read and manage permissions. It provides an inline SVG, accessible name, tooltip and a 44px target without JavaScript or icon-font dependencies. The local-only **Grid** toggle sits in the same footer group; **Trace** remains in the header.

## Screen templates gallery

Configuration → **Screen templates** (`/ui/templates`), also linked from Screen Management, shows labeled anatomy previews and links to real implemented examples for List, Master, Editor and Transaction. It requires ReadScreenLayouts, reads no business records or saved layouts, and offers no mutations. Previews are structural diagrams, not fake business records or live widget models. A **screen template** is a code-defined family; a **screen** is a concrete page; a **saved layout** configures widget presentation for one composable screen/role. Collection screens stay outside RecordScreenRegistry. The Customers, Items and Vendors lists are explicitly registered as `customers.list`, `inventory.items.list` and `purchasing.vendors.list`. Their results use the shared collection role editor at `/ui/screens/{screenKey}/layout`, with no fabricated record UUID. Their flat filter bars keep a single visible Search action and stay in place when results are hidden.

## Screen inspector

The opt-in local inspector uses a trace waterfall, not per-row progress bars: all spans share a millisecond ruler and continuous gridlines, hierarchy comes from parent span IDs, and actual offsets/durations position each bar. Request/screen/data colors describe categories; error color is separate, and a short duration is not automatically success. Preserve tiny spans as visible markers. Rows support keyboard inspection of exact span metadata. Keep one horizontally scrollable chart on small screens so labels and timing never lose alignment. Show only measured metrics and available capabilities, not placeholder SQL/widget counts or empty Context/Composition tabs. See [composable UI](composable-ui.md).

For structural inspection, the local-only `?grid` flag labels/outlines the actual Screen → Region → Widget containers using their stable keys. Labels stay in normal flow, not over interactive controls; empty regions are still visible. Omitted/denied widgets remain omitted. `?grid&debug` combines outlines and the trace inspector. No identities are invented for ordinary HTML sections or currently unregistered fields/controls.

## Record references: links, not UUIDs

When a UI references an existing business record, link to its canonical page instead of displaying a bare UUID. Prefer the document number or master number/name as the link label (for example, “Sales order SO-0012” or “VENDOR-01 · Vendor name”). Route by the stable UUID; editable business numbers are labels, not foreign keys. Resolve labels in batches, not one query per row. Do not guess an entity type from a UUID or turn line IDs into order URLs: resolve the owning document explicitly. Preserve read authorization and normal Razor encoding. Unknown/unavailable references may remain clearly labeled diagnostic text; command IDs and evidence without a navigable record are not fabricated links.

Purchase proposals separate current totals, input problems, buyer exceptions and eligible vendor lead times. Incomplete inputs remain explicit even when netted shortage is zero. Sales/purchase issues link to their orders, excess line-level supply links to its owning PO, vendor options link to vendor maintenance, and proposal selections link to proposal detail. These are read-only navigation links, not implicit commands.

Sales-order Logistics shows the freight provider retained on each shipment (or “Not recorded”) and links each stock movement to `/stock/movements/{id}`. The read-only movement page uses Stock's authorized history boundary and displays quantity, item/warehouse links and retained evidence. The optional provider is captured when shipping; it does not change historical shipments or book a carrier.

## Conventional sales-order maintenance

`/sales/orders/{id}` owns normal document actions plus ship-to/bill-to selection, freight and tax. `/edit` owns the atomic header/line draft save and links back to the delivery section with an explicit save-before-leaving notice. Delivery and tax are separate antiforgery-protected forms, reusing the existing domain commands, permission/state checks and failure handling. Non-draft delivery is read-only. `/order-to-cash/orders/{id}` remains the guided workflow, not a prerequisite for routine document maintenance.

## Sales-order progression

March down the page: agreed lines and delivery → payment/funding → logistics → Accounts receivable. Keep shipment history above the billing handoff. Successful scheduling and partial shipments return to the fulfillment handoff; completed shipments return to the Warehouse → Accounts receivable handoff below logistics, never back to funding. Invoice records, review/post and receipt application live after that handoff, with one finance workspace rendered per page. Explicit cash/funding actions remain in Payment and terms. Early billing remains available independently of shipment progress; the handoff must not imply unshipped goods have shipped.

## Purchase-order progression

Purchase orders follow agreed lines → Payment and terms → Logistics/physical receipts → Accounts payable.
Line edits return to Add a draft line, not the payment workspace. PREPAY funding calls out
Purchasing → Accounts payable; accepted, released orders hand off to Planning for scheduling
and Warehouse for physical receiving. Completed receipt redirects to the Accounts payable
handoff; partial receiving stays with the receiving handoff. AP matches bills to received
quantities, independently of remaining receipts. Payment assignment is not invoice settlement.
Only one financial workspace is rendered, in funding or billing as appropriate.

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
posted on-hand by warehouse (including inactive warehouses and zero balances with movement history),
and open demand from accepted sales-order lines less posted shipments. Missing schedules are explicit.
Quantities use the item's stocking unit; on-hand is not reserved stock or available-to-promise.
Vendor and demand lists are paged independently; demand totals cover all matching lines.
Stock and demand share a repeatable-read snapshot and resource authorization includes off-page
documents used in totals. Item maintenance lives at `/master-data/items/{id}/edit`;
successful creation or editing returns to the overview.

## First pass

- `Pages/Shared/_Layout.cshtml` owns the workspace shell, dev/test notice and skip target.
- `Pages/Shared/_Navigation.cshtml` owns grouped destinations. Exact destinations use `aria-current="page"`; descendant forms/details use `aria-current="warehouse"` on their parent list. Query parameters do not change navigation selection. Ledger overview is exact-only, so it does not compete with Accounts or Journals.
- Desktop navigation is independently scrollable and sticky; narrow viewports use a native disclosure. Both render the same partial, with only the appropriate copy displayed and exposed to accessibility APIs.
- The home page groups tasks by business purpose instead of presenting every destination as an equally weighted card. This is navigation, not a dashboard: no invented metrics or activity.
- `wwwroot/css/tokens.css` defines a small primitive → semantic → contextual token contract. `site.css` consumes roles for surfaces, text, actions, fields, feedback, fonts and density. Extend the contract rather than hardcoding component colors.
- Compact density is the application default. Controls retain a 2.5rem minimum height. Light/dark initially follows the OS/browser preference. The header’s “Dark mode” toggle saves an explicit light/dark choice in localStorage (`derp.theme`). `wwwroot/js/theme.js` restores it before styles load to avoid a wrong-theme flash. Storage failures do not prevent switching for the current page. Without JavaScript, CSS still follows the system preference and the inactive toggle remains hidden. Theme colors use CSS `light-dark()` with the root `color-scheme` (modern browsers).
- Separate content primarily through headings, spacing and rules. Reserve boxes for meaningful containers and feedback. Error boundaries and text supplement color; focus is visible.
- Keep wide tables in their scroll containers and numeric columns right-aligned with tabular figures. Main layout must reflow rather than acquire a fixed page width.
- New-tab links use Lucide's external-link SVG, not visible “(new tab)” suffixes. `ExternalLinkTagHelper` automatically adds the decorative icon, screen-reader notice and `noopener` to Razor anchors with a new browsing-context target. Ordinary same-tab links stay unchanged; do not hand-add a second icon or notice.
- Onboarding module progress emphasizes required verified counts and a labeled native progress bar. Optional verified, optional skipped and dependency-blocked counts remain separate. A module with no required items shows that explicitly, not a misleading full bar. Progress is retained verification, not automatic completion or runtime readiness.

This pass changes presentation only. Antiforgery, command IDs, concurrency fields, authorization boundaries, audit labels and posting behavior remain unchanged. It does not make the permissive dev actor a production authentication system.

## Role-based Open Work

`/open-work` opens a department overview, regardless of the saved role preference.
Each department card links to its existing explicit `?role=` queues. Cards use a muted
surface for empty queues and a brighter role-colored surface/border for outstanding work;
visible status text and queue-entry counts supplement color. Counts sum queue membership,
not unique documents or actionable commands. If any queue is unavailable, the card shows
an unavailable state without a misleading partial total. Existing authorized queries supply
these read-only summaries; scoped owner reads run sequentially. Department detail includes
an **All departments** link, and the role selector/persistence behavior is unchanged.

`DepartmentWorkTests` covers empty/active/unavailable aggregation; Open Work integration
tests cover overview links and existing department queries. These changes passed 30 focused
tests (22 summary/validation/role tests and 8 Open Work tests).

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

## Chart of accounts

`/finance/accounts` groups each bounded page of search results into native, initially open
account-type folders, ordered Asset → Liability → Equity → Revenue → Expense. Each folder
shows a page-local count and an account table with UUID-backed number links, names and status.
Search, pagination and inactive records are unchanged; folders are presentation, not new
posting entities or a persisted custom hierarchy. Disclosures work without JavaScript.
A right-hand read-only guide explains GL, all five types and draft-versus-posting behavior,
and links to the existing GL guide. It stacks below the accounts on narrower screens.
Shared tokens support both themes. `GlPageTests` covers grouping, filtering, encoding,
empty results, pagination and guide content (14 focused tests passed).

## Standalone vendor bills

Procure to Pay → Vendor invoices offers **Enter vendor bill** at `/procure-to-pay/invoices/new`.
The expense-only entry form captures a vendor, external bill number, dates/term overrides and
1–100 account/description/amount lines. Add/remove-last-line forms preserve inputs and the stable
draft UUID without JavaScript. Draft saving is separate from review/posting and does not create GL.
The learning panel teaches expense/AP accounting and the separate payment/application steps.

The shared invoice detail renders expense-account links instead of receipt quantities or a fake
source order, and uses an expense-bill process map/hints. Existing payment entry and application
settle either invoice kind. See [vendor bills](vendor-bills.md) for API/MCP/CLI, setup, migration,
authorization and testing. Browser checks cover the full bill/payment cycle in both themes and
320/390/768/1440 widths with and without JavaScript, against a disposable v23 database.

## Journal posting account dropdown

Manual draft journals use a searchable account-number combobox. With JavaScript, a wider
viewport-constrained flyout groups active accounts into Asset / Liability / Equity / Revenue /
Expense folders, matching the chart-of-accounts metaphor. Each option shows number and name;
search matches number, name or type and hides empty groups. The flyout supports arrow keys,
Enter, Escape, Tab, pointer selection, outside dismissal and an explicit empty state. Selecting
an option never submits a posting. It opens below or above as space permits, and stays within
the viewport on narrow screens. Input alignment and the hint below Account number are preserved.

The input retains autocomplete=off and data-1p-ignore. Without JavaScript, native datalist
suggestions remain available (flat because browsers control their rendering). The submitted
value remains the public account number. Suggestions load only for editable manual drafts;
the server still resolves the exact number and rejects missing/inactive accounts, stale
versions and process-owned/posted edits. Failed appends retain the attempted number.

Verification: 26 focused GL/journal tests and two browser tests passed. Browser checks used a
disposable database, both themes at 320/390/768/1440, grouped filtering, flyout width/viewport
containment, keyboard and pointer selection, empty results, alignment, active/inactive filtering,
encoded labels and successful appends with and without JavaScript.

## Account selection and creation

`_AccountPicker.cshtml` is shared by Sales posting and Purchase invoice settings. Role type
and common number ranges appear below Select existing / Create new. Creation
asks for Number then Name. The role fixes the type; number ranges are advisory and custom
numbers remain allowed. New accounts and mappings save together through the settings owner,
not an independent form or client-side insert. Invalid saves retain all attempted inputs.
The standalone `/finance/accounts/new` follows the same type/range/number/name progression.

`account-picker.js` switches visible fields without clearing values or submitting anything,
and updates standalone range hints when Type changes. Native mode selection and both sets
of fields remain usable without JavaScript. Browser coverage in `account-picker.spec.ts`
checks both themes at 320/390/768/1440, unique IDs, retained edits, atomic sales creation and
no-JavaScript purchase creation against a disposable database.

## Reusable learning panel

`Pages/Shared/_LearningPanel.cshtml` and the typed `LearningPanel` model render a native
disclosure around a caller-owned read-only content partial. Wrap the panel and business
content in `.learning-layout`: open learning sits in a right column on wide screens and
below business content on narrower screens; closing it returns the full width to the work.
The Show learning / Hide learning summary remains available. No modal, focus trap or
business form submission is involved.

The shared browser cookie `derp.learning` defaults to visible; only `hidden` closes it.
Razor reads the cookie before rendering, avoiding a client-side visibility flash.
`learning-panel.js` stores explicit toggles for one year with Path=/ and SameSite=Lax
(and Secure on HTTPS). This preference applies across all learning panels, not to
authorization or business settings. Without JavaScript the cookie is still respected
and native disclosures still toggle, but new choices are not persisted. Blocked cookies
leave the disclosure usable for the current page.

Accounts reuses its existing guide; Journals explains entry context, account-level
postings, a balanced illustrative cash-sale example, and draft versus posted behavior.
Neither guide fetches or changes business records. Adding help requires a typed model
and a content partial, not another cookie handler or page-specific script.

Verification: 23 GL page tests, 6 Node component tests and 3 Playwright tests passed.
Browser checks used a migrated disposable database, both themes at 320/390/768/1440,
open/closed layout, keyboard toggling, cross-page/reload persistence, retained search
input, no business POSTs and no-JavaScript reopening.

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
Expected receipts are not customer delivery promises. Totals span warehouses, and a single shipment still
requires sufficient stock at its chosen warehouse. Missing demand destinations show unknown ATP rather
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

## Raw configuration viewer

`/configuration` is a read-only Setup diagnostic over `configuration.configuration_entries`,
guarded by `ReadConfiguration`. It does not edit arbitrary keys, resolve effective settings,
or introduce configurable behavior/FDD questions. GET filters cover case-insensitive literal
key containment, exact case-sensitive environment or global-only scope, and active/inactive/
deleted/all status. Defaults show active, nondeleted rows across scopes. Stable key/environment/
ID ordering bounds results to 50 rows with a lookahead; pagination retains filters.

Values are omitted from the database projection by default. **Show stored values** opts into
plaintext diagnostics; credential-like keys are redacted before rendering. Key-name redaction
is conservative, not a guarantee that arbitrary JSON or other values contain no secrets.
Razor encodes values, and responses disable caching. No effective-runtime values, host
connection strings or environment-variable values are inspected. This remains a permissive
dev/test workspace, not a new production authentication boundary.

`ConfigurationViewerTests` and `ConfigurationViewerWebTests` cover permission denial,
scope/status/key filters, invalid inputs, pagination, HTML encoding, hidden/redacted values,
no-store headers and unchanged row versions. `ClientApp/browser-tests/configuration.spec.ts`
covers no-JavaScript filters/reset and both themes at 320/768/1440 widths. It needs a migrated
database via `ConnectionStrings__Derp`; verification used a freshly migrated disposable database.

## Database reference

`/documentation` links to **Database reference** at `/documentation/database`. The landing page
shows a responsive company-database ownership map with platform, business, setup/integration,
cross-module read-model and PostgreSQL/other categories. Schema names and table/view counts
come from a read-only PostgreSQL catalog query against the connected database, including empty
schemas and migration history tables. Internal PostgreSQL schemas are omitted. Categories and
purpose descriptions are documentation metadata, not permissions or transaction boundaries.
Unknown or extension-owned namespaces remain visible under PostgreSQL/other. Dedicated read-model
schemas are not invented when absent; search, reporting and messaging need not have separate schemas.
A failed catalog read shows an unavailable state, not a fictitious zero-schema database.

The model-based ERD and searchable table reference live beneath this landing page at
`/documentation/database/erd`. Existing `/documentation/erd` routes remain readable aliases;
all generated links use the new nested routes. ERD pages link back to Database reference.
The live catalog overview and the ERD have deliberately different sources: deployment metadata
versus current EF mappings. Only schemas covered by the ERD offer mapped-table links.
No company rows are queried and no migrations or business operations are executed.

## Database ERD

`/documentation/database/erd` renders a locally bundled Mermaid `erDiagram` with native assembly subgraphs
(requires Mermaid 11.17+). Crow’s-foot cardinalities reflect FK nullability and uniqueness;
identifying relationships use solid lines, other relationships use dashed lines. `ErdCatalog` reads the current design-time EF relational models without opening
database connections. Excluded cross-module stub tables are not duplicated; declared foreign
keys connect the owning tables. This is a code-model map, not deployed-schema inspection or
an inferred document-lineage graph. IAM and migration infrastructure are outside this first pass.

Table borders reuse `ErpRoles` colors; explicit assembly labels supplement color.
Subgraph titles are underlined native SVG links to their assembly diagrams, with keyboard
activation and focus styling. The separate assembly link bar and color legend are removed;
a collapsed **Assembly links** disclosure preserves navigation without JavaScript. Table links
remain independent rather than being nested inside an assembly link.
The root `/documentation/database/erd` is a compact overview: table names only inside assembly subgraphs,
with no attribute rows. Assembly links navigate to `/documentation/database/erd/{assemblyName}` (for example,
`/documentation/database/erd/DERP.Customers`), where entities show every mapped column in native attribute rows, including combined PK/FK
keys and nullable type markers (`?`). The viewer places column names before types by reordering
Mermaid’s measured SVG cells and their divider; exported Mermaid retains its required type-first syntax.
PostgreSQL type whitespace becomes underscores in Mermaid;
exact SQL type names remain available in native table disclosures, with copyable Mermaid source
available without JavaScript. Assembly selection uses route-based read-only GET links, not query
strings, and limits edges to that assembly. Tables link through native SVG anchors to
`/documentation/database/erd/tables/{schema.table}`, showing columns, keys, nullability and incoming/outgoing
foreign-key links. `/documentation/database/erd/tables` provides a GET search by table or assembly, usable without
JavaScript. The same definition links appear in the diagram's fallback table list.
The diagram panel expands to its full content height without internal scrollbars. Zoomed
content uses page scrolling; Fit diagram returns it to the available width. Native SVG links
remain keyboard accessible; shared surface/text tokens support both themes.

`ErdPageTests` covers ownership, cross-assembly keys, navigation, filtering and unknown assembly
requests. `ClientApp/browser-tests/erd.spec.ts` covers Mermaid rendering, subgraphs, zoom,
320/768/1440 viewport containment in both themes and no-JavaScript definitions/source.

## Mermaid diagrams and light/dark mode

Mermaid's `base` theme is not the application's active theme: it emits fixed light
fills and dark strokes into SVG. Changing the page background alone leaves bright
clusters and nearly invisible dependency arrows in dark mode.

Style generated SVG with page-scoped semantic CSS tokens, overriding Mermaid's
generated rules where needed. Cover node and cluster fills/borders, SVG text
(including nested tspans), edge strokes, and marker fills/strokes. Flowchart
arrowheads are filled; ERD cardinality markers are intentionally unfilled.
The module graph (`wwwroot/css/modules.css`) follows this pattern alongside the ERD.
Live CSS tokens follow both the system preference and the saved header toggle
without re-rendering the graph or resetting zoom.

For each Mermaid view, browser-test actual computed SVG colors in both light and
dark modes, including switching themes after rendering. Check fills, labels, edges
and markers—not just the surrounding panel—and retain zoom/navigation coverage.
Do not rely on a one-time `prefers-color-scheme` check or Mermaid's default palette.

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

`WorkspaceLayoutTests` covers current-warehouse output, landing-page grouping, CSS inclusion and the skip target without database setup. The broader web suite exercises existing business operations against disposable PostgreSQL databases.

Browser smoke checks for the first pass covered Home, General Ledger and New journal at 320, 390, 768, 1024 and 1440 CSS pixels in light and dark modes: no page-level horizontal overflow; mobile disclosure, current destination, skip-link focus, antiforgery and hidden command ID checked. Data-heavy detail screens still warrant individual visual passes; this is a shared foundation, not a claim that every workflow has been redesigned.
