using System.ComponentModel.DataAnnotations;
using DERP.Payables;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
namespace DERP.Web.Pages.ProcureToPay.Payments;
public sealed class IndexModel(PayablesDbContext db) : PageModel
{
    [BindProperty(SupportsGet = true), Range(1, 100000)] public int PageNumber { get; set; } = 1;
    public IReadOnlyList<Payment> Rows { get; private set; } = [];
    public bool HasNext { get; private set; }
    public async Task OnGetAsync(CancellationToken ct)
    {
        if (!ModelState.IsValid) return;
        var rows = await db.Payments.AsNoTracking().OrderByDescending(r => r.PaymentDate).ThenByDescending(r => r.Id)
            .Skip((PageNumber - 1) * 50).Take(51).ToListAsync(ct);
        Rows = rows.Take(50).ToArray(); HasNext = rows.Count > 50;
    }
}
