using DERP.Abstractions;
using Npgsql;

namespace DERP.Planning;

internal sealed record PlanningScope(Guid ItemId, Guid WarehouseId);
internal sealed record PlanningFacts(string ItemNumber, string ItemName, string WarehouseCode, string WarehouseName,
    bool WarehouseActive, ShortagePreview Snapshot, ProposalPlan Plan);

/// <summary>Set-based facts shared by pair commands and batched inquiries, in the caller's transaction.</summary>
internal sealed class PlanningFactReader(NpgsqlConnection connection, NpgsqlTransaction transaction, IOperationAuthorizer authorizer)
{
    internal const string DemandLines = """
        demand AS (
          SELECT l.item_id, o.id order_id, o.order_number, o.version order_version, o.status,
            l.id line_id, l.quantity - COALESCE((SELECT sum(x.quantity) FROM sales.shipment_lines x WHERE x.sales_order_line_id=l.id),0) quantity,
            s.warehouse_id, s.need_date due_date, s.version schedule_version
          FROM sales.sales_order_lines l JOIN sales.sales_orders o ON o.id=l.sales_order_id
          LEFT JOIN sales.line_schedules s ON s.sales_order_line_id=l.id WHERE o.status IN (1,4))
        """;

    internal const string Lines = DemandLines + """
        ,
        incoming AS (
          SELECT l.item_id, o.id order_id, o.order_number, o.version order_version,
            l.id line_id, l.quantity - COALESCE((SELECT sum(x.quantity) FROM purchasing.purchase_receipt_lines x WHERE x.purchase_order_line_id=l.id),0) quantity,
            s.warehouse_id, s.expected_date due_date, s.version schedule_version
          FROM purchasing.purchase_order_lines l JOIN purchasing.purchase_orders o ON o.id=l.purchase_order_id
          LEFT JOIN purchasing.line_schedules s ON s.purchase_order_line_id=l.id WHERE o.status=1),
        intent AS (
          SELECT DISTINCT l.item_id, o.id order_id, o.version order_version, l.id line_id, l.quantity,
            s.warehouse_id, s.expected_date due_date, s.version schedule_version, p.warehouse_id origin
          FROM planning.proposal_allocations a JOIN planning.purchase_proposals p ON p.id=a.proposal_id
          JOIN purchasing.purchase_order_lines l ON l.id=a.purchase_order_line_id
          JOIN purchasing.purchase_orders o ON o.id=l.purchase_order_id
          LEFT JOIN purchasing.line_schedules s ON s.purchase_order_line_id=l.id WHERE o.status=0)
        """;

    internal NpgsqlCommand Command(string sql, Guid[]? items = null, Guid[]? warehouses = null)
    {
        var cmd = new NpgsqlCommand(sql, connection, transaction);
        if (items is not null) cmd.Parameters.AddWithValue("items", items);
        if (warehouses is not null) cmd.Parameters.AddWithValue("warehouses", warehouses);
        return cmd;
    }
    internal async Task Require(string operation, Guid id, CancellationToken ct)
    {
        if (!await authorizer.IsAllowed(operation, id, ct))
            throw new UnauthorizedAccessException("Planning access denied; no partial inquiry is returned.");
    }

    internal async Task<IReadOnlyDictionary<PlanningScope, PlanningFacts>> Read(IReadOnlyList<PlanningScope> scopes,
        DateOnly date, DateTimeOffset evaluated, bool evidence, CancellationToken ct, bool includeIntent = true)
    {
        var ids = scopes.Select(s => s.ItemId).Distinct().ToArray();
        var locs = scopes.Select(s => s.WarehouseId).Distinct().ToArray();
        var items = new Dictionary<Guid, (string Number, string Name, string Unit, Guid Version)>();
        var warehouses = new Dictionary<Guid, (string Code, string Name, bool Active, Guid Version)>();
        foreach (var id in ids)
        {
            await Require("ReadPlanning", id, ct); await Require("ReadStock", id, ct); await Require("ReadSupplierItems", id, ct);
        }
        foreach (var id in locs) { await Require("ReadPlanning", id, ct); await Require("ReadStock", id, ct); }
        await using (var cmd = Command("SELECT id,item_number,name,stocking_unit,version FROM inventory.items WHERE id=ANY(@items)", ids))
        await using (var r = await cmd.ExecuteReaderAsync(ct))
            while (await r.ReadAsync(ct)) items.Add(r.GetGuid(0), (r.GetString(1), r.GetString(2), r.GetString(3), r.GetGuid(4)));
        await using (var cmd = Command("SELECT id,warehouse_code,name,is_active,version FROM warehouse.warehouses WHERE id=ANY(@warehouses)", warehouses: locs))
        await using (var r = await cmd.ExecuteReaderAsync(ct))
            while (await r.ReadAsync(ct)) warehouses.Add(r.GetGuid(0), (r.GetString(1), r.GetString(2), r.GetBoolean(3), r.GetGuid(4)));
        if (items.Count != ids.Length || warehouses.Count != locs.Length) throw new KeyNotFoundException("Item or warehouse was not found.");
        var balances = new Dictionary<PlanningScope, decimal>();
        await using (var cmd = Command("""
            WITH deltas AS (
              SELECT m.item_id,b.warehouse_id,-m.quantity quantity FROM stock.movements m JOIN warehouse.bins b ON b.id=m.source_bin_id
                WHERE m.item_id=ANY(@items) AND b.warehouse_id=ANY(@warehouses)
              UNION ALL SELECT m.item_id,b.warehouse_id,m.quantity FROM stock.movements m JOIN warehouse.bins b ON b.id=m.destination_bin_id
                WHERE m.item_id=ANY(@items) AND b.warehouse_id=ANY(@warehouses))
            SELECT item_id,warehouse_id,sum(quantity) FROM deltas GROUP BY item_id,warehouse_id
            """, ids, locs))
        await using (var r = await cmd.ExecuteReaderAsync(ct))
            while (await r.ReadAsync(ct)) balances[new(r.GetGuid(0), r.GetGuid(1))] = r.GetDecimal(2);
        var stockEvidence = scopes.ToDictionary(s => s, _ => new List<StockEvidence>());
        if (evidence)
        {
            await using var cmd = Command("""
                SELECT m.id,m.version,m.item_id,s.warehouse_id,d.warehouse_id FROM stock.movements m
                LEFT JOIN warehouse.bins s ON s.id=m.source_bin_id
                LEFT JOIN warehouse.bins d ON d.id=m.destination_bin_id
                WHERE m.item_id=ANY(@items) AND (s.warehouse_id=ANY(@warehouses) OR d.warehouse_id=ANY(@warehouses)) ORDER BY m.id
                """, ids, locs);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
                foreach (var scope in scopes.Where(s => s.ItemId == r.GetGuid(2) && ((!r.IsDBNull(3) && s.WarehouseId == r.GetGuid(3)) || (!r.IsDBNull(4) && s.WarehouseId == r.GetGuid(4)))))
                    stockEvidence[scope].Add(new(r.GetGuid(0), r.GetGuid(1)));
        }
        var issues = scopes.ToDictionary(s => s, _ => new List<PlanningIssue>());
        var demand = scopes.ToDictionary(s => s, _ => new List<PlanningDemand>());
        var supply = scopes.ToDictionary(s => s, s => new List<PlanningSupply> { new(PlanningSupplyKind.OnHand, s.WarehouseId, warehouses[s.WarehouseId].Version, null, date, balances.GetValueOrDefault(s)) });
        if (balances.Values.Any(q => q < 0)) throw new InvalidOperationException("Negative stock cannot be treated as usable planning supply.");
        // Stream remaining lines; no order Include graphs or per-line database lookups.
        foreach (var isDemand in new[] { true, false })
        {
            var table = isDemand ? "demand" : "incoming";
            await using var cmd = Command($"WITH {Lines} SELECT item_id,order_id,order_version,line_id,quantity,warehouse_id,due_date,schedule_version{(isDemand ? ",status" : "")} FROM {table} WHERE item_id=ANY(@items) AND quantity>0 ORDER BY order_id,line_id", ids);
            await using var r = await cmd.ExecuteReaderAsync(ct);
            while (await r.ReadAsync(ct))
            {
                await Require(isDemand ? "ReadOrder" : "ReadPurchaseOrder", r.GetGuid(1), ct);
                foreach (var scope in scopes.Where(s => s.ItemId == r.GetGuid(0)))
                {
                    var quantity = r.GetDecimal(4);
                    if (r.IsDBNull(5))
                    {
                        issues[scope].Add(new(isDemand ? "UnscheduledDemand" : "UnscheduledSupply", r.GetGuid(1), r.GetGuid(3), quantity,
                            isDemand ? "Outstanding SO demand has no need date/warehouse; omitted from netting, not assumed zero." : "Accepted PO has no expected date/warehouse; not counted as available supply."));
                        continue;
                    }
                    if (r.GetGuid(5) != scope.WarehouseId) continue;
                    var due = r.GetFieldValue<DateOnly>(6);
                    if (isDemand)
                    {
                        if (r.GetInt32(8) == 4) issues[scope].Add(new("ClosedOrderHasDemand", r.GetGuid(1), r.GetGuid(3), quantity, "Legacy closed order has unshipped demand; review its lifecycle explicitly."));
                        demand[scope].Add(new(r.GetGuid(1), r.GetGuid(3), r.GetGuid(2), r.GetGuid(7), due, quantity));
                    }
                    else if (!warehouses[scope.WarehouseId].Active || due < date)
                        issues[scope].Add(new("UnavailableIncomingSupply", r.GetGuid(1), r.GetGuid(3), quantity, "Receipt is overdue or destination inactive; receive or reschedule explicitly before counting it as supply."));
                    else supply[scope].Add(new(PlanningSupplyKind.PurchaseOrderLine, r.GetGuid(3), r.GetGuid(2), r.GetGuid(7), due, quantity));
                }
            }
        }
        var suppliers = ids.ToDictionary(id => id, _ => new List<SupplierLeadTime>());
        await using (var cmd = Command("""
            SELECT s.item_id,s.vendor_id,s.version,s.lead_time_days,v.version,s.unit_price,s.vendor_item_number,s.is_preferred
            FROM purchasing.supplier_items s JOIN vendors.vendors v ON v.id=s.vendor_id
            WHERE s.item_id=ANY(@items) AND v.is_active ORDER BY s.vendor_id
            """, ids))
        await using (var r = await cmd.ExecuteReaderAsync(ct))
            while (await r.ReadAsync(ct))
            {
                await Require("ReadVendor", r.GetGuid(1), ct);
                suppliers[r.GetGuid(0)].Add(new(r.GetGuid(1), r.GetGuid(2), r.GetInt32(3), r.GetGuid(4), r.GetDecimal(5), r.GetString(6), r.GetBoolean(7)));
            }
        var drafts = new Dictionary<(Guid Item, Guid Line), DraftIntent>();
        if (includeIntent)
        await using (var cmd = Command($"WITH {Lines} SELECT item_id,order_id,order_version,line_id,quantity,warehouse_id,due_date,schedule_version,origin FROM intent WHERE item_id=ANY(@items)", ids))
        await using (var r = await cmd.ExecuteReaderAsync(ct))
            while (await r.ReadAsync(ct))
            {
                await Require("ReadPurchaseOrder", r.GetGuid(1), ct);
                var key = (r.GetGuid(0), r.GetGuid(3));
                var origins = drafts.TryGetValue(key, out var old) ? old.Origins.Append(r.GetGuid(8)).Distinct().ToArray() : new[] { r.GetGuid(8) };
                drafts[key] = new(r.GetGuid(1), key.Item2, r.GetGuid(2), r.GetDecimal(4), r.IsDBNull(5) ? null : r.GetGuid(5),
                    r.IsDBNull(6) ? null : r.GetFieldValue<DateOnly>(6), r.IsDBNull(7) ? null : r.GetGuid(7), origins);
            }
        var result = new Dictionary<PlanningScope, PlanningFacts>();
        foreach (var scope in scopes)
        {
            var item = items[scope.ItemId]; var warehouse = warehouses[scope.WarehouseId];
            var calculation = ShortagePolicy.Calculate(date, demand[scope], supply[scope], suppliers[scope.ItemId]);
            if (calculation.TotalShortage > 0 && suppliers[scope.ItemId].Count == 0)
                issues[scope].Add(new("NoEligibleSupplier", scope.ItemId, null, calculation.TotalShortage, "No active supplier/item lead-time option is configured."));
            var snapshot = new ShortagePreview(scope.ItemId, item.Number, item.Unit, scope.WarehouseId, date, evaluated, item.Version, warehouse.Version,
                balances.GetValueOrDefault(scope), stockEvidence[scope], supply[scope], suppliers[scope.ItemId], calculation, issues[scope]);
            var plan = ProposalIntentPolicy.Calculate(snapshot, drafts.Where(d => d.Key.Item == scope.ItemId).Select(d => d.Value).ToArray());
            result.Add(scope, new(item.Number, item.Name, warehouse.Code, warehouse.Name, warehouse.Active, snapshot, plan));
        }
        return result;
    }
}
