using System.ComponentModel.DataAnnotations;
using DERP.Planning;
using DERP.Locations;
using DERP.Inventory;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using DERP.Web.Processes;
using Microsoft.AspNetCore.Mvc;

namespace DERP.Web.Pages.Planning;

public sealed class ShortagesModel(PlanningWorkspace workspace, PlanningOperations planning, TimeProvider clock, LocationsDbContext locations, InventoryDbContext items) : WritePageModel
{
    [BindProperty(SupportsGet = true), Required] public string ItemNumber { get; set; } = "";
    [BindProperty(SupportsGet = true), Required] public string LocationCode { get; set; } = "";
    [BindProperty(SupportsGet = true)] public DateOnly? PlanningDate { get; set; }
    public IReadOnlyList<SelectListItem> Items { get; private set; } = [];
    public IReadOnlyList<SelectListItem> Locations { get; private set; } = [];
    public ShortagePreview? Preview { get; private set; }

    public async Task OnGetAsync(CancellationToken ct)
    {
        Items = await items.Items.AsNoTracking().OrderBy(i => i.Number)
            .Select(i => new SelectListItem(i.Number + " · " + i.Name, i.Number))
            .ToListAsync(ct);
        Locations = await locations.Locations.AsNoTracking().OrderBy(l => l.Code)
            .Select(l => new SelectListItem(
                l.Code + " · " + l.Name + (l.IsActive ? "" : " (inactive)"), l.Code))
            .ToListAsync(ct);
        PlanningDate ??= DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
        if (!Request.Query.ContainsKey(nameof(ItemNumber))) { ModelState.Clear(); return; }
        if (!ModelState.IsValid) return;
        await TryWriteAsync(async () => Preview = await planning.PreviewShortages(
            await workspace.Item(ItemNumber, ct), await workspace.Location(LocationCode, ct), PlanningDate.Value, ct));
    }
}
