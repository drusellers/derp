using System.ComponentModel.DataAnnotations;
using DERP.Customers;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace DERP.Web.Pages.MasterData.Customers;

[DERP.Web.UserInterfaceManagement.ScreenTemplate(DERP.Web.TagHelpers.EntityScreenTemplate.List)]
public sealed class IndexModel(CustomersDbContext db) : PageModel
{
    [BindProperty(SupportsGet = true), StringLength(200)] public string? Search { get; set; }
    [BindProperty(SupportsGet = true), Range(1, 100000)] public int PageNumber { get; set; } = 1;
    public IReadOnlyList<MasterRow> Rows { get; private set; } = [];
    public bool HasNext { get; private set; }
    public async Task OnGetAsync(CancellationToken ct)
    {
        if (!ModelState.IsValid) return;
        IQueryable<MasterRow> rows;
        if (!string.IsNullOrWhiteSpace(Search))
            rows = db.Customers.SearchCustomers(Search, includeInactive: true)
                .Select(a => new MasterRow(a.Id, a.Number, a.Name, a.IsActive));
        else rows = db.Customers.AsNoTracking().OrderBy(a => a.Number).Select(a => new MasterRow(a.Id, a.Number, a.Name, a.IsActive));
        var page = await rows.Skip((PageNumber - 1) * 50).Take(51).ToListAsync(ct);
        Rows = page.Take(50).ToArray();
        HasNext = page.Count > 50;
    }
}
