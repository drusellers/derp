using System.Text.Json;
using DERP.Abstractions;
using DERP.Sales;
using DERP.Stock;
using DERP.Warehouse;
using Microsoft.EntityFrameworkCore;

namespace DERP.OrderToCash;

public sealed record AllocationRelease(Guid GrantId, decimal Quantity);

public sealed partial class SalesAccounting
{
    private static async Task FenceCommand(AccountingSession s, Guid commandId, CancellationToken ct)
    {
        if (commandId == Guid.Empty) throw new ArgumentException("A stable caller command UUID is required.");
        await s.Sales.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT pg_advisory_xact_lock(hashtextextended({commandId.ToString()}, 0))", ct);
    }

    private static Task<SalesOrder> LockOrder(AccountingSession s, Guid orderId, CancellationToken ct) =>
        s.Sales.SalesOrders.FromSqlInterpolated($"SELECT * FROM sales.sales_orders WHERE id = {orderId} FOR UPDATE")
            .Include(o => o.Lines).SingleAsync(ct);

    private async Task AuthorizeAllocation(SalesOrder order, ShippingSelection[] selected, string operation,
        AccountingSession s, CancellationToken ct)
    {
        await RequirePermission(operation, order.Id, ct);
        foreach (var selection in selected)
        {
            await RequirePermission(operation, selection.OrderLineId, ct);
            if (order.Lines.SingleOrDefault(l => l.Id == selection.OrderLineId) is { } line)
                await RequirePermission(operation, line.ItemId, ct);
            await RequirePermission(operation, selection.BinId, ct);
        }
        var ids = selected.Select(l => l.BinId).Distinct().ToArray();
        var warehouseIds = await s.Warehouses.Bins.Where(b => ids.Contains(b.Id)).Select(b => b.WarehouseId).Distinct().ToListAsync(ct);
        foreach (var id in warehouseIds) await RequirePermission(operation, id, ct);
    }

    private static async Task LockAllocationStock(AccountingSession s, SalesOrder order, ShippingSelection[] selected, CancellationToken ct)
    {
        await StockAvailability.LockItems(s.Inventory,
            order.Lines.Where(l => selected.Any(x => x.OrderLineId == l.Id)).Select(l => l.ItemId), ct);
        var ids = selected.Select(l => l.BinId).Distinct().ToArray();
        var warehouseIds = await s.Warehouses.Bins.Where(b => ids.Contains(b.Id)).Select(b => b.WarehouseId).Distinct().ToArrayAsync(ct);
        await s.Warehouses.Warehouses.FromSqlInterpolated(
            $"SELECT * FROM warehouse.warehouses WHERE id = ANY({warehouseIds}) ORDER BY id FOR SHARE").LoadAsync(ct);
        await s.Warehouses.Bins.FromSqlInterpolated(
            $"SELECT * FROM warehouse.bins WHERE id = ANY({ids}) ORDER BY id FOR SHARE").LoadAsync(ct);
    }

    private static string AllocationRequest(ShippingSelection[] selected) => JsonSerializer.Serialize(
        selected.Select(l => new { l.OrderLineId, l.BinId, Quantity = Normalize(l.Quantity) }));

    private async Task<DecisionEvaluation> EvaluateAllocation(AccountingSession s, SalesOrder order,
        ShippingSelection[] selected, bool permitted, CancellationToken ct)
    {
        var graph = OperationGraph("AllocateStock");
        if (!permitted) return graph.Evaluate(_ => false);
        var lines = order.Lines.ToDictionary(l => l.Id);
        var valid = selected.Length > 0 && selected.All(l => lines.ContainsKey(l.OrderLineId)
            && l.BinId != Guid.Empty && LineValuesValid(l.Quantity, 0));
        var scheduled = valid;
        var available = valid;
        if (valid)
        {
            var lineIds = selected.Select(l => l.OrderLineId).ToArray();
            var binIds = selected.Select(l => l.BinId).ToArray();
            var schedules = await s.Sales.LineSchedules.Where(l => lineIds.Contains(l.Id)).ToDictionaryAsync(l => l.Id, ct);
            var bins = await s.Warehouses.Bins.Where(b => binIds.Contains(b.Id)).ToDictionaryAsync(b => b.Id, ct);
            var warehouseIds = bins.Values.Select(b => b.WarehouseId).Distinct().ToArray();
            var warehouses = await s.Warehouses.Warehouses.Where(w => warehouseIds.Contains(w.Id)).ToDictionaryAsync(w => w.Id, ct);
            scheduled = selected.All(l => bins.TryGetValue(l.BinId, out var b) && b.IsActive
                && warehouses.TryGetValue(b.WarehouseId, out var w) && w.IsActive
                && schedules.TryGetValue(l.OrderLineId, out var schedule) && schedule.WarehouseId == b.WarehouseId);
            var shipped = await s.Sales.ShipmentLines.Where(l => lineIds.Contains(l.SalesOrderLineId)).ToListAsync(ct);
            var allocated = await s.Warehouses.OutstandingAllocations().Where(a => a.OrderId == order.Id).ToListAsync(ct);
            available = selected.GroupBy(l => l.OrderLineId).All(g => g.Sum(l => l.Quantity)
                <= lines[g.Key].Quantity - shipped.Where(l => l.SalesOrderLineId == g.Key).Sum(l => l.Quantity)
                    - allocated.Where(a => a.OrderLineId == g.Key).Sum(a => a.Outstanding));
            foreach (var group in selected.GroupBy(l => (ItemId: lines[l.OrderLineId].ItemId, l.BinId)))
            {
                var position = await StockAvailability.Read(s.Stock, s.Warehouses, group.Key.ItemId, group.Key.BinId, ct);
                available &= group.Sum(l => l.Quantity) <= position.Unallocated;
            }
        }
        return graph.Evaluate(id => id switch
        {
            "permitted" => permitted, "state" => order.Status == OrderStatus.Accepted,
            "selection" => valid, "schedule" => scheduled, "available" => available,
            _ => throw new InvalidOperationException("Unknown allocation decision.")
        });
    }

    private async Task<DecisionEvaluation> GrantInTransaction(AccountingSession s, SalesOrder order, Guid commandId,
        ShippingSelection[] selected, CancellationToken ct)
    {
        var evaluation = RequireReady("AllocateStock", await EvaluateAllocation(s, order, selected, true, ct));
        foreach (var selection in selected)
        {
            var line = order.Lines.Single(l => l.Id == selection.OrderLineId);
            var bin = await s.Warehouses.Bins.SingleAsync(b => b.Id == selection.BinId, ct);
            var warehouse = await s.Warehouses.Warehouses.SingleAsync(w => w.Id == bin.WarehouseId, ct);
            var item = await s.Inventory.Items.SingleAsync(i => i.Id == line.ItemId, ct);
            var position = await StockAvailability.Read(s.Stock, s.Warehouses, item.Id, bin.Id, ct);
            var evidence = JsonSerializer.Serialize(new
            {
                evaluation.GraphId, evaluation.DefinitionVersion, Evaluation = evaluation,
                order.Number, line.LineNumber, ItemNumber = item.Number, ItemName = item.Name, item.StockingUnit,
                WarehouseCode = warehouse.Code, WarehouseName = warehouse.Name, BinCode = bin.Code, BinName = bin.Name,
                position.OnHand, position.Allocated, selection.Quantity
            });
            s.Warehouses.Add(new AllocationGrant(Guid.NewGuid(), commandId, order.Id, line.Id,
                item.Id, bin.WarehouseId, bin.Id, selection.Quantity, evidence));
        }
        await s.Warehouses.SaveAllocations(ct);
        return evaluation;
    }

    private async Task RecordAllocationCommand(AccountingSession s, SalesOrder order, Guid commandId,
        string operation, string request, DecisionEvaluation evaluation, CancellationToken ct)
    {
        var grants = await s.Warehouses.AllocationGrants.AsNoTracking().Where(g => g.CommandId == commandId).ToListAsync(ct);
        var events = await s.Warehouses.AllocationEvents.AsNoTracking().Where(e => e.CommandId == commandId).ToListAsync(ct);
        s.Warehouses.Add(new AllocationCommand(commandId, order.Id, operation, request, Actor(), evaluation,
            JsonSerializer.Serialize(new { Grants = grants, Events = events })));
        await s.Warehouses.SaveAllocations(ct);
        order.Version = Guid.NewGuid();
        await s.Sales.SaveChangesAsync(ct);
    }

    public Task<IReadOnlyList<AllocationGrant>> AllocateOrderStock(Guid commandId, Guid orderId,
        IReadOnlyList<ShippingSelection> lines, CancellationToken ct = default)
    {
        var selected = ShippingLines(lines);
        var request = AllocationRequest(selected);
        return Run<IReadOnlyList<AllocationGrant>>(async s =>
        {
            await RequirePermission("AllocateStock", orderId, ct);
            await FenceCommand(s, commandId, ct);
            var order = await LockOrder(s, orderId, ct);
            await AuthorizeAllocation(order, selected, "AllocateStock", s, ct);
            if (await Previous(s, commandId, orderId, "AllocateStock", request, ct) is null)
            {
                await LockAllocationStock(s, order, selected, ct);
                var evaluation = await GrantInTransaction(s, order, commandId, selected, ct);
                await RecordAllocationCommand(s, order, commandId, "AllocateStock", request, evaluation, ct);
                await Record(s, commandId, orderId, "AllocateStock", request, order.Status, order.Status, evaluation, ct);
            }
            return await s.Warehouses.AllocationGrants.AsNoTracking().Where(g => g.CommandId == commandId).OrderBy(g => g.OrderLineId).ThenBy(g => g.BinId).ToListAsync(ct);
        }, ct, shipping: true);
    }

    public Task<OperationPreview> ExplainAllocation(Guid orderId, IReadOnlyList<ShippingSelection> lines, CancellationToken ct = default)
    {
        var selected = ShippingLines(lines);
        return Run(async s =>
        {
            await RequirePermission("ReadOrder", orderId, ct);
            var order = await s.Sales.SalesOrders.Include(o => o.Lines).SingleAsync(o => o.Id == orderId, ct);
            // Readers must be authorized for all bin stock contributing to the preview, independently of execution.
            foreach (var selection in selected)
            {
                await RequirePermission("ReadStock", selection.BinId, ct);
                if (order.Lines.SingleOrDefault(l => l.Id == selection.OrderLineId) is { } line)
                    await RequirePermission("ReadStock", line.ItemId, ct);
            }
            var permitted = await authorizer.IsAllowed("AllocateStock", orderId, ct);
            foreach (var selection in selected)
            {
                permitted &= await authorizer.IsAllowed("AllocateStock", selection.OrderLineId, ct);
                permitted &= await authorizer.IsAllowed("AllocateStock", selection.BinId, ct);
                if (order.Lines.SingleOrDefault(l => l.Id == selection.OrderLineId) is { } line)
                    permitted &= await authorizer.IsAllowed("AllocateStock", line.ItemId, ct);
            }
            var binIds = selected.Select(l => l.BinId).ToArray();
            foreach (var warehouseId in await s.Warehouses.Bins.Where(b => binIds.Contains(b.Id)).Select(b => b.WarehouseId).Distinct().ToListAsync(ct))
                permitted &= await authorizer.IsAllowed("AllocateStock", warehouseId, ct);
            return new OperationPreview(orderId, order.Version, timeProvider.GetUtcNow(), "AllocateStock",
                await EvaluateAllocation(s, order, selected, permitted, ct));
        }, ct);
    }

    public Task<OrderOperation> ReleaseOrderStock(Guid commandId, Guid orderId, IReadOnlyList<AllocationRelease> releases,
        string reason, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(releases);
        var selected = releases.OrderBy(r => r.GrantId).ToArray();
        if (selected.Length == 0 || selected.Select(r => r.GrantId).Distinct().Count() != selected.Length)
            throw new ArgumentException("Select each grant once.");
        foreach (var release in selected) AllocationPolicy.RequireQuantity(release.Quantity);
        var request = JsonSerializer.Serialize(new { reason = Reason(reason), Releases = selected.Select(r => new { r.GrantId, Quantity = Normalize(r.Quantity) }) });
        return Run(async s =>
        {
            const string operation = "ReleaseAllocation";
            await RequirePermission(operation, orderId, ct);
            await FenceCommand(s, commandId, ct);
            var order = await LockOrder(s, orderId, ct);
            var ids = selected.Select(r => r.GrantId).ToArray();
            var grants = await s.Warehouses.AllocationGrants.Where(g => ids.Contains(g.Id) && g.OrderId == orderId).ToListAsync(ct);
            foreach (var grant in grants)
            {
                await RequirePermission(operation, grant.Id, ct); await RequirePermission(operation, grant.ItemId, ct);
                await RequirePermission(operation, grant.BinId, ct); await RequirePermission(operation, grant.WarehouseId, ct);
            }
            if (await Previous(s, commandId, orderId, operation, request, ct) is { } prior) return prior;
            await StockAvailability.LockItems(s.Inventory, grants.Select(g => g.ItemId), ct);
            var outstanding = await s.Warehouses.OutstandingAllocations().Where(a => ids.Contains(a.Id)).ToDictionaryAsync(a => a.Id, ct);
            if (grants.Any(g => g.WorkId is not null))
                throw new InvalidOperationException("Cancel or short the warehouse work before releasing its allocations.");
            var evaluation = Decide(operation, ("grants", grants.Count == selected.Length),
                ("quantity", selected.All(r => r.Quantity <= outstanding.GetValueOrDefault(r.GrantId)?.Outstanding)));
            foreach (var release in selected)
                s.Warehouses.Add(new AllocationEvent(commandId, release.GrantId, AllocationEventKind.Released, release.Quantity,
                    JsonSerializer.Serialize(new { reason, Before = outstanding[release.GrantId].Outstanding })));
            await s.Warehouses.SaveAllocations(ct);
            await RecordAllocationCommand(s, order, commandId, operation, request, evaluation, ct);
            return await Record(s, commandId, orderId, operation, request, order.Status, order.Status, evaluation, ct);
        }, ct, shipping: true);
    }

    public Task<IReadOnlyList<OutstandingAllocation>> OrderAllocations(Guid orderId, CancellationToken ct = default) =>
        Run<IReadOnlyList<OutstandingAllocation>>(async s =>
        {
            await RequirePermission("ReadOrder", orderId, ct);
            var grants = await s.Warehouses.OutstandingAllocations().Where(a => a.OrderId == orderId).OrderBy(a => a.Id).ToListAsync(ct);
            foreach (var grant in grants)
            {
                await RequirePermission("ReadAllocation", grant.Id, ct);
                await RequirePermission("ReadStock", grant.ItemId, ct);
                await RequirePermission("ReadStock", grant.BinId, ct);
                await RequirePermission("ReadStock", grant.WarehouseId, ct);
            }
            return grants;
        }, ct);
}
