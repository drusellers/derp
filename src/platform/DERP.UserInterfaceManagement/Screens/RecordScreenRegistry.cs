using System.Collections.Frozen;

namespace DERP.UserInterfaceManagement;

/// <summary>Code-owned presentation/navigation metadata. Never a query or a business permission grant.</summary>
public sealed record RecordScreenDefinition(string Key, string Name, string Plural, string Owner, Type ContextType,
    string ReadPermission, string RouteName, string RoutePattern, string CollectionPage, string EditPage, string EditorPage,
    bool EditorRequiresScreenKey = true)
{
    public string EditorTitle => "Edit " + Name.ToLowerInvariant() + " layout";
    public Dictionary<string, string> EditorValues(Guid id) => EditorRequiresScreenKey
        ? new() { ["id"] = id.ToString(), ["screenKey"] = Key } : new() { ["id"] = id.ToString() };
}
public sealed class RecordScreenRegistry
{
    private readonly FrozenDictionary<string, RecordScreenDefinition> screens;
    public RecordScreenRegistry(IEnumerable<RecordScreenDefinition> definitions, WidgetRegistry widgets)
    {
        var all = definitions.ToArray();
        if (all.Any(d => !widgets.HasScreen(d.Key) || string.IsNullOrWhiteSpace(d.Name) || string.IsNullOrWhiteSpace(d.Owner)))
            throw new ArgumentException("Record screen metadata needs an owner/name and a registered composition.");
        screens = all.ToFrozenDictionary(d => d.Key, StringComparer.Ordinal);
    }
    public IReadOnlyList<RecordScreenDefinition> All => screens.Values.OrderBy(s => s.Name, StringComparer.Ordinal).ToArray();
    public RecordScreenDefinition? Find(string? key) => key is not null && screens.TryGetValue(key, out var definition) ? definition : null;
}
