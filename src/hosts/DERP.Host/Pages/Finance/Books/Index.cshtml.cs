using System.ComponentModel.DataAnnotations;
using DERP.ApplicationComposition;
using DERP.GL;
using Microsoft.AspNetCore.Mvc;

namespace DERP.Web.Pages.Finance.Books;

public sealed class IndexModel(FinancialBooksOperations books, LocalFinancialCompanyBinding binding) : WritePageModel
{
    public FinancialBooksDetail? Books { get; private set; }
    [BindProperty] public Guid CommandId { get; set; } = Guid.NewGuid();
    [BindProperty] public Guid LegalEntityId { get; set; } = Guid.NewGuid();
    [BindProperty] public Guid LedgerId { get; set; } = Guid.NewGuid();
    [BindProperty] public Guid ChartOfAccountsId { get; set; } = Guid.NewGuid();
    [BindProperty] public Guid FiscalCalendarId { get; set; } = Guid.NewGuid();
    [BindProperty, Required, StringLength(200)] public string LegalEntityName { get; set; } = "";
    [BindProperty, Required, StringLength(200)] public string LedgerName { get; set; } = "Primary ledger";
    [BindProperty, Required, StringLength(200)] public string ChartName { get; set; } = "US chart";
    [BindProperty, Required, StringLength(200)] public string CalendarName { get; set; } = "Calendar year";
    [BindProperty, Required, StringLength(200)] public string AccountingPolicy { get; set; } = "US GAAP";

    public async Task OnGetAsync(CancellationToken ct)
    {
        Books = await books.Get(ct);
        LegalEntityId = await binding.GetCompanyId(ct) ?? LegalEntityId;
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        if (ModelState.IsValid && await TryWriteAsync(async () =>
            await books.Initialize(new(CommandId, LegalEntityId, LegalEntityName, LedgerId, LedgerName,
                ChartOfAccountsId, ChartName, FiscalCalendarId, CalendarName, AccountingPolicy: AccountingPolicy), ct)))
            return RedirectToPage("/Finance/Ledgers/Details", new { id = LedgerId });
        Books = await books.Get(ct);
        return Page();
    }
}
