using System.ComponentModel.DataAnnotations;
using DERP.Payables;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
namespace DERP.Web.Pages.ProcureToPay.Invoices;
public sealed class IndexModel(PayablesDbContext db) : PageModel
{
    [BindProperty(SupportsGet = true), Range(1, 100000)] public int PageNumber { get; set; } = 1;
    public IReadOnlyList<Invoice> Invoices { get; private set; } = [];
    public bool HasNext { get; private set; }
    public async Task OnGetAsync(CancellationToken ct)
    {
        if (!ModelState.IsValid) return;
        var rows = await db.Invoices.AsNoTracking().OrderByDescending(i => i.InvoiceDate).ThenByDescending(i => i.Id)
            .Skip((PageNumber - 1) * 50).Take(51).ToListAsync(ct);
        Invoices = rows.Take(50).ToArray(); HasNext = rows.Count > 50;
    }
}
