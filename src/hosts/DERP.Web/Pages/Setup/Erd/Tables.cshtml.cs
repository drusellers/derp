using Microsoft.AspNetCore.Mvc.RazorPages;

namespace DERP.Web.Pages.Setup.Erd;

public sealed class TablesModel : PageModel
{
    public string? Query { get; private set; }
    public IReadOnlyList<ErdCatalog.Table> Tables { get; private set; } = [];

    public void OnGet(string? q = null)
    {
        Query = q?.Trim();
        Tables = ErdCatalog.Current.Tables.Where(t => string.IsNullOrEmpty(Query)
            || t.Name.Contains(Query, StringComparison.OrdinalIgnoreCase)
            || t.Assembly.Contains(Query, StringComparison.OrdinalIgnoreCase)).ToArray();
    }
}
