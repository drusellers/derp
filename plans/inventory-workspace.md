# Inventory visibility and multi-scope shortage planning

## Context
- Add an inventory inquiry by location, with item-centric and location-centric views; remove the need to inspect shortage pairs one at a time.
- Existing `/planning/shortages` requires both item and location. `PlanningOperations.PreviewShortages` reads a single pair in a read-only REPEATABLE READ transaction.
- Stock quantities derive from immutable movements; item standard price is not cost. Do not turn this into inventory valuation or reservations.

## Approach
### User experience
- Add `/inventory`: a combined inventory/planning workbench. Optional item and location filters support item/all locations, location/all items, exact pair, and company-wide views. Preserve filters in GET URLs.
- Default inventory view shows relevant pairs: nonzero stock, remaining scheduled demand, accepted unreceived supply, or linked draft buying intent. Inactive locations remain visible and labeled. Show all includes unused zero pairs, with pagination (no unbounded matrix).
- Evolve `/planning/shortages` into the same workbench in Exceptions mode. No filters opens the company-wide exception queue; item/location filters narrow it. Existing exact-pair links retain time-phased evidence drilldown.
- One row per item/location: linked item number/name and location code/name, stocking unit, current on-hand, scheduled outstanding demand, eligible accepted incoming, physical shortage, linked draft intent, remaining buying need, earliest shortage date, input completeness and buyer exceptions. Supply and demand totals are descriptive, not a substitute for dated netting.
- Exceptions mode includes physical shortages, incomplete inputs, inactive receiving destinations with planning work, and excess/unresolved buying intent—even when remaining buying need is zero. Sort by incomplete first, then earliest shortage date, item number, location code and UUID tie-breakers. Inventory mode sorts item/location. Page size 50; maximum 100.
- Show counts of affected pairs/issues, never a grand quantity total across different items/units. Do not pool stock between locations or imply automatic transfer suggestions. All quantities use the item's stocking unit.
- Explain real supply versus draft intent inline. Pair drilldown reuses existing shortage detail; link into existing proposal review/conversion and the owning source documents with business labels, not bare IDs.

### Read model and shared calculations
- Keep ownership in `DERP.Planning`: add an inventory-planning inquiry, not balances on the item master or a new persisted planning engine. No schema migration expected.
- Extract a transaction-aware batched fact reader from `PlanningOperations`; group movement deltas by item/location and remaining SO/PO quantities by line in PostgreSQL. Batch schedules, labels and supplier facts. Reuse for pair previews and multi-scope inquiry; never loop public pair operations or open one transaction per summary row.
- Keep `ShortagePolicy.Calculate` v1 unchanged. Extract the linked-draft intent/exception calculation from `PurchaseProposalOperations.Plan` so pair proposal previews and overview buying-need columns use exactly the same policy. Preserve original evidence and graph versions; do not retroactively change recorded receipts.
- Each overview response uses one read-only REPEATABLE READ transaction and one evaluation timestamp. Pair detail opened later is a fresh snapshot and says so. Preserve the existing transaction-aware proposal path inside its SERIALIZABLE command transaction.
- Discover candidate pairs from stock balances, remaining scheduled demand/supply, and current linked draft schedules/origins. Include zero-stock demand and exceptions-only pairs. Never discover pairs solely from stock movements.
- Unscheduled demand/supply cannot be assigned to a location: show deduplicated item/document-level input exceptions separately, including items with no pair at all. For a location filter, label these as potentially affecting the location, not as allocated quantities. Preserve current item-wide incompleteness on pair calculations; do not multiply unscheduled quantities into location totals.
- Apply item/location predicates early. Process candidates and facts in bounded batches; filter exceptions after real time-phased calculation, then paginate. Authorize every contributing resource before returning rows, counts or exception metadata, including off-page facts. Fail the entire inquiry on denial rather than return a misleading partial plan. Reuse Planning's operation permissions and supplier/document checks; no write locks on reads.
- Exact count/exception filtering may scan all matching candidates, but memory and SQL result batches stay bounded. Do not claim O(page-size) work for company-wide dated netting. Test query growth by batches, not by pair; add indexes only if query plans demonstrate a need.

### Explicit bulk refresh
- Multi-select eligible pair rows on the current page (maximum 100 unique scopes per request); no implicit select-all-across-pages. Incomplete/inactive rows explain why they cannot refresh. Zero remaining buying need is still refreshable when complete/active, to supersede obsolete recommendations.
- Preview selected refreshes using existing decision graphs, then explicitly execute. Preview is advisory, not a reservation. Refresh always affects the entire item/location scope and can replace prior recommendations, not just visible demand lines.
- Add a small Planning-owned bulk adapter delegating sequentially to existing `ExplainRefresh` / `Refresh`. Each scope keeps its own SERIALIZABLE transaction, fence, authorization, evidence and stable caller UUID. The batch is intentionally not atomic and does not create POs.
- The submitted manifest contains fixed item/location IDs, planning date and one child command UUID per scope. Validate size, duplicates and IDs before starting. Retain manifest and IDs through preview, validation errors and ambiguous-response retries; unchanged retries return existing child receipts. Intentional subsequent refreshes receive new IDs. Do not introduce a second batch receipt table.
- Return per-scope refreshed/blocked/denied/conflict/not-found outcomes and proposal links, without leaking denied facts. Continue after expected business failures; infrastructure failure/cancellation stops further work and leaves remaining outcomes explicitly unattempted/unknown. Already committed scopes remain committed; retry with the original manifest resolves ambiguous results. Never turn unexpected failures into successful-looking business results.
- Conversion stays in the existing reviewed single-scope workflow: no bulk PO creation, vendor consolidation or inferred agreed costs.
- Confirmed: combined on-hand/incoming/demand/shortage overview; default relevant rows (stock, outstanding demand or incoming); all-company exception queue plus item/location filters; multi-select proposal refresh.
- Keep physical shortage separate from uncovered buying need after linked draft PO intent. `PurchaseProposalOperations.Plan` already adds linked draft intent and buyer exceptions; ordinary shortages deliberately do not.
- Existing `Refresh` is atomic/idempotent per item/location, supersedes prior scope recommendations, and blocks incomplete inputs/inactive destinations. Bulk orchestration should delegate to it, not duplicate its write logic.
- Stock has pair-only `StockOperations.OnHand`; no reusable cross-scope stock query exists. Web has stock movements, not a stock balance workspace.
- Confirmed: bulk refresh commits independently per scope and reports partial success; overview covers all outstanding scheduled demand (no through-date horizon).
- Additional reuse discovered: `Pages/MasterData/Items/Details.cshtml.cs` already has set-based movement-delta aggregation and whole-inquiry/off-page authorization in REPEATABLE READ. Reuse that pattern, not its accepted-only demand SQL: Planning also intentionally diagnoses legacy closed-order demand.

## Files to modify
New filenames below are proposed, following existing module placement.
- `src/subsystems/ims/DERP.Planning/`: new `PlanningFactReader.cs`, `InventoryPlanningInquiry.cs`, `ProposalIntentPolicy.cs`, `BulkProposalRefresh.cs`; adapt `PlanningOperations.cs`, `PurchaseProposalOperations.cs` and service registration in `src/hosts/DERP.Web/Program.cs` plus CLI composition as needed.
- `src/hosts/DERP.Web/Pages/Inventory/Index.cshtml` and `.cshtml.cs` (new); shared inventory/planning table/filter partials; `Pages/Planning/Shortages.cshtml` and `.cshtml.cs` (overview plus retained pair detail).
- `src/hosts/DERP.Web/Processes/PlanningWorkspace.cs`; `Pages/Shared/_Navigation.cshtml`, `Pages/Index.cshtml`, `Processes/OpenWorkQuery.cs`; contextual links on `Pages/MasterData/Items/Details.cshtml` and location maintenance.
- `src/hosts/DERP.Web/Api/PlanningApiEndpoints.cs`, `PurchaseProposalApiEndpoints.cs`, and discovery in `DerpApiEndpoints.cs`: additive `GET /api/ims/planning/inventory`, `POST /api/ims/planning/proposals/refresh/bulk/preview`, and `/refresh/bulk`. Keep existing pair endpoint contracts unchanged. Use the existing envelope, operation filter, no-store and antiforgery.
- `src/hosts/DERP.CLI/PlanningCommands.cs` and `PurchaseProposalCommands.cs`: additive `planning inventory` with optional item/location, date, mode and pagination; bulk preview/refresh accept the explicit child-request manifest. Retain existing commands and actor/JSON conventions.
- Tests: `tests/DERP.Planning.Tests/` intent/summary rules; `tests/DERP.Accounting.Tests/PlanningIntegrationTests.cs`, `PurchaseProposalTests.cs` plus new multi-scope integration coverage; `tests/DERP.Web.Tests/PlanningHttpTests.cs`, `PurchaseProposalWebTests.cs` plus new inventory page tests; `tests/DERP.CLI.Tests/` discovery/manifest coverage.
- `docs/planning-interfaces.md`, `docs/purchase-proposals.md`, `docs/glossary.md`, `docs/web-routes.md`, relevant module/CLI READMEs. No durable policy/defaults added, so no new FDD configuration questionnaire is needed.

## Reuse
- `PlanningOperations.PreviewShortages` / `PreviewInTransaction`: current facts, authorization, completeness semantics.
- `ShortagePolicy.Calculate`: pure time-phased netting.
- `src/subsystems/ims/DERP.Planning/PurchaseProposalOperations.cs`: `Preview`, `Refresh`, `ExplainRefresh`, linked draft intent, scope fences, serializable retries and command receipts.
- `src/hosts/DERP.Web/Pages/Planning/Proposals/Index.cshtml.cs`: issue titles, batch record-label resolution, stable command IDs and proposal workflow links.
- `src/subsystems/wms/DERP.Stock/StockOperations.cs`: `OnHand` signed movement semantics (including negative adjustments and balanced transfers).
- `docs/purchase-proposals.md`: real supply versus draft buying intent; conversion remains single-scope.

## Steps
- [x] Confirm combined workspace, relevant rows, exception queue, partial-success bulk refresh and all scheduled demand.
- [x] Identify existing ledger aggregation, shortage policy, proposal intent, evidence and navigation patterns.
- [x] Add characterization tests around current pair preview/proposal intent before extracting shared readers/calculations.
- [x] Implement batched snapshot inquiry, candidate discovery, unassigned exceptions, authorization, deterministic filtering/paging and summary contracts.
- [x] Implement manifest-based bulk preview/refresh delegation and failure/retry coverage.
- [x] Add API/CLI adapters without changing existing pair contracts.
- [x] Build combined inventory screen and shortage queue, retain pair drilldown and add reviewed bulk actions.
- [x] Wire navigation/context links; document terminology, snapshot dates, supply exclusions and partial-success behavior.
- [x] Run isolated tests and responsive/manual verification; report unrelated failures separately.

## Verification
- `dotnet build`; `mise run test -- tests/DERP.Planning.Tests`, then isolated Accounting, Web and CLI suites via the same wrapper. Do not run direct database tests against legacy fixed database names.
- Compare every multi-scope row against existing `PreviewShortages` and proposal `Preview`: multiple items/locations, dated/late supply, partial shipments/receipts, calendar lead times, linked draft/accepted/cancelled/moved intent, excess intent and legacy closed demand.
- Check receipt/issue/signed adjustment/transfer balance math; zero-stock shortages; no stock borrowing between locations; no mixed-item quantity totals; all demand dates included.
- Test missing schedules for items without stock or known locations: visible unassigned exceptions, no invented allocation, no duplicate item-level quantities; inactive locations remain visible but cannot receive refreshed recommendations.
- Assert GETs are read-only and snapshots remain internally consistent during concurrent receipt/shipment changes. Assert off-page and supplier/source document denials fail the inquiry without leaking counts.
- Instrument SQL calls over multiple scopes: batched reads, no per-pair public-preview loop, bounded memory/results, deterministic paging, exceptions found beyond the first candidate page. Validate malformed filters and page/bulk limits.
- Bulk: mixed success/block/denial; changed facts between preview and execution; replay same IDs; changed request/actor conflicts; duplicate scopes rejected; concurrent buyers; ambiguous network response; cancellation/infrastructure interruption and safe replay. Confirm existing per-scope receipts/evidence and no new PO/GL/stock writes.
- API/CLI: same results as UI/domain; existing pair contracts unchanged; manifest validation; JSON outcome reporting; no-store and POST antiforgery retained.
- Manual browser checks at 320/390/768/1440 in light/dark themes: company exceptions → item/all locations → location/all items → pair evidence → bulk preview/refresh → proposal review. Check keyboard selection, no-JavaScript forms, filter/paging preservation, visible partial results, and no page-level overflow.

## Execution verification
- Clean solution build: `dotnet build -m:1 -p:UseSharedCompilation=false` (shared Razor compilation was intermittent; isolated compilation succeeded).
- Isolated suites: Accounting **144 passed**, Planning **9 passed**, CLI **183 passed**. Node **12 passed**. Focused inventory/filter HTTP/UI tests **8 passed**.
- Full Web suite: **468 passed / 5 failed** outside the inventory change: existing autofill scan (`SameAsBilling`), GL-guide link count (12 vs 6), database-free empty proposal/supplier-item form tests (2), and the PO schedule-copy assertion (`Expected 2026-01-15`). These were not represented as a green suite.
- Integration coverage includes snapshot consistency during a concurrent receipt; 52-scope SQL activity growing by fact batches rather than pairs; off-page denial; zero-stock/unassigned demand; signed adjustments/transfers; multiple stocking units; inactive locations; linked draft intent; mixed bulk success/block/denial/not-found; interruption after a committed child and replay.
- Browser: **40** route/viewport/theme checks at 320/390/768/1440, light/dark, plus keyboard selection, explicit preview/confirm, retained child IDs on replay, and no-JavaScript submission. Fixed legacy pair-detail table overflow using shared scroll containers. Browser fixture used only isolated database `derp_inventory_ui_20261020`; no live company records changed. Browser script/screenshot are `/tmp/derp-inventory-browser.cjs` and `/tmp/derp-inventory-mobile.png` (screenshot captured at desktop width).
- No schema migration, new durable settings, stock/GL write pathway or bulk PO conversion introduced. Existing unrelated working-tree edits retained.

## Out of scope
Inventory valuation/COGS, reservations/ATP promises, automatic replenishment, transfer optimization, historical balances, background planning, user-configurable policy and multi-scope PO conversion. This is visibility and explicit recommendation refresh over existing ERP boundaries.
