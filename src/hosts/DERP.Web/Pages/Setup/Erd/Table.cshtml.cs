using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace DERP.Web.Pages.Setup.Erd;

public sealed class TableModel : PageModel
{
    public ErdCatalog.Table Table { get; private set; } = null!;
    public IReadOnlyList<ErdCatalog.Relationship> Outgoing { get; private set; } = [];
    public IReadOnlyList<ErdCatalog.Relationship> Incoming { get; private set; } = [];

    public IActionResult OnGet(string tableName)
    {
        var catalog = ErdCatalog.Current;
        var table = catalog.Tables.SingleOrDefault(t => t.Name == tableName);
        if (table is null) return NotFound();
        Table = table;
        Outgoing = catalog.Relationships.Where(r => r.From == tableName).ToArray();
        Incoming = catalog.Relationships.Where(r => r.To == tableName).ToArray();
        return Page();
    }
}
