using DERP.EDI;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace DERP.Web.Pages.Edi.Partners;

public sealed class IndexModel(TradingPartnerFileStore store) : PageModel
{
    public IReadOnlyList<TradingPartnerEnrollment> Partners { get; private set; } = [];
    public void OnGet() => Partners = store.List().OrderBy(x => x.Partner.Code, StringComparer.OrdinalIgnoreCase).ToList();
}
