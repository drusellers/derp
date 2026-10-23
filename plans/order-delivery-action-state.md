# Delivery, freight and tax: contextual action state

## Context
The order detail page always renders both draft delivery/tax action panels, even after saving delivery and calculating tax. Their summary is near the top, but the forms are below the lines and add-line panel. Completion should be visible beside the work, without leaving completed forms open.

## Approach
- Consolidate the delivery/freight/tax summary and actions into the existing top section; preserve `#order-delivery` links.
- Derive pending versus completed presentation from saved order facts, not transient success messages. Delivery is saved when `ShipToId` exists; tax is current when `CurrentTaxCalculationId` exists. Neither a zero freight charge nor zero tax means incomplete. Bill-to is optional.
- Confirmed UX: completed forms live inside native, initially closed `<details>` controls labeled **Change delivery and freight** and **Recalculate tax**. The saved summary remains visible. No JavaScript is required.
- Initial draft: show the delivery form; do not present tax as the next task before delivery exists. After delivery save, collapse delivery editing and show pending tax calculation. After successful calculation, collapse both. Delivery saves or line changes invalidate tax and reveal the pending calculation again.
- Non-draft orders remain summary/history-only. Keep a nearby saved-address/tax-history link for all orders; remove the redundant jump-to-forms button.
- Preserve existing command handlers, tax invalidation and non-draft protections. This is presentation only: no migrations, new completion flags, graph changes or configuration changes.
- Put delivery/tax success feedback and relevant validation beside this section. Track which delivery handler was attempted before validation so failed edits/recalculations stay open, including malformed input and provider failure. Retain submitted values and command IDs; hydrate unsubmitted delivery fields from saved order facts on unrelated POST failures, without overwriting attempted input. Avoid duplicating the existing financial confirmation farther down the page.

## Files to modify
- `src/hosts/DERP.Web/Pages/OrderToCash/Orders/Details.cshtml`: consolidate the summary/actions, preserve one `order-delivery` anchor, add collapsed completed controls and local feedback.
- `src/hosts/DERP.Web/Pages/OrderToCash/Orders/Details.cshtml.cs`: small presentation properties for completion/attempt state and failed-request hydration/feedback routing.
- `tests/DERP.Web.Tests/OrderWorkspaceTests.cs`: state progression, layout, input retention and error regressions.
- `src/hosts/DERP.Web/ClientApp/browser-tests/order-workspace.spec.ts`: focused draft delivery/tax browser scenario.
- `src/hosts/DERP.Web/wwwroot/css/site.css`: only minimal spacing adjustments if necessary; reuse existing responsive styling.
- Keep `Pages/Shared/_OrderDeliveryActions.cshtml`, `Pages/OrderDeliveryForm.cs` and standalone Charges behavior unchanged unless a small backwards-compatible presentation option is essential.

## Reuse
- `_OrderDeliveryActions.cshtml`: existing forms and command IDs.
- Details summary: saved address links, freight, tax and current-calculation status.
- Existing `DetailsModel.SaveDelivery`, `OnPostDeliveryAsync` and `OnPostCalculateAsync`: graph-backed commands, provider-failure handling and redirect to `#order-delivery`.
- `SalesOrderCharges.SetDelivery` sets ship-to and explicit shipping (including zero), marks tax required and invalidates prior tax via repricing. `SalesOrder.CurrentTaxCalculationId` is the authoritative current-tax fact.
- Existing native `<details>` edit-line controls, role styling, `_WriteValidation`, `Confirmation` feedback and `order-charges-summary` CSS. Preserve decision-graph ownership headers inside actionable forms.
- Existing standalone `Orders/Charges.cshtml` for saved snapshots/history and unchanged standalone entry; `SalesTaxWebTests.cs` already covers its workflows.
- Browser test helpers and Web test disposable-database fixtures; no new workflow abstraction.

## Steps
- [x] Confirm completion facts and collapsed edit/recalculate UX.
- [x] Add small fact-derived presentation/attempt state; hydrate saved values on unrelated failed POSTs without losing delivery attempts.
- [x] Move existing forms inside the top summary section and apply pending/collapsed rendering; remove the distant section and self-jump button.
- [x] Render local success/error feedback and open attempted controls after failures; retain one stable anchor and unique accessible IDs.
- [x] Extend Web and browser tests for each transition and standalone/non-draft regressions.

## Verification
- Run `dotnet build` and Web tests filtered to `Order_workspace`, `Sales_tax_addresses` and affected fulfillment tests; then the broader Web suite if practical. Review `git diff --check`.
- Assert initial draft → delivery saved → tax current → explicit edit/recalculate → tax invalidation after delivery/line changes → recalculation. Check zero freight, zero/exempt tax, optional bill-to and repeated GETs (no writes).
- Assert exactly one `#order-delivery` section contains both saved results and forms, before the lines table; completed controls are closed after reload, pending work is visible, and non-draft orders have no mutation forms. Keep saved address links, totals and history working.
- Exercise invalid/malformed delivery, provider failure (including failed recalculation with a still-current previous result), retained command IDs, unrelated failed POST hydration and unchanged standalone Charges routes.
- Run focused Playwright tests against an explicitly selected disposable migrated database, never the live localhost company. Verify actual visibility (not just form presence in HTML), keyboard/native-details behavior with and without JavaScript, redirect anchors and nearby confirmations, mobile/desktop layout in both themes, and no overflow or nested forms.
- Read-only inspection of the supplied localhost order is allowed; do not post to it or modify its data during verification.

## Implementation results
- Completed state-aware placement and local confirmations/errors. Styled native disclosures have chevrons, hover/focus treatments and reduced-motion support.
- Added **View tax breakdown** for the current calculation: jurisdiction, tax type, taxable amount, rate and amount by order line/freight, reusing authorized `TaxHistory`. Existing Charges history remains available.
- Added a backwards-compatible `FreightValue` presentation override to retain malformed attempted freight values; standalone Charges behavior is unchanged.
- Solution build succeeded (two existing nullable test warnings); client build succeeded; `git diff --check` clean.
- Focused Web regressions: **8 passed**, including failed recalculation with a previous current result, malformed freight, unrelated failed POST hydration, zero freight/tax, optional bill-to, line-change invalidation and accepted-order read-only behavior.
- Playwright: **5 passed**, covering mobile/desktop, light/dark, keyboard editing/recalculation and no JavaScript. Used a newly created `derp_delivery_browser_*` database only; no live company data changed. Screenshots are in ignored `ClientApp/test-results/order-workspace-delivery-action-state-*/` directories.
- Full Web suite: **408 passed / 6 existing unrelated failures** (customer-address autofill markup, duplicated GL guide links, three database-free planning forms and planning date copy). Updated the affected fulfillment test to expect the stable summary anchor but no mutation forms on accepted orders.
