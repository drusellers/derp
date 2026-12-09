using DERP.Web.UserInterfaceManagement;
using Microsoft.AspNetCore.Mvc;

namespace DERP.Web.Pages.Setup;

public sealed class ModuleDetailsModel(WorkspaceNavigationResolver navigation, WidgetRegistry widgets, IUiFeatureAvailability features,
    DERP.ModuleManagement.ModuleQueries moduleQueries)
    : ModuleDocumentationPageModel(navigation, widgets, features, moduleQueries)
{
    public ModuleCatalog.Module Module { get; private set; } = null!;
    public IReadOnlyList<ModuleCatalog.Module> Dependents { get; private set; } = [];

    public static IReadOnlyList<(string Key, string Label)> Sections { get; } =
    [
        ("overview", "Overview"), ("screens", "Screens"), ("widgets", "Widgets"),
        ("operations", "Operations"), ("events", "Events"), ("cli", "CLI commands"),
        ("resources", "Resources"), ("settings", "Settings"), ("permissions", "Permissions")
    ];
    public string Section { get; private set; } = "overview";
    public IReadOnlyList<CliModel.Command> Commands { get; private set; } = [];

    public async Task<IActionResult> OnGet(string key, string? section)
    {
        var result = await LoadCatalog();
        if (result is not Microsoft.AspNetCore.Mvc.RazorPages.PageResult) return result;
        var module = ModuleCatalog.Current.SingleOrDefault(module => module.Key == key);
        if (module is null) return NotFound();
        Section = section ?? "overview";
        if (!Sections.Any(candidate => candidate.Key == Section)) return NotFound();
        Module = module;
        if (Section == "cli")
        {
            var roots = ModuleCatalog.Current.SelectMany(candidate =>
                (Definition(candidate.Name)?.CliRoots ?? []).Select(root => (Owner: candidate.Name, Root: root)))
                .OrderByDescending(candidate => candidate.Root.Length).ToArray();
            Commands = CliModel.AllCommands.Where(command => roots.FirstOrDefault(candidate =>
                command.Path == candidate.Root || command.Path.StartsWith(candidate.Root + " ", StringComparison.Ordinal))
                .Owner == module.Name).ToArray();
        }
        Dependents = ModuleCatalog.Select(IncludeHosts).Where(candidate => candidate.Dependencies.Contains(module.Name)).ToArray();
        return Page();
    }
}
