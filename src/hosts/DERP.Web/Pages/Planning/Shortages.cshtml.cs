using System.ComponentModel.DataAnnotations;
using DERP.Planning;
using DERP.Web.Processes;
using Microsoft.AspNetCore.Mvc;

namespace DERP.Web.Pages.Planning;

public sealed class ShortagesModel(PlanningWorkspace workspace, PlanningOperations planning, TimeProvider clock) : WritePageModel
{
    [BindProperty(SupportsGet = true), Required] public string ItemNumber { get; set; } = "";
    [BindProperty(SupportsGet = true), Required] public string LocationCode { get; set; } = "";
    [BindProperty(SupportsGet = true)] public DateOnly? PlanningDate { get; set; }
    public ShortagePreview? Preview { get; private set; }

    public async Task OnGetAsync(CancellationToken ct)
    {
        PlanningDate ??= DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
        if (!Request.Query.ContainsKey(nameof(ItemNumber))) { ModelState.Clear(); return; }
        if (!ModelState.IsValid) return;
        await TryWriteAsync(async () => Preview = await planning.PreviewShortages(
            await workspace.Item(ItemNumber, ct), await workspace.Location(LocationCode, ct), PlanningDate.Value, ct));
    }
}
