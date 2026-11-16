using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace DERP.Web.Pages.Setup;

public sealed class ModulesModel : PageModel
{
    [BindProperty(SupportsGet = true)]
    public bool IncludeHosts { get; set; }

    public IReadOnlyList<ModuleCatalog.Module> Modules { get; private set; } = [];
    public string Mermaid => ModuleCatalog.ToMermaid(Modules);

    public void OnGet() => Modules = ModuleCatalog.Select(IncludeHosts);
}
