using DERP.Web.UserInterfaceManagement;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace DERP.Web.Pages.Ui;

[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[ScreenTemplate(DERP.Web.TagHelpers.EntityScreenTemplate.Editor)]
public sealed class IndexModel(WorkspaceNavigationResolver navigation) : PageModel
{
    public sealed record Tool(string Title, string Description, string Url);
    private static readonly (string Id, string Title, string Description)[] ScreenTools =
    [
        ("screens", "Screens", "Browse routed screens and see which are fixed in code or support configurable layouts for Work as roles."),
        ("screen-templates", "Screen templates", "Compare the code-defined structure of List, Master, Editor, and Transaction screens with implemented examples."),
        ("widgets", "Widgets", "Find registered pieces of screen content, their owning modules, configuration options, and where they can appear.")
    ];
    public IReadOnlyList<Tool> CompositionTools { get; private set; } = [];
    public string? WorkspaceUrl { get; private set; }
    public string? CapabilityExplorerUrl { get; private set; }
    public string? ModulesUrl { get; private set; }
    public bool HasTools => CompositionTools.Count != 0 || WorkspaceUrl is not null || CapabilityExplorerUrl is not null;

    public async Task OnGetAsync()
    {
        var links = (await navigation.Resolve()).All.ToDictionary(l => l.Destination.Id, StringComparer.Ordinal);
        CompositionTools = ScreenTools.Where(d => links.ContainsKey(d.Id))
            .Select(d => new Tool(d.Title, d.Description, links[d.Id].Url)).ToArray();
        WorkspaceUrl = links.GetValueOrDefault("workspaces")?.Url;
        CapabilityExplorerUrl = links.GetValueOrDefault("ui-capabilities")?.Url;
        ModulesUrl = links.GetValueOrDefault("modules")?.Url;
    }
}
