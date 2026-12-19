using System.Text.Json;
using DERP.ModuleManagement;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace DERP.Web.Pages.Setup;

public sealed class CliModel(ModuleRegistry modules) : PageModel
{
    private static readonly Reference Catalog = Load();
    internal static IReadOnlyList<Command> AllCommands => Catalog.Commands;
    public string? Search { get; private set; }
    public IReadOnlyList<Parameter> GlobalOptions => Catalog.GlobalOptions;
    public IReadOnlyList<ReferenceOrganization.Section<Command>> Sections { get; private set; } = [];

    public void OnGet(string? q)
    {
        Search = q?.Trim();
        var roots = modules.All.SelectMany(module => module.CliRoots.Select(root => (Owner: module.AssemblyName, Root: root)))
            .OrderByDescending(entry => entry.Root.Length).ToArray();
        var entries = Catalog.Commands.Select(command =>
        {
            var owner = roots.FirstOrDefault(entry => command.Path == entry.Root
                || command.Path.StartsWith(entry.Root + " ", StringComparison.Ordinal)).Owner;
            var placement = owner is not null
                ? ReferenceOrganization.PlaceOwner(owner, "Shared supporting commands")
                : new ReferenceOrganization.Placement("hosts", "Host interfaces", false, "DERP.CLI");
            return (Item: command, Placement: placement);
        });
        Sections = ReferenceOrganization.Group(entries.Where(entry => string.IsNullOrEmpty(Search)
            || entry.Placement.Matches(Search)
            || entry.Item.Path.Contains(Search, StringComparison.OrdinalIgnoreCase)
            || (entry.Item.Description?.Contains(Search, StringComparison.OrdinalIgnoreCase) ?? false)
            || entry.Item.Parameters.Concat(GlobalOptions).Any(parameter =>
                parameter.Name.Contains(Search, StringComparison.OrdinalIgnoreCase)
                || (parameter.Description?.Contains(Search, StringComparison.OrdinalIgnoreCase) ?? false)))
            .OrderBy(entry => entry.Item.Path, StringComparer.Ordinal));
    }

    private static Reference Load()
    {
        using var stream = typeof(CliModel).Assembly.GetManifestResourceStream("DERP.Web.Reference.cli.json")
            ?? throw new InvalidOperationException("CLI reference resource is missing.");
        return JsonSerializer.Deserialize<Reference>(stream)!;
    }

    public sealed record Reference(Parameter[] GlobalOptions, Command[] Commands);
    public sealed record Command(string Path, string? Description, Parameter[] Parameters);
    public sealed record Parameter(string Name, string Kind, string? Description, string Type, bool Required);
}
