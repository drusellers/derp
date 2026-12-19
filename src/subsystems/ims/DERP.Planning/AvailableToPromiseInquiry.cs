using System.Data;
using DERP.Abstractions;
using DERP.Abstractions.Runtime;
using DERP.ModuleDeclarations;
using Npgsql;

namespace DERP.Planning;

public sealed record WarehouseAvailability(Guid WarehouseId, string Code, string Name, decimal OnHand, decimal Committed, decimal? AvailableNow);
public sealed record ItemAvailability(decimal OnHand, decimal Committed, decimal? AvailableNow, decimal UnassignedDemand,
    IReadOnlyList<WarehouseAvailability> Warehouses);

public sealed record PromiseReceipt(DateOnly? ExpectedDate, decimal Quantity, bool Usable);
public sealed record PromiseDate(DateOnly Date, decimal Quantity);
public sealed record DraftPromiseLine(int LineNumber, Guid ItemId, decimal Quantity);
public sealed record DraftLinePromise(DateOnly Date, int? SupplierLeadTimeDays);
public sealed record ItemPromise(Guid ItemId, decimal OnHand, decimal Demand, decimal OnOrder,
    decimal? AvailableNow, IReadOnlyList<PromiseReceipt> Receipts, IReadOnlyList<PromiseDate> Dates);

/// <summary>
/// Conservative ATP: protect all outstanding accepted demand before offering stock to a new order.
/// Net each active warehouse independently; never assume a transfer. No reservations are created.
/// </summary>
public static class AvailableToPromisePolicy
{
    public static IReadOnlyList<PromiseDate> Calculate(DateOnly today,
        IReadOnlyList<(Guid WarehouseId, decimal OnHand, decimal Demand)> warehouses,
        IReadOnlyList<(Guid WarehouseId, DateOnly Date, decimal Quantity)> incoming)
    {
        if (today == default || warehouses.Any(l => l.WarehouseId == Guid.Empty || l.OnHand < 0 || l.Demand < 0)
            || warehouses.Select(l => l.WarehouseId).Distinct().Count() != warehouses.Count
            || incoming.Any(r => r.Quantity < 0 || r.Date < today || !warehouses.Any(l => l.WarehouseId == r.WarehouseId)))
            throw new ArgumentException("Use nonnegative quantities, unique active warehouses and eligible receipt dates.");
        var dates = incoming.Select(r => r.Date).Append(today).Distinct().Order().ToArray();
        return dates.Select(date => new PromiseDate(date, warehouses.Sum(l => Math.Max(0,
            l.OnHand - l.Demand + incoming.Where(r => r.WarehouseId == l.WarehouseId && r.Date <= date).Sum(r => r.Quantity)))))
            .ToArray();
    }
}

/// <summary>Authorized repeatable-read snapshots for sales availability and draft line estimates.</summary>
public sealed class AvailableToPromiseInquiry(NpgsqlDataSource source, TimeProvider clock, IOperationAuthorizer authorizer)
{
    public async Task<IReadOnlyDictionary<Guid, ItemPromise>> Read(IReadOnlyList<Guid> itemIds, CancellationToken ct = default) =>
        (await ReadSnapshot(itemIds, null, ct)).Items;

    /// <summary>Estimate when each full draft line can be supplied. Neither reserves nor schedules stock.</summary>
    public async Task<IReadOnlyDictionary<int, DraftLinePromise>> EstimateDraftLines(
        IReadOnlyList<DraftPromiseLine> lines, CancellationToken ct = default)
    {
        using var execution = OperationExecution.BeginOperation(PlanningModule.QualifiedKey, PlanningPublicSurface.EstimateDraftLines);
        if (lines.Any(l => l.LineNumber <= 0 || l.Quantity <= 0)
            || lines.Select(l => l.LineNumber).Distinct().Count() != lines.Count)
            throw new ArgumentException("Use unique line numbers and positive quantities.");
        var required = lines.GroupBy(l => l.ItemId).ToDictionary(g => g.Key, g => g.Sum(l => l.Quantity));
        var (today, items, leadTimes) = await ReadSnapshot(required.Keys.ToArray(), required, ct);
        var remaining = items.ToDictionary(p => p.Key, p => p.Value.AvailableNow);
        var estimates = new Dictionary<int, DraftLinePromise>();
        foreach (var line in lines.OrderBy(l => l.LineNumber))
        {
            if (remaining[line.ItemId] is not { } available) continue;
            remaining[line.ItemId] = Math.Max(0, available - line.Quantity);
            if (available >= line.Quantity)
                estimates.Add(line.LineNumber, new(today, null));
            else if (leadTimes.TryGetValue(line.ItemId, out var days))
                estimates.Add(line.LineNumber, new(today.AddDays(days), days));
        }
        return estimates;
    }

    public async Task<ItemAvailability> ReadCurrent(Guid itemId, CancellationToken ct = default)
    {
        using var execution = OperationExecution.BeginOperation(PlanningModule.QualifiedKey, PlanningPublicSurface.ReadCurrentAvailability);
        if (itemId == Guid.Empty) throw new ArgumentException("An item is required.", nameof(itemId));
        await Require("ReadItem", itemId, ct);
        await RequireStock(itemId, ct);
        await using var connection = await source.OpenConnectionAsync(ct);
        await using var tx = await connection.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        await SetReadOnly(connection, tx, ct);
        var (locations, balances, lines) = await ReadFacts(connection, tx, [itemId], includeReceipts: false, ct);
        var demand = lines.ToArray();
        var unassigned = demand.Where(l => l.WarehouseFacility is null).Sum(l => l.Quantity);
        var rows = new List<WarehouseAvailability>();
        foreach (var (id, onHand, committed) in ActiveStock(itemId, locations, balances, demand))
        {
            await RequireStock(id, ct);
            await Require("ReadWarehouse", id, ct);
            var location = locations[id];
            rows.Add(new(id, location.Code, location.Name, onHand, committed, unassigned == 0 ? Available(onHand, committed) : null));
        }
        await tx.CommitAsync(ct);
        return new(rows.Sum(r => r.OnHand), rows.Sum(r => r.Committed),
            unassigned == 0 ? rows.Sum(r => r.AvailableNow!.Value) : null, unassigned,
            rows.OrderBy(r => r.Code, StringComparer.Ordinal).ThenBy(r => r.WarehouseId).ToArray());
    }

    private sealed record Warehouse(string Code, string Name, bool Active);
    private sealed record CommercialLine(Guid Item, Guid? WarehouseFacility, DateOnly? Date, decimal Quantity, bool Demand);

    private static decimal Available(decimal onHand, decimal demand) => Math.Max(0, onHand - demand);

    private static (Guid Id, decimal OnHand, decimal Demand)[] ActiveStock(Guid item,
        Dictionary<Guid, Warehouse> locations, Dictionary<(Guid Item, Guid WarehouseFacility), decimal> balances,
        CommercialLine[] demand)
    {
        var byWarehouse = demand.Where(l => l.WarehouseFacility.HasValue)
            .GroupBy(l => l.WarehouseFacility!.Value).ToDictionary(g => g.Key, g => g.Sum(l => l.Quantity));
        return locations.Where(l => l.Value.Active).Select(l => (l.Key, balances.GetValueOrDefault((item, l.Key)),
            byWarehouse.GetValueOrDefault(l.Key))).ToArray();
    }

    private async Task Require(string operation, Guid id, CancellationToken ct)
    {
        if (!await authorizer.IsAllowed(operation, id, ct))
            throw new UnauthorizedAccessException("Availability access denied; no partial result is returned.");
    }

    private async Task RequireStock(Guid id, CancellationToken ct)
    {
        await Require("ReadPlanning", id, ct);
        await Require("ReadStock", id, ct);
    }

    private static async Task SetReadOnly(NpgsqlConnection connection, NpgsqlTransaction tx, CancellationToken ct)
    {
        await using var cmd = new NpgsqlCommand("SET TRANSACTION READ ONLY", connection, tx);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    private async Task<(Dictionary<Guid, Warehouse> Locations, Dictionary<(Guid Item, Guid WarehouseFacility), decimal> Balances,
        List<CommercialLine> Lines)> ReadFacts(NpgsqlConnection connection, NpgsqlTransaction tx, Guid[] ids,
        bool includeReceipts, CancellationToken ct)
    {
        var locations = new Dictionary<Guid, Warehouse>();
        await using (var cmd = new NpgsqlCommand("SELECT id,warehouse_code,name,is_active FROM warehouse.warehouses", connection, tx))
        await using (var r = await cmd.ExecuteReaderAsync(ct))
            while (await r.ReadAsync(ct)) locations.Add(r.GetGuid(0), new(r.GetString(1), r.GetString(2), r.GetBoolean(3)));
        var balances = new Dictionary<(Guid Item, Guid WarehouseFacility), decimal>();
        await using (var cmd = new NpgsqlCommand("""
            WITH deltas AS (
              SELECT m.item_id,b.warehouse_id,-m.quantity quantity FROM stock.movements m JOIN warehouse.bins b ON b.id=m.source_bin_id
                WHERE item_id=ANY(@items) AND source_bin_id IS NOT NULL
              UNION ALL SELECT m.item_id,b.warehouse_id,m.quantity FROM stock.movements m JOIN warehouse.bins b ON b.id=m.destination_bin_id
                WHERE item_id=ANY(@items) AND destination_bin_id IS NOT NULL)
            SELECT item_id,warehouse_id,sum(quantity) FROM deltas GROUP BY item_id,warehouse_id
            """, connection, tx))
        {
            cmd.Parameters.AddWithValue("items", ids);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
            {
                await RequireStock(r.GetGuid(1), ct);
                balances.Add((r.GetGuid(0), r.GetGuid(1)), r.GetDecimal(2));
            }
        }
        var lines = new List<CommercialLine>();
        var commercialFacts = includeReceipts ? PlanningFactReader.Lines : PlanningFactReader.DemandLines;
        var receipts = includeReceipts ? "UNION ALL SELECT item_id,order_id,warehouse_id,due_date,quantity,false FROM incoming WHERE item_id=ANY(@items) AND quantity>0" : "";
        await using (var cmd = new NpgsqlCommand($"""
            WITH {commercialFacts}
            SELECT item_id,order_id,warehouse_id,due_date,quantity,true FROM demand WHERE item_id=ANY(@items) AND quantity>0
            {receipts}
            """, connection, tx))
        {
            cmd.Parameters.AddWithValue("items", ids);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
            {
                var demand = r.GetBoolean(5);
                await Require(demand ? "ReadOrder" : "ReadPurchaseOrder", r.GetGuid(1), ct);
                if (!r.IsDBNull(2)) await RequireStock(r.GetGuid(2), ct);
                lines.Add(new(r.GetGuid(0), r.IsDBNull(2) ? null : r.GetGuid(2),
                    r.IsDBNull(3) ? null : r.GetFieldValue<DateOnly>(3), r.GetDecimal(4), demand));
            }
        }
        return (locations, balances, lines);
    }

    private async Task<(DateOnly Today, Dictionary<Guid, ItemPromise> Items, Dictionary<Guid, int> LeadTimes)> ReadSnapshot(
        IReadOnlyList<Guid> itemIds, IReadOnlyDictionary<Guid, decimal>? required, CancellationToken ct)
    {
        var ids = itemIds.Distinct().ToArray();
        if (ids.Contains(Guid.Empty)) throw new ArgumentException("Use valid item UUIDs.");
        var today = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
        if (ids.Length == 0) return (today, [], []);
        foreach (var id in ids) await RequireStock(id, ct);
        await using var connection = await source.OpenConnectionAsync(ct);
        await using var tx = await connection.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        await SetReadOnly(connection, tx, ct);
        var (locations, balances, lines) = await ReadFacts(connection, tx, ids, includeReceipts: required is null, ct);
        var result = new Dictionary<Guid, ItemPromise>();
        foreach (var id in ids)
        {
            var demand = lines.Where(l => l.Item == id && l.Demand).ToArray();
            var incoming = lines.Where(l => l.Item == id && !l.Demand).ToArray();
            bool Usable(Guid? warehouse, DateOnly? date) => warehouse is { } loc && locations.GetValueOrDefault(loc)?.Active == true && date >= today;
            var receipts = incoming.GroupBy(l => (l.Date, Usable: Usable(l.WarehouseFacility, l.Date)))
                .Select(g => new PromiseReceipt(g.Key.Date, g.Sum(l => l.Quantity), g.Key.Usable))
                .OrderBy(r => r.ExpectedDate).ToArray();
            var warehouses = ActiveStock(id, locations, balances, demand);
            // Missing demand destinations cannot safely be allocated to a warehouse: withhold ATP.
            var complete = demand.All(d => d.WarehouseFacility is not null);
            var dated = incoming.Where(l => Usable(l.WarehouseFacility, l.Date))
                .Select(l => (l.WarehouseFacility!.Value, l.Date!.Value, l.Quantity)).ToArray();
            var curve = complete ? AvailableToPromisePolicy.Calculate(today, warehouses, dated) : [];
            // Expected receipts, including today's, are not physically available now.
            var now = complete ? warehouses.Sum(l => Available(l.OnHand, l.Demand)) : (decimal?)null;
            result.Add(id, new(id, balances.Where(b => b.Key.Item == id).Sum(b => b.Value),
                demand.Sum(l => l.Quantity), incoming.Sum(l => l.Quantity), now, receipts, curve));
        }
        var leadTimes = new Dictionary<Guid, int>();
        if (required is not null)
        {
            var shortages = new List<Guid>();
            foreach (var (id, quantity) in required)
                if (result[id].AvailableNow is { } available && available < quantity
                    && await authorizer.IsAllowed("ReadSupplierItems", id, ct))
                    shortages.Add(id);

            if (shortages.Count > 0)
            {
                await using var cmd = new NpgsqlCommand("""
                    SELECT DISTINCT ON (s.item_id) s.item_id,s.vendor_id,s.lead_time_days
                    FROM purchasing.supplier_items s JOIN vendors.vendors v ON v.id=s.vendor_id
                    WHERE s.item_id=ANY(@items) AND v.is_active
                    ORDER BY s.item_id,s.is_preferred DESC,s.lead_time_days,s.vendor_id
                    """, connection, tx);
                cmd.Parameters.AddWithValue("items", shortages.ToArray());
                await using var r = await cmd.ExecuteReaderAsync(ct);
                while (await r.ReadAsync(ct))
                    if (await authorizer.IsAllowed("ReadVendor", r.GetGuid(1), ct))
                        leadTimes.Add(r.GetGuid(0), r.GetInt32(2));
            }
        }
        await tx.CommitAsync(ct);
        return (today, result, leadTimes);
    }
}
