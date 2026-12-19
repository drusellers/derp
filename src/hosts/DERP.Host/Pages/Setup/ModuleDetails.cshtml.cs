using DERP.Abstractions.Modules;
using DERP.Web.UserInterfaceManagement;
using Microsoft.AspNetCore.Mvc;

namespace DERP.Web.Pages.Setup;

public sealed class ModuleDetailsModel(WorkspaceNavigationResolver navigation, WidgetRegistry widgets, IUiFeatureAvailability features,
    DERP.ModuleManagement.ModuleQueries moduleQueries, DERP.Scheduling.JobCatalog jobs, DERP.Scheduling.JobOperations schedules)
    : ModuleDocumentationPageModel(navigation, widgets, features, moduleQueries)
{
    public ModuleCatalog.Module Module { get; private set; } = null!;
    public IReadOnlyList<ModuleCatalog.Module> Dependents { get; private set; } = [];

    public static IReadOnlyList<(string Key, string Label)> Sections { get; } =
    [
        ("overview", "Overview"), ("screens", "Screens"), ("widgets", "Widgets"),
        ("operations", "Operations"), ("capabilities", "Capabilities"), ("interfaces", "Interfaces"), ("events", "Events"), ("scheduled-jobs", "Scheduled Jobs"), ("cli", "CLI commands"),
        ("resources", "Resources"), ("settings", "Settings"), ("permissions", "Permissions")
    ];
    public IReadOnlyList<(DERP.Abstractions.Scheduling.JobDefinition Job, IReadOnlyList<DERP.Scheduling.ScheduleSnapshot> Schedules)> ScheduledJobs { get; private set; } = [];
    public string Section { get; private set; } = "overview";
    public IReadOnlyList<CliModel.Command> Commands { get; private set; } = [];
    public ModuleSurfaceSnapshot? SurfaceReport { get; private set; }
    public string OperationSearch { get; private set; } = "";
    public IReadOnlyList<ModuleOperationDefinition> MatchingOperations { get; private set; } = [];

    public async Task<IActionResult> OnGet(string key, string? section, string? q)
    {
        var result = await LoadCatalog();
        if (result is not Microsoft.AspNetCore.Mvc.RazorPages.PageResult) return result;
        var module = ModuleCatalog.Current.SingleOrDefault(module => module.Key == key);
        if (module is null) return NotFound();
        Section = section ?? "overview";
        if (!Sections.Any(candidate => candidate.Key == Section)) return NotFound();
        Module = module;
        if (Section == "operations" && Definition(module.Name) is { } inventory)
        {
            OperationSearch = q?.Trim() ?? "";
            MatchingOperations = inventory.Operations
                .Where(operation => OperationSearch.Length == 0
                    || operation.Name.Contains(OperationSearch, StringComparison.OrdinalIgnoreCase)
                    || operation.Id.Contains(OperationSearch, StringComparison.OrdinalIgnoreCase)
                    || operation.Description.Contains(OperationSearch, StringComparison.OrdinalIgnoreCase))
                .OrderBy(operation => operation.Id, StringComparer.Ordinal)
                .ToArray();
        }
        if (Section is "interfaces" or "capabilities")
        {
            if (Definition(module.Name) is not { } definition) return NotFound();
            try { SurfaceReport = await ModuleQueries.GetModuleSurface(definition.QualifiedKey, HttpContext.RequestAborted); }
            catch (UnauthorizedAccessException) { return StatusCode(403); }
        }
        if (Section == "scheduled-jobs")
        {
            try
            {
                var entries = new List<(DERP.Abstractions.Scheduling.JobDefinition, IReadOnlyList<DERP.Scheduling.ScheduleSnapshot>)>();
                foreach (var contribution in Definition(module.Name)?.ScheduledJobs ?? [])
                    entries.Add(((await jobs.Describe(contribution.Definition.Key, HttpContext.RequestAborted)).Definition,
                        (await schedules.ListSchedules(100, 0, contribution.Definition.Key, HttpContext.RequestAborted)).Rows));
                ScheduledJobs = entries.AsReadOnly();
            }
            catch (UnauthorizedAccessException) { return StatusCode(403); }
            catch (Npgsql.NpgsqlException) { return StatusCode(503, "Scheduling storage is unavailable."); }
        }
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
