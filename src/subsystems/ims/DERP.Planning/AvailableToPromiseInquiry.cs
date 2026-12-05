using System.Data;
using DERP.Abstractions;
using Npgsql;

namespace DERP.Planning;

public sealed record PromiseReceipt(DateOnly? ExpectedDate, decimal Quantity, bool Usable);
public sealed record PromiseDate(DateOnly Date, decimal Quantity);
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

/// <summary>One authorized repeatable-read snapshot for the sales item picker, with set-based reads.</summary>
public sealed class AvailableToPromiseInquiry(NpgsqlDataSource source, TimeProvider clock, IOperationAuthorizer authorizer)
{
    public async Task<IReadOnlyDictionary<Guid, ItemPromise>> Read(IReadOnlyList<Guid> itemIds, CancellationToken ct = default)
    {
        var ids = itemIds.Distinct().ToArray();
        if (ids.Contains(Guid.Empty)) throw new ArgumentException("Use valid item UUIDs.");
        if (ids.Length == 0) return new Dictionary<Guid, ItemPromise>();
        async Task Require(string operation, Guid id)
        {
            if (!await authorizer.IsAllowed(operation, id, ct))
                throw new UnauthorizedAccessException("Availability access denied; no partial result is returned.");
        }
        foreach (var id in ids) { await Require("ReadPlanning", id); await Require("ReadStock", id); }
        await using var connection = await source.OpenConnectionAsync(ct);
        await using var tx = await connection.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        await using (var cmd = new NpgsqlCommand("SET TRANSACTION READ ONLY", connection, tx)) await cmd.ExecuteNonQueryAsync(ct);
        var today = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
        var active = new Dictionary<Guid, bool>();
        await using (var cmd = new NpgsqlCommand("SELECT id,is_active FROM warehouse.warehouses", connection, tx))
        await using (var r = await cmd.ExecuteReaderAsync(ct))
            while (await r.ReadAsync(ct)) active.Add(r.GetGuid(0), r.GetBoolean(1));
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
                await Require("ReadPlanning", r.GetGuid(1)); await Require("ReadStock", r.GetGuid(1));
                balances.Add((r.GetGuid(0), r.GetGuid(1)), r.GetDecimal(2));
            }
        }
        var lines = new List<(Guid Item, Guid? WarehouseFacility, DateOnly? Date, decimal Quantity, bool Demand)>();
        await using (var cmd = new NpgsqlCommand($"""
            WITH {PlanningFactReader.Lines}
            SELECT item_id,order_id,warehouse_id,due_date,quantity,true FROM demand WHERE item_id=ANY(@items) AND quantity>0
            UNION ALL
            SELECT item_id,order_id,warehouse_id,due_date,quantity,false FROM incoming WHERE item_id=ANY(@items) AND quantity>0
            """, connection, tx))
        {
            cmd.Parameters.AddWithValue("items", ids);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
            {
                var demand = r.GetBoolean(5);
                await Require(demand ? "ReadOrder" : "ReadPurchaseOrder", r.GetGuid(1));
                if (!r.IsDBNull(2)) { await Require("ReadPlanning", r.GetGuid(2)); await Require("ReadStock", r.GetGuid(2)); }
                lines.Add((r.GetGuid(0), r.IsDBNull(2) ? null : r.GetGuid(2),
                    r.IsDBNull(3) ? null : r.GetFieldValue<DateOnly>(3), r.GetDecimal(4), demand));
            }
        }
        var result = new Dictionary<Guid, ItemPromise>();
        foreach (var id in ids)
        {
            var demand = lines.Where(l => l.Item == id && l.Demand).ToArray();
            var incoming = lines.Where(l => l.Item == id && !l.Demand).ToArray();
            bool Usable(Guid? warehouse, DateOnly? date) => warehouse is { } loc && active.GetValueOrDefault(loc) && date >= today;
            var receipts = incoming.GroupBy(l => (l.Date, Usable: Usable(l.WarehouseFacility, l.Date)))
                .Select(g => new PromiseReceipt(g.Key.Date, g.Sum(l => l.Quantity), g.Key.Usable))
                .OrderBy(r => r.ExpectedDate).ToArray();
            var warehouses = active.Where(l => l.Value).Select(l => (l.Key, balances.GetValueOrDefault((id, l.Key)),
                demand.Where(d => d.WarehouseFacility == l.Key).Sum(d => d.Quantity))).ToArray();
            // Missing demand destinations cannot safely be allocated to a warehouse: withhold ATP.
            var complete = demand.All(d => d.WarehouseFacility is not null);
            var dated = incoming.Where(l => Usable(l.WarehouseFacility, l.Date))
                .Select(l => (l.WarehouseFacility!.Value, l.Date!.Value, l.Quantity)).ToArray();
            var curve = complete ? AvailableToPromisePolicy.Calculate(today, warehouses, dated) : [];
            // Expected receipts, including today's, are not physically available now.
            var now = complete ? warehouses.Sum(l => Math.Max(0, l.Item2 - l.Item3)) : (decimal?)null;
            result.Add(id, new(id, balances.Where(b => b.Key.Item == id).Sum(b => b.Value),
                demand.Sum(l => l.Quantity), incoming.Sum(l => l.Quantity), now, receipts, curve));
        }
        await tx.CommitAsync(ct);
        return result;
    }
}
