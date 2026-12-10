using DERP.Abstractions;
using DERP.Web.Operations;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace DERP.Web.Pages.MasterData.Vendors;

public sealed class StatementModel(DERP.Vendors.VendorsDbContext parties, WebBusinessOperations operations,
    IOperationAuthorizer authorizer, TimeProvider clock) : PageModel
{
    [BindProperty(SupportsGet = true)] public DateOnly? AsOf { get; set; }
    public string PartyName { get; private set; } = "";
    public DERP.ProcureToPay.VendorStatement? Report { get; private set; }

    public async Task<IActionResult> OnGetAsync(Guid id, CancellationToken ct)
    {
        if (!await authorizer.IsAllowed("VendorStatement", id, ct)) return StatusCode(403);
        var party = await parties.Vendors.AsNoTracking().SingleOrDefaultAsync(p => p.Id == id, ct);
        if (party is null) return NotFound();
        PartyName = party.Name;
        AsOf ??= DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
        if (!ModelState.IsValid) return Page();
        try { Report = await (await operations.Purchasing(false, ct)).Statement(id, AsOf.Value, ct); }
        catch (UnauthorizedAccessException) { return StatusCode(403); }
        return Page();
    }
}
