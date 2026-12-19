namespace DERP.Web.Pages.Setup;

/// <summary>Groups reference entries by the module catalog's declared subsystem and category.</summary>
public static class ReferenceOrganization
{
    public sealed record Placement(string Key, string Name, bool IsSubsystem, string Module)
    {
        public bool Matches(string search) => Key.Contains(search, StringComparison.OrdinalIgnoreCase)
            || Name.Contains(search, StringComparison.OrdinalIgnoreCase)
            || Module.Contains(search, StringComparison.OrdinalIgnoreCase);
    }

    public sealed record ModuleGroup<T>(string Name, IReadOnlyList<T> Items);
    public sealed record Section<T>(string Key, string Name, bool IsSubsystem, IReadOnlyList<ModuleGroup<T>> Modules)
    {
        public int Count => Modules.Sum(module => module.Items.Count);
    }

    public static IReadOnlyList<Section<T>> Group<T>(IEnumerable<(T Item, Placement Placement)> entries) =>
        entries.GroupBy(entry => new { entry.Placement.Key, entry.Placement.Name, entry.Placement.IsSubsystem })
            .Select(group => new Section<T>(group.Key.Key, group.Key.Name, group.Key.IsSubsystem,
                group.GroupBy(entry => entry.Placement.Module).OrderBy(module => module.Key, StringComparer.Ordinal)
                    .Select(module => new ModuleGroup<T>(module.Key, module.Select(entry => entry.Item).ToArray())).ToArray()))
            .OrderBy(section => section.IsSubsystem ? 0 : 1)
            .ThenBy(section => section.Name, StringComparer.OrdinalIgnoreCase)
            .ToArray();

    public static Placement PlaceOwner(string owner, string sharedName)
    {
        var names = owner.Split('/', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        var modules = ModuleCatalog.Current.Where(module => names.Contains(module.Name, StringComparer.Ordinal)).ToArray();
        if (modules.Length == names.Length && modules.Length > 0)
        {
            var subsystem = modules[0].Subsystem;
            if (subsystem is not null && modules.All(module => module.Subsystem?.Key == subsystem.Key))
                return new(subsystem.Key, subsystem.Name, true, owner);
            if (modules.All(module => module.Subsystem is null && module.Category == modules[0].Category))
            {
                var category = modules[0].Category;
                return new(category, category switch
                {
                    "processes" => "Guided processes",
                    "operations" => "Business operations",
                    "business-configuration" => "Business configuration",
                    "integrations" => "Integrations",
                    "platform" => "Platform",
                    "hosts" => "Host interfaces",
                    _ => category
                }, false, owner);
            }
        }
        return new("shared", sharedName, false, owner);
    }
}
