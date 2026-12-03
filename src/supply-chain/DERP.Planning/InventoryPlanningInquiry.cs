using System.Data;
using DERP.Abstractions;
using Npgsql;

namespace DERP.Planning;

public sealed record InventoryPlanningRequest(Guid? ItemId, Guid? WarehouseId, DateOnly PlanningDate,
    bool ExceptionsOnly = false, bool ShowAll = false, int Limit = 50, int Offset = 0, int UnassignedOffset = 0);
public sealed record InventoryPlanningRow(Guid ItemId, string ItemNumber, string ItemName, string StockingUnit,
    Guid WarehouseId, string WarehouseCode, string WarehouseName, bool WarehouseActive, decimal OnHand,
    decimal Demand, decimal Incoming, decimal PhysicalShortage, decimal DraftIntent, decimal BuyingNeed,
    DateOnly? EarliestShortageDate, bool IsComplete, IReadOnlyList<PlanningIssue> Issues, IReadOnlyList<ProposalException> Exceptions)
{
    public bool CanRefresh => IsComplete && WarehouseActive;
    public bool HasException => PhysicalShortage > 0 || !IsComplete || Exceptions.Count > 0 || (!WarehouseActive && (Demand > 0 || Incoming > 0 || DraftIntent > 0));
}
public sealed record UnassignedPlanningIssue(Guid ItemId, string ItemNumber, string ItemName, string StockingUnit,
    UnassignedPlanningKind Kind, Guid OrderId, string OrderNumber, Guid LineId, decimal Quantity);
public sealed record InventoryPlanningResult(DateOnly PlanningDate, DateTimeOffset EvaluatedAt, long Count,
    IReadOnlyList<InventoryPlanningRow> Rows, long UnassignedCount, IReadOnlyList<UnassignedPlanningIssue> Unassigned,
    int Limit, int Offset, int UnassignedOffset);

/// <summary>Current read-only snapshot; every matching fact is authorized, including off-page rows.</summary>
public sealed class InventoryPlanningInquiry(NpgsqlDataSource source, TimeProvider clock, IOperationAuthorizer authorizer)
{
    public async Task<InventoryPlanningResult> Read(InventoryPlanningRequest request, CancellationToken ct = default)
    {
        if (request.PlanningDate == default || request.ItemId == Guid.Empty || request.WarehouseId == Guid.Empty
            || request.Limit is < 1 or > 100 || request.Offset is < 0 or > 10000 || request.UnassignedOffset is < 0 or > 10000)
            throw new ArgumentException("Use valid optional UUIDs, a planning date, limit 1–100 and offsets 0–10000.");
        foreach (var id in new[] { request.ItemId, request.WarehouseId }.OfType<Guid>())
            if (!await authorizer.IsAllowed("ReadPlanning", id, ct) || !await authorizer.IsAllowed("ReadStock", id, ct))
                throw new UnauthorizedAccessException("Planning access denied; no partial inquiry is returned.");
        if (request.ItemId is { } itemId && !await authorizer.IsAllowed("ReadSupplierItems", itemId, ct))
            throw new UnauthorizedAccessException("Planning access denied; no partial inquiry is returned.");
        await using var connection = await source.OpenConnectionAsync(ct);
        await using var tx = await connection.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        await using (var readOnly = new NpgsqlCommand("SET TRANSACTION READ ONLY", connection, tx)) await readOnly.ExecuteNonQueryAsync(ct);
        var evaluated = clock.GetUtcNow();
        var reader = new PlanningFactReader(connection, tx, authorizer);
        // Explicit filters must exist even when there are no relevant pairs.
        foreach (var (id, table) in new[] { (request.ItemId, "inventory.items"), (request.WarehouseId, "warehouse.warehouses") })
            if (id is { } value)
            {
                await reader.Require("ReadPlanning", value, ct); await reader.Require("ReadStock", value, ct);
                await using var exists = new NpgsqlCommand($"SELECT EXISTS(SELECT 1 FROM {table} WHERE id=@id)", connection, tx);
                exists.Parameters.AddWithValue("id", value);
                if (!(bool)(await exists.ExecuteScalarAsync(ct))!) throw new KeyNotFoundException("Item or warehouse was not found.");
            }
        NpgsqlCommand Command(string sql)
        {
            var cmd = new NpgsqlCommand(sql, connection, tx);
            cmd.Parameters.AddWithValue("item", request.ItemId ?? Guid.Empty);
            cmd.Parameters.AddWithValue("warehouse", request.WarehouseId ?? Guid.Empty);
            return cmd;
        }
        var comparer = Comparer<InventoryPlanningRow>.Create((a,b) =>
        {
            int c;
            if (request.ExceptionsOnly)
            {
                c = a.IsComplete.CompareTo(b.IsComplete); if (c != 0) return c;
                c = (a.EarliestShortageDate ?? DateOnly.MaxValue).CompareTo(b.EarliestShortageDate ?? DateOnly.MaxValue); if (c != 0) return c;
            }
            c = StringComparer.Ordinal.Compare(a.ItemNumber,b.ItemNumber); if (c != 0) return c;
            c = StringComparer.Ordinal.Compare(a.WarehouseCode,b.WarehouseCode); if (c != 0) return c;
            c = a.ItemId.CompareTo(b.ItemId); return c != 0 ? c : a.WarehouseId.CompareTo(b.WarehouseId);
        });
        // Keep only the requested prefix, never the entire company's result/evidence in memory.
        var top = new SortedSet<InventoryPlanningRow>(comparer);
        long count = 0;
        Guid afterItem = Guid.Empty, afterWarehouse = Guid.Empty;
        while (true)
        {
            var scopes = new List<PlanningScope>();
            await using (var cmd = Command($"""
                WITH {PlanningFactReader.Lines}, deltas AS (
                  SELECT m.item_id,b.warehouse_id,-m.quantity quantity FROM stock.movements m JOIN warehouse.bins b ON b.id=m.source_bin_id
                    WHERE (@item='00000000-0000-0000-0000-000000000000'::uuid OR item_id=@item) AND source_bin_id IS NOT NULL
                  UNION ALL SELECT m.item_id,b.warehouse_id,m.quantity FROM stock.movements m JOIN warehouse.bins b ON b.id=m.destination_bin_id
                    WHERE (@item='00000000-0000-0000-0000-000000000000'::uuid OR item_id=@item) AND destination_bin_id IS NOT NULL),
                pairs AS (
                  SELECT item_id,warehouse_id FROM deltas GROUP BY item_id,warehouse_id HAVING sum(quantity)<>0
                  UNION SELECT item_id,warehouse_id FROM demand WHERE quantity>0 AND warehouse_id IS NOT NULL
                  UNION SELECT item_id,warehouse_id FROM incoming WHERE quantity>0 AND warehouse_id IS NOT NULL
                  UNION SELECT item_id,warehouse_id FROM intent WHERE warehouse_id IS NOT NULL
                  UNION SELECT item_id,origin FROM intent
                  {(request.ShowAll ? "UNION SELECT i.id,l.id FROM inventory.items i CROSS JOIN warehouse.warehouses l" : request.ItemId.HasValue && request.WarehouseId.HasValue ? "UNION SELECT @item,@warehouse" : "")})
                SELECT item_id,warehouse_id FROM pairs
                WHERE (@item='00000000-0000-0000-0000-000000000000'::uuid OR item_id=@item)
                  AND (@warehouse='00000000-0000-0000-0000-000000000000'::uuid OR warehouse_id=@warehouse)
                  AND (item_id,warehouse_id)>(@afterItem,@afterWarehouse)
                ORDER BY item_id,warehouse_id LIMIT 50
                """))
            {
                cmd.Parameters.AddWithValue("afterItem", afterItem); cmd.Parameters.AddWithValue("afterWarehouse", afterWarehouse);
                await using var r = await cmd.ExecuteReaderAsync(ct);
                while (await r.ReadAsync(ct)) scopes.Add(new(r.GetGuid(0),r.GetGuid(1)));
            }
            if (scopes.Count == 0) break;
            var facts = await reader.Read(scopes, request.PlanningDate, evaluated, false, ct);
            foreach (var (scope, f) in facts)
            {
                var p = f.Snapshot; var plan = f.Plan;
                var row = new InventoryPlanningRow(scope.ItemId, f.ItemNumber, f.ItemName, p.StockingUnit,
                    scope.WarehouseId, f.WarehouseCode, f.WarehouseName, f.WarehouseActive, p.OnHand,
                    p.Calculation.Demand.Sum(d => d.Demand.Quantity), p.Supply.Where(s => s.Kind == PlanningSupplyKind.PurchaseOrderLine).Sum(s => s.Quantity),
                    p.Calculation.TotalShortage, plan.Calculation.UnusedSupply.Where(s => s.Supply.Kind == PlanningSupplyKind.DraftPurchaseIntent).Sum(s => s.Supply.Quantity),
                    plan.Calculation.TotalShortage, p.Calculation.Demand.Where(d => d.Shortage > 0).Select(d => (DateOnly?)d.EffectiveNeedDate).Min(),
                    plan.Snapshot.IsComplete, plan.Snapshot.Issues, plan.Exceptions);
                if (request.ExceptionsOnly && !row.HasException) continue;
                count++; top.Add(row);
                if (top.Count > request.Offset + request.Limit) top.Remove(top.Max!);
            }
            afterItem = scopes[^1].ItemId; afterWarehouse = scopes[^1].WarehouseId;
        }
        // WarehouseFacility is intentionally not a predicate: these lines have no known destination.
        // They may affect any warehouse and are never counted as allocated warehouse quantities.
        var unassigned = new List<UnassignedPlanningIssue>(); long unassignedCount = 0;
        await using (var cmd = Command($"""
            WITH {PlanningFactReader.Lines}, missing AS (
              SELECT item_id,order_id,order_number,line_id,quantity,'Demand' kind FROM demand WHERE quantity>0 AND warehouse_id IS NULL
              UNION ALL SELECT item_id,order_id,order_number,line_id,quantity,'Supply' FROM incoming WHERE quantity>0 AND warehouse_id IS NULL)
            SELECT i.id,i.item_number,i.name,i.stocking_unit,m.kind,m.order_id,m.order_number,m.line_id,m.quantity
            FROM missing m JOIN inventory.items i ON i.id=m.item_id
            WHERE (@item='00000000-0000-0000-0000-000000000000'::uuid OR i.id=@item)
            ORDER BY i.item_number,m.kind,m.order_number,m.line_id
            """))
        await using (var r = await cmd.ExecuteReaderAsync(ct))
            while (await r.ReadAsync(ct))
            {
                var kind = Enum.Parse<UnassignedPlanningKind>(r.GetString(4));
                await reader.Require("ReadPlanning",r.GetGuid(0),ct); await reader.Require("ReadStock",r.GetGuid(0),ct);
                await reader.Require("ReadSupplierItems",r.GetGuid(0),ct);
                await reader.Require(kind == UnassignedPlanningKind.Demand ? "ReadOrder" : "ReadPurchaseOrder",r.GetGuid(5),ct);
                if (unassignedCount >= request.UnassignedOffset && unassigned.Count < request.Limit)
                    unassigned.Add(new(r.GetGuid(0),r.GetString(1),r.GetString(2),r.GetString(3),kind,r.GetGuid(5),r.GetString(6),r.GetGuid(7),r.GetDecimal(8)));
                unassignedCount++;
            }
        await tx.CommitAsync(ct);
        return new(request.PlanningDate,evaluated,count,top.Skip(request.Offset).ToArray(),unassignedCount,unassigned,request.Limit,request.Offset,request.UnassignedOffset);
    }
}
