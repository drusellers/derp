using DERP.Web.Operations;
using System.Data;
using DERP.Abstractions;
using DERP.Inventory;
using DERP.ProcureToPay;
using DERP.Web.Processes;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace DERP.Web.Pages.MasterData.Items;

public sealed class DetailsModel(InventoryDbContext items, NpgsqlDataSource source,
    IOperationAuthorizer authorizer, WebBusinessOperations processes) : PageModel
{
    public Item Item { get; private set; } = null!;
    [BindProperty(SupportsGet = true)] public int DemandPage { get; set; } = 1;
    [BindProperty(SupportsGet = true)] public int VendorPage { get; set; } = 1;
    public IReadOnlyList<SupplierItemInfo> Vendors { get; private set; } = [];
    public bool MoreVendors { get; private set; }
    public List<InventoryRow> Inventory { get; } = [];
    public List<DemandRow> Demand { get; } = [];
    public decimal OnHand => Inventory.Sum(r => r.Quantity);
    public decimal OpenDemand { get; private set; }
    public long DemandCount { get; private set; }
    public sealed record InventoryRow(Guid WarehouseId, string Code, string Label, bool IsActive, decimal Quantity);
    public sealed record DemandRow(Guid OrderId, string Number, int Line, decimal Remaining,
        Guid? WarehouseId, string? WarehouseFacility, DateOnly? NeedDate);

    private const string DemandSql = """
        SELECT o.id order_id, o.order_number, l.line_number, l.id line_id,
            l.quantity - COALESCE((SELECT sum(m.quantity) FROM sales.shipment_lines m
                WHERE m.sales_order_line_id = l.id), 0) remaining,
            s.warehouse_id, s.need_date
        FROM sales.sales_orders o JOIN sales.sales_order_lines l ON l.sales_order_id = o.id
        LEFT JOIN sales.line_schedules s ON s.sales_order_line_id = l.id
        WHERE l.item_id = @item AND o.status = 1
        """;

    public async Task<IActionResult> OnGetAsync(Guid id, CancellationToken ct)
    {
        if (DemandPage is < 1 or > 100000 || VendorPage is < 1 or > 100000) return BadRequest();
        var item = await items.Items.AsNoTracking().SingleOrDefaultAsync(i => i.Id == id, ct);
        if (item is null) return NotFound();
        Item = item;
        try
        {
            var vendors = await (await processes.Purchasing(false, ct)).SupplierItems(id, 51, (VendorPage - 1) * 50, ct);
            Vendors = vendors.Take(50).ToArray();
            MoreVendors = vendors.Count > 50;
            await LoadQuantities(id, ct);
        }
        catch (UnauthorizedAccessException) { return StatusCode(403); }
        return Page();
    }

    private async Task LoadQuantities(Guid id, CancellationToken ct)
    {
        await using var connection = await source.OpenConnectionAsync(ct);
        await using var transaction = await connection.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        NpgsqlCommand Command(string sql)
        {
            var command = new NpgsqlCommand(sql, connection, transaction);
            command.Parameters.AddWithValue("item", id);
            command.Parameters.AddWithValue("offset", (DemandPage - 1) * 50);
            return command;
        }
        // Authorize the entire inquiry, including off-page documents used in totals.
        await using (var command = Command($"""
            WITH demand AS ({DemandSql})
            SELECT 'ReadStock', @item
            UNION SELECT 'ReadPlanning', @item
            UNION SELECT 'ReadStock', source_bin_id FROM stock.movements WHERE item_id = @item AND source_bin_id IS NOT NULL
            UNION SELECT 'ReadStock', destination_bin_id FROM stock.movements WHERE item_id = @item AND destination_bin_id IS NOT NULL
            UNION SELECT 'ReadOrder', order_id FROM demand WHERE remaining > 0
            UNION SELECT 'ReadPlanning', warehouse_id FROM demand WHERE remaining > 0 AND warehouse_id IS NOT NULL
            UNION SELECT 'ReadShipment', m.shipment_id FROM sales.shipment_lines m
                JOIN demand d ON d.line_id = m.sales_order_line_id WHERE d.remaining > 0
            UNION SELECT 'ReadStock', m.warehouse_id FROM sales.shipment_lines m
                JOIN demand d ON d.line_id = m.sales_order_line_id WHERE d.remaining > 0
            """))
        await using (var reader = await command.ExecuteReaderAsync(ct))
            while (await reader.ReadAsync(ct))
                if (!await authorizer.IsAllowed(reader.GetString(0), reader.GetGuid(1), ct))
                    throw new UnauthorizedAccessException("Item inquiry read denied.");

        await using (var command = Command("""
            WITH deltas AS (
                SELECT b.warehouse_id, -m.quantity quantity FROM stock.movements m JOIN warehouse.bins b ON b.id=m.source_bin_id
                    WHERE item_id = @item AND source_bin_id IS NOT NULL
                UNION ALL
                SELECT b.warehouse_id, m.quantity FROM stock.movements m JOIN warehouse.bins b ON b.id=m.destination_bin_id
                    WHERE item_id = @item AND destination_bin_id IS NOT NULL)
            SELECT l.id, l.warehouse_code, l.warehouse_code || ' · ' || l.name, l.is_active, sum(d.quantity)
            FROM deltas d JOIN warehouse.warehouses l ON l.id = d.warehouse_id
            GROUP BY l.id, l.warehouse_code, l.name, l.is_active ORDER BY l.warehouse_code, l.id
            """))
        await using (var reader = await command.ExecuteReaderAsync(ct))
            while (await reader.ReadAsync(ct))
                Inventory.Add(new(reader.GetGuid(0), reader.GetString(1), reader.GetString(2), reader.GetBoolean(3), reader.GetDecimal(4)));

        await using (var command = Command($"SELECT count(*), COALESCE(sum(remaining), 0) FROM ({DemandSql}) d WHERE remaining > 0"))
        await using (var reader = await command.ExecuteReaderAsync(ct))
        {
            await reader.ReadAsync(ct);
            DemandCount = reader.GetInt64(0);
            OpenDemand = reader.GetDecimal(1);
        }
        await using (var command = Command($"""
            SELECT d.order_id, d.order_number, d.line_number, d.remaining, d.warehouse_id,
                l.warehouse_code || ' · ' || l.name, d.need_date
            FROM ({DemandSql}) d LEFT JOIN warehouse.warehouses l ON l.id = d.warehouse_id
            WHERE d.remaining > 0 ORDER BY d.need_date NULLS FIRST, d.order_number, d.line_number, d.line_id
            LIMIT 50 OFFSET @offset
            """))
        await using (var reader = await command.ExecuteReaderAsync(ct))
            while (await reader.ReadAsync(ct))
                Demand.Add(new(reader.GetGuid(0), reader.GetString(1), reader.GetInt32(2), reader.GetDecimal(3),
                    reader.IsDBNull(4) ? null : reader.GetGuid(4), reader.IsDBNull(5) ? null : reader.GetString(5),
                    reader.IsDBNull(6) ? null : reader.GetFieldValue<DateOnly>(6)));
        await transaction.CommitAsync(ct);
    }
}
