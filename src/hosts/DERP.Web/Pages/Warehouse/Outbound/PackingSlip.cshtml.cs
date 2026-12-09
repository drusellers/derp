using DERP.Abstractions;
using DERP.Sales;
using DERP.Warehouse;
using DERP.Web.Operations;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace DERP.Web.Pages.Warehouse.Outbound;

// No mutation handlers: POST always returns 405, including requests without an antiforgery token.
[IgnoreAntiforgeryToken]
public sealed class PackingSlipModel(WebBusinessOperations processes, SalesDbContext sales,
    WarehouseDbContext warehouses, IOperationAuthorizer authorizer) : PageModel
{
    public OutboundReadModel Read { get; private set; } = null!;
    public IActionResult OnPost() => StatusCode(405);

    public async Task<IActionResult> OnGetAsync([FromRoute] Guid id, CancellationToken ct)
    {
        if (Request.Query.ContainsKey("packingSlip")) return BadRequest();
        try
        {
            Read = await OutboundReadModel.Load(id, processes, sales, warehouses, authorizer, ct);
            return Page();
        }
        catch (UnauthorizedAccessException) { return StatusCode(403); }
    }
}
