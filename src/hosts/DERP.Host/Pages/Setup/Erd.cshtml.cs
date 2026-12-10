using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace DERP.Web.Pages.Setup;

public sealed class ErdModel : PageModel
{
    public ErdCatalog.Diagram Diagram { get; private set; } = null!;
    public string? Assembly { get; private set; }
    public IEnumerable<string> Assemblies => ErdCatalog.Current.Tables.Select(t => t.Assembly).Distinct();
    public bool ShowColumns => Assembly is not null;
    public string Mermaid => ErdCatalog.ToMermaid(Diagram, ShowColumns);

    public IActionResult OnGet([FromRoute] string? assemblyName = null)
    {
        if (assemblyName is not null && !Assemblies.Contains(assemblyName)) return NotFound();
        Assembly = assemblyName;
        var all = ErdCatalog.Current;
        var tables = all.Tables.Where(t => Assembly is null || t.Assembly == Assembly).ToArray();
        var names = tables.Select(t => t.Name).ToHashSet();
        Diagram = new(tables, all.Relationships.Where(r => names.Contains(r.From) && names.Contains(r.To)).ToArray());
        return Page();
    }
}
