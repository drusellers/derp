using System.Collections.Frozen;

namespace DERP.UserInterfaceManagement;

/// <summary>Collection layout metadata, without a record identity or manufactured record route.</summary>
public sealed record CollectionScreenDefinition(string Key, string Name, string Owner, Type ContextType,
    string ReadPermission, string CollectionPage, string? Template = null);

public sealed class CollectionScreenRegistry
{
    private readonly FrozenDictionary<string, CollectionScreenDefinition> screens;
    private readonly FrozenDictionary<string, CollectionScreenDefinition> pages;
    public CollectionScreenRegistry(IEnumerable<CollectionScreenDefinition> definitions, WidgetRegistry widgets)
    {
        var all = definitions.ToArray();
        if (all.Any(d => !widgets.HasScreen(d.Key) || string.IsNullOrWhiteSpace(d.Name) || string.IsNullOrWhiteSpace(d.Owner)))
            throw new ArgumentException("Collection metadata needs an owner/name and a registered composition.");
        screens = all.ToFrozenDictionary(d => d.Key, StringComparer.Ordinal);
        pages = all.ToFrozenDictionary(d => d.CollectionPage, StringComparer.OrdinalIgnoreCase);
    }
    public CollectionScreenDefinition? Find(string? key) => key is not null && screens.TryGetValue(key, out var screen) ? screen : null;

    public CollectionScreenDefinition? ForPage(string page) => pages.GetValueOrDefault(page);
}
