using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace DERP.UserInterfaceManagement;

/// <summary>One validated graph of code-owned UI definitions. No data loading, rendering or operation dispatch.</summary>
public sealed class UiCapabilityRegistry(ScreenRegistry screens, WidgetRegistry widgets, ScreenTabRegistry tabs,
    ScreenContextRegistry contexts, UiTargetRegistry targets, IEnumerable<ScreenTemplateDefinition> templates)
{
    public ScreenRegistry Screens { get; } = screens;
    public WidgetRegistry Widgets { get; } = widgets;
    public ScreenTabRegistry Tabs { get; } = tabs;
    public ScreenContextRegistry Contexts { get; } = contexts;
    public UiTargetRegistry Targets { get; } = targets;
    public IReadOnlyList<ScreenTemplateDefinition> Templates { get; } = Array.AsReadOnly(templates.ToArray());

    public void Validate()
    {
        var all = Screens.All();
        if (Templates.Select(t => t.Key).Distinct().Count() != Templates.Count) throw new ArgumentException("Template keys must be unique.");
        foreach (var t in Templates) { WidgetRegistry.RequireKey(t.Key); ArgumentException.ThrowIfNullOrWhiteSpace(t.Name); }
        foreach (var d in Screens.Addresses)
        {
            var context = Contexts.Get(d.ContextKey);
            var properties = UiJson.Options.GetTypeInfo(context.ArgumentType).Properties;
            if (!properties.Select(p => p.Name).ToHashSet(StringComparer.Ordinal).SetEquals(d.Parameters.Select(p => p.Name))
                || d.Parameters.Any(p => properties.Single(property => property.Name == p.Name).PropertyType !=
                    (p.ValueKind == "uuid" ? typeof(Guid) : typeof(string))))
                throw new ArgumentException("Route parameters must match their declared context argument types.");
            var record = all.Single(s => s.Id == d.InventoryId);
            if (record.CompositionKey is { } key && key != d.Key) throw new ArgumentException("Composed screens retain their existing semantic keys.");
        }
        foreach (var widget in Widgets.All)
            if (widget.Usage.Submission is { } submission && !Targets.Has("action", "widget", widget.Key, submission.ActionKey))
                throw new ArgumentException("Widget submission refers to an undeclared action presentation.");
        foreach (var owner in Targets.Fields.Select(f => (f.OwnerKind, f.OwnerKey)).Concat(Targets.Actions.Select(a => (a.OwnerKind, a.OwnerKey))))
            if (owner.OwnerKind == "screen" ? Screens.Find(owner.OwnerKey) is null : !Widgets.TryGet(owner.OwnerKey, out _))
                throw new ArgumentException("Target refers to an unknown screen or widget.");
    }
}
