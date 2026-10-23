# Process orientation drawer

## Context
Add a collapsible drawer at the top of Order to Cash and Procure to Pay pages so users can see where the current screen/action fits in a left-to-right process flow. Include ownership swimlanes and keep the presentation reusable for future pipelines.

## Approach
- Confirmed: detailed process map for both Order to Cash and Procure to Pay, visual only (no node links), closed on every page load, no persisted open state.
- Use a native disclosure above page content, with left-to-right connected stage nodes and a clearly highlighted current stage.
- Confirmed swimlanes now: Sales (Order to Cash) or Purchasing (Procure to Pay), Warehouse, Accounting. These describe typical ownership, not configured IAM roles.
- Use compact rectangular nodes connected with arrowheads. Place sequential stages in shared columns across lanes, with elbow connectors when ownership changes. Keep connectors decorative and the stage sequence available as semantic HTML.
- Order to Cash main path: **Order** (Sales) → **Schedule** (Warehouse) → **Ship** (Warehouse) → **Invoice** (Accounting) → **Record customer receipt** (Accounting) → **Apply receipt** (Accounting).
- Procure to Pay main path: **Purchase order** (Purchasing) → **Schedule** (Warehouse) → **Receive goods** (Warehouse) → **Vendor invoice** (Accounting) → **Record vendor payment** (Accounting) → **Apply payment** (Accounting).
- Show **Assign prepayment** as an Accounting branch associated with the order, outside the main sequence; assignment is not invoice settlement. A concise note explains prepayment can occur early, billing/fulfillment can overlap, and closing an order does not settle invoices.
- Collapsed summary remains informative: e.g. “Order to Cash · You are here: Ship”. No node is a link or button.
- Separate current screen/action from document completion and command authorization. Partial fulfillment, invoicing and settlement already coexist in the domain.
- Existing detail models expose `SelectedOperation.Action`, including suggested defaults and retained failed submissions. Use this resolved action rather than raw query parameters to orient the marker.
- Confirmed marker semantics: current screen/resolved selected action, never document-progress tracking. Use exactly one “You are here” label and `aria-current="step"`; do not mark preceding nodes as completed.
- Mapping: order list/new/charges and ordinary edit/submit/revise/cancel/close → Order; Schedule/PreviewSchedule → Schedule; Ship/Receive → physical-goods node; PrepareInvoice and invoice list/Post/Cancel → Invoice; invoice Apply → Apply receipt/payment; receipt/payment list/new/details → Record receipt/payment; AssignPayment → Assign prepayment. Preserve selected-action orientation after failed POSTs and use the existing resolved suggested action on default detail GETs.
- Supplier-item setup, planning, master-data and finance pages are not part of these pipelines and do not show this drawer.
- Keep the map left-to-right on narrow screens inside its own keyboard-scrollable, labeled region; no page-level overflow or vertical restacking of the sequence. Role labels stay visible, and a small optional progressive-enhancement script scrolls the current node into view when opened (no focus stealing). Native disclosure and manual scrolling work without JavaScript.
- No new graph engine, React island, domain queries, permissions, migrations or command behavior.

## Files to modify
- `src/hosts/DERP.Web/Pages/Shared/_Layout.cshtml` — shared insertion point.
- New `src/hosts/DERP.Web/Pages/ProcessMap.cs` — typed lanes/stages/edges, two pipeline definitions, explicit Razor-page route mapping and resolved-action overrides for the four existing order/invoice detail model types.
- New `src/hosts/DERP.Web/Pages/Shared/_ProcessDrawer.cshtml` — shared native disclosure, semantic stages and decorative connectors.
- `src/hosts/DERP.Web/wwwroot/css/site.css` — flow layout and responsive styling.
- New `src/hosts/DERP.Web/wwwroot/js/process-drawer.js` — scroll current node into view only when opened; no storage or automatic opening.
- `src/hosts/DERP.Web/wwwroot/css/tokens.css` — process-map semantic aliases only if needed, using existing theme primitives.
- New `tests/DERP.Web.Tests/ProcessDrawerTests.cs`; extend existing partial `WebWriteTests` integration coverage for selected operations/failed submissions.
- `docs/ui-design.md` — usage and semantics.

## Reuse
- `_Layout.cshtml`: shared main-content shell and existing native disclosure precedent.
- `_Navigation.cshtml`: route-based current-location selection and pipeline destinations.
- `_WorkflowHint.cshtml`: existing contextual next-action teaching, which remains separate.
- `OperationForm.cs` and both order detail models: resolved selected actions and guidance distinguish scheduling, physical goods, invoice preparation, funding assignment and settlement; no new domain workflow engine is needed.
- `_StatusBar.cshtml`: document facts remain separate from process orientation.
- Existing semantic theme/density tokens and Razor Pages routing.

## Steps
- [x] Resolve visual and interaction choices with Dru.
- [x] Inspect current workflow stages, resolved action defaults and existing test patterns.
- [x] Define typed process metadata, explicit route/action mapping and safe fallback to the page’s document stage for unknown actions; no reflection or raw-query interpretation.
- [x] Render the shared drawer once in `_Layout.cshtml`, immediately above `RenderBody()`, only for recognized process pages. Keep definitions and mapping in one presentation helper so pages need no repeated markup.
- [x] Build three swimlanes with a cross-lane left-to-right main chain, the prepayment branch, theme-aware current-stage border/fill and visible “You are here” text. Use shared tokens, CSS grid and decorative SVG connectors; no diagram dependency.
- [x] Add local overflow handling and open-time scroll enhancement without persistence. Opening/closing must not submit forms, navigate or affect entered values.
- [x] Add mapping/render/integration tests and document the reusable pattern in `docs/ui-design.md`.

## Verification
- Unit-test both pipeline definitions, connected stage/branch references, all supported route mappings and action mappings; verify unrelated routes yield no map.
- Render/integration tests: drawer occurs once before page heading, is initially closed, exposes three lanes and exactly one current marker, has no node links/forms, and reflects resolved default selections, explicit operations and failed submissions. Cover list/new/details/charges for Order to Cash and list/new/details for Procure to Pay; supplier-item setup must remain excluded.
- Run `dotnet test tests/DERP.Web.Tests/DERP.Web.Tests.csproj` (PostgreSQL-backed tests use the repository’s existing disposable database setup).
- Browser-check both pipelines at 320, 390, 768 and 1440 CSS pixels in light/dark themes: closed on navigation/reload, keyboard disclosure, readable arrow routing/ownership handoffs, current-stage visibility, local scrolling and no page-level overflow.
- Check no-JavaScript disclosure/manual scrolling, visible non-color current indication, screen-reader lane/stage order, and unchanged unsaved form values after opening/closing. Existing operation forms and document status/next-step hints remain unchanged.
