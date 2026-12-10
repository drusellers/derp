using System.ComponentModel.DataAnnotations;
using DERP.Abstractions;
using DERP.Inventory;
using DERP.Stock;
using DERP.Warehouse;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace DERP.Web.Pages.Warehouse;

public sealed class StockModel(StockDbContext stock, WarehouseDbContext warehouses, InventoryDbContext inventory,
    IOperationAuthorizer authorizer) : PageModel
{
    [BindProperty(SupportsGet = true), StringLength(50)] public string? WarehouseCode { get; set; }
    [BindProperty(SupportsGet = true), StringLength(50)] public string? ItemNumber { get; set; }
    [BindProperty(SupportsGet = true), Range(1, 100000)] public int PageNumber { get; set; } = 1;
    public sealed record Row(Guid ItemId, string Item, Guid WarehouseId, string Warehouse, Guid BinId, string Bin,
        decimal OnHand, decimal Allocated, string Unit)
    {
        public decimal Unallocated => OnHand - Allocated;
    }
    public IReadOnlyList<Row> Rows { get; private set; } = [];
    public bool HasNext { get; private set; }

    public async Task<IActionResult> OnGetAsync(CancellationToken ct)
    {
        if (!ModelState.IsValid) return Page();
        var query = stock.ByBin();
        if (!string.IsNullOrWhiteSpace(WarehouseCode))
        {
            string code;
            try { code = WarehouseFacility.NormalizeCode(WarehouseCode); }
            catch (ArgumentException e) { ModelState.AddModelError(nameof(WarehouseCode), e.Message); return Page(); }
            var id = await warehouses.Warehouses.Where(w => w.Code == code).Select(w => (Guid?)w.Id).SingleOrDefaultAsync(ct);
            if (id is null) { ModelState.AddModelError("", "Warehouse code was not found."); return Page(); }
            query = query.Where(q => q.WarehouseId == id);
        }
        if (!string.IsNullOrWhiteSpace(ItemNumber))
        {
            string number;
            try { number = Item.NormalizeNumber(ItemNumber); }
            catch (ArgumentException e) { ModelState.AddModelError(nameof(ItemNumber), e.Message); return Page(); }
            var id = await inventory.Items.Where(i => i.Number == number).Select(i => (Guid?)i.Id).SingleOrDefaultAsync(ct);
            if (id is null) { ModelState.AddModelError("", "Item number was not found."); return Page(); }
            query = query.Where(q => q.ItemId == id);
        }
        var page = await query.OrderBy(q => q.WarehouseId).ThenBy(q => q.BinId).ThenBy(q => q.ItemId)
            .Skip((PageNumber - 1) * 50).Take(51).ToListAsync(ct);
        HasNext = page.Count > 50;
        var quantities = page.Take(50).ToArray();
        foreach (var row in quantities)
            foreach (var id in new[] { row.ItemId, row.WarehouseId, row.BinId })
                if (!await authorizer.IsAllowed("ReadStock", id, ct)) return StatusCode(403);
        var itemIds = quantities.Select(q => q.ItemId).ToArray();
        var binIds = quantities.Select(q => q.BinId).ToArray();
        var warehouseIds = quantities.Select(q => q.WarehouseId).ToArray();
        var items = await inventory.Items.Where(i => itemIds.Contains(i.Id)).ToDictionaryAsync(i => i.Id, ct);
        var bins = await warehouses.Bins.Where(b => binIds.Contains(b.Id)).ToDictionaryAsync(b => b.Id, ct);
        var facilities = await warehouses.Warehouses.Where(w => warehouseIds.Contains(w.Id)).ToDictionaryAsync(w => w.Id, ct);
        var allocated = await warehouses.OutstandingAllocations().Where(a => itemIds.Contains(a.ItemId) && binIds.Contains(a.BinId))
            .GroupBy(a => new { a.ItemId, a.BinId }).Select(g => new { g.Key.ItemId, g.Key.BinId, Quantity = g.Sum(a => a.Outstanding) }).ToListAsync(ct);
        Rows = quantities.Select(q => new Row(q.ItemId, items[q.ItemId].Number + " · " + items[q.ItemId].Name,
            q.WarehouseId, facilities[q.WarehouseId].Code + " · " + facilities[q.WarehouseId].Name,
            q.BinId, bins[q.BinId].Code + " · " + bins[q.BinId].Name, q.Quantity,
            allocated.SingleOrDefault(a => a.ItemId == q.ItemId && a.BinId == q.BinId)?.Quantity ?? 0, items[q.ItemId].StockingUnit)).ToArray();
        return Page();
    }
}
