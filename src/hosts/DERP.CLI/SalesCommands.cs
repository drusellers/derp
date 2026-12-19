using System.CommandLine;
using DERP.Sales;
using Microsoft.EntityFrameworkCore;

namespace DERP.CLI;

public sealed partial class CliApp
{
    private Command Sales()
    {
        var group = new Command("sales", "Sales order lifecycle, quantity-only shipping and fulfillment inquiry.");
        var options = new SalesCliOptions();
        options.AddTo(group);
        AddDecisionDiscovery(group, DERP.OrderToCash.SalesAccounting.Operations, DERP.OrderToCash.SalesAccounting.OperationGraph);
        var orders = new Command("order", "Draft commercial intent; shipping, billing and settlement progress are independent.");
        group.Subcommands.Add(orders);
        SalesCreditCommands(group, orders, options);

        var limit = new Option<int>("--limit") { DefaultValueFactory = _ => 100 };
        var offset = new Option<int>("--offset") { DefaultValueFactory = _ => 0 };
        var status = new Option<OrderStatus?>("--status");
        var list = new Command("list", "List orders by date/UUID.") { limit, offset, status };
        BindSales(list, options, false, async (s, p, ct) =>
        {
            var size = Page(p, limit, offset);
            var query = s.So.SalesOrders.AsNoTracking().AsQueryable();
            if (p.GetValue(status) is { } state) query = query.Where(o => o.Status == state);
            return new(await query.OrderBy(o => o.OrderDate).ThenBy(o => o.Id).Skip(p.GetValue(offset)).Take(size)
                .Select(o => new { o.Id, o.Number, o.CustomerPurchaseOrderNumber, o.CustomerId, o.OrderDate, o.Status, o.Version }).ToListAsync(ct));
        });
        orders.Subcommands.Add(list);

        var createId = CallerId();
        var createCommand = CallerId("--command-id");
        var customer = Required("--customer", "Customer public number.");
        var date = Required("--date", "Order date, yyyy-MM-dd.");
        var customerPo = new Option<string?>("--customer-po-number") { Description = "Optional customer purchase order number (maximum 50 characters)." };
        var create = new Command("create", "Create a draft sales order; retain both document and command UUIDs.") { createId, createCommand, customer, date, customerPo };
        BindSales(create, options, true, async (s, p, ct) => new(await s.Workflow.CreateOrder(
            Nonempty(p.GetValue(createCommand)), Nonempty(p.GetValue(createId)), await s.Customer(p.GetValue(customer)!, ct), Date(p.GetValue(date)!), p.GetValue(customerPo), ct)));
        orders.Subcommands.Add(create);

        foreach (var verb in new[] { "show", "lineage", "fulfillment", "history", "actions" })
        {
            var id = new Argument<Guid>("order-id");
            var command = new Command(verb, $"Inspect sales order {verb}; no writes.") { id };
            BindSales(command, options, false, async (s, p, ct) =>
            {
                var order = await s.Order(p.GetValue(id), ct);
                return verb switch
                {
                    "show" => new(order),
                    "lineage" => new(await s.Workflow.OrderLineage(order.Id, ct)),
                    "fulfillment" => new(await s.Workflow.Fulfillment(order.Id, ct)),
                    "history" => new(await s.Workflow.OrderHistory(order.Id, ct)),
                    _ => new(await s.Workflow.OrderActions(order.Id, ct))
                };
            });
            orders.Subcommands.Add(command);
        }

        foreach (var verb in new[] { "add-line", "change-line" })
        {
            var id = new Argument<Guid>("order-id");
            var commandId = CallerId("--command-id");
            var item = Required("--item", "Item public number.");
            var line = CallerId("--line");
            var quantity = Required("--quantity", "Positive quantity in the item's stocking unit.");
            var price = Required("--unit-price", "Explicit agreed price, up to four decimal places.");
            var command = new Command(verb, "Edit draft sales order lines; never silently use today's master price.") { id, commandId, quantity, price };
            if (verb == "add-line") command.Options.Add(item); else command.Options.Add(line);
            BindSales(command, options, true, async (s, p, ct) =>
            {
                var order = await s.Order(p.GetValue(id), ct);
                return new(verb == "add-line"
                    ? await s.Workflow.AddOrderLine(Nonempty(p.GetValue(commandId)), order.Id,
                        await s.Item(p.GetValue(item)!, ct), Amount(p.GetValue(quantity)), Amount(p.GetValue(price)), ct)
                    : await s.Workflow.ChangeOrderLine(Nonempty(p.GetValue(commandId)), order.Id,
                        Nonempty(p.GetValue(line)), Amount(p.GetValue(quantity)), Amount(p.GetValue(price)), ct));
            });
            orders.Subcommands.Add(command);
        }


        foreach (var verb in new[] { "approve", "return", "withdraw" })
        {
            var id = new Argument<Guid>("order-id");
            var commandId = CallerId("--command-id");
            var version = CallerId("--version");
            var submission = CallerId("--submission");
            var reason = Required("--reason", "Reason for returning the submitted order, up to 1000 characters.");
            var command = new Command(verb, "Review an exact pending submission. Self-approval is allowed.") { id, commandId, version, submission };
            if (verb == "return") command.Options.Add(reason);
            BindSales(command, options, true, async (s, p, ct) =>
            {
                var order = await s.Order(p.GetValue(id), ct);
                var caller = Nonempty(p.GetValue(commandId));
                var expected = Nonempty(p.GetValue(version));
                var pending = Nonempty(p.GetValue(submission));
                var result = verb switch
                {
                    "approve" => await s.Workflow.ApproveOrder(caller, order.Id, expected, pending, ct),
                    "return" => await s.Workflow.ReturnOrder(caller, order.Id, expected, pending, p.GetValue(reason)!, ct),
                    _ => await s.Workflow.WithdrawOrder(caller, order.Id, expected, pending, ct)
                };
                return new(result);
            });
            orders.Subcommands.Add(command);
        }

        foreach (var verb in new[] { "submit", "revise", "cancel", "close" })
        {
            var id = new Argument<Guid>("order-id");
            var commandId = CallerId("--command-id");
            var reason = Required("--reason", "Cancellation reason, up to 1000 characters.");
            var command = new Command(verb, $"{verb} a sales order through its decision graph.") { id, commandId };
            if (verb == "cancel") command.Options.Add(reason);
            BindSales(command, options, true, async (s, p, ct) =>
            {
                var order = await s.Order(p.GetValue(id), ct);
                var caller = Nonempty(p.GetValue(commandId));
                var operation = verb switch
                {
                    "submit" => await s.Workflow.SubmitOrder(caller, order.Id, ct),
                    "revise" => await s.Workflow.ReviseOrder(caller, order.Id, ct),
                    "cancel" => await s.Workflow.CancelOrder(caller, order.Id, p.GetValue(reason)!, ct),
                    _ => await s.Workflow.CloseOrder(caller, order.Id, ct)
                };
                return new(operation, operation.Outcome is "blocked" or "denied" or "rejected" ? 2 : 0);
            });
            if (verb == "submit")
                DescribeOperation(command, "DERP.SalesOperations", DERP.ModuleDeclarations.SalesOperationsPublicSurface.SubmitOrderId);
            orders.Subcommands.Add(command);
        }

        foreach (var preview in new[] { false, true })
        {
            var id = new Argument<Guid>("order-id");
            var shipment = CallerId();
            var when = Required("--date", "Shipment business date, yyyy-MM-dd.");
            var file = Required("--file", "JSON shipping-selection array; '-' reads stdin.");
            var command = new Command(preview ? "preview-ship" : "ship", preview ? "Explain shipping without posting/reserving. Uses current on-hand."
                : "Atomically post shipment, Stock issues and evidence; no COGS or GL journal.") { id, when, file };
            if (!preview) command.Options.Add(shipment);
            BindSales(command, options, !preview, async (s, p, ct) =>
            {
                var order = await s.Order(p.GetValue(id), ct);
                var selected = await ShipmentLines(s, p.GetValue(file)!, ct);
                var day = Date(p.GetValue(when)!);
                return preview ? PreviewResult(await s.Workflow.ExplainShipment(order.Id, day, selected, ct))
                    : new(await s.Workflow.ShipOrder(Nonempty(p.GetValue(shipment)), order.Id, day, selected, ct));
            });
            orders.Subcommands.Add(command);
        }

        foreach (var preview in new[] { false, true })
        {
            var id = new Argument<Guid>("order-id");
            var commandId = CallerId("--command-id");
            var line = CallerId("--line");
            var warehouse = Required("--warehouse", "Warehouse public code.");
            var need = Required("--need-date", "Need date, yyyy-MM-dd.");
            var command = new Command(preview ? "preview-schedule" : "schedule", "Maintain logistics separately from frozen commercial terms; does not reserve stock.") { id, line, warehouse, need };
            if (!preview) command.Options.Add(commandId);
            BindSales(command, options, !preview, async (s, p, ct) =>
            {
                var order = await s.Order(p.GetValue(id), ct);
                var lineId = Nonempty(p.GetValue(line));
                var warehouseId = await s.WarehouseFacility(p.GetValue(warehouse)!, ct);
                var needDate = Date(p.GetValue(need)!);
                return preview ? PreviewResult(await s.Workflow.ExplainOrderLineSchedule(order.Id, lineId, warehouseId, needDate, ct))
                    : new(await s.Workflow.ScheduleOrderLine(Nonempty(p.GetValue(commandId)), order.Id, lineId, warehouseId, needDate, ct));
            });
            orders.Subcommands.Add(command);
        }

        var shipments = new Command("shipment", "Immutable posted shipments.");
        var shipmentId = new Argument<Guid>("shipment-id");
        var showShipment = new Command("show", "Show retained lines and their Stock movement IDs.") { shipmentId };
        BindSales(showShipment, options, false, async (s, p, ct) => new(await s.So.Shipments.AsNoTracking().Include(sh => sh.Lines)
            .SingleOrDefaultAsync(sh => sh.Id == Nonempty(p.GetValue(shipmentId)), ct) ?? throw new KeyNotFoundException("Shipment was not found.")));
        shipments.Subcommands.Add(showShipment);
        group.Subcommands.Add(shipments);
        AddSalesTaxCommands(group, orders, options);
        AddAllocationCommands(orders, options);
        return group;
    }
}
