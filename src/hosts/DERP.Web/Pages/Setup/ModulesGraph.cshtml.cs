using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace DERP.Web.Pages.Setup;

public sealed class ModulesGraphModel : PageModel
{
    [BindProperty(SupportsGet = true)]
    public bool IncludeHosts { get; set; }

    public string Mermaid { get; private set; } = "";

    public void OnGet() => Mermaid = ModuleCatalog.ToMermaid(ModuleCatalog.Select(IncludeHosts));
}
