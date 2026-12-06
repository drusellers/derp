# DERP.Sales

`CustomerOpenOrdersInquiry` is a read-only, no-tracking customer-scoped summary requiring `ReadCustomerSalesOrders` on the customer UUID. It returns number/date/status for the latest 20 non-Closed/non-Cancelled orders (plus a more-results flag), including draft/rejected/pending approval. This is neither an outstanding-fulfillment nor unpaid-balance inquiry, and it creates no records. The Web Sales widget owns presentation and request-read reuse; role choice never grants this permission.

> Order approvals: new submissions now wait in PendingApproval for an explicit review decision.
> Focused document/editor/approval pages supplement the retained single-page process workspaces.
> See [order documents and approval](../../../../docs/order-approvals.md) for commands, concurrency and deployment notes.
> Historical accepted orders and rejection receipts are not rewritten.


Basic sales-order persistence in PostgreSQL schema `sales`:

- `sales_orders`: UUID, sequence-generated zero-padded unique order number, customer UUID, order date and optional `CustomerPurchaseOrderNumber` (50 characters, trimmed; blank becomes null). The customer PO reference is captured at creation, is not unique and does not link to our Purchasing documents. Existing orders retain null; no references are invented. The new-order web form and CLI `sales order create --customer-po-number` accept it; operation evidence retains it.
- `sales_order_lines`: UUID, order UUID, positive line number, inventory item UUID, positive quantity and nonnegative agreed unit price.
- Quantity and price use `numeric(19,4)`; domain methods reject excess precision/range instead of silently rounding.
- Both tables use shared audit columns and optimistic concurrency through `AddDerpSales`.
- Orders have Draft/Accepted/Rejected/Cancelled/Closed lifecycle states. `order_operations` stores immutable command receipts with sequence, actor/time, before/after state, definition/order versions, request, trace and evidence snapshots.

Real database foreign keys target `customers.customers(id)` and `inventory.items(id)`, never editable master numbers. Key-only reference mappings are excluded from Sales migrations; Sales does not own or modify master data. Apply Customers, Inventory, Warehouses and Stock migrations first (the standalone runner already does this). Referenced masters cannot be deleted. Deleting an unprocessed draft cascades to its lines; non-draft orders and operation history are retained, and receipts restrict order deletion.

```csharp
services.AddDerpSales(options => options.ConnectionString = connectionString);

var order = new SalesOrder(customerId, new DateOnly(2026, 10, 20));
order.AddLine(itemId, quantity: 2.5m, unitPrice: 12.3456m);
db.SalesOrders.Add(order);
await db.SaveChangesAsync(); // assigns order.Number
```

Prices are explicit snapshots: changing an item's standard price does not change existing lines. Load the complete Lines collection before adding lines to an existing order; numbering is unique within each order. Concurrent additions of the same line number fail the database unique constraint and require reload/retry.

Empty drafts are allowed; submission checks authorization, draft state, active customer and nonempty lines through an executable versioned decision graph. Rejected orders must be explicitly revised before editing; accepted/historical content is frozen. `DERP.OrderToCash.SalesAccounting` supplies CreateOrder/AddOrderLine/ChangeOrderLine/RemoveOrderLine/SubmitOrder/ReviseOrder/CancelOrder/CloseOrder commands, previews, action discovery and retained history. Closing requires full posted billing and shipping, not payment; cancellation requires no active invoices or shipments. Direct entity/EF access is not a supported business-operation API. Sales owns posted shipment documents and line schedules; Stock movements are posted through the Accounting integration boundary. Sales now owns order financial totals, customer-owned ship-to/bill-to FKs and address snapshots, tax calculation batches and `sales_orders_tax` component provenance. Only the current calculation sums to the header; line/delivery changes invalidate it. See [sales tax and shipping](../../../../docs/sales-tax-and-shipping.md). No discounts, currency conversion or direct accounting writes. See [decision-graph style and future reuse](../../../../docs/decision-graphs.md). [DERP.OrderToCash](../../../operations/DERP.SalesOperations/README.md) prepares Receivables invoices from these orders, supports split quantities, prevents overbilling and coordinates atomic posting into GL. Invoice rounding is defined there; orders themselves remain non-accounting documents. Once invoiced, source order/line FKs prevent their deletion. Raw SQL bypasses application auditing/concurrency and PostgreSQL may round excess numeric scale.

## Fulfillment and planning

`SalesAccounting.ScheduleOrderLine` sets one current need date/warehouse in `line_schedules`, separately from frozen agreed terms. `ShipOrder` atomically posts immutable `shipments`/`shipment_lines`, Stock issues and versioned evidence; `Fulfillment` derives remaining demand and lineage. No COGS, persistent reservations or returns. Deployment triggers retain shipments; raw INSERT is not a supported API. Legacy documents get no invented schedules or shipments. Close/Cancel use definition v2 with v1 retained. See [fulfillment and planning](../../../../docs/fulfillment-and-planning.md).

## Future consideration: releases

We may want to support sales-order **releases** later: scheduled quantities and delivery dates against an order line, allowing one order commitment to be fulfilled in multiple releases. This is a future design consideration, not part of the current model or a committed implementation.

Deployment migration/snapshot: `src/hosts/DERP.Migrations/Migrations/Sales/`. Unit/model tests: `tests/DERP.Sales.Tests/`. Cross-module PostgreSQL tests in `tests/DERP.Migrations.Tests/` exercise both EF migrations and idempotent SQL in disposable databases.
