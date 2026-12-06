# Warehouse management evolution

## Context

Replace the flat generic location model with explicit warehouses and bins. DERP is pre-production: no backwards-compatibility API, namespace or schema layer is required. This is a planning draft, not authorization to reset any database.

### Findings

- `src/master-data/DERP.Locations` currently owns a flat Location identity, code, name, active flag and optional postal address.
- `src/subsystems/wms/DERP.Stock` derives quantity per item/location from immutable movements and serializes supported quantity writers with item locks.
- Sales/Purchasing schedules and Planning currently use the same LocationId as physical stock movements. Separate facility-level intent from bin-level execution.
- Warehouse role/open work already exists, but no dedicated warehouse module, bins, putaway, picking or reservations exist.
- Roughly 137 source/test files reference LocationId or DERP.Locations; this is a coordinated refactor, not just a project rename.

## Approach

- Replace Locations with `src/subsystems/wms/DERP.Warehouse` (namespace DERP.Warehouse, schema warehouse).
- Warehouse owns Warehouse and Bin master records and physical allocation workflows. Keep Stock separate as the posted quantity ledger; Sales/Purchasing retain commercial documents.
- Warehouse owns facility address; bins belong to exactly one warehouse, with codes unique within that warehouse.
- Plan and schedule by warehouse; hold and move physical stock by bin. Display warehouse rollups derived from bin stock.
- Do not introduce arbitrary location hierarchies, compatibility aliases or generic WMS frameworks.
- Confirmed first release: durable outbound bin allocations, manual bin/quantity selection with availability shown, a default bin for simple warehouses, and direct receiving into storage bins (including split receipts). No separate pick/putaway tasks.
- Dependency decision: Warehouse depends on platform/common infrastructure, not Stock or Sales implementation assemblies. Stock references Warehouse to validate bins and read outstanding allocation quantities. Sales/Purchasing reference Warehouse identities. Reuse OrderToCash as the sales allocation/shipment transaction coordinator (it already depends on Sales, Stock and Locations); no second execution assembly. Warehouse owns allocation records, invariants and transaction-aware mutation helpers; OrderToCash supplies locked order/stock facts and explicit authorization. Warehouse stores stable order/line UUID references; migrations install restricted cross-schema FKs after Sales exists (no CLR assembly cycle). Ordinary EF/CRUD cannot mutate allocation history.
- All shipments consume allocations. Provide Allocate & ship for manually selected bins, using one transaction. Existing allocations support partial shipment and partial release. Cancel or warehouse-changing reschedule blocks until explicit release; date-only changes retain allocations. Every standalone Stock issue, transfer and negative adjustment must respect outstanding allocations; no override.
- Related work: `plans/inventory-costing-and-cogs.md` currently proposes item/location costing. Do not silently reinterpret location as bin: warehouse-level financial pools versus bin-level quantity must be documented before that future feature is implemented; no costing implementation in this slice.

## Files to modify

- Replace `src/master-data/DERP.Locations/**`; add `src/subsystems/wms/DERP.Warehouse/**`.
- Stock, Planning, Sales, Purchasing and both process coordinators: persistence, operations, snapshots, locking and queries.
- Web/CLI/Migrations composition, warehouse/bin pages, functional-design definitions, DataLoader and test-data.
- `derp.slnx`, module project references, tests, `AGENT.md`, `src/README.md`, glossary and workflow documentation.
- Critical integration files: `src/subsystems/wms/DERP.Stock/{StockOperations,StockMovement,StockMovementConfiguration}.cs`; `src/operations/DERP.SalesOperations/{SalesFulfillment,AccountingSession,SalesAccounting}.cs`; `src/operations/DERP.PurchasingOperations/{PurchaseReceiving,PurchasingSchedules,PurchasingSession}.cs`.
- Commercial mappings: `src/subsystems/oms/DERP.Sales/Entities/Fulfillment.cs`, `EntityFramework/FulfillmentConfiguration.cs`, and Purchasing's `EntityFramework/ReceivingConfiguration.cs` plus schedule models.
- Queries: `src/subsystems/ims/DERP.Planning/{PlanningFactReader,AvailableToPromiseInquiry}.cs`, shortage/proposal queries, and `src/hosts/DERP.Web/Pages/InventoryWorkspaceModel.cs`.
- Interfaces: replace `Pages/MasterData/Locations/**` with warehouse/bin maintenance under a Warehouse navigation area; update `Pages/Shared/_Navigation.cshtml`, inventory workspace, order shipping/receiving forms, open-work query, freight settings and origins, onboarding/ERD/module catalogs, CLI `LocationCommands.cs`, `StockCommands.cs`, planning commands and host Program registrations.
- Persistence/setup: `src/hosts/DERP.Migrations/ModuleContexts.cs`, migration runner, affected migration chains/snapshots and custom constraints; `src/integrations/DERP.DataLoader/{DataSet,DataSetValidator,DataDirectoryReader,LoadPlanner,DataLoader,LoadSession}.cs`; FunctionalDesign warehouse setup and affected freight/planning bindings.

## Reuse

- Location code normalization, audited Entity<Guid> identity, active/deactivate behavior and address normalization in `src/master-data/DERP.Locations/Entities/Location.cs` and `LocationAddressData.cs`.
- Existing StockOperations posting boundary: immutable movements, command idempotency, authorization, decision graphs and deterministic locks.
- Existing Sales/Purchasing schedule and shipment/receipt operations; existing Warehouse-role open work.

## Domain and transaction contract

- Warehouse: stable UUID, globally unique editable code, name, active flag, optional complete postal address, required default-bin reference. Create warehouse and initial `DEFAULT` bin atomically. Changing the default never moves stock; ownership/active checks reject a foreign or inactive default bin.
- Bin: stable UUID, WarehouseId, warehouse-scoped unique editable code, name and active flag. Warehouse membership is immutable. No arbitrary parent/aisle hierarchy, capacity, lots, serials or pick priorities. Default-bin selection is convenience only, never a fallback when an explicit selection is invalid.
- Allocation: immutable grants linked to accepted SO/line, item, warehouse and bin; immutable partial release/consumption entries referencing the grant, command and shipment/movement where applicable. Outstanding = granted − released − consumed; never negative. Retain actor/time, canonical request, graph identity/version and business-label snapshots. Replay commands by caller UUID and actor/request identity.
- Grant <= unshipped line quantity minus all outstanding grants for that line; grant <= bin on-hand minus outstanding bin allocations. Require an explicit warehouse schedule and match bin warehouse to it. No allocating unscheduled demand or future incoming PO supply.
- Active warehouse/bin required for receiving, positive adjustments, transfers in and new grants. Permit draining inactive bins/warehouses, including consuming existing grants; reads/history and release remain available. Deactivation does not silently release or move anything. Changing/deactivating the designated default requires a valid replacement first (warehouse deactivation itself may retain the inactive facility's default).
- Stock keeps numeric(19,4) quantities in immutable movements with source/destination BinId. Warehouse totals are derived joins, not independent balances. Ordinary withdrawals <= on-hand − outstanding allocations. Allocation consumption and issue execute atomically so shipment never spends another grant. Use a trusted internal consumption path validated against exact grant/item/bin/quantity and persisted in the same transaction, never a caller-controlled bypass flag.
- Lock/replay discipline: command replay fence; retain existing credit fencing and order locks; acquire all affected item rows in sorted UUID order before reading stock/allocation balances, then master rows in deterministic order. Allocation grant/release/consumption and all Stock withdrawals share the same item lock. Order-changing allocation commands lock the SO first. Preserve bounded whole-transaction retries, fresh contexts, authorization on replay, and atomic evidence. Document one consistent lock order across credit/order/item/master locks and test competing operations.
- Planning stays warehouse-level. Do not subtract allocations from on-hand and then net the same accepted SO demand again. ATP continues protecting outstanding accepted demand once; grants do not create extra demand or supply. Show physical on-hand, allocated and unallocated quantities distinctly. Bin allocation chooses stock only within the scheduled warehouse.
- Receiving may split a PO line over bins in its scheduled receiving warehouse. Keep commercial receipt quantities/accrual totals at the existing PO-line grain; link multiple bin movements without duplicating received quantities, tax/cost amounts or journals. Bin transfers within/across warehouses remain atomic balanced Stock transfers of unallocated stock.

## Steps

- [x] Confirm first-release workflow: manual allocations, default bin, direct receiving, allocation-required shipping, explicit release and protected withdrawals.
- [x] Replace Locations with Warehouse project, audited models/constraints/registration, warehouse/bin maintenance operations and focused tests. Remove old project/namespace/routes/loader shape rather than retain aliases.
- [x] Refactor warehouse-level references (SO/PO schedules, Planning/proposals, freight origin and address snapshots) separately from bin-level references (Stock and receipt/shipment movement links). Retain meaningful record links and warehouse/bin label snapshots.
- [x] Establish a fresh-database migration baseline for Warehouse and affected contexts: rework pre-production migration chains rather than add legacy backfill/compatibility. Ensure new runner ordering, cross-schema FKs, immutability triggers, sequence setup and snapshots work from empty PostgreSQL 18. Do not apply this baseline over an existing database; document explicit fresh-db setup. No automatic drops, resets or migration execution against the user's database.
- [x] Add Warehouse allocation grants/events/command evidence, shared stock-availability queries, and protected Stock posting. Expose authorized Allocate, Release, Ship allocations and Allocate & ship through the existing OrderToCash transaction boundary; preserve shipment credit/date/order checks and atomicity. Update cancel/reschedule guards and their versioned decision graphs.
- [x] Integrate bin-split PO receiving with existing Purchasing transaction/accrual boundary; update movement inquiry, transfers, adjustments and warehouse inventory rollups.
- [x] Add Warehouse navigation: warehouse/bin maintenance, bin stock, allocation inquiry/release, and links to shipping/receiving open work. Show ordered/shipped/outstanding allocated/unallocated quantities on sales orders; manual bin allocations and partial shipment/release forms. Keep existing role ownership and antiforgery/concurrency protections.
- [x] Add equivalent CLI and relevant existing API adapters using the same boundaries (no raw ledger/allocation CRUD). Update DataLoader and every bundled dataset to explicit warehouses/bins; support default-bin creation without duplicating an explicitly supplied default. Update freight/FDD reference types and tests.
- [x] Add versioned warehouse setup FDD questions with exact bindings/prerequisites for warehouse, bins and default-bin ownership; explain fixed manual allocation/direct receiving rules without fake configurable switches. Routine warehouse maintenance stays outside FDD. Update glossary, module/readme/routes, `AGENT.md` and costing-plan terminology (bin quantity does not dictate financial cost-pool granularity; costing remains deferred).
- [x] Run verification below and review all Location references; retain unrelated postal/location language but remove stale generic inventory-location contracts.

## Verification

- Build solution; run relevant module, migrations, process-integration, Web and CLI tests, then full suite.
- Exercise two bins in one warehouse and a second warehouse; verify bin quantities and warehouse rollups.
- Verify scheduling does not reserve; allocate 6 of 10 in a bin: physical 10, allocated 6, unallocated 4. A competing issue/transfer/negative adjustment of 5 must fail. Ship 2 from the grant: physical 8, outstanding allocation 4, unallocated 4. Release remaining 4: physical unchanged, unallocated 8.
- Concurrent grants for different orders cannot oversubscribe one bin; competing grants cannot overallocate one line across bins. Concurrent allocation versus transfer/adjustment/shipment and concurrent release versus shipment cannot double-spend. Multi-item orders with reversed selection order do not deadlock without bounded recovery.
- Verify partial grant/release/shipment, Allocate & ship rollback, wrong warehouse/bin/item/order references, unscheduled lines, inactive incoming targets, inactive stock draining, default-bin edits, explicit release before cancel/reschedule, authorization denial, stale commands and identical/changed-request retries.
- Verify two-bin receipt creates the correct total quantity and exactly one appropriate receipt-accrual amount, with no duplicate line/cost allocation. Existing sales credit gates still apply. Failed shipping rolls back grant consumption, issues, shipment and evidence together.
- Verify warehouse Planning/ATP/proposals before and after allocation have no demand double-counting; bin transfers preserve warehouse total; cross-warehouse transfers update each warehouse once; freight still derives origin address from warehouse.
- Test actual empty-database migrations and immutability/FK constraints on disposable databases. Run Warehouse (replaces Locations), Stock, Planning, Accounting integration, DataLoader, FunctionalDesign, Migrations, Web and CLI suites, then `dotnet build`, `dotnet test`, and affected browser tests. Tests may create their documented disposable databases only; no current application DB reset.

## Execution checkpoint

Steps 1–10 are implemented and verified. No commits made.

### Delivered

- Warehouse facilities, owned bins/defaults, bin-level immutable Stock, protected physical grants, allocation/release/shipment coordinators and split-bin receiving.
- Warehouse workspaces, versioned maintenance, CLI/default-bin convenience, antiforgery-protected HTTP adapters, nested loader bins/defaults and warehouse setup FDD v1.
- Updated module/workflow/glossary/API/loader/costing documentation. Financial cost-pool granularity remains explicitly deferred.
- Reference audit removed obsolete inventory-location parameters, including proposal HTTP queries. Framework response-cache Location, HTTP Location headers, browser location and ARIA location semantics remain intact.
- Audit also repaired the missing stock-warehouse.js asset/CSS selectors and two browser helpers that had incorrectly renamed the HTTP Location header.
- Web fixtures now use uniquely generated databases per test, explicit schedules and the physical warehouse forms instead of the retired inline shipping/receiving forms.
- Quick shipping evaluates its executable graph before provisional grants, matching blocked previews without retaining grants; two new regression cases cover shortage and a wrong scheduled warehouse.
- Stock graph v1 is rendered from its actual archived definition. Shipment failures include allocation recovery guidance.

### Final verification and qualifications

- Full solution run: **1,649 tests; 1,646 passed, 3 Web failures**. The failures were a stale HTTP status assertion, old proposal-preview copy, and quick-shipping failure graph handling.
- All three failures were fixed. Final verification reran **every non-Web suite plus those three Web cases: 1,024/1,024 passed**, including Accounting 215, CLI 192, Stock 44, Warehouse 40, Migrations 7, DataLoader 76 and FunctionalDesign 98. The other 627 Web cases passed in the preceding full run.
- This is full-run-plus-targeted-recheck evidence, **not a claim that a second unfiltered full solution run was green**. No known failing case remains.
- Client tests: **5/5 passed**. Selected Playwright checks: **10/10 passed**, including warehouse creation, bins and default selection with JavaScript enabled and disabled, plus graph/module viewers.
- Ordinary dotnet build passes with two nullable warnings and zero errors. DERP.Web explicitly uses the supported non-source-generator Razor compilation pipeline; the SDK 10.0.400 generator still rejects existing inline markup. This is an explicit build workaround, not a claim that the generator itself was repaired.
- git diff --check passes. Source/documentation reference audit is complete.
- Verification used only the dedicated tmpfs PostgreSQL container and uniquely named disposable databases, including a fresh browser database. No existing application database or Compose volume was migrated/reset. The disposable container is stopped after verification.
- Pre-existing untracked test-data/pos_1.zip remains untouched.

Logs: /tmp/warehouse-final-all-tests.log, /tmp/warehouse-final-rechecks.log, /tmp/warehouse-verified-build.log, /tmp/warehouse-browser-tests.log, /tmp/warehouse-client-tests.log.

## Scope limits

No backwards-compatibility layer, legacy-data conversion, automatic allocation, pick waves, separate picking/putaway tasks, scanning, replenishment engine, lots/serials, capacity rules, in-transit transfer lifecycle, financial valuation or reservation override/shortage exception workflow. Allocation does not move stock and is not a separate commercial-order status. Fresh-database baseline changes do not authorize deleting or resetting any existing database.
