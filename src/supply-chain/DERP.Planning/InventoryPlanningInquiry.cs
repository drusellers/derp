using System.Data;
using DERP.Abstractions;
using Npgsql;

namespace DERP.Planning;

public sealed record InventoryPlanningRequest(Guid? ItemId, Guid? LocationId, DateOnly PlanningDate,
    bool ExceptionsOnly = false, bool ShowAll = false, int Limit = 50, int Offset = 0, int UnassignedOffset = 0);
public sealed record InventoryPlanningRow(Guid ItemId, string ItemNumber, string ItemName, string StockingUnit,
    Guid LocationId, string LocationCode, string LocationName, bool LocationActive, decimal OnHand,
    decimal Demand, decimal Incoming, decimal PhysicalShortage, decimal DraftIntent, decimal BuyingNeed,
    DateOnly? EarliestShortageDate, bool IsComplete, IReadOnlyList<PlanningIssue> Issues, IReadOnlyList<ProposalException> Exceptions)
{
    public bool CanRefresh => IsComplete && LocationActive;
    public bool HasException => PhysicalShortage > 0 || !IsComplete || Exceptions.Count > 0 || (!LocationActive && (Demand > 0 || Incoming > 0 || DraftIntent > 0));
}
public sealed record UnassignedPlanningIssue(Guid ItemId, string ItemNumber, string ItemName, string StockingUnit,
    string Kind, Guid OrderId, string OrderNumber, Guid LineId, decimal Quantity);
public sealed record InventoryPlanningResult(DateOnly PlanningDate, DateTimeOffset EvaluatedAt, long Count,
    IReadOnlyList<InventoryPlanningRow> Rows, long UnassignedCount, IReadOnlyList<UnassignedPlanningIssue> Unassigned,
    int Limit, int Offset, int UnassignedOffset);

/// <summary>Current read-only snapshot; every matching fact is authorized, including off-page rows.</summary>
public sealed class InventoryPlanningInquiry(NpgsqlDataSource source, TimeProvider clock, IOperationAuthorizer authorizer)
{
    public async Task<InventoryPlanningResult> Read(InventoryPlanningRequest request, CancellationToken ct = default)
    {
        if (request.PlanningDate == default || request.ItemId == Guid.Empty || request.LocationId == Guid.Empty
            || request.Limit is < 1 or > 100 || request.Offset is < 0 or > 10000 || request.UnassignedOffset is < 0 or > 10000)
            throw new ArgumentException("Use valid optional UUIDs, a planning date, limit 1–100 and offsets 0–10000.");
        foreach (var id in new[] { request.ItemId, request.LocationId }.OfType<Guid>())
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
        foreach (var (id, table) in new[] { (request.ItemId, "inventory.items"), (request.LocationId, "locations.locations") })
            if (id is { } value)
            {
                await reader.Require("ReadPlanning", value, ct); await reader.Require("ReadStock", value, ct);
                await using var exists = new NpgsqlCommand($"SELECT EXISTS(SELECT 1 FROM {table} WHERE id=@id)", connection, tx);
                exists.Parameters.AddWithValue("id", value);
                if (!(bool)(await exists.ExecuteScalarAsync(ct))!) throw new KeyNotFoundException("Item or location was not found.");
            }
        NpgsqlCommand Command(string sql)
        {
            var cmd = new NpgsqlCommand(sql, connection, tx);
            cmd.Parameters.AddWithValue("item", request.ItemId ?? Guid.Empty);
            cmd.Parameters.AddWithValue("location", request.LocationId ?? Guid.Empty);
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
            c = StringComparer.Ordinal.Compare(a.LocationCode,b.LocationCode); if (c != 0) return c;
            c = a.ItemId.CompareTo(b.ItemId); return c != 0 ? c : a.LocationId.CompareTo(b.LocationId);
        });
        // Keep only the requested prefix, never the entire company's result/evidence in memory.
        var top = new SortedSet<InventoryPlanningRow>(comparer);
        long count = 0;
        Guid afterItem = Guid.Empty, afterLocation = Guid.Empty;
        while (true)
        {
            var scopes = new List<PlanningScope>();
            await using (var cmd = Command($"""
                WITH {PlanningFactReader.Lines}, deltas AS (
                  SELECT item_id,source_location_id location_id,-quantity quantity FROM stock.movements
                    WHERE (@item='00000000-0000-0000-0000-000000000000'::uuid OR item_id=@item) AND source_location_id IS NOT NULL
                  UNION ALL SELECT item_id,destination_location_id,quantity FROM stock.movements
                    WHERE (@item='00000000-0000-0000-0000-000000000000'::uuid OR item_id=@item) AND destination_location_id IS NOT NULL),
                pairs AS (
                  SELECT item_id,location_id FROM deltas GROUP BY item_id,location_id HAVING sum(quantity)<>0
                  UNION SELECT item_id,location_id FROM demand WHERE quantity>0 AND location_id IS NOT NULL
                  UNION SELECT item_id,location_id FROM incoming WHERE quantity>0 AND location_id IS NOT NULL
                  UNION SELECT item_id,location_id FROM intent WHERE location_id IS NOT NULL
                  UNION SELECT item_id,origin FROM intent
                  {(request.ShowAll ? "UNION SELECT i.id,l.id FROM inventory.items i CROSS JOIN locations.locations l" : request.ItemId.HasValue && request.LocationId.HasValue ? "UNION SELECT @item,@location" : "")})
                SELECT item_id,location_id FROM pairs
                WHERE (@item='00000000-0000-0000-0000-000000000000'::uuid OR item_id=@item)
                  AND (@location='00000000-0000-0000-0000-000000000000'::uuid OR location_id=@location)
                  AND (item_id,location_id)>(@afterItem,@afterLocation)
                ORDER BY item_id,location_id LIMIT 50
                """))
            {
                cmd.Parameters.AddWithValue("afterItem", afterItem); cmd.Parameters.AddWithValue("afterLocation", afterLocation);
                await using var r = await cmd.ExecuteReaderAsync(ct);
                while (await r.ReadAsync(ct)) scopes.Add(new(r.GetGuid(0),r.GetGuid(1)));
            }
            if (scopes.Count == 0) break;
            var facts = await reader.Read(scopes, request.PlanningDate, evaluated, false, ct);
            foreach (var (scope, f) in facts)
            {
                var p = f.Snapshot; var plan = f.Plan;
                var row = new InventoryPlanningRow(scope.ItemId, f.ItemNumber, f.ItemName, p.StockingUnit,
                    scope.LocationId, f.LocationCode, f.LocationName, f.LocationActive, p.OnHand,
                    p.Calculation.Demand.Sum(d => d.Demand.Quantity), p.Supply.Where(s => s.Kind == "PurchaseOrderLine").Sum(s => s.Quantity),
                    p.Calculation.TotalShortage, plan.Calculation.UnusedSupply.Where(s => s.Supply.Kind == "DraftPurchaseIntent").Sum(s => s.Supply.Quantity),
                    plan.Calculation.TotalShortage, p.Calculation.Demand.Where(d => d.Shortage > 0).Select(d => (DateOnly?)d.EffectiveNeedDate).Min(),
                    plan.Snapshot.IsComplete, plan.Snapshot.Issues, plan.Exceptions);
                if (request.ExceptionsOnly && !row.HasException) continue;
                count++; top.Add(row);
                if (top.Count > request.Offset + request.Limit) top.Remove(top.Max!);
            }
            afterItem = scopes[^1].ItemId; afterLocation = scopes[^1].LocationId;
        }
        // Location is intentionally not a predicate: these lines have no known destination.
        // They may affect any location and are never counted as allocated location quantities.
        var unassigned = new List<UnassignedPlanningIssue>(); long unassignedCount = 0;
        await using (var cmd = Command($"""
            WITH {PlanningFactReader.Lines}, missing AS (
              SELECT item_id,order_id,order_number,line_id,quantity,'Demand' kind FROM demand WHERE quantity>0 AND location_id IS NULL
              UNION ALL SELECT item_id,order_id,order_number,line_id,quantity,'Supply' FROM incoming WHERE quantity>0 AND location_id IS NULL)
            SELECT i.id,i.item_number,i.name,i.stocking_unit,m.kind,m.order_id,m.order_number,m.line_id,m.quantity
            FROM missing m JOIN inventory.items i ON i.id=m.item_id
            WHERE (@item='00000000-0000-0000-0000-000000000000'::uuid OR i.id=@item)
            ORDER BY i.item_number,m.kind,m.order_number,m.line_id
            """))
        await using (var r = await cmd.ExecuteReaderAsync(ct))
            while (await r.ReadAsync(ct))
            {
                await reader.Require("ReadPlanning",r.GetGuid(0),ct); await reader.Require("ReadStock",r.GetGuid(0),ct);
                await reader.Require("ReadSupplierItems",r.GetGuid(0),ct);
                await reader.Require(r.GetString(4) == "Demand" ? "ReadOrder" : "ReadPurchaseOrder",r.GetGuid(5),ct);
                if (unassignedCount >= request.UnassignedOffset && unassigned.Count < request.Limit)
                    unassigned.Add(new(r.GetGuid(0),r.GetString(1),r.GetString(2),r.GetString(3),r.GetString(4),r.GetGuid(5),r.GetString(6),r.GetGuid(7),r.GetDecimal(8)));
                unassignedCount++;
            }
        await tx.CommitAsync(ct);
        return new(request.PlanningDate,evaluated,count,top.Skip(request.Offset).ToArray(),unassignedCount,unassigned,request.Limit,request.Offset,request.UnassignedOffset);
    }
}
