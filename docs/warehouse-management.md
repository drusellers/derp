# Warehouse management

For the first-class WMS outbound lifecycle, pick tickets, protected staging, cartons, dispatch, independent policies and work queues, see [warehouse execution](warehouse-execution.md). This page describes shared facilities, allocations and the retained direct execution interfaces.

## Ownership and quantities

`DERP.Warehouse` replaces the generic Locations capability. A **warehouse** is a facility, with an optional postal origin and a required active owned default bin. A **bin** is a stock-holding position inside exactly one warehouse. Warehouse codes are globally unique; bin codes are unique within their warehouse. Identities use stable UUIDs, not editable codes. Bin membership cannot change.

`DERP.Stock` owns immutable quantity movements by item/bin. Warehouse totals are derived from all bin movement legs; there is no second mutable warehouse balance. Inventory owns the item's stocking unit. Quantities remain unvalued: bin tracking does not select a financial cost-pool scope or implement COGS.

- **On hand:** posted physical quantity, including all business dates.
- **Allocated:** outstanding immutable grants minus partial release/consumption events.
- **Unallocated stock:** on hand minus allocated; not available-to-promise.
- **Unallocated demand:** unshipped sales quantity minus outstanding grants for the line.

Planning and SO/PO schedules use warehouse identities. Physical receipts, stock transfers and sales allocation/shipping use bins. Planning/ATP must not subtract grants and then subtract the same accepted sales demand again. Allocation creates neither extra demand nor extra supply.

## Setup

Warehouse → Warehouses and bins: `/warehouse/warehouses`. Creating a facility creates its `DEFAULT` bin atomically. Add other bins, then choose an active owned default. Choosing a new default moves no stock. Choose a replacement before deactivating the current default; deactivate records rather than delete them. Inactive bins/warehouses can drain stock and existing grants but cannot receive stock or new grants.

The `warehouse-setup` v1 FDD checks a warehouse and its actual active default bin and retains reviewed manual-allocation/direct-receiving decisions. It writes no feature flags, master data, default selections or physical documents. Unsupported automatic allocation and staged putaway block review. Ordinary maintenance remains on warehouse screens. Refresh and explicitly review a new fingerprint after setup changes.

DataLoader uses `warehouses.json`, with optional nested `bins` (`code`, `name`, `isActive`) and `defaultBin`. New facilities always have a DEFAULT bin; explicitly supplying DEFAULT updates that same bin, never duplicates it. Omission preserves existing bins/defaults. No omitted bin is deleted. Default references must resolve to an active owned bin, including after import-mode skips. Setup imports are atomic and require warehouse-maintenance authorization.

## Warehouse work

- **Sales:** `/warehouse/orders/{salesOrderId}`. Schedule accepted lines to a warehouse first. Manually select bin quantities, allocate, ship existing allocations, or allocate and ship atomically. Partial release/shipment is supported. Cancellation or a warehouse-changing reschedule requires explicit release first; a date-only change keeps grants.
- **Receiving:** `/warehouse/purchase-orders/{purchaseOrderId}`. Receive into active bins of the PO line's scheduled warehouse. One PO line can split over bins. Keep one commercial receipt line, extension and invoice-match target per PO line, with child bin/movement links. Round the extension once, not once per bin. Receipt, movements, accrual journal and evidence commit together.
- **Inquiry:** `/warehouse/stock`, `/warehouse/allocations`, and Open Work with role Warehouse. These displays are advisory; posting rechecks current eligibility and quantities.

Scheduling does not reserve. Allocation does not move stock. Shipping reduces stock but does not invoice the customer. Receiving records goods and accrual, not the vendor bill or payment. Managed outbound pick tickets, confirmations, protected staging transfers and cartons are implemented through WMS. No waves, scanner-device integration, putaway/replenishment tasks, lots/serials or public reserved-stock override is implemented. Work-owned grants cannot use direct shipping/release; required picking/packing policy also blocks direct shipping.

## Concurrency, history and authorization

Commands retain caller UUIDs across retries; reuse the same UUID/request/actor after an ambiguous response. Changed requests or actors cannot reuse a command receipt. Allocate/release/ship coordinate through OrderToCash; receiving coordinates through ProcureToPay. Warehouse itself never depends on Stock or Sales implementations.

Command advisory fences and order row locks protect demand. Shipment retains the existing credit fence. All affected item rows are acquired in deterministic UUID order before checking stock/reservations; warehouse and bin rows stabilize master eligibility. Standalone issues, transfers and negative adjustments respect the same item locks and outstanding grants. The internal allocated-issue path validates exact grant/item/bin quantities and consumes them atomically with the issue; there is no public bypass flag. Whole-operation retries use fresh transaction contexts; evidence commits with successful commands.

Resource-aware permissions are independent of audit labels. Reads are authorized separately from command permissions; read-only previews reserve nothing. All local HTTP mutations/previews require antiforgery. Normal EF saves and deployed triggers retain allocation and physical receipt history; SQL INSERT is not an authorized workflow and may bypass other business checks. Do not expose ledger/history CRUD or grant direct SQL write credentials to end users.

## CLI

Use an explicit connection and audit actor. Examples below omit those global flags for readability.

```bash
warehouse create --code MAIN --name "Main warehouse"
warehouse bin list --warehouse MAIN
warehouse bin create A-01 --warehouse MAIN --name "Aisle one" --warehouse-version <current-warehouse-UUID-version>
warehouse bin default A-01 --warehouse MAIN --warehouse-version <current-warehouse-UUID-version>
stock receive --id <command-UUID> --item WIDGET --warehouse MAIN --bin A-01 --quantity 10 --date 2026-10-20 --reason "Opening quantity"
stock on-hand --item WIDGET --warehouse MAIN
stock on-hand --item WIDGET --warehouse MAIN --bin A-01
sales order allocate <order-UUID> --id <command-UUID> --file selections.json
sales order ship <order-UUID> --id <shipment-UUID> --date 2026-10-20 --file selections.json
sales order allocate-and-ship <order-UUID> --id <shipment-UUID> --date 2026-10-20 --file selections.json
sales order allocations <order-UUID>
sales order release <order-UUID> --id <command-UUID> --reason "Changed requirement" --file releases.json
```

Shipping/receiving/allocating selection JSON: `[{"orderLineId":"<line-UUID>","warehouse":"MAIN","bin":"A-01","quantity":2}]`. Omit `bin` to use the designated default; explicit invalid/empty/null bin input never falls back. Release JSON: `[{"grantId":"<grant-UUID>","quantity":2}]`. Transfers use `--from`/`--to` warehouse codes plus optional `--from-bin`/`--to-bin`. Warehouse on-hand rolls up all bins; `--bin` shows physical/allocated/unallocated quantities for that bin.

## HTTP

JSON bodies use UUIDs. All commands use the same module/coordinator boundaries as Web/CLI; obtain `/api/antiforgery` and send `X-CSRF-TOKEN`.

| Route under `/api` | Operation |
| --- | --- |
| GET `/wms/sales/orders/{id}/allocations` | Outstanding grants |
| POST `/wms/sales/orders/{id}/allocations` and `/preview` | Allocate / inspect (commandId, lines) |
| POST `/wms/sales/orders/{id}/allocations/release` | Release (commandId, releases, reason) |
| POST `/oms/sales/orders/{id}/shipments` and `/preview` | Ship grants (commandId, date, lines, optional freightProvider) |
| POST `/oms/sales/orders/{id}/shipments/allocate-and-ship` and `/preview` | Grant and ship atomically / inspect |
| POST `/pms/purchasing/orders/{id}/receipts` and `/preview` | Receive split bins (commandId, date, lines) |
| GET `/wms/stock/on-hand?itemId=...&binId=...` | Current bin stock position |
| POST `/wms/stock/post` | Canonical StockRequest receipt/issue/adjustment/transfer command |
| GET/POST `/wms/warehouse/warehouses/{id}/bins` | Bounded bin inquiry / authorized versioned creation |
| PUT `/wms/warehouse/warehouses/{id}/default-bin` | Versioned owned-default selection |
| PUT `/wms/warehouse/bins/{id}` | Versioned bin maintenance |

Selection lines use `orderLineId`, `binId`, `quantity`. Planning query parameters use `warehouseId`, not the retired generic location identity.

## Deployment

This is a breaking pre-production fresh-database baseline, not an upgrade/backfill path. See [database migrations](database-migrations.md). The runner rejects the old locations schema; no task authorizes resetting an existing database. Test only on explicitly disposable databases. Financial costing remains a separate future slice.
