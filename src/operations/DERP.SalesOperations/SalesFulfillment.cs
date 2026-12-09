using System.Text.Json;
using DERP.Abstractions;
using DERP.Sales;
using DERP.Stock;
using DERP.Warehouse;
using Microsoft.EntityFrameworkCore;

namespace DERP.OrderToCash;

public sealed record ShippingSelection(Guid OrderLineId, Guid BinId, decimal Quantity);
public sealed record FulfillmentLine(Guid OrderLineId, decimal Ordered, decimal Shipped, SalesLineSchedule? Schedule)
{
    public decimal Remaining => Ordered - Shipped;
    public decimal Allocated { get; init; }
    public decimal UnallocatedRemaining => Remaining - Allocated;
}
public sealed record OrderFulfillment(Guid OrderId, string Progress, IReadOnlyList<FulfillmentLine> Lines, IReadOnlyList<Shipment> Shipments);

public sealed partial class SalesAccounting
{
    public Task<OrderOperation> ScheduleOrderLine(Guid commandId, Guid orderId, Guid lineId, Guid warehouseId,
        DateOnly needDate, CancellationToken ct = default) => Run(async s =>
    {
        const string verb = "ScheduleOrderLine";
        await RequirePermission(verb, orderId, ct);
        await RequirePermission(verb, warehouseId, ct);
        var request = JsonSerializer.Serialize(new { lineId, warehouseId, needDate });
        await FenceCommand(s, commandId, ct);
        if (await Previous(s, commandId, orderId, verb, request, ct) is { } prior) return prior;
        var order = await LockOrder(s, orderId, ct);
        var evaluation = RequireReady(verb, await EvaluateSalesSchedule(s, order, lineId, warehouseId, needDate, true, ct));
        var schedule = await s.Sales.LineSchedules.SingleOrDefaultAsync(l => l.Id == lineId, ct);
        if (schedule is null) s.Sales.Add(new SalesLineSchedule(lineId, warehouseId, needDate));
        else schedule.Reschedule(warehouseId, needDate);
        order.Version = Guid.NewGuid();
        await s.Sales.SaveChangesAsync(ct);
        return await Record(s, commandId, orderId, verb, request, order.Status, order.Status, evaluation, ct);
    }, ct);

    private static async Task<DecisionEvaluation> EvaluateSalesSchedule(AccountingSession s, SalesOrder order,
        Guid lineId, Guid warehouseId, DateOnly needDate, bool permitted, CancellationToken ct)
    {
        if (!permitted) return OperationGraph("ScheduleOrderLine").Evaluate(_ => false);
        var valid = needDate != default && needDate >= order.OrderDate
            && await s.Warehouses.Warehouses.AnyAsync(l => l.Id == warehouseId, ct);
        var previous = await s.Sales.LineSchedules.SingleOrDefaultAsync(l => l.Id == lineId, ct);
        var allocationsClear = previous is null || previous.WarehouseId == warehouseId
            || !await s.Warehouses.OutstandingAllocations().AnyAsync(a => a.OrderId == order.Id && a.OrderLineId == lineId, ct);
        return OperationGraph("ScheduleOrderLine").Evaluate(id => id switch
        {
            "permitted" => permitted, "state" => order.Status is OrderStatus.Draft or OrderStatus.Accepted,
            "line" => order.Lines.Any(l => l.Id == lineId), "schedule" => valid, "allocations" => allocationsClear,
            _ => throw new InvalidOperationException("Unknown scheduling decision.")
        });
    }

    public Task<OperationPreview> ExplainOrderLineSchedule(Guid orderId, Guid lineId, Guid warehouseId, DateOnly needDate, CancellationToken ct = default) => Run(async s =>
    {
        await RequirePermission("ReadOrder", orderId, ct);
        var order = await s.Sales.SalesOrders.Include(o => o.Lines).SingleAsync(o => o.Id == orderId, ct);
        var permitted = await authorizer.IsAllowed("ScheduleOrderLine", orderId, ct)
            && await authorizer.IsAllowed("ScheduleOrderLine", warehouseId, ct);
        return new OperationPreview(orderId, order.Version, timeProvider.GetUtcNow(), "ScheduleOrderLine",
            await EvaluateSalesSchedule(s, order, lineId, warehouseId, needDate, permitted, ct));
    }, ct);

    private static ShippingSelection[] ShippingLines(IReadOnlyList<ShippingSelection> lines)
    {
        ArgumentNullException.ThrowIfNull(lines);
        var snapshot = lines.OrderBy(l => l.OrderLineId).ThenBy(l => l.BinId).ToArray();
        if (snapshot.Select(l => (l.OrderLineId, l.BinId)).Distinct().Count() != snapshot.Length)
            throw new ArgumentException("Select each order-line/bin pair once.");
        return snapshot;
    }

    private async Task AuthorizeShipment(SalesOrder order, ShippingSelection[] selected, CancellationToken ct)
    {
        await RequirePermission("ConsumeAllocation", order.Id, ct);
        foreach (var selection in selected)
        {
            if (order.Lines.SingleOrDefault(l => l.Id == selection.OrderLineId) is { } line)
            {
                await RequirePermission("Issue", line.ItemId, ct);
                await RequirePermission("ConsumeAllocation", line.ItemId, ct);
            }
            await RequirePermission("Issue", selection.BinId, ct);
            await RequirePermission("ConsumeAllocation", selection.BinId, ct);
        }
    }

    private async Task<DecisionEvaluation> EvaluateShipment(AccountingSession s, SalesOrder order,
        ShippingSelection[] selected, DateOnly date, bool permitted, CancellationToken ct,
        string operation = "ShipOrder", bool plannedGrant = false, Guid? workId = null)
    {
        if (!permitted) return OperationGraph(operation).Evaluate(_ => false);
        var lines = order.Lines.ToDictionary(l => l.Id);
        var valid = selected.Length > 0 && selected.All(l => lines.ContainsKey(l.OrderLineId) && l.BinId != Guid.Empty
            && LineValuesValid(l.Quantity, 0));
        var shipped = await s.Sales.ShipmentLines.Where(l => s.Sales.Shipments.Any(sh => sh.Id == l.ShipmentId && sh.SalesOrderId == order.Id)).ToListAsync(ct);
        var remaining = valid && selected.GroupBy(l => l.OrderLineId).All(g => g.Sum(l => l.Quantity)
            <= lines[g.Key].Quantity - shipped.Where(l => l.SalesOrderLineId == g.Key).Sum(l => l.Quantity));
        var stock = valid;
        if (valid)
        {
            foreach (var group in selected.GroupBy(l => (lines[l.OrderLineId].ItemId, l.BinId)))
            {
                var (itemId, binId) = group.Key;
                var balance = await s.Stock.Movements.Where(m => m.ItemId == itemId)
                    .SumAsync(m => (m.DestinationBinId == binId ? m.Quantity : 0m)
                        - (m.SourceBinId == binId ? m.Quantity : 0m), ct);
                stock &= await s.Warehouses.Bins.AnyAsync(l => l.Id == binId, ct) && balance >= group.Sum(l => l.Quantity);
            }
        }
        var credit = order.Status == OrderStatus.Accepted && valid && remaining && date != default && date >= order.OrderDate && stock
            ? await Credit(s, order, ct, date) : null;
        var allocations = valid;
        if (valid)
        {
            if (plannedGrant) allocations = (await EvaluateAllocation(s, order, selected, true, ct)).Outcome == "allocated";
            else
            {
                var grants = await s.Warehouses.OutstandingAllocations().Where(a => a.OrderId == order.Id && a.WorkId == workId).ToListAsync(ct);
                allocations = selected.All(l => grants.Where(g => g.OrderLineId == l.OrderLineId && g.BinId == l.BinId).Sum(g => g.Outstanding) >= l.Quantity);
            }
        }
        var execution = true;
        if (workId is null)
        {
            var binIds = selected.Select(l => l.BinId).ToArray();
            var warehouseIds = s.Warehouses.Bins.Where(b => binIds.Contains(b.Id)).Select(b => b.WarehouseId);
            execution = !await s.Warehouses.Warehouses.AnyAsync(w => warehouseIds.Contains(w.Id)
                && (w.RequirePicking || w.RequirePacking), ct);
        }
        return OperationGraph(operation).Evaluate(id => id switch
        {
            "permitted" => permitted, "state" => order.Status == OrderStatus.Accepted,
            "selection" => valid, "remaining" => remaining,
            "date" => date != default && date >= order.OrderDate, "stock" => stock,
            "credit" => credit?.ReleaseAllowed ?? false, "allocations" => allocations, "execution" => execution,
            _ => throw new InvalidOperationException("Unknown shipment decision.")
        });
    }

    /// <summary>Ship existing grants selected by order line/bin. Unallocated stock cannot ship through this command.</summary>
    public Task<Shipment> ShipOrder(Guid shipmentId, Guid orderId, DateOnly date,
        IReadOnlyList<ShippingSelection> lines, CancellationToken ct = default, string? freightProvider = null) =>
        ShipCore(shipmentId, orderId, date, lines, false, ct, freightProvider);

    /// <summary>Manually selected bin stock is granted and consumed atomically, without a separate allocation visit.</summary>
    public Task<Shipment> AllocateAndShipOrder(Guid shipmentId, Guid orderId, DateOnly date,
        IReadOnlyList<ShippingSelection> lines, CancellationToken ct = default, string? freightProvider = null) =>
        ShipCore(shipmentId, orderId, date, lines, true, ct, freightProvider);

    private Task<Shipment> ShipCore(Guid shipmentId, Guid orderId, DateOnly date,
        IReadOnlyList<ShippingSelection> lines, bool allocate, CancellationToken ct, string? freightProvider)
    {
        return Run(s => ShipInTransaction(s, shipmentId, orderId, date, lines, allocate, ct, freightProvider), ct, shipping: true);
    }

    // WMS dispatch enlists the existing immutable commercial fulfillment result in its transaction.
    internal async Task<Shipment> ShipInTransaction(AccountingSession s, Guid shipmentId, Guid orderId, DateOnly date,
        IReadOnlyList<ShippingSelection> lines, bool allocate, CancellationToken ct, string? freightProvider = null, Guid? workId = null)
    {
        freightProvider = string.IsNullOrWhiteSpace(freightProvider) ? null : freightProvider.Trim();
        if (freightProvider is { Length: > 100 }) throw new ArgumentException("Freight provider must be at most 100 characters.");
        var selected = ShippingLines(lines);
            var verb = allocate ? "AllocateAndShip" : "ShipOrder";
            await RequirePermission(verb, orderId, ct);
            await FenceCommand(s, shipmentId, ct);
            var order = await LockOrder(s, orderId, ct);
            await AuthorizeShipment(order, selected, ct);
            await AuthorizeAllocation(order, selected, "ConsumeAllocation", s, ct);
            if (allocate) await AuthorizeAllocation(order, selected, "AllocateStock", s, ct);
            var request = workId is null
                ? JsonSerializer.Serialize(new { date, Lines = selected.Select(l => new { l.OrderLineId, l.BinId, Quantity = Normalize(l.Quantity) }), FreightProvider = freightProvider })
                : JsonSerializer.Serialize(new { date, Lines = selected.Select(l => new { l.OrderLineId, l.BinId, Quantity = Normalize(l.Quantity) }), FreightProvider = freightProvider, WorkId = workId });
            if (await Previous(s, shipmentId, orderId, verb, request, ct) is not null)
            {
                var grantIds = await s.Warehouses.AllocationEvents.Where(e => e.CommandId == shipmentId)
                    .Select(e => e.GrantId).Distinct().ToListAsync(ct);
                foreach (var grantId in grantIds) await RequirePermission("ConsumeAllocation", grantId, ct);
                return await s.Sales.Shipments.Include(sh => sh.Lines).SingleAsync(sh => sh.Id == shipmentId, ct);
            }
            await FenceCredit(s, order.CustomerId, ct);
            await LockAllocationStock(s, order, selected, ct);
            // Match the read-only preview before provisional grants exist. Item/order locks keep these predicates stable.
            var evaluation = RequireReady(verb, await EvaluateShipment(s, order, selected, date, true, ct, verb, plannedGrant: allocate, workId: workId));
            if (allocate) await GrantInTransaction(s, order, shipmentId, selected, ct);
            var shipment = new Shipment(shipmentId, orderId, date, freightProvider);
            var stock = new StockOperations(dataSource, currentActor, timeProvider, authorizer, eventPublishers);
            var outstanding = await s.Warehouses.OutstandingAllocations().Where(g => g.OrderId == orderId && g.WorkId == workId && (!allocate || g.CommandId == shipmentId))
                .OrderBy(g => g.Id).ToListAsync(ct);
            foreach (var selection in selected.OrderBy(l => order.Lines.Single(ol => ol.Id == l.OrderLineId).ItemId).ThenBy(l => l.BinId))
            {
                var line = order.Lines.Single(l => l.Id == selection.OrderLineId);
                var remaining = selection.Quantity;
                var consumption = new List<AllocationConsumption>();
                foreach (var grant in outstanding.Where(g => g.OrderLineId == line.Id && g.BinId == selection.BinId))
                {
                    if (remaining == 0) break;
                    var quantity = Math.Min(remaining, grant.Outstanding);
                    consumption.Add(new(grant.Id, quantity));
                    remaining -= quantity;
                }
                if (remaining != 0) throw new InvalidOperationException("Allocate the selected bin stock before shipping.");
                var movement = await stock.IssueAllocatedInTransaction(new StockRequest(Guid.NewGuid(), StockMovementKind.Issue,
                    line.ItemId, selection.BinId, null, selection.Quantity, date, $"Shipment {shipmentId}"),
                    shipmentId, orderId, line.Id, consumption, s.Inventory, s.Warehouses, s.Stock, ct, workId);
                var item = await s.Inventory.Items.SingleAsync(i => i.Id == line.ItemId, ct);
                var warehouseId = await s.Warehouses.Bins.Where(b => b.Id == selection.BinId).Select(b => b.WarehouseId).SingleAsync(ct);
                shipment.AddLine(line.Id, line.ItemId, warehouseId, selection.BinId, movement.Id, selection.Quantity, item.Name, movement.StockingUnit);
            }
            s.Sales.Add(shipment);
            await s.Sales.SaveChangesAsync(ct);
            await RecordAllocationCommand(s, order, shipmentId, verb, request, evaluation, ct);
            await Record(s, shipmentId, orderId, verb, request, order.Status, order.Status, evaluation, ct, await Credit(s, order, ct, date));
            return shipment;
    }

    public Task<OperationPreview> ExplainShipment(Guid orderId, DateOnly date, IReadOnlyList<ShippingSelection> lines, CancellationToken ct = default) =>
        ExplainShipping(orderId, date, lines, false, ct);

    public Task<OperationPreview> ExplainAllocateAndShip(Guid orderId, DateOnly date, IReadOnlyList<ShippingSelection> lines, CancellationToken ct = default) =>
        ExplainShipping(orderId, date, lines, true, ct);

    private Task<OperationPreview> ExplainShipping(Guid orderId, DateOnly date, IReadOnlyList<ShippingSelection> lines, bool allocate, CancellationToken ct)
    {
        var selected = ShippingLines(lines);
        return Run(async s =>
        {
            var verb = allocate ? "AllocateAndShip" : "ShipOrder";
            await RequirePermission("ReadOrder", orderId, ct);
            var order = await s.Sales.SalesOrders.Include(o => o.Lines).SingleAsync(o => o.Id == orderId, ct);
            var permitted = await authorizer.IsAllowed(verb, orderId, ct)
                && await authorizer.IsAllowed("ConsumeAllocation", orderId, ct);
            if (allocate) permitted &= await authorizer.IsAllowed("AllocateStock", orderId, ct);
            foreach (var selection in selected)
            {
                await RequirePermission("ReadStock", selection.BinId, ct);
                permitted &= await authorizer.IsAllowed("Issue", selection.BinId, ct);
                permitted &= await authorizer.IsAllowed("ConsumeAllocation", selection.BinId, ct);
                permitted &= await authorizer.IsAllowed("ConsumeAllocation", selection.OrderLineId, ct);
                if (order.Lines.SingleOrDefault(l => l.Id == selection.OrderLineId) is { } line)
                {
                    await RequirePermission("ReadStock", line.ItemId, ct);
                    permitted &= await authorizer.IsAllowed("Issue", line.ItemId, ct);
                    permitted &= await authorizer.IsAllowed("ConsumeAllocation", line.ItemId, ct);
                }
            }
            var binIds = selected.Select(l => l.BinId).ToArray();
            var grants = await s.Warehouses.OutstandingAllocations().Where(g => g.OrderId == orderId && binIds.Contains(g.BinId)).ToListAsync(ct);
            foreach (var grant in grants)
            {
                await RequirePermission("ReadAllocation", grant.Id, ct);
                if (!allocate) permitted &= await authorizer.IsAllowed("ConsumeAllocation", grant.Id, ct);
            }
            foreach (var warehouseId in await s.Warehouses.Bins.Where(b => binIds.Contains(b.Id)).Select(b => b.WarehouseId).Distinct().ToListAsync(ct))
            {
                await RequirePermission("ReadStock", warehouseId, ct);
                permitted &= await authorizer.IsAllowed("ConsumeAllocation", warehouseId, ct);
            }
            if (allocate)
            {
                // Evaluate the same grant predicates, without creating a provisional reservation.
                foreach (var selection in selected)
                {
                    permitted &= await authorizer.IsAllowed("AllocateStock", selection.OrderLineId, ct);
                    permitted &= await authorizer.IsAllowed("AllocateStock", selection.BinId, ct);
                    if (order.Lines.SingleOrDefault(l => l.Id == selection.OrderLineId) is { } line)
                        permitted &= await authorizer.IsAllowed("AllocateStock", line.ItemId, ct);
                }
                foreach (var warehouseId in await s.Warehouses.Bins.Where(b => binIds.Contains(b.Id)).Select(b => b.WarehouseId).Distinct().ToListAsync(ct))
                    permitted &= await authorizer.IsAllowed("AllocateStock", warehouseId, ct);
            }
            return new OperationPreview(orderId, order.Version, timeProvider.GetUtcNow(), verb,
                await EvaluateShipment(s, order, selected, date, permitted, ct, verb, plannedGrant: allocate));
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
                await RequirePermission("ReadStock", line.BinId, ct);
            }
        }
        var ids = order.Lines.Select(l => l.Id).ToArray();
        var schedules = await s.Sales.LineSchedules.AsNoTracking().Where(l => ids.Contains(l.Id)).ToDictionaryAsync(l => l.Id, ct);
        var grants = await s.Warehouses.OutstandingAllocations().Where(g => g.OrderId == orderId).ToListAsync(ct);
        foreach (var grant in grants)
        {
            await RequirePermission("ReadAllocation", grant.Id, ct);
            await RequirePermission("ReadStock", grant.ItemId, ct);
            await RequirePermission("ReadStock", grant.BinId, ct);
            await RequirePermission("ReadStock", grant.WarehouseId, ct);
        }
        var result = order.Lines.OrderBy(l => l.LineNumber).Select(l => new FulfillmentLine(l.Id, l.Quantity,
            shipments.SelectMany(sh => sh.Lines).Where(sl => sl.SalesOrderLineId == l.Id).Sum(sl => sl.Quantity), schedules.GetValueOrDefault(l.Id))
            { Allocated = grants.Where(g => g.OrderLineId == l.Id).Sum(g => g.Outstanding) }).ToArray();
        return new OrderFulfillment(orderId, result.Length > 0 && result.All(l => l.Remaining == 0) ? "FullyShipped"
            : result.Any(l => l.Shipped > 0) ? "PartiallyShipped" : "NotShipped", result, shipments);
    }, ct);
}
