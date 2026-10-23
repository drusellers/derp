# DERP.Purchasing

PO intent and physical receiving in PostgreSQL schema `purchasing`:

- `purchase_orders` / `purchase_order_lines`: stable vendor/item UUIDs, generated public order numbers, dates, positive quantities and nonnegative agreed costs.
- Lifecycle: Draft → Accepted/Rejected; rejected intent can be revised, unreceived intent cancelled, fully received/invoiced intent closed. Settlement is independent.
- `purchase_receipts` / `purchase_receipt_lines`: immutable posted physical receipts, location/unit/description/cost snapshots, retained rounded value, Stock movement and GL journal links.
- `purchase_operations`: immutable caller-command evidence, ordered sequence, actor/time, canonical request, graph version/trace and before/after lifecycle.

Use `AddDerpPurchasing` for shared audit/concurrency. UUID relationships target masters, not editable public numbers. Key-only mappings establish restricted cross-schema FKs without owning master, Stock or GL tables. Apply deployment migrations through `DERP.Migrations`.

`PurchaseOrder` and its domain methods model intent; **`DERP.ProcureToPay.PurchasingAccounting` is the supported business-operation boundary** for authorization, lifecycle checks, retries and cross-module effects. Do not expose EF CRUD or status PATCH as business operations. Accepted content is frozen; historical orders and command evidence are retained. PO-line changes advance parent concurrency tokens. Only the integration assembly can insert purchase receipts through normal saves; posted receipt content is immutable.

Quantities/costs fit numeric(19,4) without silent rounding. An agreed purchase cost is not the Inventory standard selling price or a full inventory-costing policy. Receipt lines round extensions away from zero to numeric(19,2). Receipts have positive totals and immediately post Stock and inventory/received-not-invoiced GL together. A PO itself never posts to GL.

See [purchase-to-pay](../../../docs/purchase-to-pay.md) for exact receiving/matching rules, accounting, concurrency, authorization and limits; [Accounting](../DERP.ProcureToPay/README.md) for an end-to-end example; and [decision graphs](../../../docs/decision-graphs.md) for explainability.

The lifecycle migration leaves existing purchase orders as drafts. Review and explicitly accept legacy intent before receiving; no historical receipts/journals are invented. Existing unsupported direct persistence can create drafts, but does not enforce active-vendor eligibility. Raw SQL/bulk writes bypass application immutability and workflow checks; restrict credentials.

`line_schedules` holds one current expected date/location per PO line, independently of frozen agreed terms. Use `SchedulePurchaseOrderLine` and its dedicated preview on PurchasingAccounting. `supplier_items` holds unique vendor/item flat prices, required vendor item numbers, calendar-day lead times and an optional preferred source through audited `SetSupplierItem` upserts. See [vendor/item pricing](../../../docs/vendor-item-pricing.md) for default/override, concurrency and legacy-demo rules. Existing orders have no fabricated schedules; read-only planning flags gaps. Accepted unreceived PO quantities are the only committed incoming supply, with overdue receipts explicitly flagged. See [fulfillment and planning](../../../docs/fulfillment-and-planning.md) and the [PO proposal follow-on](../../../docs/po-proposals-next.md).

No human approvals, tolerances, returns/reversals, tax, multicurrency, service procurement, full inventory costing or HTTP business endpoints.

```bash
dotnet test tests/DERP.Purchasing.Tests
dotnet test tests/DERP.Accounting.Tests
dotnet test tests/DERP.Migrations.Tests
```
