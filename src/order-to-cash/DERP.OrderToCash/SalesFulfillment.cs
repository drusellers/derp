using System.Text.Json;
using DERP.Abstractions;
using DERP.Sales;
using DERP.Stock;
using Microsoft.EntityFrameworkCore;

namespace DERP.OrderToCash;

public sealed record ShippingSelection(Guid OrderLineId, Guid LocationId, decimal Quantity);
public sealed record FulfillmentLine(Guid OrderLineId, decimal Ordered, decimal Shipped, SalesLineSchedule? Schedule)
{
    public decimal Remaining => Ordered - Shipped;
}
public sealed record OrderFulfillment(Guid OrderId, string Progress, IReadOnlyList<FulfillmentLine> Lines, IReadOnlyList<Shipment> Shipments);

public sealed partial class SalesAccounting
{
    public Task<OrderOperation> ScheduleOrderLine(Guid commandId, Guid orderId, Guid lineId, Guid locationId,
        DateOnly needDate, CancellationToken ct = default) => Run(async s =>
    {
        const string verb = "ScheduleOrderLine";
        await RequirePermission(verb, orderId, ct);
        await RequirePermission(verb, locationId, ct);
        var request = JsonSerializer.Serialize(new { lineId, locationId, needDate });
        if (await Previous(s, commandId, orderId, verb, request, ct) is { } prior) return prior;
        var order = await s.Sales.SalesOrders.Include(o => o.Lines).SingleAsync(o => o.Id == orderId, ct);
        var evaluation = RequireReady(verb, await EvaluateSalesSchedule(s, order, lineId, locationId, needDate, true, ct));
        var schedule = await s.Sales.LineSchedules.SingleOrDefaultAsync(l => l.Id == lineId, ct);
        if (schedule is null) s.Sales.Add(new SalesLineSchedule(lineId, locationId, needDate));
        else schedule.Reschedule(locationId, needDate);
        order.Version = Guid.NewGuid();
        await s.Sales.SaveChangesAsync(ct);
        return await Record(s, commandId, orderId, verb, request, order.Status, order.Status, evaluation, ct);
    }, ct);

    private static async Task<DecisionEvaluation> EvaluateSalesSchedule(AccountingSession s, SalesOrder order,
        Guid lineId, Guid locationId, DateOnly needDate, bool permitted, CancellationToken ct)
    {
        if (!permitted) return OperationGraph("ScheduleOrderLine").Evaluate(_ => false);
        var valid = needDate != default && needDate >= order.OrderDate
            && await s.Locations.Locations.AnyAsync(l => l.Id == locationId, ct);
        return OperationGraph("ScheduleOrderLine").Evaluate(id => id switch
        {
            "permitted" => permitted, "state" => order.Status is OrderStatus.Draft or OrderStatus.Accepted,
            "line" => order.Lines.Any(l => l.Id == lineId), "schedule" => valid,
            _ => throw new InvalidOperationException("Unknown scheduling decision.")
        });
    }

    public Task<OperationPreview> ExplainOrderLineSchedule(Guid orderId, Guid lineId, Guid locationId, DateOnly needDate, CancellationToken ct = default) => Run(async s =>
    {
        await RequirePermission("ReadOrder", orderId, ct);
        var order = await s.Sales.SalesOrders.Include(o => o.Lines).SingleAsync(o => o.Id == orderId, ct);
        var permitted = await authorizer.IsAllowed("ScheduleOrderLine", orderId, ct)
            && await authorizer.IsAllowed("ScheduleOrderLine", locationId, ct);
        return new OperationPreview(orderId, order.Version, timeProvider.GetUtcNow(), "ScheduleOrderLine",
            await EvaluateSalesSchedule(s, order, lineId, locationId, needDate, permitted, ct));
    }, ct);

    private static ShippingSelection[] ShippingLines(IReadOnlyList<ShippingSelection> lines)
    {
        ArgumentNullException.ThrowIfNull(lines);
        var snapshot = lines.OrderBy(l => l.OrderLineId).ThenBy(l => l.LocationId).ToArray();
        if (snapshot.Select(l => (l.OrderLineId, l.LocationId)).Distinct().Count() != snapshot.Length)
            throw new ArgumentException("Select each order-line/location pair once.");
        return snapshot;
    }

    private async Task AuthorizeShipment(SalesOrder order, ShippingSelection[] selected, CancellationToken ct)
    {
        foreach (var selection in selected)
        {
            if (order.Lines.SingleOrDefault(l => l.Id == selection.OrderLineId) is { } line)
                await RequirePermission("Issue", line.ItemId, ct);
            await RequirePermission("Issue", selection.LocationId, ct);
        }
    }

    private async Task<DecisionEvaluation> EvaluateShipment(AccountingSession s, SalesOrder order,
        ShippingSelection[] selected, DateOnly date, bool permitted, CancellationToken ct)
    {
        if (!permitted) return OperationGraph("ShipOrder").Evaluate(_ => false);
        var lines = order.Lines.ToDictionary(l => l.Id);
        var valid = selected.Length > 0 && selected.All(l => lines.ContainsKey(l.OrderLineId) && l.LocationId != Guid.Empty
            && LineValuesValid(l.Quantity, 0));
        var shipped = await s.Sales.ShipmentLines.Where(l => s.Sales.Shipments.Any(sh => sh.Id == l.ShipmentId && sh.SalesOrderId == order.Id)).ToListAsync(ct);
        var remaining = valid && selected.GroupBy(l => l.OrderLineId).All(g => g.Sum(l => l.Quantity)
            <= lines[g.Key].Quantity - shipped.Where(l => l.SalesOrderLineId == g.Key).Sum(l => l.Quantity));
        var stock = valid;
        if (valid)
        {
            foreach (var group in selected.GroupBy(l => (lines[l.OrderLineId].ItemId, l.LocationId)))
            {
                var (itemId, locationId) = group.Key;
                var balance = await s.Stock.Movements.Where(m => m.ItemId == itemId)
                    .SumAsync(m => (m.DestinationLocationId == locationId ? m.Quantity : 0m)
                        - (m.SourceLocationId == locationId ? m.Quantity : 0m), ct);
                stock &= await s.Locations.Locations.AnyAsync(l => l.Id == locationId, ct) && balance >= group.Sum(l => l.Quantity);
            }
        }
        var credit = order.Status == OrderStatus.Accepted && valid && remaining && date != default && date >= order.OrderDate && stock
            ? await Credit(s, order, ct, date) : null;
        return OperationGraph("ShipOrder").Evaluate(id => id switch
        {
            "permitted" => permitted, "state" => order.Status == OrderStatus.Accepted,
            "selection" => valid, "remaining" => remaining,
            "date" => date != default && date >= order.OrderDate, "stock" => stock,
            "credit" => credit?.ReleaseAllowed ?? false,
            _ => throw new InvalidOperationException("Unknown shipment decision.")
        });
    }

    public Task<Shipment> ShipOrder(Guid shipmentId, Guid orderId, DateOnly date,
        IReadOnlyList<ShippingSelection> lines, CancellationToken ct = default, string? freightProvider = null)
    {
        freightProvider = string.IsNullOrWhiteSpace(freightProvider) ? null : freightProvider.Trim();
        if (freightProvider is { Length: > 100 }) throw new ArgumentException("Freight provider must be at most 100 characters.");
        var selected = ShippingLines(lines);
        return Run(async s =>
        {
            const string verb = "ShipOrder";
            await RequirePermission(verb, orderId, ct);
            var order = await s.Sales.SalesOrders.FromSqlInterpolated($"SELECT * FROM sales.sales_orders WHERE id = {orderId} FOR UPDATE")
                .Include(o => o.Lines).SingleAsync(ct);
            await AuthorizeShipment(order, selected, ct);
            var requestLines = selected.Select(l => new { l.OrderLineId, l.LocationId, Quantity = Normalize(l.Quantity) });
            // Keep legacy request identity when no provider was supplied.
            var request = freightProvider is null
                ? JsonSerializer.Serialize(new { date, Lines = requestLines })
                : JsonSerializer.Serialize(new { date, Lines = requestLines, FreightProvider = freightProvider });
            if (await Previous(s, shipmentId, orderId, verb, request, ct) is not null)
                return await s.Sales.Shipments.Include(sh => sh.Lines).SingleAsync(sh => sh.Id == shipmentId, ct);
            await FenceCredit(s, order.CustomerId, ct);
            var evaluation = RequireReady(verb, await EvaluateShipment(s, order, selected, date, true, ct));
            var shipment = new Shipment(shipmentId, orderId, date, freightProvider);
            var stock = new StockOperations(dataSource, currentActor, timeProvider, authorizer);
            foreach (var selection in selected.OrderBy(l => order.Lines.Single(ol => ol.Id == l.OrderLineId).ItemId).ThenBy(l => l.LocationId))
            {
                var line = order.Lines.Single(l => l.Id == selection.OrderLineId);
                var movement = await stock.PostInTransaction(new StockRequest(Guid.NewGuid(), StockMovementKind.Issue,
                    line.ItemId, selection.LocationId, null, selection.Quantity, date, $"Shipment {shipmentId}"), s.Inventory, s.Locations, s.Stock, ct);
                var item = await s.Inventory.Items.SingleAsync(i => i.Id == line.ItemId, ct);
                shipment.AddLine(line.Id, line.ItemId, selection.LocationId, movement.Id, selection.Quantity, item.Name, movement.StockingUnit);
            }
            s.Sales.Add(shipment);
            order.Version = Guid.NewGuid();
            await s.Sales.SaveChangesAsync(ct);
            await Record(s, shipmentId, orderId, verb, request, order.Status, order.Status, evaluation, ct, await Credit(s, order, ct, date));
            return shipment;
        }, ct, shipping: true);
    }

    public Task<OperationPreview> ExplainShipment(Guid orderId, DateOnly date, IReadOnlyList<ShippingSelection> lines, CancellationToken ct = default)
    {
        var selected = ShippingLines(lines);
        return Run(async s =>
        {
            await RequirePermission("ReadOrder", orderId, ct);
            var order = await s.Sales.SalesOrders.Include(o => o.Lines).SingleAsync(o => o.Id == orderId, ct);
            var permitted = await authorizer.IsAllowed("ShipOrder", orderId, ct);
            foreach (var selection in selected)
            {
                if (order.Lines.SingleOrDefault(l => l.Id == selection.OrderLineId) is { } line)
                    permitted &= await authorizer.IsAllowed("Issue", line.ItemId, ct);
                permitted &= await authorizer.IsAllowed("Issue", selection.LocationId, ct);
            }
            return new OperationPreview(orderId, order.Version, timeProvider.GetUtcNow(), "ShipOrder",
                await EvaluateShipment(s, order, selected, date, permitted, ct));
        }, ct);
    }

    public Task<OrderFulfillment> Fulfillment(Guid orderId, CancellationToken ct = default) => Run(async s =>
    {
        await RequirePermission("ReadOrder", orderId, ct);
        var order = await s.Sales.SalesOrders.Include(o => o.Lines).SingleAsync(o => o.Id == orderId, ct);
        var shipments = await s.Sales.Shipments.AsNoTracking().Include(sh => sh.Lines).Where(sh => sh.SalesOrderId == orderId).OrderBy(sh => sh.ShipmentDate).ThenBy(sh => sh.Id).ToListAsync(ct);
        foreach (var shipment in shipments)
        {
            await RequirePermission("ReadShipment", shipment.Id, ct);
            foreach (var line in shipment.Lines)
            {
                await RequirePermission("ReadStock", line.ItemId, ct);
                await RequirePermission("ReadStock", line.LocationId, ct);
            }
        }
        var ids = order.Lines.Select(l => l.Id).ToArray();
        var schedules = await s.Sales.LineSchedules.AsNoTracking().Where(l => ids.Contains(l.Id)).ToDictionaryAsync(l => l.Id, ct);
        var result = order.Lines.OrderBy(l => l.LineNumber).Select(l => new FulfillmentLine(l.Id, l.Quantity,
            shipments.SelectMany(sh => sh.Lines).Where(sl => sl.SalesOrderLineId == l.Id).Sum(sl => sl.Quantity), schedules.GetValueOrDefault(l.Id))).ToArray();
        return new OrderFulfillment(orderId, result.Length > 0 && result.All(l => l.Remaining == 0) ? "FullyShipped"
            : result.Any(l => l.Shipped > 0) ? "PartiallyShipped" : "NotShipped", result, shipments);
    }, ct);
}
