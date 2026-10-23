using DERP.Abstractions;
using DERP.Inventory;
using DERP.Locations;
using DERP.Stock;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace DERP.Web.Pages.Stock.Movements;

public sealed class DetailsModel(NpgsqlDataSource source, ICurrentActor actor, TimeProvider clock,
    IOperationAuthorizer authorizer, InventoryDbContext items, LocationsDbContext locations) : PageModel
{
    public StockMovement Movement { get; private set; } = null!;
    public string ItemLabel { get; private set; } = "";
    public IReadOnlyDictionary<Guid, string> LocationLabels { get; private set; } = new Dictionary<Guid, string>();

    public async Task<IActionResult> OnGetAsync(Guid id, CancellationToken ct)
    {
        var movement = await new StockOperations(source, actor, clock, authorizer).History(id, ct);
        if (movement is null) return NotFound();
        Movement = movement;
        ItemLabel = await items.Items.AsNoTracking().Where(i => i.Id == movement.ItemId)
            .Select(i => i.Number + " · " + i.Name).SingleAsync(ct);
        var locationIds = new[] { movement.SourceLocationId, movement.DestinationLocationId };
        LocationLabels = await locations.Locations.AsNoTracking().Where(l => locationIds.Contains(l.Id))
            .ToDictionaryAsync(l => l.Id, l => l.Code + " · " + l.Name, ct);
        return Page();
    }
}
