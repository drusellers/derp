# Sales order step order

## Context
New sales orders currently lead with delivery/freight/tax before line entry and always render Logistics. The intended sequence is lines → ship-to/bill-to → freight/tax → approval/funding → logistics.

## Approach
- Arrange the detail page as **lines and line entry → delivery addresses/freight/tax → payment/terms and acceptance/funding → logistics**. Empty drafts lead with Add a draft line; omit their delivery action panel and logistics rather than displaying unusable work.
- After at least one line exists, show the existing combined ship-to/bill-to and explicit freight-entry form. Only offer tax calculation after delivery has been saved and tax is required. Keep the existing disclosure behavior for saved delivery and current tax. No automatic freight quoting and no new address-only save step.
- Apply the same action prerequisites on the secondary `/charges` page so it does not advertise premature work. Keep saved snapshots and tax history readable, including if all draft lines are removed.
- Show new scheduling/shipping controls only for `Accepted` orders with `Credit.ReleaseAllowed`. This accommodates PREPAY funding and eligible credit terms without requiring all orders to prepay. Preserve existing shipment history regardless of a subsequent credit hold or terminal order status; when blocked, history remains read-only and no new logistics actions appear.
- Filter Schedule/Ship out of the available-action selector until ready. Explicit stale `?operation=Ship` or `Schedule` links must show a prerequisite explanation and recovery link, not an executable logistics form; failed POST validation/evidence must remain visible. Keep financial continuation parameters working so funding can still be completed from old links.
- Align `NextStep` with line entry, missing delivery, required tax, acceptance, then funding/release and logistics. Prevent the existing unfunded hint from reselecting a hidden logistics form through `Input.Action`.
- This is workspace sequencing, not a new domain policy: retain command handlers, authorization, idempotency, concurrency, tax invalidation and execution-time graph checks. Do not impose new mandatory bill-to selection or delivery requirements on tax-free domain submissions.

## Files to modify
- `src/hosts/DERP.Web/Pages/OrderToCash/Orders/Details.cshtml`
- `src/hosts/DERP.Web/Pages/OrderToCash/Orders/Details.cshtml.cs`
- `src/hosts/DERP.Web/Pages/OrderToCash/Orders/Charges.cshtml` — align advertised actions with prerequisites.
- `tests/DERP.Web.Tests/SalesTaxWebTests.cs` — delivery/tax sequence regressions.
- `tests/DERP.Web.Tests/SalesOrderWorkflowWebTests.cs` (new partial fixture) — stage visibility, stale links, history and recovery.
- `src/hosts/DERP.Web/ClientApp/browser-tests/order-workspace.spec.ts` — empty-draft sequence and logistics release expectations; keep purchasing assertions unchanged.

## Reuse
- Detail model `NextStep` already directs empty drafts to add a line and accepted unfunded orders to funding.
- Existing `Credit.ReleaseAllowed`, `DeliverySaved`, and `TaxCurrent` state.
- Existing `_OrderDeliveryActions.cshtml`, `OrderDeliveryForm`, and line-entry forms; no new wizard framework.
- `SalesOrderTaxWorkflow.CalculateOrderTax` already enforces draft + saved ship-to + nonempty lines before invoking the provider. `SetOrderDelivery` snapshots addresses/freight and invalidates tax; keep both unchanged.
- `DetailsModel.OperationForms` remains the operation catalog; derive a filtered display collection rather than duplicating definitions or changing shared purchasing behavior.
- `WebWriteTests` helpers (`Master`, `Create`, `OrderAction`, `Post`, `Get`, `Hidden`) and `SalesTaxWebTests` tax-enabled host fixture. Browser `exerciseDelivery` and `exercise` already cover mobile/desktop, light/dark, and financial continuation.

## Steps
- [x] Add narrowly named model presentation predicates for lines/delivery/tax readiness and logistics readiness/history; derive the displayed operation list and stale-link handling without weakening command validation.
- [x] Move lines and Add a draft line ahead of delivery; move logistics below approval/payment workflow. Suppress draft shipping/remaining/fulfillment columns so line entry is commercial, not premature logistics; retain factual history for processed orders.
- [x] Gate detail and charges action rendering, keeping validation messages and historical evidence available. Reuse existing forms and disclosures; retain optional bill-to and explicit zero freight.
- [x] Update next-step guidance, operation selection and stale-link recovery. Do not render Schedule/Ship forms or selector choices before acceptance/release.
- [x] Extend server-rendered and browser regressions, updating only sales expectations that currently require a disabled Ship form during funding.

## Execution notes
- Implemented sequencing, delivery/tax prerequisites, gated logistics controls, stale-link recovery and retained shipment history. Added `SalesOrderWorkflowWebTests.cs` and adjusted existing sales UI/browser expectations; purchasing behavior is unchanged.
- Build succeeds (two existing nullable warnings); 18 focused workflow tests passed, plus the initial three new stage cases passed before the credit test was extended to cover real shipment history. Four failure-description unit tests, five frontend unit tests, TypeScript checking and `git diff --check` pass.
- The initial full web suite reported 472 passing / 14 failing. Six failures related to changed sales UI expectations were subsequently corrected and the focused tests passed. Other failures are outside this workflow; the full suite has not been rerun successfully.
- Final database/browser verification is blocked by the Docker PostgreSQL volume being 100% full (`No space left on device`), followed by server crashes. Browser tests timed out on customer creation, before exercising this change. The final extended shipment-history regression compiles but could not execute after that failure. No unrelated databases were removed. Disposable browser database: `derp_order_steps_browser_1792763168` (cleanup could not complete while PostgreSQL was failing).

## Verification
- Run `dotnet build derp.slnx` and `dotnet test tests/DERP.Web.Tests/DERP.Web.Tests.csproj` using the repository’s disposable PostgreSQL test setup. Do not mutate Dru’s supplied order to test.
- With an explicitly selected disposable migrated database and an already built Web host, run `npm run test:browser -- order-workspace.spec.ts` from `src/hosts/DERP.Web/ClientApp`.
- Assert DOM order and visibility: empty draft exposes line entry, not delivery/calculation/logistics; populated draft exposes addresses/freight; saving delivery exposes required tax; line changes invalidate tax; removing the last eligible line hides later work again. Check both detail and direct charges routes.
- Cover accepted-but-unfunded PREPAY, funded-but-still-draft, accepted eligible credit terms, credit hold, release after cash assignment, and old Schedule/Ship URLs. Funding remains usable without showing premature logistics controls.
- Record a real shipment in test fixtures, then introduce a credit hold: shipment links/history stay readable while scheduling/shipping controls disappear. Closed/cancelled/rejected orders must not gain logistics commands.
- Retain tax-provider failure, attempted freight values, optional bill-to, explicit zero freight, accounting continuation, terminal history, and execution-time graph protections.
- Browser checks: keyboard flow, JavaScript disabled, 390px/1440px, light/dark, no nested forms or horizontal overflow. Purchasing workflow remains unchanged.
