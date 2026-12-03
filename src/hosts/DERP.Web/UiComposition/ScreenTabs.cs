using System.Collections.Frozen;
using DERP.Abstractions;
using Microsoft.AspNetCore.WebUtilities;

namespace DERP.Web.UiComposition;

/// <summary>Code-owned tab contribution. Non-layout tabs own fixed placements, not persisted endpoints or queries.</summary>
public sealed class ScreenTabDefinition
{
    private ScreenTabDefinition(string screen, string key, string title, int order, bool roleLayout, string? feature,
        Type capability, string permission, Func<object, Guid> resource, IReadOnlyList<DefaultWidgetPlacement> placements)
    { ScreenKey = screen; Key = key; Title = title; SortOrder = order; UsesRoleLayout = roleLayout; RequiredFeature = feature;
      Capability = capability; Permission = permission; Resource = resource; Placements = Array.AsReadOnly(placements.ToArray()); }
    public string ScreenKey { get; }
    public string Key { get; }
    public string Title { get; }
    public int SortOrder { get; }
    public bool UsesRoleLayout { get; }
    public string? RequiredFeature { get; }
    public Type Capability { get; }
    public string Permission { get; }
    internal Func<object, Guid> Resource { get; }
    public IReadOnlyList<DefaultWidgetPlacement> Placements { get; }
    public static ScreenTabDefinition Create<TContext>(string screen, string key, string title, string permission,
        Func<TContext, Guid> resource, bool roleLayout = false, string? feature = null, int order = 0,
        params DefaultWidgetPlacement[] placements) =>
        new(screen, key, title, order, roleLayout, feature, typeof(TContext), permission, c => resource((TContext)c), placements);
}
public sealed record SelectedScreenTabs(ScreenTabDefinition Active, IReadOnlyList<ScreenTabDefinition> Available);

public sealed class ScreenTabRegistry
{
    private readonly FrozenDictionary<string, IReadOnlyList<ScreenTabDefinition>> screens;
    public ScreenTabRegistry(IEnumerable<ScreenTabDefinition> definitions, WidgetRegistry widgets)
    {
        var all = definitions.ToArray();
        foreach (var tab in all)
        {
            WidgetRegistry.RequireKey(tab.Key); WidgetRegistry.RequireKey(tab.ScreenKey);
            if (!widgets.HasScreen(tab.ScreenKey) || string.IsNullOrWhiteSpace(tab.Title) || string.IsNullOrWhiteSpace(tab.Permission)
                || !tab.Capability.IsInterface || tab.UsesRoleLayout && tab.Placements.Count != 0)
                throw new ArgumentException("Invalid screen tab definition.");
            if (tab.RequiredFeature is { } feature) WidgetRegistry.RequireKey(feature);
            foreach (var p in tab.Placements)
                if (p.ScreenKey != tab.ScreenKey || !widgets.HasRegion(p.ScreenKey, p.RegionKey)
                    || !widgets.TryGet(p.WidgetKey, out var widget) || !widget.SupportedRegions.Contains(p.RegionKey))
                    throw new ArgumentException("Invalid code tab placement.");
        }
        screens = all.GroupBy(t => t.ScreenKey, StringComparer.Ordinal).ToFrozenDictionary(g => g.Key, g =>
        {
            if (g.Count() > 16 || g.Count(t => t.UsesRoleLayout) != 1 || g.Select(t => t.Key).Distinct(StringComparer.Ordinal).Count() != g.Count())
                throw new ArgumentException("Tabs need unique keys and exactly one default role-layout view.");
            return (IReadOnlyList<ScreenTabDefinition>)Array.AsReadOnly(g.OrderBy(t => t.SortOrder).ThenBy(t => t.Key, StringComparer.Ordinal).ToArray());
        }, StringComparer.Ordinal);
    }
    public IReadOnlyList<ScreenTabDefinition> ForScreen(string key) => screens.TryGetValue(key, out var tabs) ? tabs : [];
}
public sealed class ScreenTabSelector(ScreenTabRegistry registry, IUiFeatureAvailability features, IOperationAuthorizer authorizer)
{
    public async Task<(SelectedScreenTabs? Tabs, int? Error)> Select(string screen, object model, HttpRequest request, CancellationToken ct)
    {
        var definitions = registry.ForScreen(screen);
        if (definitions.Count == 0) return (null, null);
        var requested = request.Query["tab"];
        if (request.Query.ContainsKey("tab") && (requested.Count != 1 || string.IsNullOrWhiteSpace(requested[0]))) return (null, 400);
        var available = new List<ScreenTabDefinition>();
        foreach (var tab in definitions)
            if (tab.Capability.IsInstanceOfType(model) && (tab.RequiredFeature is null || features.IsEnabled(tab.RequiredFeature))
                && await authorizer.IsAllowed(tab.Permission, tab.Resource(model), ct)) available.Add(tab);
        var active = available.FirstOrDefault(t => requested.Count == 0 ? t.UsesRoleLayout : t.Key == requested[0]);
        return active is null ? (null, 404) : (new(active, available.AsReadOnly()), null);
    }
    public static string Link(HttpRequest request, string key)
    {
        var query = request.Query.ToDictionary(p => p.Key, p => p.Value, StringComparer.OrdinalIgnoreCase);
        query["tab"] = key;
        return QueryHelpers.AddQueryString(request.PathBase.Add(request.Path).ToUriComponent(), query);
    }
}
