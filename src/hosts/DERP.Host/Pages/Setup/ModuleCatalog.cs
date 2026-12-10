using System.Text;
using DERP.ApplicationComposition;

namespace DERP.Web.Pages.Setup;

public static class ModuleCatalog
{
    public sealed record ViewOptions(bool IncludeHosts, bool IsGraph);
    public sealed record SubsystemMembership(string Key, string Name);
    public sealed record Module(string Name, string Description, string Category, IReadOnlyList<string> Dependencies,
        string? Key = null, SubsystemMembership? Subsystem = null)
    {
        public string GroupKey => Subsystem?.Key ?? Category;
        public string GroupName => Subsystem?.Name ?? Category;
    }

    // Semantic declarations come from owner C# modules, not generated MSBuild metadata.
    // Dependencies here are declared semantic edges; actual project edges are audited offline.
    private static readonly Lazy<IReadOnlyList<Module>> Catalog = new(() => Array.AsReadOnly(
        DerpModules.CreateRegistry().All.Select(module => new Module(module.AssemblyName, module.Description,
            module.Category, module.Dependencies, module.Key,
            module.Subsystem is { } subsystem ? new SubsystemMembership(subsystem.Key, subsystem.Name) : null))
        .Concat(DerpApplications.All.Select(app => new Module(app.AssemblyName, app.Description, "hosts", [], app.Key)))
        .OrderBy(module => module.Name, StringComparer.Ordinal).ToArray()));

    public static IReadOnlyList<Module> Current => Catalog.Value;

    public static IReadOnlyList<Module> Select(bool includeHosts) =>
        Current.Where(module => includeHosts || module.Category != "hosts").ToArray();

    public sealed record DirectoryGroup(string Key, string Name, bool IsSubsystem, IReadOnlyList<Module> Modules);

    public static IReadOnlyList<DirectoryGroup> DirectoryGroups(IReadOnlyList<Module> modules) =>
        modules.GroupBy(module => module.GroupKey)
            .Select(group => new DirectoryGroup(group.Key, group.First().GroupName,
                group.First().Subsystem is not null, group.OrderBy(module => module.Name, StringComparer.Ordinal).ToArray()))
            .OrderBy(group => group.IsSubsystem ? 0 : 1)
            .ThenBy(group => group.Name, StringComparer.OrdinalIgnoreCase)
            .ToArray();

    public static string ToMermaid(IReadOnlyList<Module> modules)
    {
        var ids = modules.Select((module, index) => (module.Name, Id: $"m{index}"))
            .ToDictionary(entry => entry.Name, entry => entry.Id, StringComparer.Ordinal);
        var source = new StringBuilder("flowchart LR\n");
        foreach (var (group, index) in modules.GroupBy(module => module.GroupKey).Select((group, index) => (group, index)))
        {
            source.AppendLine($"    subgraph g{index}[\"{Label(group.First().GroupName)}\"]");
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
