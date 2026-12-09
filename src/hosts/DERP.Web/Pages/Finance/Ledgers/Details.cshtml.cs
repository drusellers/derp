using DERP.GL;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace DERP.Web.Pages.Finance.Ledgers;

public sealed class DetailsModel(FinancialBooksOperations books) : PageModel
{
    public FinancialBooksDetail Books { get; private set; } = null!;
    public async Task<IActionResult> OnGetAsync(Guid id, CancellationToken ct)
    {
        var detail = await books.Get(ct);
        if (detail is null || detail.Ledger.Id != id) return NotFound();
        Books = detail;
        return Page();
    }
}
