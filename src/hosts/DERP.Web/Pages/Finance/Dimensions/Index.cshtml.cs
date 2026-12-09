using DERP.GL;
using Microsoft.AspNetCore.Mvc;

namespace DERP.Web.Pages.Finance.Dimensions;
public sealed class IndexModel(DimensionOperations dimensions) : WritePageModel
{
    public DimensionCatalog Catalog { get; private set; } = null!;
    public async Task OnGetAsync(CancellationToken ct) => Catalog = await dimensions.List(ct);
    public async Task<IActionResult> OnPostAsync(string action, Guid id, Guid dimensionId, Guid ledgerId, Guid version,
        string? code, string? name, bool active, Guid[] valueIds, CancellationToken ct)
    {
        if (ModelState.IsValid && await TryWriteAsync(async () =>
        {
            switch (action)
            {
                case "create": await dimensions.Create(new(id, code ?? "", name ?? ""), ct); break;
                case "value": await dimensions.CreateValue(new(id, dimensionId, code ?? "", name ?? ""), ct); break;
                case "set": await dimensions.Resolve(new(ledgerId, valueIds), ct); break;
                case "activate": await dimensions.Activate(new(id, version, active), ct); break;
                case "activate-value": await dimensions.ActivateValue(new(id, version, active), ct); break;
                default: throw new ArgumentException("Choose a dimension command.");
            }
        })) return RedirectToPage();
        await OnGetAsync(ct); return Page();
    }
    public string SetLabel(Guid id) => string.Join(", ", Catalog.Members.Where(m => m.DimensionSetId == id).Select(m =>
        Catalog.Dimensions.Single(d => d.Id == m.DimensionId).Code + "=" + Catalog.Values.Single(v => v.Id == m.ValueId).Code));
}
