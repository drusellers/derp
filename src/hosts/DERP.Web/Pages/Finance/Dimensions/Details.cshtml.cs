using DERP.GL;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
namespace DERP.Web.Pages.Finance.Dimensions;
public sealed class DetailsModel(DimensionOperations dimensions) : PageModel
{
    public FinancialDimension Dimension { get; private set; } = null!;
    public IReadOnlyList<FinancialDimensionValue> Values { get; private set; } = [];
    public async Task<IActionResult> OnGetAsync(Guid id, CancellationToken ct)
    {
        var catalog = await dimensions.List(ct);
        Dimension = catalog.Dimensions.SingleOrDefault(x => x.Id == id)!;
        if (Dimension is null) return NotFound();
        Values = catalog.Values.Where(v => v.DimensionId == id).ToArray(); return Page();
    }
}
