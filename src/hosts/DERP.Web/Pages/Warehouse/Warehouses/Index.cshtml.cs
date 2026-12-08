using System.ComponentModel.DataAnnotations;
using DERP.Warehouse;
using DERP.Abstractions;
using DERP.Web.Pages.MasterData;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace DERP.Web.Pages.Warehouse.Warehouses;

[DERP.Web.UserInterfaceManagement.ScreenTemplate(DERP.Web.TagHelpers.EntityScreenTemplate.List)]
public sealed class IndexModel(WarehouseDbContext db, IOperationAuthorizer authorizer) : PageModel
{
    [BindProperty(SupportsGet = true), StringLength(200)] public string? Search { get; set; }
    [BindProperty(SupportsGet = true), Range(1, 100000)] public int PageNumber { get; set; } = 1;
    public IReadOnlyList<MasterRow> Rows { get; private set; } = [];
    public bool HasNext { get; private set; }
    public async Task<IActionResult> OnGetAsync(CancellationToken ct)
    {
        if (!ModelState.IsValid) return Page();
        var query = db.Warehouses.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(Search))
        {
            var term = Search.Trim();
            query = query.Where(a => a.Code.Contains(term) || a.Name.Contains(term));
        }
        var rows = query.OrderBy(a => a.Code).ThenBy(a => a.Id).Select(a => new MasterRow(a.Id, a.Code, a.Name, a.IsActive));
        var page = await rows.Skip((PageNumber - 1) * 50).Take(51).ToListAsync(ct);
        Rows = page.Take(50).ToArray();
        HasNext = page.Count > 50;
        foreach (var row in Rows)
            if (!await authorizer.IsAllowed("ReadWarehouse", row.Id, ct)) return StatusCode(403);
        return Page();
    }
}
