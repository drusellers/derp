using System.Text.Json;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace DERP.Web.Pages.Setup;

public sealed class CliModel : PageModel
{
    private static readonly Reference Catalog = Load();
    internal static IReadOnlyList<Command> AllCommands => Catalog.Commands;
    public string? Search { get; private set; }
    public IReadOnlyList<Parameter> GlobalOptions => Catalog.GlobalOptions;
    public IReadOnlyList<Command> Commands { get; private set; } = [];

    public void OnGet(string? q)
    {
        Search = q?.Trim();
        Commands = Catalog.Commands.Where(command => string.IsNullOrEmpty(Search)
            || command.Path.Contains(Search, StringComparison.OrdinalIgnoreCase)
            || (command.Description?.Contains(Search, StringComparison.OrdinalIgnoreCase) ?? false)
            || command.Parameters.Concat(GlobalOptions).Any(parameter =>
                parameter.Name.Contains(Search, StringComparison.OrdinalIgnoreCase)
                || (parameter.Description?.Contains(Search, StringComparison.OrdinalIgnoreCase) ?? false))).ToArray();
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
