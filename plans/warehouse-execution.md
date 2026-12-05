# First-class warehouse execution

## Delivered

- [x] Establish WMS ownership separately from commercial commitments, warehouse masters and quantity/financial ledgers.
- [x] Add `src/warehouse-management/DERP.WarehouseManagement`, schema `wms`; do not create empty assemblies for future capabilities.
- [x] Independent outbound preparation lifecycle, with immutable Sales fulfillment retained as a posted result.
- [x] Durable numbered pick tickets, assignment/claim/start, partial pick/unpick/short confirmations.
- [x] Stock-owned atomic protected transfers; work-owned reservations cannot be consumed by direct shipping or ordinary release.
- [x] Cartons/contents, reopen/close, quantity reconciliation, printable packing slips and packing without picking.
- [x] Ready/reopen/cancel recovery and atomic dispatch with existing demand/credit/quantity checks.
- [x] Independent versioned per-warehouse picking/packing requirements; direct execution preserved where permitted.
- [x] Worker and outbound queues, Web commands, antiforgery-protected API, trusted-admin CLI and resource/navigation/ERD discovery.
- [x] `warehouse-execution` v1 reviewed FDD checks existing setup; retained `warehouse-setup` v1 is unchanged.
- [x] Additive migrations, database/EF history protections and migration dependency rollback coverage.
- [x] Ownership/capability/process map, teaching presets, glossary and interface documentation.

## Verification

Build succeeds (two existing nullable warnings in Web tests). Warehouse and WMS models have no pending migration changes. Integration coverage includes duplicate scans, concurrent stale commands, protected staging, split source bins, packing without picking, unpick/cancel recovery, shortages, changing policy/credit, denied commands, evidence failure rollback, SQL history retention and Web/API/CLI execution.

The solution-wide run exposed two regressions fixed here: database defaults for newly added policy fields and reverse-order removal of WMS dependencies in the legacy Sales rollback test.

Five unrelated failures reproduced on untouched baseline commit `83ac02f` in a separate temporary worktree:
- CLI: `CLI_preview_load_reloads_modes_and_existing_master_inquiries_work_end_to_end`.
- CLI: both cases of `Human_run_reports_committed_results_with_opt_in_detail_and_unchanged_JSON`.
- Web: `Purchase_proposal_workbench_and_API_share_versioned_retry_safe_buyer_workflow`.
- Web: `Sales_tax_addresses_shipping_and_invoice_posting_work_through_UI_and_API`.

Those baseline failures are not silently marked passing or changed by this implementation. Successful reruns covered Accounting (247), CLI excluding the three reproduced baseline failures (193), FunctionalDesign (104), Stock (44), Warehouse (40), Migrations (7), and focused Web warehouse/resource/navigation coverage (23). After the explicit versioned execution decision check was added, the affected accounting/decision/warehouse cases were rerun successfully (30), along with Web warehouse/resource/navigation/shipment guidance coverage (27) and CLI warehouse/decision-graph coverage (23).

Migrations have only been exercised on isolated disposable test databases. No company/development database reset, migration application or data import is part of this task.

## Intentionally deferred

Waves, zones, directed putaway, automatic allocation/replenishment, cycle-count assignments, holds, return/disposition work, nested/reusable containers, cross-order consolidation, device/scanner adapters, carrier labels/tracking, lot/serial capture, costing and COGS. These are documented destination capabilities, not enabled settings or numeric level dependencies.
