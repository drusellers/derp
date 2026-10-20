using System.ComponentModel.DataAnnotations;
using DERP.GL;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace DERP.Web.Pages.Finance.Accounts;

public sealed class IndexModel(GlDbContext db) : PageModel
{
    public const int PageSize = 50;
    [BindProperty(SupportsGet = true), StringLength(200)]
    public string? Search { get; set; }
    [BindProperty(SupportsGet = true), Range(1, 100000)]
    public int PageNumber { get; set; } = 1;
    public IReadOnlyList<Account> Accounts { get; private set; } = [];
    public bool HasNext { get; private set; }

    public async Task OnGetAsync(CancellationToken ct)
    {
        if (!ModelState.IsValid) return;
        var query = db.Accounts.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(Search))
        {
            var term = Search.Trim();
            query = query.Where(a => a.Number.Contains(term) || a.Name.Contains(term));
        }
        var rows = await query.OrderBy(a => a.Number).ThenBy(a => a.Id)
            .Skip((PageNumber - 1) * PageSize).Take(PageSize + 1).ToListAsync(ct);
        HasNext = rows.Count > PageSize;
        Accounts = rows.Take(PageSize).ToArray();
    }
}
