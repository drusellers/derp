using System.Text;
using System.Text.Json;

namespace DERP.Web.Pages.Setup;

public static class ModuleCatalog
{
    public sealed record Module(string Name, string Description, string Category, IReadOnlyList<string> Dependencies);

    private static readonly Lazy<IReadOnlyList<Module>> Catalog = new(() =>
    {
        using var stream = typeof(ModuleCatalog).Assembly.GetManifestResourceStream("DERP.Web.ModuleCatalog.json")
            ?? throw new InvalidOperationException("The build-generated module catalog is missing.");
        return JsonSerializer.Deserialize<Module[]>(stream, new JsonSerializerOptions(JsonSerializerDefaults.Web))
            ?? throw new InvalidOperationException("The module catalog is empty.");
    });

    public static IReadOnlyList<Module> Current => Catalog.Value;

    public static IReadOnlyList<Module> Select(bool includeHosts) =>
        Current.Where(module => includeHosts || module.Category != "hosts").ToArray();

    public static string ToMermaid(IReadOnlyList<Module> modules)
    {
        var ids = modules.Select((module, index) => (module.Name, Id: $"m{index}"))
            .ToDictionary(entry => entry.Name, entry => entry.Id, StringComparer.Ordinal);
        var source = new StringBuilder("flowchart LR\n");
        foreach (var (group, index) in modules.GroupBy(module => module.Category).Select((group, index) => (group, index)))
        {
            source.AppendLine($"    subgraph g{index}[\"{Label(group.Key)}\"]");
            foreach (var module in group)
                source.AppendLine($"        {ids[module.Name]}[\"{Label(module.Name)}\"]");
            source.AppendLine("    end");
        }
        foreach (var module in modules)
        foreach (var dependency in module.Dependencies)
            if (ids.TryGetValue(dependency, out var destination))
                source.AppendLine($"    {ids[module.Name]} --> {destination}");
        return source.ToString();
    }

    private static string Label(string value) => value.Replace("&", "&amp;", StringComparison.Ordinal)
        .Replace("\"", "&quot;", StringComparison.Ordinal).Replace("<", "&lt;", StringComparison.Ordinal)
        .Replace(">", "&gt;", StringComparison.Ordinal);
}
