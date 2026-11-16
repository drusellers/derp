using System.ComponentModel.DataAnnotations;
using DERP.Receivables;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
namespace DERP.Web.Pages.OrderToCash.Receipts;
public sealed class IndexModel(ReceivablesDbContext db, DERP.Abstractions.IOperationAuthorizer authorizer) : PageModel
{
    [BindProperty(SupportsGet = true), Range(1, 100000)] public int PageNumber { get; set; } = 1;
    public IReadOnlyList<Receipt> Rows { get; private set; } = [];
    public bool HasNext { get; private set; }
    public async Task<IActionResult> OnGetAsync(CancellationToken ct)
    {
        if (!await authorizer.IsAllowed("ReadReceipt", Guid.Empty, ct)) return StatusCode(403);
        if (!ModelState.IsValid) return Page();
        var rows = await db.Receipts.AsNoTracking().OrderByDescending(r => r.ReceiptDate).ThenByDescending(r => r.Id)
            .Skip((PageNumber - 1) * 50).Take(51).ToListAsync(ct);
        // List permission plus every candidate (including lookahead) is required.
        // Deny the whole page: never leak a denied row through counts, paging or partial results.
        foreach (var row in rows)
            if (!await authorizer.IsAllowed("ReadReceipt", row.Id, ct)) return StatusCode(403);
        Rows = rows.Take(50).ToArray(); HasNext = rows.Count > 50;
        return Page();
    }
}
