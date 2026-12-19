# Sales fulfillment and shortage planning

## Implemented scope

1. Quantity-only shipments against accepted SO lines, with atomic Stock issues.
2. Explicit SO need dates/fulfillment warehouses, PO expected dates/receiving warehouses, and supplier-item calendar-day lead times.
3. On-demand, read-only, time-phased shortage preview for one item/warehouse.

Shared stock is pooled in previews, **not reserved**. No background engine, automatic PO generation, inventory costing/COGS, return/reversal workflow or order releases are included. Shortage inquiry, purchasing schedule/previews and
supplier-item setup have [CLI, HTTP and Web interfaces](planning-interfaces.md); allocation/shipment and split-bin receiving HTTP endpoints also share owner boundaries; see [warehouse management](warehouse-management.md). [Purchase proposals](purchase-proposals.md) add explicit persisted refresh and buyer-reviewed draft PO conversion across all three interfaces.

## Ownership

- Sales owns immutable `shipments` / `shipment_lines` and mutable `line_schedules`.
- Purchasing owns mutable `line_schedules` and audited `supplier_items`.
- Stock owns the linked posted quantity issues/receipts.
- Accounting integrates shipment posting and existing commercial/accounting commands; shipping has no GL effect.
- `DERP.Planning` owns a pure `ShortagePolicy` and a snapshot-reading `PlanningOperations` boundary. Its proposal workflow now owns retained recommendations, allocations, command evidence and concurrency scopes in schema `planning`; ordinary shortage preview remains read-only.

A line has one current warehouse/date schedule, not multiple quantity/date releases. Partial shipments and partial PO receipts are supported independently. Scheduling accepted orders never edits agreed quantities, prices or costs. Normal EF saves reject schedule changes outside the supported commands; use restricted credentials because SQL/bulk writes bypass application workflows.

## Operations

```csharp
await sales.ScheduleOrderLine(scheduleCommandId, soId, soLineId, warehouseId, needDate);
await purchasing.SchedulePurchaseOrderLine(deliveryCommandId, poId, poLineId, warehouseId, expectedDate);
await purchasing.SetSupplierItem(vendorId, itemId, leadTimeDays: 3);

// Reserve manually selected physical bin stock first; the bin must belong to the scheduled warehouse.
await sales.AllocateOrderStock(allocationCommandId, soId,
    [new ShippingSelection(soLineId, binId, 2m)]);
var preview = await sales.ExplainShipment(soId, shipDate,
    [new ShippingSelection(soLineId, binId, 2m)]);
var shipment = await sales.ShipOrder(shipmentId, soId, shipDate,
    [new ShippingSelection(soLineId, binId, 2m)]);
var progress = await sales.Fulfillment(soId);

var planning = new PlanningOperations(dataSource, timeProvider, authorizer);
var shortages = await planning.PreviewShortages(itemId, warehouseId, planningDate);
```

Retain command IDs for ambiguous-response retries. Same command/request/actor returns its original result; a changed request or actor is rejected, and permissions are checked again. SetSupplierItem is an audited natural-key master-data upsert, not an immutable business command receipt.

`ExplainOrderLineSchedule` and `ExplainPurchaseOrderLineSchedule` share definitions/evaluators with schedule execution. `ExplainShipment` returns the common `OperationPreview`; a preview is advisory and does not reserve stock. Selection-specific operations have dedicated previews rather than appearing as parameterless lifecycle actions.

Fulfillment reports ordered, shipped and remaining quantities, current schedules, and shipment → SO-line → Stock movement links. Billing quantity reservations are entirely separate from physical fulfillment.

## Shipment guarantees

- Only accepted orders can ship. Positive quantities must fit numeric(19,4), belong to the order and not exceed remaining demand.
- Selection may split a line over warehouses, but each line/warehouse pair appears once. Availability checks aggregate selections sharing an item/warehouse.
- Actual Stock posting rechecks availability after acquiring its item lock. Shipping may drain an inactive warehouse, just like a standalone Stock issue.
- Posting uses one READ COMMITTED transaction, an SO row lock, deterministic item/warehouse lock ordering and Stock's transaction-aware posting boundary.
- Shipment, all issues, updated aggregate token and versioned command evidence commit together. Whole-operation retries use fresh contexts.
- Deployment triggers reject shipment/header line UPDATE, DELETE and TRUNCATE. Normal EF also rejects unsupported insertion/mutation. SQL INSERT is not a supported business API.
- Cancellation is blocked after any shipment. Partial cancellation/returns need explicit future workflows; never delete shipment history.

Close now requires **both full posted billing and full shipping**, not payment. Cancel requires no active invoices and no shipments. Close/Cancel definition v2 is executed; v1 remains resolvable for old traces. Other existing Sales graphs remain v1.

Quantity-only shipping does not make this a fully accounted goods-sales ERP. The existing revenue-at-invoice model is unchanged; financial inventory/COGS reconciliation requires a later costing slice.

## Planning facts and netting

Preview obtains one REPEATABLE READ, READ ONLY PostgreSQL snapshot across module contexts. It loads current posted on-hand, unshipped accepted SO demand, and unreceived accepted PO quantities.

- Draft/rejected/cancelled SOs do not create demand.
- Legacy Closed SOs with remaining physical demand are retained in the calculation when scheduled and flagged for explicit review. They are not silently reopened.
- Draft/rejected/cancelled POs are not committed supply.
- A received quantity is removed from incoming PO supply; its Stock movement is already reflected in on-hand at its actual warehouse. Do not count both.
- Scheduled lines at other warehouses do not participate; there is no automatic inter-warehouse transfer.
- Missing SO/PO schedules produce visible issues and `IsComplete = false`. Unscheduled quantities are not given invented dates/warehouses and are not netted.
- An overdue incoming PO is not assumed available today. It is flagged/excluded until actually received or explicitly rescheduled. Incoming supply to inactive warehouses is likewise excluded.
- Only active vendor/item links supply lead-time options. Missing eligible suppliers for a shortage are flagged. Explicit catalog prices, vendor item numbers and preferred-source markers are exposed to buyers; none are inferred. See [vendor/item pricing](vendor-item-pricing.md).

The pure policy sorts demand by need date, then order/line UUID for stable ties. It consumes eligible stock/incoming supply once, in available-date order. Supply on the need date is eligible; later supply is not. Overdue demand is evaluated as needed on the planning date while retaining the original need date.

Example: demand 10 tomorrow and 10 next week, with 10 arriving in between. The first demand has shortage 10; the later demand can use the receipt. Total additional on-time replenishment is 10, not 20. Shortages implicitly assume hypothetical on-time replenishment; they do not consume later real supply or create an actual proposal.

Output includes per-demand coverage sources, uncovered quantity, unused supply, supplier order-by dates/expedite flags, snapshot evaluation time, policy version, order/schedule versions and Stock movement evidence. Lead times use calendar days; there is no working-day calendar, MOQ/pack-size policy or pricing engine yet.

`planningDate` anchors the current snapshot calculation. It is **not** a historical as-of inventory report or an accounting-date filter. Current on-hand includes all posted movement business dates, consistent with Stock. A future production date policy must address future-dated physical postings explicitly.

## Draft sales promise estimates

The sales order document estimates when each full draft line can be supplied. Today means posted stock at active warehouses covers the quantity after protecting existing demand. Lines for the same item consume the available quantity in line-number order. If stock falls short, the estimate is today plus the active preferred vendor's calendar-day lead time, or the shortest active lead time when no supplier is preferred. Expected PO receipts are not counted in this estimate. If availability or the required lead time cannot be determined, the line shows no estimate. These dates neither reserve stock nor commit a ship or delivery date.

## Authorization

Planning requires ReadPlanning and ReadStock on item/warehouse, ReadSupplierItems on the item, ReadOrder on relevant item SOs, ReadPurchaseOrder on relevant accepted item POs and ReadVendor on eligible supplier options. It fails closed if related documents are hidden rather than showing a misleading complete plan. This first item-wide authorization scope is deliberately conservative, including relevant orders scheduled to other warehouses.

Shipment execution requires ShipOrder on the SO plus Issue on each item/warehouse. Schedule commands require their verb on both order/warehouse. Previews require document read permission independently of command permission. Fulfillment links require ReadShipment and ReadStock for included posted details.

## Deployment and legacy data

Apply SalesFulfillment and PurchasingSchedules through DERP.Migrations. Sales now depends on Warehouses and Stock as well as Customers/Inventory; runner order already satisfies this.

No schedules, supplier links, shipments or historical dates are backfilled. Review old closed orders, including service-only use cases, before treating them as physical demand. There is no service/stock-item classification yet; all order quantities in this slice use stocking units.

## Checks

```bash
dotnet test tests/DERP.Planning.Tests
dotnet test tests/DERP.Accounting.Tests
dotnet test tests/DERP.Migrations.Tests
dotnet test
```

Tests cover pure deterministic netting, multiple SOs, late receipts, partial supply, shipping concurrency, idempotency, posting rollback, authorization, immutable retention, schedule evidence, inactive suppliers, warehouse isolation, missing inputs and full migration/script application.
