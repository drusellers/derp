# Sales widgets on item overview

## Context

Sales needs to answer two different questions from `/master-data/items/{id}`: what can we promise now, and what purchase orders are expected to bring more stock? Keep expected receipts separate from ATP now.

## Approach

- Put two independent widgets on the Sales role's Item Overview (`inventory.items.detail`), alongside existing item details. Follow the customer Sales layout precedent: register the widgets as eligible, then place them through the existing audited Sales role override. Preserve any existing placements and leave global defaults/other role bindings alone. No new page route or schema migration.
- Planning is the source for ATP. Factor the posted balances and outstanding demand reads out of `AvailableToPromiseInquiry` for a current-only overview query in a read-only repeatable-read transaction. Share the per-warehouse ATP-now calculation with the existing inquiry. Do not fetch PO or supplier facts on the current-only path: they cannot affect ATP now, so missing PO access must not suppress this widget. Preserve existing picker and in-flight draft-estimate contracts and their checks. Do not reuse `ItemPromise.OnHand`/`Demand` as active-only totals: those are all-warehouse totals. Show active-warehouse totals plus per-warehouse posted on hand, outstanding accepted demand (“committed,” not physical allocations), and ATP now. Floor ATP at zero per warehouse before summing; no assumed transfers. Withhold ATP if demand is unassigned rather than showing zero. Expected receipts (including today’s) never count in ATP now.
- Purchasing owns the PO lines and dates. Existing `PromiseReceipt` collapses by date and eligibility and has no PO identity/destination. Add a Purchasing-owned, authorized item-scoped projection using the same incoming criteria as `PlanningFactReader.Lines`: accepted POs only, outstanding line quantity = ordered minus received, positive remainder only. Show each line's PO number, open quantity, expected arrival, and destination. Start with plain-text PO numbers: `/purchasing/orders/{id}` also needs vendor/item, history, financial, and related-receipt permissions; `ReadPurchaseOrder` alone does not establish link eligibility. Do not load those broader records just to decide whether to show a link. No vendor pricing. Keep overdue and unscheduled lines visible with explicit labels; do not present them as dependable supply. Sort dated rows first by expected date and use stable PO/line tie-breakers.

### Authorization and empty states

Sales is a layout choice, not a permission grant. Gate composition and authorize again in the owning queries. Require item/warehouse planning and stock permissions and reads of contributing sales orders for ATP; for incoming POs require item and each contributing PO read, plus warehouse authorization before exposing destination data. Use `ReadWarehouse` for named destinations/warehouse rows. Do not silently publish partial totals or an empty table when data is denied; map authorization failures to a generic unavailable state in that widget only (the composer propagates loader exceptions). Do not swallow cancellation or unexpected errors. Distinguish zero/no open POs from incomplete scheduling and denied data. The local workbench currently permits most authenticated operations; exercise denials with an injected authorizer, not by switching layouts.

## Files to modify

- `src/subsystems/ims/DERP.Planning/{AvailableToPromiseInquiry,PlanningModule,PlanningPublicSurface}.cs`: current-availability read and module metadata. Preserve overlapping uncommitted draft line estimate work and existing IDs.
- `src/subsystems/pms/DERP.Purchasing/ItemOpenPurchaseOrdersInquiry.cs` (new), `PurchasingModule.cs`, `PurchasingPublicSurface.cs`, and `EntityFramework/PurchasingServiceCollectionExtensions.cs`: item-scoped query, capability, and DI.
- `src/hosts/DERP.Host/Widgets/MasterRecords/MasterRecordWidgets.cs` plus two item widget loaders and partials under `src/hosts/DERP.Host/Views/EntityRecords/Widgets/`.
- `tests/DERP.Accounting.Tests/AvailableToPromiseTests.cs`, new PO inquiry and widget tests in the Accounting/Web test projects, and `src/hosts/DERP.Host/ClientApp/browser-tests/master-records.spec.ts` or a focused neighboring spec.

## Reuse

- `src/subsystems/ims/DERP.Planning/AvailableToPromiseInquiry.cs` and `AvailableToPromisePolicy`: authorized consistent snapshot; protects outstanding accepted demand per active warehouse and does not assume transfers. Missing demand destinations can withhold ATP.
- `src/subsystems/ims/DERP.Planning/PlanningFactReader.cs`: existing outstanding demand / incoming receipt rules; `PurchasingDbContext` exposes orders, lines, receipts and schedules for a set-based, no-tracking item projection without importing Planning into Purchasing.
- `src/hosts/DERP.Host/Widgets/MasterRecords/MasterRecordWidgets.cs`: `IItemScreenContext`, widget registration, `ItemScreens.Detail` Overview role-layout tab. `Widgets/Sales/CustomerOpenOrdersWidget.cs` is the existing inquiry-backed loader pattern; `plans/customer-role-views.md` records the existing role-override rollout. Use role layout editing rather than a global default placement.

## Steps

- [x] Add a current-only Planning read and an item-scoped Purchasing read. Use bounded set-based reads; keep quantities in the item's stocking unit. Register each application read in its owner via `ModuleOperation` and an owner-declared business capability, with explicit attribution/binding for the actual widget adapter. No new HTTP API.
- [x] Compose independent read-only widgets; show on-hand, committed, ATP now and warehouse rows in the first; show PO lines and arrivals in the second. Keep item details and event history unchanged.
- [x] After approval and deployment to the local host, add both placements to the Sales override using the visual role editor or the existing version-checked role edit path. Retain existing placements. Do not change permissions or any other role layout.

## Verification

- [x] Run focused Planning, Accounting, and Web tests with `mise run test -- tests/<project>`: ATP per warehouse including a shortage at another site, inactive stock, zero, unscheduled demand, partial shipment, and same-day inbound excluded. Confirm existing picker and draft estimates still pass.
- [x] Test PO line item isolation, partial/full receipts, exclusion of draft/pending/canceled/closed orders, multiple dates/destinations, overdue/unscheduled rows, and no pricing. Test denied resources do not leak data or take down the item overview; deny PO data and confirm ATP now still renders.
- [x] Run a focused browser check with seeded stock and open orders: direct-load the supplied local item URL, select Work as → Sales, confirm both widgets and item details, then switch out of Sales and verify that existing layouts and Event history are unchanged. Verify an unknown item UUID returns 404 and an item without open POs shows a true empty state.
