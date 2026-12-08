using System.Collections.Frozen;

namespace DERP.UserInterfaceManagement;

/// <summary>Immutable startup snapshot; all matching is independent of the business database.</summary>
public sealed class WidgetRegistry
{
    private readonly FrozenDictionary<string, WidgetDefinition> definitions;
    private readonly FrozenDictionary<string, IReadOnlyList<DefaultWidgetPlacement>> defaults;
    private readonly FrozenDictionary<string, FrozenSet<string>> screens;

    public WidgetRegistry(IEnumerable<WidgetDefinition> definitions, IEnumerable<DefaultWidgetPlacement> placements, IEnumerable<ScreenDefinition>? screenDefinitions = null)
    {
        var widgets = definitions.ToArray();
        foreach (var widget in widgets)
        {
            RequireKey(widget.Key); RequireKey(widget.Module);
            if (widget.RequiredFeature is { } feature) RequireKey(feature);
            if (widget.ProcessKey is { } process)
            {
                RequireKey(process);
                if (widget.RequiredFeature != "processes" || !widget.SupportedRegions.SetEquals(new[] { "instructional" }))
                    throw new ArgumentException("Process contributions must be optional instructional widgets gated by the processes feature.");
            }
            ArgumentException.ThrowIfNullOrWhiteSpace(widget.DisplayName);
            ArgumentException.ThrowIfNullOrWhiteSpace(widget.Permission);
            if (!widget.ContextCapability.IsInterface || widget.SupportedRegions.Count == 0 || widget.ConfigurationVersion < 1
                || !widget.PartialView.StartsWith("/Views/", StringComparison.Ordinal)
                || !widget.PartialView.EndsWith(".cshtml", StringComparison.Ordinal))
                throw new ArgumentException($"Invalid widget definition: {widget.Key}.");
            var usage = widget.Usage;
            if (!Enum.IsDefined(usage.Interaction) || string.IsNullOrWhiteSpace(usage.Requirements)
                || usage.StandaloneSupported && !usage.Portable
                || usage.Interaction is WidgetInteraction.NotDeclared or WidgetInteraction.Display && usage.Submission is not null
                || usage.Interaction is WidgetInteraction.Input or WidgetInteraction.Action && usage.Submission is null)
                throw new ArgumentException("Contradictory widget interaction/portability metadata.");
            if (usage.Submission is { } submission)
            {
                RequireKey(submission.ActionKey);
                if (new[] { submission.Handler, submission.FormOwnership, submission.ConcurrencyRequirement, submission.ValidationRedisplay, submission.RedirectConvention }.Any(string.IsNullOrWhiteSpace))
                    throw new ArgumentException("Submission metadata must describe the complete existing form contract.");
            }
            foreach (var region in widget.SupportedRegions) RequireKey(region);
        }
        if (widgets.Select(w => w.Key).Distinct(StringComparer.Ordinal).Count() != widgets.Length)
            throw new ArgumentException("Widget keys must be unique.");
        this.definitions = widgets.ToFrozenDictionary(w => w.Key, StringComparer.Ordinal);
        var entries = placements.ToArray();
        var declarations = screenDefinitions?.ToArray() ?? entries.GroupBy(p => p.ScreenKey)
            .Select(g => new ScreenDefinition(g.Key, g.Select(p => p.RegionKey).Distinct().ToArray())).ToArray();
        foreach (var screen in declarations)
        {
            RequireKey(screen.Key);
            if (screen.Regions.Count == 0) throw new ArgumentException("A screen needs code-defined regions.");
            foreach (var region in screen.Regions) RequireKey(region);
        }
        screens = declarations.ToFrozenDictionary(s => s.Key, s => s.Regions.ToFrozenSet(StringComparer.Ordinal), StringComparer.Ordinal);
        foreach (var placement in entries)
        {
            RequireKey(placement.ScreenKey); RequireKey(placement.RegionKey);
            if (!HasRegion(placement.ScreenKey, placement.RegionKey) || !this.definitions.TryGetValue(placement.WidgetKey, out var widget)
                || !widget.SupportedRegions.Contains(placement.RegionKey))
                throw new ArgumentException($"Invalid default widget placement: {placement.WidgetKey}.");
        }
        defaults = entries.GroupBy(p => p.ScreenKey, StringComparer.Ordinal).ToFrozenDictionary(g => g.Key,
            g => (IReadOnlyList<DefaultWidgetPlacement>)Array.AsReadOnly(g.OrderBy(p => p.SortOrder)
                .ThenBy(p => p.WidgetKey, StringComparer.Ordinal).ToArray()), StringComparer.Ordinal);
    }

    public IReadOnlyList<WidgetDefinition> All => definitions.Values.OrderBy(w => w.DisplayName, StringComparer.Ordinal)
        .ThenBy(w => w.Key, StringComparer.Ordinal).ToArray();
    public IReadOnlyList<string> ScreenKeys => screens.Keys.Order(StringComparer.Ordinal).ToArray();
    public IReadOnlyList<string> Regions(string key) => screens.TryGetValue(key, out var regions) ? regions.Order(StringComparer.Ordinal).ToArray() : [];
    public WidgetDefinition Get(string key) => definitions[key];
    public IReadOnlyList<WidgetDefinition> ForContext(Type context, string region) => definitions.Values
        .Where(w => w.ContextCapability.IsAssignableFrom(context) && w.SupportedRegions.Contains(region))
        .OrderBy(w => w.DisplayName, StringComparer.Ordinal).ToArray();
    public bool TryGet(string key, out WidgetDefinition widget) => definitions.TryGetValue(key, out widget!);
    public bool HasScreen(string key) => screens.ContainsKey(key);
    public bool HasRegion(string key, string region) => screens.TryGetValue(key, out var regions) && regions.Contains(region);
    public IReadOnlyList<DefaultWidgetPlacement> ForScreen(string screenKey) =>
        defaults.TryGetValue(screenKey, out var placements) ? placements : Array.Empty<DefaultWidgetPlacement>();

    internal static void RequireKey(string key)
    {
        if (string.IsNullOrWhiteSpace(key) || key.Length > 120 || !char.IsAsciiLetterOrDigit(key[0])
            || key.Any(c => !(char.IsAsciiLetterOrDigit(c) || c is '.' or '-' or '_')))
            throw new ArgumentException("A stable UI key is required.");
    }
}
