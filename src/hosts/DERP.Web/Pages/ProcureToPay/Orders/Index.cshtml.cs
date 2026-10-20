using System.ComponentModel.DataAnnotations;
using DERP.Purchasing;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
namespace DERP.Web.Pages.ProcureToPay.Orders;
public sealed class IndexModel(PurchasingDbContext db) : PageModel
{
    [BindProperty(SupportsGet = true), Range(1, 100000)] public int PageNumber { get; set; } = 1;
    public IReadOnlyList<PurchaseOrder> Orders { get; private set; } = [];
    public bool HasNext { get; private set; }
    public async Task OnGetAsync(CancellationToken ct)
    {
        if (!ModelState.IsValid) return;
        var rows = await db.PurchaseOrders.AsNoTracking().OrderByDescending(o => o.OrderDate).ThenByDescending(o => o.Id)
            .Skip((PageNumber - 1) * 50).Take(51).ToListAsync(ct);
        Orders = rows.Take(50).ToArray(); HasNext = rows.Count > 50;
    }
}
