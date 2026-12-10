using System.ComponentModel.DataAnnotations;
using DERP.Abstractions;
using DERP.Inventory;
using DERP.Sales;
using DERP.Warehouse;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace DERP.Web.Pages.Warehouse;

public sealed class AllocationsModel(WarehouseDbContext warehouses, SalesDbContext sales, InventoryDbContext inventory,
    IOperationAuthorizer authorizer) : PageModel
{
    [BindProperty(SupportsGet = true), Range(1, 100000)] public int PageNumber { get; set; } = 1;
    public sealed record Row(Guid OrderId, string OrderNumber, Guid BinId, string Bin, Guid ItemId, string Item, decimal Quantity);
    public IReadOnlyList<Row> Rows { get; private set; } = [];
    public bool HasNext { get; private set; }

    public async Task<IActionResult> OnGetAsync(CancellationToken ct)
    {
        if (!ModelState.IsValid) return Page();
        var grants = await warehouses.OutstandingAllocations().OrderBy(g => g.OrderId).ThenBy(g => g.Id)
            .Skip((PageNumber - 1) * 50).Take(51).ToListAsync(ct);
        HasNext = grants.Count > 50;
        grants = grants.Take(50).ToList();
        foreach (var grant in grants)
        {
            if (!await authorizer.IsAllowed("ReadOrder", grant.OrderId, ct)
                || !await authorizer.IsAllowed("ReadAllocation", grant.Id, ct)) return StatusCode(403);
            foreach (var id in new[] { grant.ItemId, grant.BinId, grant.WarehouseId })
                if (!await authorizer.IsAllowed("ReadStock", id, ct)) return StatusCode(403);
        }
        var orderIds = grants.Select(g => g.OrderId).ToArray();
        var itemIds = grants.Select(g => g.ItemId).ToArray();
        var binIds = grants.Select(g => g.BinId).ToArray();
        var orders = await sales.SalesOrders.Where(o => orderIds.Contains(o.Id)).ToDictionaryAsync(o => o.Id, o => o.Number, ct);
        var items = await inventory.Items.Where(i => itemIds.Contains(i.Id)).ToDictionaryAsync(i => i.Id, i => i.Number + " · " + i.Name, ct);
        var bins = await (from b in warehouses.Bins join w in warehouses.Warehouses on b.WarehouseId equals w.Id
            where binIds.Contains(b.Id) select new { b.Id, Label = w.Code + " / " + b.Code }).ToDictionaryAsync(b => b.Id, b => b.Label, ct);
        Rows = grants.Select(g => new Row(g.OrderId, orders[g.OrderId], g.BinId, bins[g.BinId], g.ItemId, items[g.ItemId], g.Outstanding)).ToArray();
        return Page();
    }
}
