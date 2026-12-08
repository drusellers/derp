namespace DERP.UserInterfaceManagement;

public sealed record RegisteredScreen(string Id, string Name, string Technology, string Template,
    string? CompositionKey, bool Configurable, IReadOnlyList<string> Routes, string? CollectionPage)
{
    public string? SemanticKey { get; init; }
    public string Key => SemanticKey ?? InventoryKey;
    public string InventoryKey => CompositionKey ?? Id.Replace("page:/Pages/", "pages.", StringComparison.Ordinal).Replace("page:/", "pages.", StringComparison.Ordinal)
        .Replace(".cshtml", "", StringComparison.Ordinal).Replace('/', '.').Replace(':', '.').ToLowerInvariant();
}

public interface IScreenInventoryProvider
{
    IReadOnlyList<RegisteredScreen> Read();
}

/// <summary>All routed destinations. Inventory discovery never executes business queries.</summary>
public sealed class ScreenRegistry
{
    private readonly IScreenInventoryProvider inventory;
    private readonly IReadOnlyDictionary<string, ScreenAddressDefinition> addresses;
    public ScreenRegistry(IScreenInventoryProvider inventory, IEnumerable<ScreenAddressDefinition> definitions)
    {
        this.inventory = inventory;
        var all = definitions.Select(d => d with { Parameters = Array.AsReadOnly(d.Parameters.ToArray()) }).ToArray();
        foreach (var d in all)
        {
            WidgetRegistry.RequireKey(d.Key); WidgetRegistry.RequireKey(d.ContextKey); WidgetRegistry.RequireKey(d.Module);
            if (string.IsNullOrWhiteSpace(d.Name) || string.IsNullOrWhiteSpace(d.Description) || string.IsNullOrWhiteSpace(d.Permission)
                || string.IsNullOrWhiteSpace(d.InventoryId) || d.Parameters.Count > 8
                || d.Parameters.Select(p => p.Name).Distinct().Count() != d.Parameters.Count
                || d.Parameters.Select(p => p.RouteName).Distinct().Count() != d.Parameters.Count)
                throw new ArgumentException("Invalid screen address definition.");
            if (d.RequiredFeature is { } feature) WidgetRegistry.RequireKey(feature);
            if (d.Target is not (PageTarget or NamedRouteTarget)) throw new ArgumentException("A known typed screen route is required.");
            if (d.Target is PageTarget page && (!page.Page.StartsWith('/') || page.Page.Contains('?') || page.Page.Contains('{'))
                || d.Target is NamedRouteTarget n && string.IsNullOrWhiteSpace(n.Name)) throw new ArgumentException("Invalid typed screen route.");
            foreach (var p in d.Parameters)
            {
                WidgetRegistry.RequireKey(p.Name); WidgetRegistry.RequireKey(p.RouteName);
                if (p.ValueKind != "uuid") throw new ArgumentException("Only explicitly typed UUID route parameters are supported.");
            }
        }
        if (all.Select(d => d.Key).Distinct().Count() != all.Length || all.Select(d => d.InventoryId).Distinct().Count() != all.Length)
            throw new ArgumentException("Screen address keys and inventory bindings must be unique.");
        addresses = all.ToDictionary(d => d.Key, StringComparer.Ordinal);
    }
    public IReadOnlyList<ScreenAddressDefinition> Addresses => addresses.Values.OrderBy(d => d.Key, StringComparer.Ordinal).ToArray();
    public ScreenAddressDefinition? Address(string key) => addresses.GetValueOrDefault(key);
    public IReadOnlyList<RegisteredScreen> All()
    {
        var rows = inventory.Read();
        if (Addresses.Any(d => !rows.Any(s => s.Id == d.InventoryId))) throw new ArgumentException("Address refers to an unknown routed screen.");
        var result = rows.Select(s => s with { SemanticKey = Addresses.FirstOrDefault(d => d.InventoryId == s.Id)?.Key }).ToArray();
        if (result.Select(s => s.Key).Distinct().Count() != result.Length) throw new ArgumentException("Screen keys collide.");
        return Array.AsReadOnly(result);
    }
    public RegisteredScreen? Find(string key) => All().SingleOrDefault(s => s.Key == key || s.InventoryKey == key);
}
