using DERP.Abstractions;
using DERP.Inventory;
using DERP.Warehouse;
using DERP.Stock;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace DERP.Web.Pages.Stock.Movements;

public sealed class DetailsModel(NpgsqlDataSource source, ICurrentActor actor, TimeProvider clock,
    IOperationAuthorizer authorizer, InventoryDbContext items, WarehouseDbContext warehouses) : PageModel
{
    public StockMovement Movement { get; private set; } = null!;
    public string ItemLabel { get; private set; } = "";
    public IReadOnlyDictionary<Guid, string> BinLabels { get; private set; } = new Dictionary<Guid, string>();
    public IReadOnlyDictionary<Guid, Guid> BinWarehouses { get; private set; } = new Dictionary<Guid, Guid>();

    public async Task<IActionResult> OnGetAsync(Guid id, CancellationToken ct)
    {
        var movement = await new StockOperations(source, actor, clock, authorizer, eventPublishers: DERP.ApplicationComposition.EventPublisherComposition.Create(actor)).History(id, ct);
        if (movement is null) return NotFound();
        Movement = movement;
        ItemLabel = await items.Items.AsNoTracking().Where(i => i.Id == movement.ItemId)
            .Select(i => i.Number + " · " + i.Name).SingleAsync(ct);
        var binIds = new[] { movement.SourceBinId, movement.DestinationBinId };
        var bins = await (from bin in warehouses.Bins.AsNoTracking()
            join warehouse in warehouses.Warehouses on bin.WarehouseId equals warehouse.Id
            where binIds.Contains(bin.Id)
            select new { bin.Id, bin.WarehouseId, Label = warehouse.Code + " / " + bin.Code + " · " + bin.Name }).ToListAsync(ct);
        BinLabels = bins.ToDictionary(b => b.Id, b => b.Label);
        BinWarehouses = bins.ToDictionary(b => b.Id, b => b.WarehouseId);
        return Page();
    }
}
